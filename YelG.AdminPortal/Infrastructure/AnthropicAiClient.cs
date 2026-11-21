using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using YelG.BLL.Common;
using YelG.BLL.Services.Ai;

namespace YelG.AdminPortal.Infrastructure
{
    /// <summary>
    /// "Ai" settings. The key belongs in user-secrets or an environment variable (Ai__ApiKey), never in
    /// appsettings.json. Without a key the AI features stay switched off and say so.
    /// </summary>
    public sealed class AiOptions
    {
        public string? ApiKey { get; set; }
        public string Model { get; set; } = "claude-opus-5-5";
        public long MaxTokens { get; set; } = 16000;
    }

    /// <summary>
    /// Calls Claude through the official Anthropic SDK and asks for JSON in a given schema (structured
    /// outputs), so the answer always parses. The beta messages endpoint is used for server-side fallback:
    /// a request the model declines is retried by Anthropic on the fallback model it recommends.
    /// </summary>
    public sealed class AnthropicAiClient : IAiClient
    {
        private const string FallbackBeta = "server-side-fallback-2026-07-01";

        private readonly AiOptions _options;
        private readonly ILogger<AnthropicAiClient> _logger;
        private readonly Lazy<AnthropicClient> _client;

        public AnthropicAiClient(AiOptions options, ILogger<AnthropicAiClient> logger)
        {
            _options = options;
            _logger = logger;
            _client = new Lazy<AnthropicClient>(() => new AnthropicClient { ApiKey = _options.ApiKey });
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.ApiKey);

        public async Task<AiJsonResult> CompleteJsonAsync(AiJsonRequest request, CancellationToken ct = default)
        {
            var schema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(request.JsonSchema)
                ?? throw new InvalidOperationException("The JSON schema is empty.");

            try
            {
                var response = await _client.Value.Beta.Messages.Create(new MessageCreateParams
                {
                    Model = _options.Model,
                    MaxTokens = _options.MaxTokens,
                    Betas = [FallbackBeta],
                    Fallbacks = new Default(),
                    System = request.System,
                    OutputConfig = new BetaOutputConfig
                    {
                        Effort = Effort.Medium,
                        Format = new BetaJsonOutputFormat { Schema = schema },
                    },
                    Messages = [new BetaUserMessageParam { Content = request.User }],
                }, cancellationToken: ct);

                var refused = response.StopReason == BetaStopReason.Refusal;
                var json = refused
                    ? null
                    : string.Concat(response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
                if (!refused && response.StopReason == BetaStopReason.MaxTokens)
                    throw new BusinessRuleException("رد النموذج أطول من الحد المسموح فانقطع. قلّلي المطلوب في نص القالب وحاولي مرة أخرى.");

                return new AiJsonResult(json, refused, response.Model, response.Usage.InputTokens, response.Usage.OutputTokens);
            }
            catch (AnthropicRateLimitException ex)
            {
                _logger.LogWarning(ex, "The AI provider is rate limiting requests");
                throw new BusinessRuleException("خدمة الذكاء الاصطناعي مشغولة الآن. حاولي مرة أخرى بعد دقيقة.");
            }
            catch (AnthropicUnauthorizedException ex)
            {
                _logger.LogError(ex, "The AI provider rejected the API key");
                throw new BusinessRuleException("مفتاح خدمة الذكاء الاصطناعي غير صحيح أو منتهي. يراجعه مسؤول النظام في الإعدادات.");
            }
            catch (AnthropicApiException ex)
            {
                // The cause goes to the server log; the user sees a plain message (never the key or the request).
                _logger.LogError(ex, "The AI request failed");
                throw new BusinessRuleException("تعذّر الحصول على رد من خدمة الذكاء الاصطناعي الآن. حاولي مرة أخرى بعد قليل.");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "The AI provider could not be reached");
                throw new BusinessRuleException("تعذّر الاتصال بخدمة الذكاء الاصطناعي. تحققي من اتصال الخادم بالإنترنت.");
            }
        }
    }
}
