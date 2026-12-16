using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TradeLicence.Data;
using TradeLicence.Interfaces;
using TradeLicence.Models;
using TradeLicence.Sso;

namespace TradeLicence.Controllers
{
    /// <summary>
    /// Single sign-on hand-off to other portals (Excise, PIPDIC, ...).
    /// The applicant is already logged in here. We sign a short-lived JWT describing them and POST it
    /// to the other portal, which trusts our signature instead of asking for a login.
    /// The token goes in the POST body, so it never appears in the URL, browser history or server logs.
    /// </summary>
    [Authorize]
    [Route("Sso")]
    public class SsoController : Controller
    {
        private readonly ISsoTokenService _tokens;
        private readonly ApplicationDbContext _db;
        private readonly SsoOptions _options;
        private readonly IWebHostEnvironment _env;
        private readonly PortalCatalogDbContext _catalog;
        private readonly ISiteToSiteApplicationService _applications;
        private readonly ILogger<SsoController> _logger;

        public SsoController(ISsoTokenService tokens, ApplicationDbContext db, IOptions<SsoOptions> options, IWebHostEnvironment env,
            PortalCatalogDbContext catalog, ISiteToSiteApplicationService applications, ILogger<SsoController> logger)
        {
            _applications = applications;
            _logger = logger;
            _catalog = catalog;
            _tokens = tokens;
            _db = db;
            _options = options.Value;
            _env = env;
        }

