using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Vehicle_Booking.Models;
using Vehicle_Booking.Services;

namespace Vehicle_Booking.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize] // Require authentication for all endpoints
    public class UserController : ControllerBase
    {
        private readonly VehicleBookingContext context;
        private readonly IPasswordHasher passwordHasher;

        public UserController(VehicleBookingContext context, IPasswordHasher passwordHasher)
        {
            this.context = context;
            this.passwordHasher = passwordHasher;
        }

        // GET: api/User
        [HttpGet]
        [Authorize(Roles = "Admin")] // Only admins can view all users
        public async Task<ActionResult<List<UserResponseDto>>> GetAllUsers()
        {
            var users = await context.Users.AsNoTracking()
                .Select(u => new UserResponseDto
                {
                    UserId = u.UserId, Name = u.Name, Email = u.Email, Role = u.Role, IsActive = u.IsActive
                }).ToListAsync();
            return Ok(users);
        }

        // GET: api/User/5
        [HttpGet("{id}")]
        public async Task<ActionResult<UserResponseDto>> GetUserById(int id)
        {
            // Users can only view their own profile, admins can view any

            var currentUserId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "0");
            var currentUserRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

            if (currentUserId != id && currentUserRole != "Admin")
            {
                return Forbid();
            }

            var user = await context.Users.AsNoTracking()
                .Where(u => u.UserId == id)
                .Select(u => new UserResponseDto
                {
                    UserId = u.UserId, Name = u.Name, Email = u.Email, Role = u.Role, IsActive = u.IsActive
                }).FirstOrDefaultAsync();
            if (user == null)
            {
                return NotFound();
            }
            return Ok(user);
        }

        // POST: api/User
        [HttpPost]
        [Authorize(Roles = "Admin")] // Only admins can create users
        public async Task<ActionResult<UserResponseDto>> CreateUser(UserDto dto)
        {
            var password = string.IsNullOrWhiteSpace(dto.Password) ? dto.PasswordHash : dto.Password;
            if (string.IsNullOrWhiteSpace(password))
                return BadRequest(new { message = "A password is required." });

            var user = new User
            {
                Name = dto.Name,
                Email = dto.Email,
                PasswordHash = passwordHasher.Hash(password),
                Role = dto.Role,
                IsActive = dto.IsActive
            };
            await context.Users.AddAsync(user);
            await context.SaveChangesAsync();
            return Ok(new UserResponseDto
            {
                UserId = user.UserId, Name = user.Name, Email = user.Email, Role = user.Role, IsActive = user.IsActive
            });
        }

        // PUT: api/User/me — self-service profile update with a restricted DTO.
        // Role, IsActive, UserId and raw password hashes are not bindable on this path.
        [HttpPut("me")]
        public async Task<ActionResult<UserResponseDto>> UpdateOwnProfile(SelfUpdateUserDto dto)
        {
            var currentUserId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "0");
            if (currentUserId <= 0)
            {
                return Unauthorized();
            }

            var user = await context.Users.FindAsync(currentUserId);
            if (user == null)
            {
                return NotFound();
            }

            user.Name = dto.Name;
            user.Email = dto.Email;
            if (!string.IsNullOrWhiteSpace(dto.Password))
                user.PasswordHash = passwordHasher.Hash(dto.Password);
            await context.SaveChangesAsync();

            return Ok(new UserResponseDto
            {
                UserId = user.UserId, Name = user.Name, Email = user.Email, Role = user.Role, IsActive = user.IsActive
            });
        }

        // PUT: api/User/5 — explicit administrative update. Never callable by non-admins.
        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")] // Only admins can change another account or role/activation state
        public async Task<ActionResult<UserResponseDto>> UpdateUser(int id, UserDto dto)
        {
            var user = await context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound();
            }
            user.Name = dto.Name;
            user.Email = dto.Email;
            var password = string.IsNullOrWhiteSpace(dto.Password) ? dto.PasswordHash : dto.Password;
            if (!string.IsNullOrWhiteSpace(password))
                user.PasswordHash = passwordHasher.Hash(password);
            user.Role = dto.Role;
            user.IsActive = dto.IsActive;
            await context.SaveChangesAsync();
            return Ok(new UserResponseDto
            {
                UserId = user.UserId, Name = user.Name, Email = user.Email, Role = user.Role, IsActive = user.IsActive
            });
        }

        // DELETE: api/User/5
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")] // Only admins can delete users
        public async Task<ActionResult> DeleteUser(int id)
        {
            var user = await context.Users.FindAsync(id);
            if (user == null)
                return NotFound();

            // Check if user has any bookings
            var hasBookings = await context.Bookings.AnyAsync(b => b.UserId == id);
            if (hasBookings)
            {
                return BadRequest(new { message = "Cannot delete user with existing bookings. Please delete the bookings first." });
            }

            context.Users.Remove(user);
            await context.SaveChangesAsync();

            return NoContent();
        }
    }
}
