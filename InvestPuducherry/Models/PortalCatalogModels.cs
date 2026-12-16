using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace InvestPuducherry.Models
{
    // ---------- existing single-window master tables (read only - this app never writes to them) ----------

    [Table("eodbonlineservicesmast")]
    public class EodbService
    {
        [Key, Column("serviceid")] public int ServiceId { get; set; }
        [Column("servicedesc")] public string? ServiceDesc { get; set; }
        [Column("deptserviceurl")] public string? DeptServiceUrl { get; set; }
    }

    [Table("eodbdeptmast")]
    public class EodbDepartment
    {
        [Key, Column("deptcode")] public short DeptCode { get; set; }   // smallint in the master table
        [Column("deptname")] public string? DeptName { get; set; }
    }

    // ---------- our own table: which master services appear on the dashboard, and where ----------

    /// <summary>
    /// One row = one dashboard card. The master tables say WHAT a service is (name, url); the master has no
    /// field saying "runs on this portal" or "lives on another site", so that decision lives here.
    /// Section "InService"  : an application on this portal      -> InServiceController / InServiceAction
    /// Section "SiteToSite" : another department's portal       -> SsoAudience set  = JWT sign-in (POST)
    ///                                                              SsoAudience null = plain link
    /// </summary>
    [Table("PortalServiceConfig")]
    public class PortalServiceConfig
    {
        [Key] public int ConfigId { get; set; }
        public int ServiceId { get; set; }                       // = eodbonlineservicesmast.serviceid

        [StringLength(20)] public string Section { get; set; } = "InService";

        public int? DeptCode { get; set; }                        // = eodbdeptmast.deptcode (label on the card)

        [StringLength(300)] public string? Title { get; set; }    // null = use the master's servicedesc
        [StringLength(300)] public string? Description { get; set; }
        [StringLength(16)] public string? Icon { get; set; }
        public byte Accent { get; set; } = 1;                     // 1-5, same colours as before
        [StringLength(40)] public string ButtonText { get; set; } = "New Application";

        [StringLength(60)] public string? InServiceController { get; set; }
        [StringLength(60)] public string? InServiceAction { get; set; }

        [StringLength(500)] public string? LaunchUrl { get; set; }   // null = use the master's deptserviceurl
        [StringLength(100)] public string? SsoAudience { get; set; } // "aud" claim of the JWT for that portal
        [StringLength(50)] public string TokenParameterName { get; set; } = "token";
        [StringLength(20)] public string? ServiceFlag { get; set; }   // sent as "flag" in the token (varchar(20))

        [StringLength(500)] public string? StatusUrl { get; set; }   // department's "give me the current status" API; null = not supported

        public bool OpenInNewTab { get; set; }

        public int SortOrder { get; set; } = 100;
        public bool IsActive { get; set; } = true;
    }

    // ---------- what the dashboard view receives ----------

    public class DashboardCardVm
    {
        public int ServiceId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? Department { get; set; }
        public string Icon { get; set; } = "📄";
        public int Accent { get; set; } = 1;
        public string ButtonText { get; set; } = "New Application";
        public string Href { get; set; } = "#";
        public bool NewTab { get; set; }
        public bool IsSecureLink { get; set; }   // JWT single sign-on
        public bool IsExternal { get; set; }     // leaves this portal (secure or plain)

        // Site to Site only: the applicant's latest application for this service (if any)
        public long? AppNo { get; set; }
        public string? AppStatus { get; set; }
        public string? AppTone { get; set; }
    }

    public class DashboardIndexVm
    {
        public List<DashboardCardVm> InServices { get; set; } = new();
        public List<DashboardCardVm> SiteToSite { get; set; } = new();
        public string? Error { get; set; }
    }
}
