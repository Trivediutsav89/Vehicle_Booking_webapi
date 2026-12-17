-- READ-ONLY comparison queries for the optimised access pattern.
SET NOCOUNT ON;
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
GO
PRINT 'Q4b bookings without unused navigation joins';
SELECT b.BookingID, b.UserID, b.VehicleID, b.FromDateTime, b.ToDateTime, b.Status, b.CreatedAt
FROM dbo.Bookings b;
GO
PRINT 'Q6b payments without unused ThenInclude joins';
SELECT p.PaymentID, p.BookingID, p.Amount, p.PaymentDate, p.Status
FROM dbo.Payments p;
GO
PRINT 'Q7 ownership scalar lookup via FK';
SELECT p.PaymentID, b.UserID AS BookingUserId
FROM dbo.Payments p JOIN dbo.Bookings b ON p.BookingID = b.BookingID
WHERE p.PaymentID = 1;
GO
SET STATISTICS IO OFF;
SET STATISTICS TIME OFF;
GO
