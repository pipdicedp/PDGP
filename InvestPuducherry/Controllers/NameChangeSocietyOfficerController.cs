using System;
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
    /// Officer workflow for Name Change of Society.
    /// All stage transitions live in the shared WorkflowEngineService.
    /// </summary>
    public class NameChangeSocietyOfficerController : NameServiceWorkflowController<SocietyNameChangeRequest>
    {
        public NameChangeSocietyOfficerController(ApplicationDbContext context, IFileEncryptionService encryption)
            : base(context, encryption) { }

        protected override string ServiceType => NameServicesWorkflowConfig.NameChangeSocietyServiceType;
        protected override DbSet<SocietyNameChangeRequest> Applications => _context.SocietyNameChangeRequests;

        protected override string DisplayNameFor(SocietyNameChangeRequest app) => app.ApplicationNo;
        protected override string ContactFor(SocietyNameChangeRequest app) => app.CreatedBy ?? "-";
        protected override DateTime SubmittedDateFor(SocietyNameChangeRequest app) => app.CreatedOn;

        [HttpGet]
        public async Task<IActionResult> ViewApplication(int id)
        {
            var officer = await GetAuthorizedOfficerAsync();
            if (officer == null) return Forbid();

            var app = await Applications.FindAsync(id);
            if (app == null) return NotFound();

            await PopulateWorkflowViewBagAsync(app, officer);
            ViewBag.DetailsPartial = "~/Views/Shared/_NameChangeSocietyWorkflowDetails.cshtml";
            return View("~/Views/NameServices/ViewApplication.cshtml", app);
        }

        protected override Task AfterApproveAsync(SocietyNameChangeRequest app, Officer officer, string? remarks, string? selectedName)
        {
            app.AdminRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            app.ModifiedBy = officer.Username;
            app.ModifiedOn = DateTime.UtcNow;
            app.ModifiedDate = DateTime.UtcNow;
            return Task.CompletedTask;
        }

        protected override Task AfterRejectAsync(SocietyNameChangeRequest app, Officer officer, string? remarks)
        {
            app.AdminRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            app.ModifiedBy = officer.Username;
            app.ModifiedOn = DateTime.UtcNow;
            app.ModifiedDate = DateTime.UtcNow;
            return Task.CompletedTask;
        }
    }
}
