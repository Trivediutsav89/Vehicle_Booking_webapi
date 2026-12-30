using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using NUnit.Framework;
using Vehicle_Booking.Models;
using Vehicle_Booking.Services;

namespace Vehicle_Booking.Tests;

/// <summary>
/// HTTP-level integration tests for V-SEC-02: booking updates use the same transaction +
/// sp_getapplock strategy as booking creation, exclude their own BookingID from overlap checks,
/// roll back on failure, and prevent concurrent conflicting reservations.
/// Uses only the isolated SQL Server test database.
/// </summary>
[TestFixture]
[Category("Integration")]
public class BookingUpdateSecurityTests
{
    private const string Url = "http://127.0.0.1:5102";
    private const string Secret = "booking-update-security-test-key-1234567890";
    private static Process? _server;
    private static HttpClient? _client;
    private string _connection = null!;
    private readonly List<int> _createdBookingIds = new();
    private int _userId;
    private int _vehicle1;
    private int _vehicle2;
    private int _bookingA;
    private int _bookingB;

    private static readonly DateTime Day1 = new(2099, 7, 1, 9, 0, 0);
    private static readonly DateTime Day2 = new(2099, 7, 2, 9, 0, 0);
    private static readonly DateTime Day3 = new(2099, 9, 2, 9, 0, 0);

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _connection = Environment.GetEnvironmentVariable("VEHICLE_BOOKING_TEST_CONNECTION") ?? string.Empty;
        if (!_connection.Contains("vehicle_booking_security_test", StringComparison.OrdinalIgnoreCase))
            Assert.Ignore("Set VEHICLE_BOOKING_TEST_CONNECTION to the isolated test database for booking update tests.");

