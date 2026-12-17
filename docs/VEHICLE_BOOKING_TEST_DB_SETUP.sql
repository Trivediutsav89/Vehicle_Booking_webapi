-- ISOLATED TEST DATABASE SETUP — does NOT touch the existing vehicle_booking database.
-- Creates a separate database used only by integration tests. Safe to re-run.
IF DB_ID(N'vehicle_booking_security_test') IS NULL
BEGIN
    CREATE DATABASE vehicle_booking_security_test;
END
GO
USE vehicle_booking_security_test;
GO

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Users (
        UserID INT IDENTITY(1,1) PRIMARY KEY,
        Name NVARCHAR(100) NOT NULL,
        Email NVARCHAR(100) NOT NULL UNIQUE,
        PasswordHash NVARCHAR(255) NOT NULL,
        Role NVARCHAR(20) NOT NULL,
        IsActive BIT NOT NULL DEFAULT 1
    );
END
GO

IF OBJECT_ID(N'dbo.Vehicles', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Vehicles (
        VehicleID INT IDENTITY(1,1) PRIMARY KEY,
        VehicleNumber NVARCHAR(50) NOT NULL UNIQUE,
        Type NVARCHAR(50) NOT NULL,
        Model NVARCHAR(100) NOT NULL,
        Capacity INT NOT NULL,
        RatePerKM DECIMAL(10,2) NOT NULL,
        IsAvailable BIT NOT NULL DEFAULT 1,
        ImageUrl NVARCHAR(500) NULL
    );
END
GO

IF OBJECT_ID(N'dbo.Drivers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Drivers (
        DriverID INT IDENTITY(1,1) PRIMARY KEY,
        Name NVARCHAR(100) NOT NULL,
        Phone NVARCHAR(15) NOT NULL UNIQUE,
        AssignedVehicleID INT NULL UNIQUE REFERENCES dbo.Vehicles(VehicleID),
        IsActive BIT NOT NULL DEFAULT 1
    );
END
GO

IF OBJECT_ID(N'dbo.Bookings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Bookings (
        BookingID INT IDENTITY(1,1) PRIMARY KEY,
        UserID INT NOT NULL REFERENCES dbo.Users(UserID),
        VehicleID INT NOT NULL REFERENCES dbo.Vehicles(VehicleID),
        FromDateTime DATETIME NOT NULL,
        ToDateTime DATETIME NOT NULL,
        Status NVARCHAR(20) NOT NULL DEFAULT 'Pending',
        CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
    );
END
GO

IF OBJECT_ID(N'dbo.Payments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Payments (
        PaymentID INT IDENTITY(1,1) PRIMARY KEY,
        BookingID INT NOT NULL REFERENCES dbo.Bookings(BookingID),
        Amount DECIMAL(10,2) NOT NULL,
        PaymentDate DATETIME NOT NULL DEFAULT GETDATE(),
        Status NVARCHAR(20) NOT NULL DEFAULT 'Pending'
    );
END
GO

SELECT 'isolated test schema ready' AS Status;
GO
