using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using InvestPuducherry.Data;
using InvestPuducherry.Models;
using InvestPuducherry.Sso;

namespace InvestPuducherry.Services
{
    public record SiteToSiteVerifiedReply(string PartnerId, string Jti, DateTime ExpiresUtc, SiteToSiteReplyMessage Message);

    /// <summary>Reply = verified message, or Error (+ the HTTP status to answer with).</summary>
    public record SiteToSiteVerifyResult(SiteToSiteVerifiedReply? Reply, string? Error, int HttpStatus);

    /// <summary>
    /// Checks a status reply sent by a department. The reply is a JWT signed (RS256) with the DEPARTMENT's private key:
    ///   iss = the department's partner id (= the service's SsoAudience, e.g. "pipdic-portal")
    ///   aud = our issuer name (SsoOptions.Issuer)
    ///   exp = short expiry,  jti = unique id (accepted once)
    ///   status, service, regno, remarks, appno = the reply parameters
    /// The signature is checked against the public key(s) saved for that partner in PortalPartnerKey.
    /// </summary>
    public class SiteToSiteReplyVerifier
    {
        private const int MaxTokenLength = 8192;
        private static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(10);

        private readonly PortalCatalogDbContext _db;
        private readonly SsoOptions _sso;
        private readonly ILogger<SiteToSiteReplyVerifier> _logger;

        public SiteToSiteReplyVerifier(PortalCatalogDbContext db, IOptions<SsoOptions> sso, ILogger<SiteToSiteReplyVerifier> logger)
        {
            _db = db;
            _sso = sso.Value;
            _logger = logger;
        }

        public async Task<SiteToSiteVerifyResult> VerifyAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength)
                return Bad(401, "Token is missing or too long.");
            token = token.Trim();

            JsonWebToken jwt;
            try { jwt = new JsonWebToken(token); }
            catch (Exception) { return Bad(401, "Token format is wrong."); }

            // The issuer is read BEFORE the signature is checked, only to pick which public key to check it with.
            var partnerId = jwt.Issuer;
            if (string.IsNullOrWhiteSpace(partnerId)) return Bad(401, "Token has no issuer.");

            var keys = await _db.PortalPartnerKeys.AsNoTracking()
                .Where(k => k.PartnerId == partnerId && k.IsActive)
                .ToListAsync();
            if (keys.Count == 0) return Bad(401, "Unknown sender.");

            var rsaKeys = new List<RSA>();
            try
            {
                var securityKeys = new List<SecurityKey>();
                foreach (var k in keys)
                {
                    var rsa = RSA.Create();
                    rsaKeys.Add(rsa);
                    rsa.ImportFromPem(k.PublicKeyPem);
                    securityKeys.Add(new RsaSecurityKey(rsa) { KeyId = k.KeyId });
                }

                var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
                {
                    ValidIssuer = partnerId,
                    ValidAudience = _sso.Issuer,
                    IssuerSigningKeys = securityKeys,
                    TryAllIssuerSigningKeys = true,
                    ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },   // RS256 only
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                });

                if (!result.IsValid) return Bad(401, Explain(result.Exception));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not check the key(s) saved for partner {PartnerId}.", partnerId);
                return Bad(500, "The sender's key could not be used. Contact the portal team.");
            }
            finally
            {
                foreach (var rsa in rsaKeys) rsa.Dispose();
            }

            // a reply is meant to be used right away: refuse tokens that stay valid for long
            if (jwt.ValidTo > DateTime.UtcNow.Add(MaxLifetime))
                return Bad(401, "Token lifetime is too long (maximum 10 minutes).");

            var jti = jwt.Id;
            if (string.IsNullOrWhiteSpace(jti) || jti.Length > 64) return Bad(400, "Token needs a jti of at most 64 characters.");

            if (!TryLong(jwt, "appno", out var appNo)) return Bad(400, "appno is missing or not a number.");
            if (!TryLong(jwt, "service", out var service) || service is < 1 or > int.MaxValue) return Bad(400, "service is missing or not a valid service id.");
            if (!TryLong(jwt, "regno", out var regNo)) return Bad(400, "regno is missing or not a number.");

            var status = TryString(jwt, "status");
            if (string.IsNullOrEmpty(status)) return Bad(400, "status is missing.");

            var remarks = TryString(jwt, "remarks") ?? string.Empty;

            var message = new SiteToSiteReplyMessage(appNo, (int)service, regNo, status, remarks);
            return new SiteToSiteVerifyResult(new SiteToSiteVerifiedReply(partnerId, jti, jwt.ValidTo, message), null, 200);
        }

        /// <summary>One-time use: true the first time this partner's jti is seen, false for a replayed token.</summary>
        public async Task<bool> TryConsumeJtiAsync(string partnerId, string jti, DateTime expiresUtc)
        {
            var cutoff = DateTime.UtcNow.AddHours(-1);
            await _db.PortalReplyJtis.Where(j => j.ExpiresAt < cutoff).ExecuteDeleteAsync();   // housekeeping

            _db.PortalReplyJtis.Add(new PortalReplyJti { Jti = $"{partnerId}|{jti}", PartnerId = partnerId, ExpiresAt = expiresUtc });
            try
            {
                await _db.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateException)
            {
                _db.ChangeTracker.Clear();
                return false;      // the key (partner|jti) already exists
            }
        }

        // ---- helpers ----

        private static SiteToSiteVerifyResult Bad(int http, string error) => new(null, error, http);

        private static string Explain(Exception? ex) => ex switch
        {
            SecurityTokenExpiredException => "Token has expired.",
            SecurityTokenNotYetValidException => "Token is not valid yet.",
            SecurityTokenInvalidAudienceException => "Token audience is wrong.",
            SecurityTokenInvalidIssuerException => "Token issuer is wrong.",
            SecurityTokenInvalidSignatureException => "Signature is not valid.",   // also covers "signing key not found" (a sub-class)
            _ => "Token is not valid."
        };

        // numbers may arrive as JSON numbers or as numeric strings
        private static bool TryLong(JsonWebToken jwt, string name, out long value)
        {
            value = 0;
            try
            {
                if (jwt.TryGetPayloadValue<long>(name, out var n)) { value = n; return value > 0; }
            }
            catch (Exception) { /* not a number - try as text */ }

            try
            {
                if (jwt.TryGetPayloadValue<string>(name, out var s) &&
                    long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                {
                    value = parsed;
                    return value > 0;
                }
            }
            catch (Exception) { /* not text either */ }
            return false;
        }

        private static string? TryString(JsonWebToken jwt, string name)
        {
            try { return jwt.TryGetPayloadValue<string>(name, out var s) ? s : null; }
            catch (Exception) { return null; }
        }
    }
}