        var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var project = Path.Combine(repo, "Backend", "Vehicle_Booking.csproj");
        var psi = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = repo,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in new[] { "run", "--project", project, "--no-build", "--no-launch-profile" })
            psi.ArgumentList.Add(arg);
        psi.Environment["JwtSettings__SecretKey"] = Secret;
        psi.Environment["ConnectionStrings__DefaultConnection"] = _connection;
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        psi.Environment["ASPNETCORE_URLS"] = Url;

        _server = Process.Start(psi) ?? throw new InvalidOperationException("Could not start local Kestrel test server.");
        _server.OutputDataReceived += (_, _) => { };
        _server.ErrorDataReceived += (_, _) => { };
        _server.BeginOutputReadLine();
        _server.BeginErrorReadLine();

        _client = new HttpClient { BaseAddress = new Uri(Url), Timeout = TimeSpan.FromSeconds(30) };
        for (var attempt = 0; attempt < 80; attempt++)
        {
            if (_server.HasExited) throw new InvalidOperationException("Kestrel test server exited during startup.");
            try
            {
                var response = _client.GetAsync("/api/test/public").GetAwaiter().GetResult();
                if (response.IsSuccessStatusCode) return;
            }
            catch (HttpRequestException) { /* not listening yet */ }
            Thread.Sleep(250);
        }
        throw new InvalidOperationException("Kestrel test server did not become ready.");
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        if (_server is { HasExited: false })
        {
            _server.Kill(entireProcessTree: true);
            _server.WaitForExit(5000);
        }
        _server?.Dispose();
        _client?.Dispose();
    }

    [SetUp]
    public void SetUp()
    {
        _createdBookingIds.Clear();
        using var context = NewContext();
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var user = new User
        {
            Name = "Booking Update Test User", Email = $"bupd-{suffix}@test.invalid",
            PasswordHash = new PasswordHasher().Hash("unused-test-password"),
            Role = "Admin", IsActive = true
        };
        var v1 = new Vehicle
        {
            VehicleNumber = $"UPD-{suffix}-1", Type = "Sedan", Model = "Test Model",
            Capacity = 4, RatePerKM = 10m, IsAvailable = true
        };
        var v2 = new Vehicle
        {
            VehicleNumber = $"UPD-{suffix}-2", Type = "SUV", Model = "Test Model",
            Capacity = 5, RatePerKM = 12m, IsAvailable = true
        };
        context.Users.Add(user);
        context.Vehicles.AddRange(v1, v2);
        context.SaveChanges();
        _userId = user.UserId;
        _vehicle1 = v1.VehicleId;
        _vehicle2 = v2.VehicleId;

        // Two non-overlapping bookings on vehicle 1 (09:00-12:00 and 14:00-17:00).
        var a = new Booking { UserId = _userId, VehicleId = _vehicle1, FromDateTime = Day1, ToDateTime = Day1.AddHours(3), Status = "Pending" };
        var b = new Booking { UserId = _userId, VehicleId = _vehicle1, FromDateTime = Day1.AddHours(5), ToDateTime = Day1.AddHours(8), Status = "Pending" };
        context.Bookings.AddRange(a, b);
        context.SaveChanges();
        _bookingA = a.BookingId;
        _bookingB = b.BookingId;
        _createdBookingIds.AddRange(new[] { _bookingA, _bookingB });
    }

    [TearDown]
    public void TearDown()
    {
        if (string.IsNullOrWhiteSpace(_connection) ||
            !_connection.Contains("vehicle_booking_security_test", StringComparison.OrdinalIgnoreCase)) return;
        using var context = NewContext();
        var bookings = context.Bookings.Where(b => _createdBookingIds.Contains(b.BookingId)).ToList();
        var payments = context.Payments.Where(p => _createdBookingIds.Contains(p.BookingId)).ToList();
        if (payments.Count > 0) context.Payments.RemoveRange(payments);
        if (bookings.Count > 0) context.Bookings.RemoveRange(bookings);
        var v1 = context.Vehicles.Find(_vehicle1);
        if (v1 != null) context.Vehicles.Remove(v1);
        var v2 = context.Vehicles.Find(_vehicle2);
        if (v2 != null) context.Vehicles.Remove(v2);
        var user = context.Users.Find(_userId);
        if (user != null) context.Users.Remove(user);
        context.SaveChanges();
        _createdBookingIds.Clear();
    }

    private VehicleBookingContext NewContext() =>
        new(new DbContextOptionsBuilder<VehicleBookingContext>().UseSqlServer(_connection).Options);

    private string Token()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JwtSettings:SecretKey"] = Secret,
            ["JwtSettings:Issuer"] = "VehicleBookingAPI",
            ["JwtSettings:Audience"] = "VehicleBookingClient",
            ["JwtSettings:ExpirationMinutes"] = "60"
        }).Build();
        IJwtService jwt = new JwtService(config, NullLogger<JwtService>.Instance);
        return jwt.GenerateJwtToken(new User
        {
            UserId = _userId, Name = "Booking Update Test User", Email = $"bupd-{_userId}@test.invalid",
            Role = "Admin", IsActive = true
        });
    }

    private StringContent Body(int vehicleId, DateTime from, DateTime to, string status = "Pending") =>
        new(JsonConvert.SerializeObject(new BookingDto
        {
            UserId = _userId, VehicleId = vehicleId, FromDateTime = from, ToDateTime = to, Status = status
        }), Encoding.UTF8, "application/json");

    private async Task<HttpResponseMessage> PutBookingAsync(int id, int vehicleId, DateTime from, DateTime to, string status = "Pending")
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/booking/{id}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token());
        request.Content = Body(vehicleId, from, to, status);
        return await _client!.SendAsync(request);
    }

    private async Task<Booking?> LoadBookingAsync(int id)
    {
        await using var context = NewContext();
        return await context.Bookings.AsNoTracking().FirstOrDefaultAsync(b => b.BookingId == id);
    }

    private async Task<long> CountActiveOverlaps(int vehicleId, DateTime from, DateTime to)
    {
        await using var context = NewContext();
        return await context.Bookings.AsNoTracking().CountAsync(b =>
            b.VehicleId == vehicleId && b.Status != "Cancelled" && b.FromDateTime < to && b.ToDateTime > from);
    }

    [Test]
    public async Task HttpUpdateBooking_ValidUpdate_Succeeds()
    {
        var response = await PutBookingAsync(_bookingA, _vehicle1, Day2, Day2.AddHours(3), "Confirmed");
        var updated = await LoadBookingAsync(_bookingA);

        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(200));
            Assert.That(updated!.FromDateTime, Is.EqualTo(Day2));
            Assert.That(updated.ToDateTime, Is.EqualTo(Day2.AddHours(3)));
            Assert.That(updated.Status, Is.EqualTo("Confirmed"));
        });
    }

    [Test]
    public async Task HttpUpdateBooking_OverlappingBooking_ReturnsConflictAndPreservesRow()
    {
        // 13:00-15:00 overlaps booking B (14:00-17:00) on the same vehicle.
        var response = await PutBookingAsync(_bookingA, _vehicle1, Day1.AddHours(4), Day1.AddHours(6));
        var body = await response.Content.ReadAsStringAsync();
        var updated = await LoadBookingAsync(_bookingA);

        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(409));
            Assert.That(body, Does.Contain("already booked"));
            Assert.That(updated!.FromDateTime, Is.EqualTo(Day1));
            Assert.That(updated.ToDateTime, Is.EqualTo(Day1.AddHours(3)));
            Assert.That(updated.VehicleId, Is.EqualTo(_vehicle1));
            Assert.That(updated.Status, Is.EqualTo("Pending"));
        });
    }

    [Test]
    public async Task HttpUpdateBooking_WithoutChangingDates_Succeeds()
    {
        // Excludes the current BookingID from its own overlap check.
        var response = await PutBookingAsync(_bookingA, _vehicle1, Day1, Day1.AddHours(3), "Confirmed");
        var updated = await LoadBookingAsync(_bookingA);

        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(200));
            Assert.That(updated!.FromDateTime, Is.EqualTo(Day1));
            Assert.That(updated.ToDateTime, Is.EqualTo(Day1.AddHours(3)));
            Assert.That(updated.Status, Is.EqualTo("Confirmed"));
        });
    }

    [Test]
    public async Task HttpUpdateBooking_ToRangeOccupiedOnAnotherVehicle_ReturnsConflict()
    {
        // Place a reservation on vehicle 2 covering Day2 09:00-12:00, then try to move booking A onto it.
        using (var context = NewContext())
        {
            var occupied = new Booking
            {
                UserId = _userId, VehicleId = _vehicle2,
                FromDateTime = Day2, ToDateTime = Day2.AddHours(3), Status = "Confirmed"
            };
            context.Bookings.Add(occupied);
            context.SaveChanges();
            _createdBookingIds.Add(occupied.BookingId);
        }

        var response = await PutBookingAsync(_bookingA, _vehicle2, Day2.AddHours(1), Day2.AddHours(4));
        var updated = await LoadBookingAsync(_bookingA);

        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(409));
            Assert.That(updated!.VehicleId, Is.EqualTo(_vehicle1));
            Assert.That(updated.FromDateTime, Is.EqualTo(Day1));
        });
    }

    [Test]
    public async Task HttpConcurrentConflictingUpdates_OneSucceedsOneConflicts()
    {
        // Booking B starts on vehicle 2; both updates contend for the same free window on vehicle 1.
        using (var context = NewContext())
        {
            var b = await context.Bookings.FirstAsync(x => x.BookingId == _bookingB);
            b.VehicleId = _vehicle2;
            b.FromDateTime = Day3.AddDays(-1);
            b.ToDateTime = Day3.AddDays(-1).AddHours(3);
            await context.SaveChangesAsync();
        }

        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> Send(int bookingId)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/booking/{bookingId}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token());
            request.Content = Body(_vehicle1, Day3, Day3.AddHours(3), "Confirmed");
            await gate.Task;
            return await _client!.SendAsync(request);
        }

        var first = Send(_bookingA);
        var second = Send(_bookingB);
        gate.SetResult(true);
        var results = await Task.WhenAll(first, second);
        var codes = results.Select(r => (int)r.StatusCode).ToArray();
        var overlaps = await CountActiveOverlaps(_vehicle1, Day3, Day3.AddHours(3));
        TestContext.WriteLine($"HTTP_CONCURRENT_UPDATE statusA={codes[0]} statusB={codes[1]} activeOverlaps={overlaps}");

        Assert.Multiple(() =>
        {
            Assert.That(codes.Count(c => c == 200), Is.EqualTo(1));
            Assert.That(codes.Count(c => c == 409), Is.EqualTo(1));
            Assert.That(codes.Count(c => c >= 500), Is.Zero);
            Assert.That(overlaps, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task HttpUpdateBooking_TransactionRollbackOnFailure_PreservesOriginalRow()
    {
        // Valid DTO shape (>0 vehicle id) but nonexistent FK: SQL Server rejects SaveChangesAsync,
        // the catch returns a generic 500, and the transaction rolls back without partial writes.
        var response = await PutBookingAsync(_bookingA, 999999, Day2, Day2.AddHours(3));
        var body = await response.Content.ReadAsStringAsync();
        var updated = await LoadBookingAsync(_bookingA);

        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(500));
            Assert.That(body, Does.Not.Contain("FOREIGN KEY").IgnoreCase);
            Assert.That(updated!.VehicleId, Is.EqualTo(_vehicle1));
            Assert.That(updated.FromDateTime, Is.EqualTo(Day1));
            Assert.That(updated.ToDateTime, Is.EqualTo(Day1.AddHours(3)));
            Assert.That(updated.Status, Is.EqualTo("Pending"));
        });
    }
}
