using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace InvestPuducherry.Models
{
    // ---------- the existing single-window tables (only the columns this feature needs are mapped) ----------

    /// <summary>One Site to Site application. apptype = "S2S" marks the rows this feature created.</summary>
    [Table("allserviceapplication")]
    public class AllServiceApplication
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None), Column("appcode", TypeName = "numeric(18,0)")]
        public decimal AppCode { get; set; }

        [Column("serviceid")] public int? ServiceId { get; set; }
        [Column("deptcode")] public short? DeptCode { get; set; }

        [Column("registrationid", TypeName = "numeric(18,0)")] public decimal? RegistrationId { get; set; }

        [Column("appliedon", TypeName = "date")] public DateTime? AppliedOn { get; set; }
        [Column("ApplicantName")] public string? ApplicantName { get; set; }
        [Column("apptype", TypeName = "varchar(10)")] public string? AppType { get; set; }
        [Column("status", TypeName = "char(1)")] public string? Status { get; set; }
    }

    /// <summary>One status update the department sent back.</summary>
    [Table("allserviceapplicationtransaction")]
    public class AllServiceApplicationTransaction
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None), Column("serial", TypeName = "numeric(18,0)")]
        public decimal Serial { get; set; }

        [Column("appcode", TypeName = "numeric(18,0)")] public decimal? AppCode { get; set; }
        [Column("transstatusid", TypeName = "char(1)")] public string? TransStatusId { get; set; }
        [Column("remarks", TypeName = "varchar(400)")] public string? Remarks { get; set; }
        [Column("deptupdatedt", TypeName = "datetime")] public DateTime? DeptUpdateDt { get; set; }
        [Column("updatedby", TypeName = "varchar(50)")] public string? UpdatedBy { get; set; }
        [Column("updatedon", TypeName = "date")] public DateTime? UpdatedOn { get; set; }
    }

    // ---------- our own tables (Database/Portal_SiteToSite_Applications.sql) ----------

    [Table("PortalStatusMap")]
    public class PortalStatusMap
    {
        [Key, Column(TypeName = "char(1)")] public string StatusCode { get; set; } = string.Empty;
        [StringLength(60)] public string Label { get; set; } = string.Empty;
        [Column(TypeName = "varchar(10)")] public string Tone { get; set; } = "info";   // neutral | info | warning | success | danger
        public bool IsFinal { get; set; }
    }

    [Table("PortalPartnerKey")]
    public class PortalPartnerKey
    {
        [Key] public int PartnerKeyId { get; set; }
        [StringLength(100)] public string PartnerId { get; set; } = string.Empty;
        [StringLength(50)] public string? KeyId { get; set; }
        public string PublicKeyPem { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }

    [Table("PortalSiteToSiteLog")]
    public class PortalSiteToSiteLog
    {
        [Key] public long LogId { get; set; }
        [Column(TypeName = "numeric(18,0)")] public decimal? AppCode { get; set; }
        public int? ServiceId { get; set; }
        public int? UserId { get; set; }
        [Column(TypeName = "varchar(20)")] public string EventType { get; set; } = string.Empty;   // Launch | StatusUpdate | Rejected
        [Column(TypeName = "char(1)")] public string? StatusCode { get; set; }
        [StringLength(500)] public string? Remarks { get; set; }
        [StringLength(100)] public string? PartnerId { get; set; }
        [Column(TypeName = "varchar(45)")] public string? RemoteIp { get; set; }
        [StringLength(500)] public string? Detail { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    }

    [Table("PortalReplyJti")]
    public class PortalReplyJti
    {
        [Key, StringLength(200)] public string Jti { get; set; } = string.Empty;   // "partner|jti"
        [StringLength(100)] public string PartnerId { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
    }

    // ---------- what the pages receive ----------

    public class SiteToSiteHistoryItem
    {
        public DateTime? When { get; set; }
        public string Label { get; set; } = string.Empty;
        public string Tone { get; set; } = "info";
        public string? Remarks { get; set; }
    }

    public class SiteToSiteApplicationVm
    {
        public long AppCode { get; set; }
        public int? ServiceId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Department { get; set; }
        public DateTime? AppliedOn { get; set; }

        public string? StatusCode { get; set; }
        public string StatusLabel { get; set; } = string.Empty;
        public string Tone { get; set; } = "neutral";
        public bool IsFinal { get; set; }

        public string? Remarks { get; set; }
        public DateTime? LastUpdated { get; set; }
        public List<SiteToSiteHistoryItem> History { get; set; } = new();
    }
}
