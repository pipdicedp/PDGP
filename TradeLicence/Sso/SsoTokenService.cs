using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TradeLicence.Models;

namespace TradeLicence.Sso
{
    public record SsoTokenResult(string Token, string Jti, DateTime ExpiresUtc);

    /// <summary>The service the applicant is being sent to (goes into the token as serviceid / flag / eodbapplnno).</summary>
    public record SsoServiceInfo(int ServiceId, string? Flag, long EodbApplicationNumber)
    {
        public static readonly SsoServiceInfo None = new(0, null, 0);
    }

    public interface ISsoTokenService
    {
        /// <summary>Builds and signs a JWT for this applicant. "audience" = the portal the token is meant for.</summary>
        SsoTokenResult CreateToken(ApplicationUser user, string audience, SsoServiceInfo service);

        /// <summary>The PUBLIC half of the key - safe to give to the Excise team.</summary>
        string PublicKeyPem { get; }

        /// <summary>Checks a token the way Excise will (signature, issuer, audience, expiry). For testing here.</summary>
        Task<(bool Valid, string? Error, IDictionary<string, object>? Claims)> VerifyAsync(string token, string audience);
    }

    public class SsoTokenService : ISsoTokenService
    {
        private readonly SsoOptions _options;
        private readonly RsaSecurityKey _signingKey;   // has the private key (can sign)
        private readonly RsaSecurityKey _publicKey;    // public only (can only verify) - what Excise holds

        public string PublicKeyPem { get; }

        public SsoTokenService(IOptions<SsoOptions> options, IWebHostEnvironment env)
        {
            _options = options.Value;

            var path = Path.IsPathRooted(_options.PrivateKeyPath)
                ? _options.PrivateKeyPath
                : Path.Combine(env.ContentRootPath, _options.PrivateKeyPath);

            if (!File.Exists(path))
            {
                // Production must never invent a key: Excise would be holding a different public key.
                if (!env.IsDevelopment())
                    throw new FileNotFoundException($"SSO private key not found at '{path}'.");

                // Development convenience: create the key pair once, on first run, and keep it.
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var generated = RSA.Create(2048);
                File.WriteAllText(path, generated.ExportPkcs8PrivateKeyPem());
            }

            // Kept alive for the whole app lifetime (singleton) - deliberately not disposed.
            var rsa = RSA.Create();
            rsa.ImportFromPem(File.ReadAllText(path));

            PublicKeyPem = rsa.ExportSubjectPublicKeyInfoPem();

            _signingKey = new RsaSecurityKey(rsa) { KeyId = _options.KeyId };

            var publicOnly = RSA.Create();
            publicOnly.ImportFromPem(PublicKeyPem);
            _publicKey = new RsaSecurityKey(publicOnly) { KeyId = _options.KeyId };
        }

        public SsoTokenResult CreateToken(ApplicationUser user, string audience, SsoServiceInfo service)
        {
            var now = DateTime.UtcNow;
            var expires = now.AddSeconds(_options.TokenLifetimeSeconds);
            var jti = Guid.NewGuid().ToString();   // unique per token: lets the receiver refuse a replayed token
            long eodbRegNo = user.UserId;          // the applicant's registration number on this (investor) portal

            var descriptor = new SecurityTokenDescriptor
            {
                Issuer = _options.Issuer,
                Audience = audience,
                IssuedAt = now,
                NotBefore = now,
                Expires = expires,

                // The agreed parameters (names and types exactly as the departments expect them).
                // Standard claims (iss, aud, iat, nbf, exp, jti) are what make the token verifiable and one-time;
                // "sub" is just eodbregno again so a plain JWT library finds a subject.
                // PAN, password and address are deliberately NOT included.
                Claims = new Dictionary<string, object>
                {
                    [JwtRegisteredClaimNames.Sub] = eodbRegNo.ToString(),
                    [JwtRegisteredClaimNames.Jti] = jti,

                    ["applicantname"] = Cut(string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName!, 50),  // varchar(50)
                    ["relationname"] = string.Empty,                                           // varchar(50) - no source field yet
                    ["mobileno"] = DigitsToNumber(user.MobileNumber),                          // numeric(18,0) -> JSON number
                    ["emailid"] = user.Email ?? string.Empty,                                  // varchar(50)
                    ["flag"] = Cut(service.Flag ?? string.Empty, 20),                          // varchar(20)
                    ["serviceid"] = service.ServiceId,                                         // int
                    ["eodbregno"] = eodbRegNo,                                                 // numeric(18,0) -> JSON number
                    ["eodbapplnno"] = service.EodbApplicationNumber                            // numeric(18,0) -> JSON number
                },

                SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.RsaSha256) // RS256
            };

            var token = new JsonWebTokenHandler().CreateToken(descriptor);
            return new SsoTokenResult(token, jti, expires);
        }

        private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];

        // "98765 43210" -> 9876543210 ; nothing usable -> 0
        private static long DigitsToNumber(string? value)
        {
            var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
            return digits.Length is > 0 and <= 18 && long.TryParse(digits, out var n) ? n : 0;
        }

        public async Task<(bool Valid, string? Error, IDictionary<string, object>? Claims)> VerifyAsync(string token, string audience)
        {
            var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
            {
                ValidIssuer = _options.Issuer,
                ValidAudience = audience,
                IssuerSigningKey = _publicKey,          // PUBLIC key only - exactly what the target portal holds
                ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(5)
            });

            return (result.IsValid, result.Exception?.Message, result.IsValid ? result.Claims : null);
        }
    }
}
