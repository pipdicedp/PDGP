using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Helpers;
using InvestPuducherry.Models;
using WaterConnection.Data;

namespace InvestPuducherry.Services
{
    /// <summary>
    /// Generates the starting approval letter of the online services (Trade Licence, Water Connection) from the
    /// applicant's own application. The GM can edit it afterwards; see ServiceApprovalDocumentService.
    /// </summary>
    public class OnlineApprovalLetterBuilder
    {
        private readonly ApplicationDbContext _context;
        private readonly WaterApplicationDbContext _waterContext;

        public OnlineApprovalLetterBuilder(ApplicationDbContext context, WaterApplicationDbContext waterContext)
        {
            _context = context;
            _waterContext = waterContext;
        }

        // ------------------------------------------------------------------ Trade Licence

        public async Task<List<ApprovalBlock>> BuildTradeLicenceAsync(int applicationId)
        {
            var app = await _context.TradeLicenceApplications.AsNoTracking()
                .FirstOrDefaultAsync(a => a.ApplicationId == applicationId)
                ?? throw new InvalidOperationException("Application not found.");

            var municipality = app.MunicipalityId.HasValue
                ? await _context.Municipalities.AsNoTracking().Where(m => m.MunicipalityId == app.MunicipalityId.Value)
                    .Select(m => m.MunicipalityName).FirstOrDefaultAsync()
                : null;

            var machineries = await _context.TradeLicenceMachineries.AsNoTracking()
                .Where(m => m.ApplicationId == applicationId).ToListAsync();
            var machineryText = string.Join("; ", machineries.Select(m =>
                m.MachineryName + " - " + m.Quantity + " nos, " + m.HorsePower.ToString("0.##", CultureInfo.InvariantCulture) + " HP"));

            var payment = await _context.TradeLicencePayments.AsNoTracking()
                .FirstOrDefaultAsync(p => p.ApplicationId == applicationId);

            var issued = ToIndiaTime(app.Status == "Approved" ? (app.ModifiedDate ?? DateTime.UtcNow) : DateTime.UtcNow);
            var validUpTo = ValidUpTo(issued, app.LicencePeriod);

            return CafApprovalDocumentTemplates.TradeLicence(new TradeLicenceLetterData
            {
                MunicipalityName = municipality,
                LicenceNo = "TLC/" + (app.ApplicationNumber ?? app.ApplicationId.ToString()),
                LicenceDate = issued,
                ApplicantName = app.ApplicantName,
                FatherHusbandName = app.ApplicantFatherHusbandName,
                ResidentialAddress = app.ApplicantResidentialAddress,
                TradePlaceAddress = app.TradePlaceCommunicationAddress,
                Nature = string.IsNullOrWhiteSpace(app.AdditionalPurpose)
                    ? app.PurposeOfLicence : app.PurposeOfLicence + ", " + app.AdditionalPurpose,
                NameAndStyle = app.NameAndStyleOfFactory,
                Managers = app.NumberOfManagerSupervisor,
                Staff = app.NumberOfStaffWorker,
                AreaSqFt = app.TotalAreaCoveredSqFt,
                Floors = app.NumberOfFloors,
                Machineries = machineryText,
                ValidUpTo = validUpTo,
                FeeAmount = payment?.TotalPaymentAmount,
                FeeYear = FinancialYear(issued),
                ReceiptDate = payment?.PaymentCompletedDate.HasValue == true ? ToIndiaTime(payment.PaymentCompletedDate.Value) : null,
                ValidityFrom = FinancialYear(issued),
                ValidityTo = FinancialYear(validUpTo)
            });
        }

        // Annual: up to 31 March of the financial year; Half-Yearly: 30 September if issued April-September, else 31 March.
        private static DateTime ValidUpTo(DateTime issued, string? period)
        {
            var fyEndYear = issued.Month >= 4 ? issued.Year + 1 : issued.Year;
            var halfYearly = string.Equals(period?.Trim(), "Half-Yearly", StringComparison.OrdinalIgnoreCase);
            if (halfYearly && issued.Month >= 4 && issued.Month <= 9) return new DateTime(issued.Year, 9, 30);
            return new DateTime(fyEndYear, 3, 31);
        }

