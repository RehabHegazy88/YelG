using Microsoft.EntityFrameworkCore;
using YelG.BLL.Common;
using YelG.BLL.Services.Ai;
using YelG.BLL.Services.Companies;
using YelG.BLL.ViewModel;
using YelG.Model.Auth;
using YelG.Model.Enums;

namespace YelG.BLL.Tests.Integration
{
    [Collection(ServiceDatabaseCollection.Name)]
    public class CompanyStagesAndClientsTests
    {
        private const long ManufacturingActivityId = 2;
        private const string Password = "client-pass1";
        private static readonly byte[] Pdf = "%PDF-1.4\n%%EOF"u8.ToArray();
        private readonly ServiceDatabase _db;

        public CompanyStagesAndClientsTests(ServiceDatabase db) => _db = db;

        /// <summary>A new company evaluated by the admin and, when asked, reviewer 1.</summary>
        private async Task<long> NewCompanyAsync(string name, bool withReviewer = true)
        {
            await using var admin = _db.AsAdmin();
            return (await admin.Companies.CreateAsync(new CreateCompanyRequest(name, ManufacturingActivityId,
                withReviewer ? new[] { _db.ReviewerId } : Array.Empty<long>()))).CompanyId;
        }

        private static SaveMeetingRequest Meeting(string subject) => new(
            new DateTime(2026, 11, 10, 14, 30, 0), "مقر الشركة", subject, "ملخص الاجتماع مع العميل.", "",
            new[] { new AttendeeInput(MeetingSide.Company, "أحمد سالم", "", ""), new AttendeeInput(MeetingSide.Yelg, "مقيم أول", "", "") });

        private static async Task<long> UploadAsync(Session session, long companyId, string title, bool share)
        {
            using var pdf = new MemoryStream(Pdf);
            await session.CompanyFiles.AddDocumentAsync(companyId, new AddDocumentRequest(title, CompanyDocumentKind.Contract, null, "file.pdf", pdf.Length, share), pdf);
            return (await session.CompanyFiles.GetAsync(companyId)).Documents.Single(d => d.Title == title).Id;
        }

        // ---------------- stages, archive, and the list ----------------

