using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TradeLicence.Data;
using TradeLicence.Helpers;
using TradeLicence.Models;

namespace TradeLicence.Controllers
{
    /// <summary>
    /// Society Registration administrator.
    ///
    /// The officer workflow for "Registration / Renewal of Society" has four
    /// stages (see OfficerWorkflow.cs):
    ///
    ///     Initial Scrutiny -> DEO
    ///     Verification     -> Manager
    ///     Inspection       -> Inspection Officer
    ///     Approval         -> GM
    ///
    /// A "Society Admin" sits outside those stages. Per the shared "new
    /// service" guide it does NOT get a separate dashboard: after login it
    /// lands on the same shared Officer dashboard as every other service
    /// (OfficerController.Index), which for this designation shows every
    /// society application still in the workflow. This controller only adds
    /// the management pages the guide expects:
    ///   - a register of every society application (for history/reporting),
    ///   - a society-only "Officer Creation" page that can create accounts for
    ///     the four stages above (Department is fixed to "Society Registration"),
    ///   - a list of the society officers with an Active/Inactive toggle.
    ///
    /// Only a Designation of "Society Admin" can open this area. The stage
    /// officers themselves keep using the normal Officer dashboard
    /// (OfficerController.Index), which builds their queue from
    /// WorkflowEngineService.GetOfficerQueueAsync.
    /// </summary>
    [Authorize(Roles = "Officer")]
    public class SocietyAdminController : Controller
    {
        public const string AdminDesignation = "Society Admin";

        /// <summary>Department every society workflow officer belongs to.</summary>
        public const string SocietyDepartment = RegistrationWorkflowConfig.SocietyDepartment;

        /// <summary>The four real Designation values (DEO / Manager / Inspection Officer / GM).</summary>
        private static readonly string[] StageDesignations =
            OfficerWorkflow.StageToDesignation.Values.Distinct().ToArray();

        private readonly ApplicationDbContext _context;
        private readonly SocietyRegistrationDbContext _societyContext;
        private readonly PasswordHasher<Officer> _passwordHasher = new();

        public SocietyAdminController(ApplicationDbContext context, SocietyRegistrationDbContext societyContext)
        {
            _context = context;
            _societyContext = societyContext;
        }

        private bool IsSocietyAdmin =>
            string.Equals(User.FindFirst("Designation")?.Value, AdminDesignation, StringComparison.OrdinalIgnoreCase);

        private int GetCurrentOfficerId()
        {
            var raw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            return int.TryParse(raw, out var id) ? id : 0;
        }

        // NOTE: there is intentionally no separate "Index" dashboard here.
        // The Society Admin's Home is Officer/Index (the shared dashboard),
        // exactly like every other service's officers. See OfficerController.

        // ---------------- Applications register ----------------

        [HttpGet]
        public async Task<IActionResult> Applications(string status = "Submitted")
        {
            if (!IsSocietyAdmin) return Forbid();

            ViewData["Title"] = "Society Applications";
            ViewData["StatusFilter"] = status;

            var query = _societyContext.SocietyApplications.AsNoTracking();
            if (!string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(a => a.Status == status);
            }

            var rows = await query
                .OrderByDescending(a => a.SubmittedDate ?? a.CreatedDate)
                .ToListAsync();

            ViewBag.Total = await _societyContext.SocietyApplications.CountAsync();
            ViewBag.InProgress = await _societyContext.SocietyApplications.CountAsync(a => a.Status == "Submitted");
            ViewBag.Approved = await _societyContext.SocietyApplications.CountAsync(a => a.Status == "Approved");
            ViewBag.Rejected = await _societyContext.SocietyApplications.CountAsync(a => a.Status == "Rejected");

            return View(rows);
        }

        // ---------------- Society officers ----------------

        [HttpGet]
        public async Task<IActionResult> Officers()
        {
            if (!IsSocietyAdmin) return Forbid();

            ViewData["Title"] = "Society Officers";

            var officers = await _context.Officers.AsNoTracking()
                .Where(o => o.Department == SocietyDepartment)
                .OrderBy(o => o.Designation)
                .ThenBy(o => o.FullName)
                .ToListAsync();

            ViewBag.StageDesignations = StageDesignations;
            ViewBag.SocietyDepartment = SocietyDepartment;

            return View(officers);
        }

