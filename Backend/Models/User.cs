using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using System.ComponentModel.DataAnnotations;

namespace Vehicle_Booking.Models
{
    public partial class User
    {
        public int UserId { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = null!;

        [Required, EmailAddress]
        public string Email { get; set; } = null!;

        [Required, MinLength(6)]
        public string PasswordHash { get; set; } = null!;

        [Required]
        public string Role { get; set; } = null!;

        public bool IsActive { get; set; }

        [JsonIgnore]
        public virtual ICollection<Booking> Bookings { get; set; } = new List<Booking>();
    }

    /// <summary>Input DTO for admin user create/update. Accepts a password in either field;
    /// the server always hashes it before persistence. Prefer <see cref="Password"/> for new clients.</summary>
    public class UserDto
    {
        public string Name { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string PasswordHash { get; set; } = null!;
        public string? Password { get; set; }
        public string Role { get; set; } = null!;
        public bool IsActive { get; set; }
    }

    /// <summary>
    /// Dedicated self-service profile update DTO. Deliberately exposes only fields an
    /// ordinary user may modify: no Role, IsActive, UserId or raw PasswordHash field.
    /// This prevents mass-assignment privilege escalation on the self-update path.
    /// </summary>
    public class SelfUpdateUserDto
    {
        public string Name { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string? Password { get; set; }
    }

    /// <summary>Explicit response DTO. Deliberately has no authentication fields.</summary>
    public class UserResponseDto
    {
        public int UserId { get; set; }
        public string Name { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string Role { get; set; } = null!;
        public bool IsActive { get; set; }
    }
}