        // "2026-27" for any date between 1 April 2026 and 31 March 2027.
        private static string FinancialYear(DateTime d)
        {
            var start = d.Month >= 4 ? d.Year : d.Year - 1;
            return start + "-" + ((start + 1) % 100).ToString("00");
        }

        // ------------------------------------------------------------------ Water Connection

        public async Task<List<ApprovalBlock>> BuildWaterAsync(int applicationId, Officer? approver)
        {
            var app = await _waterContext.WaterConnectionApplications.AsNoTracking()
                .Include(a => a.Purpose).Include(a => a.Section).Include(a => a.Contractor)
                .FirstOrDefaultAsync(a => a.ApplicationId == applicationId)
                ?? throw new InvalidOperationException("Application not found.");

            approver ??= app.AssignedOfficerId.HasValue
                ? await _context.Officers.AsNoTracking().FirstOrDefaultAsync(o => o.OfficerId == app.AssignedOfficerId.Value)
                : null;

            var inspectorId = await _context.WorkflowHistories.AsNoTracking()
                .Where(h => h.ServiceType == "Water" && h.ApplicationId == applicationId
                            && h.ToStage == "Inspection" && h.ToOfficerId != null)
                .OrderByDescending(h => h.ActionDate)
                .Select(h => h.ToOfficerId)
                .FirstOrDefaultAsync();
            var inspector = inspectorId.HasValue
                ? await _context.Officers.AsNoTracking().FirstOrDefaultAsync(o => o.OfficerId == inspectorId.Value)
                : null;

            var date = ToIndiaTime(app.Status == "Approved" ? (app.ModifiedDate ?? DateTime.UtcNow) : DateTime.UtcNow);

            var authority = (app.Section?.SectionName ?? string.Empty).Trim().ToUpperInvariant();
            if (authority.Length == 0) authority = "COMMUNE PANCHAYAT";
            else if (!authority.Contains("PANCHAYAT") && !authority.Contains("MUNICIPALITY") && !authority.Contains("COMMUNE"))
                authority += " COMMUNE PANCHAYAT";

            string Join(params string?[] parts) =>
                string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim().TrimEnd(',')));

            var toAddress = Join(app.CommDoorNo, app.CommAddress1, app.CommAddress2, app.CommCity);
            var sitePlace = Join(app.ConnDoorNo, app.ConnAddress1, app.ConnAddress2, app.ConnCity);

            return CafApprovalDocumentTemplates.WaterOnline(new WaterLetterData
            {
                LetterNo = "LAD/" + FinancialYear(date) + "/" + app.ApplicationId,
                Date = date,
                ToName = app.Name,
                ToAddress = toAddress.Length == 0 ? "\u2014" : toAddress,
                SitePlace = sitePlace.Length == 0 ? "\u2014" : sitePlace,
                Authority = authority,
                Purpose = app.Purpose?.PurposeName ?? "\u2014",
                ApplicationNo = app.ApplicationId.ToString(),
                Plumber = app.Contractor?.ContractorName,
                InspectedBy = (inspector?.FullName ?? inspector?.Username ?? "\u2014") + ", " + (inspector?.Designation ?? "Inspection Officer"),
                ApprovedBy = (approver?.FullName ?? approver?.Username ?? "\u2014") + ", " + (approver?.Designation ?? "GM")
            });
        }

        // The date printed on a letter is the Indian date regardless of the server's time zone.
        private static DateTime ToIndiaTime(DateTime value)
        {
            var asUtc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
            foreach (var id in new[] { "India Standard Time", "Asia/Kolkata" })
            {
                try { return TimeZoneInfo.ConvertTimeFromUtc(asUtc, TimeZoneInfo.FindSystemTimeZoneById(id)); }
                catch (TimeZoneNotFoundException) { }
                catch (InvalidTimeZoneException) { }
            }
            return asUtc.AddHours(5.5);
        }
    }
}