        [HttpGet]
        public IActionResult CreateUser()
        {
            if (!IsSocietyAdmin) return Forbid();

            ViewData["Title"] = "Create Society Officer";
            ViewBag.Designations = StageDesignations;
            ViewBag.SocietyDepartment = SocietyDepartment;

            return View(new OfficerCreateViewModel { Department = SocietyDepartment });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateUser(OfficerCreateViewModel model)
        {
            if (!IsSocietyAdmin) return Forbid();

            ViewBag.Designations = StageDesignations;
            ViewBag.SocietyDepartment = SocietyDepartment;

            // Department is not an input here — a society officer always
            // belongs to the society department, otherwise the workflow
            // engine would never route society applications to them.
            model.Department = SocietyDepartment;
            ModelState.Remove(nameof(model.Department));

            if (!StageDesignations.Contains(model.Designation, StringComparer.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(nameof(model.Designation),
                    "Choose one of the four society workflow stages (DEO, Manager, Inspection Officer, GM).");
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // Officer usernames are stored in capitals, same as the login page.
            model.Username = (model.Username ?? "").Trim().ToUpperInvariant();

            if (await _context.Officers.AnyAsync(o => o.Username == model.Username))
            {
                ModelState.AddModelError(nameof(model.Username), "This username is already taken.");
            }

            if (!string.IsNullOrWhiteSpace(model.Email) &&
                await _context.Officers.AnyAsync(o => o.Email == model.Email))
            {
                ModelState.AddModelError(nameof(model.Email), "This email is already registered.");
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var officer = new Officer
            {
                Username = model.Username,
                FullName = model.FullName,
                Department = SocietyDepartment,
                Designation = model.Designation,
                Email = model.Email,
                IsLocked = model.IsLocked,
                FailedLoginAttempts = 0,
                LastLoginDate = null,
                CreatedDate = DateTime.UtcNow,
                CreatedBy = User.Identity?.Name
            };
            officer.PasswordHash = _passwordHasher.HashPassword(officer, model.Password);

            _context.Officers.Add(officer);
            await _context.SaveChangesAsync();

            TempData["OfficerActionMessage"] =
                $"Society officer '{officer.Username}' created as {officer.Designation} ({StageName(officer.Designation)}).";
            TempData["OfficerActionType"] = "created";

            return RedirectToAction(nameof(Officers));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleOfficerStatus(int officerId)
        {
            if (!IsSocietyAdmin) return Forbid();

            var officer = await _context.Officers.FindAsync(officerId);
            if (officer == null ||
                !string.Equals(officer.Department, SocietyDepartment, StringComparison.OrdinalIgnoreCase))
            {
                return NotFound();
            }

            // Don't let the logged-in admin lock themselves out.
            if (officerId == GetCurrentOfficerId() && !officer.IsLocked)
            {
                TempData["OfficerActionMessage"] = "You can't set your own account to Inactive while logged in.";
                TempData["OfficerActionType"] = "return";
                return RedirectToAction(nameof(Officers));
            }

            officer.IsLocked = !officer.IsLocked;
            if (!officer.IsLocked)
            {
                officer.FailedLoginAttempts = 0;
            }

            await _context.SaveChangesAsync();

            TempData["OfficerActionMessage"] =
                $"Officer '{officer.Username}' is now {(officer.IsLocked ? "Inactive" : "Active")}.";
            TempData["OfficerActionType"] = officer.IsLocked ? "return" : "approve";

            return RedirectToAction(nameof(Officers));
        }

        /// <summary>Human-readable stage for a designation (for display only).</summary>
        public static string StageName(string? designation)
        {
            if (string.IsNullOrWhiteSpace(designation)) return "-";
            return OfficerWorkflow.StagesForDesignation(designation).FirstOrDefault() ?? designation;
        }
    }
}
