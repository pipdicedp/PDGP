# Four Name Services — Shared Officer Workflow

This branch adds the complete citizen + officer workflow for the four name services on top of `master`:

1. **Name Availability of Societies** (`NameAvailabilityController`, table `SocietyNameAvailabilities`)
2. **Name Availability of Firms** (`NameAvailabilityFirmController`, table `FirmNameAvailabilities`)
3. **Name Change of Society** (`SocietyNameChangeController`, table `SocietyNameChangeRequest`)
4. **Name Change of Firms** (`FirmNameChangeController`, table `FirmNameChangeRequest`)

> **Fire NOC is intentionally NOT included** in this change.

---

## 1. Workflow Overview

All four services plug into the existing shared `WorkflowEngineService<TApp>` (`IWorkflowApplication`):

- **Stages:** `Initial Scrutiny` → `Verification` → `Inspection` → `Approval`
- **Statuses:** `Submitted` (in workflow) → `Approved` / `Rejected`, or `ReturnedToApplicant` (citizen can edit & resubmit via `ResubmitAsync` back to the same stage/officer).
- **No payment step:** these four services do not charge an inspection fee (`requirePaymentAtInspection: false`, `ViewBag.HidePayment = true`).
- **Decided applications are read-only:** `HideFinalActions` / `HideReturnToApplicant` hide decision buttons once `Status != "Submitted"`.
- **No self-designation forwarding:** officers cannot forward to their own designation (`NameServiceWorkflowController` filters the dropdown and rejects matching POSTs).
- **Name Availability approval:** at the `Approval` stage (GM), the officer must pick exactly one of the applicant's proposed names; it is stored in `ApprovedName`.

### Citizen side
- `Create` → saves with `Status = "Submitted"`, `CurrentStage = "Initial Scrutiny"` and redirects to `Index` (My Applications).
- `Index` lists only the logged-in citizen's own applications (`UserId`, with `CreatedBy` fallback on Name Change tables for legacy rows).
- `Details` shows `_RegistrationProgress` + workflow history (`WorkflowHistories`).
- `Edit` (GET/POST) is allowed only when `Status == "ReturnedToApplicant"`; resubmission returns the application to the same stage and officer.

### Officer side
- **Login:** `Account/OfficerLogin`. Officers in department `Society Registration` land on `Officer/Index` → `SharedQueue`.
  - Their queue combines Society Registration/Renewal applications (existing behaviour) **plus** the four name services at their own stage.
- **Menus:** `OfficerMenuProvider.GetMenuForDesignation(designation, department)` adds four register links for Society Registration stage designations (`DEO`, `Manager`, `Inspection Officer`, `GM`):
  - Name Availability of Society → `NameAvailabilityAdmin/Society`
  - Name Availability of Firms → `NameAvailabilityAdmin/Firms`
  - Name Change of Society → `NameChangeAdmin/Society`
  - Name Change of Firms → `NameChangeAdmin/Firms`
- **Review page:** `Views/NameServices/ViewApplication.cshtml` + service-specific `_Name*WorkflowDetails.cshtml` partials + shared `_OfficerWorkflowPanel.cshtml`.
- **Registers** (`NameAvailabilityAdminController`, `NameChangeAdminController`) are read-only lists filtered by status; each row opens the shared `ViewApplication` workflow page. All actions post to the service's `Name*OfficerController` (`NameServiceWorkflowController<TApp>` subclass).

---

## 2. Database Scripts (run on `NewEODB`)

The 4 base tables already exist from earlier name-service scripts (see `Database/NameAvailability_Tables.sql`, `Database/SocietyNameChange_Tables.sql`, `Database/FirmNameChange_Tables.sql` if running on a fresh database). Run these scripts against `NewEODB` (the connection string in `InvestPuducherry/appsettings.json`):

1. `Database/NameAvailabilityAdmin_Tables.sql` — adds `Status`, `ApprovedName`, `AdminRemarks`, `ApprovedBy`, `ApprovedOn` to both Name Availability tables; removes retired `Society` login.
2. `Database/NameChangeAdmin_Tables.sql` — adds `AdminRemarks` to both Name Change tables; removes retired `NameChange` login.
3. `Database/NameServices_WorkflowColumns.sql` — self-contained: adds `UserId`, `CurrentStage`, `AssignedOfficerId`, `PaymentStatus`, `OfficerRemarks`, `ModifiedDate` (and any missing `Status`/`AdminRemarks`/`Approved*` columns), aligns `RequestStatus` mapping (`Status` ↔ `RequestStatus` column for Name Change tables) and normalises `Pending` rows to `Submitted`.
4. `Database/SocietyAdmin_Tables.sql` — seeds (idempotently) the four Society Registration stage officers.

Example (`sqlcmd`):
```bat
sqlcmd -S "10.65.11.152,1433" -U pipdic1 -P "pipdic@123" -d NewEODB -C -i Database\NameAvailabilityAdmin_Tables.sql
sqlcmd -S "10.65.11.152,1433" -U pipdic1 -P "pipdic@123" -d NewEODB -C -i Database\NameChangeAdmin_Tables.sql
sqlcmd -S "10.65.11.152,1433" -U pipdic1 -P "pipdic@123" -d NewEODB -C -i Database\NameServices_WorkflowColumns.sql
sqlcmd -S "10.65.11.152,1433" -U pipdic1 -P "pipdic@123" -d NewEODB -C -i Database\SocietyAdmin_Tables.sql
```

**Important:** run the column scripts before testing the updated app — EF models reference `CurrentStage`, `AdminRemarks`, etc., and will throw if the columns are missing.

---

## 3. Stage Officer Logins

Seeded by `SocietyAdmin_Tables.sql` (all with `Department = "Society Registration"`):

| Username        | Password      | Designation        | Stage            |
|-----------------|---------------|--------------------|------------------|
| `SOCDEO`        | `Society@123` | DEO                | Initial Scrutiny |
| `SOCMANAGER`    | `Society@123` | Manager            | Verification     |
| `SOCINSPECTION` | `Society@123` | Inspection Officer | Inspection       |
| `SOCGM`         | `Society@123` | GM                 | Approval         |

There are **no** separate `Society` / `NameChange` admin logins and no Society Admin (`SOCADMIN`) account in this change.

**Re-login required:** `AccountController.OfficerLogin` now emits a `Department` claim (used by `_OfficerLayout` for the menu). Officers who were already signed in must log out and log back in for the menu to appear.

---

## 4. Notes for Deployment

- `SocietyNameChangeRequest` and `FirmNameChangeRequest` map `Status` to the existing `RequestStatus` DB column in `ApplicationDbContext.OnModelCreating`; `RequestStatus` on the C# model is `[NotMapped]`.
- Citizen menu links on `master` are database-driven (`PortalServiceConfigs` `InServiceController` / `InServiceAction`). Controller names (`NameAvailability`, `NameAvailabilityFirm`, `SocietyNameChange`, `FirmNameChange`) and `Create`/`Index` actions are unchanged.
