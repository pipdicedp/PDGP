using System;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Helpers;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models;
using InvestPuducherry.Services;

namespace InvestPuducherry.Controllers
{
    /// <summary>
    /// Thin shared-workflow controller for the four name services
    /// (Name Availability of Societies/Firms, Name Change of Society/Firms).
    /// All Forward / Revert / Approve / Reject / Return / Stage-document logic
    /// lives in the shared WorkflowEngineService; only the service-specific
    /// identity, display fields and decision fields are supplied by subclasses.
    /// </summary>
    [Authorize(Roles = "Officer")]
    public abstract class NameServiceWorkflowController<TApp> : Controller where TApp : class, IWorkflowApplication
    {
        protected readonly ApplicationDbContext _context;
        protected readonly IFileEncryptionService _encryption;

        protected NameServiceWorkflowController(ApplicationDbContext context, IFileEncryptionService encryption)
        {
            _context = context;
            _encryption = encryption;
        }

        protected abstract string ServiceType { get; }
        protected abstract DbSet<TApp> Applications { get; }
        protected abstract string DisplayNameFor(TApp app);
        protected abstract string ContactFor(TApp app);
        protected abstract DateTime SubmittedDateFor(TApp app);

        private WorkflowEngineService<TApp> CreateEngine() =>
            new(_context, _context, ServiceType, NameServicesWorkflowConfig.Department,
                requirePaymentAtInspection: false);

        private int? GetCurrentOfficerId()
        {
            var raw = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return int.TryParse(raw, out var id) ? id : null;
        }

        protected async Task<Officer?> GetAuthorizedOfficerAsync()
        {
            var officerId = GetCurrentOfficerId();
            if (officerId == null) return null;

            var officer = await _context.Officers.FindAsync(officerId.Value);
            if (officer == null) return null;

            if (NameServicesWorkflowConfig.IsSocietyDepartment(officer.Department)
                && NameServicesWorkflowConfig.IsSocietyStageDesignation(officer.Designation)) return officer;
            return null;
        }

        private static string? ActionBlockedReason(TApp app) =>
            string.Equals(app.Status, "Submitted", StringComparison.OrdinalIgnoreCase)
                ? null
                : $"This application is '{app.Status}' and can no longer be actioned.";

        // ---------------- Shared ViewApplication context ----------------

        protected async Task PopulateWorkflowViewBagAsync(TApp app, Officer officer)
        {
            var engine = CreateEngine();
            var currentStage = app.CurrentStage;
            var isDecided = !string.Equals(app.Status, "Submitted", StringComparison.OrdinalIgnoreCase);

            var (history, officerNames, revertTarget) = await engine.GetHistoryContextAsync(app.ApplicationId, currentStage);
            var (stageDocuments, stageDocOfficerNames) = await engine.GetStageDocumentsAsync(app.ApplicationId);

            var forwardable = await engine.GetForwardableOfficersAsync(currentStage, officer.OfficerId);

            ViewBag.CurrentStage = currentStage;
            ViewBag.CurrentOfficer = officer;
            ViewBag.CurrentOfficerStage = OfficerWorkflow.StagesForDesignation(officer.Designation).FirstOrDefault();
            ViewBag.IsFinalStage = isDecided || engine.IsFinalStage(currentStage);
            ViewBag.AdminOverride = false;
            ViewBag.IsDecided = isDecided;
            ViewBag.DecisionStatus = app.Status;
            // Never offer an officer's own designation as a forward target —
            // when SOCMANAGER opens an application, only the later hierarchy
            // (Inspection / Approval) is shown, not SOCMANAGER again.
            ViewBag.ForwardableByStage = forwardable
                .Where(x => !string.Equals(x.Officer.Designation, officer.Designation, StringComparison.OrdinalIgnoreCase))
                .ToList();
            ViewBag.WorkflowHistory = history;
            ViewBag.OfficerNames = officerNames;
            ViewBag.RevertTarget = revertTarget;
            ViewBag.StageDocuments = stageDocuments;
            ViewBag.StageDocumentOfficerNames = stageDocOfficerNames;
            ViewBag.CanUploadStageDocument = !isDecided && (currentStage == "Verification" || currentStage == "Inspection");
            ViewBag.ExistingStageDocumentForCurrentStage = stageDocuments.FirstOrDefault(d => d.Stage == currentStage);
            ViewBag.Payment = null;
            ViewBag.SubmittedDate = SubmittedDateFor(app);
            ViewBag.ServiceType = ServiceType;
            ViewBag.ApplicantDisplayName = DisplayNameFor(app);
            ViewBag.ApplicantContact = ContactFor(app);
            // These four services have no applicant-payment step (like Fire NOC / CAF).
            ViewBag.HidePayment = true;
            ViewBag.HideFinalActions = isDecided;
            ViewBag.HideReturnToApplicant = isDecided;
        }

        // ---------------- Decision hooks (service-specific fields) ----------------

        protected virtual string? ValidateApprove(TApp app, string? remarks, string? selectedName) => null;
        protected virtual string? ValidateReject(TApp app, string? remarks) =>
            string.IsNullOrWhiteSpace(remarks) ? "Please enter remarks before rejecting the request." : null;

        protected virtual Task AfterApproveAsync(TApp app, Officer officer, string? remarks, string? selectedName) =>
            Task.CompletedTask;

