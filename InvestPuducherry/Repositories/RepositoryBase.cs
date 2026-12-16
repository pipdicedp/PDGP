using System.Threading.Tasks;
using InvestPuducherry.Data;

namespace InvestPuducherry.Repositories
{
    public abstract class RepositoryBase
    {
        protected readonly ApplicationDbContext _context;

        protected RepositoryBase(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }
    }
}
