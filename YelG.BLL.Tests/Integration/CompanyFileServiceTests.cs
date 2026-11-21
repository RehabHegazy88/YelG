using Microsoft.EntityFrameworkCore;
using YelG.BLL.Common;
using YelG.BLL.Services.Companies;
using YelG.BLL.ViewModel;
using YelG.Model.Enums;

namespace YelG.BLL.Tests.Integration
{
    public class CompanyFileTypeTests
    {
        [Theory]
        [InlineData("%PDF-1.7", "contract.pdf", ".pdf")]
        [InlineData("%PDF-1.7", "contract.docx", ".pdf")]               // the content decides, not the name
        [InlineData("PK\u0003\u0004rest", "statements.xlsx", ".xlsx")]
        [InlineData("PK\u0003\u0004rest", "archive.zip", null)]          // a zip that is not an Office file
        [InlineData("<html><script>", "register.pdf", null)]            // a page renamed to .pdf
        [InlineData("MZ\u0090\u0000program", "register.doc", null)]     // a program renamed to .doc
        public void Documents_are_recognised_by_their_content(string head, string name, string? extension) =>
            Assert.Equal(extension, CompanyFileType.Detect(System.Text.Encoding.Latin1.GetBytes(head), name)?.Extension);
    }

    [Collection(ServiceDatabaseCollection.Name)]
    public class CompanyFileServiceTests
    {
        private const long ManufacturingActivityId = 2;
        private static readonly byte[] Pdf = "%PDF-1.4\n%%EOF"u8.ToArray();
        private readonly ServiceDatabase _db;

        public CompanyFileServiceTests(ServiceDatabase db) => _db = db;

        /// <summary>A new company evaluated by the admin and reviewer 1 (not reviewer 2).</summary>
        private async Task<long> NewCompanyAsync()
        {
            await using var admin = _db.AsAdmin();
            var name = "شركة ملف " + Guid.NewGuid().ToString("N")[..8];
            return (await admin.Companies.CreateAsync(new CreateCompanyRequest(name, ManufacturingActivityId, new[] { _db.ReviewerId }))).CompanyId;
        }

        private static SaveMeetingRequest MeetingRequest(string subject = "مراجعة الإقفال الشهري", params AttendeeInput[] attendees) => new(
            new DateTime(2026, 11, 10, 14, 30, 0), "مقر الشركة", subject, "ناقشنا تأخر الإقفال الشهري وأسبابه.", "تسليم ميزان المراجعة يوم 5\nتعيين مسؤول للتسويات",
            attendees.Length > 0 ? attendees : new[]
            {
                new AttendeeInput(MeetingSide.Company, "أحمد سالم", "المدير المالي", "ahmed@client.example"),
                new AttendeeInput(MeetingSide.Yelg, "مقيم أول", "", ""),
                new AttendeeInput(MeetingSide.Company, "  ", null, null)   // an empty row of the form
            });

