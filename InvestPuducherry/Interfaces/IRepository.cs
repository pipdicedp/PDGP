using System.Threading.Tasks;

namespace InvestPuducherry.Interfaces
{
    public interface IRepository<T> where T : class
    {
        Task AddAsync(T entity);
    }
}
