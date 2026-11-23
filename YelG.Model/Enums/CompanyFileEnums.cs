namespace YelG.Model.Enums
{
    /// <summary>What a document in a company's file is (the order is the order of the list on the screen).</summary>
    public enum CompanyDocumentKind
    {
        CommercialRegister = 0,
        TaxCard = 1,
        ArticlesOfAssociation = 2,
        FinancialStatements = 3,
        Contract = 4,
        Other = 9
    }

    /// <summary>Where a company stands with YelG. A new company starts under assessment.</summary>
    public enum CompanyStatus
    {
        UnderAssessment = 0,
        CurrentClient = 1,
        Rejected = 2
    }

    public enum CompanyIssueStatus
    {
        Open = 0,
        InProgress = 1,
        Resolved = 2
    }

    /// <summary>Which side of the table a meeting attendee sat on.</summary>
    public enum MeetingSide
    {
        Company = 0,
        Yelg = 1
    }
}

namespace YelG.Model.Enums
{
    public enum PromptRunStatus
    {
        Succeeded = 0,
        Failed = 1,

        /// <summary>The model declined the request.</summary>
        Refused = 2
    }

    public enum PromptOutputKind
    {
        /// <summary>A written analysis or note.</summary>
        Text = 0,

        /// <summary>Tasks suggested for an evaluation's scope of work.</summary>
        ScopeTasks = 1
    }

    public enum ScopeSuggestionStatus
    {
        Suggested = 0,
        Accepted = 1,
        Dismissed = 2
    }
}
