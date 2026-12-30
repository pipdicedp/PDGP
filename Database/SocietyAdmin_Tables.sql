/* ============================================================================
   Society Registration — STAGE OFFICERS
   ----------------------------------------------------------------------------
   Creates the four stage-officer logins needed to run the "Registration /
   Renewal of Society" workflow end to end. All accounts live in dbo.Officers
   with Department = 'Society Registration' (exactly the value
   RegistrationWorkflowConfig.SocietyDepartment compares against), so the
   workflow engine routes society applications to them.

       Username        Password        Designation          Stage
       ------------    ------------    -----------------    -----------------
       SOCDEO          Society@123     DEO                  Initial Scrutiny
       SOCMANAGER      Society@123     Manager              Verification
       SOCINSPECTION   Society@123     Inspection Officer   Inspection
       SOCGM           Society@123     GM                   Approval

   NOTE: there is NO SOCADMIN account any more (it was removed). Create a
   Society Admin login, if ever needed, from Officer > Officer Creation, or
   use an existing "Admin" designation to create the stage officers.

   The passwords are stored as ASP.NET Core Identity PasswordHasher hashes
   (same PasswordHasher<Officer> the login page verifies with), never plain
   text.

   Idempotent: each account is inserted only if its Username is not already
   present, so it is safe to run this script more than once.

   IMPORTANT: run this against the SAME database the app uses. The app's
   server/database come from InvestPuducherry/appsettings.json ->
   ConnectionStrings:DefaultConnection (currently Server=10.65.11.152,1433,
   Database=NewEODB, User Id=pipdic1). If you run the script on a different SQL Server the
   logins will exist there, but the app will still say "Invalid username or
   password." because it is looking in another database.

   Run against NewEODB (values from appsettings.json):
       sqlcmd -S "10.65.11.152,1433" -U pipdic1 -P "pipdic@123" -d NewEODB -C -i SocietyAdmin_Tables.sql

   Verify the accounts afterwards:
       SELECT Username, Department, Designation, IsLocked
       FROM dbo.Officers WHERE Username IN
       ('SOCDEO','SOCMANAGER','SOCINSPECTION','SOCGM');
   ============================================================================ */

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

/* ----------------------------------------------------------------------------
   1. Society Administrator — NOT seeded
   ----------------------------------------------------------------------------
   The SOCADMIN account was deliberately removed. If you need a Society Admin
   login later, create it from Officer > Officer Creation (the "Society Admin"
   designation is available), or uncomment and run:

   IF NOT EXISTS (SELECT 1 FROM dbo.Officers WHERE Username = 'SOCADMIN')
   BEGIN
       INSERT INTO dbo.Officers
           (Username, PasswordHash, FullName, Department, Designation, Email,
            IsLocked, FailedLoginAttempts, CreatedDate, CreatedBy)
       VALUES
           ('SOCADMIN',
            '<generate a hash for the password you want>',
            'Society Administrator',
            'Society Registration',
            'Society Admin',
            NULL,
            0, 0, SYSDATETIME(), 'system');
   END
   GO
   ---------------------------------------------------------------------------- */

/* ----------------------------------------------------------------------------
   2. Stage 1 — Initial Scrutiny (DEO)
   ---------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.Officers WHERE Username = 'SOCDEO')
BEGIN
    INSERT INTO dbo.Officers
        (Username, PasswordHash, FullName, Department, Designation, Email,
         IsLocked, FailedLoginAttempts, CreatedDate, CreatedBy)
    VALUES
        ('SOCDEO',
         'AQAAAAIAAYagAAAAECNhSWvKEpA2inn3at+VHslnaTGNeV7eaEpPUJu6lvq7FnOo3EWHW0ZGreUjj9g37A==',
         'Society Initial Scrutiny Officer',
         'Society Registration',
         'DEO',
         NULL,
         0, 0, SYSDATETIME(), 'system');
END
GO

/* ----------------------------------------------------------------------------
   3. Stage 2 — Verification (Manager)
   ---------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.Officers WHERE Username = 'SOCMANAGER')
BEGIN
    INSERT INTO dbo.Officers
        (Username, PasswordHash, FullName, Department, Designation, Email,
         IsLocked, FailedLoginAttempts, CreatedDate, CreatedBy)
    VALUES
        ('SOCMANAGER',
         'AQAAAAIAAYagAAAAELthhhgWPmm37psdL6DqGHFNoTy30TIYuMChstIYsV1vqW64crpEcNiBRYND28+qCQ==',
         'Society Verification Officer',
         'Society Registration',
         'Manager',
         NULL,
         0, 0, SYSDATETIME(), 'system');
END
GO

/* ----------------------------------------------------------------------------
   4. Stage 3 — Inspection (Inspection Officer)
   ---------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.Officers WHERE Username = 'SOCINSPECTION')
BEGIN
    INSERT INTO dbo.Officers
        (Username, PasswordHash, FullName, Department, Designation, Email,
         IsLocked, FailedLoginAttempts, CreatedDate, CreatedBy)
    VALUES
        ('SOCINSPECTION',
         'AQAAAAIAAYagAAAAELSZXAvmjpjoICuPmIQ/CHreEK6YKbYtzAY7KS+1thOdUcU53BqExfB6mdEUj08/mA==',
         'Society Inspection Officer',
         'Society Registration',
         'Inspection Officer',
         NULL,
         0, 0, SYSDATETIME(), 'system');
END
GO

/* ----------------------------------------------------------------------------
   5. Stage 4 — Approval (GM)
   ---------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.Officers WHERE Username = 'SOCGM')
BEGIN
    INSERT INTO dbo.Officers
        (Username, PasswordHash, FullName, Department, Designation, Email,
         IsLocked, FailedLoginAttempts, CreatedDate, CreatedBy)
    VALUES
        ('SOCGM',
         'AQAAAAIAAYagAAAAEOcrw+cRWmrh2186bOsOV7iJPD/D6heIc6Kh8GIJEjvAi+NtZu5AxQ18LlB72R2v/A==',
         'Society Approval Officer (GM)',
         'Society Registration',
         'GM',
         NULL,
         0, 0, SYSDATETIME(), 'system');
END
GO

/* ----------------------------------------------------------------------------
   6. Verification — list the society accounts after the script runs
   ---------------------------------------------------------------------------- */
SELECT OfficerId, Username, FullName, Department, Designation, IsLocked
FROM dbo.Officers
WHERE Department = 'Society Registration'
ORDER BY Designation, Username;
GO
