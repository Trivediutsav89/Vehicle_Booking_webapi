using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using NUnit.Framework;
using Vehicle_Booking.Models;
using Vehicle_Booking.Services;

namespace Vehicle_Booking.Tests;

/// <summary>Real SQL Server integration tests for the login-time password hash upgrade path.</summary>
[TestFixture]
[Category("Integration")]
public class LegacyPasswordMigrationTests
{
    private const string TestPassword = "Legacy-Test-Password-123";
    private const string WrongPassword = "Definitely-Not-The-Password";
    private string _connection = null!;
    private IPasswordHasher _hasher = null!;
    private readonly List<int> _createdUserIds = new();

    [SetUp]
    public void SetUp()
    {
        _connection = Environment.GetEnvironmentVariable("VEHICLE_BOOKING_TEST_CONNECTION") ?? string.Empty;
        if (!_connection.Contains("vehicle_booking_security_test", StringComparison.OrdinalIgnoreCase))
            Assert.Ignore("Set VEHICLE_BOOKING_TEST_CONNECTION to the isolated vehicle_booking_security_test database.");
        _hasher = new PasswordHasher();
    }

    [TearDown]
    public void TearDown()
    {
        if (_createdUserIds.Count == 0) return;
        using var context = NewContext();
        var rows = context.Users.Where(u => _createdUserIds.Contains(u.UserId)).ToList();
        context.Users.RemoveRange(rows);
        context.SaveChanges();
        _createdUserIds.Clear();
    }

    private VehicleBookingContext NewContext() =>
        new(new DbContextOptionsBuilder<VehicleBookingContext>().UseSqlServer(_connection).Options);

    private AuthService NewAuthService(VehicleBookingContext context)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JwtSettings:SecretKey"] = "test-only-signing-key-for-integration-tests-123456",
            ["JwtSettings:Issuer"] = "VehicleBookingAPI",
            ["JwtSettings:Audience"] = "VehicleBookingClient",
            ["JwtSettings:ExpirationMinutes"] = "60"
        }).Build();
        IJwtService jwt = new JwtService(config, NullLogger<JwtService>.Instance);
        return new AuthService(context, jwt, NullLogger<AuthService>.Instance, _hasher);
    }

    private int CreateUser(string storedHash)
    {
        using var context = NewContext();
        var user = new User
        {
            Name = "Migration Test User",
            Email = $"migration-{Guid.NewGuid():N}@test.invalid",
            PasswordHash = storedHash,
            Role = "User",
            IsActive = true
        };
        context.Users.Add(user);
        context.SaveChanges();
        _createdUserIds.Add(user.UserId);
        return user.UserId;
    }

    private string ReadHash(int userId)
    {
        using var context = NewContext();
        return context.Users.AsNoTracking().Single(u => u.UserId == userId).PasswordHash;
    }

    private static string LegacyHash(string password) =>
        Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(password)));

    private static string OldPbkdf2Hash(string password)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var key = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(password, salt,
            PasswordHasher.LegacyIterations, System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
        return $"$pbkdf2-sha256${PasswordHasher.LegacyIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    [Test]
    public async Task LegacySha256Login_UpgradesStoredDatabaseHash()
    {
        var userId = CreateUser(LegacyHash(TestPassword));
        var original = ReadHash(userId);
        using var context = NewContext();
        var service = NewAuthService(context);

        var response = await service.AuthenticateAsync(new LoginRequest { Email = context.Users.Find(userId)!.Email, Password = TestPassword });
        Assert.That(response, Is.Not.Null);

        var upgraded = ReadHash(userId);
        TestContext.WriteLine($"LEGACY_MIGRATION before_format=sha256 after_prefix={upgraded.Split('$')[1]} after_iterations={_hasher.GetIterations(upgraded)}");
        Assert.Multiple(() =>
        {
            Assert.That(upgraded, Is.Not.EqualTo(original));
            Assert.That(upgraded, Does.StartWith("$pbkdf2-sha256$"));
            Assert.That(_hasher.GetIterations(upgraded), Is.EqualTo(PasswordHasher.TargetIterations));
            Assert.That(_hasher.Verify(TestPassword, upgraded), Is.True);
            Assert.That(JsonConvert.SerializeObject(response).ToLowerInvariant(), Does.Not.Contain("passwordhash"));
        });

        var wrong = await service.AuthenticateAsync(new LoginRequest { Email = context.Users.Find(userId)!.Email, Password = WrongPassword });
        Assert.That(wrong, Is.Null);
        Assert.That(ReadHash(userId), Is.EqualTo(upgraded), "invalid login must not modify the hash");

        var second = await service.AuthenticateAsync(new LoginRequest { Email = context.Users.Find(userId)!.Email, Password = TestPassword });
        Assert.That(second, Is.Not.Null);
        Assert.That(ReadHash(userId), Is.EqualTo(upgraded), "already-current hash must not be rehashed");
    }

    [Test]
    public async Task OldPbkdf2Login_UpgradesToTargetWorkFactor()
    {
        var userId = CreateUser(OldPbkdf2Hash(TestPassword));
        using var context = NewContext();
        var service = NewAuthService(context);
        var email = context.Users.Find(userId)!.Email;

        var response = await service.AuthenticateAsync(new LoginRequest { Email = email, Password = TestPassword });
        Assert.That(response, Is.Not.Null);
        var upgraded = ReadHash(userId);

        Assert.Multiple(() =>
        {
            Assert.That(_hasher.GetIterations(upgraded), Is.EqualTo(PasswordHasher.TargetIterations));
            Assert.That(_hasher.Verify(TestPassword, upgraded), Is.True);
            Assert.That(_hasher.GetIterations(upgraded), Is.GreaterThan(PasswordHasher.LegacyIterations));
        });
    }

    [Test]
    public async Task ConcurrentLogins_DoNotOverwriteNewerHash()
    {
        var userId = CreateUser(LegacyHash(TestPassword));
        string email;
        using (var lookup = NewContext()) email = lookup.Users.Find(userId)!.Email;

        // Separate DbContext instances: EF Core contexts are not thread-safe.
        using var firstContext = NewContext();
        using var secondContext = NewContext();
        var firstService = NewAuthService(firstContext);
        var secondService = NewAuthService(secondContext);

        var responses = await Task.WhenAll(
            firstService.AuthenticateAsync(new LoginRequest { Email = email, Password = TestPassword }),
            secondService.AuthenticateAsync(new LoginRequest { Email = email, Password = TestPassword }));

        var finalHash = ReadHash(userId);
        Assert.Multiple(() =>
        {
            Assert.That(responses.All(r => r is not null), Is.True);
            Assert.That(finalHash, Does.StartWith("$pbkdf2-sha256$"));
            Assert.That(_hasher.GetIterations(finalHash), Is.EqualTo(PasswordHasher.TargetIterations));
            Assert.That(_hasher.Verify(TestPassword, finalHash), Is.True);
        });
    }
}
