/* ============================================================================
   FOUR NAME SERVICES - SHARED OFFICER WORKFLOW COLUMNS
   ----------------------------------------------------------------------------
   Plugs the four name services into the shared Officer Workflow Engine
   (Initial Scrutiny -> Verification -> Inspection -> Approval):

       dbo.SocietyNameAvailabilities   - Name Availability of Societies
       dbo.FirmNameAvailabilities      - Name Availability of Firms
       dbo.SocietyNameChangeRequest    - Name Change of Society
       dbo.FirmNameChangeRequest       - Name Change of Firms

   Adds the 5 workflow fields from New-Service-Guide-Simple.md plus UserId:
       UserId            INT            NULL
       CurrentStage      VARCHAR(50)    NOT NULL DEFAULT 'Initial Scrutiny'
       AssignedOfficerId INT            NULL
       PaymentStatus     VARCHAR(20)    NOT NULL DEFAULT 'NotRequested'
       OfficerRemarks    NVARCHAR(1000) NULL
       ModifiedDate      DATETIME2      NULL

   Existing rows are normalised into the workflow (Pending -> Submitted,
   CurrentStage = 'Initial Scrutiny') so nothing disappears from the queue.

   Also ensures the legacy decision/remarks columns referenced by the models
   (ApprovedName, AdminRemarks, ApprovedBy, ApprovedOn) exist on all four
   tables, so this script is self-contained.

   Idempotent: safe to run more than once; no shared workflow tables touched.
   Run against NewEODB, e.g.:
       sqlcmd -S "10.65.11.152,1433" -U pipdic1 -P "pipdic@123" -d NewEODB -C -i NameServices_WorkflowColumns.sql
   ============================================================================ */

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

/* ----------------------------------------------------------------------------
   1. dbo.SocietyNameAvailabilities
   ---------------------------------------------------------------------------- */
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'ApprovedName') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities ADD ApprovedName NVARCHAR(200) NULL;
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'AdminRemarks') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities ADD AdminRemarks NVARCHAR(500) NULL;
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'ApprovedBy') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities ADD ApprovedBy NVARCHAR(100) NULL;
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'ApprovedOn') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities ADD ApprovedOn DATETIME2 NULL;
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'UserId') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities ADD UserId INT NULL;
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'CurrentStage') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities
        ADD CurrentStage VARCHAR(50) NOT NULL CONSTRAINT DF_SocNameAvail_CurrentStage DEFAULT ('Initial Scrutiny');
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'AssignedOfficerId') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities ADD AssignedOfficerId INT NULL;
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'PaymentStatus') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities
        ADD PaymentStatus VARCHAR(20) NOT NULL CONSTRAINT DF_SocNameAvail_PaymentStatus DEFAULT ('NotRequested');
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'OfficerRemarks') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities ADD OfficerRemarks NVARCHAR(1000) NULL;
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'ModifiedDate') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities ADD ModifiedDate DATETIME2 NULL;
GO
IF COL_LENGTH('dbo.SocietyNameAvailabilities', 'Status') IS NULL
    ALTER TABLE dbo.SocietyNameAvailabilities
        ADD Status VARCHAR(20) NOT NULL CONSTRAINT DF_SocNameAvail_Status DEFAULT ('Submitted');
GO
/* Keep the DB default aligned with the model's "Submitted" workflow status. */
DECLARE @socStatusDf NVARCHAR(128);
SELECT @socStatusDf = dc.name
FROM sys.default_constraints dc
INNER JOIN sys.columns c ON c.default_object_id = dc.object_id
WHERE dc.parent_object_id = OBJECT_ID('dbo.SocietyNameAvailabilities')
  AND c.name = 'Status';
IF @socStatusDf IS NOT NULL
    EXEC(N'ALTER TABLE dbo.SocietyNameAvailabilities DROP CONSTRAINT [' + @socStatusDf + N']');
ALTER TABLE dbo.SocietyNameAvailabilities
    ADD CONSTRAINT DF_SocNameAvail_Status DEFAULT ('Submitted') FOR Status;
GO
/* Legacy pending rows enter the 4-stage workflow. Decided rows stay decided. */
UPDATE dbo.SocietyNameAvailabilities
SET Status = 'Submitted'
WHERE Status IS NULL OR Status IN ('', 'Pending');
GO
UPDATE dbo.SocietyNameAvailabilities
SET CurrentStage = CASE WHEN Status = 'Approved' THEN 'Approved'
                        WHEN Status = 'Rejected' THEN 'Rejected'
                        ELSE 'Initial Scrutiny' END