        [LocalDbFact]
        public async Task Companies_move_through_stages_and_the_list_is_searched_filtered_ordered_and_paged()
        {
            var tag = "مرحلة" + Guid.NewGuid().ToString("N")[..6];
            var ids = new List<long>();
            for (var i = 1; i <= 14; i++) ids.Add(await NewCompanyAsync($"{tag} شركة {i:00}", withReviewer: i <= 3));

            await using var admin = _db.AsAdmin();
            var companies = admin.Companies;

            // a new company starts under assessment
            var all = await companies.SearchAsync(new CompanyFilter(tag, null, null, null, 1));
            Assert.Equal((14, 2, CompanyService.PageSize), (all.Total, all.PageCount, all.Items.Count));
            Assert.All(all.Items, c => Assert.Equal(CompanyStatus.UnderAssessment, c.Status));
            Assert.Equal($"{tag} شركة 01", all.Items[0].Name);                               // by name
            Assert.Equal(14, all.Counts[CompanyTabs.Assessment]);

            var second = await companies.SearchAsync(new CompanyFilter(tag, null, null, null, 2));
            Assert.Equal(new[] { $"{tag} شركة 13", $"{tag} شركة 14" }, second.Items.Select(c => c.Name));
            Assert.Equal(2, (await companies.SearchAsync(new CompanyFilter(tag, null, null, null, 99))).Page);   // past the end: the last page
            Assert.Equal($"{tag} شركة 14", (await companies.SearchAsync(new CompanyFilter(tag, null, null, CompanySorts.Newest, 1))).Items[0].Name);

            // stages: a rejection needs its reason
            await companies.SetStatusAsync(ids[0], CompanyStatus.CurrentClient, "وُقّع العقد");
            await companies.SetStatusAsync(ids[1], CompanyStatus.CurrentClient, null);
            await Assert.ThrowsAsync<BusinessRuleException>(() => companies.SetStatusAsync(ids[2], CompanyStatus.Rejected, " "));
            await companies.SetStatusAsync(ids[2], CompanyStatus.Rejected, "خارج نطاق خدماتنا");
            await companies.SetArchivedAsync(ids[3], true);

            var clients = await companies.SearchAsync(new CompanyFilter(tag, CompanyTabs.Clients, null, null, 1));
            Assert.Equal(new[] { ids[0], ids[1] }, clients.Items.Select(c => c.Id));
            Assert.Equal((13, 10, 2, 1, 1), (clients.Counts[CompanyTabs.All], clients.Counts[CompanyTabs.Assessment], clients.Counts[CompanyTabs.Clients],
                clients.Counts[CompanyTabs.Rejected], clients.Counts[CompanyTabs.Archive]));    // the archived one left the working lists
            Assert.Equal(ids[3], (await companies.SearchAsync(new CompanyFilter(tag, CompanyTabs.Archive, null, null, 1))).Items.Single().Id);
            Assert.Empty((await companies.SearchAsync(new CompanyFilter(tag, null, 999, null, 1))).Items);   // another activity

            var file = await admin.CompanyFiles.GetAsync(ids[2]);
            Assert.True(file is { Status: CompanyStatus.Rejected, StatusNote: "خارج نطاق خدماتنا", IsArchived: false } && file.StatusChangedAt is not null);

            await companies.SetArchivedAsync(ids[3], false);
            Assert.Equal(0, (await companies.SearchAsync(new CompanyFilter(tag, null, null, null, 1))).Counts[CompanyTabs.Archive]);

            // a reviewer sees only the companies they evaluate, and cannot change a stage
            await using var reviewer = _db.AsReviewer();
            var mine = await reviewer.Companies.SearchAsync(new CompanyFilter(tag, null, null, null, 1));
            Assert.Equal(new[] { ids[0], ids[1], ids[2] }, mine.Items.Select(c => c.Id));
            Assert.Equal(ids[0], (await reviewer.Companies.SearchAsync(new CompanyFilter(tag + " شركة 01", CompanyTabs.Clients, null, null, 1))).Items.Single().Id);   // "my current clients"
            await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Companies.SetStatusAsync(ids[0], CompanyStatus.Rejected, "سبب"));
            await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Companies.SetArchivedAsync(ids[0], true));
        }

        // ---------------- resetting a staff user's password ----------------

        [LocalDbFact]
        public async Task An_admin_resets_a_users_password_to_a_temporary_one_and_lifts_the_lockout()
        {
            const string temporary = "reset-pass7";
            await using (var admin = _db.AsAdmin())
            {
                // the account was locked by failed attempts
                var manager = AccountServiceTests.Users(admin.Context);
                var locked = (await manager.FindByIdAsync(_db.InactiveId.ToString()))!;
                await manager.SetLockoutEndDateAsync(locked, DateTimeOffset.UtcNow.AddHours(1));

                await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Users.ResetPasswordAsync(_db.InactiveId, ""));
                await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Users.ResetPasswordAsync(_db.InactiveId, "short"));     // the password rules apply
                await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Users.ResetPasswordAsync(_db.AdminId, temporary));     // not one's own
                await Assert.ThrowsAsync<NotFoundException>(() => admin.Users.ResetPasswordAsync(long.MaxValue, temporary));

                await admin.Users.ResetPasswordAsync(_db.InactiveId, temporary);
            }

            await using (var check = _db.AsAdmin())
            {
                var manager = AccountServiceTests.Users(check.Context);
                var user = (await manager.FindByIdAsync(_db.InactiveId.ToString()))!;
                Assert.True(await manager.CheckPasswordAsync(user, temporary));
                Assert.True(user.MustChangePassword);                      // they choose their own at the next sign-in
                Assert.False(await manager.IsLockedOutAsync(user));
                Assert.True(await check.Context.ActivityLogs.AnyAsync(l => l.Action == "PASSWORD_RESET" && l.UserId == _db.AdminId));
                Assert.False(await check.Context.ActivityLogs.AnyAsync(l => l.Details.Contains(temporary)));   // never in the log
            }

            await using var reviewer = _db.AsReviewer();
            await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Users.ResetPasswordAsync(_db.InactiveId, temporary));
        }

        // ---------------- the client's own accounts and portal ----------------

        [LocalDbFact]
        public async Task A_client_account_sees_only_its_company_only_what_is_shared_and_only_what_it_is_permitted()
        {
            var tag = Guid.NewGuid().ToString("N")[..8];
            var companyId = await NewCompanyAsync("عميل البوابة " + tag);
            var otherId = await NewCompanyAsync("شركة أخرى " + tag);

            long sharedMeeting, privateMeeting, otherMeeting, sharedDoc, privateDoc, otherDoc, fullId, readerId;
            await using (var admin = _db.AsAdmin())
            {
                sharedMeeting = await admin.CompanyFiles.SaveMeetingAsync(companyId, null, Meeting("اجتماع متاح"));
                privateMeeting = await admin.CompanyFiles.SaveMeetingAsync(companyId, null, Meeting("اجتماع داخلي"));
                otherMeeting = await admin.CompanyFiles.SaveMeetingAsync(otherId, null, Meeting("اجتماع شركة أخرى"));
                await admin.CompanyFiles.ShareMeetingAsync(sharedMeeting, true);
                await admin.CompanyFiles.ShareMeetingAsync(otherMeeting, true);
                sharedDoc = await UploadAsync(admin, companyId, "عقد متاح", share: true);
                privateDoc = await UploadAsync(admin, companyId, "ورقة عمل داخلية", share: false);
                otherDoc = await UploadAsync(admin, otherId, "عقد شركة أخرى", share: true);

                await Assert.ThrowsAsync<BusinessRuleException>(() => admin.CompanyUsers.CreateAsync(companyId,
                    new SaveCompanyUserRequest("no-perms-" + tag, "بلا صلاحيات", Password, true, false, false, false)));
                fullId = await admin.CompanyUsers.CreateAsync(companyId,
                    new SaveCompanyUserRequest("client-full-" + tag, "أحمد سالم", Password, true, true, true, true));
                readerId = await admin.CompanyUsers.CreateAsync(companyId,
                    new SaveCompanyUserRequest("client-reader-" + tag, "سارة نبيل", Password, true, true, false, false));

                var accounts = await admin.CompanyUsers.ListAsync(companyId);
                Assert.Equal(new[] { "أحمد سالم", "سارة نبيل" }, accounts.Select(a => a.DisplayName));
                Assert.All(accounts, a => Assert.True(a.MustChangePassword));               // the admin's password is temporary
                Assert.Empty(await admin.CompanyUsers.ListAsync(otherId));

                var stored = await admin.Context.Users.AsNoTracking().SingleAsync(u => u.Id == fullId);
                Assert.Equal(companyId, stored.CompanyId);
                Assert.True(await admin.Context.UserRoles.AnyAsync(r => r.UserId == fullId
                    && admin.Context.Roles.Any(x => x.Id == r.RoleId && x.Name == AppRoles.Client)));

                // client accounts are not staff: not in the users screen, not assignable as reviewers, not editable there
                Assert.DoesNotContain(await admin.Users.ListAsync(), u => u.Id == fullId || u.Id == readerId);
                var assigned = await admin.Companies.SetReviewersAsync(companyId, new[] { _db.ReviewerId, fullId });
                Assert.Equal(fullId, Assert.Single(assigned.Skipped).UserId);
                await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Users.UpdateAsync(fullId, new SaveUserRequest("x", "x", true, true, null)));
            }

            // ---- the account with every permission
            await using (var client = _db.AsClient(fullId, companyId))
            {
                var portal = await client.ClientPortal.GetAsync();
                Assert.Equal("عميل البوابة " + tag, portal.CompanyName);
                Assert.Equal(new[] { "اجتماع متاح" }, portal.Meetings.Select(m => m.Subject));           // not the internal one
                Assert.Equal(new[] { "عقد متاح" }, portal.Documents.Select(d => d.Title));

                Assert.Equal("اجتماع متاح", (await client.ClientPortal.GetMinutesAsync(sharedMeeting)).Meeting.Subject);
                await Assert.ThrowsAsync<NotFoundException>(() => client.ClientPortal.GetMinutesAsync(privateMeeting));   // not shared
                await Assert.ThrowsAsync<NotFoundException>(() => client.ClientPortal.GetMinutesAsync(otherMeeting));     // another company's
                await Assert.ThrowsAsync<NotFoundException>(() => client.ClientPortal.OpenDocumentAsync(privateDoc));
                await Assert.ThrowsAsync<NotFoundException>(() => client.ClientPortal.OpenDocumentAsync(otherDoc));
                using (var download = (await client.ClientPortal.OpenDocumentAsync(sharedDoc)).Content) Assert.Equal(Pdf.Length, download.Length);

                // an upload reaches the file marked as the client's, and a disguised file is refused as for staff
                using (var pdf = new MemoryStream(Pdf))
                    await client.ClientPortal.UploadDocumentAsync(new AddDocumentRequest("كشف حساب", CompanyDocumentKind.FinancialStatements, null, "statement.pdf", pdf.Length), pdf);
                using (var fake = new MemoryStream("<html>"u8.ToArray()))
                    await Assert.ThrowsAsync<BusinessRuleException>(() => client.ClientPortal.UploadDocumentAsync(
                        new AddDocumentRequest("مزيف", CompanyDocumentKind.Other, null, "x.pdf", fake.Length), fake));
                Assert.Equal(2, (await client.ClientPortal.GetAsync()).Documents.Count);

                // every staff service refuses a client account, whatever it asks for
                await Assert.ThrowsAsync<ForbiddenException>(() => client.CompanyFiles.GetAsync(companyId));
                await Assert.ThrowsAsync<ForbiddenException>(() => client.Companies.SearchAsync(new CompanyFilter(null, null, null, null, 1)));
                await Assert.ThrowsAsync<ForbiddenException>(() => client.Companies.CreateAsync(new CreateCompanyRequest("من عميل", ManufacturingActivityId, Array.Empty<long>())));
                await Assert.ThrowsAsync<ForbiddenException>(() => client.Evaluations.ListMineAsync());
                await Assert.ThrowsAsync<ForbiddenException>(() => client.Prompts.PanelAsync(CompanyDataset.DatasetKey, companyId));
                await Assert.ThrowsAsync<ForbiddenException>(() => client.CompanyUsers.ListAsync(companyId));
            }

            await using (var admin = _db.AsAdmin())
            {
                var uploaded = (await admin.CompanyFiles.GetAsync(companyId)).Documents.Single(d => d.Title == "كشف حساب");
                Assert.True(uploaded is { UploadedByClient: true, IsSharedWithClient: true, AddedByName: "أحمد سالم" });
            }

            // ---- the account that only reads minutes
            await using (var reader = _db.AsClient(readerId, companyId))
            {
                var portal = await reader.ClientPortal.GetAsync();
                Assert.True(portal is { CanViewMeetings: true, CanViewDocuments: false, CanUploadDocuments: false });
                Assert.Empty(portal.Documents);
                await Assert.ThrowsAsync<ForbiddenException>(() => reader.ClientPortal.OpenDocumentAsync(sharedDoc));
                using var pdf = new MemoryStream(Pdf);
                await Assert.ThrowsAsync<ForbiddenException>(() => reader.ClientPortal.UploadDocumentAsync(
                    new AddDocumentRequest("غير مسموح", CompanyDocumentKind.Other, null, "a.pdf", pdf.Length), pdf));
            }

            // ---- a cookie claiming another company, a staff account, and a deactivated account get nothing
            await using (var forged = _db.AsClient(fullId, otherId))
                await Assert.ThrowsAsync<ForbiddenException>(() => forged.ClientPortal.GetAsync());
            await using (var staff = _db.AsReviewer())
                await Assert.ThrowsAsync<ForbiddenException>(() => staff.ClientPortal.GetAsync());

            await using (var admin = _db.AsAdmin())
            {
                // hiding a document and changing permissions apply at once
                await admin.CompanyFiles.ShareDocumentAsync(sharedDoc, false);
                Assert.Equal(companyId, await admin.CompanyUsers.UpdateAsync(fullId,
                    new SaveCompanyUserRequest(null, "أحمد سالم (المدير المالي)", null, true, false, true, false)));
            }
            await using (var client = _db.AsClient(fullId, companyId))
            {
                var portal = await client.ClientPortal.GetAsync();
                Assert.Equal("أحمد سالم (المدير المالي)", portal.UserName);
                Assert.Empty(portal.Meetings);
                Assert.Equal(new[] { "كشف حساب" }, portal.Documents.Select(d => d.Title));
                await Assert.ThrowsAsync<ForbiddenException>(() => client.ClientPortal.GetMinutesAsync(sharedMeeting));
                await Assert.ThrowsAsync<NotFoundException>(() => client.ClientPortal.OpenDocumentAsync(sharedDoc));
            }

            await using (var admin = _db.AsAdmin())
                await admin.CompanyUsers.UpdateAsync(fullId, new SaveCompanyUserRequest(null, null, null, false, false, true, false));
            await using (var client = _db.AsClient(fullId, companyId))
                await Assert.ThrowsAsync<ForbiddenException>(() => client.ClientPortal.GetAsync());

            await using (var reviewer = _db.AsReviewer())
            {
                // a reviewer shares what the client sees, but only Admins manage the client's accounts
                await reviewer.CompanyFiles.ShareMeetingAsync(privateMeeting, true);
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.CompanyUsers.ListAsync(companyId));
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.CompanyUsers.CreateAsync(companyId,
                    new SaveCompanyUserRequest("by-reviewer-" + tag, "x", Password, true, true, false, false)));
            }
            await using (var outsider = _db.AsReviewer2())
                await Assert.ThrowsAsync<ForbiddenException>(() => outsider.CompanyFiles.ShareMeetingAsync(sharedMeeting, false));
        }
    }
}
