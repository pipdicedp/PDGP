using System;
using System.Linq;
using System.Threading.Tasks;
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
    /// Officer workflow for Name Availability of Firms.
    /// All stage transitions live in the shared WorkflowEngineService.
    /// </summary>
    public class NameAvailabilityFirmOfficerController : NameServiceWorkflowController<FirmNameAvailability>
    {
        public NameAvailabilityFirmOfficerController(ApplicationDbContext context, IFileEncryptionService encryption)
            : base(context, encryption) { }

        protected override string ServiceType => NameServicesWorkflowConfig.NameAvailabilityFirmServiceType;
        protected override DbSet<FirmNameAvailability> Applications => _context.FirmNameAvailabilities;

        protected override string DisplayNameFor(FirmNameAvailability app) => app.ApplicantName;
        protected override string ContactFor(FirmNameAvailability app) => app.MobileNo;
        protected override DateTime SubmittedDateFor(FirmNameAvailability app) => app.CreatedOn;

        [HttpGet]
        public async Task<IActionResult> ViewApplication(int id)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var app = await Applications.FindAsync(id);
            if (app == null) return NotFound();

            await PopulateWorkflowViewBagAsync(app, officer);
            ViewBag.DetailsPartial = "~/Views/Shared/_NameAvailabilityWorkflowDetails.cshtml";
            return View("~/Views/NameServices/ViewApplication.cshtml", app);
        }

        private static string? MatchProposedName(FirmNameAvailability app, string? selectedName) =>
            app.ProposedNames.FirstOrDefault(n =>
                string.Equals(n, (selectedName ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));

        protected override string? ValidateApprove(FirmNameAvailability app, string? remarks, string? selectedName) =>
            MatchProposedName(app, selectedName) == null
                ? "Please select one of the proposed names to approve."
                : null;

        protected override Task AfterApproveAsync(FirmNameAvailability app, Officer officer, string? remarks, string? selectedName)
        {
            app.ApprovedName = MatchProposedName(app, selectedName);
            app.AdminRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            app.ApprovedBy = officer.Username;
            app.ApprovedOn = DateTime.UtcNow;
            app.ModifiedDate = DateTime.UtcNow;
            return Task.CompletedTask;
        }

        protected override Task AfterRejectAsync(FirmNameAvailability app, Officer officer, string? remarks)
        {
            app.ApprovedName = null;
            app.AdminRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            app.ApprovedBy = officer.Username;
            app.ApprovedOn = DateTime.UtcNow;
            app.ModifiedDate = DateTime.UtcNow;
            return Task.CompletedTask;
        }
    }
}
