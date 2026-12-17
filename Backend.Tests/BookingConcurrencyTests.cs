using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Vehicle_Booking.Controllers;
using Vehicle_Booking.Models;
using Vehicle_Booking.Services;

namespace Vehicle_Booking.Tests;

/// <summary>
/// Controller-level SQL Server concurrency tests using the isolated test database.
/// Creates its own user and vehicles; deletes only rows created by the test.
/// </summary>
[TestFixture]
[Category("Integration")]
public class BookingConcurrencyTests
{
    private string _connection = null!;
    private int _userId;
    private int _vehicle1;
    private int _vehicle2;
    private readonly List<int> _createdBookingIds = new();

    [SetUp]
    public void SetUp()
    {
        _connection = Environment.GetEnvironmentVariable("VEHICLE_BOOKING_TEST_CONNECTION") ?? string.Empty;
        if (!_connection.Contains("vehicle_booking_security_test", StringComparison.OrdinalIgnoreCase))
            Assert.Ignore("Set VEHICLE_BOOKING_TEST_CONNECTION to the isolated test database.");
        _createdBookingIds.Clear();

        using var context = NewContext();
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var user = new User
        {
            Name = "Concurrency Test User", Email = $"concurrency-{suffix}@test.invalid",
            PasswordHash = new PasswordHasher().Hash("unused-test-password"), Role = "Admin", IsActive = true
        };
        var first = NewVehicle($"TEST-{suffix}-1");
        var second = NewVehicle($"TEST-{suffix}-2");
        context.Users.Add(user);
        context.Vehicles.AddRange(first, second);
        context.SaveChanges();
        _userId = user.UserId;
        _vehicle1 = first.VehicleId;
        _vehicle2 = second.VehicleId;
    }

    private static Vehicle NewVehicle(string number) => new()
    {
        VehicleNumber = number, Type = "Sedan", Model = "Concurrency Test", Capacity = 4,
        RatePerKM = 10m, IsAvailable = true
    };

    [TearDown]
    public void TearDown()
    {
        if (string.IsNullOrWhiteSpace(_connection) ||
            !_connection.Contains("vehicle_booking_security_test", StringComparison.OrdinalIgnoreCase)) return;
        using var context = NewContext();
        if (_createdBookingIds.Count > 0)
        {
            var rows = context.Bookings.Where(b => _createdBookingIds.Contains(b.BookingId)).ToList();
            context.Bookings.RemoveRange(rows);
        }
        var v1 = context.Vehicles.Find(_vehicle1);
        if (v1 != null) context.Vehicles.Remove(v1);
        var v2 = context.Vehicles.Find(_vehicle2);
        if (v2 != null) context.Vehicles.Remove(v2);
        var user = context.Users.Find(_userId);
        if (user != null) context.Users.Remove(user);
        context.SaveChanges();
        _createdBookingIds.Clear();
    }

    private VehicleBookingContext NewContext() =>
        new(new DbContextOptionsBuilder<VehicleBookingContext>().UseSqlServer(_connection).Options);

    private BookingController NewController()
    {
        var controller = new BookingController(NewContext());
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString()),
            new Claim(ClaimTypes.Role, "Admin"),
            new Claim(ClaimTypes.Email, "integration@example.invalid")
        }, "TestAuth");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    private BookingDto Dto(int vehicleId, DateTime from, DateTime to) => new()
    {
        UserId = _userId, VehicleId = vehicleId, FromDateTime = from, ToDateTime = to, Status = "Pending"
    };

    private void Capture(params ActionResult<Booking>[] results)
    {
        foreach (var result in results)
            if (result.Result is OkObjectResult { Value: Booking created }) _createdBookingIds.Add(created.BookingId);
    }

    [Test]
    public async Task ConcurrentOverlappingBookings_AtMostOneSucceeds()
    {
        var from = new DateTime(2099, 1, 1, 9, 0, 0);
        var to = from.AddHours(4);
        var results = await Task.WhenAll(
            NewController().CreateBooking(Dto(_vehicle1, from, to)),
            NewController().CreateBooking(Dto(_vehicle1, from.AddHours(1), to.AddHours(1))));
        Capture(results);

        var successCount = results.Count(r => r.Result is OkObjectResult);
        var conflictCount = results.Count(r => r.Result is ConflictObjectResult);
        var unexpected = results.Count(r => r.Result is not OkObjectResult and not ConflictObjectResult);
        TestContext.WriteLine($"success={successCount}, conflict={conflictCount}, unexpected={unexpected}");
        Assert.Multiple(() =>
        {
            Assert.That(successCount, Is.EqualTo(1));
            Assert.That(conflictCount, Is.EqualTo(1));
            Assert.That(unexpected, Is.Zero);
        });
    }

    [Test]
    public async Task ConcurrentNonOverlappingBookings_OnSameVehicle_BothSucceed()
    {
        var from = new DateTime(2099, 2, 1, 9, 0, 0);
        var results = await Task.WhenAll(
            NewController().CreateBooking(Dto(_vehicle1, from, from.AddHours(2))),
            NewController().CreateBooking(Dto(_vehicle1, from.AddHours(3), from.AddHours(5))));
        Capture(results);
        Assert.That(results.Count(r => r.Result is OkObjectResult), Is.EqualTo(2));
    }

    [Test]
    public async Task ConcurrentBookings_ForDifferentVehicles_BothSucceed()
    {
        var from = new DateTime(2099, 3, 1, 9, 0, 0);
        var results = await Task.WhenAll(
            NewController().CreateBooking(Dto(_vehicle1, from, from.AddHours(2))),
            NewController().CreateBooking(Dto(_vehicle2, from, from.AddHours(2))));
        Capture(results);
        Assert.That(results.Count(r => r.Result is OkObjectResult), Is.EqualTo(2));
    }
}
