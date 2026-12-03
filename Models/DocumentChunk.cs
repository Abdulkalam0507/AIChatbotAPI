
using System;
using System.ComponentModel.DataAnnotations;

namespace AIChatbotAPI.Models
{
    public class DocumentChunk
    {
        [Key]
        public int Id { get; set; }

        public string FileName { get; set; } = string.Empty;

        public string ChunkText { get; set; } = string.Empty;

        public string EmbeddingJson { get; set; } = string.Empty;

        public DateTime CreatedDate { get; set; } = DateTime.Now;
    }
}


