using Microsoft.Extensions.Configuration;
using NUnit.Framework;
using Vehicle_Booking.Services;

namespace Vehicle_Booking.Tests;

[TestFixture]
public class JwtConfigurationTests
{
    private const string TestSecret = "test-only-signing-key-not-a-real-secret-123456";

    private static IConfiguration Config(string? secret = TestSecret, string? issuer = "VehicleBookingAPI",
        string? audience = "VehicleBookingClient", string? minutes = "60")
    {
        var values = new Dictionary<string, string?>
        {
            ["JwtSettings:Issuer"] = issuer,
            ["JwtSettings:Audience"] = audience,
            ["JwtSettings:ExpirationMinutes"] = minutes
        };
        if (secret is not null) values["JwtSettings:SecretKey"] = secret;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Test]
    public void ValidConfiguration_PassesValidation()
    {
        Assert.DoesNotThrow(() => JwtConfiguration.Validate(Config()));
    }

    [Test]
    public void MissingSecret_FailsFast()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => JwtConfiguration.Validate(Config(secret: null)));
        Assert.That(ex!.Message, Does.Not.Contain(TestSecret));
    }

    [Test]
    public void ShortSecret_FailsFast()
    {
        Assert.Throws<InvalidOperationException>(() => JwtConfiguration.Validate(Config(secret: "too-short")));
    }

    [Test]
    public void InvalidExpiration_FailsFast()
    {
        Assert.Throws<InvalidOperationException>(() => JwtConfiguration.Validate(Config(minutes: "0")));
    }
}
