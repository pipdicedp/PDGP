using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models;
using InvestPuducherry.Services;

namespace InvestPuducherry.Controllers
{
    /// <summary>The applicant's Site to Site applications and where each one stands.</summary>
    [Authorize]
    [Route("SiteToSite")]
    public class SiteToSiteController : Controller
    {
        private readonly ISiteToSiteApplicationService _applications;
        private readonly ISiteToSiteStatusRefresher _refresher;
        private readonly ApplicationDbContext _appDb;
        private readonly ILogger<SiteToSiteController> _logger;

        public SiteToSiteController(
            ISiteToSiteApplicationService applications,
            ISiteToSiteStatusRefresher refresher,
            ApplicationDbContext appDb,
            ILogger<SiteToSiteController> logger)
        {
            _applications = applications;
            _refresher = refresher;
            _appDb = appDb;
            _logger = logger;
        }

        [HttpGet("")]
        [HttpGet("MyApplications")]
        public async Task<IActionResult> MyApplications()
        {
            // officers share the cookie scheme and also have a NameIdentifier
            if (User.IsInRole("Officer")) return Forbid();
            if (!int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)) return Forbid();

            try
            {
                return View(await _applications.GetUserApplicationsAsync(userId));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not load the Site to Site applications.");
                ViewBag.Error = "Your applications could not be loaded right now. Please try again later.";
                return View(new List<SiteToSiteApplicationVm>());
            }
        }

        /// <summary>
        /// The refresh icon on the Current Status column: asks the department for the latest status of ONE application.
        /// The applicant can only refresh their own application (checked inside the refresher).
        /// </summary>
        [HttpPost("RefreshStatus")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RefreshStatus([FromForm] long appCode)
        {
            if (User.IsInRole("Officer")) return Forbid();
            if (!int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)) return Forbid();

            var user = await _appDb.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId);
            if (user == null) return Forbid();

            try
            {
                var r = await _refresher.RefreshAsync(user, appCode, HttpContext.Connection.RemoteIpAddress?.ToString());
                return StatusCode(r.HttpStatus, new { success = r.Success, message = r.Message, statusLabel = r.StatusLabel, changed = r.Changed });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Status refresh failed for application {AppCode}.", appCode);
                return StatusCode(500, new { success = false, message = "The status could not be checked right now. Please try again later.", changed = false });
            }
        }
    }
}