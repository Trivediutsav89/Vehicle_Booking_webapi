-- RECOMMENDED ONLY — DO NOT EXECUTE ON THE EXISTING DATABASE.
-- These indexes support the booking overlap query and ownership filters at scale.
-- Estimated plans showed clustered index scans and nested loops on these FK columns.
-- Apply only after review and on a tested copy of the schema.

USE vehicle_booking;
GO

-- Supports: overlap check by vehicle, and bookings-by-vehicle reads.
CREATE INDEX IX_Bookings_VehicleId_Period
    ON dbo.Bookings (VehicleId, FromDateTime, ToDateTime)
    INCLUDE (Status, UserId);
GO

-- Supports: per-user booking listings and ownership checks.
CREATE INDEX IX_Bookings_UserId
    ON dbo.Bookings (UserId)
    INCLUDE (VehicleId, FromDateTime, ToDateTime, Status);
GO

-- Supports: payment ownership lookup through the booking FK.
CREATE INDEX IX_Payments_BookingId
    ON dbo.Payments (BookingId)
    INCLUDE (Amount, Status, PaymentDate);
GO

-- Supports: vehicle filtering by type/availability.
CREATE INDEX IX_Vehicles_Type_Available
    ON dbo.Vehicles (Type, IsAvailable)
    INCLUDE (Capacity, RatePerKM, Model);
GO
