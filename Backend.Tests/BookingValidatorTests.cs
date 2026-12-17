using FluentValidation.Results;
using NUnit.Framework;
using Vehicle_Booking.Models;

namespace Vehicle_Booking.Tests;

[TestFixture]
public class BookingValidatorTests
{
    private BookingDtoValidator _validator = null!;

    [SetUp]
    public void SetUp() => _validator = new BookingDtoValidator();

    private static BookingDto Valid() => new()
    {
        UserId = 2,
        VehicleId = 1,
        FromDateTime = DateTime.UtcNow.AddDays(2),
        ToDateTime = DateTime.UtcNow.AddDays(3),
        Status = "Pending"
    };

    [Test]
    public void ValidBooking_PassesValidation() => Assert.That(_validator.Validate(Valid()).IsValid, Is.True);

    [Test]
    public void PastStart_FailsValidation()
    {
        var dto = Valid();
        dto.FromDateTime = DateTime.UtcNow.AddDays(-1);
        Assert.That(_validator.Validate(dto).IsValid, Is.False);
    }

    [Test]
    public void EndBeforeStart_FailsValidation()
    {
        var dto = Valid();
        dto.ToDateTime = dto.FromDateTime.AddHours(-1);
        Assert.That(_validator.Validate(dto).IsValid, Is.False);
    }

    [Test]
    public void InvalidStatus_FailsValidation()
    {
        var dto = Valid();
        dto.Status = "Unknown";
        Assert.That(_validator.Validate(dto).IsValid, Is.False);
    }

    [Test]
    public void ZeroIds_FailValidation()
    {
        var dto = Valid();
        dto.UserId = 0;
        dto.VehicleId = 0;
        var result = _validator.Validate(dto);
        Assert.That(result.Errors.Select(e => e.PropertyName), Does.Contain("UserId").And.Contain("VehicleId"));
    }

    [Test]
    public void AllowedStatuses_AreAccepted()
    {
        foreach (var status in new[] { "Pending", "Confirmed", "Cancelled", "Completed" })
        {
            var dto = Valid();
            dto.Status = status;
            Assert.That(_validator.Validate(dto).IsValid, Is.True, $"Status {status} should be valid");
        }
    }
}
