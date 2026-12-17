-- READ-ONLY diagnostic queries. No INSERT/UPDATE/DELETE/DDL.
SET NOCOUNT ON;
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
GO
PRINT 'Q1 vehicle list';
SELECT VehicleID, VehicleNumber, Type, Model, Capacity, RatePerKM, IsAvailable, ImageUrl FROM dbo.Vehicles;
GO
PRINT 'Q2 vehicle detail by PK';
SELECT VehicleID, VehicleNumber, Type, Model, Capacity, RatePerKM, IsAvailable, ImageUrl FROM dbo.Vehicles WHERE VehicleID = 1;
GO
PRINT 'Q3 vehicle filter';
SELECT VehicleID, VehicleNumber, Type, Model, Capacity, RatePerKM, IsAvailable, ImageUrl FROM dbo.Vehicles WHERE Type = N'SUV' AND IsAvailable = 1 AND Capacity >= 5;
GO
PRINT 'Q4 bookings admin list with include-style joins';
SELECT b.BookingID, b.UserID, b.VehicleID, b.FromDateTime, b.ToDateTime, b.Status, b.CreatedAt
FROM dbo.Bookings b
LEFT JOIN dbo.Users u ON b.UserID = u.UserID
LEFT JOIN dbo.Vehicles v ON b.VehicleID = v.VehicleID
LEFT JOIN dbo.Payments p ON p.BookingID = b.BookingID;
GO
PRINT 'Q5 bookings owner filter';
SELECT b.BookingID, b.UserID, b.VehicleID, b.FromDateTime, b.ToDateTime, b.Status, b.CreatedAt
FROM dbo.Bookings b WHERE b.UserID = 2;
GO
PRINT 'Q6 payments with booking navigation';
SELECT p.PaymentID, p.BookingID, p.Amount, p.PaymentDate, p.Status
FROM dbo.Payments p LEFT JOIN dbo.Bookings b ON p.BookingID = b.BookingID;
GO
SET STATISTICS IO OFF;
SET STATISTICS TIME OFF;
GO
