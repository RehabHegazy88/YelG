using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using YelG.DAL.Access.Data;
using YelG.Model.Ai;
using YelG.Model.Attendance;
using YelG.Model.Audit;
using YelG.Model.Auth;
using YelG.Model.Companies;
using YelG.Model.Evaluations;
using YelG.Model.QuestionBank;
using YelG.Model.Scope;

namespace YelG.DAL.Data
{
    public class YelgDbContext :
        IdentityDbContext<User, Role, long, UserClaim, UserRole, UserLogin, RoleClaim, userToken>
    {
        public YelgDbContext(DbContextOptions<YelgDbContext> options) : base(options)
        {
        }

        // Accounts
        public DbSet<Department> Departments => Set<Department>();
        public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

        // Question bank & weights
        public DbSet<QuestionBankVersion> QuestionBankVersions => Set<QuestionBankVersion>();
        public DbSet<Category> Categories => Set<Category>();
        public DbSet<Question> Questions => Set<Question>();
        public DbSet<QuestionOption> QuestionOptions => Set<QuestionOption>();
        public DbSet<QuestionScoreBand> QuestionScoreBands => Set<QuestionScoreBand>();
        public DbSet<Activity> Activities => Set<Activity>();
        public DbSet<ActivityFactor> ActivityFactors => Set<ActivityFactor>();

        // Companies & evaluations
        public DbSet<Company> Companies => Set<Company>();
        public DbSet<EvaluationRound> EvaluationRounds => Set<EvaluationRound>();
        public DbSet<Evaluation> Evaluations => Set<Evaluation>();
        public DbSet<Answer> Answers => Set<Answer>();

        // The company's file: founders and shareholders, papers, problems and recommendations, meetings
        public DbSet<CompanyPartner> CompanyPartners => Set<CompanyPartner>();
        public DbSet<CompanyDocument> CompanyDocuments => Set<CompanyDocument>();
        public DbSet<CompanyIssue> CompanyIssues => Set<CompanyIssue>();
        public DbSet<Meeting> Meetings => Set<Meeting>();
        public DbSet<MeetingAttendee> MeetingAttendees => Set<MeetingAttendee>();

        // Scope of work
        public DbSet<TaskTemplate> TaskTemplates => Set<TaskTemplate>();
        public DbSet<AnswerRule> AnswerRules => Set<AnswerRule>();
        public DbSet<ScopeItem> ScopeItems => Set<ScopeItem>();
        public DbSet<PricingSettings> PricingSettings => Set<PricingSettings>();

        // AI module: editable prompts, a log of every call, and the tasks it suggests for a scope of work
        public DbSet<PromptTemplate> PromptTemplates => Set<PromptTemplate>();
        public DbSet<PromptRun> PromptRuns => Set<PromptRun>();
        public DbSet<ScopeSuggestion> ScopeSuggestions => Set<ScopeSuggestion>();
        public DbSet<AiSettings> AiSettings => Set<AiSettings>();
        public DbSet<PromptResult> PromptResults => Set<PromptResult>();

        // Attendance: check-in / check-out from the phone, with the place of work
        public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();

        public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // Every table is mapped by an IMap class in Maps/Main (accounts and YelG alike).
            foreach (var mapping in MappingsHelper.GetMainMappings())
                mapping.Visit(builder);

            // AddedBy / ModifiedBy (MainBaseEntity) and the other links to a user must never delete
            // rows when a user is removed, and SQL Server rejects that many cascade paths anyway.
            foreach (var fk in builder.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
            {
                if (fk.PrincipalEntityType.ClrType == typeof(User) && !IsIdentityTable(fk.DeclaringEntityType.ClrType))
                    fk.DeleteBehavior = DeleteBehavior.Restrict;
            }

        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
            configurationBuilder.Properties<decimal?>().HavePrecision(18, 4);
        }

        private static bool IsIdentityTable(Type type) =>
            type == typeof(UserRole) || type == typeof(UserClaim) || type == typeof(UserLogin)
            || type == typeof(userToken) || type == typeof(RefreshToken);
    }
}
