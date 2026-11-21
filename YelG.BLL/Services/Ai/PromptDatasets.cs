using System.Text;
using YelG.BLL.Common;
using YelG.BLL.Services.Companies;
using YelG.BLL.Services.Evaluations;
using YelG.BLL.Services.QuestionBank;
using YelG.BLL.Services.Scope;
using YelG.Model.Enums;

namespace YelG.BLL.Services.Ai
{
    /// <summary>
    /// An evaluation as the model reads it: activity, score, critical breaches, answers and the tasks already in
    /// the scope of work. The company's name is left out: the answers are what the analysis depends on, and
    /// less identifying data leaves the system.
    /// </summary>
    public sealed class EvaluationDataset : IPromptDataset
    {
        public const string DatasetKey = "evaluation";

        private readonly IEvaluationService _evaluations;
        private readonly IQuestionBankService _questionBank;
        private readonly IScopeService _scope;

        public EvaluationDataset(IEvaluationService evaluations, IQuestionBankService questionBank, IScopeService scope)
        {
            _evaluations = evaluations;
            _questionBank = questionBank;
            _scope = scope;
        }

        public string Key => DatasetKey;
        public string Title => "التقييم";
        public string Description => "نشاط الشركة، درجة الثقة، الحكم المهني وملاحظة المقيم، البنود الحرجة، إجابات الأسئلة برموزها، والمهام الموجودة في نطاق العمل. لا يُرسل اسم الشركة. يظهر في صفحة نطاق العمل.";
        public bool SupportsScopeTasks => true;

        public async Task EnsureAccessAsync(long entityId, CancellationToken ct = default) => await _evaluations.GetAsync(entityId, ct);

        public async Task<PromptData> BuildAsync(long entityId, CancellationToken ct = default) => (await ReadAsync(entityId, ct)).Data;

        /// <summary>The data and, for the scope suggestions, the titles of the tasks already generated.</summary>
        public async Task<(PromptData Data, IReadOnlyList<string> TaskTitles)> ReadAsync(long evaluationId, CancellationToken ct = default)
        {
            var evaluation = await _evaluations.GetAsync(evaluationId, ct);   // refuses users who may not see it
            if (evaluation.Score.Answered == 0)
                throw new BusinessRuleException("لا توجد إجابات في هذا التقييم بعد؛ التحليل يُبنى على الإجابات.");

            var form = await _questionBank.GetFormAsync(evaluation.QuestionBankVersionId, ct);
            var scope = await _scope.GenerateAsync(evaluationId, ct) ?? throw new NotFoundException("التقييم المطلوب غير موجود.");
            var tasks = scope.Tasks.Select(t => t.Template.Title).ToList();

            var text = new StringBuilder();
            text.AppendLine("## بيانات التقييم");
            text.AppendLine($"نشاط الشركة: {evaluation.ActivityName}");
            text.AppendLine($"درجة الثقة: {evaluation.Score.Confidence:0.0}% ({Labels.Of(evaluation.Score.Grade)})");
            if (evaluation.ProfessionalJudgment is { } judgment) text.AppendLine($"الحكم المهني للمقيم: {Labels.Of(judgment)}");
            if (!string.IsNullOrWhiteSpace(evaluation.Note)) text.AppendLine($"ملاحظة المقيم: {evaluation.Note}");

            if (evaluation.Score.Breaches.Count > 0)
            {
                text.AppendLine().AppendLine("## بنود حرجة مخالفة");
                foreach (var breach in evaluation.Score.Breaches) text.AppendLine($"- [{breach.Code}] {breach.Text}");
            }

            text.AppendLine().AppendLine("## الإجابات");
            foreach (var category in form.Categories)
            {
                var answered = category.Questions
                    .Where(q => evaluation.Answers.TryGetValue(q.Code, out var values) && values.Count > 0)
                    .ToList();
                if (answered.Count == 0) continue;
                text.AppendLine($"### {category.Title}");
                foreach (var question in answered)
                    text.AppendLine($"- [{question.Code}] {question.Text} ← {string.Join("، ", evaluation.Answers[question.Code])}");
            }

            text.AppendLine().AppendLine("## المهام الموجودة في نطاق العمل");
            if (tasks.Count == 0) text.AppendLine("- لا توجد مهام بعد.");
            foreach (var task in tasks) text.AppendLine("- " + task);

            return (new PromptData(text.ToString(), $"تقييم {evaluation.CompanyName}"), tasks);
        }
    }

