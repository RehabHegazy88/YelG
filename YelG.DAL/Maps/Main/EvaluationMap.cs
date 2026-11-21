using Microsoft.EntityFrameworkCore;
using YelG.DAL.Access.Maps.Common;
using YelG.DAL.Data;
using YelG.Model.Evaluations;

namespace YelG.DAL.Access.Maps.Main
{
    public class CompanyMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<Company>(b =>
            {
                b.ToTable("Companies");
                b.HasQueryFilter(x => !x.Deleted);   // soft delete, see SoftDelete

                b.Property(x => x.Name).HasMaxLength(150).IsRequired();
                b.Property(x => x.LegalForm).HasMaxLength(80).IsRequired();
                b.Property(x => x.CommercialRegistrationNo).HasMaxLength(40).IsRequired();
                b.Property(x => x.TaxRegistrationNo).HasMaxLength(40).IsRequired();
                b.Property(x => x.Address).HasMaxLength(300).IsRequired();
                b.Property(x => x.Website).HasMaxLength(200).IsRequired();
                b.Property(x => x.ContactName).HasMaxLength(120).IsRequired();
                b.Property(x => x.ContactPhone).HasMaxLength(40).IsRequired();
                b.Property(x => x.ContactEmail).HasMaxLength(200).IsRequired();
                b.Property(x => x.Overview).HasMaxLength(2000).IsRequired();
                b.Property(x => x.StatusNote).HasMaxLength(500).IsRequired();
                b.HasIndex(x => new { x.Status, x.IsArchived });
                b.HasIndex(x => new { x.Name, x.ActivityId }).IsUnique().HasFilter(SoftDelete.ActiveRowsFilter);

                b.HasOne(x => x.Activity)
                    .WithMany()
                    .HasForeignKey(x => x.ActivityId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }

    public class EvaluationRoundMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<EvaluationRound>(b =>
            {
                b.ToTable("EvaluationRounds");
                b.HasQueryFilter(x => !x.Company.Deleted);   // follows its company's soft delete
                b.Property(x => x.Title).HasMaxLength(150).IsRequired();
                b.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
                b.HasOne(x => x.Company)
                    .WithMany(x => x.Rounds)
                    .HasForeignKey(x => x.CompanyId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }

    public class EvaluationMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<Evaluation>(b =>
            {
                b.ToTable("Evaluations");
                b.HasQueryFilter(x => !x.Deleted);   // soft delete, see SoftDelete

                b.Property(x => x.Note).HasMaxLength(5000);
                b.Property(x => x.RowVersion).IsRowVersion();

                // One independent evaluation per reviewer in each round of a company.
                b.HasIndex(x => new { x.RoundId, x.ReviewerId }).IsUnique().HasFilter(SoftDelete.ActiveRowsFilter);
                b.HasIndex(x => new { x.CompanyId, x.ReviewerId });
                b.HasOne(x => x.Round)
                    .WithMany(x => x.Evaluations)
                    .HasForeignKey(x => x.RoundId)
                    .OnDelete(DeleteBehavior.Restrict);   // the company already cascades to its evaluations
                b.HasIndex(x => x.Status);

                b.HasOne(x => x.Company)
                    .WithMany(x => x.Evaluations)
                    .HasForeignKey(x => x.CompanyId)
                    .OnDelete(DeleteBehavior.Cascade);

                b.HasOne(x => x.Reviewer)
                    .WithMany()
                    .HasForeignKey(x => x.ReviewerId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(x => x.QuestionBankVersion)
                    .WithMany()
                    .HasForeignKey(x => x.QuestionBankVersionId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.Ignore(x => x.CanReviewerEdit);
                b.Ignore(x => x.CanAdminEdit);
                b.Ignore(x => x.HasStarted);
            });
        }
    }

    public class AnswerMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<Answer>(b =>
            {
                b.ToTable("Answers");

                b.HasIndex(x => new { x.EvaluationId, x.QuestionId }).IsUnique();

                b.HasOne(x => x.Evaluation)
                    .WithMany(x => x.Answers)
                    .HasForeignKey(x => x.EvaluationId)
                    .OnDelete(DeleteBehavior.Cascade);

                // Restrict avoids a second cascade path (version → category → question → answer).
                b.HasOne(x => x.Question)
                    .WithMany()
                    .HasForeignKey(x => x.QuestionId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}
