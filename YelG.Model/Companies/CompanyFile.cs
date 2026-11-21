using YelG.Model.Auth;
using YelG.Model.Basic;
using YelG.Model.Enums;
using YelG.Model.Evaluations;

namespace YelG.Model.Companies
{
    /// <summary>
    /// A founder or shareholder of a company (one row can be both). The shares of a company's partners
    /// never add up to more than 100%.
    /// </summary>
    public class CompanyPartner : MainBaseEntity<User>
    {
        public long CompanyId { get; set; }
        public Company Company { get; set; } = null!;

        public string Name { get; set; } = string.Empty;

        /// <summary>Role in the company ("الرئيس التنفيذي", "شريك غير متفرغ").</summary>
        public string Position { get; set; } = string.Empty;

        public bool IsFounder { get; set; }

        /// <summary>Ownership in percent; null for a founder who holds no shares.</summary>
        public decimal? SharePercent { get; set; }
    }

    /// <summary>
    /// An important paper of the company (commercial register, tax card, contracts…). The file itself is
    /// kept outside the database, in a private folder, under <see cref="StoredName"/>.
    /// </summary>
    public class CompanyDocument : MainBaseEntity<User>
    {
        public long CompanyId { get; set; }
        public Company Company { get; set; } = null!;

        public string Title { get; set; } = string.Empty;
        public CompanyDocumentKind Kind { get; set; } = CompanyDocumentKind.Other;

        /// <summary>The name the file was uploaded with (shown, and used when it is downloaded).</summary>
        public string FileName { get; set; } = string.Empty;

        /// <summary>The generated name of the file in the store.</summary>
        public string StoredName { get; set; } = string.Empty;

        public string ContentType { get; set; } = string.Empty;
        public long SizeBytes { get; set; }

        /// <summary>The company's own users (the client portal) may see and download it.</summary>
        public bool IsSharedWithClient { get; set; }

        /// <summary>Uploaded from the client portal by one of the company's users.</summary>
        public bool UploadedByClient { get; set; }
    }

    /// <summary>A problem found at the company and what YELG recommends about it.</summary>
    public class CompanyIssue : MainBaseEntity<User>
    {
        public long CompanyId { get; set; }
        public Company Company { get; set; } = null!;

        public string Problem { get; set; } = string.Empty;
        public string Recommendation { get; set; } = string.Empty;
        public CompanyIssueStatus Status { get; set; } = CompanyIssueStatus.Open;
    }

    /// <summary>
    /// A meeting with the company and its minutes: when and where, who attended from each side, what was
    /// discussed and what was agreed. <see cref="Number"/> counts the company's meetings from 1.
    /// </summary>
    public class Meeting : MainBaseEntity<User>
    {
        public long CompanyId { get; set; }
        public Company Company { get; set; } = null!;

        public int Number { get; set; }
        public DateTimeOffset HeldAt { get; set; }

        /// <summary>The place or the channel ("مقر الشركة", "Microsoft Teams").</summary>
        public string Place { get; set; } = string.Empty;

        public string Subject { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;

        /// <summary>Decisions and next steps, one per line.</summary>
        public string Decisions { get; set; } = string.Empty;

        /// <summary>When the minutes were last emailed, and to whom (addresses separated by "; ").</summary>
        public DateTimeOffset? SentAt { get; set; }
        public string? SentTo { get; set; }

        /// <summary>The company's own users (the client portal) may read these minutes.</summary>
        public bool IsSharedWithClient { get; set; }

        public ICollection<MeetingAttendee> Attendees { get; set; } = new List<MeetingAttendee>();
    }

    public class MeetingAttendee : BaseEntity<long>
    {
        public long MeetingId { get; set; }
        public Meeting Meeting { get; set; } = null!;

        public MeetingSide Side { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;

        /// <summary>Optional; offered as a recipient when the minutes are emailed.</summary>
        public string Email { get; set; } = string.Empty;

        public int SortOrder { get; set; }
    }
}
