using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Helpers;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models;

namespace InvestPuducherry.Services
{
    /// <summary>The approval letter as it currently stands, plus who last edited it.</summary>
    public sealed record ApprovalDocumentState(
        List<ApprovalBlock> Blocks, bool IsSaved, bool IsEdited, DateTime? LastEditedUtc, string? LastEditedBy);

    /// <summary>
    /// Builds, stores and renders the approval letter of a department's forwarded CAF.
    ///
    ///  - Until somebody saves it, the letter is generated fresh from the applicant's CAF (so it is never stale).
    ///  - The GM's "Save" stores the blocks in CafApprovalDocuments; from then on that row is the letter.
    ///  - Approving freezes the letter (EnsureSnapshotAsync); the applicant's download renders the stored row.
    /// </summary>
    public class CafApprovalDocumentService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICafFormService _caf;

        public CafApprovalDocumentService(ApplicationDbContext context, ICafFormService caf)
        {
            _context = context;
            _caf = caf;
        }

        /// <summary>The saved letter if there is one, otherwise a freshly generated default.</summary>
        public async Task<ApprovalDocumentState> GetAsync(CafDepartmentApplication app, Officer? approver = null)
        {
            var saved = await _context.CafApprovalDocuments.AsNoTracking()
                .FirstOrDefaultAsync(d => d.CafDepartmentApplicationId == app.Id);

            if (saved != null)
            {
                var blocks = CafApprovalDocumentModel.Deserialize(saved.BlocksJson);
                if (blocks.Count > 0)
                {
                    string? editor = null;
                    if (saved.LastEditedByOfficerId.HasValue)
                    {
                        var o = await _context.Officers.AsNoTracking().FirstOrDefaultAsync(x => x.OfficerId == saved.LastEditedByOfficerId.Value);
                        editor = o?.FullName ?? o?.Username;
                    }
                    return new ApprovalDocumentState(blocks, true, saved.IsEdited, saved.LastEditedDate, editor);
                }
            }

            return new ApprovalDocumentState(await BuildDefaultAsync(app, approver), false, false, null, null);
        }

        /// <summary>Stores the GM's edited letter (the caller has already sanitised the blocks).</summary>
        public async Task SaveAsync(CafDepartmentApplication app, List<ApprovalBlock> blocks, int officerId)
        {
            var row = await _context.CafApprovalDocuments.FirstOrDefaultAsync(d => d.CafDepartmentApplicationId == app.Id);
            if (row == null)
            {
                row = new CafApprovalDocument { CafDepartmentApplicationId = app.Id, Department = app.Department };
                _context.CafApprovalDocuments.Add(row);
            }

            row.BlocksJson = CafApprovalDocumentModel.Serialize(blocks);
            row.IsEdited = true;
            row.LastEditedByOfficerId = officerId;
            row.LastEditedDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        /// <summary>Throws away the GM's edits; the next view regenerates the letter from the CAF.</summary>
        public async Task ResetAsync(CafDepartmentApplication app)
        {
            var row = await _context.CafApprovalDocuments.FirstOrDefaultAsync(d => d.CafDepartmentApplicationId == app.Id);
            if (row == null) return;
            _context.CafApprovalDocuments.Remove(row);
            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Called when the department approves: if the GM never opened/saved the letter, store the generated one
        /// so the approved letter can't change afterwards when the CAF data or the template does.
        /// </summary>
        public async Task EnsureSnapshotAsync(CafDepartmentApplication app)
        {
            if (!CafApprovalPdfBuilder.HasApproval(app.Department)) return;
            if (await _context.CafApprovalDocuments.AnyAsync(d => d.CafDepartmentApplicationId == app.Id)) return;

            var blocks = await BuildDefaultAsync(app, null);
            _context.CafApprovalDocuments.Add(new CafApprovalDocument
            {
                CafDepartmentApplicationId = app.Id,
                Department = app.Department,
                BlocksJson = CafApprovalDocumentModel.Serialize(blocks),
                IsEdited = false
            });
            await _context.SaveChangesAsync();
        }

        /// <summary>The non-editable PDF the applicant downloads (or the GM previews).</summary>
        public async Task<byte[]> RenderPdfAsync(CafDepartmentApplication app, Officer? approver = null)
        {
            var state = await GetAsync(app, approver);
            return CafApprovalPdfBuilder.Render(state.Blocks);
        }

        // ------------------------------------------------------------------ default letter

        private async Task<List<ApprovalBlock>> BuildDefaultAsync(CafDepartmentApplication app, Officer? approver)
        {
            var mainStep = CafFormMetadata.ByNumber(CafFormMetadata.MinStep);
            var main = mainStep == null
                ? new Dictionary<string, string?>()
                : await _caf.LoadMainRowAsync(mainStep, app.LoginId);

            // Step 4 = Electricity (machinery capacity for the Town & Country Planning letter).
            var elecStep = CafFormMetadata.ByNumber(4);
            var electricity = elecStep == null || !elecStep.TableName.Equals("caf_electricity_table", StringComparison.OrdinalIgnoreCase)
                ? new Dictionary<string, string?>()
                : await _caf.LoadMainRowAsync(elecStep, app.LoginId);

            var appliedOn = (await _caf.GetSubmittedSummariesAsync(new[] { app.LoginId })).FirstOrDefault()?.AppliedOn;

            approver ??= app.AssignedOfficerId.HasValue
                ? await _context.Officers.AsNoTracking().FirstOrDefaultAsync(o => o.OfficerId == app.AssignedOfficerId.Value)
                : null;

            // The officer who held the Inspection stage most recently (Water letter: "Inspected by").
            var inspectorId = await _context.WorkflowHistories.AsNoTracking()
                .Where(h => h.ServiceType == CafWorkflowConfig.ServiceType && h.ApplicationId == app.Id
                            && h.ToStage == "Inspection" && h.ToOfficerId != null)
                .OrderByDescending(h => h.ActionDate)
                .Select(h => h.ToOfficerId)
                .FirstOrDefaultAsync();
            var inspector = inspectorId.HasValue
                ? await _context.Officers.AsNoTracking().FirstOrDefaultAsync(o => o.OfficerId == inspectorId.Value)
                : null;

            var context = new CafApprovalContext
            {
                LoginId = app.LoginId,
                Department = app.Department,
                // Approved -> the approval date; still in progress -> today (the GM can change the date in the editor).
                ApprovedOnUtc = app.Status == "Approved" ? (app.ModifiedDate ?? DateTime.UtcNow) : DateTime.UtcNow,
                AppliedOn = appliedOn,
                Main = main,
                Electricity = electricity,
                ApproverName = approver?.FullName ?? approver?.Username,
                ApproverDesignation = approver?.Designation,
                InspectorName = inspector?.FullName ?? inspector?.Username,
                InspectorDesignation = inspector?.Designation
            };

            return CafApprovalDocumentTemplates.Build(context);
        }
    }
}
