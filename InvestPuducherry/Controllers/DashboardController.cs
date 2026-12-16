using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models;

namespace InvestPuducherry.Controllers
{
    [Authorize]
    public class DashboardController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly PortalCatalogDbContext _catalog;
        private readonly ILogger<DashboardController> _logger;
        private readonly ISiteToSiteApplicationService _siteToSite;

        public DashboardController(ApplicationDbContext context, PortalCatalogDbContext catalog, ILogger<DashboardController> logger,
            ISiteToSiteApplicationService siteToSite)
        {
            _siteToSite = siteToSite;
            _context = context;
            _catalog = catalog;
            _logger = logger;
        }

        // GET: /Dashboard/SSOLandingPage
        // This is what a citizen now sees immediately after a successful login,
        // in place of the old Application-Status-Tracking landing spot. It hosts
        // the left-hand "Services" hamburger menu (EODB website + Other Services).
        [HttpGet]
        public IActionResult SSOLandingPage()
        {
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var userId = int.TryParse(userIdClaim, out var id) ? id : (int?)null;

            var myApplications = userId == null
                ? new List<TradeLicenceApplication>()
                : await _context.TradeLicenceApplications
                    .Where(a => a.UserId == userId)
                    .OrderByDescending(a => a.CreatedDate)
                    .ToListAsync();

            ViewBag.MyApplications = myApplications;

            // The cards come from the database (eodbonlineservicesmast + PortalServiceConfig), split into
            // "In Services" (this portal) and "Site to Site" (other portals, JWT single sign-on).
            return View(await BuildCatalogAsync());
        }

        private async Task<DashboardIndexVm> BuildCatalogAsync()
        {
            var vm = new DashboardIndexVm();
            try
            {
                var configs = await _catalog.PortalServiceConfigs.AsNoTracking()
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.SortOrder).ThenBy(c => c.ConfigId)
                    .ToListAsync();

                var serviceIds = configs.Select(c => c.ServiceId).ToList();
                var services = await _catalog.EodbServices.AsNoTracking()
                    .Where(s => serviceIds.Contains(s.ServiceId))
                    .ToDictionaryAsync(s => s.ServiceId);

                var deptIds = configs.Where(c => c.DeptCode.HasValue).Select(c => (short)c.DeptCode!.Value).Distinct().ToList();
                var departments = await _catalog.EodbDepartments.AsNoTracking()
                    .Where(d => deptIds.Contains(d.DeptCode))
                    .ToDictionaryAsync(d => d.DeptCode, d => d.DeptName);

                foreach (var c in configs)
                {
                    services.TryGetValue(c.ServiceId, out var master);

                    // master descriptions sometimes contain line breaks / double spaces
                    var title = !string.IsNullOrWhiteSpace(c.Title)
                        ? c.Title!.Trim()
                        : System.Text.RegularExpressions.Regex.Replace(master?.ServiceDesc ?? "", @"\s+", " ").Trim();
                    if (title.Length == 0) continue;          // not in the master and no title: nothing to show

                    var card = new DashboardCardVm
                    {
                        ServiceId = c.ServiceId,
                        Title = title,
                        Description = c.Description,
                        Department = c.DeptCode.HasValue && departments.TryGetValue((short)c.DeptCode.Value, out var dn) ? dn?.Trim() : null,
                        Icon = string.IsNullOrWhiteSpace(c.Icon) ? "📄" : c.Icon!,
                        Accent = Math.Clamp((int)c.Accent, 1, 5),
                        ButtonText = c.ButtonText,
                        NewTab = c.OpenInNewTab
                    };

                    if (c.Section == "SiteToSite")
                    {
                        var url = !string.IsNullOrWhiteSpace(c.LaunchUrl) ? c.LaunchUrl!.Trim() : master?.DeptServiceUrl?.Trim();
                        if (string.IsNullOrEmpty(url) || url == "#") continue;   // nowhere to go

                        card.IsExternal = true;
                        card.IsSecureLink = !string.IsNullOrWhiteSpace(c.SsoAudience);
                        // secure link: via /Sso/Service/{id} (signs the JWT);  plain link: straight to the url
                        card.Href = card.IsSecureLink ? Url.Action("Service", "Sso", new { serviceId = c.ServiceId })! : url;
                        vm.SiteToSite.Add(card);
                    }
                    else
                    {
                        if (!string.IsNullOrWhiteSpace(c.InServiceController) && !string.IsNullOrWhiteSpace(c.InServiceAction))
                            card.Href = Url.Action(c.InServiceAction, c.InServiceController) ?? "#";
                        else if (!string.IsNullOrWhiteSpace(c.LaunchUrl))
                            card.Href = c.LaunchUrl!;
                        else continue;
                        vm.InServices.Add(card);
                    }
                }
            }
            catch (Exception ex)
            {
                // The dashboard is the landing page after login - never let a catalogue problem take it down.
                _logger.LogError(ex, "Could not load the dashboard services catalogue.");
                vm.Error = "Services could not be loaded right now. Please try again later.";
            }

            await AddSiteToSiteStatusAsync(vm);
            return vm;
        }

        // On each Site to Site card: the applicant's latest application for that service and where it stands.
        // Optional extra - if it fails the cards simply show without a status line.
        private async Task AddSiteToSiteStatusAsync(DashboardIndexVm vm)
        {
            if (!vm.SiteToSite.Any(c => c.IsSecureLink)) return;
            if (User.IsInRole("Officer") || !int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)) return;

            try
            {
                var latest = (await _siteToSite.GetUserApplicationsAsync(userId, vm.SiteToSite.Select(c => c.ServiceId)))
                    .Where(a => a.ServiceId.HasValue)
                    .GroupBy(a => a.ServiceId!.Value)
                    .ToDictionary(g => g.Key, g => g.First());       // the list is newest first

                foreach (var card in vm.SiteToSite)
                {
                    if (!latest.TryGetValue(card.ServiceId, out var app)) continue;
                    card.AppNo = app.AppCode;
                    card.AppStatus = app.StatusLabel;
                    card.AppTone = app.Tone;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not load the Site to Site application status for the dashboard.");
            }
        }

        // GET: /Dashboard/Status
        // Powers the new Screenshot(112)-style "Application Status Tracking" page —
        // status summary cards + searchable table, same colour theme as Index.
        [HttpGet]
        public async Task<IActionResult> Status()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var userId = int.TryParse(userIdClaim, out var id) ? id : (int?)null;

            var myApplications = userId == null
                ? new List<TradeLicenceApplication>()
                : await _context.TradeLicenceApplications
                    .Where(a => a.UserId == userId)
                    .OrderByDescending(a => a.CreatedDate)
                    .ToListAsync();

            return View(myApplications);
        }
    }
}
