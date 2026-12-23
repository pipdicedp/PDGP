/* ============================================================================
   Name Change — ADMIN module
   ----------------------------------------------------------------------------
   1. Adds the administrator-review columns used by NameChangeAdminController
      to BOTH name-change tables (each service keeps its own table):
          dbo.SocietyNameChangeRequest
          dbo.FirmNameChangeRequest
      New column:
          AdminRemarks   NVARCHAR(500) NULL

      The decision itself re-uses the existing columns:
          RequestStatus  'Submitted' -> 'Approved' / 'Rejected'
          ModifiedBy     officer username who decided
          ModifiedOn     when the decision was made

   2. Creates the dedicated Name Change administrator officer account:
          Username     : NameChange
          Password     : NameChange@123
          Designation  : Name Change Admin
          Department   : Name Change

      The existing Name Availability administrator (Username: Society,
      Designation: "Name Availability Admin") can also review these queues,
      so this account is optional — delete the INSERT below if one shared
      login is preferred. The password is stored as an ASP.NET Core Identity
      PasswordHasher hash (same hasher as every other officer account).

   Idempotent: safe to run more than once.
   Run against NewEODB:
       sqlcmd -S "192.168.1.13,1433\SQLEXPRESS" -U pipdic -P pipdic@123 -d NewEODB -i NameChangeAdmin_Tables.sql
   ============================================================================ */

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

/* ----------------------------------------------------------------------------
   1a. Society name-change table
   ---------------------------------------------------------------------------- */
IF COLUMNPROPERTY(OBJECT_ID('dbo.SocietyNameChangeRequest'), 'AdminRemarks', 'ColumnId') IS NULL
    ALTER TABLE dbo.SocietyNameChangeRequest ADD AdminRemarks NVARCHAR(500) NULL;
GO

/* ----------------------------------------------------------------------------
   1b. Firm name-change table
   ---------------------------------------------------------------------------- */
IF COLUMNPROPERTY(OBJECT_ID('dbo.FirmNameChangeRequest'), 'AdminRemarks', 'ColumnId') IS NULL
    ALTER TABLE dbo.FirmNameChangeRequest ADD AdminRemarks NVARCHAR(500) NULL;
GO

/* ----------------------------------------------------------------------------
   2. Dedicated administrator account (Username: NameChange / Password: NameChange@123)
      PasswordHasher<Officer> hash of "NameChange@123".
   ---------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.Officers WHERE Username = 'NameChange')
BEGIN
    INSERT INTO dbo.Officers
        (Username, PasswordHash, FullName, Department, Designation, Email,
         IsLocked, FailedLoginAttempts, CreatedDate, CreatedBy)
    VALUES
        ('NameChange',
         'AQAAAAIAAYagAAAAEFIPUmF/+pTnw21Ozgx6xiEldkKdeltqM0dAFY0JGvcKD7m0pGPufXFtgVnT+aTKyA==',
         'Name Change Administrator',
         'Name Change',
         'Name Change Admin',
         NULL,
         0, 0, SYSDATETIME(), 'system');
END
GO
