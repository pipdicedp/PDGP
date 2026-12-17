using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using InvestPuducherry.Data;
using InvestPuducherry.Models;
using InvestPuducherry.Services;
using WaterConnection.Data;
using WaterConnection.Models;
using InvestPuducherry.Helpers;

namespace WaterConnection.Controllers
{
    // Deliberately thin — all Forward/Revert/Approve/Reject/Return/Payment
    // business logic lives in WorkflowEngineService<WaterConnectionApplication>
    // (InvestPuducherry.Services), shared with every other service. This
    // controller's job is just: auth/claims, fetching Water-specific preview
    // data, and translating engine results into HTTP responses.
    [Authorize(Roles = "Officer")]
    public class WaterOfficerController : Controller
    {
        private const string ServiceType = "Water";

        private readonly WaterApplicationDbContext _waterContext;
        private readonly ApplicationDbContext _sharedContext;
        private readonly IFileEncryptionService _encryption;
        private readonly WorkflowEngineService<WaterConnectionApplication> _engine;
        private readonly ServiceApprovalDocumentService _approvalDocs;
        private readonly OnlineApprovalLetterBuilder _letters;
        private readonly ILogger<WaterOfficerController> _logger;

        public WaterOfficerController(WaterApplicationDbContext waterContext, ApplicationDbContext sharedContext, IFileEncryptionService encryption,
                                      ServiceApprovalDocumentService approvalDocs, OnlineApprovalLetterBuilder letters, ILogger<WaterOfficerController> logger)
        {
            _approvalDocs = approvalDocs;
            _letters = letters;
            _logger = logger;
            _waterContext = waterContext;
            _sharedContext = sharedContext;
            _encryption = encryption;
            _engine = new WorkflowEngineService<WaterConnectionApplication>(waterContext, sharedContext, ServiceType);
        }

        // ---------------- Helpers ----------------

        private int? GetCurrentOfficerId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return int.TryParse(idClaim, out var id) ? id : (int?)null;
        }

        private string? GetCurrentDesignation() => User.FindFirst("Designation")?.Value;

        // Only officers whose own Department is "Water" can work this
        // queue — same Officers table/login as every other service, but an
        // officer only ever sees the department they belong to.
        private async Task<Officer?> GetCurrentWaterOfficerAsync()
        {
            var officerId = GetCurrentOfficerId();
            if (officerId == null) return null;

            var officer = await _sharedContext.Officers.FindAsync(officerId.Value);
            if (officer == null || officer.Department != "Water") return null;
            return officer;
        }

        // ---------------- Dashboard ----------------
        // The actual queue is built in OfficerController.Index (Department
        // routes it there) — this just keeps "Index" resolvable so
        // _OfficerWorkflowPanel's "Back to Dashboard" link (Url.Action("Index"),
        // no controller specified — resolves to whichever controller renders
        // it) still works from this controller too.

        [HttpGet]
        public IActionResult Index() => RedirectToAction("Index", "Officer");

        // ---------------- Application detail + workflow panel ----------------

        [HttpGet]
        public async Task<IActionResult> ViewApplication(int id)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var application = await _waterContext.WaterConnectionApplications
                .Include(a => a.Purpose)
                .Include(a => a.Department)
                .Include(a => a.Section)
                .Include(a => a.Contractor)
                .Include(a => a.Area)
                .Include(a => a.NameAddressVerification)
                .Include(a => a.OwnershipVerification)
                .Include(a => a.Documents)
                .FirstOrDefaultAsync(a => a.ApplicationId == id);

            if (application == null) return NotFound();

            var currentStage = application.CurrentStage;

            var forwardableByStage = await _engine.GetForwardableOfficersAsync(currentStage, officer.OfficerId);
            var (history, officerNames, revertTarget) = await _engine.GetHistoryContextAsync(id, currentStage);
            var (stageDocuments, stageDocOfficerNames) = await _engine.GetStageDocumentsAsync(id);
            var payment = await _engine.GetPaymentAsync(id);

            ViewBag.CurrentStage = currentStage;
            ViewBag.IsFinalStage = _engine.IsFinalStage(currentStage);
            // Final-stage "View Approval Document" button (the Water letter the applicant will download).
            ViewBag.ApprovalDocumentUrl = Url.Action(nameof(ApprovalDocument), new { id });
            ViewBag.ForwardableByStage = forwardableByStage;
            ViewBag.WorkflowHistory = history;
            ViewBag.OfficerNames = officerNames;
            ViewBag.RevertTarget = revertTarget;
            ViewBag.StageDocuments = stageDocuments;
            ViewBag.StageDocumentOfficerNames = stageDocOfficerNames;
            ViewBag.CanUploadStageDocument = currentStage == "Verification" || currentStage == "Inspection";
            ViewBag.ExistingStageDocumentForCurrentStage = stageDocuments.FirstOrDefault(d => d.Stage == currentStage);
            ViewBag.Payment = payment;
            ViewBag.SubmittedDate = application.ApplicationDate;

