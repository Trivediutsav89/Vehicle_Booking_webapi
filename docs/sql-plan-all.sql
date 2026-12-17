SET SHOWPLAN_ALL ON
GO
SELECT VehicleID FROM dbo.Vehicles WHERE Type = N'SUV' AND IsAvailable = 1 AND Capacity >= 5;
GO
SELECT b.BookingID FROM dbo.Bookings b LEFT JOIN dbo.Users u ON b.UserID=u.UserID LEFT JOIN dbo.Vehicles v ON b.VehicleID=v.VehicleID LEFT JOIN dbo.Payments p ON p.BookingID=b.BookingID;
GO
