using System.Security.Cryptography;
using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.DAL.Access.Helpers;
using YelG.Model.Ai;

namespace YelG.BLL.Services.Ai
{
    /// <summary>The key and model a call uses, resolved from the settings screen (or the server's configuration).</summary>
    public sealed record AiCredentials(string ApiKey, string Model, int MaxTokens);

    /// <summary>
    /// The AI module's settings screen: the provider's API key (stored encrypted, never shown again) and the
    /// default model. Admins only.
    /// </summary>
    public interface IAiSettingsService
    {
        Task<AiSettingsView> GetAsync(CancellationToken ct = default);

        Task UpdateAsync(SaveAiSettingsRequest request, CancellationToken ct = default);

        /// <summary>Checks the key and the model with the provider; returns a message for the screen. Spends no tokens.</summary>
        Task<string> TestAsync(CancellationToken ct = default);

        /// <summary>For the module's own calls: the credentials, or null when no key is available. No admin check.</summary>
        Task<AiCredentials?> ResolveAsync(CancellationToken ct = default);
    }

    public sealed class AiSettingsService : IAiSettingsService
    {
        public const int MinTokens = 1000;
        public const int MaxTokensLimit = 64000;
        private const int DefaultMaxTokens = 16000;

        private readonly IPromptRepository _prompts;
        private readonly IAiClient _client;
        private readonly IEncryptionService _encryption;
        private readonly AiConfigDefaults _config;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public AiSettingsService(IPromptRepository prompts, IAiClient client, IEncryptionService encryption, AiConfigDefaults config,
            IActivityLogRepository log, IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _prompts = prompts;
            _client = client;
            _encryption = encryption;
            _config = config;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<AiSettingsView> GetAsync(CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var settings = await _prompts.GetSettingsAsync(ct);
            var saved = !string.IsNullOrEmpty(settings?.ApiKeyCipher);
            var fromConfig = !saved && !string.IsNullOrWhiteSpace(_config.ApiKey);
            return new AiSettingsView(
                HasKey: saved || fromConfig,
                KeyHint: saved ? "…" + settings!.KeyHint : string.Empty,
                KeyFromConfig: fromConfig,
                CanStoreKey: CanEncrypt(),
                Model: ModelOf(settings),
                MaxTokens: settings?.MaxTokens ?? DefaultMaxTokens,
                Models: AiModels.All);
        }

        public async Task UpdateAsync(SaveAiSettingsRequest request, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var model = string.IsNullOrWhiteSpace(request.Model) ? AiModels.Default : request.Model.Trim();
            if (!AiModels.IsKnown(model)) throw new BusinessRuleException("اختاري نموذجًا من القائمة.");
            if (request.MaxTokens < MinTokens || request.MaxTokens > MaxTokensLimit)
                throw new BusinessRuleException($"الحد الأقصى لطول الرد يجب أن يكون بين {MinTokens:#,0} و{MaxTokensLimit:#,0} token.");

            var settings = await _prompts.GetSettingsAsync(ct);
            if (settings is null)
            {
                settings = new AiSettings();
                _prompts.Add(settings);
            }

            var changes = new List<string>();
            var key = (request.ApiKey ?? string.Empty).Trim();
            if (request.RemoveKey)
            {
                settings.ApiKeyCipher = null;
                settings.KeyHint = string.Empty;
                changes.Add("حذف مفتاح الخدمة");
            }
            else if (key.Length > 0)
            {
                if (key.Length < 20 || key.Length > 300 || key.Any(char.IsWhiteSpace))
                    throw new BusinessRuleException("مفتاح الخدمة غير صحيح. انسخيه كاملًا من حساب Anthropic (يبدأ بـ sk-ant-).");
                try
                {
                    settings.ApiKeyCipher = _encryption.Encrypt(key);
                }
                catch (Exception ex) when (ex is InvalidOperationException or CryptographicException)
                {
                    throw new BusinessRuleException("لا يمكن حفظ المفتاح: مفتاح تشفير النظام (Encryption:Key) غير مضبوط على الخادم. يضبطه مسؤول النظام أولًا.");
                }
                settings.KeyHint = key[^4..];
                changes.Add("تغيير مفتاح الخدمة");   // the key itself is never logged
            }

            if (settings.Model != model) changes.Add($"النموذج: {AiModels.NameOf(model)}");
            settings.Model = model;
            settings.MaxTokens = request.MaxTokens;

            _log.Add("AI_SETTINGS_UPDATE", "تحديث إعدادات الذكاء الاصطناعي" + (changes.Count > 0 ? ": " + string.Join("، ", changes) : ""));
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task<string> TestAsync(CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var credentials = await ResolveAsync(ct)
                ?? throw new BusinessRuleException("لا يوجد مفتاح خدمة بعد. احفظي المفتاح أولًا ثم اختبري الاتصال.");
            await _client.VerifyAsync(credentials.ApiKey, credentials.Model, ct);
            return $"الاتصال يعمل: المفتاح صحيح والنموذج {AiModels.NameOf(credentials.Model)} متاح.";
        }

        public async Task<AiCredentials?> ResolveAsync(CancellationToken ct = default)
        {
            var settings = await _prompts.GetSettingsAsync(ct);
            string? key = null;
            if (!string.IsNullOrEmpty(settings?.ApiKeyCipher))
            {
                try
                {
                    key = _encryption.Decrypt(settings.ApiKeyCipher);
                }
                catch (Exception ex) when (ex is InvalidOperationException or CryptographicException or FormatException)
                {
                    // The system's encryption key changed since the API key was saved.
                    throw new BusinessRuleException("تعذّرت قراءة مفتاح الخدمة المحفوظ (تغيّر مفتاح تشفير النظام). أعيدي إدخال المفتاح في إعدادات الذكاء الاصطناعي.");
                }
            }
            key ??= string.IsNullOrWhiteSpace(_config.ApiKey) ? null : _config.ApiKey.Trim();
            return key is null ? null : new AiCredentials(key, ModelOf(settings), settings?.MaxTokens ?? DefaultMaxTokens);
        }

        private string ModelOf(AiSettings? settings) =>
            AiModels.IsKnown(settings?.Model) ? settings!.Model
            : AiModels.IsKnown(_config.Model) ? _config.Model!
            : AiModels.Default;

        private bool CanEncrypt()
        {
            try
            {
                _encryption.Encrypt("probe");
                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException or CryptographicException)
            {
                return false;
            }
        }
    }
}
