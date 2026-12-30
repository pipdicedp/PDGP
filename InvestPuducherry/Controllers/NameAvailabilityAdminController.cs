using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Helpers;
using InvestPuducherry.Models;

namespace InvestPuducherry.Controllers
{
    /// <summary>
    /// Register / review entry point for Name Availability of Societies and
    /// Name Availability of Firms.
    ///
    /// Decisions are NO LONGER made here: both services now use the shared
    /// Officer Workflow Engine (Initial Scrutiny -> Verification -> Inspection
    /// -> Approval) through NameAvailabilitySocietyOfficerController and
    /// NameAvailabilityFirmOfficerController. This controller only lists the
    /// applications by status and links each row into that shared workflow, so
    /// there is a single decision path with full workflow history.
    /// </summary>
    [Authorize(Roles = "Officer")]
    public class NameAvailabilityAdminController : Controller
    {
        private readonly ApplicationDbContext _context;

        public NameAvailabilityAdminController(ApplicationDbContext context)
        {
            _context = context;
        }

        private async Task<bool> IsNameAvailabilityAdminAsync() =>
            NameServicesWorkflowConfig.IsAuthorizedDesignation(User.FindFirst("Designation")?.Value)
            && await IsAuthorizedDepartmentAsync();

        private async Task<bool> IsAuthorizedDepartmentAsync()
        {
            var designation = User.FindFirst("Designation")?.Value;
            if (!NameServicesWorkflowConfig.IsSocietyStageDesignation(designation)) return false;

            var raw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (!int.TryParse(raw, out var officerId)) return false;

            var department = await _context.Officers.AsNoTracking()
                .Where(o => o.OfficerId == officerId)
                .Select(o => o.Department)
                .FirstOrDefaultAsync();

            return NameServicesWorkflowConfig.IsSocietyDepartment(department);
        }

        // ---------------- Dashboard ----------------

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (!await IsNameAvailabilityAdminAsync()) return Forbid();

            ViewData["Title"] = "Name Availability - Admin";

            ViewBag.SocietyTotal = await _context.SocietyNameAvailabilities.CountAsync();
            ViewBag.SocietyPending = await _context.SocietyNameAvailabilities.CountAsync(r => r.Status == "Submitted" || r.Status == "Pending");
            ViewBag.SocietyReturned = await _context.SocietyNameAvailabilities.CountAsync(r => r.Status == "ReturnedToApplicant");
            ViewBag.SocietyApproved = await _context.SocietyNameAvailabilities.CountAsync(r => r.Status == "Approved");
            ViewBag.SocietyRejected = await _context.SocietyNameAvailabilities.CountAsync(r => r.Status == "Rejected");

            ViewBag.FirmTotal = await _context.FirmNameAvailabilities.CountAsync();
            ViewBag.FirmPending = await _context.FirmNameAvailabilities.CountAsync(r => r.Status == "Submitted" || r.Status == "Pending");
            ViewBag.FirmReturned = await _context.FirmNameAvailabilities.CountAsync(r => r.Status == "ReturnedToApplicant");
            ViewBag.FirmApproved = await _context.FirmNameAvailabilities.CountAsync(r => r.Status == "Approved");
            ViewBag.FirmRejected = await _context.FirmNameAvailabilities.CountAsync(r => r.Status == "Rejected");

            return View();
        }

        // ---------------- Registers (one per service, same login) ----------------

        [HttpGet]
        public async Task<IActionResult> Society(string status = "Submitted")
        {
            if (!await IsNameAvailabilityAdminAsync()) return Forbid();

            ViewData["Title"] = "Name Availability of Societies";
            ViewData["EntityType"] = "Society";
            ViewData["EntityPlural"] = "Societies";
            ViewData["StatusFilter"] = status;

            var query = _context.SocietyNameAvailabilities.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
                query = query.Where(r => r.Status == status || (status == "Submitted" && r.Status == "Pending"));

            var rows = await query.OrderByDescending(r => r.Id).ToListAsync();

            ViewBag.Total = await _context.SocietyNameAvailabilities.CountAsync();
            ViewBag.Pending = await _context.SocietyNameAvailabilities.CountAsync(r => r.Status == "Submitted" || r.Status == "Pending");
            ViewBag.Returned = await _context.SocietyNameAvailabilities.CountAsync(r => r.Status == "ReturnedToApplicant");
            ViewBag.Approved = await _context.SocietyNameAvailabilities.CountAsync(r => r.Status == "Approved");
            ViewBag.Rejected = await _context.SocietyNameAvailabilities.CountAsync(r => r.Status == "Rejected");

            return View("Queue", rows.Cast<NameAvailabilityBase>().ToList());
        }

        [HttpGet]
        public async Task<IActionResult> Firms(string status = "Submitted")
        {
            if (!await IsNameAvailabilityAdminAsync()) return Forbid();

            ViewData["Title"] = "Name Availability of Firms";
            ViewData["EntityType"] = "Firm";
            ViewData["EntityPlural"] = "Firms";
            ViewData["StatusFilter"] = status;

            var query = _context.FirmNameAvailabilities.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
                query = query.Where(r => r.Status == status || (status == "Submitted" && r.Status == "Pending"));

            var rows = await query.OrderByDescending(r => r.Id).ToListAsync();

            ViewBag.Total = await _context.FirmNameAvailabilities.CountAsync();
            ViewBag.Pending = await _context.FirmNameAvailabilities.CountAsync(r => r.Status == "Submitted" || r.Status == "Pending");
            ViewBag.Returned = await _context.FirmNameAvailabilities.CountAsync(r => r.Status == "ReturnedToApplicant");
            ViewBag.Approved = await _context.FirmNameAvailabilities.CountAsync(r => r.Status == "Approved");
            ViewBag.Rejected = await _context.FirmNameAvailabilities.CountAsync(r => r.Status == "Rejected");

            return View("Queue", rows.Cast<NameAvailabilityBase>().ToList());
        }

        /// <summary>
        /// Legacy bookmark support: sends the old Review link into the shared
        /// officer workflow's ViewApplication page instead of a separate flow.
        /// </summary>
        [HttpGet]
        public IActionResult Review(string type, int id) =>
            string.Equals(type, "Firm", StringComparison.OrdinalIgnoreCase)
                ? RedirectToAction("ViewApplication", "NameAvailabilityFirmOfficer", new { id })
                : RedirectToAction("ViewApplication", "NameAvailabilitySocietyOfficer", new { id });
    }
}
