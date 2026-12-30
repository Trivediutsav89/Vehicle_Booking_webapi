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
/// HTTP-level authorization tests for V-SEC-01: ordinary users may update only their own
/// Name/Email/Password through the restricted self-update DTO, while administrative updates
/// require the Admin role. Runs against the isolated SQL Server test database only.
/// </summary>
[TestFixture]
[Category("Integration")]
public class UserUpdateAuthorizationTests
{
    private const string Url = "http://127.0.0.1:5101";
    private const string Secret = "user-update-authz-test-signing-key-1234567890";
    private static Process? _server;
    private static HttpClient? _client;
    private string _connection = null!;
    private readonly List<int> _createdUserIds = new();
    private User _regular = null!;
    private User _other = null!;
    private User _admin = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _connection = Environment.GetEnvironmentVariable("VEHICLE_BOOKING_TEST_CONNECTION") ?? string.Empty;
        if (!_connection.Contains("vehicle_booking_security_test", StringComparison.OrdinalIgnoreCase))
            Assert.Ignore("Set VEHICLE_BOOKING_TEST_CONNECTION to the isolated test database for HTTP authz tests.");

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
        _createdUserIds.Clear();
        using var context = NewContext();
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var hasher = new PasswordHasher();
        _regular = NewUser($"regular-{suffix}@test.invalid", "User", hasher);
        _other = NewUser($"other-{suffix}@test.invalid", "User", hasher);
        _admin = NewUser($"admin-{suffix}@test.invalid", "Admin", hasher);
        context.Users.AddRange(_regular, _other, _admin);
        context.SaveChanges();
        _createdUserIds.AddRange(new[] { _regular.UserId, _other.UserId, _admin.UserId });
    }

    [TearDown]
    public void TearDown()
    {
        if (string.IsNullOrWhiteSpace(_connection) ||
            !_connection.Contains("vehicle_booking_security_test", StringComparison.OrdinalIgnoreCase)) return;
        using var context = NewContext();
        var rows = context.Users.Where(u => _createdUserIds.Contains(u.UserId)).ToList();
        context.Users.RemoveRange(rows);
        context.SaveChanges();
        _createdUserIds.Clear();
    }

    private static User NewUser(string email, string role, PasswordHasher hasher) => new()
    {
        Name = "Original Name",
        Email = email,
        PasswordHash = hasher.Hash("InitialPassword123"),
        Role = role,
        IsActive = true
    };

    private VehicleBookingContext NewContext() =>
        new(new DbContextOptionsBuilder<VehicleBookingContext>().UseSqlServer(_connection).Options);

    private string Token(User user)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JwtSettings:SecretKey"] = Secret,
            ["JwtSettings:Issuer"] = "VehicleBookingAPI",
            ["JwtSettings:Audience"] = "VehicleBookingClient",
            ["JwtSettings:ExpirationMinutes"] = "60"
        }).Build();
        IJwtService jwt = new JwtService(config, NullLogger<JwtService>.Instance);
        return jwt.GenerateJwtToken(user);
    }

    private static StringContent Json(object body) =>
        new(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");

    private async Task<HttpResponseMessage> PutAsync(string path, object body, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = Json(body);
        return await _client!.SendAsync(request);
    }

    private async Task<User?> LoadUserAsync(int id)
    {
        await using var context = NewContext();
        return await context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == id);
    }

    [Test]
    public async Task User_UpdatingOwnName_SucceedsWithoutChangingRoleOrActivation()
    {
        var response = await PutAsync("/api/User/me", new { name = "Renamed By Self", email = _regular.Email }, Token(_regular));
        var updated = await LoadUserAsync(_regular.UserId);

        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(200));
            Assert.That(updated!.Name, Is.EqualTo("Renamed By Self"));
            Assert.That(updated.Email, Is.EqualTo(_regular.Email));
            Assert.That(updated.Role, Is.EqualTo("User"));
            Assert.That(updated.IsActive, Is.True);
            Assert.That(updated.PasswordHash, Is.EqualTo(_regular.PasswordHash));
        });
    }

    [Test]
    public async Task User_UpdatingOwnEmail_SucceedsWithoutChangingRoleOrActivation()
    {
        var newEmail = $"changed-{Guid.NewGuid():N}@test.invalid";
        var response = await PutAsync("/api/User/me", new { name = _regular.Name, email = newEmail }, Token(_regular));
        var updated = await LoadUserAsync(_regular.UserId);

        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(200));
            Assert.That(updated!.Email, Is.EqualTo(newEmail));
            Assert.That(updated.Role, Is.EqualTo("User"));
            Assert.That(updated.IsActive, Is.True);
        });
    }

    [Test]
    public async Task User_AttemptingToChangeOwnRole_IsBlockedOnBothPaths()
    {
        // Extra 'role' field on the self-update path is ignored (no mass assignment).
        var self = await PutAsync("/api/User/me",
            new { name = _regular.Name, email = _regular.Email, role = "Admin" }, Token(_regular));

        // The admin route rejects a non-admin token outright.
        var adminRoute = await PutAsync($"/api/User/{_regular.UserId}",
            new UserDto
            {
                Name = _regular.Name, Email = _regular.Email,
                PasswordHash = "ignored-when-password-present", Password = "SomePassword123",
                Role = "Admin", IsActive = true
            }, Token(_regular));

        var updated = await LoadUserAsync(_regular.UserId);
        Assert.Multiple(() =>
        {
            Assert.That((int)self.StatusCode, Is.EqualTo(200));
            Assert.That((int)adminRoute.StatusCode, Is.EqualTo(403));
            Assert.That(updated!.Role, Is.EqualTo("User"));
        });
    }

    [Test]
    public async Task User_AttemptingToDeactivateSelf_IsBlockedOnBothPaths()
    {
        var self = await PutAsync("/api/User/me",
            new { name = _regular.Name, email = _regular.Email, isActive = false }, Token(_regular));

        var adminRoute = await PutAsync($"/api/User/{_regular.UserId}",
            new UserDto
            {
                Name = _regular.Name, Email = _regular.Email,
                PasswordHash = "ignored-when-password-present", Password = "SomePassword123",
                Role = "User", IsActive = false
            }, Token(_regular));

        var updated = await LoadUserAsync(_regular.UserId);
        Assert.Multiple(() =>
        {
            Assert.That((int)self.StatusCode, Is.EqualTo(200));
            Assert.That((int)adminRoute.StatusCode, Is.EqualTo(403));
            Assert.That(updated!.IsActive, Is.True);
        });
    }

    [Test]
    public async Task User_AttemptingToModifyAnotherAccount_IsForbiddenAndCannotSpoofUserId()
    {
        var otherBefore = await LoadUserAsync(_other.UserId);
        var forbidden = await PutAsync($"/api/User/{_other.UserId}",
            new UserDto
            {
                Name = "Hijacked Name", Email = "hijacked@test.invalid",
                PasswordHash = "ignored-when-password-present", Password = "SomePassword123",
                Role = "Admin", IsActive = false
            }, Token(_regular));

        // Sending another user's UserId to the self-update route does not select that user.
        var spoof = await PutAsync("/api/User/me",
            new { userId = _other.UserId, name = "Spoof Attempt", email = "spoof@test.invalid" }, Token(_regular));

        var otherAfter = await LoadUserAsync(_other.UserId);
        var selfAfter = await LoadUserAsync(_regular.UserId);
        Assert.Multiple(() =>
        {
            Assert.That((int)forbidden.StatusCode, Is.EqualTo(403));
            Assert.That((int)spoof.StatusCode, Is.EqualTo(200));
            Assert.That(otherAfter!.Name, Is.EqualTo(otherBefore!.Name));
            Assert.That(otherAfter.Email, Is.EqualTo(otherBefore.Email));
            Assert.That(otherAfter.Role, Is.EqualTo("User"));
            Assert.That(otherAfter.IsActive, Is.True);
            Assert.That(selfAfter!.Name, Is.EqualTo("Spoof Attempt"));
        });
    }

    [Test]
    public async Task Admin_AuthorizedAccountUpdate_SucceedsAndHashesPassword()
    {
        var newEmail = $"admin-updated-{Guid.NewGuid():N}@test.invalid";
        var response = await PutAsync($"/api/User/{_other.UserId}",
            new UserDto
            {
                Name = "Admin Updated Name", Email = newEmail,
                PasswordHash = "ignored-when-password-present", Password = "NewSecurePassword123",
                Role = "Driver", IsActive = false
            }, Token(_admin));
        var body = await response.Content.ReadAsStringAsync();
        var updated = await LoadUserAsync(_other.UserId);

        Assert.Multiple(() =>
        {
            Assert.That((int)response.StatusCode, Is.EqualTo(200));
            Assert.That(body, Does.Not.Contain("passwordHash").IgnoreCase);
            Assert.That(updated!.Name, Is.EqualTo("Admin Updated Name"));
            Assert.That(updated.Email, Is.EqualTo(newEmail));
            Assert.That(updated.Role, Is.EqualTo("Driver"));
            Assert.That(updated.IsActive, Is.False);
            Assert.That(new PasswordHasher().Verify("NewSecurePassword123", updated.PasswordHash), Is.True);
        });
    }
}
