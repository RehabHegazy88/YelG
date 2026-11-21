using YelG.Model.Ai;

namespace YelG.BLL.Services.Ai
{
    /// <param name="System">Who the model is and how it must behave.</param>
    /// <param name="User">The instructions followed by the data of this run.</param>
    /// <param name="JsonSchema">The JSON Schema the answer must follow.</param>
    public sealed record AiJsonRequest(string System, string User, string JsonSchema);

    /// <param name="Json">The model's answer, valid against the schema; null when <paramref name="Refused"/>.</param>
    public sealed record AiJsonResult(string? Json, bool Refused, string Model, long InputTokens, long OutputTokens);

    /// <summary>
    /// The AI provider (implemented by the web project with the Anthropic SDK). The business layer never
    /// talks to a provider directly, so tests and a different provider need no change here.
    /// </summary>
    public interface IAiClient
    {
        /// <summary>False until an API key is configured; the screens then explain instead of offering AI.</summary>
        bool IsConfigured { get; }

        /// <summary>Asks for an answer in the given JSON shape. Throws a business exception when the call fails.</summary>
        Task<AiJsonResult> CompleteJsonAsync(AiJsonRequest request, CancellationToken ct = default);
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
