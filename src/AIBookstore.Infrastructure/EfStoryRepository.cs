using Microsoft.EntityFrameworkCore;
using AIBookstore.Application;

namespace AIBookstore.Infrastructure
{
    public class EfStoryRepository : IStoryRepository
    {
        private readonly AppDbContext _context;

        public EfStoryRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<Story?> GetByIdAsync(int id)
        {
            return await _context.Stories.FindAsync(id);
        }

        public async Task<IEnumerable<Story>> ListAsync(string? ageGroup = null)
        {
            var query = _context.Stories.AsQueryable();
            
            if (!string.IsNullOrEmpty(ageGroup))
            {
                query = query.Where(s => s.AgeGroup == ageGroup);
            }
            
            return await query.ToListAsync();
        }

        public async Task<IEnumerable<Story>> SearchAsync(string term)
        {
            var query = _context.Stories.AsQueryable();
            
            if (!string.IsNullOrEmpty(term))
            {
                query = query.Where(s => 
                    s.Title.Contains(term) || 
                    s.Tags.Contains(term) || 
                    s.BodyPreview.Contains(term));
            }
            
            return await query.ToListAsync();
        }

        public async Task AddAsync(Story story)
        {
            _context.Stories.Add(story);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(Story story)
        {
            _context.Stories.Update(story);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var story = await _context.Stories.FindAsync(id);
            if (story != null)
            {
                _context.Stories.Remove(story);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<int> CountAsync()
        {
            return await _context.Stories.CountAsync();
        }
    }
}