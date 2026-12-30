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

   2. Removes the retired "NameChange" administrator officer account.
      The four name services are worked ONLY by the four Society
      Registration stage officers seeded by SocietyAdmin_Tables.sql:
          SOCDEO / SOCMANAGER / SOCINSPECTION / SOCGM  (password Society@123)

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
   2. Remove the retired "NameChange" administrator login (if it was seeded by
      an earlier version of this script). Only the four SOC* stage logins
      from SocietyAdmin_Tables.sql may open the four name-service queues.
   ---------------------------------------------------------------------------- */
DELETE FROM dbo.Officers WHERE Username = 'NameChange';
GO
