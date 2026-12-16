using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Data;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Models;
using InvestPuducherry.Sso;

namespace InvestPuducherry.Services
{
    public record StatusRefreshResult(bool Success, int HttpStatus, string Message, string? StatusLabel = null, bool Changed = false);

    public interface ISiteToSiteStatusRefresher
    {
        Task<StatusRefreshResult> RefreshAsync(ApplicationUser user, long appCode, string? remoteIp);
    }

    /// <summary>
    /// Asks the department for the application's current status, checks the reply, saves it.
    /// Two reply shapes are understood:
    ///   1. signed   : {"token":"<JWT signed RS256 by the department>"}   (preferred - verified with the department's public key)
    ///   2. plain    : {"statuscode":"6","statusmsg":"Approved"}           (PIPDIC today - accepted over HTTPS only)
    /// </summary>
    public class SiteToSiteStatusRefresher : ISiteToSiteStatusRefresher
    {
        private static readonly TimeSpan MinGap = TimeSpan.FromMinutes(2);   // applicant cannot spam the department
        private const int MaxBody = 16 * 1024;

        private readonly HttpClient _http;
        private readonly PortalCatalogDbContext _db;
        private readonly ISsoTokenService _tokens;
        private readonly SiteToSiteReplyVerifier _verifier;
        private readonly ISiteToSiteApplicationService _applications;
        private readonly ILogger<SiteToSiteStatusRefresher> _logger;

        public SiteToSiteStatusRefresher(HttpClient http, PortalCatalogDbContext db, ISsoTokenService tokens,
            SiteToSiteReplyVerifier verifier, ISiteToSiteApplicationService applications,
            ILogger<SiteToSiteStatusRefresher> logger)
        { _http = http; _db = db; _tokens = tokens; _verifier = verifier; _applications = applications; _logger = logger; }

        public async Task<StatusRefreshResult> RefreshAsync(ApplicationUser user, long appCode, string? remoteIp)
        {
            decimal code = appCode;
            decimal reg = user.UserId;

            // 1. The application must be THIS applicant's own Site to Site application
            var app = await _db.AllServiceApplications.AsNoTracking()
                .FirstOrDefaultAsync(a => a.AppCode == code && a.AppType == SiteToSiteApplicationService.OriginMarker && a.RegistrationId == reg);
            if (app?.ServiceId == null) return Fail(404, "Application not found.");
            int serviceId = app.ServiceId.Value;

            // 2. Already finished: nothing to ask
            if (app.Status != null && await _db.PortalStatusMaps.AnyAsync(s => s.StatusCode == app.Status && s.IsFinal))
                return new(true, 200, "This application is already completed.");

            // 3. Does this department offer a status API?
            var cfg = await _db.PortalServiceConfigs.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ServiceId == serviceId && c.Section == "SiteToSite" && c.IsActive);
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.StatusUrl) || string.IsNullOrWhiteSpace(cfg.SsoAudience)
                || !Uri.TryCreate(cfg.StatusUrl.Trim(), UriKind.Absolute, out var url)
                || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
                return Fail(501, "This department does not support status refresh. Please open the department portal.");
            string partner = cfg.SsoAudience.Trim();

            // 4. Throttle (also counts failed attempts)
            var since = DateTime.UtcNow - MinGap;
            if (await _db.PortalSiteToSiteLogs.AnyAsync(l => l.AppCode == code && l.EventType == "Refresh" && l.CreatedOn > since))
                return Fail(429, "Status was checked a moment ago. Please try again in a couple of minutes.");
            await LogAsync(code, serviceId, user.UserId, "Refresh", app.Status, partner, remoteIp, "Asked the department");

