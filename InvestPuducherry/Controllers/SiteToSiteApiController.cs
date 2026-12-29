using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using InvestPuducherry.Interfaces;
using InvestPuducherry.Services;

namespace InvestPuducherry.Controllers
{
    /// <summary>
    /// POST /api/site-to-site/status  -  the endpoint departments call to tell us where an application stands.
    ///
    /// Request:  Authorization: Bearer &lt;JWT&gt;     (or JSON body { "token": "&lt;JWT&gt;" })
    ///           The JWT is signed by the department (RS256); its payload carries
    ///           status (1 char), service (int), regno (number), remarks (text, max 400), appno (number).
    /// Browser:  the department may instead send the applicant's browser here with an auto-submitted form (field "token").
    ///           That person is shown a short page and sent on to Application Status Tracking (see BackToPortal).
    /// Response: JSON { success, code, message, appno, status } with a matching HTTP status
    ///           200 ok | 401 token not valid | 409 token already used | 404 unknown appno |
    ///           403 not that department's service | 422 service/regno do not match | 400 bad values | 503 try again
    /// Details for the departments: Docs/SiteToSite_Status_Reply_API.md
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    [Route("api/site-to-site")]
    public class SiteToSiteApiController : ControllerBase
    {
        private readonly SiteToSiteReplyVerifier _verifier;
        private readonly ISiteToSiteApplicationService _applications;
        private readonly ILogger<SiteToSiteApiController> _logger;

        public SiteToSiteApiController(SiteToSiteReplyVerifier verifier, ISiteToSiteApplicationService applications,
            ILogger<SiteToSiteApiController> logger)
        {
            _verifier = verifier;
            _applications = applications;
            _logger = logger;
        }

        public class StatusRequest
        {
            public string? Token { get; set; }
        }

        [HttpPost("status")]
        [IgnoreAntiforgeryToken]          // the caller is another site (a server, or the applicant's browser carrying the department's form)
        [RequestSizeLimit(16384)]
        public async Task<IActionResult> Status()
        {
            // A department server (Bearer header or JSON) always gets JSON.
            // An applicant's browser that was sent here by the department's page gets a normal page instead of raw JSON.
            var fromBrowser = IsBrowserFormPost();
            try
            {
                var token = BearerToken() ?? await BodyTokenAsync();

                var verified = await _verifier.VerifyAsync(token);
                if (verified.Reply == null)
                {
                    _logger.LogWarning("Site to Site reply refused: {Error}", verified.Error);
                    if (fromBrowser) return BackToPortal(false);
                    var failCode = verified.HttpStatus == 400 ? "BAD_PARAMETER" : verified.HttpStatus == 500 ? "SERVER_ERROR" : "TOKEN_INVALID";
                    return StatusCode(verified.HttpStatus, Fail(failCode, verified.Error ?? "Token is not valid."));
                }
                var reply = verified.Reply;

                if (!await _verifier.TryConsumeJtiAsync(reply.PartnerId, reply.Jti, reply.ExpiresUtc))
                {
                    // In a browser this is nearly always a double click or a refresh: the first submit already saved it.
                    if (fromBrowser) return BackToPortal(true, "This update was already received.");
                    return Conflict(Fail("TOKEN_REUSED", "This token was already used. Send a new token."));
                }

                var result = await _applications.ApplyReplyAsync(reply.Message, reply.PartnerId,
                    HttpContext.Connection.RemoteIpAddress?.ToString());

                if (fromBrowser) return BackToPortal(result.Success);

                return StatusCode(result.HttpStatus, new
                {
                    success = result.Success,
                    code = result.Code,
                    message = result.Message,
                    appno = reply.Message.AppNo,
                    status = reply.Message.Status
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Site to Site status reply failed.");
                if (fromBrowser) return BackToPortal(false);
                return StatusCode(500, Fail("SERVER_ERROR", "The reply could not be processed. Please try again."));
            }
        }

        // True for the department's auto-submitted form (a browser navigation), false for a server call.
        private bool IsBrowserFormPost()
        {
            if (!Request.HasFormContentType) return false;
            if (BearerToken() != null) return false;
            var accept = Request.Headers.Accept.ToString();
            var dest = Request.Headers["Sec-Fetch-Dest"].ToString();
            return accept.Contains("text/html", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dest, "document", StringComparison.OrdinalIgnoreCase);
        }

        // Shown to the applicant after the department's form has been posted here.
        // It is OUR page, so the move on to Application Status Tracking starts on our own site. That matters because the
        // login cookie is SameSite=Strict: a redirect straight from the department's POST would arrive without the cookie
        // and the applicant would look logged out. Details are never shown to the applicant; they are in the log.
        private IActionResult BackToPortal(bool ok, string? note = null)
        {
            var target = WebUtility.HtmlEncode(Url.Action("MyApplications", "SiteToSite") ?? "/SiteToSite/MyApplications");
            var title = ok ? "Status updated" : "Status could not be updated";
            var text = ok
                ? (note ?? "Your application status has been recorded. Taking you back to the portal...")
                : "We could not record the status right now. Please open Application Status Tracking and press the refresh icon next to your application.";
            var refresh = ok ? $"<meta http-equiv=\"refresh\" content=\"2;url={target}\">" : "";

            var html = $@"<!DOCTYPE html>
<html lang=""en""><head><meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>{title}</title>
{refresh}</head>
<body style=""font-family:Segoe UI,Arial,sans-serif;text-align:center;padding:80px 20px;color:#1a3a52;"">
  <h2>{title}</h2>
  <p>{WebUtility.HtmlEncode(text)}</p>
  <p><a href=""{target}"">Go to Application Status Tracking</a></p>
</body></html>";

            Response.Headers["Cache-Control"] = "no-store";
            return Content(html, "text/html");
        }

        private static object Fail(string code, string message) => new { success = false, code, message };

        private string? BearerToken()
        {
            var header = Request.Headers.Authorization.ToString();
            const string prefix = "Bearer ";
            return header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? header[prefix.Length..].Trim() : null;
        }

        private async Task<string?> BodyTokenAsync()
        {
            try
            {
                if (Request.HasJsonContentType())
                    return (await Request.ReadFromJsonAsync<StatusRequest>())?.Token;
                if (Request.HasFormContentType)
                    return Request.Form["token"].ToString();
            }
            catch (Exception)
            {
                // unreadable body = no token
            }
            return null;
        }
    }
}
