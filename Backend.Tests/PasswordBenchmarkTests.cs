using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using Vehicle_Booking.Services;

namespace Vehicle_Booking.Tests;

/// <summary>Local-only benchmark. No passwords, salts or hashes are printed.</summary>
[TestFixture]
[Category("Benchmark")]
public class PasswordBenchmarkTests
{
    private const string SamplePassword = "benchmark-password-not-a-secret";
    private const int Samples = 12;
    private const int Warmups = 3;

    [Test]
    public void MeasureWorkFactorCosts()
    {
        var hasher = new PasswordHasher();
        var legacy = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(SamplePassword)));
        var oldPbkdf2 = BuildPbkdf2(SamplePassword, PasswordHasher.LegacyIterations);
        var newPbkdf2 = BuildPbkdf2(SamplePassword, PasswordHasher.TargetIterations);

        for (var i = 0; i < Warmups; i++)
        {
            hasher.Hash(SamplePassword);
            hasher.Verify(SamplePassword, legacy);
            hasher.Verify(SamplePassword, oldPbkdf2);
            hasher.Verify(SamplePassword, newPbkdf2);
        }

        Print("hash_generation_600k", Measure(() => hasher.Hash(SamplePassword)));
        Print("verify_legacy_sha256", Measure(() => hasher.Verify(SamplePassword, legacy)));
        Print("verify_pbkdf2_100k", Measure(() => hasher.Verify(SamplePassword, oldPbkdf2)));
        Print("verify_pbkdf2_600k", Measure(() => hasher.Verify(SamplePassword, newPbkdf2)));
    }

    private static string BuildPbkdf2(string password, int iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
        return $"$pbkdf2-sha256${iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    private static double[] Measure(Func<object> action)
    {
        var samples = new double[Samples];
        for (var i = 0; i < Samples; i++)
        {
            var sw = Stopwatch.StartNew();
            _ = action();
            sw.Stop();
            samples[i] = sw.Elapsed.TotalMilliseconds;
        }
        return samples;
    }

    private static void Print(string name, double[] samples)
    {
        var sorted = samples.OrderBy(x => x).ToArray();
        var min = sorted[0];
        var median = sorted[sorted.Length / 2];
        var avg = samples.Average();
        var max = sorted[^1];
        TestContext.WriteLine($"BENCH {name} samples={samples.Length} min={min:F2}ms median={median:F2}ms avg={avg:F2}ms max={max:F2}ms");
    }
}
