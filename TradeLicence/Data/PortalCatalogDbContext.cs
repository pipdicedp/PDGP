using Microsoft.EntityFrameworkCore;
using TradeLicence.Models;

namespace TradeLicence.Data
{
    /// <summary>The services catalogue behind the dashboard (same database, own context like Electricity / Firms).</summary>
    public class PortalCatalogDbContext : DbContext
    {
        public PortalCatalogDbContext(DbContextOptions<PortalCatalogDbContext> options) : base(options) { }

        public DbSet<PortalServiceConfig> PortalServiceConfigs { get; set; } = null!;
        public DbSet<EodbService> EodbServices { get; set; } = null!;
        public DbSet<EodbDepartment> EodbDepartments { get; set; } = null!;
    }
}
