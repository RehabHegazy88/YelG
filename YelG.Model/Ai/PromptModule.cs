using YelG.Model.Auth;
using YelG.Model.Basic;
using YelG.Model.Enums;
using YelG.Model.Evaluations;

namespace YelG.Model.Ai
{
    /// <summary>
    /// A prompt of the AI module, editable by Admins: what the model is told to be (<see cref="SystemPrompt"/>)
    /// and what it is asked to do (<see cref="Instructions"/>). Each feature that uses AI runs one template by
    /// its <see cref="Key"/> and adds its own data (e.g. an evaluation's answers) after the instructions.
    /// </summary>
    public class PromptTemplate : MainBaseEntity<User>
    {
        /// <summary>Stable id used by the code ("evaluation.scope-suggestions").</summary>
        public string Key { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        /// <summary>The part of the system the prompt serves ("التقييم ونطاق العمل").</summary>
        public string Module { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;
        public string SystemPrompt { get; set; } = string.Empty;
        public string Instructions { get; set; } = string.Empty;

        /// <summary>A switched-off prompt cannot be run; its feature says so.</summary>
        public bool IsActive { get; set; } = true;

        /// <summary>The data the prompt reads (a dataset key: "evaluation", "company"); it is offered on that data's screen.</summary>
        public string Dataset { get; set; } = string.Empty;

        /// <summary>What the answer becomes: a written text kept with the record, or tasks suggested for a scope of work.</summary>
        public PromptOutputKind OutputKind { get; set; } = PromptOutputKind.Text;

        /// <summary>The model for this prompt; null uses the one chosen in the AI settings.</summary>
        public string? Model { get; set; }

        /// <summary>Shipped with the system (can be reset, not deleted). Admins add their own beside these.</summary>
        public bool IsBuiltIn { get; set; }
    }

    /// <summary>
    /// The AI module's settings (one row): the provider's API key, kept encrypted, and the default model.
    /// </summary>
    public class AiSettings : MainBaseEntity<User>
    {
        /// <summary>The API key encrypted with the system's encryption key; never shown again after it is saved.</summary>
        public string? ApiKeyCipher { get; set; }

        /// <summary>The key's last four characters, to recognise which key is stored.</summary>
        public string KeyHint { get; set; } = string.Empty;

        public string Model { get; set; } = string.Empty;
        public int MaxTokens { get; set; } = 16000;
    }

    /// <summary>What a text prompt wrote about a record (an evaluation, a company). Kept, so the history stays.</summary>
    public class PromptResult : MainBaseEntity<User>
    {
        public string TemplateKey { get; set; } = string.Empty;

        /// <summary>The prompt's title when it ran (the prompt may be renamed or deleted later).</summary>
        public string PromptTitle { get; set; } = string.Empty;

        public string Dataset { get; set; } = string.Empty;
        public long EntityId { get; set; }
        public string Text { get; set; } = string.Empty;

        public long? PromptRunId { get; set; }
        public PromptRun? PromptRun { get; set; }
    }

    /// <summary>One call to the model: who asked, for what, how much it used and how it ended. Never the data sent.</summary>
    public class PromptRun : BaseEntity<long>
    {
        public string TemplateKey { get; set; } = string.Empty;

        /// <summary>What the run was about ("Evaluation") and its id.</summary>
        public string EntityType { get; set; } = string.Empty;
        public long EntityId { get; set; }

        public long UserId { get; set; }
        public User User { get; set; } = null!;

        public string Model { get; set; } = string.Empty;
        public PromptRunStatus Status { get; set; }
        public long InputTokens { get; set; }
        public long OutputTokens { get; set; }
        public int DurationMs { get; set; }
        public DateTimeOffset StartedAt { get; set; }

        /// <summary>A short reason when the run failed or was declined.</summary>
        public string? Error { get; set; }
    }

    /// <summary>
    /// A task the AI module recommends adding to an evaluation's scope of work. It never replaces or removes
    /// the tasks generated from the answers: it waits as a suggestion until an Admin accepts or dismisses it.
    /// </summary>
    public class ScopeSuggestion : MainBaseEntity<User>
    {
        public long EvaluationId { get; set; }
        public Evaluation Evaluation { get; set; } = null!;

        public long? PromptRunId { get; set; }
        public PromptRun? PromptRun { get; set; }

        public string Title { get; set; } = string.Empty;

        /// <summary>Why the task is recommended, pointing at the answers behind it.</summary>
        public string Rationale { get; set; } = string.Empty;

        public string ServiceLine { get; set; } = string.Empty;
        public TaskFrequency Frequency { get; set; } = TaskFrequency.AsNeeded;
        public TaskPriority Priority { get; set; } = TaskPriority.Medium;
        public TaskOwner Owner { get; set; } = TaskOwner.YelgTeam;

        public ScopeSuggestionStatus Status { get; set; } = ScopeSuggestionStatus.Suggested;
        public long? DecidedById { get; set; }
        public User? DecidedBy { get; set; }
        public DateTimeOffset? DecidedAt { get; set; }
    }
}
