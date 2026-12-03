
using AIChatbotAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace AIChatbotAPI.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<ChatHistory> ChatHistories { get; set; }

        public DbSet<DocumentChunk> DocumentChunks { get; set; }
    }
}

