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
    /// Register / review entry point for Name Change of Society and
    /// Name Change of Firms.
    ///
    /// Decisions are NO LONGER made here: both services now use the shared
    /// Officer Workflow Engine (Initial Scrutiny -> Verification -> Inspection
    /// -> Approval) through NameChangeSocietyOfficerController and
    /// NameChangeFirmOfficerController. This controller only lists the
    /// applications by status and links each row into that shared workflow.
    /// </summary>
    [Authorize(Roles = "Officer")]
    public class NameChangeAdminController : Controller
    {
        public const string SubmittedStatus = "Submitted";
        public const string ApprovedStatus = "Approved";
        public const string RejectedStatus = "Rejected";

        private readonly ApplicationDbContext _context;

        public NameChangeAdminController(ApplicationDbContext context)
        {
            _context = context;
        }

        private async Task<bool> IsNameChangeAdminAsync() =>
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
            if (!await IsNameChangeAdminAsync()) return Forbid();

            ViewData["Title"] = "Name Change - Admin";

            ViewBag.SocietyTotal = await _context.SocietyNameChangeRequests.CountAsync();
            ViewBag.SocietyPending = await _context.SocietyNameChangeRequests.CountAsync(r => r.Status == SubmittedStatus || r.Status == "Pending");
            ViewBag.SocietyReturned = await _context.SocietyNameChangeRequests.CountAsync(r => r.Status == "ReturnedToApplicant");
            ViewBag.SocietyApproved = await _context.SocietyNameChangeRequests.CountAsync(r => r.Status == ApprovedStatus);
            ViewBag.SocietyRejected = await _context.SocietyNameChangeRequests.CountAsync(r => r.Status == RejectedStatus);

            ViewBag.FirmTotal = await _context.FirmNameChangeRequests.CountAsync();
            ViewBag.FirmPending = await _context.FirmNameChangeRequests.CountAsync(r => r.Status == SubmittedStatus || r.Status == "Pending");
            ViewBag.FirmReturned = await _context.FirmNameChangeRequests.CountAsync(r => r.Status == "ReturnedToApplicant");
            ViewBag.FirmApproved = await _context.FirmNameChangeRequests.CountAsync(r => r.Status == ApprovedStatus);
            ViewBag.FirmRejected = await _context.FirmNameChangeRequests.CountAsync(r => r.Status == RejectedStatus);

            return View();
        }

        // ---------------- Registers (one per service, same login) ----------------

        [HttpGet]
        public async Task<IActionResult> Society(string status = SubmittedStatus)
        {
            if (!await IsNameChangeAdminAsync()) return Forbid();

            ViewData["Title"] = "Name Change of Society";
            ViewData["EntityType"] = "Society";
            ViewData["StatusFilter"] = status;

            var query = _context.SocietyNameChangeRequests.AsNoTracking();
            if (!IsAll(status))
                query = query.Where(r => r.Status == status || (status == SubmittedStatus && r.Status == "Pending"));

            var rows = await query.OrderByDescending(r => r.RequestId).ToListAsync();

            ViewBag.Total = await _context.SocietyNameChangeRequests.CountAsync();
            ViewBag.Pending = await _context.SocietyNameChangeRequests.CountAsync(r => r.Status == SubmittedStatus || r.Status == "Pending");
            ViewBag.Returned = await _context.SocietyNameChangeRequests.CountAsync(r => r.Status == "ReturnedToApplicant");
            ViewBag.Approved = await _context.SocietyNameChangeRequests.CountAsync(r => r.Status == ApprovedStatus);
            ViewBag.Rejected = await _context.SocietyNameChangeRequests.CountAsync(r => r.Status == RejectedStatus);

            return View(rows);
        }

        [HttpGet]
        public async Task<IActionResult> Firms(string status = SubmittedStatus)
        {
            if (!await IsNameChangeAdminAsync()) return Forbid();

            ViewData["Title"] = "Name Change of Firms";
            ViewData["EntityType"] = "Firm";
            ViewData["StatusFilter"] = status;

            var query = _context.FirmNameChangeRequests.AsNoTracking();
            if (!IsAll(status))
                query = query.Where(r => r.Status == status || (status == SubmittedStatus && r.Status == "Pending"));

            var rows = await query.OrderByDescending(r => r.RequestId).ToListAsync();

            ViewBag.Total = await _context.FirmNameChangeRequests.CountAsync();
            ViewBag.Pending = await _context.FirmNameChangeRequests.CountAsync(r => r.Status == SubmittedStatus || r.Status == "Pending");
            ViewBag.Returned = await _context.FirmNameChangeRequests.CountAsync(r => r.Status == "ReturnedToApplicant");
            ViewBag.Approved = await _context.FirmNameChangeRequests.CountAsync(r => r.Status == ApprovedStatus);
            ViewBag.Rejected = await _context.FirmNameChangeRequests.CountAsync(r => r.Status == RejectedStatus);

            return View(rows);
        }

        /// <summary>
        /// Legacy bookmark support: sends the old Review link into the shared
        /// officer workflow's ViewApplication page instead of a separate flow.
        /// </summary>
        [HttpGet]
        public IActionResult Review(string type, int id) =>
            string.Equals(type, "Firm", StringComparison.OrdinalIgnoreCase)
                ? RedirectToAction("ViewApplication", "NameChangeFirmOfficer", new { id })
                : RedirectToAction("ViewApplication", "NameChangeSocietyOfficer", new { id });

        private static bool IsAll(string? status) =>
            string.Equals(status, "All", StringComparison.OrdinalIgnoreCase);
    }
}
