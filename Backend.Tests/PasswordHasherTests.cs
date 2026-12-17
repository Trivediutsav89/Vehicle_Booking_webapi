using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using Vehicle_Booking.Services;

namespace Vehicle_Booking.Tests;

[TestFixture]
public class PasswordHasherTests
{
    private IPasswordHasher _hasher = null!;

    [SetUp]
    public void SetUp() => _hasher = new PasswordHasher();

    [Test]
    public void Hash_ProducesVersionedPbkdf2Format()
    {
        var stored = _hasher.Hash("correct horse battery");
        var parts = stored.Split('$');
        Assert.Multiple(() =>
        {
            Assert.That(parts, Has.Length.EqualTo(5));
            Assert.That(parts[1], Is.EqualTo("pbkdf2-sha256"));
            Assert.That(parts[2], Is.EqualTo(PasswordHasher.TargetIterations.ToString()));
            Assert.That(NeedsUpgrade(stored), Is.False);
        });
    }

    [Test]
    public void TwoUsersWithSamePassword_GetDifferentHashes()
    {
        var a = _hasher.Hash("same-password-123");
        var b = _hasher.Hash("same-password-123");
        Assert.That(a, Is.Not.EqualTo(b));
    }

    [Test]
    public void Verify_CorrectPassword_ReturnsTrue()
    {
        var stored = _hasher.Hash("my-secret-password");
        Assert.That(_hasher.Verify("my-secret-password", stored), Is.True);
    }

    [Test]
    public void Verify_WrongPassword_ReturnsFalse()
    {
        var stored = _hasher.Hash("my-secret-password");
        Assert.That(_hasher.Verify("wrong-password", stored), Is.False);
    }

    [Test]
    public void VerifyLegacy_ValidSha256Hash_ReturnsTrue()
    {
        var legacy = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("legacy-password")));
        Assert.That(_hasher.Verify("legacy-password", legacy), Is.True);
        Assert.That(NeedsUpgrade(legacy), Is.True);
    }

    [Test]
    public void VerifyLegacy_InvalidPassword_ReturnsFalse()
    {
        var legacy = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("legacy-password")));
        Assert.That(_hasher.Verify("not-the-password", legacy), Is.False);
    }

    [Test]
    public void Verify_MalformedHash_ReturnsFalse()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_hasher.Verify("anything", "$pbkdf2-sha256$not-a-number$abc$def"), Is.False);
            Assert.That(_hasher.Verify("anything", "$pbkdf2-sha256$100000$!!!not-base64!!!$AAAA"), Is.False);
            Assert.That(_hasher.Verify("anything", ""), Is.False);
        });
    }

    [Test]
    public void Verify_UpgradedHash_IsAcceptedAndNeverDowngraded()
    {
        var legacy = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("upgrade-me")));
        Assert.That(_hasher.Verify("upgrade-me", legacy), Is.True);

        var upgraded = _hasher.Hash("upgrade-me");
        Assert.That(_hasher.Verify("upgrade-me", upgraded), Is.True);
        Assert.That(upgraded, Does.StartWith("$pbkdf2-sha256$"));
        Assert.That(NeedsUpgrade(upgraded), Is.False);
    }

    [Test]
    public void IsLegacyFormat_DistinguishesFormats()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_hasher.IsLegacyFormat(Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("x")))), Is.True);
            Assert.That(_hasher.IsLegacyFormat(_hasher.Hash("x")), Is.False);
            Assert.That(_hasher.IsLegacyFormat(""), Is.False);
        });
    }

    [Test]
    public void OldPbkdf2Hash_StillVerifies_AndIsMarkedForUpgrade()
    {
        const string password = "old-work-factor-password";
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, PasswordHasher.LegacyIterations,
            HashAlgorithmName.SHA256, 32);
        var oldHash = $"$pbkdf2-sha256${PasswordHasher.LegacyIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";

        Assert.Multiple(() =>
        {
            Assert.That(_hasher.Verify(password, oldHash), Is.True);
            Assert.That(_hasher.GetIterations(oldHash), Is.EqualTo(PasswordHasher.LegacyIterations));
            Assert.That(NeedsUpgrade(oldHash), Is.True);
        });
    }

    [Test]
    public void UpgradedHash_UsesTargetWorkFactor_WithoutChangingPassword()
    {
        const string password = "same-password-through-upgrade";
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, PasswordHasher.LegacyIterations,
            HashAlgorithmName.SHA256, 32);
        var oldHash = $"$pbkdf2-sha256${PasswordHasher.LegacyIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";

        var newHash = _hasher.Hash(password);

        Assert.Multiple(() =>
        {
            Assert.That(_hasher.Verify(password, oldHash), Is.True);
            Assert.That(_hasher.Verify(password, newHash), Is.True);
            Assert.That(_hasher.GetIterations(newHash), Is.EqualTo(PasswordHasher.TargetIterations));
            Assert.That(NeedsUpgrade(newHash), Is.False);
        });
    }

    [Test]
    public void GetIterations_MalformedOrLegacy_ReturnsNull()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_hasher.GetIterations(Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("x")))), Is.Null);
            Assert.That(_hasher.GetIterations("$pbkdf2-sha256$bad$AAAA$BBBB"), Is.Null);
        });
    }

    private static bool NeedsUpgrade(string stored) => new PasswordHasher().NeedsUpgrade(stored);
}