    /// <summary>
    /// A company's file as the model reads it: its profile, ownership structure, problems and recommendations,
    /// meetings and evaluation results. Names are left out (the company, its contact, shareholders, attendees).
    /// </summary>
    public sealed class CompanyDataset : IPromptDataset
    {
        public const string DatasetKey = "company";

        private readonly ICompanyFileService _files;

        public CompanyDataset(ICompanyFileService files)
        {
            _files = files;
        }

        public string Key => DatasetKey;
        public string Title => "ملف الشركة";
        public string Description => "نشاط الشركة وشكلها القانوني ونبذتها، هيكل الملكية (صفات ونسب دون أسماء)، المشاكل والتوصيات المسجلة، محاضر الاجتماعات (الموضوع والملخص والقرارات)، ونتائج التقييمات. لا تُرسل أسماء الشركة أو الأشخاص. يظهر في ملف الشركة.";
        public bool SupportsScopeTasks => false;

        public async Task EnsureAccessAsync(long entityId, CancellationToken ct = default) => await _files.GetAsync(entityId, ct);

        public async Task<PromptData> BuildAsync(long entityId, CancellationToken ct = default)
        {
            var file = await _files.GetAsync(entityId, ct);   // refuses users who may not open this file
            var p = file.Profile;

            var text = new StringBuilder();
            text.AppendLine("## بيانات الشركة");
            text.AppendLine($"النشاط: {file.ActivityName}");
            if (p.LegalForm.Length > 0) text.AppendLine($"الشكل القانوني: {p.LegalForm}");
            if (p.FoundedYear is { } year) text.AppendLine($"سنة التأسيس: {year}");
            if (p.Overview.Length > 0) text.AppendLine($"نبذة: {p.Overview}");

            if (file.Partners.Count > 0)
            {
                text.AppendLine().AppendLine("## هيكل الملكية");
                foreach (var partner in file.Partners)
                    text.AppendLine($"- {(partner.Position.Length > 0 ? partner.Position : "مساهم")}" +
                        $"{(partner.IsFounder ? " (مؤسس)" : "")}: {(partner.SharePercent is { } share ? share.ToString("0.##") + "%" : "بدون حصة")}");
            }

            if (file.Evaluations.Count > 0)
            {
                text.AppendLine().AppendLine("## نتائج التقييمات");
                foreach (var e in file.Evaluations.Where(e => e.Answered > 0))
                    text.AppendLine($"- {Labels.Of(e.Status)}: درجة الثقة {e.Confidence:0.0}% ({Labels.Of(e.Grade)})، بنود حرجة مخالفة: {e.BreachCount}" +
                        $"{(e.ProfessionalJudgment is { } j ? "، الحكم المهني: " + Labels.Of(j) : "")}");
            }

            if (file.Issues.Count > 0)
            {
                text.AppendLine().AppendLine("## المشاكل والتوصيات المسجلة");
                foreach (var issue in file.Issues)
                    text.AppendLine($"- [{Labels.Of(issue.Status)}] المشكلة: {issue.Problem}" +
                        $"{(issue.Recommendation.Length > 0 ? " | التوصية: " + issue.Recommendation : "")}");
            }

            if (file.Meetings.Count > 0)
            {
                text.AppendLine().AppendLine("## محاضر الاجتماعات (الأحدث أولًا)");
                foreach (var m in file.Meetings.Take(10))
                {
                    text.AppendLine($"### {Labels.Day(m.HeldAt)} — {m.Subject}");
                    text.AppendLine(m.Summary);
                    if (m.Decisions.Length > 0) text.AppendLine("القرارات: " + m.Decisions.Replace("\n", "؛ "));
                }
            }

            if (p.Overview.Length == 0 && file.Partners.Count == 0 && file.Issues.Count == 0 && file.Meetings.Count == 0
                && file.Evaluations.All(e => e.Answered == 0))
                throw new BusinessRuleException("ملف الشركة ما زال فارغًا؛ أضيفي بياناتها أو محضر اجتماع أو تقييمًا أولًا.");

            return new PromptData(text.ToString(), $"ملف {file.Name}");
        }
    }
}
