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
        [IgnoreAntiforgeryToken]          // machine-to-machine: there is no browser form or cookie
        [RequestSizeLimit(16384)]
        public async Task<IActionResult> Status()
        {
            try
            {
                var token = BearerToken() ?? await BodyTokenAsync();

                var verified = await _verifier.VerifyAsync(token);
                if (verified.Reply == null)
                {
                    _logger.LogWarning("Site to Site reply refused: {Error}", verified.Error);
                    var failCode = verified.HttpStatus == 400 ? "BAD_PARAMETER" : verified.HttpStatus == 500 ? "SERVER_ERROR" : "TOKEN_INVALID";
                    return StatusCode(verified.HttpStatus, Fail(failCode, verified.Error ?? "Token is not valid."));
                }
                var reply = verified.Reply;

                if (!await _verifier.TryConsumeJtiAsync(reply.PartnerId, reply.Jti, reply.ExpiresUtc))
                    return Conflict(Fail("TOKEN_REUSED", "This token was already used. Send a new token."));

                var result = await _applications.ApplyReplyAsync(reply.Message, reply.PartnerId,
                    HttpContext.Connection.RemoteIpAddress?.ToString());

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
                return StatusCode(500, Fail("SERVER_ERROR", "The reply could not be processed. Please try again."));
            }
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
