using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using InvestPuducherry.Data;
using InvestPuducherry.Helpers;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models;
using InvestPuducherry.Models.Caf;
using InvestPuducherry.Services;

namespace InvestPuducherry.Controllers
{
    /// <summary>
    /// The Common Application Form (CAF): a 5-step wizard, one step per
    /// dbo.caf_* table (see CafFormMetadata). Each step is its own page —
    /// "Save &amp; Next" really does save that step's table before moving on,
    /// as asked for, rather than only saving at the very end.
    ///
    /// Route is the literal "common_application_form" the dashboard link
    /// points at (see _UserLayout.cshtml), not the default
    /// /CommonApplicationForm/... MVC route.
    ///
    /// loginid (the primary key of every CAF table) is the citizen's own
    /// UserId — the same id AccountController puts in the login cookie — so
    /// each citizen has exactly one CAF application tied to their account.
    /// If your deployment instead wants one CAF loginid to be independent of
    /// the citizen's UserId (e.g. so one citizen could start several CAF
    /// applications), that needs a separate "application list" screen in
    /// front of this controller; ask and I'll add it.
    /// </summary>
    [Authorize]
    [Route("common_application_form")]
    public class CommonApplicationFormController : Controller
    {
        private readonly ICafFormService _service;
        private readonly ILogger<CommonApplicationFormController> _logger;
        private readonly ApplicationDbContext _context;

        private readonly ICafCertificateGenerator _certificates;

        public CommonApplicationFormController(ICafFormService service, ILogger<CommonApplicationFormController> logger, ApplicationDbContext context, ICafCertificateGenerator certificates)
        {
            _certificates = certificates;
            _service = service;
            _logger = logger;
            _context = context;
        }

        private long? GetLoginId()
        {
            var raw = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return long.TryParse(raw, out var id) ? id : null;
        }

        // /common_application_form (the menu link) = "resume where you left off": jump to the first
        // step that hasn't been saved yet, or to the Application Preview once every step is saved,
        // or to the preview (read-only) if the form was already submitted.
        [HttpGet("")]
        public async Task<IActionResult> Resume()
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            if (await IsSubmittedAsync(loginId.Value)) return RedirectToAction("TrackStatus");

            var saved = await _service.GetSavedStepNumbersAsync(CafFormMetadata.Steps, loginId.Value);
            var next = CafFormMetadata.Steps
                .OrderBy(s => s.Number)
                .FirstOrDefault(s => !saved.Contains(s.Number));

            if (next == null) return RedirectToAction("Preview");

            if (next.Number > CafFormMetadata.MinStep)
                TempData["CafMessage"] = $"Welcome back! Continuing from {next.Title}, where you left off.";

            return RedirectToAction("Step", new { step = next.Number });
        }

        [HttpGet("{step:int}")]
        public async Task<IActionResult> Step(int step)
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            // Once submitted the form is read-only — send the applicant to the Application Preview instead.
            if (await IsSubmittedAsync(loginId.Value)) return RedirectToAction("Preview");

            var stepDef = CafFormMetadata.ByNumber(step);
            if (stepDef == null) return NotFound();

            var basicExists = await _service.BasicDetailsExistAsync(loginId.Value);
            if (!basicExists && stepDef.Key != "basic")
            {
                TempData["CafMessage"] = "Please save Basic Details first.";
                return RedirectToAction("Step", new { step = CafFormMetadata.MinStep });
            }

            var vm = await BuildViewModelAsync(stepDef, loginId.Value, basicExists);

            if (TempData["CafMessage"] is string msg) vm.SuccessMessage = msg;