            return View(application);
        }

        // ---------------- Forward / Revert ----------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForwardToOfficer(int id, int officerId, string targetStage, string remarks)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var result = await _engine.ForwardToOfficerAsync(id, officerId, targetStage, remarks, officer.OfficerId);
            if (!result.Success) return BadRequest(new { error = result.Error });

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "forward";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RevertToPreviousOfficer(int id, string remarks)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var result = await _engine.RevertToPreviousOfficerAsync(id, remarks, officer.OfficerId);
            if (!result.Success) return BadRequest(new { error = result.Error });

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "revert";
            return RedirectToAction(nameof(Index));
        }

        // ---------------- Approval document (the GM reviews / edits the Water letter before approving) ----------------

        // The officer holding the application at the Approval stage (or, if it is unassigned, any officer whose
        // designation owns that stage) may edit the letter until it is approved or rejected.
        private bool CanEditApprovalDocument(WaterConnectionApplication app, Officer officer)
        {
            if (!_engine.IsFinalStage(app.CurrentStage) || app.Status == "Approved" || app.Status == "Rejected") return false;
            if (app.AssignedOfficerId.HasValue) return app.AssignedOfficerId.Value == officer.OfficerId;
            return string.Equals(officer.Designation, OfficerWorkflow.StageToDesignation[app.CurrentStage], StringComparison.OrdinalIgnoreCase);
        }

        [HttpGet]
        public async Task<IActionResult> ApprovalDocument(int id)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();
            var app = await _waterContext.WaterConnectionApplications.AsNoTracking().FirstOrDefaultAsync(a => a.ApplicationId == id);
            if (app == null) return NotFound();

            var canEdit = CanEditApprovalDocument(app, officer);
            var state = await _approvalDocs.GetAsync(ServiceApprovalDocumentService.WaterService, id,
                () => _letters.BuildWaterAsync(id, canEdit ? officer : null));
            return View(new ApprovalDocumentVm
            {
                ApplicationId = id,
                Heading = "Water Connection",
                Subheading = app.Name + " \u2022 Application No. " + app.ApplicationId,
                Status = app.Status ?? string.Empty,
                CurrentStage = app.CurrentStage,
                Blocks = state.Blocks,
                CanEdit = canEdit,
                IsEdited = state.IsEdited,
                LastEditedBy = state.LastEditedBy,
                LastEditedDate = state.LastEditedUtc
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveApprovalDocument(int id, [FromBody] ApprovalDocumentSaveRequest request)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();
            var app = await _waterContext.WaterConnectionApplications.AsNoTracking().FirstOrDefaultAsync(a => a.ApplicationId == id);
            if (app == null) return NotFound();
            if (!CanEditApprovalDocument(app, officer)) return BadRequest(new { error = "This document can no longer be edited by you." });

            var blocks = CafApprovalDocumentModel.Sanitize(request?.Blocks, out var error);
            if (blocks == null) return BadRequest(new { error });

            await _approvalDocs.SaveAsync(ServiceApprovalDocumentService.WaterService, id, blocks, officer.OfficerId);
            return Json(new { ok = true, savedAt = DateTime.Now.ToString("dd-MM-yyyy hh:mm tt") });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetApprovalDocument(int id)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();
            var app = await _waterContext.WaterConnectionApplications.AsNoTracking().FirstOrDefaultAsync(a => a.ApplicationId == id);
            if (app == null) return NotFound();
            if (!CanEditApprovalDocument(app, officer)) return BadRequest(new { error = "This document can no longer be edited by you." });

            await _approvalDocs.ResetAsync(ServiceApprovalDocumentService.WaterService, id);
            return Json(new { ok = true });
        }

        [HttpGet]
        public async Task<IActionResult> ApprovalDocumentPdf(int id)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();
            var app = await _waterContext.WaterConnectionApplications.AsNoTracking().FirstOrDefaultAsync(a => a.ApplicationId == id);
            if (app == null) return NotFound();

            var canEdit = CanEditApprovalDocument(app, officer);
            var bytes = await _approvalDocs.RenderPdfAsync(ServiceApprovalDocumentService.WaterService, id,
                () => _letters.BuildWaterAsync(id, canEdit ? officer : null));
            Response.Headers["Cache-Control"] = "no-store";
            return File(bytes, "application/pdf");
        }

        // ---------------- Final Approval ----------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveApplication(int id, string? remarks)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var result = await _engine.ApproveApplicationAsync(id, remarks);
            if (!result.Success) return BadRequest(new { error = result.Error });

            // Freeze the letter as the GM left it (generates it if he never opened it). If this fails the approval
            // still stands: the applicant's download falls back to generating the same letter.
            try { await _approvalDocs.EnsureSnapshotAsync(ServiceApprovalDocumentService.WaterService, id, () => _letters.BuildWaterAsync(id, officer)); }
            catch (Exception ex) { _logger.LogError(ex, "Could not snapshot the Water approval document of application {Id}", id); }

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "approve";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectApplication(int id, string remarks)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var result = await _engine.RejectApplicationAsync(id, remarks);
            if (!result.Success) return BadRequest(new { error = result.Error });

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "reject";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReturnToApplicant(int id, string remarks)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var result = await _engine.ReturnToApplicantAsync(id, remarks);
            if (!result.Success) return BadRequest(new { error = result.Error });

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "return";
            return RedirectToAction(nameof(Index));
        }

        // ---------------- Inspection-stage payment ----------------

        // Fixed amounts — adjust here if Water's fee differs from TradeLicence's.
        private const decimal PaymentAmount = 1000m;
        private const decimal ExtraCharge = 500m;

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendPaymentRequest(int id)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var result = await _engine.SendPaymentRequestAsync(id, PaymentAmount, ExtraCharge);
            if (!result.Success) return BadRequest(new { error = result.Error });

            TempData["OfficerActionMessage"] = result.Message;
            TempData["OfficerActionType"] = "payment";
            return RedirectToAction(nameof(ViewApplication), new { id });
        }

        // ---------------- Stage document upload/preview/download ----------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadStageDocument(int id, IFormFile file)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            if (file == null || file.Length == 0)
                return BadRequest(new { error = "Please choose a file to upload." });

            var application = await _waterContext.WaterConnectionApplications.FindAsync(id);
            if (application == null) return NotFound();

            var currentStage = application.CurrentStage;
            if (currentStage != "Verification" && currentStage != "Inspection")
                return BadRequest(new { error = "A supporting document can only be uploaded at the Verification or Inspection stage." });

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var (cipherBytes, iv) = _encryption.Encrypt(ms.ToArray());

            var doc = await _engine.UploadStageDocumentAsync(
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
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var doc = await _engine.GetStageDocumentByIdAsync(docId);
            if (doc?.FileData == null || doc.FileIV == null) return NotFound();

            var bytes = _encryption.Decrypt(doc.FileData, doc.FileIV);
            return File(bytes, doc.ContentType ?? "application/octet-stream");
        }

        [HttpGet]
        public async Task<IActionResult> DownloadStageDocument(int docId)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var doc = await _engine.GetStageDocumentByIdAsync(docId);
            if (doc?.FileData == null || doc.FileIV == null) return NotFound();

            var bytes = _encryption.Decrypt(doc.FileData, doc.FileIV);
            return File(bytes, doc.ContentType ?? "application/octet-stream", doc.FileName ?? "document");
        }

        // ---------------- Citizen-uploaded documents (unencrypted, per ApplicationDocument.cs) ----------------
        // Same byte-signature detection as WaterConnectionController.Document,
        // but WITHOUT the ownership check — an officer reviewing the
        // application isn't its owner, so that check would wrongly block them.
        [HttpGet]
        public async Task<IActionResult> OfficerDocument(int id, bool download = false)
        {
            var officer = await GetCurrentWaterOfficerAsync();
            if (officer == null) return Forbid();

            var doc = await _waterContext.ApplicationDocuments.FirstOrDefaultAsync(d => d.DocumentId == id);
            if (doc == null || doc.FileContent == null || doc.FileContent.Length == 0)
                return NotFound();

            var (contentType, extension) = DetectFileType(doc.FileContent);
            var baseName = string.IsNullOrWhiteSpace(doc.DocumentPurpose) ? "document" : doc.DocumentPurpose;
            var fileName = $"{baseName}-{doc.DocumentId}{extension}";

            var disposition = download ? "attachment" : "inline";
            Response.Headers.Append("Content-Disposition", $"{disposition}; filename=\"{fileName}\"");

            return File(doc.FileContent, contentType);
        }

        // Identifies common document/image formats by their byte signature
        // ("magic numbers") — no filename/MIME column exists to read from.
        private static (string ContentType, string Extension) DetectFileType(byte[] bytes)
        {
            if (bytes.Length >= 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46)
                return ("application/pdf", ".pdf");

            if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
                return ("image/jpeg", ".jpg");

            if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
                && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
                return ("image/png", ".png");

            if (bytes.Length >= 6 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38
                && (bytes[4] == 0x37 || bytes[4] == 0x39) && bytes[5] == 0x61)
                return ("image/gif", ".gif");

            return ("application/octet-stream", "");
        }
    }
}
