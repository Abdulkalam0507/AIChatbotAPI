
using System;
using System.ComponentModel.DataAnnotations;

namespace AIChatbotAPI.Models
{
    public class ChatHistory
    {
        [Key]
        public int Id { get; set; }

        public string ConversationId { get; set; } = string.Empty;

        public string UserMessage { get; set; } = string.Empty;

        public string BotResponse { get; set; } = string.Empty;

        public DateTime CreatedDate { get; set; } = DateTime.Now;
    }
}