        [LocalDbFact]
        public async Task The_file_is_open_to_admins_and_the_companys_reviewers_only()
        {
            var companyId = await NewCompanyAsync();

            await using (var reviewer = _db.AsReviewer())
            {
                await reviewer.CompanyFiles.UpdateProfileAsync(companyId, new SaveProfileRequest(
                    " شركة مساهمة ", "12345", "999-888", 2015, "القاهرة", "https://client.example", "أحمد سالم", "+20 100 000 0000", "ahmed@client.example", "تصنيع عبوات."), default);
                var file = await reviewer.CompanyFiles.GetAsync(companyId);
                Assert.Equal("شركة مساهمة", file.Profile.LegalForm);
                Assert.Equal(2015, file.Profile.FoundedYear);
                Assert.True(file.CanEdit);
                Assert.False(file.CanDelete);
                Assert.Equal(_db.ReviewerId, Assert.Single(file.Evaluations).ReviewerId);   // a reviewer sees only their own evaluation

                await Assert.ThrowsAsync<BusinessRuleException>(() => reviewer.CompanyFiles.UpdateProfileAsync(companyId,
                    new SaveProfileRequest(null, null, null, 1500, null, null, null, null, null, null)));
                await Assert.ThrowsAsync<BusinessRuleException>(() => reviewer.CompanyFiles.UpdateProfileAsync(companyId,
                    new SaveProfileRequest(null, null, null, null, null, "javascript:alert(1)", null, null, null, null)));
            }

            await using (var outsider = _db.AsReviewer2())
            {
                await Assert.ThrowsAsync<ForbiddenException>(() => outsider.CompanyFiles.GetAsync(companyId));
                await Assert.ThrowsAsync<ForbiddenException>(() => outsider.CompanyFiles.SaveMeetingAsync(companyId, null, MeetingRequest()));
            }

            await using var admin = _db.AsAdmin();
            var all = await admin.CompanyFiles.GetAsync(companyId);
            Assert.True(all.CanDelete);
            Assert.Equal(2, all.Evaluations.Count);
            await Assert.ThrowsAsync<NotFoundException>(() => admin.CompanyFiles.GetAsync(long.MaxValue));
        }

        [LocalDbFact]
        public async Task Shares_of_founders_and_shareholders_never_pass_100_percent()
        {
            var companyId = await NewCompanyAsync();
            await using var admin = _db.AsAdmin();
            var files = admin.CompanyFiles;

            await files.SavePartnerAsync(companyId, null, new SavePartnerRequest("منى فؤاد", "رئيس مجلس الإدارة", true, 60m, null));
            await files.SavePartnerAsync(companyId, null, new SavePartnerRequest("شركة القابضة", "", false, 40m, "مساهم مؤسسي"));
            await files.SavePartnerAsync(companyId, null, new SavePartnerRequest("كريم عادل", "مؤسس مشارك", true, null, null));   // a founder without shares

            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SavePartnerAsync(companyId, null, new SavePartnerRequest("مساهم زائد", "", false, 0.5m, null)));
            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SavePartnerAsync(companyId, null, new SavePartnerRequest("بلا صفة", "", false, null, null)));

            var file = await files.GetAsync(companyId);
            Assert.Equal(100m, file.SharesTotal);
            Assert.Equal(new[] { "منى فؤاد", "شركة القابضة", "كريم عادل" }, file.Partners.Select(p => p.Name));   // largest share first

