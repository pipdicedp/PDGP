# Name services — citizen flow and admin login

Four services share the same citizen-portal pattern and one administrator area.

| Service | Citizen pages | Admin review |
|---|---|---|
| Name Availability of Societies | `NameAvailability/Create`, `NameAvailability/Index` | `NameAvailabilityAdmin/Society` |
| Name Availability of Firms | `NameAvailabilityFirm/Create`, `NameAvailabilityFirm/Index` | `NameAvailabilityAdmin/Firms` |
| Name Change of Society | `SocietyNameChange/Create`, `SocietyNameChange/Index` | `NameChangeAdmin/Society` |
| Name Change of Firms | `FirmNameChange/Create`, `FirmNameChange/Index` | `NameChangeAdmin/Firms` |

All routes require the citizen to be logged in. Officer routes require `Role = Officer` plus the matching Designation claim.

## Database scripts (run once, idempotent)

Run in this order against `NewEODB`:

1. `Database/NameAvailability_Tables.sql`
2. `Database/NameAvailabilityAdmin_Tables.sql`
3. `Database/SocietyNameChange_Tables.sql`
4. `Database/FirmNameChange_Tables.sql`
5. `Database/NameChangeAdmin_Tables.sql` — adds `AdminRemarks` to both name-change tables and creates the optional Name Change admin login.

If step 5 is skipped, the name-change pages will fail because the application selects the `AdminRemarks` column.

## Admin logins

All four name services are reviewed from the **same login**. Any of these accounts can open **all four queues** (Name Availability Society/Firms and Name Change Society/Firms), choose a request, view it, and Approve/Reject:

| Username | Password | Designation | Department | Can review |
|---|---|---|---|---|
| `Society` | `Society@123` | Name Availability Admin | Name Availability | All four name services |
| `NameChange` | `NameChange@123` | Name Change Admin | Name Availability | Name Change (Society & Firms) |
| `SOCDEO` | `Society@123` | DEO | Society Registration | All four name services |
| `SOCMANAGER` | `Society@123` | Manager | Society Registration | All four name services |
| `SOCINSPECTION` | `Society@123` | Inspection Officer | Society Registration | All four name services |
| `SOCGM` | `Society@123` | GM | Society Registration | All four name services |

The `SOC*` accounts are the Society Registration stage officers (seeded by `Database/SocietyAdmin_Tables.sql`). After they log in, the four name-service links appear in their officer menu alongside their society queue. Access is limited to officers whose **Department = `Society Registration`**, so other departments' DEO/Manager/Inspection/GM do not see these queues.

The `NameChange` account is created by `NameChangeAdmin_Tables.sql`. If the department prefers one shared login, keep using `Society` and delete the account INSERT from that script.

An officer with Designation `Admin` can also create any of these accounts from **Officer → Officer Creation**. All designations are in the dropdown (`OfficerWorkflow.AllDesignations`).

## Citizen flow

### Name Availability (Society / Firms)
1. Citizen opens **New Application**, enters up to five proposed names, applicant details, declarations, and uploads Identity Proof + Signature Proof (+ NOC when applicable).
2. Row is saved with `Status = Pending`.
3. Admin opens **Name Availability of Society/Firms**, chooses **Review**, selects exactly one proposed name, and approves (or rejects with remarks).
4. Decision (`Status`, `ApprovedName`, `AdminRemarks`, `ApprovedBy`, `ApprovedOn`) is written to the same row.
5. Citizen's **View Submitted Requests** list shows Status, Approved Name, and Remarks.

### Name Change (Society / Firms)
1. Citizen opens **New Application**, ticks the change requested, uploads the Change Request Form (PDF/JPG/PNG, max 1 MB) and fills the application/challan details.
2. Row is saved with `RequestStatus = Submitted`.
3. Admin opens **Name Change of Society/Firms**, chooses **Review**, checks the uploaded form, then **Approve** or **Reject** (rejection requires remarks).
4. Decision is written back to the same row: `RequestStatus = Approved/Rejected`, `AdminRemarks`, `ModifiedBy`, `ModifiedOn`.
5. Citizen's **View Submitted Requests** list shows Status, Admin Remarks, and Reviewed By/On.

## Admin queue features

Both admin modules provide:
- A dashboard with Pending / Approved / Rejected / Total counts per service.
- Status tabs (Pending, Approved, Rejected, All).
- A review page showing all applicant data and the uploaded documents/form.
- Approve / Reject actions with audit information written to the row.

Only a request that is still open (`Submitted` / `Pending`) can be decided; re-opening a decided request shows its decision and history instead of the action buttons.
