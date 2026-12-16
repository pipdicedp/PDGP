using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using InvestPuducherry.Data;
using InvestPuducherry.Models;
using InvestPuducherry.Services;
using InvestPuducherry.Sso;

namespace InvestPuducherry.Controllers
{
    /// <summary>
    /// DEVELOPMENT ONLY (404 anywhere else). Plays the department so the whole Site to Site loop can be tried
    /// without a real department: it signs a status reply with a throw-away "test-portal" key, registers that
    /// key's public half, and POSTs the reply to this site's own /api/site-to-site/status.
    ///
    ///   1. add the test service (SQL block 3 in Database/Portal_SiteToSite_Applications.sql)
    ///   2. click the "Site to Site Test" card on the dashboard  -> an application number is created
    ///   3. open  /SiteToSite/Dev/Reply?appNo=THE_NUMBER&amp;status=P&amp;remarks=Under%20process
    /// </summary>
    [Authorize]
    [Route("SiteToSite/Dev")]
    public class SiteToSiteDevController : Controller
    {
        private const string TestPartner = "test-portal";

        private readonly PortalCatalogDbContext _db;
        private readonly SsoOptions _sso;
        private readonly IWebHostEnvironment _env;

        public SiteToSiteDevController(PortalCatalogDbContext db, IOptions<SsoOptions> sso, IWebHostEnvironment env)
        {
            _db = db;
            _sso = sso.Value;
            _env = env;
        }

        [HttpGet("Reply")]
        public async Task<IActionResult> Reply(long appNo, string status = "P", string remarks = "Test reply from the dev page")
        {
            if (!_env.IsDevelopment()) return NotFound();
            if (User.IsInRole("Officer") || !int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)) return Forbid();

            decimal code = appNo;
            var app = await _db.AllServiceApplications.AsNoTracking()
                .FirstOrDefaultAsync(a => a.AppCode == code && a.AppType == SiteToSiteApplicationService.OriginMarker);
            if (app == null || app.RegistrationId != userId)
                return NotFound("No application with that number for the logged-in applicant. Click the test card first.");

            // the department's key pair: created once, kept in Keys/ (git-ignored like the SSO key)
            var keyPath = Path.Combine(_env.ContentRootPath, "Keys", "test_partner_private.pem");
            using var rsa = RSA.Create(2048);
            if (System.IO.File.Exists(keyPath))
            {
                rsa.ImportFromPem(System.IO.File.ReadAllText(keyPath));
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(keyPath)!);
                System.IO.File.WriteAllText(keyPath, rsa.ExportPkcs8PrivateKeyPem());
            }

            // register its PUBLIC key as the partner "test-portal" (what a real department's team would send us)
            var publicPem = rsa.ExportSubjectPublicKeyInfoPem();
            var saved = await _db.PortalPartnerKeys.Where(k => k.PartnerId == TestPartner).ToListAsync();
            if (!saved.Any(k => k.IsActive && k.PublicKeyPem.Trim() == publicPem.Trim()))
            {
                _db.PortalPartnerKeys.RemoveRange(saved);
                _db.PortalPartnerKeys.Add(new PortalPartnerKey { PartnerId = TestPartner, KeyId = "test-key", PublicKeyPem = publicPem });
                await _db.SaveChangesAsync();
            }

            // the reply token, exactly as a department builds it
            var now = DateTime.UtcNow;
            var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = TestPartner,
                Audience = _sso.Issuer,
                IssuedAt = now,
                NotBefore = now,
                Expires = now.AddSeconds(60),
                Claims = new Dictionary<string, object>
                {
                    [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
                    ["status"] = status,
                    ["service"] = app.ServiceId ?? 0,
                    ["regno"] = (long)(app.RegistrationId ?? 0),
                    ["remarks"] = remarks,
                    ["appno"] = appNo
                },
                SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = "test-key" }, SecurityAlgorithms.RsaSha256)
            });

            using var http = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Request.Scheme}://{Request.Host}/api/site-to-site/status");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            using var response = await http.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();

            return Content($"HTTP {(int)response.StatusCode}\n\n{body}", "text/plain");
        }
    }
}
