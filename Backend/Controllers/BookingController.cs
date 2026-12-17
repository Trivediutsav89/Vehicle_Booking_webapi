using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;
using System.Data.Common;
using Vehicle_Booking.Models;

namespace Vehicle_Booking.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize] // Require authentication for all endpoints
    public class BookingController : ControllerBase
    {
        private readonly VehicleBookingContext context;

        public BookingController(VehicleBookingContext context)
        {
            this.context = context;
        }

        [HttpGet]
        public async Task<ActionResult<List<Booking>>> GetAllBookings()
        {
            // Users can only see their own bookings, admins can see all
            var currentUserId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "0");
            var currentUserRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

            // Navigation properties are [JsonIgnore], so these Include joins were never serialized.
            var query = context.Bookings.AsNoTracking().AsQueryable();

            if (currentUserRole != "Admin")
            {
                query = query.Where(b => b.UserId == currentUserId);
            }

            var data = await query.ToListAsync();
            return Ok(data);
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<Booking>> GetBookingById(int id)
        {
            var currentUserId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "0");
            var currentUserRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

            var booking = await context.Bookings
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.BookingId == id);

            if (booking == null)
            {
                return NotFound();
            }

            // Users can only view their own bookings, admins can view any
            if (booking.UserId != currentUserId && currentUserRole != "Admin")
            {
                return Forbid();
            }

            return Ok(booking);
        }

        [HttpPost]
        public async Task<ActionResult<Booking>> CreateBooking(BookingDto dto)
        {
            var currentUserId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "0");
            var currentUserRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

            // Users can only create bookings for themselves, admins can create for anyone
            if (dto.UserId != currentUserId && currentUserRole != "Admin")
            {
                return Forbid();
            }

            // Serialise check-and-insert per vehicle with a transaction-owned SQL Server application lock.
            // The lock is held until the transaction commits or is rolled back by 'await using'.
            await using var transaction = await context.Database.BeginTransactionAsync();
            try
            {
                var lockResult = await AcquireVehicleLockAsync(dto.VehicleId, transaction);
                if (lockResult < 0)
                    return Conflict(new { message = "Vehicle is currently being booked. Please retry." });

                var hasOverlap = await context.Bookings.AnyAsync(b =>
                    b.VehicleId == dto.VehicleId &&
                    b.Status != "Cancelled" &&
                    b.FromDateTime < dto.ToDateTime &&
                    b.ToDateTime > dto.FromDateTime);
                if (hasOverlap)
                    return Conflict(new { message = "Vehicle is already booked for the requested period." });

                var booking = new Booking
                {
                    UserId = dto.UserId,
                    VehicleId = dto.VehicleId,
                    FromDateTime = dto.FromDateTime,
                    ToDateTime = dto.ToDateTime,
                    Status = dto.Status
                };
                await context.Bookings.AddAsync(booking);
                await context.SaveChangesAsync();
                await transaction.CommitAsync();
                return Ok(booking);
            }
            catch (Exception)
            {
                // Never surface SQL details to the client; the transaction rolls back on dispose.
                return StatusCode(500, new { message = "Unable to create booking at this time." });
            }
        }

        private async Task<int> AcquireVehicleLockAsync(int vehicleId, IDbContextTransaction transaction)
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = "sp_getapplock";
            command.CommandType = CommandType.StoredProcedure;

            AddParameter(command, "@Resource", $"VehicleBooking:Vehicle:{vehicleId}");
            AddParameter(command, "@LockMode", "Exclusive");
            AddParameter(command, "@LockOwner", "Transaction");
            AddParameter(command, "@LockTimeout", 10_000);

            // sp_getapplock reports success/timeout through the procedure RETURN value, not an OUTPUT parameter.
            var returnValue = command.CreateParameter();
            returnValue.Direction = ParameterDirection.ReturnValue;
            returnValue.DbType = DbType.Int32;
            command.Parameters.Add(returnValue);

            await command.ExecuteNonQueryAsync();
            return returnValue.Value is null ? -999 : Convert.ToInt32(returnValue.Value);
        }

        private static void AddParameter(DbCommand command, string name, object value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        [HttpPut("{id}")]
        public async Task<ActionResult<Booking>> UpdateBooking(int id, BookingDto dto)
        {
            var currentUserId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "0");
            var currentUserRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

            var booking = await context.Bookings.FindAsync(id);
            if (booking == null)
            {
                return NotFound();
            }

            // Users can only update their own bookings, admins can update any
            if (booking.UserId != currentUserId && currentUserRole != "Admin")
            {
                return Forbid();
            }

            // Users can only update their own bookings, admins can update for anyone
            if (dto.UserId != currentUserId && currentUserRole != "Admin")
            {
                return Forbid();
            }

            booking.UserId = dto.UserId;
            booking.VehicleId = dto.VehicleId;
            booking.FromDateTime = dto.FromDateTime;
            booking.ToDateTime = dto.ToDateTime;
            booking.Status = dto.Status;
            context.Entry(booking).State = EntityState.Modified;
            try
            {
                await context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!context.Bookings.Any(e => e.BookingId == id))
                {
                    return NotFound();
                }
                throw;
            }
            return Ok(booking);
        }

        [HttpDelete("{id}")]
        public async Task<ActionResult> DeleteBooking(int id)
        {
            var currentUserId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "0");
            var currentUserRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

            var booking = await context.Bookings.FindAsync(id);
            if (booking == null)
            {
                return NotFound();
            }

            // Users can only delete their own bookings, admins can delete any
            if (booking.UserId != currentUserId && currentUserRole != "Admin")
            {
                return Forbid();
            }

            // Check if booking has any payments
            var hasPayments = await context.Payments.AnyAsync(p => p.BookingId == id);
            if (hasPayments)
            {
                return BadRequest(new { message = "Cannot delete booking with existing payments. Please delete the payments first." });
            }

            context.Bookings.Remove(booking);
            await context.SaveChangesAsync();

            return NoContent();
        }
    }
}
