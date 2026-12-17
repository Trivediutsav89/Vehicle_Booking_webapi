using Newtonsoft.Json;
using NUnit.Framework;
using Vehicle_Booking.Models;

namespace Vehicle_Booking.Tests;

[TestFixture]
public class SensitiveDataTests
{
    private static readonly JsonSerializerSettings Settings = new()
    {
        ReferenceLoopHandling = ReferenceLoopHandling.Ignore
    };

    private static string Serialize<T>(T value) => JsonConvert.SerializeObject(value, Settings).ToLowerInvariant();

    [Test]
    public void UserResponseDto_SerializesWithoutPasswordHash()
    {
        var json = Serialize(new UserResponseDto
        {
            UserId = 1, Name = "Ada", Email = "ada@example.invalid", Role = "User", IsActive = true
        });
        Assert.That(json, Does.Not.Contain("passwordhash"));
        Assert.That(json, Does.Contain("userid"));
    }

    [Test]
    public void AuthResponse_SerializesWithoutAuthenticationFields()
    {
        var response = new AuthResponse
        {
            Token = "token-placeholder",
            RefreshToken = "refresh-placeholder",
            ExpiresAt = DateTime.UtcNow.AddMinutes(60),
            User = new UserResponseDto { UserId = 2, Name = "User", Email = "u@example.invalid", Role = "User", IsActive = true }
        };
        var json = Serialize(response);
        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Not.Contain("passwordhash"));
            Assert.That(json, Does.Not.Contain("pbkdf2-sha256"));
        });
    }

    [Test]
    public void NestedUserObject_SerializesWithoutPasswordHash()
    {
        var json = Serialize(new { bookingId = 1, user = new UserResponseDto { UserId = 1, Name = "A", Email = "a@b.invalid", Role = "User", IsActive = true } });
        Assert.That(json, Does.Not.Contain("passwordhash"));
    }

    [Test]
    public void UserList_SerializesWithoutAnyStoredHashPattern()
    {
        var users = Enumerable.Range(1, 3).Select(i => new UserResponseDto
        {
            UserId = i, Name = $"U{i}", Email = $"u{i}@example.invalid", Role = "User", IsActive = true
        }).ToList();
        var json = Serialize(users);
        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Not.Contain("passwordhash"));
            Assert.That(json, Does.Not.Contain("sha256"));
            Assert.That(json, Does.Not.Contain("pbkdf2"));
        });
    }
}
