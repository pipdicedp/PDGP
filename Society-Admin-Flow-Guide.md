# Society Admin Flow — How to Use

This is the society-specific version of **How to Add a New Service — Simple Guide**.
The Society workflow reuses the shared engine; the Society Admin only adds a
designation and two management pages. It does **not** get its own dashboard.

---

## 1. The layers (same as every service)

| Layer | What it is | Do you touch it? |
|---|---|---|
| **Shared engine** | Forward / Revert / Approve / Reject / Return / Payment, the shared queue and the shared workflow panel | ❌ No |
| **Society service** | `SocietyApplication`, `SocietyRegistrationDbContext`, `SocietyRegistrationOfficerController`, `Views/SocietyRegistrationOfficer/ViewApplication.cshtml` | ✅ Reuse (already built) |
| **Society Admin** | `Society Admin` designation + `SocietyAdminController` management pages | ✅ This is what was added |

The four stages are the shared ones:

```
Initial Scrutiny → DEO
Verification     → Manager
Inspection       → Inspection Officer
Approval         → GM
```

A `Society Admin` sits **outside** those stages. It supervises the whole service.

---

## 2. What was reused (not rebuilt)

- ✅ The shared officer login (`AccountController.OfficerLogin`)
- ✅ The shared officer dashboard/queue (`OfficerController.Index` → `SharedQueue`)
- ✅ The shared Application Preview + `_OfficerWorkflowPanel` (Forward, Payment,
  History, Approve, Reject, Return)
- ✅ The shared workflow engine (`WorkflowEngineService<SocietyApplication>`)
- ✅ The shared history/documents/payments tables and their CSS/JS
- ✅ The department check that stops other services' officers seeing society data

Only the society-specific data, the small `SocietyRegistrationOfficerController`,
and the admin management pages were written.

---

## 3. Accounts

Run once against `NewEODB`:

```
Database/SocietyAdmin_Tables.sql
```

| Username | Password | Designation | What they see |
|---|---|---|---|
| `SOCDEO` | `Society@123` | DEO | Applications at **Initial Scrutiny** |
| `SOCMANAGER` | `Society@123` | Manager | Applications at **Verification** |
| `SOCINSPECTION` | `Society@123` | Inspection Officer | Applications at **Inspection** |
| `SOCGM` | `Society@123` | GM | Applications at **Approval** |

All are in `dbo.Officers` with `Department = 'Society Registration'`.

> **No `SOCADMIN` account is seeded any more — it was removed.** The
> `Society Admin` designation and its management pages still exist. If you need
> one, create it from **Officer → Officer Creation** with Department
> `Society Registration` and Designation `Society Admin`.

---

## 4. How to use the flow

### A. Log in

**As a stage officer:** open the **Official Login** page and use one of
`SOCDEO` / `SOCMANAGER` / `SOCINSPECTION` / `SOCGM` (password `Society@123`).
You land on the **same shared Officer Dashboard** every service uses and see
only your stage's queue.

**As a Society Admin (only if such an account was created):** log in the same
way. The dashboard then lists **every society application still in the
workflow**, across all four stages.

> There is no separate Society Admin dashboard by design. The shared dashboard
> and shared workflow panel do the work.

### B. Open an application

1. On the shared dashboard, find the society row.
2. Click **View**.
3. The Application Preview opens: society details at the top, the stepper with
   the current stage, and the shared **Officer Workflow** panel at the bottom.
4. The panel shows the same Forward / Payment / History / Approve / Reject /
   Return actions every service uses.

### C. Create the four stage officers (Society Admin only)

> Requires a logged-in `Society Admin` account. Without one, an existing
> `Admin` designation can create stage officers from **Officer → Officer
> Creation** (Department `Society Registration`).

1. Menu → **Society Officers → Create Society Officer**.
2. Fill in Username, Password, Confirm Password, Full Name, Email.
3. Under **Workflow Stage**, pick one:
   - `Initial Scrutiny (DEO)`
   - `Verification (Manager)`
   - `Inspection (Inspection Officer)`
   - `Approval (GM)`
4. Department is fixed to `Society Registration` — you cannot change it.
5. Click **Create Officer**.

The account can now log in and work only that stage.

### D. Manage the officers

Menu → **Society Officers → Manage Society Officers**.