        // Applicants only: officers share the cookie scheme and also have a NameIdentifier.
        private async Task<ApplicationUser?> GetApplicantAsync()
        {
            if (User.IsInRole("Officer")) return null;
            if (!int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)) return null;
            return await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId);
        }

        private bool TryGetTarget(string name, out SsoTargetOptions target)
        {
            target = default!;
            // the local "test" target only exists while developing
            if (string.Equals(name, "test", StringComparison.OrdinalIgnoreCase) && !_env.IsDevelopment()) return false;
            return _options.Targets.TryGetValue(name, out target!) && !string.IsNullOrWhiteSpace(target.Url);
        }

        // ---------------- Dashboard cards point here ----------------

        [HttpGet("Excise")]
        public Task<IActionResult> Excise() => Go("excise");

        [HttpGet("Pipdic")]
        public Task<IActionResult> Pipdic() => Go("pipdic");

        /// <summary>/Sso/Go/{target}: creates the token and POSTs the applicant to that portal.</summary>
        [HttpGet("Go/{target}")]
        public async Task<IActionResult> Go(string target)
        {
            if (!TryGetTarget(target, out var t)) return NotFound();

            var user = await GetApplicantAsync();
            if (user == null) return Forbid();

            var url = t.Url.StartsWith('/') ? $"{Request.Scheme}://{Request.Host}{t.Url}" : t.Url;
            return PostTokenPage(user, url, t.Audience, t.TokenParameterName, SsoServiceInfo.None);
        }

        /// <summary>
        /// /Sso/Service/{serviceId}: the dashboard's "Site to Site" cards. Everything comes from the database:
        /// PortalServiceConfig says it is a SiteToSite service, which audience to sign for and (optionally) the
        /// launch url; otherwise the url is the master's deptserviceurl.
        /// </summary>
        [HttpGet("Service/{serviceId:int}")]
        public async Task<IActionResult> Service(int serviceId)
        {
            var cfg = await _catalog.PortalServiceConfigs.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ServiceId == serviceId && c.Section == "SiteToSite" && c.IsActive);
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.SsoAudience)) return NotFound();

            var url = cfg.LaunchUrl;
            if (string.IsNullOrWhiteSpace(url))
                url = await _catalog.EodbServices.AsNoTracking()
                    .Where(x => x.ServiceId == serviceId).Select(x => x.DeptServiceUrl).FirstOrDefaultAsync();
            url = url?.Trim();

            // only ever send a token to a real http(s) address
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return NotFound();

            var user = await GetApplicantAsync();
            if (user == null) return Forbid();

            // The application is created (or re-opened) BEFORE the applicant leaves, so the department receives an
            // application number (eodbapplnno) it can quote back in its status replies.
            long applicationNumber;
            try
            {
                short? deptCode = (cfg.DeptCode is >= short.MinValue and <= short.MaxValue) ? (short?)cfg.DeptCode : null;
                applicationNumber = await _applications.GetOrCreateApplicationAsync(
                    user, serviceId, deptCode, HttpContext.Connection.RemoteIpAddress?.ToString());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not create the Site to Site application for service {ServiceId}.", serviceId);
                return StatusCode(503, "The application could not be started right now. Please go back and try again.");
            }

            return PostTokenPage(user, url!, cfg.SsoAudience!, cfg.TokenParameterName,
                new SsoServiceInfo(serviceId, cfg.ServiceFlag, applicationNumber));
        }

        // Creates the token and returns a page whose form POSTs it to the other portal by itself.
        private IActionResult PostTokenPage(ApplicationUser user, string url, string audience, string tokenParameterName, SsoServiceInfo service)
        {
            var token = _tokens.CreateToken(user, audience, service);

            var html = $@"<!DOCTYPE html>
<html><head><meta charset=""utf-8""><title>Redirecting...</title></head>
<body style=""font-family:Segoe UI,Arial,sans-serif;text-align:center;padding-top:80px;color:#1a3a52;"">
  <p>Signing you in, please wait...</p>
  <form id=""ssoForm"" method=""post"" action=""{WebUtility.HtmlEncode(url)}"">
    <input type=""hidden"" name=""{WebUtility.HtmlEncode(tokenParameterName)}"" value=""{WebUtility.HtmlEncode(token.Token)}"" />
    <noscript><button type=""submit"">Continue</button></noscript>
  </form>
  <script>document.getElementById('ssoForm').submit();</script>
</body></html>";

            Response.Headers["Cache-Control"] = "no-store";   // the page holds a token: never cache it
            return Content(html, "text/html");
        }

        // ---------------- Learning / testing (Development only) ----------------

        // Log in as an applicant, then open  /Sso/Preview?target=pipdic  - shows what is created, nothing is sent.
        [HttpGet("Preview")]
        public async Task<IActionResult> Preview(string target = "excise")
        {
            if (!_env.IsDevelopment()) return NotFound();
            if (!TryGetTarget(target, out var t)) return NotFound();

            var user = await GetApplicantAsync();
            if (user == null) return Forbid();

            var created = _tokens.CreateToken(user, t.Audience, SsoServiceInfo.None);
            var parts = created.Token.Split('.');
            var (valid, error, _) = await _tokens.VerifyAsync(created.Token, t.Audience);

            return Json(new
            {
                target,
                postedTo = t.Url,
                formField = t.TokenParameterName,
                token = created.Token,
                part1_header = System.Text.Json.JsonDocument.Parse(Base64UrlEncoder.Decode(parts[0])).RootElement,
                part2_payload = System.Text.Json.JsonDocument.Parse(Base64UrlEncoder.Decode(parts[1])).RootElement,
                part3_signature_length = parts[2].Length,
                expiresUtc = created.ExpiresUtc,
                verifiedWithPublicKey = valid,
                verifyError = error
            });
        }

        // Stand-in for a real target portal, on THIS site: receives the POST and verifies the token with the
        // PUBLIC key only. Open /Sso/Go/test while logged in to try the whole POST flow without any other portal.
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]   // a real target portal has no anti-forgery cookie either
        [HttpPost("TestReceive")]
        public async Task<IActionResult> TestReceive([FromForm] string token)
        {
            if (!_env.IsDevelopment()) return NotFound();
            if (!TryGetTarget("test", out var t)) return NotFound();
            if (string.IsNullOrWhiteSpace(token)) return BadRequest("No token received.");

            var (valid, error, claims) = await _tokens.VerifyAsync(token, t.Audience);
            if (!valid) return Unauthorized(new { accepted = false, reason = error });

            return Json(new
            {
                accepted = true,
                message = "Token verified. This is where the target portal would create its own session and skip its login page.",
                received = new
                {
                    applicantname = claims!["applicantname"],
                    relationname = claims["relationname"],
                    mobileno = claims["mobileno"],
                    emailid = claims["emailid"],
                    flag = claims["flag"],
                    serviceid = claims["serviceid"],
                    eodbregno = claims["eodbregno"],
                    eodbapplnno = claims["eodbapplnno"]
                }
            });
        }

        // The PUBLIC key - this is what the target portals use to verify us. Safe to expose.
        [AllowAnonymous]
        [HttpGet("PublicKey")]
        public IActionResult PublicKey() => Content(_tokens.PublicKeyPem, "text/plain");
    }
}