WHERE Status IN ('Approved', 'Rejected') OR CurrentStage IS NULL OR CurrentStage = '';
GO

/* ----------------------------------------------------------------------------
   2. dbo.FirmNameAvailabilities
   ---------------------------------------------------------------------------- */
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'ApprovedName') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities ADD ApprovedName NVARCHAR(200) NULL;
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'AdminRemarks') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities ADD AdminRemarks NVARCHAR(500) NULL;
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'ApprovedBy') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities ADD ApprovedBy NVARCHAR(100) NULL;
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'ApprovedOn') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities ADD ApprovedOn DATETIME2 NULL;
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'UserId') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities ADD UserId INT NULL;
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'CurrentStage') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities
        ADD CurrentStage VARCHAR(50) NOT NULL CONSTRAINT DF_FirmNameAvail_CurrentStage DEFAULT ('Initial Scrutiny');
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'AssignedOfficerId') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities ADD AssignedOfficerId INT NULL;
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'PaymentStatus') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities
        ADD PaymentStatus VARCHAR(20) NOT NULL CONSTRAINT DF_FirmNameAvail_PaymentStatus DEFAULT ('NotRequested');
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'OfficerRemarks') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities ADD OfficerRemarks NVARCHAR(1000) NULL;
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'ModifiedDate') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities ADD ModifiedDate DATETIME2 NULL;
GO
IF COL_LENGTH('dbo.FirmNameAvailabilities', 'Status') IS NULL
    ALTER TABLE dbo.FirmNameAvailabilities
        ADD Status VARCHAR(20) NOT NULL CONSTRAINT DF_FirmNameAvail_Status DEFAULT ('Submitted');
GO
DECLARE @firmStatusDf NVARCHAR(128);
SELECT @firmStatusDf = dc.name
FROM sys.default_constraints dc
INNER JOIN sys.columns c ON c.default_object_id = dc.object_id
WHERE dc.parent_object_id = OBJECT_ID('dbo.FirmNameAvailabilities')
  AND c.name = 'Status';
IF @firmStatusDf IS NOT NULL
    EXEC(N'ALTER TABLE dbo.FirmNameAvailabilities DROP CONSTRAINT [' + @firmStatusDf + N']');
ALTER TABLE dbo.FirmNameAvailabilities
    ADD CONSTRAINT DF_FirmNameAvail_Status DEFAULT ('Submitted') FOR Status;
GO
UPDATE dbo.FirmNameAvailabilities
SET Status = 'Submitted'
WHERE Status IS NULL OR Status IN ('', 'Pending');
GO
UPDATE dbo.FirmNameAvailabilities
SET CurrentStage = CASE WHEN Status = 'Approved' THEN 'Approved'
                        WHEN Status = 'Rejected' THEN 'Rejected'
                        ELSE 'Initial Scrutiny' END
WHERE Status IN ('Approved', 'Rejected') OR CurrentStage IS NULL OR CurrentStage = '';
GO

/* ----------------------------------------------------------------------------
   3. dbo.SocietyNameChangeRequest
   ---------------------------------------------------------------------------- */
IF COL_LENGTH('dbo.SocietyNameChangeRequest', 'AdminRemarks') IS NULL
    ALTER TABLE dbo.SocietyNameChangeRequest ADD AdminRemarks NVARCHAR(500) NULL;
GO
IF COL_LENGTH('dbo.SocietyNameChangeRequest', 'UserId') IS NULL
    ALTER TABLE dbo.SocietyNameChangeRequest ADD UserId INT NULL;
GO
IF COL_LENGTH('dbo.SocietyNameChangeRequest', 'CurrentStage') IS NULL
    ALTER TABLE dbo.SocietyNameChangeRequest
        ADD CurrentStage VARCHAR(50) NOT NULL CONSTRAINT DF_SocNameChange_CurrentStage DEFAULT ('Initial Scrutiny');
GO
IF COL_LENGTH('dbo.SocietyNameChangeRequest', 'AssignedOfficerId') IS NULL
    ALTER TABLE dbo.SocietyNameChangeRequest ADD AssignedOfficerId INT NULL;
GO
IF COL_LENGTH('dbo.SocietyNameChangeRequest', 'PaymentStatus') IS NULL
    ALTER TABLE dbo.SocietyNameChangeRequest
        ADD PaymentStatus VARCHAR(20) NOT NULL CONSTRAINT DF_SocNameChange_PaymentStatus DEFAULT ('NotRequested');
GO
IF COL_LENGTH('dbo.SocietyNameChangeRequest', 'OfficerRemarks') IS NULL
    ALTER TABLE dbo.SocietyNameChangeRequest ADD OfficerRemarks NVARCHAR(1000) NULL;
