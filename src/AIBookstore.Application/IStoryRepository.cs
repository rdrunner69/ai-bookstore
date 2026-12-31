using System.Threading.Tasks;

namespace AIBookstore.Application
{
    public interface IStoryRepository
    {
        Task<Story?> GetByIdAsync(int id);
        Task<IEnumerable<Story>> ListAsync(string? ageGroup = null);
        Task<IEnumerable<Story>> SearchAsync(string term);
        Task AddAsync(Story story);
        Task UpdateAsync(Story story);
        Task DeleteAsync(int id);
        Task<int> CountAsync();
    }
}