            return View("Step", vm);
        }

        // ---------------- Preview & Submit ----------------



        // 9 documents x 5 MB each, plus headroom. The global 25 MB request-body cap in Program.cs
        // is too small for the documents step, so it is raised for this action only (the
        // multipart form limit is raised globally in Program.cs for the reason noted there).
        [HttpPost("{step:int}")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(52_428_800)]
        public async Task<IActionResult> SaveStep(int step, [FromForm] IFormCollection form)
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            // Once submitted the form is read-only — send the applicant to the Application Preview instead.
            if (await IsSubmittedAsync(loginId.Value)) return RedirectToAction("Preview");

            var stepDef = CafFormMetadata.ByNumber(step);
            if (stepDef == null) return NotFound();

            var basicExists = await _service.BasicDetailsExistAsync(loginId.Value);
            if (!basicExists && stepDef.Key != "basic")
            {
                TempData["CafMessage"] = "Please save Basic Details first.";
                return RedirectToAction("Step", new { step = CafFormMetadata.MinStep });
            }

            if (stepDef.Key == "documents")
                return await SaveDocumentsStepAsync(stepDef, loginId.Value, form, basicExists);

            var posted = stepDef.Fields.ToDictionary(f => f.Name, f => (string?)form[f.Name].ToString());
            try
            {
                await _service.SaveMainRowAsync(stepDef, loginId.Value, posted);
            }
            catch (SqlException ex)
            {
                // Log the real error for the developer; show the applicant a readable message
                // on the same step with everything they typed still in the form.
                _logger.LogError(ex, "CAF save failed on step {Step} ({Table}) for login {LoginId}: SQL error {Number}",
                    step, stepDef.TableName, loginId.Value, ex.Number);

                var errVm = await BuildViewModelAsync(stepDef, loginId.Value, basicExists);
                errVm.Values = posted;
                errVm.ErrorMessage = $"Could not save {stepDef.Title} (database error {ex.Number}). Please check the values entered and try again.";
                return View("Step", errVm);
            }

            // The last data step no longer submits — it hands over to the Application Preview,
            // where the applicant reviews everything and submits explicitly.
            var isLastStep = step == CafFormMetadata.MaxStep;
            if (isLastStep)
            {
                TempData["CafMessage"] = $"{stepDef.Title} saved. Please review your application before submitting.";
                return RedirectToAction("Preview");
            }

            TempData["CafMessage"] = $"{stepDef.Title} saved.";
            return RedirectToAction("Step", new { step = step + 1 });
        }

        // ---------------- Documents (Step 6) ----------------

        private static readonly string[] AllowedDocumentExtensions = { ".pdf", ".jpg", ".jpeg", ".png" };

        /// <summary>Content type from the file's first bytes (not its name), or null if it isn't a PDF/JPG/PNG.</summary>
        private static string? SniffContentType(byte[] b) => CafDocumentFiles.SniffContentType(b);

        private async Task<IActionResult> SaveDocumentsStepAsync(CafStepDef stepDef, long loginId, IFormCollection form, bool basicExists)
        {
            var toSave = new Dictionary<string, byte[]>();
            var problems = new List<string>();

            foreach (var doc in stepDef.Documents)
            {
                var file = form.Files.GetFile(doc.Column);
                if (file == null || file.Length == 0) continue;

                if (file.Length > CafFormMetadata.MaxDocumentBytes)
                {
                    problems.Add($"{doc.Label}: file is larger than 5 MB.");
                    continue;
                }

                var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
                if (!AllowedDocumentExtensions.Contains(ext))
                {
                    problems.Add($"{doc.Label}: only PDF, JPG or PNG files are accepted.");
                    continue;
                }

                using var ms = new MemoryStream();
                await file.CopyToAsync(ms);
                var bytes = ms.ToArray();

                if (SniffContentType(bytes) == null)
                {
                    problems.Add($"{doc.Label}: the file is not a valid PDF, JPG or PNG.");
                    continue;
                }

                toSave[doc.Column] = bytes;
            }

            try
            {
                if (toSave.Count > 0)
                    await _service.SaveDocumentsAsync(loginId, toSave);

                var onFile = await _service.GetDocumentSizesAsync(loginId);
                foreach (var doc in stepDef.Documents.Where(d => d.Required && !onFile.ContainsKey(d.Column)))
                    problems.Add($"{doc.Label}: this document is required.");
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "CAF document save failed for login {LoginId}: SQL error {Number}", loginId, ex.Number);
                problems.Add($"Could not save the documents (database error {ex.Number}). Please try again.");
            }

            if (problems.Count > 0)
            {
                var errVm = await BuildViewModelAsync(stepDef, loginId, basicExists);
                if (toSave.Count > 0)
                    errVm.SuccessMessage = $"{toSave.Count} document(s) uploaded.";
                errVm.ErrorMessage = "Some documents could not be saved. " + string.Join(" ", problems);
                return View("Step", errVm);
            }

            // The documents step is now the last data step, so it hands over to the Application Preview like every
            // other step did before it — the applicant reviews everything there and submits explicitly (and the
            // Submit action also resets the Industry officer's review when a returned CAF is submitted again).
            TempData["CafMessage"] = $"{stepDef.Title} saved. Please review your application before submitting.";
            return RedirectToAction("Preview");
        }

        /// <summary>Opens one of the applicant's own uploaded documents. loginid comes from the login cookie, never from the URL.</summary>
        [HttpGet("document/{column}")]
        public async Task<IActionResult> Document(string column)
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            var def = CafFormMetadata.DocumentByColumn(column);
            if (def == null) return NotFound();

            var bytes = await _service.GetDocumentAsync(loginId.Value, def.Column);
            if (bytes == null) return NotFound();

            var contentType = SniffContentType(bytes) ?? "application/octet-stream";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(bytes, contentType);
        }

        // ---------------- Sub-table rows (Add / Delete) ----------------

        [HttpPost("subrow/add")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddSubRow(int step, string subKey, [FromForm] IFormCollection form)
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            if (await IsSubmittedAsync(loginId.Value))
                return BadRequest(new { error = "This application has already been submitted and can no longer be changed." });

            var stepDef = CafFormMetadata.ByNumber(step);
            var subDef = stepDef?.SubTables.FirstOrDefault(s => s.Key == subKey);
            if (subDef == null) return NotFound();

            if (!await _service.BasicDetailsExistAsync(loginId.Value))
                return BadRequest(new { error = "Please save Basic Details first." });

            var hasAnyValue = subDef.Fields.Any(f => !string.IsNullOrWhiteSpace(form[f.Name].ToString()));
            if (!hasAnyValue)
                return BadRequest(new { error = "Please fill in at least one field before adding." });

            var posted = subDef.Fields.ToDictionary(f => f.Name, f => (string?)form[f.Name].ToString());
            var row = await _service.AddSubRowAsync(subDef, loginId.Value, posted);

            return Ok(new { success = true, id = row.Id, values = row.Values });
        }

        [HttpPost("subrow/delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteSubRow(int step, string subKey, long id)
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            if (await IsSubmittedAsync(loginId.Value))
                return BadRequest(new { error = "This application has already been submitted and can no longer be changed." });

            var stepDef = CafFormMetadata.ByNumber(step);
            var subDef = stepDef?.SubTables.FirstOrDefault(s => s.Key == subKey);
            if (subDef == null) return NotFound();

            var removed = await _service.DeleteSubRowAsync(subDef, loginId.Value, id);
            return removed ? Ok(new { success = true }) : NotFound(new { success = false });
        }

        // ---------------- Application Preview (6th tab) + Submit ----------------

        [HttpGet("preview")]
        public async Task<IActionResult> Preview()
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            var basicExists = await _service.BasicDetailsExistAsync(loginId.Value);
            if (!basicExists)
            {
                TempData["CafMessage"] = "Please save Basic Details first.";
                return RedirectToAction("Step", new { step = CafFormMetadata.MinStep });
            }

            var vm = await BuildPreviewAsync(loginId.Value, basicExists);
            // submitted applicants follow progress on the separate Track Status page; the preview only
            // carries the card when the Industry department returned the form for correction
            vm.ApplicantStatus = vm.IsSubmitted ? null : await BuildApplicantStatusAsync(loginId.Value, false);

            if (TempData["CafMessage"] is string msg) vm.SuccessMessage = msg;
            if (TempData["CafError"] is string err) vm.ErrorMessage = err;
            vm.JustSubmitted = TempData["CafSubmitted"] is true;

            return View("Preview", vm);
        }

        // ---------------- PDF downloads (applicant) ----------------

        // The applicant's full application: every section, sub-table and document slot, as it stands right now
        // (works before and after submitting).
        [HttpGet("download-pdf")]
        public async Task<IActionResult> DownloadPdf()
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            if (!await _service.BasicDetailsExistAsync(loginId.Value))
            {
                TempData["CafMessage"] = "Please save Basic Details first.";
                return RedirectToAction("Step", new { step = CafFormMetadata.MinStep });
            }

            var preview = await _service.LoadPreviewAsync(loginId.Value);
            var appliedOn = (await _service.GetSubmittedSummariesAsync(new[] { loginId.Value })).FirstOrDefault()?.AppliedOn;

            var bytes = CafPdfBuilder.BuildFullApplication(preview, loginId.Value, appliedOn);
            return File(bytes, "application/pdf", $"CAF_{loginId.Value}_Application.pdf");
        }

        // One-page slip with only the basic, important details.
        [HttpGet("download-acknowledgement")]
        public async Task<IActionResult> DownloadAcknowledgement()
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            if (!await _service.BasicDetailsExistAsync(loginId.Value))
            {
                TempData["CafMessage"] = "Please save Basic Details first.";
                return RedirectToAction("Step", new { step = CafFormMetadata.MinStep });
            }

            var preview = await _service.LoadPreviewAsync(loginId.Value);
            var appliedOn = (await _service.GetSubmittedSummariesAsync(new[] { loginId.Value })).FirstOrDefault()?.AppliedOn;

            var bytes = CafPdfBuilder.BuildAcknowledgement(preview, loginId.Value, appliedOn);
            return File(bytes, "application/pdf", $"CAF_{loginId.Value}_Acknowledgement.pdf");
        }

        // ---------------- Track Status (separate page) ----------------

        [HttpGet("status")]
        public async Task<IActionResult> TrackStatus()
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            if (!await _service.BasicDetailsExistAsync(loginId.Value))
            {
                TempData["CafMessage"] = "Please save Basic Details first.";
                return RedirectToAction("Step", new { step = CafFormMetadata.MinStep });
            }

            var isSubmitted = await IsSubmittedAsync(loginId.Value);

            return View("TrackStatus", new CafTrackStatusVm
            {
                LoginId = loginId.Value,
                IsSubmitted = isSubmitted,
                Summary = isSubmitted
                    ? (await _service.GetSubmittedSummariesAsync(new[] { loginId.Value })).FirstOrDefault()
                    : null,
                Status = await BuildApplicantStatusAsync(loginId.Value, isSubmitted)
            });
        }

        // ---------------- Certificate (Approved CAFs only, ONE download) ----------------

        [HttpGet("download-certificate")]
        public async Task<IActionResult> DownloadCertificate()
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            var review = await _context.CafIndustryReviews.AsNoTracking().FirstOrDefaultAsync(r => r.LoginId == loginId.Value);

            // checked here, not just hidden in the page: nothing before final approval, nothing twice
            if (review == null || review.Status != "Approved" || !await IsSubmittedAsync(loginId.Value))
                return BadRequest(new { error = "Certificate is available only for approved applications." });

            if (review.IsCertificateDownloaded)
                return BadRequest(new { error = "This certificate has already been downloaded and cannot be downloaded again." });

            // Approved before certificates existed: allocate the number now, from the approval date.
            if (string.IsNullOrEmpty(review.CertificateNumber))
            {
                var issued = review.LastActionDate ?? DateTime.UtcNow;
                var number = $"CAF/{DateTime.Now:yyyy}/{loginId.Value:D6}";
                await _context.CafIndustryReviews
                    .Where(r => r.LoginId == loginId.Value && r.CertificateNumber == null)
                    .ExecuteUpdateAsync(u => u
                        .SetProperty(r => r.CertificateNumber, number)
                        .SetProperty(r => r.CertificateIssuedDate, issued));
                review = await _context.CafIndustryReviews.AsNoTracking().FirstAsync(r => r.LoginId == loginId.Value);
            }

            var preview = await _service.LoadPreviewAsync(loginId.Value);
            var appliedOn = (await _service.GetSubmittedSummariesAsync(new[] { loginId.Value })).FirstOrDefault()?.AppliedOn;

            var data = CafCertificateData.From(preview, loginId.Value, review.CertificateNumber!,
                (review.CertificateIssuedDate ?? DateTime.UtcNow).ToLocalTime(), review.Remarks, appliedOn);
            var pdf = _certificates.Generate(data);

            // One atomic flip: if two requests race, only the first one gets the file.
            var downloadedAt = DateTime.Now;
            var flipped = await _context.CafIndustryReviews
                .Where(r => r.LoginId == loginId.Value && !r.IsCertificateDownloaded)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(r => r.IsCertificateDownloaded, true)
                    .SetProperty(r => r.CertificateDownloadedDate, downloadedAt));
            if (flipped == 0)
                return BadRequest(new { error = "This certificate has already been downloaded and cannot be downloaded again." });

            return File(pdf, "application/pdf", $"CAF_{loginId.Value}_Certificate.pdf");
        }

        [HttpPost("submit")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit()
        {
            if (User.IsInRole("Officer")) return Forbid();

            var loginId = GetLoginId();
            if (loginId == null) return Unauthorized();

            if (!await _service.BasicDetailsExistAsync(loginId.Value))
            {
                TempData["CafMessage"] = "Please save Basic Details first.";
                return RedirectToAction("Step", new { step = CafFormMetadata.MinStep });
            }

            var preview = await BuildPreviewAsync(loginId.Value, true);

            if (preview.IsSubmitted)
            {
                TempData["CafMessage"] = "This application has already been submitted.";
                return RedirectToAction("Preview");
            }

            // Server-side guard: the stepper lets an applicant jump straight to the preview, so make
            // sure every section was actually saved (not just that the button was enabled).
            if (!preview.IsComplete)
            {
                TempData["CafError"] = "Please complete and save these sections before submitting: "
                                       + string.Join(", ", preview.IncompleteSections) + ".";
                return RedirectToAction("Preview");
            }

            var submitted = await _service.MarkSubmittedAsync(loginId.Value);
            if (!submitted)
            {
                TempData["CafError"] = "We could not submit your application. Please try again.";
                return RedirectToAction("Preview");
            }

            // a CAF the Industry officer returned is back under review once it is submitted again
            await ResetReviewOnResubmitAsync(loginId.Value);

            TempData["CafSubmitted"] = true;
            return RedirectToAction("Preview");
        }

        // ---------------- helpers ----------------

        // statuss: null / 'P' = still being filled in; anything else (e.g. 'S') = submitted and locked.
        private async Task<bool> IsSubmittedAsync(long loginId)
        {
            var status = await _service.GetStatusAsync(loginId);
            return !string.IsNullOrEmpty(status) && status != "P";
        }

        // "Where is my CAF?" — what the Industry department and the forwarded departments have done so far.
        // Shows the department, never the individual officer.
        private async Task<CafApplicantStatusVm?> BuildApplicantStatusAsync(long loginId, bool isSubmitted)
        {
            var review = await _context.CafIndustryReviews.AsNoTracking().FirstOrDefaultAsync(r => r.LoginId == loginId);

            if (!isSubmitted)
            {
                // not submitted: only worth a card if the Industry department sent it back
                if (review?.Status != "Returned") return null;

                return new CafApplicantStatusVm
                {
                    Tone = "warning",
                    Headline = "Returned for correction",
                    Detail = "The Industry Department has returned your application. Please make the corrections (use Edit on a section), then submit it again.",
                    ReviewStatus = "Returned",
                    Returned = true,
                    DecisionDate = review.LastActionDate,
                    Remarks = review.Remarks
                };
            }

            var forwards = await _context.CafDepartmentApplications
                .AsNoTracking()
                .Where(f => f.LoginId == loginId)
                .OrderBy(f => f.ForwardedDate)
                .ToListAsync();

            var vm = new CafApplicantStatusVm
            {
                ReviewStatus = review?.Status ?? "Pending",
                ViewedDate = review?.FirstViewedDate,
                DecisionDate = review?.LastActionDate,
                Forwards = forwards
            };

            switch (vm.ReviewStatus)
            {
                case "Approved":
                    vm.Tone = "success";
                    vm.Headline = "Approved";
                    vm.Detail = "Your application has been approved by the Industry Department.";
                    vm.Remarks = review?.Remarks;
                    vm.CertificateNumber = review?.CertificateNumber;
                    vm.CertificateDownloaded = review?.IsCertificateDownloaded == true;
                    vm.CertificateDownloadedDate = review?.CertificateDownloadedDate;
                    // old approvals (before certificates existed) get their number on the first download
                    vm.CertificateAvailable = review != null && !review.IsCertificateDownloaded;
                    break;
                case "Rejected":
                    vm.Tone = "danger";
                    vm.Headline = "Rejected";
                    vm.Detail = "Your application has been rejected by the Industry Department.";
                    vm.Remarks = review?.Remarks;
                    break;
                case "Forwarded":
                    vm.Tone = "info";
                    vm.Headline = "Forwarded to departments";
                    vm.Detail = $"The Industry Department has forwarded your application to {forwards.Count} department(s) for processing. Their progress is shown below.";
                    break;
                case "Viewed":
                    vm.Tone = "info";
                    vm.Headline = "Under review";
                    vm.Detail = "An Industry Department officer has opened your application and is reviewing it.";
                    break;
                default:
                    vm.Tone = "info";
                    vm.Headline = "Submitted";
                    vm.Detail = "Your application has been submitted and is waiting for the Industry Department to review it.";
                    break;
            }

            return vm;
        }

        private async Task ResetReviewOnResubmitAsync(long loginId)
        {
            var review = await _context.CafIndustryReviews.FirstOrDefaultAsync(r => r.LoginId == loginId);
            if (review == null || review.Status != "Returned") return;

            review.Status = "Pending";
            review.FirstViewedDate = null;
            review.FirstViewedByOfficerId = null;
            review.Remarks = null;
            await _context.SaveChangesAsync();
        }

        // The same loader the officers' read-only CAF view uses (ICafFormService.LoadPreviewAsync).
        private async Task<CafPreviewViewModel> BuildPreviewAsync(long loginId, bool basicExists)
        {
            var vm = await _service.LoadPreviewAsync(loginId);
            vm.BasicDetailsExist = basicExists;
            // the applicant opens their own documents through this controller's Document action
            vm.DocumentUrl = column => Url.Action("Document", "CommonApplicationForm", new { column });
            return vm;
        }

        private async Task<CafStepViewModel> BuildViewModelAsync(CafStepDef stepDef, long loginId, bool basicExists)
        {
            var vm = new CafStepViewModel
            {
                AllSteps = CafFormMetadata.Steps,
                Current = stepDef,
                BasicDetailsExist = basicExists,
                Values = await _service.LoadMainRowAsync(stepDef, loginId)
            };

            if (stepDef.Documents.Count > 0)
            {
                var sizes = await _service.GetDocumentSizesAsync(loginId);
                foreach (var doc in stepDef.Documents)
                {
                    vm.Documents.Add(new CafDocumentVm
                    {
                        Def = doc,
                        SizeBytes = sizes.TryGetValue(doc.Column, out var len) ? len : null
                    });
                }
            }

            foreach (var sub in stepDef.SubTables)
            {
                vm.SubTables.Add(new CafSubTableVm
                {
                    Def = sub,
                    Rows = await _service.GetSubRowsAsync(sub, loginId)
                });
            }

            return vm;
        }
    }
}