GO
IF COL_LENGTH('dbo.SocietyNameChangeRequest', 'ModifiedDate') IS NULL
    ALTER TABLE dbo.SocietyNameChangeRequest ADD ModifiedDate DATETIME2 NULL;
GO
UPDATE dbo.SocietyNameChangeRequest
SET RequestStatus = 'Submitted'
WHERE RequestStatus IS NULL OR RequestStatus IN ('', 'Pending');
GO
UPDATE dbo.SocietyNameChangeRequest
SET CurrentStage = CASE WHEN RequestStatus = 'Approved' THEN 'Approved'
                        WHEN RequestStatus = 'Rejected' THEN 'Rejected'
                        ELSE 'Initial Scrutiny' END
WHERE RequestStatus IN ('Approved', 'Rejected') OR CurrentStage IS NULL OR CurrentStage = '';
GO

/* ----------------------------------------------------------------------------
   4. dbo.FirmNameChangeRequest
   ---------------------------------------------------------------------------- */
IF COL_LENGTH('dbo.FirmNameChangeRequest', 'AdminRemarks') IS NULL
    ALTER TABLE dbo.FirmNameChangeRequest ADD AdminRemarks NVARCHAR(500) NULL;
GO
IF COL_LENGTH('dbo.FirmNameChangeRequest', 'UserId') IS NULL
    ALTER TABLE dbo.FirmNameChangeRequest ADD UserId INT NULL;
GO
IF COL_LENGTH('dbo.FirmNameChangeRequest', 'CurrentStage') IS NULL
    ALTER TABLE dbo.FirmNameChangeRequest
        ADD CurrentStage VARCHAR(50) NOT NULL CONSTRAINT DF_FirmNameChange_CurrentStage DEFAULT ('Initial Scrutiny');
GO
IF COL_LENGTH('dbo.FirmNameChangeRequest', 'AssignedOfficerId') IS NULL
    ALTER TABLE dbo.FirmNameChangeRequest ADD AssignedOfficerId INT NULL;
GO
IF COL_LENGTH('dbo.FirmNameChangeRequest', 'PaymentStatus') IS NULL
    ALTER TABLE dbo.FirmNameChangeRequest
        ADD PaymentStatus VARCHAR(20) NOT NULL CONSTRAINT DF_FirmNameChange_PaymentStatus DEFAULT ('NotRequested');
GO
IF COL_LENGTH('dbo.FirmNameChangeRequest', 'OfficerRemarks') IS NULL
    ALTER TABLE dbo.FirmNameChangeRequest ADD OfficerRemarks NVARCHAR(1000) NULL;
GO
IF COL_LENGTH('dbo.FirmNameChangeRequest', 'ModifiedDate') IS NULL
    ALTER TABLE dbo.FirmNameChangeRequest ADD ModifiedDate DATETIME2 NULL;
GO
UPDATE dbo.FirmNameChangeRequest
SET RequestStatus = 'Submitted'
WHERE RequestStatus IS NULL OR RequestStatus IN ('', 'Pending');
GO
UPDATE dbo.FirmNameChangeRequest
SET CurrentStage = CASE WHEN RequestStatus = 'Approved' THEN 'Approved'
                        WHEN RequestStatus = 'Rejected' THEN 'Rejected'
                        ELSE 'Initial Scrutiny' END
WHERE RequestStatus IN ('Approved', 'Rejected') OR CurrentStage IS NULL OR CurrentStage = '';
GO

/* ----------------------------------------------------------------------------
   5. Verification
   ---------------------------------------------------------------------------- */
SELECT 'SocietyNameAvailabilities' AS [Table], COUNT(*) AS Rows,
       SUM(CASE WHEN Status = 'Submitted' THEN 1 ELSE 0 END) AS InWorkflow
FROM dbo.SocietyNameAvailabilities
UNION ALL SELECT 'FirmNameAvailabilities', COUNT(*),
       SUM(CASE WHEN Status = 'Submitted' THEN 1 ELSE 0 END)
FROM dbo.FirmNameAvailabilities
UNION ALL SELECT 'SocietyNameChangeRequest', COUNT(*),
       SUM(CASE WHEN RequestStatus = 'Submitted' THEN 1 ELSE 0 END)
FROM dbo.SocietyNameChangeRequest
UNION ALL SELECT 'FirmNameChangeRequest', COUNT(*),
       SUM(CASE WHEN RequestStatus = 'Submitted' THEN 1 ELSE 0 END)
FROM dbo.FirmNameChangeRequest;
GO
