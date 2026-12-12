using Microsoft.EntityFrameworkCore;
using YelG.DAL.Access.Maps.Common;
using YelG.DAL.Data;
using YelG.Model.Companies;

namespace YelG.DAL.Access.Maps.Main
{
    public class CompanyPartnerMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<CompanyPartner>(b =>
            {
                b.ToTable("CompanyPartners");
                b.HasQueryFilter(x => !x.Deleted);   // soft delete, see SoftDelete
                b.Property(x => x.Name).HasMaxLength(150).IsRequired();
                b.Property(x => x.Position).HasMaxLength(120).IsRequired();
                b.Property(x => x.SharePercent).HasPrecision(5, 2);
                b.HasOne(x => x.Company)
                    .WithMany(x => x.Partners)
                    .HasForeignKey(x => x.CompanyId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }

    public class CompanyDocumentMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<CompanyDocument>(b =>
            {
                b.ToTable("CompanyDocuments");
                b.HasQueryFilter(x => !x.Deleted);   // soft delete; the file stays in the store
                b.Property(x => x.Title).HasMaxLength(200).IsRequired();
                b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
                b.Property(x => x.StoredName).HasMaxLength(100).IsRequired();
                b.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
                b.HasIndex(x => x.StoredName).IsUnique();
                b.HasOne(x => x.Company)
                    .WithMany(x => x.Documents)
                    .HasForeignKey(x => x.CompanyId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }

    public class CompanyIssueMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<CompanyIssue>(b =>
            {
                b.ToTable("CompanyIssues");
                b.HasQueryFilter(x => !x.Deleted);   // soft delete, see SoftDelete
                b.Property(x => x.Problem).HasMaxLength(2000).IsRequired();
                b.Property(x => x.Recommendation).HasMaxLength(2000).IsRequired();
                b.HasOne(x => x.Company)
                    .WithMany(x => x.Issues)
                    .HasForeignKey(x => x.CompanyId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }

    public class MeetingMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<Meeting>(b =>
            {
                b.ToTable("Meetings");
                b.HasQueryFilter(x => !x.Deleted);   // soft delete, see SoftDelete
                b.Property(x => x.Place).HasMaxLength(200).IsRequired();
                b.Property(x => x.Subject).HasMaxLength(200).IsRequired();
                b.Property(x => x.Summary).HasMaxLength(8000).IsRequired();
                b.Property(x => x.Decisions).HasMaxLength(4000).IsRequired();
                b.Property(x => x.SentTo).HasMaxLength(2000);
                // A deleted meeting keeps its number, so the numbers of the minutes never change.
                b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
                b.HasOne(x => x.Company)
                    .WithMany(x => x.Meetings)
                    .HasForeignKey(x => x.CompanyId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }

    public class MeetingAttendeeMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<MeetingAttendee>(b =>
            {
                b.ToTable("MeetingAttendees");
                b.HasQueryFilter(x => !x.Meeting.Deleted);
                b.Property(x => x.Name).HasMaxLength(150).IsRequired();
                b.Property(x => x.Title).HasMaxLength(120).IsRequired();
                b.Property(x => x.Email).HasMaxLength(200).IsRequired();
                b.HasOne(x => x.Meeting)
                    .WithMany(x => x.Attendees)
                    .HasForeignKey(x => x.MeetingId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}
