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
    /// Firms - Request for Name/Business Place/Partners (Name Change of Firms).
    /// Every submitted request is saved as a row of dbo.FirmNameChangeRequest;
    /// uploaded Change Request Forms (FORM II) are stored under wwwroot\uploads\firmnamechange\.
    /// Follows the same workflow pattern as EB / Water / Firm Registration.
    /// </summary>
    [Authorize]
    public class FirmNameChangeController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment _env;

        private const string UploadFolder = "firmnamechange";

        // Max upload size: 1 MB (same rule as the other name services).
        private const long MaxFileBytes = 1024 * 1024;

        private static readonly string[] AllowedExtensions = { ".pdf", ".jpg", ".jpeg", ".png" };

        public FirmNameChangeController(ApplicationDbContext context, IWebHostEnvironment env)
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

        private bool Owns(int? rowUserId, string? createdBy, int? userId) =>
            (userId.HasValue && rowUserId == userId.Value)
            || (rowUserId == null && !string.IsNullOrEmpty(createdBy) && createdBy == User.Identity?.Name);

        [HttpGet]
        public IActionResult Create()
        {
            ViewData["Title"] = "Name Change of Firms";
            ViewBag.IsEdit = false;
            return View(new FirmNameChangeRequest());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(FirmNameChangeRequest model)
        {
            ViewData["Title"] = "Name Change of Firms";
            ViewBag.IsEdit = false;

            // "Requested Change For" is mandatory: at least one option.
            if (!model.IsNameChange && !model.IsAddressChange && !model.IsPartnership && !model.IsOthers)
                ModelState.AddModelError(string.Empty, "Please select the change requested");

            ValidateFile(model.ChangeRequestFormFile, "ChangeRequestFormFile");

            if (!ModelState.IsValid)
                return View(model);

            var saved = await SaveFile(model.ChangeRequestFormFile);

            model.FormFileName = saved.FileName;
            model.FormFilePath = saved.RelativePath;
            model.FormContentType = saved.ContentType;
            model.FormFileSizeKB = saved.SizeKB;
            model.Remarks ??= string.Empty;
            model.RequestStatus = "Submitted";
            model.CurrentStage = "Initial Scrutiny";
            model.PaymentStatus = "NotRequested";
            model.CreatedBy = User.Identity?.Name;
            model.CreatedOn = DateTime.Now;
            model.IsActive = true;
            model.UserId = GetCurrentUserId();

            _context.FirmNameChangeRequests.Add(model);
            await _context.SaveChangesAsync();

            TempData["Success"] = "Name Change of Firms request saved successfully. Reference No: " + model.RequestId;
            return RedirectToAction(nameof(Index));
        }

        /// <summary>My Applications list — only the logged-in citizen's requests.</summary>
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewData["Title"] = "Name Change of Firms";

            var userId = GetCurrentUserId();
            var uid = userId ?? -1;
            var uname = User.Identity?.Name;

            var rows = await _context.FirmNameChangeRequests
                .AsNoTracking()
                .Where(r => r.UserId == uid || (r.UserId == null && uname != null && r.CreatedBy == uname))
                .OrderByDescending(r => r.RequestId)
                .ToListAsync();

            return View(rows);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var row = await _context.FirmNameChangeRequests.AsNoTracking()
                .FirstOrDefaultAsync(r => r.RequestId == id);
            if (row == null) return NotFound();

            if (!Owns(row.UserId, row.CreatedBy, GetCurrentUserId()))
            {
                TempData["Error"] = "You do not have permission to view this application.";
                return RedirectToAction(nameof(Index));
            }

            ViewData["Title"] = "Name Change of Firms";
            ViewBag.CurrentStage = row.CurrentStage;
            ViewBag.ServiceType = NameServicesWorkflowConfig.NameChangeFirmServiceType;
            ViewBag.History = await _context.WorkflowHistories.AsNoTracking()
                .Where(h => h.ServiceType == NameServicesWorkflowConfig.NameChangeFirmServiceType && h.ApplicationId == id)
                .OrderBy(h => h.ActionDate)
                .ToListAsync();
            ViewBag.Payment = null;
            ViewBag.SubmittedOn = (DateTime?)row.CreatedOn;

            return View(row);
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var row = await _context.FirmNameChangeRequests.AsNoTracking()
                .FirstOrDefaultAsync(r => r.RequestId == id);
            if (row == null) return NotFound();

            if (!Owns(row.UserId, row.CreatedBy, GetCurrentUserId()))
            {
                TempData["Error"] = "You do not have permission to edit this application.";
                return RedirectToAction(nameof(Index));
            }

            if (!string.Equals(row.Status, "ReturnedToApplicant", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Only applications returned for correction can be edited.";
                return RedirectToAction(nameof(Details), new { id });
            }

            ViewData["Title"] = "Name Change of Firms";
            ViewBag.IsEdit = true;
            return View("Create", row);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, FirmNameChangeRequest model)
        {
            ViewData["Title"] = "Name Change of Firms";
            ViewBag.IsEdit = true;

            var entity = await _context.FirmNameChangeRequests.FirstOrDefaultAsync(r => r.RequestId == id);
            if (entity == null) return NotFound();

            var userId = GetCurrentUserId();
            if (!Owns(entity.UserId, entity.CreatedBy, userId))
            {
                TempData["Error"] = "You do not have permission to edit this application.";
                return RedirectToAction(nameof(Index));
            }

            if (!string.Equals(entity.Status, "ReturnedToApplicant", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Only applications returned for correction can be edited.";
                return RedirectToAction(nameof(Details), new { id });
            }

            entity.ApplicationNo = model.ApplicationNo;
            entity.ChallanNo = model.ChallanNo;
            entity.ChallanDate = model.ChallanDate;
            entity.Amount = model.Amount;
            entity.IsNameChange = model.IsNameChange;
            entity.IsAddressChange = model.IsAddressChange;
            entity.IsPartnership = model.IsPartnership;
            entity.IsOthers = model.IsOthers;
            entity.Remarks = model.Remarks;

            if (!entity.IsNameChange && !entity.IsAddressChange && !entity.IsPartnership && !entity.IsOthers)
                ModelState.AddModelError(string.Empty, "Please select the change requested");

            if (model.ChangeRequestFormFile == null && !string.IsNullOrWhiteSpace(entity.FormFilePath))
                ModelState.Remove("ChangeRequestFormFile");

            ValidateFile(model.ChangeRequestFormFile, "ChangeRequestFormFile");

            if (!ModelState.IsValid)
            {
                entity.Status = "ReturnedToApplicant";
                return View("Create", entity);
            }

            if (model.ChangeRequestFormFile != null && model.ChangeRequestFormFile.Length > 0)
            {
                var saved = await SaveFile(model.ChangeRequestFormFile);
                entity.FormFileName = saved.FileName;
                entity.FormFilePath = saved.RelativePath;
                entity.FormContentType = saved.ContentType;
                entity.FormFileSizeKB = saved.SizeKB;
            }

            entity.Remarks ??= string.Empty;
            entity.ModifiedBy = User.Identity?.Name;
            entity.ModifiedOn = DateTime.Now;
            entity.UserId ??= userId;
            entity.Status = "ReturnedToApplicant";
            await _context.SaveChangesAsync();

            var engine = new WorkflowEngineService<FirmNameChangeRequest>(
                _context, _context, NameServicesWorkflowConfig.NameChangeFirmServiceType,
                NameServicesWorkflowConfig.Department, requirePaymentAtInspection: false);
            var result = await engine.ResubmitAsync(entity.RequestId, userId);

            if (!result.Success)
            {
                entity.Status = "ReturnedToApplicant";
                ModelState.AddModelError(string.Empty, result.Error ?? "The application could not be resubmitted.");
                return View("Create", entity);
            }

            TempData["Success"] = "Name Change of Firms request resubmitted successfully. Reference No: " + entity.RequestId;
            return RedirectToAction(nameof(Index));
        }

        /// <summary>PDF or image (JPG/PNG), at most 1 MB.</summary>
        private void ValidateFile(IFormFile? file, string key)
        {
            if (file == null || file.Length == 0) return;

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(ext))
                ModelState.AddModelError(key, "Only PDF, JPG or PNG file is allowed");
            else if (file.Length > MaxFileBytes)
                ModelState.AddModelError(key, "Maximum size of uploading file is 1MB");
        }

        private async Task<(string FileName, string RelativePath, string ContentType, int SizeKB)> SaveFile(IFormFile? file)
        {
            if (file == null || file.Length == 0)
                return (string.Empty, string.Empty, string.Empty, 0);

            var folder = Path.Combine(_env.WebRootPath, "uploads", UploadFolder);
            Directory.CreateDirectory(folder);

            var fileName = Guid.NewGuid() + Path.GetExtension(file.FileName);
            using (var stream = new FileStream(Path.Combine(folder, fileName), FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            var contentType = string.IsNullOrWhiteSpace(file.ContentType)
                ? "application/octet-stream"
                : file.ContentType;

            return (file.FileName,
                    $"/uploads/{UploadFolder}/{fileName}",
                    contentType,
                    (int)Math.Ceiling(file.Length / 1024.0));
        }
    }
}