            // editing a partner counts only the others' shares
            var mona = file.Partners[0];
            await files.SavePartnerAsync(companyId, mona.Id, new SavePartnerRequest(mona.Name, mona.Position, true, 55m, null));
            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SavePartnerAsync(companyId, mona.Id, new SavePartnerRequest(mona.Name, mona.Position, true, 61m, null)));

            await using (var reviewer = _db.AsReviewer())
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.CompanyFiles.DeletePartnerAsync(mona.Id));

            Assert.Equal(companyId, await files.DeletePartnerAsync(mona.Id));
            Assert.Equal(40m, (await files.GetAsync(companyId)).SharesTotal);
            Assert.True(await admin.Context.CompanyPartners.IgnoreQueryFilters().AnyAsync(p => p.Id == mona.Id && p.Deleted));   // soft delete
        }

        [LocalDbFact]
        public async Task Documents_are_checked_stored_privately_and_downloaded_only_by_those_with_access()
        {
            var companyId = await NewCompanyAsync();
            long documentId;

            await using (var reviewer = _db.AsReviewer())
            {
                var files = reviewer.CompanyFiles;
                using var page = new MemoryStream("<html>not a pdf</html>"u8.ToArray());
                await Assert.ThrowsAsync<BusinessRuleException>(() => files.AddDocumentAsync(companyId,
                    new AddDocumentRequest("السجل", CompanyDocumentKind.CommercialRegister, null, "register.pdf", page.Length), page));
                using var empty = new MemoryStream();
                await Assert.ThrowsAsync<BusinessRuleException>(() => files.AddDocumentAsync(companyId,
                    new AddDocumentRequest("فارغ", CompanyDocumentKind.Other, null, "a.pdf", 0), empty));

                using var pdf = new MemoryStream(Pdf);
                await files.AddDocumentAsync(companyId,
                    new AddDocumentRequest("", CompanyDocumentKind.CommercialRegister, "نسخة 2026", @"C:\scans\السجل التجاري.PDF", pdf.Length), pdf);

                var document = Assert.Single((await files.GetAsync(companyId)).Documents);
                documentId = document.Id;
                Assert.Equal("السجل التجاري", document.Title);            // taken from the file name
                Assert.Equal("السجل التجاري.pdf", document.FileName);      // no folders, the real extension
                Assert.Equal("مقيم أول", document.AddedByName);

                var download = await files.OpenDocumentAsync(documentId);
                using var copy = new MemoryStream();
                await download.Content.CopyToAsync(copy);
                Assert.Equal(Pdf, copy.ToArray());
                Assert.Equal("application/pdf", download.ContentType);

                await Assert.ThrowsAsync<ForbiddenException>(() => files.DeleteDocumentAsync(documentId));
            }

            await using (var outsider = _db.AsReviewer2())
                await Assert.ThrowsAsync<ForbiddenException>(() => outsider.CompanyFiles.OpenDocumentAsync(documentId));

            await using var admin = _db.AsAdmin();
            await admin.CompanyFiles.DeleteDocumentAsync(documentId);
            Assert.Empty((await admin.CompanyFiles.GetAsync(companyId)).Documents);
            await Assert.ThrowsAsync<NotFoundException>(() => admin.CompanyFiles.OpenDocumentAsync(documentId));
        }

        [LocalDbFact]
        public async Task Problems_and_recommendations_are_kept_with_their_status()
        {
            var companyId = await NewCompanyAsync();
            var otherCompanyId = await NewCompanyAsync();
            await using var admin = _db.AsAdmin();
            var files = admin.CompanyFiles;

            await files.SaveIssueAsync(companyId, null, new SaveIssueRequest("لا توجد تسويات بنكية شهرية.", "", CompanyIssueStatus.Open));
            var issue = Assert.Single((await files.GetAsync(companyId)).Issues);

            await files.SaveIssueAsync(companyId, issue.Id, new SaveIssueRequest(issue.Problem, "إعداد تسوية شهرية يراجعها المدير المالي.", CompanyIssueStatus.Resolved));
            var saved = Assert.Single((await files.GetAsync(companyId)).Issues);
            Assert.Equal(CompanyIssueStatus.Resolved, saved.Status);
            Assert.StartsWith("إعداد تسوية", saved.Recommendation);

            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SaveIssueAsync(companyId, null, new SaveIssueRequest(" ", "توصية", CompanyIssueStatus.Open)));
            // an issue cannot be moved into another company's file by posting its id there
            await Assert.ThrowsAsync<NotFoundException>(() => files.SaveIssueAsync(otherCompanyId, issue.Id, new SaveIssueRequest("نص آخر", "", CompanyIssueStatus.Open)));

            await files.DeleteIssueAsync(issue.Id);
            Assert.Empty((await files.GetAsync(companyId)).Issues);
        }

        [LocalDbFact]
        public async Task A_meeting_needs_both_sides_and_keeps_its_number()
        {
            var companyId = await NewCompanyAsync();
            await using var admin = _db.AsAdmin();
            var files = admin.CompanyFiles;

            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SaveMeetingAsync(companyId, null,
                MeetingRequest(attendees: new AttendeeInput(MeetingSide.Yelg, "مقيم أول", "", ""))));
            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SaveMeetingAsync(companyId, null,
                MeetingRequest(attendees: new[] { new AttendeeInput(MeetingSide.Company, "أحمد", "", "not-an-email"), new AttendeeInput(MeetingSide.Yelg, "مقيم", "", "") })));
            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SaveMeetingAsync(companyId, null,
                MeetingRequest() with { HeldAtCairo = DateTime.UtcNow.AddDays(30) }));

            var first = await files.SaveMeetingAsync(companyId, null, MeetingRequest());
            var second = await files.SaveMeetingAsync(companyId, null, MeetingRequest("متابعة"));

            var minutes = await files.GetMinutesAsync(first);
            Assert.Equal(1, minutes.Meeting.Number);
            Assert.Equal(2, minutes.Meeting.Attendees.Count);                             // the empty row was dropped
            Assert.Equal("2026-11-10 14:30", Labels.Date(minutes.Meeting.HeldAt));     // the Cairo time that was entered

            // editing replaces the attendees and keeps the number
            await files.SaveMeetingAsync(companyId, first, MeetingRequest("مراجعة الإقفال (معدل)",
                new AttendeeInput(MeetingSide.Company, "سارة نبيل", "محاسب", ""), new AttendeeInput(MeetingSide.Yelg, "مدير النظام", "", "")));
            minutes = await files.GetMinutesAsync(first);
            Assert.Equal(1, minutes.Meeting.Number);
            Assert.Equal(new[] { "سارة نبيل", "مدير النظام" }, minutes.Meeting.Attendees.Select(a => a.Name));
            Assert.Equal(2, await admin.Context.MeetingAttendees.CountAsync(a => a.MeetingId == first));

            // a deleted meeting's number is not given to the next one
            await files.DeleteMeetingAsync(second);
            var third = await files.SaveMeetingAsync(companyId, null, MeetingRequest("اجتماع ثالث"));
            Assert.Equal(3, (await files.GetMinutesAsync(third)).Meeting.Number);
            Assert.Equal(new[] { 3, 1 }, (await files.GetAsync(companyId)).Meetings.Select(m => m.Number).OrderByDescending(n => n));
        }

        [LocalDbFact]
        public async Task Minutes_are_emailed_to_the_chosen_addresses_and_the_meeting_remembers_it()
        {
            var companyId = await NewCompanyAsync();
            await using var reviewer = _db.AsReviewer();
            var files = reviewer.CompanyFiles;
            var meetingId = await files.SaveMeetingAsync(companyId, null, MeetingRequest("اجتماع <b>البريد</b> " + Guid.NewGuid().ToString("N")[..6]));

            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SendMinutesAsync(meetingId, Array.Empty<string>()));
            await Assert.ThrowsAsync<BusinessRuleException>(() => files.SendMinutesAsync(meetingId, new[] { "ahmed@client.example", "wrong address" }));

            await files.SendMinutesAsync(meetingId, new[] { "ahmed@client.example", "Ahmed@client.example; cfo@client.example" });

            var minutes = await files.GetMinutesAsync(meetingId);
            MinutesEmail email;
            lock (_db.Mailer.Sent) email = _db.Mailer.Sent.Single(e => e.Subject.Contains($"رقم {minutes.Meeting.Number}") && e.HtmlBody.Contains(minutes.Meeting.Subject[^6..]));
            Assert.Equal(new[] { "ahmed@client.example", "cfo@client.example" }, email.To);     // duplicates removed
            Assert.Contains("اجتماع &lt;b&gt;البريد&lt;/b&gt;", email.HtmlBody);                    // typed text is encoded
            Assert.Contains("أحمد سالم — المدير المالي", email.HtmlBody);
            Assert.Contains("تسليم ميزان المراجعة يوم 5<br>تعيين مسؤول للتسويات", email.HtmlBody);
            Assert.Contains("ملخص الاجتماع:", email.TextBody);
            Assert.NotNull(minutes.Meeting.SentAt);
            Assert.Equal("ahmed@client.example; cfo@client.example", minutes.Meeting.SentTo);
            Assert.True(await reviewer.Context.ActivityLogs.AnyAsync(l => l.Action == "MEETING_MINUTES_SENT" && l.UserId == _db.ReviewerId));
        }
    }
}
