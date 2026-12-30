using InvestPuducherry.Models;

namespace InvestPuducherry.Helpers
{
    /// <summary>
    /// Single source of truth for officer nav menus. To add a new
    /// designation's menu, just add a new case below — no other file
    /// needs to change.
    ///
    /// NOTE: several controllers/actions referenced below don't exist yet —
    /// these links are wired for when they're built. Ask to have them built
    /// out and the routes here will already be correct:
    ///   - Officer: Forwarded, History, Assigned, Inspections,
    ///     InspectionSchedule, Approvals, All
    ///   - OfficerManagement: Index, Workflow
    ///   - Reports: Index, DailyScrutiny, PendingScrutiny,
    ///     VerificationSummary, InspectionSummary, ApprovalSummary,
    ///     WorkflowSummary
    /// </summary>
    public static class OfficerMenuProvider
    {
        public static List<OfficerMenuItem> GetMenuForDesignation(string? designation, string? department = null)
        {
            // Every officer, regardless of designation, sees this.
            var menu = new List<OfficerMenuItem>
            {
                new() { Text = "Home", Controller = "Officer", Action = "Index" }
            };

            switch (designation)
            {
                case "Admin":
                    // "All Applications" not added separately — the Dashboard
                    // (Officer/Index) already shows every application.

                    // Example submenu: any item with Children renders as a
                    // dropdown in the nav. Controller/Action on the parent
                    // itself ("Administration" here) are left blank — clicking
                    // the parent just opens the dropdown, it doesn't navigate.
                    menu.Add(new()
                    {
                        Text = "Administration",
                        Children = new List<OfficerMenuItem>
                        {
                            new() { Text = "Manage Officers", Controller = "OfficerManagement", Action = "Index" },
                            new() { Text = "Workflow Settings", Controller = "OfficerManagement", Action = "Workflow" },
                            new() { Text = "Reports", Controller = "Reports", Action = "Index" }
                        }
                    });
                    menu.Add(new() { Text = "All Applications", Controller = "Officer", Action = "All" });
                    menu.Add(new()
                    {
                        Text = "Officer Creation",
                        Children = new List<OfficerMenuItem>
                        {
                            new() { Text = "Officer Creation", Controller = "Officer", Action = "CreateUser" },
                            new() { Text = "Existing Officers", Controller = "Officer", Action = "ExistingOfficers" }
                        }
                    });
                    break;

                case "DEO":
                    // Stage 1 — Initial Scrutiny. Home (Officer/Index) already
                    // shows their pending queue, so these are the extra views:
                    // what they've already forwarded, and their own reports.
                    menu.Add(new() { Text = "Forwarded Applications", Controller = "Officer", Action = "Forwarded" });
                    menu.Add(new()
                    {
                        Text = "Reports",
                        Children = new List<OfficerMenuItem>
                        {
                            new() { Text = "Daily Scrutiny Report", Controller = "Reports", Action = "DailyScrutiny" },
                            new() { Text = "Pending Applications Report", Controller = "Reports", Action = "PendingScrutiny" }
                        }
                    });
                    break;

                case "Manager":
                    // Stage 2 — Verification.
                    menu.Add(new() { Text = "Assigned Applications", Controller = "Officer", Action = "Assigned" });
                    menu.Add(new() { Text = "Verification History", Controller = "Officer", Action = "History" });
                    menu.Add(new() { Text = "Reports", Controller = "Reports", Action = "VerificationSummary" });
                    break;

                case "Inspection Officer":
                    menu.Add(new() { Text = "Site Inspections", Controller = "Officer", Action = "Inspections" });
                    menu.Add(new() { Text = "Assigned Applications", Controller = "Officer", Action = "Assigned" });
                    menu.Add(new() { Text = "Inspection Schedule", Controller = "Officer", Action = "InspectionSchedule" });
                    menu.Add(new() { Text = "Reports", Controller = "Reports", Action = "InspectionSummary" });
                    break;

                case "GM":
                    // Stage 4 — final Approval.
                    menu.Add(new() { Text = "Assigned Applications", Controller = "Officer", Action = "Assigned" });
                    menu.Add(new() { Text = "Final Approvals", Controller = "Officer", Action = "Approvals" });
                    menu.Add(new()
                    {
                        Text = "Reports",
                        Children = new List<OfficerMenuItem>
                        {
                            new() { Text = "Approval Summary", Controller = "Reports", Action = "ApprovalSummary" },
                            new() { Text = "Overall Workflow Report", Controller = "Reports", Action = "WorkflowSummary" }
                        }
                    });
                    break;

                default:
                    // Unrecognized/blank designation — safe minimal menu (Dashboard only).
                    break;
            }

            // Only the four Society Registration stage officers
            // (SOCDEO / SOCMANAGER / SOCINSPECTION / SOCGM) handle the four
            // name services (Name Availability + Name Change, Society and
            // Firms) from the shared officer menu. Restricted to the Society
            // Registration department so other departments' stage officers do
            // not see these.
            if (IsSocietyStageDesignation(designation) && IsSocietyDepartment(department))
            {
                menu.AddRange(NameServiceMenuItems());
            }

            return menu;
        }

        /// <summary>
        /// The four name-service registers. Each register links into that
        /// service's shared-workflow ViewApplication page (and its own dashboard
        /// queue also appears on Officer/Index).
        /// </summary>
        private static List<OfficerMenuItem> NameServiceMenuItems() => new()
        {
            new() { Text = "Name Availability of Society", Controller = "NameAvailabilityAdmin", Action = "Society" },
            new() { Text = "Name Availability of Firms", Controller = "NameAvailabilityAdmin", Action = "Firms" },
            new() { Text = "Name Change of Society", Controller = "NameChangeAdmin", Action = "Society" },
            new() { Text = "Name Change of Firms", Controller = "NameChangeAdmin", Action = "Firms" }
        };

        private static bool IsSocietyStageDesignation(string? designation) =>
            string.Equals(designation, "DEO", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "Manager", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "Inspection Officer", StringComparison.OrdinalIgnoreCase)
            || string.Equals(designation, "GM", StringComparison.OrdinalIgnoreCase);

        private static bool IsSocietyDepartment(string? department) =>
            string.Equals(department, "Society Registration", StringComparison.OrdinalIgnoreCase);
    }
}