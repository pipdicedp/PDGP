namespace InvestPuducherry.Sso
{
    /// <summary>One portal the applicant can be signed in to (Excise, PIPDIC, ...).</summary>
    public class SsoTargetOptions
    {
        /// <summary>Where the token is POSTed. A path starting with "/" means "this same site" (used for the local test).</summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>"aud" claim - that portal will only accept tokens made for it.</summary>
        public string Audience { get; set; } = string.Empty;

        /// <summary>Name of the form field that carries the token.</summary>
        public string TokenParameterName { get; set; } = "token";
    }

    /// <summary>appsettings.json  ->  "Sso": { ... }   (see SSO_SETUP.md). Every value has a default.</summary>
    public class SsoOptions
    {
        /// <summary>"iss" claim - who created the token (us). Every target checks this value.</summary>
        public string Issuer { get; set; } = "invest-puducherry-portal";

        /// <summary>"kid" header - names the key, so keys can be rotated later without breaking the targets.</summary>
        public string KeyId { get; set; } = "portal-2026-01";

        /// <summary>Private key (PEM). Relative paths are under the project folder. NEVER commit this file.</summary>
        public string PrivateKeyPath { get; set; } = "Keys/sso_private.pem";

        /// <summary>Short on purpose: the token only has to survive one redirect.</summary>
        public int TokenLifetimeSeconds { get; set; } = 60;

        /// <summary>Key = the name used in the URL:  /Sso/Go/excise , /Sso/Go/pipdic</summary>
        public Dictionary<string, SsoTargetOptions> Targets { get; set; } = new(StringComparer.OrdinalIgnoreCase)
        {
            ["excise"] = new SsoTargetOptions
            {
                Url = "http://10.164.89.117:8084/ExciseLicense/ApplyFL2.do?mode=ApplyFL2License",
                Audience = "excise-portal"
            },
            ["pipdic"] = new SsoTargetOptions
            {
                Url = "https://pipdic.in/allotment/nic/application_org",
                Audience = "pipdic-portal"
            },
            // Development only: posts to /Sso/TestReceive on THIS site, which verifies the token like a real target would.
            ["test"] = new SsoTargetOptions
            {
                Url = "/Sso/TestReceive",
                Audience = "test-portal"
            }
        };
    }
}
