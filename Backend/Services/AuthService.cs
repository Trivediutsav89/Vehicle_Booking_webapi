using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Vehicle_Booking.Models;

namespace Vehicle_Booking.Services
{
    public interface IAuthService
    {
        Task<AuthResponse?> AuthenticateAsync(LoginRequest request);
        Task<AuthResponse?> RegisterAsync(RegisterRequest request);
        Task<bool> ChangePasswordAsync(int userId, ChangePasswordRequest request);
        Task<bool> ValidateUserAsync(string email, string password);
        string HashPassword(string password);
        bool VerifyPassword(string password, string hash);
    }

    public class AuthService : IAuthService
    {
        private readonly VehicleBookingContext _context;
        private readonly IJwtService _jwtService;
        private readonly ILogger<AuthService> _logger;
        private readonly IPasswordHasher _passwordHasher;

        public AuthService(VehicleBookingContext context, IJwtService jwtService,
            ILogger<AuthService> logger, IPasswordHasher passwordHasher)
        {
            _context = context;
            _jwtService = jwtService;
            _logger = logger;
            _passwordHasher = passwordHasher;
        }

        public async Task<AuthResponse?> AuthenticateAsync(LoginRequest request)
        {
            try
            {
                // Tracked so a successfully verified legacy hash can be upgraded and persisted.
                var user = await _context.Users
                    .FirstOrDefaultAsync(u => u.Email == request.Email && u.IsActive);

                if (user == null || !VerifyPassword(request.Password, user.PasswordHash))
                {
                    _logger.LogWarning("Authentication failed for email: {Email}", request.Email);
                    return null;
                }

                await UpgradeHashIfNeededAsync(user, request.Password);

                var token = _jwtService.GenerateJwtToken(user);
                var refreshToken = _jwtService.GenerateRefreshToken();

                // Store refresh token in database (you might want to create a separate table for this)
                // For now, we'll just return the tokens

                return new AuthResponse
                {
                    Token = token,
                    RefreshToken = refreshToken,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(60), // Match JWT expiration
                    User = new UserResponseDto
                    {
                        UserId = user.UserId,
                        Name = user.Name,
                        Email = user.Email,
                        Role = user.Role,
                        IsActive = user.IsActive
                    }
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during authentication for email: {Email}", request.Email);
                return null;
            }
        }

        public async Task<AuthResponse?> RegisterAsync(RegisterRequest request)
        {
            try
            {
                // Check if user already exists
                var existingUser = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
                if (existingUser != null)
                {
                    _logger.LogWarning("Registration failed: Email already exists: {Email}", request.Email);
                    return null;
                }

                var user = new User
                {
                    Name = request.Name,
                    Email = request.Email,
                    PasswordHash = HashPassword(request.Password),
                    Role = request.Role,
                    IsActive = true
                };

                await _context.Users.AddAsync(user);
                await _context.SaveChangesAsync();

                var token = _jwtService.GenerateJwtToken(user);
                var refreshToken = _jwtService.GenerateRefreshToken();

                return new AuthResponse
                {
                    Token = token,
                    RefreshToken = refreshToken,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(60),
                    User = new UserResponseDto
                    {
                        UserId = user.UserId,
                        Name = user.Name,
                        Email = user.Email,
                        Role = user.Role,
                        IsActive = user.IsActive
                    }
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during registration for email: {Email}", request.Email);
                return null;
            }
        }

        public async Task<bool> ChangePasswordAsync(int userId, ChangePasswordRequest request)
        {
            try
            {
                var user = await _context.Users.FindAsync(userId);
                if (user == null)
                    return false;

                if (!VerifyPassword(request.CurrentPassword, user.PasswordHash))
                    return false;

                user.PasswordHash = HashPassword(request.NewPassword);
                await _context.SaveChangesAsync();

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error changing password for user ID: {UserId}", userId);
                return false;
            }
        }

        public async Task<bool> ValidateUserAsync(string email, string password)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Email == email && u.IsActive);

            if (user == null || !VerifyPassword(password, user.PasswordHash)) return false;
            await UpgradeHashIfNeededAsync(user, password);
            return true;
        }

        public string HashPassword(string password) => _passwordHasher.Hash(password);

        public bool VerifyPassword(string password, string hash) => _passwordHasher.Verify(password, hash);

        private async Task UpgradeHashIfNeededAsync(User user, string password)
        {
            if (!_passwordHasher.NeedsUpgrade(user.PasswordHash)) return;

            var originalHash = user.PasswordHash;
            var upgradedHash = _passwordHasher.Hash(password);
            try
            {
                // Conditional update: if two logins race, only the first writer changes the row.
                // A request that read an older hash can never overwrite a newer one.
                var rows = await _context.Database.ExecuteSqlRawAsync(
                    "UPDATE dbo.Users SET PasswordHash = {1} WHERE UserID = {0} AND PasswordHash = {2}",
                    user.UserId, upgradedHash, originalHash);

                if (rows > 0) user.PasswordHash = upgradedHash;
            }
            catch (Exception ex)
            {
                // Authentication succeeded; a transient persistence failure must not lock the user out.
                // No password, salt or hash is logged.
                _logger.LogWarning(ex, "Could not persist password hash upgrade for user {UserId}", user.UserId);
            }
        }
    }
} 