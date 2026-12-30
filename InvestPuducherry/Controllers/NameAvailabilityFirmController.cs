using System;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Helpers;
using InvestPuducherry.Models;
using InvestPuducherry.Services;

namespace InvestPuducherry.Controllers
{
    /// <summary>
    /// Name Availability of FIRMS (citizen side). Saves each request as a row of
    /// dbo.FirmNameAvailabilities — its own table, separate from the Society service.
    /// Follows the same workflow pattern as EB / Water / Firm Registration.
    /// </summary>
    [Authorize]
    public class NameAvailabilityFirmController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment _env;

        // Sub-folder under wwwroot\uploads where this service's files are kept.
        private const string UploadFolder = "firm";

        public NameAvailabilityFirmController(ApplicationDbContext context, IWebHostEnvironment env)
        {
            _context = context;
            _env = env;
        }

        private int? GetCurrentUserId()
        {
            if (User.IsInRole("Officer")) return null;
            var raw = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return int.TryParse(raw, out var id) ? id : null;
        }

        private bool Owns(int? rowUserId, int? userId) =>
            userId.HasValue && rowUserId == userId.Value;

        [HttpGet]
        public IActionResult Create()
        {
            ViewData["EntityType"] = "Firm";
            ViewData["Title"] = "Name Availability of Firms";
            ViewBag.IsEdit = false;
            return View("~/Views/NameAvailability/Create.cshtml", new FirmNameAvailability());
        }

        /// <summary>My Applications list — only the logged-in citizen's requests.</summary>
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewData["EntityType"] = "Firm";
            ViewData["Title"] = "Name Availability of Firms";

            var uid = GetCurrentUserId() ?? -1;
            var rows = await _context.FirmNameAvailabilities
                .AsNoTracking()
                .Where(r => r.UserId == uid)
                .OrderByDescending(r => r.Id)
                .ToListAsync();

            return View("~/Views/NameAvailability/Index.cshtml",
                rows.Cast<NameAvailabilityBase>().ToList());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(FirmNameAvailability model)
        {
            ViewData["EntityType"] = "Firm";
            ViewData["Title"] = "Name Availability of Firms";
            ViewBag.IsEdit = false;

            // NOC is mandatory only when the applicant says a NOC is attached.
            if (model.NocAttached == true && (model.NocFile == null || model.NocFile.Length == 0))
                ModelState.AddModelError("NocFile", "Please upload the NOC file");

            ValidateFile(model.IdentityProofFile, "IdentityProofFile");
            ValidateFile(model.SignatureProofFile, "SignatureProofFile");
            ValidateFile(model.NocFile, "NocFile");

            if (!ModelState.IsValid)
                return View("~/Views/NameAvailability/Create.cshtml", model);

            model.IdentityProofPath = await SaveFile(model.IdentityProofFile);
            model.SignatureProofPath = await SaveFile(model.SignatureProofFile);
            model.NocPath = await SaveFile(model.NocFile);
            model.CreatedOn = DateTime.Now;
            model.Status = "Submitted";
            model.CurrentStage = "Initial Scrutiny";
            model.PaymentStatus = "NotRequested";
            model.UserId = GetCurrentUserId();

            _context.FirmNameAvailabilities.Add(model);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Name availability request for the Firm saved successfully. Reference No: " + model.Id;
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var row = await _context.FirmNameAvailabilities.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == id);
            if (row == null) return NotFound();

            if (!Owns(row.UserId, GetCurrentUserId()))
            {
                TempData["Error"] = "You do not have permission to view this application.";
                return RedirectToAction(nameof(Index));
            }

            ViewData["EntityType"] = "Firm";
            ViewData["Title"] = "Name Availability of Firms";
            ViewBag.CurrentStage = row.CurrentStage;
            ViewBag.ServiceType = NameServicesWorkflowConfig.NameAvailabilityFirmServiceType;
            ViewBag.History = await _context.WorkflowHistories.AsNoTracking()
                .Where(h => h.ServiceType == NameServicesWorkflowConfig.NameAvailabilityFirmServiceType && h.ApplicationId == id)
                .OrderBy(h => h.ActionDate)
                .ToListAsync();
            ViewBag.Payment = null;
            ViewBag.SubmittedOn = (DateTime?)row.CreatedOn;

