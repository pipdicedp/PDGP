using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Helpers;
using InvestPuducherry.Models;

namespace InvestPuducherry.Services
{
    /// <summary>
    /// Stores, edits and renders the approval letter of the online services that are NOT part of the CAF
    /// (Trade Licence, Water Connection). Same behaviour as <see cref="CafApprovalDocumentService"/>:
    /// until somebody saves, the letter is generated fresh; the GM's Save stores it; approving freezes it;
    /// the applicant's PDF is rendered from what is stored.
    /// </summary>
    public class ServiceApprovalDocumentService
    {
        public const string TradeLicenceService = "TradeLicence";
        public const string WaterService = "Water";

        private readonly ApplicationDbContext _context;

        public ServiceApprovalDocumentService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ApprovalDocumentState> GetAsync(string serviceType, int applicationId, Func<Task<List<ApprovalBlock>>> buildDefault)
        {
            var saved = await _context.ServiceApprovalDocuments.AsNoTracking()
                .FirstOrDefaultAsync(d => d.ServiceType == serviceType && d.ApplicationId == applicationId);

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

            return new ApprovalDocumentState(await buildDefault(), false, false, null, null);
        }

        public async Task SaveAsync(string serviceType, int applicationId, List<ApprovalBlock> blocks, int officerId)
        {
            var row = await _context.ServiceApprovalDocuments
                .FirstOrDefaultAsync(d => d.ServiceType == serviceType && d.ApplicationId == applicationId);
            if (row == null)
            {
                row = new ServiceApprovalDocument { ServiceType = serviceType, ApplicationId = applicationId };
                _context.ServiceApprovalDocuments.Add(row);
            }

            row.BlocksJson = CafApprovalDocumentModel.Serialize(blocks);
            row.IsEdited = true;
            row.LastEditedByOfficerId = officerId;
            row.LastEditedDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        public async Task ResetAsync(string serviceType, int applicationId)
        {
            var row = await _context.ServiceApprovalDocuments
                .FirstOrDefaultAsync(d => d.ServiceType == serviceType && d.ApplicationId == applicationId);
            if (row == null) return;
            _context.ServiceApprovalDocuments.Remove(row);
            await _context.SaveChangesAsync();
        }

        /// <summary>On approval: store the generated letter if the GM never saved one, so it can't change afterwards.</summary>
        public async Task EnsureSnapshotAsync(string serviceType, int applicationId, Func<Task<List<ApprovalBlock>>> buildDefault)
        {
            if (await _context.ServiceApprovalDocuments.AnyAsync(d => d.ServiceType == serviceType && d.ApplicationId == applicationId)) return;

            var blocks = await buildDefault();
            _context.ServiceApprovalDocuments.Add(new ServiceApprovalDocument
            {
                ServiceType = serviceType,
                ApplicationId = applicationId,
                BlocksJson = CafApprovalDocumentModel.Serialize(blocks),
                IsEdited = false
            });
            await _context.SaveChangesAsync();
        }

        public async Task<byte[]> RenderPdfAsync(string serviceType, int applicationId, Func<Task<List<ApprovalBlock>>> buildDefault)
        {
            var state = await GetAsync(serviceType, applicationId, buildDefault);
            return CafApprovalPdfBuilder.Render(state.Blocks);
        }
    }
}
