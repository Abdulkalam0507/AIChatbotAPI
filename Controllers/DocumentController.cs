
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;
using Google.GenAI;
using AIChatbotAPI.Data;
using AIChatbotAPI.Models;
using System.Text;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System;
using System.Linq;

namespace AIChatbotAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class DocumentController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public DocumentController(
            ApplicationDbContext context,
            IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // PDF Upload API
        [HttpPost("UploadPDF")]
        public async Task<IActionResult> UploadPDF(IFormFile file)
        {
            try
            {
                if (file == null || file.Length == 0)
                {
                    return BadRequest(new
                    {
                        status = false,
                        message = "Please select a PDF file."
                    });
                }

                if (Path.GetExtension(file.FileName).ToLower() != ".pdf")
                {
                    return BadRequest(new
                    {
                        status = false,
                        message = "Only PDF files are allowed."
                    });
                }

                string apiKey = _configuration["Gemini:ApiKey"];

                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    return BadRequest("Gemini API Key is missing.");
                }

                // Extract PDF Text
                StringBuilder extractedText = new StringBuilder();

                using (var stream = file.OpenReadStream())
                using (var pdf = PdfDocument.Open(stream))
                {
                    foreach (var page in pdf.GetPages())
                    {
                        extractedText.AppendLine(page.Text);
                    }
                }

                string pdfText = extractedText.ToString();

                if (string.IsNullOrWhiteSpace(pdfText))
                {
                    return BadRequest("No readable text found in PDF.");
                }

                var client = new Client(apiKey: apiKey);

                // Create Text Chunks
                int chunkSize = 1000;
                int overlap = 150;
                int start = 0;
                int totalChunks = 0;

                while (start < pdfText.Length)
                {
                    int length = Math.Min(
                        chunkSize,
                        pdfText.Length - start);

                    string chunkText = pdfText.Substring(start, length);

                    // Generate Embedding
                    var embeddingResponse =
                        await client.Models.EmbedContentAsync(
                            model: "gemini-embedding-001",
                            contents: chunkText
                        );

                    var embeddingValues =
                        embeddingResponse.Embeddings?[0].Values;

                    if (embeddingValues == null)
                    {
                        throw new Exception(
                            "Embedding could not be generated.");
                    }

                    string embeddingJson =
                        JsonSerializer.Serialize(embeddingValues);

                    // Save in Database
                    var documentChunk = new DocumentChunk
                    {
                        FileName = file.FileName,
                        ChunkText = chunkText,
                        EmbeddingJson = embeddingJson,
                        CreatedDate = DateTime.Now
                    };

                    _context.DocumentChunks.Add(documentChunk);

                    totalChunks++;

                    start += chunkSize - overlap;
                }

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    status = true,
                    message = "PDF uploaded and embeddings saved successfully.",
                    fileName = file.FileName,
                    totalCharacters = pdfText.Length,
                    totalChunks = totalChunks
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

        // Ask Question from PDF API
        [HttpPost("AskPDF")]
        public async Task<IActionResult> AskPDF(
            [FromBody] PDFQuestionRequest request)
        {
            try
            {
                if (request == null ||
                    string.IsNullOrWhiteSpace(request.Question))
                {
                    return BadRequest("Please enter your question.");
                }

                string apiKey = _configuration["Gemini:ApiKey"];

                if (string.IsNullOrWhiteSpace(apiKey))
                {
                    return BadRequest("Gemini API Key is missing.");
                }

                var client = new Client(apiKey: apiKey);

                // Generate Question Embedding
                var embeddingResponse =
                    await client.Models.EmbedContentAsync(
                        model: "gemini-embedding-001",
                        contents: request.Question
                    );

                var questionValues =
    embeddingResponse.Embeddings?[0].Values;

                if (questionValues == null)
                {
                    return BadRequest("Question embedding could not be generated.");
                }
                float[] questionEmbedding = questionValues
                    .Select(x => Convert.ToSingle(x))
                    .ToArray();

                // Get PDF Chunks from Database
                var documentChunks = await _context.DocumentChunks
                    .Where(x => !string.IsNullOrEmpty(x.EmbeddingJson))
                    .ToListAsync();

                if (documentChunks.Count == 0)
                {
                    return BadRequest("Please upload a PDF first.");
                }

                // Calculate Cosine Similarity
                var relevantChunks = documentChunks
                    .Select(x =>
                    {
                        float[] savedEmbedding =
                            JsonSerializer.Deserialize<float[]>(
                                x.EmbeddingJson) ?? Array.Empty<float>();

                        double similarity = 0;

                        if (savedEmbedding.Length ==
                            questionEmbedding.Length)
                        {
                            double dotProduct = 0;
                            double magnitudeA = 0;
                            double magnitudeB = 0;

                            for (int i = 0;
                                i < questionEmbedding.Length;
                                i++)
                            {
                                dotProduct +=
                                    questionEmbedding[i] *
                                    savedEmbedding[i];

                                magnitudeA +=
                                    questionEmbedding[i] *
                                    questionEmbedding[i];

                                magnitudeB +=
                                    savedEmbedding[i] *
                                    savedEmbedding[i];
                            }

                            if (magnitudeA > 0 && magnitudeB > 0)
                            {
                                similarity = dotProduct /
                                    (Math.Sqrt(magnitudeA) *
                                     Math.Sqrt(magnitudeB));
                            }
                        }

                        return new
                        {
                            x.FileName,
                            x.ChunkText,
                            Similarity = similarity
                        };
                    })
                    .OrderByDescending(x => x.Similarity)
                    .Take(5)
                    .ToList();

                // Prepare PDF Context
                StringBuilder contextText = new StringBuilder();

                foreach (var chunk in relevantChunks)
                {
                    contextText.AppendLine(chunk.ChunkText);
                }

                // Prepare Prompt
                string prompt =
                    "Answer the user's question using only the PDF content given below. " +
                    "If the answer is not available in the PDF, clearly say that it is not available in the uploaded PDF. " +
                    "Do not invent information.\n\n" +
                    "PDF Content:\n" +
                    contextText.ToString() +
                    "\n\nUser Question:\n" +
                    request.Question;

                // Generate Gemini Answer
                var response =
                    await client.Models.GenerateContentAsync(
                        model: "gemini-3.5-flash-lite",
                        contents: prompt
                    );

                string answer =
                    response.Candidates?[0].Content?.Parts?[0].Text
                    ?? "AI se response nahi mila.";

                return Ok(new
                {
                    status = true,
                    question = request.Question,
                    answer = answer,
                    matchedChunks = relevantChunks.Count,
                    sourceFiles = relevantChunks
                        .Select(x => x.FileName)
                        .Distinct()
                        .ToList()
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

    // Question Request Model
    public class PDFQuestionRequest
    {
        public string Question { get; set; } = string.Empty;
    }
}
