using Microsoft.EntityFrameworkCore;
using InvestPuducherry.Models;

namespace InvestPuducherry.Data
{
    /// <summary>
    /// The services catalogue behind the dashboard and the Site to Site applications
    /// (same database, own context like Electricity / Firms).
    /// </summary>
    public class PortalCatalogDbContext : DbContext
    {
        public PortalCatalogDbContext(DbContextOptions<PortalCatalogDbContext> options) : base(options) { }

        // dashboard catalogue
        public DbSet<PortalServiceConfig> PortalServiceConfigs { get; set; } = null!;
        public DbSet<EodbService> EodbServices { get; set; } = null!;
        public DbSet<EodbDepartment> EodbDepartments { get; set; } = null!;

        // Site to Site applications
        public DbSet<AllServiceApplication> AllServiceApplications { get; set; } = null!;
        public DbSet<AllServiceApplicationTransaction> AllServiceApplicationTransactions { get; set; } = null!;
        public DbSet<PortalStatusMap> PortalStatusMaps { get; set; } = null!;
        public DbSet<PortalPartnerKey> PortalPartnerKeys { get; set; } = null!;
        public DbSet<PortalSiteToSiteLog> PortalSiteToSiteLogs { get; set; } = null!;
        public DbSet<PortalReplyJti> PortalReplyJtis { get; set; } = null!;
    }
}
