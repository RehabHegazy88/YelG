using Microsoft.EntityFrameworkCore;
using YelG.BLL.Repository;
using YelG.BLL.Repository.Ai;
using YelG.BLL.Repository.Audit;
using YelG.BLL.Repository.Companies;
using YelG.BLL.Repository.Evaluations;
using YelG.BLL.Repository.QuestionBank;
using YelG.BLL.Repository.Scope;
using YelG.BLL.Repository.Users;
using YelG.BLL.Services.Ai;
using YelG.BLL.Services.Audit;
using YelG.BLL.Services.Companies;
using YelG.BLL.Services.Evaluations;
using YelG.BLL.Services.Exports;
using YelG.BLL.Services.QuestionBank;
using YelG.BLL.Services.Scope;
using YelG.DAL.Abstractions;
using YelG.DAL.Data;
using YelG.DAL.Interceptors;
using YelG.DAL.Seeding;
using YelG.Model.Auth;
using YelG.Model.Scope;

namespace YelG.BLL.Tests.Integration
{
    /// <summary>Runs on Windows with LocalDB; set YELG_SKIP_LOCALDB to skip.</summary>
    public sealed class LocalDbFactAttribute : FactAttribute
    {
        public LocalDbFactAttribute()
        {
            if (!OperatingSystem.IsWindows() || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("YELG_SKIP_LOCALDB")))
                Skip = "Needs SQL Server LocalDB.";
        }
    }

    [CollectionDefinition(Name)]
    public sealed class ServiceDatabaseCollection : ICollectionFixture<ServiceDatabase>
    {
        public const string Name = "Service database";
    }

    /// <summary>
    /// A throw-away database (YelgLens_ServiceTests on LocalDB) migrated and seeded once for all
    /// service tests, then dropped. Never points at the shared server.
    /// </summary>
    public sealed class ServiceDatabase : IAsyncLifetime
    {
        private const string ConnectionString =
            @"Server=(localdb)\MSSQLLocalDB;Database=YelgLens_ServiceTests;Trusted_Connection=True;TrustServerCertificate=True";

        // Assigned by the database when the fixture creates the accounts.
        public long AdminId { get; private set; }
        public long ReviewerId { get; private set; }
        public long Reviewer2Id { get; private set; }
        public long InactiveId { get; private set; }

        public async Task InitializeAsync()
        {
            if (!OperatingSystem.IsWindows() || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("YELG_SKIP_LOCALDB"))) return;

            await using var context = NewContext(new TestUser(null, false));
            await context.Database.EnsureDeletedAsync();
            await context.Database.MigrateAsync();

            context.QuestionBankVersions.Add(SeedData.LoadQuestionBank());
            var (templates, rules) = SeedData.LoadTaskLibrary();
            templates.Add(new TaskTemplate
            {
                Code = "T-TEST", Title = "مهمة اختبار", DefaultIncluded = true,
                RoleHours = new RoleHours { TeamLead = 2 }
            });
            context.TaskTemplates.AddRange(templates);
            context.AnswerRules.AddRange(rules);
            context.PricingSettings.Add(new PricingSettings());

            User admin = User("admin", "مدير النظام", true), reviewer = User("reviewer", "مقيم أول", true),
                 reviewer2 = User("reviewer2", "مقيم ثان", true), inactive = User("inactive", "حساب موقوف", false);
            context.Users.AddRange(admin, reviewer, reviewer2, inactive);
            // client accounts are put in this role when an Admin creates them
            context.Roles.Add(new Role { Name = AppRoles.Client, NormalizedName = AppRoles.Client.ToUpperInvariant(), Type = AppRoles.TypeOf(AppRoles.Client) });
            await context.SaveChangesAsync();
            (AdminId, ReviewerId, Reviewer2Id, InactiveId) = (admin.Id, reviewer.Id, reviewer2.Id, inactive.Id);
        }

        public async Task DisposeAsync()
        {
            if (!OperatingSystem.IsWindows() || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("YELG_SKIP_LOCALDB"))) return;
            await using var context = NewContext(new TestUser(null, false));
            await context.Database.EnsureDeletedAsync();
        }

        /// <summary>Stand-ins for the web project's document folder and mail server.</summary>
        public MemoryFileStore Files { get; } = new();
        public RecordingMailer Mailer { get; } = new();

        /// <summary>Stands in for Claude: answers with whatever the test set, and keeps what it was sent.</summary>
        public ScriptedAiClient Ai { get; } = new();

        /// <summary>The system's encryption (a random key for this run) and the configuration's AI defaults (none).</summary>
        public YelG.DAL.Access.Helpers.IEncryptionService Encryption { get; } =
            new YelG.DAL.Access.Helpers.EncryptionService(new YelG.DAL.Access.Helpers.EncryptionOptions { Key = YelG.DAL.Access.Helpers.EncryptionService.GenerateKey() });
        public AiConfigDefaults AiConfig { get; } = new();

        public Session AsAdmin() => new(this, new TestUser(AdminId, true));

        public Session AsReviewer() => new(this, new TestUser(ReviewerId, false));

        public Session AsReviewer2() => new(this, new TestUser(Reviewer2Id, false));

        /// <summary>A client account of a company (the client portal's user).</summary>
        public Session AsClient(long userId, long companyId) => new(this, new TestUser(userId, false, companyId));

        internal YelgDbContext NewContext(ICurrentUser user) =>
            new(new DbContextOptionsBuilder<YelgDbContext>()
                .UseSqlServer(ConnectionString)
                .AddInterceptors(new AuditableEntityInterceptor(user, TimeProvider.System))
                .Options);

        private static User User(string userName, string displayName, bool active) => new()
        {
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            DisplayName = displayName,
            IsActive = active,
            SecurityStamp = Guid.NewGuid().ToString()
        };
    }

    public sealed class MemoryFileStore : ICompanyFileStore
    {
        public Dictionary<string, byte[]> Saved { get; } = new();

        public async Task<string> SaveAsync(Stream content, string extension, CancellationToken ct = default)
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, ct);
            var name = Guid.NewGuid().ToString("N") + extension;
            lock (Saved) Saved[name] = copy.ToArray();
            return name;
        }

        public Stream? OpenRead(string storedName)
        {
            lock (Saved) return Saved.TryGetValue(storedName, out var bytes) ? new MemoryStream(bytes) : null;
        }

        public void Delete(string storedName)
        {
            lock (Saved) Saved.Remove(storedName);
        }
    }

    public sealed class ScriptedAiClient : IAiClient
    {
        /// <summary>Given the request, the answer to return (or an exception to throw).</summary>
        public Func<AiCallRequest, AiCallResult> Answer { get; set; } = _ => new AiCallResult("{\"suggestions\":[]}", false, "test-model", 10, 5);

        public List<AiCallRequest> Requests { get; } = new();

        /// <summary>The keys and models VerifyAsync was asked about; a key starting with "bad" is refused.</summary>
        public List<(string ApiKey, string Model)> Verified { get; } = new();

        public Task<AiCallResult> CompleteAsync(AiCallRequest request, CancellationToken ct = default)
        {
            lock (Requests) Requests.Add(request);
            return Task.FromResult(Answer(request));
        }

        public Task VerifyAsync(string apiKey, string model, CancellationToken ct = default)
        {
            lock (Verified) Verified.Add((apiKey, model));
            if (apiKey.StartsWith("bad", StringComparison.Ordinal)) throw new YelG.BLL.Common.BusinessRuleException("مفتاح الخدمة غير صحيح.");
            return Task.CompletedTask;
        }
    }

    public sealed class RecordingMailer : IMinutesMailer
    {
        public bool IsConfigured { get; set; } = true;
        public List<YelG.BLL.ViewModel.MinutesEmail> Sent { get; } = new();

        public Task SendAsync(YelG.BLL.ViewModel.MinutesEmail email, CancellationToken ct = default)
        {
            lock (Sent) Sent.Add(email);
            return Task.CompletedTask;
        }
    }

    public sealed record TestUser(long? UserId, bool IsAdmin, long? CompanyId = null) : ICurrentUser
    {
        public string? UserName => UserId?.ToString();
        public bool IsClient => CompanyId is not null;
    }

    /// <summary>One request: its own DbContext and services, acting as one user.</summary>
    public sealed class Session : IAsyncDisposable
    {
        public Session(ServiceDatabase database, TestUser user)
        {
            Context = database.NewContext(user);
            _user = user;
            var clock = TimeProvider.System;
            var unitOfWork = new UnitOfWork(Context);
            var evaluations = new EvaluationRepository(Context);
            var companies = new CompanyRepository(Context);
            var questionBank = new QuestionBankRepository(Context);
            var log = new ActivityLogRepository(Context, user, clock);

            Companies = new CompanyService(companies, evaluations, questionBank, new UserRepository(Context), log, unitOfWork, user, clock);
            Evaluations = new EvaluationService(evaluations, companies, questionBank, log, unitOfWork, user, clock);
            Scope = new ScopeService(evaluations, questionBank, new ScopeRepository(Context), log, unitOfWork, user);
            QuestionBank = new QuestionBankAdminService(questionBank, log, unitOfWork, user, clock);
            TaskLibrary = new TaskLibraryAdminService(new ScopeRepository(Context), questionBank, log, unitOfWork, user, clock);
            Attendance = AttendanceAt(clock);
            Exports = new ExcelExportService(evaluations, questionBank, new ScopeRepository(Context), log, new UserRepository(Context), Attendance, unitOfWork, user, clock);
            ActivityLog = new ActivityLogService(log, new UserRepository(Context), user, clock);
            CompanyFiles = new CompanyFileService(new CompanyFileRepository(Context), Evaluations, database.Files, database.Mailer, log, unitOfWork, user, clock);

            var userRepository = new UserRepository(Context);
            Insights = new EvaluationInsightsService(evaluations, questionBank, userRepository, user);
            Users = new YelG.BLL.Services.Users.UserAdminService(AccountServiceTests.Users(Context), userRepository, log, unitOfWork, user, clock);
            CompanyUsers = new CompanyUserService(AccountServiceTests.Users(Context), userRepository, companies, log, unitOfWork, user);
            ClientPortal = new ClientPortalService(new CompanyFileRepository(Context), userRepository, database.Files, log, unitOfWork, user);

            var prompts = new PromptRepository(Context);
            var evaluationData = new EvaluationDataset(Evaluations, new QuestionBankService(questionBank), Scope);
            AiSettings = new AiSettingsService(prompts, database.Ai, database.Encryption, database.AiConfig, log, unitOfWork, user);
            Prompts = new PromptService(prompts, database.Ai, AiSettings, new IPromptDataset[] { evaluationData, new CompanyDataset(CompanyFiles) },
                log, unitOfWork, user, clock);
            Advisor = new ScopeAdvisorService(Prompts, prompts, Evaluations, evaluationData, log, unitOfWork, user, clock);
        }

        private readonly TestUser _user;

        public YelG.BLL.Services.Attendance.IAttendanceService Attendance { get; }

        /// <summary>The attendance service of this request with its own clock, to act at a chosen moment.</summary>
        public YelG.BLL.Services.Attendance.IAttendanceService AttendanceAt(TimeProvider clock) =>
            new YelG.BLL.Services.Attendance.AttendanceService(new YelG.BLL.Repository.Attendance.AttendanceRepository(Context),
                new ActivityLogRepository(Context, _user, clock), new UnitOfWork(Context), _user, clock);

        public ICompanyFileService CompanyFiles { get; }
        public IEvaluationInsightsService Insights { get; }
        public YelG.BLL.Services.Users.IUserAdminService Users { get; }
        public ICompanyUserService CompanyUsers { get; }
        public IClientPortalService ClientPortal { get; }
        public IAiSettingsService AiSettings { get; }
        public IPromptService Prompts { get; }
        public IScopeAdvisorService Advisor { get; }

        public ITaskLibraryAdminService TaskLibrary { get; }

        public IExcelExportService Exports { get; }

        public IActivityLogService ActivityLog { get; }

        public IQuestionBankAdminService QuestionBank { get; }

        public YelgDbContext Context { get; }
        public ICompanyService Companies { get; }
        public IEvaluationService Evaluations { get; }
        public IScopeService Scope { get; }

        /// <summary>The company an evaluation belongs to (the scope of work is the company's).</summary>
        public Task<long> CompanyOfAsync(long evaluationId) =>
            Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
                Context.Evaluations.Where(e => e.Id == evaluationId).Select(e => e.CompanyId));

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }
}
