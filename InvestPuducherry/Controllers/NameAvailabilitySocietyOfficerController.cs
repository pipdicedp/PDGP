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
    /// Officer workflow for Name Availability of Societies.
    /// All stage transitions live in the shared WorkflowEngineService.
    /// </summary>
    public class NameAvailabilitySocietyOfficerController : NameServiceWorkflowController<SocietyNameAvailability>
    {
        public NameAvailabilitySocietyOfficerController(ApplicationDbContext context, IFileEncryptionService encryption)
            : base(context, encryption) { }

        protected override string ServiceType => NameServicesWorkflowConfig.NameAvailabilitySocietyServiceType;
        protected override DbSet<SocietyNameAvailability> Applications => _context.SocietyNameAvailabilities;

        protected override string DisplayNameFor(SocietyNameAvailability app) => app.ApplicantName;
        protected override string ContactFor(SocietyNameAvailability app) => app.MobileNo;
        protected override DateTime SubmittedDateFor(SocietyNameAvailability app) => app.CreatedOn;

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

        private static string? MatchProposedName(SocietyNameAvailability app, string? selectedName) =>
            app.ProposedNames.FirstOrDefault(n =>
                string.Equals(n, (selectedName ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));

        protected override string? ValidateApprove(SocietyNameAvailability app, string? remarks, string? selectedName) =>
            MatchProposedName(app, selectedName) == null
                ? "Please select one of the proposed names to approve."
                : null;

        protected override Task AfterApproveAsync(SocietyNameAvailability app, Officer officer, string? remarks, string? selectedName)
        {
            app.ApprovedName = MatchProposedName(app, selectedName);
            app.AdminRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            app.ApprovedBy = officer.Username;
            app.ApprovedOn = DateTime.UtcNow;
            app.ModifiedDate = DateTime.UtcNow;
            return Task.CompletedTask;
        }

        protected override Task AfterRejectAsync(SocietyNameAvailability app, Officer officer, string? remarks)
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
