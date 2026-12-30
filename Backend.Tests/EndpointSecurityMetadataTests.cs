using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NUnit.Framework;
using Vehicle_Booking.Controllers;
using Vehicle_Booking.Models;

namespace Vehicle_Booking.Tests;

[TestFixture]
public class EndpointSecurityMetadataTests
{
    [Test]
    public void LoginAndRegister_EnableAuthRateLimitPolicy()
    {
        foreach (var name in new[] { "Login", "Register" })
        {
            var method = typeof(AuthController).GetMethod(name)!;
            var attr = method.GetCustomAttribute<EnableRateLimitingAttribute>();
            Assert.That(attr, Is.Not.Null, $"{name} should be rate limited");
            Assert.That(attr!.PolicyName, Is.EqualTo("auth"));
        }
    }

    [Test]
    public void RefreshAndMe_DoNotUseAuthRateLimitPolicy()
    {
        foreach (var name in new[] { "RefreshToken", "GetCurrentUser" })
        {
            var method = typeof(AuthController).GetMethod(name)!;
            Assert.That(method.GetCustomAttribute<EnableRateLimitingAttribute>(), Is.Null);
        }
    }

    [Test]
    public void ResourceControllers_RequireAuthorization()
    {
        foreach (var type in new[] { typeof(UserController), typeof(VehicleController),
                     typeof(DriverController), typeof(BookingController), typeof(PaymentController) })
        {
            Assert.That(type.GetCustomAttribute<AuthorizeAttribute>(), Is.Not.Null, $"{type.Name} must require auth");
        }
    }

    [Test]
    public void AdminOnlyActions_HaveAdminRoleAttribute()
    {
        Assert.That(typeof(UserController).GetMethod("GetAllUsers")!.GetCustomAttribute<AuthorizeAttribute>()!.Roles, Is.EqualTo("Admin"));
        Assert.That(typeof(VehicleController).GetMethod("CreateVehicle")!.GetCustomAttribute<AuthorizeAttribute>()!.Roles, Is.EqualTo("Admin"));
        Assert.That(typeof(DriverController).GetMethod("DeleteDriver")!.GetCustomAttribute<AuthorizeAttribute>()!.Roles, Is.EqualTo("Admin"));
    }

    [Test]
    public void BookingAndPaymentActions_RelyOnOwnershipChecks()
    {
        var booking = typeof(BookingController).GetMethod("GetBookingById")!;
        var payment = typeof(PaymentController).GetMethod("GetPaymentById")!;
        Assert.That(booking.GetCustomAttribute<AuthorizeAttribute>()?.Roles, Is.Null);
        Assert.That(payment.GetCustomAttribute<AuthorizeAttribute>()?.Roles, Is.Null);
    }

    [Test]
    public void AdminUserUpdate_RequiresAdminRole_AndSelfUpdateUsesRestrictedDto()
    {
        var adminUpdate = typeof(UserController).GetMethod("UpdateUser")!;
        Assert.That(adminUpdate.GetCustomAttribute<AuthorizeAttribute>()?.Roles, Is.EqualTo("Admin"));

        var selfUpdate = typeof(UserController).GetMethod("UpdateOwnProfile")!;
        Assert.That(selfUpdate.GetParameters()[0].ParameterType, Is.EqualTo(typeof(SelfUpdateUserDto)));
        Assert.That(typeof(SelfUpdateUserDto).GetProperties().Select(p => p.Name),
            Is.EquivalentTo(new[] { "Name", "Email", "Password" }));
    }
}
