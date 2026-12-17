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
/// Full HTTP pipeline tests: Kestrel -> JWT middleware -> authorization -> controller -> EF Core ->
/// SQL Server transaction -> sp_getapplock. Uses an isolated test database and cleans up only its own rows.
/// </summary>
[TestFixture]
[Category("Integration")]
public class HttpConcurrencyTests
{
    private const string Url = "http://127.0.0.1:5099";
    private const string Secret = "kestrel-integration-test-signing-key-1234567890";
    private static Process? _server;
    private static HttpClient? _client;
    private string _connection = null!;
    private readonly List<int> _bookingIds = new();
    private int _userId;
    private int _vehicleId;
    private int _otherVehicleId;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _connection = Environment.GetEnvironmentVariable("VEHICLE_BOOKING_TEST_CONNECTION") ?? string.Empty;
        if (!_connection.Contains("vehicle_booking_security_test", StringComparison.OrdinalIgnoreCase))
            Assert.Ignore("Set VEHICLE_BOOKING_TEST_CONNECTION to the isolated test database for Kestrel tests.");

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
        _bookingIds.Clear();
        using var context = NewContext();
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var user = new User
        {
            Name = "Kestrel Test User",
            Email = $"kestrel-{suffix}@test.invalid",
            PasswordHash = new PasswordHasher().Hash("unused-test-password"),
            Role = "Admin",
            IsActive = true
        };
        var vehicle = new Vehicle
        {
            VehicleNumber = $"TEST-{suffix}", Type = "Sedan", Model = "Test Model",
            Capacity = 4, RatePerKM = 10m, IsAvailable = true
        };
        context.Users.Add(user);
        context.Vehicles.Add(vehicle);
        context.SaveChanges();
        _userId = user.UserId;
        _vehicleId = vehicle.VehicleId;
        _otherVehicleId = 0;
    }

    [TearDown]
    public void TearDown()
    {
        using var context = NewContext();
        if (_bookingIds.Count > 0)
        {
            var rows = context.Bookings.Where(b => _bookingIds.Contains(b.BookingId)).ToList();
            context.Bookings.RemoveRange(rows);
        }
        var vehicle = context.Vehicles.Find(_vehicleId);
        if (vehicle != null) context.Vehicles.Remove(vehicle);
        if (_otherVehicleId != 0)
        {
            var otherVehicle = context.Vehicles.Find(_otherVehicleId);
            if (otherVehicle != null) context.Vehicles.Remove(otherVehicle);
        }
        var user = context.Users.Find(_userId);
        if (user != null) context.Users.Remove(user);
        context.SaveChanges();
        _bookingIds.Clear();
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
            UserId = _userId, Name = "Kestrel Test User", Email = $"kestrel-user-{_userId}@test.invalid",
            Role = "Admin", IsActive = true
        });
    }

    private static StringContent Body(int userId, int vehicleId, DateTime from, DateTime to) =>
        new(JsonConvert.SerializeObject(new BookingDto
        {
            UserId = userId, VehicleId = vehicleId, FromDateTime = from, ToDateTime = to, Status = "Pending"
        }), Encoding.UTF8, "application/json");

    private async Task<(HttpResponseMessage a, HttpResponseMessage b)> SendPairAsync(
        int vehicleA, int vehicleB, DateTime fromA, DateTime toA, DateTime fromB, DateTime toB)
    {
        // Non-blocking gate: both sends are created, then released together.
        // A blocking Barrier inside async methods deadlocks on the thread pool.
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> Send(int vehicle, DateTime from, DateTime to)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/booking");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token());
            request.Content = Body(_userId, vehicle, from, to);
            await gate.Task;
            return await _client!.SendAsync(request);
        }

        var first = Send(vehicleA, fromA, toA);
        var second = Send(vehicleB, fromB, toB);
        gate.SetResult(true);
        var results = await Task.WhenAll(first, second);
        return (results[0], results[1]);
    }

    private async Task CaptureIdsAsync(params HttpResponseMessage[] responses)
    {
        foreach (var response in responses)
        {
            if ((int)response.StatusCode != 200) continue;
            var body = await response.Content.ReadAsStringAsync();
            var booking = JsonConvert.DeserializeObject<Booking>(body);
            if (booking != null) _bookingIds.Add(booking.BookingId);
        }
    }

    private async Task<long> CountActiveOverlaps(int vehicle, DateTime from, DateTime to)
    {
        await using var context = NewContext();
        return await context.Bookings.AsNoTracking().CountAsync(b =>
            b.VehicleId == vehicle && b.Status != "Cancelled" && b.FromDateTime < to && b.ToDateTime > from);
    }

    private static void Report(string scenario, int codeA, int codeB, long overlaps)
    {
        TestContext.WriteLine($"HTTP_CONCURRENCY {scenario} statusA={codeA} statusB={codeB} activeOverlaps={overlaps}");
    }

    [Test]
    public async Task HttpOverlappingBookings_SameVehicle_OneSuccessOneConflict()
    {
        var from = new DateTime(2099, 4, 1, 9, 0, 0);
        var (a, b) = await SendPairAsync(_vehicleId, _vehicleId, from, from.AddHours(4), from.AddHours(1), from.AddHours(5));
        await CaptureIdsAsync(a, b);
        var overlaps = await CountActiveOverlaps(_vehicleId, from, from.AddHours(5));
        Report("same-overlap", (int)a.StatusCode, (int)b.StatusCode, overlaps);

        var codes = new[] { (int)a.StatusCode, (int)b.StatusCode };
        Assert.Multiple(() =>
        {
            Assert.That(codes.Count(c => c == 200), Is.EqualTo(1));
            Assert.That(codes.Count(c => c == 409), Is.EqualTo(1));
            Assert.That(codes.Count(c => c >= 500), Is.Zero);
            Assert.That(overlaps, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task HttpNonOverlappingBookings_SameVehicle_BothSucceed()
    {
        var from = new DateTime(2099, 5, 1, 9, 0, 0);
        var (a, b) = await SendPairAsync(_vehicleId, _vehicleId, from, from.AddHours(2), from.AddHours(3), from.AddHours(5));
        await CaptureIdsAsync(a, b);
        var overlaps = await CountActiveOverlaps(_vehicleId, from, from.AddHours(5));
        Report("same-nonoverlap", (int)a.StatusCode, (int)b.StatusCode, overlaps);
        Assert.Multiple(() =>
        {
            Assert.That((int)a.StatusCode, Is.EqualTo(200));
            Assert.That((int)b.StatusCode, Is.EqualTo(200));
            Assert.That(overlaps, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task HttpBookings_DifferentVehicles_BothSucceed()
    {
        using var context = NewContext();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var other = new Vehicle
        {
            VehicleNumber = $"TEST-{suffix}", Type = "SUV", Model = "Other Model",
            Capacity = 5, RatePerKM = 12m, IsAvailable = true
        };
        context.Vehicles.Add(other);
        context.SaveChanges();
        _otherVehicleId = other.VehicleId;

        var from = new DateTime(2099, 6, 1, 9, 0, 0);
        var (a, b) = await SendPairAsync(_vehicleId, other.VehicleId, from, from.AddHours(2), from, from.AddHours(2));
        await CaptureIdsAsync(a, b);
        Report("different-vehicles", (int)a.StatusCode, (int)b.StatusCode, 0);
        Assert.Multiple(() =>
        {
            Assert.That((int)a.StatusCode, Is.EqualTo(200));
            Assert.That((int)b.StatusCode, Is.EqualTo(200));
        });
    }
}