- **Active / Inactive** toggles `Officer.IsLocked`.
- An inactive officer cannot log in and does not appear in the **Forward To**
  dropdown.
- You cannot deactivate your own logged-in account.

### E. View the full register

Menu → **Society Applications Register**.

- Tabs: **In Progress / Approved / Rejected / All**
- Each row shows the current stage and status.
- **View** opens the same shared Application Preview.

### F. Work an application as a stage officer

1. Log in as `SOCDEO` (Initial Scrutiny).
2. The shared dashboard shows only applications at Initial Scrutiny.
3. Open one → **Forward** to a Verification officer (or a later stage).
4. Log in as `SOCMANAGER` (Verification) → verify → forward.
5. Log in as `SOCINSPECTION` (Inspection) → request/collect the fee, upload the
   inspection document → forward.
6. Log in as `SOCGM` (Approval) → **Approve** or **Reject** or **Return to
   Applicant**.

The shared engine enforces: later stages only, same department only, and
payment must be received before leaving Inspection.

### G. Name services (same login)

The four Society Registration stage accounts also review the four name
services from the same officer menu:

- **Name Availability of Society** → `NameAvailabilityAdmin/Society`
- **Name Availability of Firms** → `NameAvailabilityAdmin/Firms`
- **Name Change of Society** → `NameChangeAdmin/Society`
- **Name Change of Firms** → `NameChangeAdmin/Firms`

Open any queue → **Review** → **Approve / Reject**. This access is limited to
officers with Department `Society Registration`, so other departments' stage
officers do not see these menu items.

---

## 4.1 If login says "Invalid username or password"

The seed script must be run against the **same database the app connects to**
(`TradeLicence/appsettings.json → ConnectionStrings:DefaultConnection`, currently
`Server=10.65.11.152,1433`, `Database=NewEODB`). Running it on another SQL Server
creates the logins there but the app still looks in its own database.

Verify:

```sql
SELECT Username, Department, Designation, IsLocked
FROM dbo.Officers
WHERE Username IN ('SOCDEO','SOCMANAGER','SOCINSPECTION','SOCGM');
```

- **No rows** → run `Database/SocietyAdmin_Tables.sql` against that server.
- **`IsLocked = 1`** → unlock (5 bad passwords auto-lock):

```sql
UPDATE dbo.Officers
SET IsLocked = 0, FailedLoginAttempts = 0
WHERE Username IN ('SOCDEO','SOCMANAGER','SOCINSPECTION','SOCGM');
```

Then log in from the **Official Login** page (header → *Official Login*), enter
the captcha, and use the stage officer credentials (e.g. `SOCDEO` / `Society@123`).

---

## 5. Why there is no separate Society Admin dashboard

The guide's Part E is explicit:

> **Don't create a separate dashboard page for your service.** All services
> share the same dashboard page — only the data shown changes.

So the Society Admin uses `Officer/Index` and `SharedQueue` exactly like DEO,
Manager, Inspection Officer and GM. The only difference is the data:
`Society Admin` sees all submitted society applications, while a stage officer
sees only their stage.

The `SocietyAdminController` therefore contains **management pages only**:

- `Applications` — the full register (history/reporting)
- `Officers` — list + activate/deactivate
- `CreateUser` — create a stage officer

---

## 6. Checklist

- [x] `SocietyApplication` has the 5 workflow fields
- [x] SQL script adds the workflow columns
- [x] `SocietyRegistrationOfficerController` forwards to the shared engine
- [x] `ViewApplication` includes the shared `_OfficerWorkflowPanel`
- [x] `OfficerController.Index` routes society officers to the shared dashboard
- [x] Society Admin sees all submitted society applications on that dashboard
- [x] Society stage officer accounts can be created
- [x] SQL seed script for the four stage officers (no `SOCADMIN`)
- [x] No separate dashboard, no rebuilt panel, no edits to the shared engine

---

## 7. Common mistakes to avoid

- ❌ Adding a new dashboard page for Society. Use the shared one.
- ❌ Rebuilding the workflow panel. Include `_OfficerWorkflowPanel`.
- ❌ Skipping the department check. It keeps society data separate.
- ❌ Forgetting `SubmittedDate`; the shared history panel needs it.
- ❌ Editing the shared engine, history/documents/payments tables, shared
  CSS/JS, or the Trade Licence / Water controllers.
