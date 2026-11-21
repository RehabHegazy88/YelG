using YelG.Model.Ai;
using YelG.Model.Enums;

namespace YelG.BLL.Services.Ai
{
    /// <param name="System">Who the model is and how it must behave.</param>
    /// <param name="User">The instructions followed by the data of this run.</param>
    /// <param name="JsonSchema">When set, the answer must be JSON in this schema; otherwise it is plain text.</param>
    public sealed record AiCallRequest(string ApiKey, string Model, int MaxTokens, string System, string User, string? JsonSchema);

    /// <param name="Text">The model's answer (JSON when a schema was given); null when <paramref name="Refused"/>.</param>
    public sealed record AiCallResult(string? Text, bool Refused, string Model, long InputTokens, long OutputTokens);

    /// <summary>
    /// The AI provider (implemented by the web project with the Anthropic SDK). It holds no settings: the
    /// key and the model come with every call, from the AI settings screen. The business layer never talks
    /// to a provider directly, so tests and a different provider need no change here.
    /// </summary>
    public interface IAiClient
    {
        /// <summary>Asks the model. Throws a business exception with a plain message when the call fails.</summary>
        Task<AiCallResult> CompleteAsync(AiCallRequest request, CancellationToken ct = default);

        /// <summary>Checks that the key works and may use the model, without spending tokens. Throws a business exception otherwise.</summary>
        Task VerifyAsync(string apiKey, string model, CancellationToken ct = default);
    }

    /// <summary>
    /// Settings from the server's configuration ("Ai" section), used only while nothing is saved on the AI
    /// settings screen: a key set by the system administrator in user-secrets or an environment variable.
    /// </summary>
    public sealed class AiConfigDefaults
    {
        public string? ApiKey { get; set; }
        public string? Model { get; set; }
    }

    /// <param name="InputPrice">US dollars per million input tokens.</param>
    /// <param name="OutputPrice">US dollars per million output tokens.</param>
    public sealed record AiModel(string Id, string Name, string Note, decimal InputPrice, decimal OutputPrice);

    /// <summary>The models offered on the settings screen and on each prompt.</summary>
    public static class AiModels
    {
        public const string Default = "claude-opus-5-5";

        public static IReadOnlyList<AiModel> All { get; } = new[]
        {
            new AiModel("claude-opus-5-5", "Claude Opus 5.5", "الموصى به: أفضل توازن بين جودة التحليل والتكلفة.", 4m, 20m),
            new AiModel("claude-sonnet-5-5", "Claude Sonnet 5.5", "أسرع وبنصف التكلفة؛ مناسب للمهام اليومية.", 2m, 10m),
            new AiModel("claude-haiku-5-5", "Claude Haiku 5.5", "الأرخص والأسرع؛ للمهام البسيطة والملخصات القصيرة.", 0.10m, 0.50m),
            new AiModel("claude-fable-5-2", "Claude Fable 5.2", "الأقوى في التحليل المعقد، والأعلى تكلفة.", 8m, 40m)
        };

        public static bool IsKnown(string? id) => All.Any(m => m.Id == id);

        public static string NameOf(string id) => All.FirstOrDefault(m => m.Id == id)?.Name ?? id;
    }

    /// <summary>What a dataset hands to a prompt: the record's data as text, and a short name for logs and screens.</summary>
    public sealed record PromptData(string Text, string Label);

    /// <summary>
    /// A kind of data a prompt can read ("evaluation", "company"). A prompt is linked to one dataset; it then
    /// appears on that data's screen and runs on the record open there. A new module joins the AI module by
    /// adding one of these.
    /// </summary>
    public interface IPromptDataset
    {
        string Key { get; }

        /// <summary>Arabic name for the prompt form ("التقييم").</summary>
        string Title { get; }

        /// <summary>What is sent to the model, shown on the prompt form so the writer knows what the prompt can use.</summary>
        string Description { get; }

        /// <summary>Whether prompts on this dataset may suggest scope-of-work tasks.</summary>
        bool SupportsScopeTasks { get; }

        /// <summary>Throws when the signed-in user may not see this record.</summary>
        Task EnsureAccessAsync(long entityId, CancellationToken ct = default);

        /// <summary>The record as text for the model. Checks access too.</summary>
        Task<PromptData> BuildAsync(long entityId, CancellationToken ct = default);
    }

    /// <summary>
    /// The prompts the system ships with. A prompt is copied to the database the first time it is needed and
    /// is edited there by Admins; the code refers to it only by its key.
    /// </summary>
    public static class PromptCatalog
    {
        public const string ScopeSuggestions = "evaluation.scope-suggestions";

        public static IReadOnlyList<PromptTemplate> Defaults { get; } = new[]
        {
            new PromptTemplate
            {
                Key = ScopeSuggestions,
                Title = "توصيات بمهام إضافية لنطاق العمل",
                Module = "التقييم ونطاق العمل",
                Dataset = EvaluationDataset.DatasetKey,
                OutputKind = PromptOutputKind.ScopeTasks,
                IsBuiltIn = true,
                Description = "يقرأ إجابات التقييم ونتيجته والمهام التي وُلِّدت منه، ويقترح مهامًا إضافية لم تغطِّها القواعد. الاقتراحات لا تُضاف إلا بموافقة الـAdmin ولا تحذف أي مهمة قائمة.",
                SystemPrompt =
                    "أنت مستشار مالي أول في YELG Advisory، شركة تقدم خدمات المحاسبة والإدارة المالية والمراجعة الداخلية للشركات. " +
                    "تراجع تقييم عميل أجراه أحد أعضاء الفريق لتساعد في تحديد نطاق العمل. " +
                    "تكتب بالعربية الفصحى المهنية الواضحة، وتبني كل ما تقوله على الإجابات المعروضة عليك فقط؛ لا تفترض معلومات غير موجودة.",
                Instructions =
                    "أمامك بيانات تقييم شركة: نشاطها، نتيجة التقييم، البنود الحرجة، إجابات الأسئلة، والمهام الموجودة بالفعل في نطاق العمل (وُلِّدت تلقائيًا من الإجابات).\n\n" +
                    "المطلوب: اقترح مهامًا إضافية يحتاجها هذا العميل ولم تغطِّها المهام الموجودة.\n\n" +
                    "القواعد:\n" +
                    "- لا تكرر مهمة موجودة ولا تُعِد صياغتها، ولا تقترح حذف أو تعديل أي مهمة قائمة.\n" +
                    "- كل اقتراح يستند إلى إجابة أو أكثر؛ اذكر في السبب رموز الأسئلة التي بنيت عليها (مثل C05).\n" +
                    "- اقترح ما له أثر فعلي فقط؛ من 0 إلى 6 مهام. إذا كان النطاق الحالي كافيًا فأعد قائمة فارغة.\n" +
                    "- عنوان المهمة فعل واضح قابل للتنفيذ، في سطر واحد.\n" +
                    "- لا تقدّر ساعات ولا أسعارًا؛ يحددها الفريق لاحقًا."
            }
        };

        public static PromptTemplate? Default(string key) => Defaults.FirstOrDefault(t => t.Key == key);
    }
}
