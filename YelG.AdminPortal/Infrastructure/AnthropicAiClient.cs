using System.Collections.Concurrent;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using YelG.BLL.Common;
using YelG.BLL.Services.Ai;

namespace YelG.AdminPortal.Infrastructure
{
    /// <summary>
    /// Calls Claude through the official Anthropic SDK. The key and the model come with every call (from the
    /// AI settings screen). With a JSON schema the answer is structured output, so it always parses; without
    /// one it is plain text. The beta messages endpoint is used for server-side fallback: a request the model
    /// declines is retried by Anthropic on the fallback model it recommends.
    /// </summary>
    public sealed class AnthropicAiClient : IAiClient
    {
        private const string FallbackBeta = "server-side-fallback-2026-07-01";

        /// <summary>Claude Haiku 5.5 has no server-side fallback; sending the parameter changes nothing there.</summary>
        private const string NoFallbackModel = "claude-haiku-5-5";

        private readonly ILogger<AnthropicAiClient> _logger;

        // One SDK client per key (they hold the HTTP connections); a changed key simply gets a new one.
        private readonly ConcurrentDictionary<string, AnthropicClient> _clients = new();

        public AnthropicAiClient(ILogger<AnthropicAiClient> logger)
        {
            _logger = logger;
        }

        public Task<AiCallResult> CompleteAsync(AiCallRequest request, CancellationToken ct = default) => GuardAsync(async () =>
        {
            var parameters = new MessageCreateParams
            {
                Model = request.Model,
                MaxTokens = request.MaxTokens,
                System = request.System,
                OutputConfig = new BetaOutputConfig
                {
                    Effort = Effort.Medium,
                    Format = request.JsonSchema is null
                        ? null
                        : new BetaJsonOutputFormat
                        {
                            Schema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(request.JsonSchema)
                                ?? throw new InvalidOperationException("The JSON schema is empty."),
                        },
                },
                Messages = [new BetaUserMessageParam { Content = request.User }],
            };
            if (request.Model != NoFallbackModel)
                parameters = parameters with { Betas = [FallbackBeta], Fallbacks = new Default() };

            var response = await ClientFor(request.ApiKey).Beta.Messages.Create(parameters, cancellationToken: ct);

            var refused = response.StopReason == BetaStopReason.Refusal;
            if (!refused && response.StopReason == BetaStopReason.MaxTokens)
                throw new BusinessRuleException("رد النموذج أطول من الحد المسموح فانقطع. زيدي «الحد الأقصى لطول الرد» في الإعدادات، أو اطلبي ردًا أقصر في نص الـprompt.");

            var text = refused
                ? null
                : string.Concat(response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
            return new AiCallResult(text, refused, response.Model, response.Usage.InputTokens, response.Usage.OutputTokens);
        });

        public Task VerifyAsync(string apiKey, string model, CancellationToken ct = default) => GuardAsync(async () =>
        {
            // Reading the model's description proves the key works and may use this model, and costs nothing.
            await ClientFor(apiKey).Models.Retrieve(model, cancellationToken: ct);
            return true;
        });

        private AnthropicClient ClientFor(string apiKey) => _clients.GetOrAdd(apiKey, key => new AnthropicClient { ApiKey = key });

        /// <summary>Turns the SDK's errors into plain Arabic messages; the cause goes to the server log (never the key).</summary>
        private async Task<T> GuardAsync<T>(Func<Task<T>> call)
        {
            try
            {
                return await call();
            }
            catch (AnthropicUnauthorizedException ex)
            {
                _logger.LogWarning(ex, "The AI provider rejected the API key");
                throw new BusinessRuleException("مفتاح الخدمة غير صحيح أو أُلغي. راجعيه في إعدادات الذكاء الاصطناعي.");
            }
            catch (AnthropicForbiddenException ex)
            {
                _logger.LogWarning(ex, "The AI provider refused access");
                throw new BusinessRuleException("هذا المفتاح لا يملك صلاحية استخدام النموذج المختار. اختاري نموذجًا آخر أو راجعي حساب Anthropic.");
            }
            catch (AnthropicNotFoundException ex)
            {
                _logger.LogWarning(ex, "The AI model was not found");
                throw new BusinessRuleException("النموذج المختار غير متاح لهذا الحساب. اختاري نموذجًا آخر من الإعدادات.");
            }
            catch (AnthropicRateLimitException ex)
            {
                _logger.LogWarning(ex, "The AI provider is rate limiting requests");
                throw new BusinessRuleException("خدمة الذكاء الاصطناعي مشغولة الآن أو تجاوز الحساب حدّه. حاولي مرة أخرى بعد دقيقة.");
            }
            catch (AnthropicApiException ex)
            {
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
