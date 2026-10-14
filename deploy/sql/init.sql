-- Create database if not exists
IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = 'TEEFUCKINGZEE')
BEGIN
    CREATE DATABASE TEEFUCKINGZEE;
END
GO