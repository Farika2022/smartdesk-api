using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartDesk.Api.Services;

public record TicketClassification
{
    [JsonPropertyName("urgency")]
    public required string Urgency { get; init; }

    [JsonPropertyName("category")]
    public required string Category { get; init; }

    [JsonPropertyName("suggested_reply")]
    public required string SuggestedReply { get; init; }
}

// Live hint shown to the customer while they type — nothing is saved.
public record TicketSuggestion
{
    [JsonPropertyName("urgency")]
    public required string Urgency { get; init; }

    [JsonPropertyName("category")]
    public required string Category { get; init; }

    [JsonPropertyName("tips")]
    public List<string> Tips { get; init; } = [];
}

public interface ITicketClassifierService
{
    // Returns null on any failure (missing/invalid key, network error, timeout,
    // malformed response) — callers fall back to the default ticket values.
    Task<TicketClassification?> ClassifyAsync(string customer, string subject, CancellationToken cancellationToken);

    // Same failure contract as ClassifyAsync.
    Task<TicketSuggestion?> SuggestAsync(string text, CancellationToken cancellationToken);
}

// Uses Groq's free-tier, OpenAI-compatible chat completions API instead of a
// paid provider. HttpClient is injected via AddHttpClient in Program.cs, which
// also sets the base address and bearer token from GROQ_API_KEY.
public class TicketClassifierService(HttpClient httpClient, ILogger<TicketClassifierService> logger) : ITicketClassifierService
{
    private const string CompanyContext = """
        You are a customer support classifier for a mobility aid company
        that makes electric walkers and wheelchairs.

        Read the customer ticket and respond ONLY with a valid JSON object.
        No explanation, no preamble, no markdown code blocks. Just raw JSON.
        """;

    private const string UrgencyGuide = """
        Urgency guide:
        - HIGH: safety risk, device unusable, customer cannot move safely
        - MEDIUM: device works but with problems, needs attention soon
        - LOW: billing, general questions, minor cosmetic issues
        """;

    private const string ClassifyPrompt = CompanyContext + """

        The JSON must have exactly these fields:
        {
          "urgency": "LOW" or "MEDIUM" or "HIGH",
          "category": "hardware" or "software" or "billing" or "shipping" or "other",
          "suggested_reply": "a short, professional, empathetic reply to the customer (2-3 sentences)"
        }

        """ + UrgencyGuide;

    private const string SuggestPrompt = CompanyContext + """

        The customer is still typing their complaint. The JSON must have exactly these fields:
        {
          "urgency": "LOW" or "MEDIUM" or "HIGH",
          "category": "hardware" or "software" or "billing" or "shipping" or "other",
          "tips": ["2 or 3 short hints (max 12 words each) about details the customer should add
                    so support can help faster, e.g. device model, when it started, error message.
                    Leave out details they already gave."]
        }

        """ + UrgencyGuide;

    public Task<TicketClassification?> ClassifyAsync(string customer, string subject, CancellationToken cancellationToken) =>
        CompleteJsonAsync<TicketClassification>(ClassifyPrompt, $"Customer: {customer}\nSubject: {subject}", "classification", cancellationToken);

    public Task<TicketSuggestion?> SuggestAsync(string text, CancellationToken cancellationToken) =>
        CompleteJsonAsync<TicketSuggestion>(SuggestPrompt, $"Complaint so far: {text}", "suggestion", cancellationToken);

    // Sends one chat completion and parses the reply as T. Any failure is logged and returns null.
    private async Task<T?> CompleteJsonAsync<T>(string systemPrompt, string userContent, string purpose, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            var requestBody = new
            {
                model = "openai/gpt-oss-20b",
                max_tokens = 500,
                response_format = new { type = "json_object" },
                messages = new object[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userContent },
                },
            };

            using var response = await httpClient.PostAsJsonAsync("chat/completions", requestBody, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning("Groq {Purpose} failed with {StatusCode}: {Body}", purpose, response.StatusCode, errorBody);
                return null;
            }

            var payload = await response.Content.ReadFromJsonAsync<GroqChatResponse>(cancellationToken: cancellationToken);
            var raw = payload?.Choices?.FirstOrDefault()?.Message?.Content;
            if (raw == null)
            {
                logger.LogWarning("Groq {Purpose} returned no content", purpose);
                return null;
            }

            return JsonSerializer.Deserialize<T>(raw);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Groq {Purpose} returned invalid JSON", purpose);
            return null;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Groq {Purpose} connection error", purpose);
            return null;
        }
        catch (TaskCanceledException ex)
        {
            logger.LogWarning(ex, "Groq {Purpose} timed out", purpose);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Groq {Purpose} failed unexpectedly", purpose);
            return null;
        }
    }

    // Minimal shape of a Groq/OpenAI chat completions response — only the fields we read.
    private record GroqChatResponse
    {
        [JsonPropertyName("choices")]
        public List<GroqChoice>? Choices { get; init; }
    }

    private record GroqChoice
    {
        [JsonPropertyName("message")]
        public GroqMessage? Message { get; init; }
    }

    private record GroqMessage
    {
        [JsonPropertyName("content")]
        public string? Content { get; init; }
    }
}
