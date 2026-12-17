using Microsoft.Extensions.Configuration;

namespace Vehicle_Booking.Services;

/// <summary>
/// Fail-fast validation of JWT configuration. Never logs or returns the secret value.
/// Supply the secret at runtime, e.g. JwtSettings__SecretKey environment variable.
/// </summary>
public static class JwtConfiguration
{
    public const string SectionName = "JwtSettings";
    public const int MinimumSecretLength = 32;

    public static void Validate(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(SectionName);
        var secret = section["SecretKey"];

        if (string.IsNullOrWhiteSpace(secret) || secret.Length < MinimumSecretLength)
            throw new InvalidOperationException(
                $"JWT signing key is missing or shorter than {MinimumSecretLength} characters. " +
                "Provide it through configuration (for example the JwtSettings__SecretKey environment variable).");

        if (string.IsNullOrWhiteSpace(section["Issuer"]))
            throw new InvalidOperationException("JWT Issuer is not configured.");

        if (string.IsNullOrWhiteSpace(section["Audience"]))
            throw new InvalidOperationException("JWT Audience is not configured.");

        if (!int.TryParse(section["ExpirationMinutes"], out var minutes) || minutes <= 0)
            throw new InvalidOperationException("JWT ExpirationMinutes must be a positive integer.");
    }
}