        protected virtual Task AfterRejectAsync(TApp app, Officer officer, string? remarks) =>
            Task.CompletedTask;

        // ---------------- Shared panel action endpoints ----------------

        // Keeps "Index" resolvable for _OfficerWorkflowPanel's "Back to Dashboard" link.
        [HttpGet]
        public IActionResult Index() => RedirectToAction("Index", "Officer");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForwardToOfficer(int id, int officerId, string targetStage, string? remarks)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var app = await Applications.FindAsync(id);
            if (app == null) return NotFound();
            var blocked = ActionBlockedReason(app);
            if (blocked != null) return BadRequest(new { error = blocked });

            var targetOfficer = await _context.Officers.FindAsync(officerId);
            if (targetOfficer == null)
                return BadRequest(new { error = "Please choose a valid officer to forward to." });
            if (string.Equals(targetOfficer.Designation, officer.Designation, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { error = "You cannot forward an application to your own designation." });

            var result = await CreateEngine().ForwardToOfficerAsync(id, officerId, targetStage, remarks, officer.OfficerId);
            if (!result.Success) return BadRequest(new { error = result.Error });

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "forward";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RevertToPreviousOfficer(int id, string? remarks)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var app = await Applications.FindAsync(id);
            if (app == null) return NotFound();
            var blocked = ActionBlockedReason(app);
            if (blocked != null) return BadRequest(new { error = blocked });

            var result = await CreateEngine().RevertToPreviousOfficerAsync(id, remarks, officer.OfficerId);
            if (!result.Success) return BadRequest(new { error = result.Error });

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "revert";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveApplication(int id, string? remarks, string? selectedName = null)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var app = await Applications.FindAsync(id);
            if (app == null) return NotFound();
            var blocked = ActionBlockedReason(app);
            if (blocked != null) return BadRequest(new { error = blocked });

            var validationError = ValidateApprove(app, remarks, selectedName);
            if (validationError != null) return BadRequest(new { error = validationError });

            var engine = CreateEngine();
            var result = await engine.ApproveApplicationAsync(id, remarks);
            if (!result.Success) return BadRequest(new { error = result.Error });

            await AfterApproveAsync(app, officer, remarks, selectedName);
            await _context.SaveChangesAsync();

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "approve";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectApplication(int id, string? remarks)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var app = await Applications.FindAsync(id);
            if (app == null) return NotFound();
            var blocked = ActionBlockedReason(app);
            if (blocked != null) return BadRequest(new { error = blocked });

            var validationError = ValidateReject(app, remarks);
            if (validationError != null) return BadRequest(new { error = validationError });

            var engine = CreateEngine();
            var result = await engine.RejectApplicationAsync(id, remarks);
            if (!result.Success) return BadRequest(new { error = result.Error });

            await AfterRejectAsync(app, officer, remarks);
            await _context.SaveChangesAsync();

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "reject";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReturnToApplicant(int id, string? remarks)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var app = await Applications.FindAsync(id);
            if (app == null) return NotFound();
            var blocked = ActionBlockedReason(app);
            if (blocked != null) return BadRequest(new { error = blocked });

            var result = await CreateEngine().ReturnToApplicantAsync(id, remarks, officer.OfficerId);
            if (!result.Success) return BadRequest(new { error = result.Error });

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "return";
            return RedirectToAction(nameof(Index));
        }

        // No applicant-payment step for the four name services.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SendPaymentRequest(int id) =>
            BadRequest(new { error = "This service has no applicant-payment step." });

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadStageDocument(int id, IFormFile file)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            if (file == null || file.Length == 0)
                return BadRequest(new { error = "Please choose a file to upload." });

            var app = await Applications.FindAsync(id);
            if (app == null) return NotFound();

            var currentStage = app.CurrentStage;
            if (currentStage != "Verification" && currentStage != "Inspection")
                return BadRequest(new { error = "A supporting document can only be uploaded at the Verification or Inspection stage." });

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var (cipherBytes, iv) = _encryption.Encrypt(ms.ToArray());

            var doc = await CreateEngine().UploadStageDocumentAsync(
                id, currentStage, officer.OfficerId, file.FileName, file.ContentType, cipherBytes, iv);

            return Json(new
            {
                docId = doc.WorkflowSupportingDocumentId,
                fileName = doc.FileName,
                contentType = doc.ContentType,
                uploadedDate = doc.UploadedDate.ToLocalTime().ToString("dd-MM-yyyy hh:mm tt")
            });
        }

        [HttpGet]
        public async Task<IActionResult> PreviewStageDocument(int docId)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var doc = await CreateEngine().GetStageDocumentByIdAsync(docId);
            if (doc == null || doc.ServiceType != ServiceType || doc.FileData == null || doc.FileIV == null) return NotFound();

            var bytes = _encryption.Decrypt(doc.FileData, doc.FileIV);
            return File(bytes, doc.ContentType ?? "application/octet-stream");
        }

        [HttpGet]
        public async Task<IActionResult> DownloadStageDocument(int docId)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var doc = await CreateEngine().GetStageDocumentByIdAsync(docId);
            if (doc == null || doc.ServiceType != ServiceType || doc.FileData == null || doc.FileIV == null) return NotFound();

            var bytes = _encryption.Decrypt(doc.FileData, doc.FileIV);
            return File(bytes, doc.ContentType ?? "application/octet-stream", doc.FileName ?? "document");
        }
    }
}
