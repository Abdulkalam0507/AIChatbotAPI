
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Google.GenAI;
using Google.GenAI.Types;
using AIChatbotAPI.Data;
using AIChatbotAPI.Models;

namespace AIChatbotAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ChatController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly ApplicationDbContext _context;

        public ChatController(
            IConfiguration configuration,
            ApplicationDbContext context)
        {
            _configuration = configuration;
            _context = context;
        }

        // Send Message with Conversation Memory
        [HttpPost("SendMessage")]
        public async Task<IActionResult> SendMessage([FromBody] ChatRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Message))
            {
                return BadRequest("Please enter your message.");
            }

            string apiKey = _configuration["Gemini:ApiKey"];

            if (string.IsNullOrEmpty(apiKey))
            {
                return BadRequest("Gemini API Key is missing.");
            }

            try
            {
                // Create Conversation ID for new chat
                string conversationId = string.IsNullOrWhiteSpace(request.ConversationId)
                    ? Guid.NewGuid().ToString()
                    : request.ConversationId;

                // Get previous 10 chat records
                var previousChats = await _context.ChatHistories
                    .Where(x => x.ConversationId == conversationId)
                    .OrderByDescending(x => x.Id)
                    .Take(10)
                    .ToListAsync();

                previousChats.Reverse();

                // Prepare conversation context
                var contents = new List<Content>();

                foreach (var chat in previousChats)
                {
                    contents.Add(new Content
                    {
                        Role = "user",
                        Parts = new List<Part>
                        {
                            new Part { Text = chat.UserMessage }
                        }
                    });

                    contents.Add(new Content
                    {
                        Role = "model",
                        Parts = new List<Part>
                        {
                            new Part { Text = chat.BotResponse }
                        }
                    });
                }

                // Add current user message
                contents.Add(new Content
                {
                    Role = "user",
                    Parts = new List<Part>
                    {
                        new Part { Text = request.Message }
                    }
                });

                var client = new Client(apiKey: apiKey);

                var response = await client.Models.GenerateContentAsync(
                    model: "gemini-3.5-flash-lite",
                    contents: contents
                );

                string answer =
                    response.Candidates?[0].Content?.Parts?[0].Text
                    ?? "AI se response nahi mila.";

                // Save current chat in database
                var chatHistory = new ChatHistory
                {
                    ConversationId = conversationId,
                    UserMessage = request.Message,
                    BotResponse = answer,
                    CreatedDate = DateTime.Now
                };

                _context.ChatHistories.Add(chatHistory);
                await _context.SaveChangesAsync();

                return Ok(new
                {
                    status = true,
                    conversationId = conversationId,
                    chatId = chatHistory.Id,
                    userMessage = request.Message,
                    botResponse = answer
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    status = false,
                    message = ex.Message
                });
            }
        }

        // Get Chat History
        [HttpGet("GetHistory")]
        public async Task<IActionResult> GetHistory(string? conversationId)
        {
            try
            {
                var query = _context.ChatHistories.AsQueryable();

                if (!string.IsNullOrWhiteSpace(conversationId))
                {
                    query = query.Where(x => x.ConversationId == conversationId);
                }

                var history = await query
                    .OrderByDescending(x => x.Id)
                    .ToListAsync();

                return Ok(new
                {
                    status = true,
                    totalRecords = history.Count,
                    data = history
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    status = false,
                    message = ex.Message
                });
            }
        }

        // Get All Conversations
        [HttpGet("GetAllConversations")]
        public async Task<IActionResult> GetAllConversations()
        {
            try
            {
                var conversations = await _context.ChatHistories
                    .GroupBy(x => x.ConversationId)
                    .Select(g => new
                    {
                        conversationId = g.Key,
                        totalMessages = g.Count(),
                        firstMessage = g.OrderBy(x => x.Id)
                                         .Select(x => x.UserMessage)
                                         .FirstOrDefault(),
                        lastMessageDate = g.Max(x => x.CreatedDate)
                    })
                    .OrderByDescending(x => x.lastMessageDate)
                    .ToListAsync();

                return Ok(new
                {
                    status = true,
                    totalConversations = conversations.Count,
                    data = conversations
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    status = false,
                    message = ex.Message
                });
            }
        }

    }

    public class ChatRequest
    {
        public string Message { get; set; } = string.Empty;

        public string? ConversationId { get; set; }
    }
}
