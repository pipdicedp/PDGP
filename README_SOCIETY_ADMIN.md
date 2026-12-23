# Society Registration — stage officers

The Society service follows the shared **New Service Guide**: it reuses the
shared Officer Workflow Engine, the shared dashboard/queue and the shared
Application Preview.

> **`SOCADMIN` was removed.** There is no seeded Society Admin account. The
> `Society Admin` designation and its management pages still exist; if you ever
> need one, create it from **Officer → Officer Creation** with Department
> `Society Registration` and Designation `Society Admin` (or ask an existing
> `Admin` to do it). The four stage officers below are still seeded.

Full step-by-step usage: **`Society-Admin-Flow-Guide.md`**.

## Quick reference

| Layer | Files |
|---|---|
| Shared engine | `WorkflowEngineService`, `_OfficerWorkflowPanel`, `SharedQueue` (already existed) |
| Society service | `SocietyApplication`, `SocietyRegistrationDbContext`, `SocietyRegistrationOfficerController`, `Views/SocietyRegistrationOfficer/ViewApplication.cshtml` |
| Society Admin | `SocietyAdminController`, `Views/SocietyAdmin/{Applications,Officers,CreateUser}.cshtml` |

## Run once against `NewEODB`

```
Database/SocietyAdmin_Tables.sql
```

Creates the four stage officers (password `Society@123`, Department
`Society Registration`):

| Username | Designation | Stage |
|---|---|---|
| `SOCDEO` | DEO | Initial Scrutiny |
| `SOCMANAGER` | Manager | Verification |
| `SOCINSPECTION` | Inspection Officer | Inspection |
| `SOCGM` | GM | Approval |

## How it works

1. Each **stage officer** logs in and lands on the **shared Officer Dashboard**
   (`Officer/Index`), which shows only their stage's queue.
2. Open a row → **View** → the shared Application Preview with the shared
   **Officer Workflow** panel (Forward / Payment / History / Approve / Reject /
   Return).
3. Forwarding is enforced by the shared engine (later stages only, same
   department only).
4. The same four stage logins also handle the four **name services** from the
   officer menu — **Name Availability of Society/Firms** and **Name Change of
   Society/Firms** — and can view and Approve/Reject those requests. This is
   limited to officers whose Department is `Society Registration`.
5. If a `Society Admin` account is created later (by an `Admin`), it sees every
   society application still in the workflow plus the management pages:
   **Create Society Officer**, **Manage Society Officers**, and the
   **Society Applications Register**.

## Login troubleshooting

If a stage login says **“Invalid username or password”**:

1. **The script was not run against the app's database.** The accounts live in
   the `NewEODB` database named by
   `TradeLicence/appsettings.json → ConnectionStrings:DefaultConnection`
   (currently `Server=10.65.11.152,1433`). Running the script on a different
   SQL Server creates the logins there, while the app keeps looking in its own
   database. Check with:

   ```sql
   SELECT Username, Department, Designation, IsLocked
   FROM dbo.Officers
   WHERE Username IN ('SOCDEO','SOCMANAGER','SOCINSPECTION','SOCGM');
   ```

   If the query returns nothing, run `Database/SocietyAdmin_Tables.sql` against
   that same server/database.

2. **The account got locked** after repeated wrong passwords
   (`FailedLoginAttempts >= 5` sets `IsLocked = 1`). Unlock it:

   ```sql
   UPDATE dbo.Officers
   SET IsLocked = 0, FailedLoginAttempts = 0
   WHERE Username IN ('SOCDEO','SOCMANAGER','SOCINSPECTION','SOCGM');
   ```

3. Use the **Official Login** page (`Account/OfficerLogin`, linked as
   *Official Login* in the site header), not the Citizen login. Enter the
   captcha shown in the image.

## Code added

- `TradeLicence/Controllers/SocietyAdminController.cs` (management pages only)
- `TradeLicence/Views/SocietyAdmin/{Applications,Officers,CreateUser}.cshtml`
- `Database/SocietyAdmin_Tables.sql`
- `Helpers/OfficerMenuProvider.cs` — `Society Admin` menu
- `Models/OfficerWorkflow.cs` — `Society Admin` in the designation list
- `Controllers/OfficerController.cs` — Society Admin lands on the shared
  dashboard and sees all submitted society applications
- `Controllers/SocietyRegistrationOfficerController.cs` — Society Admin may
  open any society application