            // 5. Ask the department (our signed JWT, sent as the form field PIPDIC reads)
            string? body;
            try
            {
                var token = _tokens.CreateToken(user, partner, new SsoServiceInfo(serviceId, cfg.ServiceFlag, appCode)).Token;

                // PIPDIC reads $_POST['token'] - same field name the launch uses (PortalServiceConfig.TokenParameterName)
                var field = string.IsNullOrWhiteSpace(cfg.TokenParameterName) ? "token" : cfg.TokenParameterName.Trim();
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>(field, token) })
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);   // harmless extra

                using var resp = await _http.SendAsync(req);
                if (!resp.IsSuccessStatusCode)
                {
                    var snippet = await resp.Content.ReadAsStringAsync();
                    snippet = snippet.Length > 300 ? snippet[..300] : snippet;
                    await LogAsync(code, serviceId, user.UserId, "Rejected", app.Status, partner, remoteIp,
                        $"Status API answered HTTP {(int)resp.StatusCode}: {snippet}");
                    return Fail(502, "The department could not give the status right now. Showing the last known status.");
                }
                body = await resp.Content.ReadAsStringAsync();
                if (body.Length > MaxBody) body = null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                _logger.LogWarning(ex, "Status API of {Partner} not reachable.", partner);
                await LogAsync(code, serviceId, user.UserId, "Rejected", app.Status, partner, remoteIp, "Status API not reachable / timeout");
                return Fail(504, "The department did not respond. Showing the last known status.");
            }
            if (body == null)
                return await RejectAsync(code, serviceId, user.UserId, app.Status, partner, remoteIp, "Reply too large");

            // 6. Work out the reply: signed JWT (preferred) or the plain JSON PIPDIC sends today
            SiteToSiteReplyMessage message;
            var replyToken = ExtractToken(body);
            if (replyToken != null)
            {
                // verify the department's signature with ITS public key (same verifier as the push API)
                var verified = await _verifier.VerifyAsync(replyToken);
                if (verified.Reply == null)
                    return await RejectAsync(code, serviceId, user.UserId, app.Status, partner, remoteIp, "Reply not verified: " + verified.Error);
                var r = verified.Reply;

                // must come from THIS department and be about THIS application
                if (!string.Equals(r.PartnerId, partner, StringComparison.OrdinalIgnoreCase) || r.Message.AppNo != appCode)
                    return await RejectAsync(code, serviceId, user.UserId, app.Status, partner, remoteIp, "Reply is for a different sender / application");

                if (!await _verifier.TryConsumeJtiAsync(r.PartnerId, r.Jti, r.ExpiresUtc))
                    return await RejectAsync(code, serviceId, user.UserId, app.Status, partner, remoteIp, "Replayed reply (jti already used)");

                message = r.Message;
            }
            else if (url.Scheme == Uri.UriSchemeHttps && TryParsePlain(body, out var plainStatus, out var plainRemarks))
            {
                // Unsigned reply: its only protection is HTTPS to the exact URL saved in StatusUrl, so never accept it over plain http.
                // It carries no application number, so it is taken to be the answer to the application we just asked about.
                message = new SiteToSiteReplyMessage(appCode, serviceId, user.UserId, plainStatus, Cut(plainRemarks, 400));
            }
            //else
                //return await RejectAsync(code, serviceId, user.UserId, app.Status, partner, remoteIp, "Reply not understood (no token, not {statuscode,statusmsg} JSON)");
            else
                  return await RejectAsync(code, serviceId, user.UserId, app.Status, partner, remoteIp,
                    "Reply not understood: " + (body.Length > 300 ? body[..300] : body));

            // 7. Save (same checks and "same status twice = recorded once" as the push API)
            var applied = await _applications.ApplyReplyAsync(message, partner, remoteIp);
            if (!applied.Success)
                return Fail(502, "The department's reply could not be applied. Showing the last known status.");

            var label = (await _db.PortalStatusMaps.AsNoTracking().FirstOrDefaultAsync(s => s.StatusCode == message.Status))?.Label
                        ?? $"Status {message.Status}";
            var changed = applied.Code != "ALREADY_RECORDED";
            return new(true, 200, changed ? "Status updated." : "Already up to date.", label, changed);
        }

        // reply can be {"token":"..."} or the bare JWT
        private static string? ExtractToken(string body)
        {
            body = body.Trim();
            if (body.StartsWith('{'))
            {
                try
                {
                    using var doc = JsonDocument.Parse(body);
                    return doc.RootElement.TryGetProperty("token", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                }
                catch (JsonException) { return null; }
            }
            return body.Count(c => c == '.') == 2 ? body : null;
        }

        // PIPDIC today: {"statuscode":"6","statusmsg":"Approved"} - the body must be ONLY that JSON (no HTML / PHP warnings in front of it)
        private static bool TryParsePlain(string body, out string status, out string remarks)
        {
            status = ""; remarks = "";
            try
            {
                using var doc = JsonDocument.Parse(body.Trim());
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return false;
                status = Text(root, "statuscode")?.Trim() ?? "";
                remarks = Text(root, "statusmsg") ?? "";
                return status.Length == 1;            // the master codes are one character
            }
            catch (JsonException) { return false; }
        }

        private static string? Text(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()) : null;

        private static string Cut(string v, int max) => v.Length <= max ? v : v[..max];

        private static StatusRefreshResult Fail(int http, string message) => new(false, http, message);

        private async Task<StatusRefreshResult> RejectAsync(decimal code, int serviceId, int userId, string? status, string partner, string? ip, string detail)
        {
            await LogAsync(code, serviceId, userId, "Rejected", status, partner, ip, detail);
            return Fail(502, "The department's reply could not be verified. Showing the last known status.");
        }

        private async Task LogAsync(decimal appCode, int serviceId, int userId, string type, string? status, string partner, string? ip, string detail)
        {
            _db.ChangeTracker.Clear();
            _db.PortalSiteToSiteLogs.Add(new PortalSiteToSiteLog
            {
                AppCode = appCode,
                ServiceId = serviceId,
                UserId = userId,
                EventType = type,
                StatusCode = status,
                PartnerId = partner.Length > 100 ? partner[..100] : partner,
                RemoteIp = ip?.Length > 45 ? ip[..45] : ip,
                Detail = detail.Length > 500 ? detail[..500] : detail
            });
            await _db.SaveChangesAsync();
        }
    }
}