            return View("~/Views/NameAvailability/Details.cshtml", row);
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var row = await _context.FirmNameAvailabilities.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == id);
            if (row == null) return NotFound();

            if (!Owns(row.UserId, GetCurrentUserId()))
            {
                TempData["Error"] = "You do not have permission to edit this application.";
                return RedirectToAction(nameof(Index));
            }

            if (!string.Equals(row.Status, "ReturnedToApplicant", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Only applications returned for correction can be edited.";
                return RedirectToAction(nameof(Details), new { id });
            }

            ViewData["EntityType"] = "Firm";
            ViewData["Title"] = "Name Availability of Firms";
            ViewBag.IsEdit = true;
            return View("~/Views/NameAvailability/Create.cshtml", row);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, FirmNameAvailability model)
        {
            ViewData["EntityType"] = "Firm";
            ViewData["Title"] = "Name Availability of Firms";
            ViewBag.IsEdit = true;

            var entity = await _context.FirmNameAvailabilities.FirstOrDefaultAsync(r => r.Id == id);
            if (entity == null) return NotFound();

            var userId = GetCurrentUserId();
            if (!Owns(entity.UserId, userId))
            {
                TempData["Error"] = "You do not have permission to edit this application.";
                return RedirectToAction(nameof(Index));
            }

            if (!string.Equals(entity.Status, "ReturnedToApplicant", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Only applications returned for correction can be edited.";
                return RedirectToAction(nameof(Details), new { id });
            }

            // Copy only citizen-editable fields; never bind Status/CurrentStage/AssignedOfficerId/ApprovedName.
            entity.ProposedName1 = model.ProposedName1;
            entity.ProposedName2 = model.ProposedName2;
            entity.ProposedName3 = model.ProposedName3;
            entity.ProposedName4 = model.ProposedName4;
            entity.ProposedName5 = model.ProposedName5;
            entity.Purpose = model.Purpose;
            entity.ApplicantName = model.ApplicantName;
            entity.ApplicantAddress = model.ApplicantAddress;
            entity.MobileNo = model.MobileNo;
            entity.Email = model.Email;
            entity.InConsonanceWithObjects = model.InConsonanceWithObjects;
            entity.NocAttached = model.NocAttached;
            entity.EmblemsActCompliant = model.EmblemsActCompliant;

            // Already-uploaded documents stay valid when no replacement is chosen.
            if (model.IdentityProofFile == null && !string.IsNullOrWhiteSpace(entity.IdentityProofPath))
                ModelState.Remove("IdentityProofFile");
            if (model.SignatureProofFile == null && !string.IsNullOrWhiteSpace(entity.SignatureProofPath))
                ModelState.Remove("SignatureProofFile");

            if (entity.NocAttached == true && string.IsNullOrWhiteSpace(entity.NocPath)
                && (model.NocFile == null || model.NocFile.Length == 0))
                ModelState.AddModelError("NocFile", "Please upload the NOC file");

            ValidateFile(model.IdentityProofFile, "IdentityProofFile");
            ValidateFile(model.SignatureProofFile, "SignatureProofFile");
            ValidateFile(model.NocFile, "NocFile");

            if (!ModelState.IsValid)
            {
                entity.Status = "ReturnedToApplicant";
                return View("~/Views/NameAvailability/Create.cshtml", entity);
            }

            if (model.IdentityProofFile != null && model.IdentityProofFile.Length > 0)
                entity.IdentityProofPath = await SaveFile(model.IdentityProofFile);
            if (model.SignatureProofFile != null && model.SignatureProofFile.Length > 0)
                entity.SignatureProofPath = await SaveFile(model.SignatureProofFile);
            if (model.NocFile != null && model.NocFile.Length > 0)
                entity.NocPath = await SaveFile(model.NocFile);

            entity.Status = "ReturnedToApplicant";
            entity.ModifiedDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var engine = new WorkflowEngineService<FirmNameAvailability>(
                _context, _context, NameServicesWorkflowConfig.NameAvailabilityFirmServiceType,
                NameServicesWorkflowConfig.Department, requirePaymentAtInspection: false);
            var result = await engine.ResubmitAsync(entity.Id, userId);

            if (!result.Success)
            {
                entity.Status = "ReturnedToApplicant";
                ModelState.AddModelError(string.Empty, result.Error ?? "The application could not be resubmitted.");
                return View("~/Views/NameAvailability/Create.cshtml", entity);
            }

            TempData["Success"] = "Name availability request for the Firm resubmitted successfully. Reference No: " + entity.Id;
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Only PDF, at most 1 MB (the service's stated rule).</summary>
        private void ValidateFile(IFormFile? file, string key)
        {
            if (file == null || file.Length == 0) return;

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext != ".pdf")
                ModelState.AddModelError(key, "Only PDF file is allowed");
            else if (file.Length > 1024 * 1024)
                ModelState.AddModelError(key, "Maximum size of uploading file is 1MB");
        }

        private async Task<string?> SaveFile(IFormFile? file)
        {
            if (file == null || file.Length == 0) return null;

            var folder = Path.Combine(_env.WebRootPath, "uploads", "nameavailability", UploadFolder);
            Directory.CreateDirectory(folder);

            var fileName = Guid.NewGuid() + Path.GetExtension(file.FileName);
            using var stream = new FileStream(Path.Combine(folder, fileName), FileMode.Create);
            await file.CopyToAsync(stream);

            return $"/uploads/nameavailability/{UploadFolder}/{fileName}";
        }
    }
}
