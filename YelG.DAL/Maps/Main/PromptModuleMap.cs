using Microsoft.EntityFrameworkCore;
using YelG.DAL.Access.Maps.Common;
using YelG.Model.Ai;

namespace YelG.DAL.Access.Maps.Main
{
    public class PromptTemplateMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<PromptTemplate>(b =>
            {
                b.ToTable("PromptTemplates");
                b.Property(x => x.Key).HasMaxLength(80).IsRequired();
                b.HasIndex(x => x.Key).IsUnique();
                b.Property(x => x.Title).HasMaxLength(150).IsRequired();
                b.Property(x => x.Module).HasMaxLength(80).IsRequired();
                b.Property(x => x.Description).HasMaxLength(500).IsRequired();
                b.Property(x => x.SystemPrompt).HasMaxLength(4000).IsRequired();
                b.Property(x => x.Instructions).HasMaxLength(8000).IsRequired();
                b.Property(x => x.Dataset).HasMaxLength(40).IsRequired();
                b.Property(x => x.Model).HasMaxLength(80);
            });
        }
    }

    public class AiSettingsMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<AiSettings>(b =>
            {
                b.ToTable("AiSettings");
                b.Property(x => x.ApiKeyCipher).HasMaxLength(1000);
                b.Property(x => x.KeyHint).HasMaxLength(8).IsRequired();
                b.Property(x => x.Model).HasMaxLength(80).IsRequired();
            });
        }
    }

    public class PromptResultMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<PromptResult>(b =>
            {
                b.ToTable("PromptResults");
                b.Property(x => x.TemplateKey).HasMaxLength(80).IsRequired();
                b.Property(x => x.PromptTitle).HasMaxLength(150).IsRequired();
                b.Property(x => x.Dataset).HasMaxLength(40).IsRequired();
                b.Property(x => x.Text).IsRequired();
                b.HasIndex(x => new { x.Dataset, x.EntityId });
                b.HasOne(x => x.PromptRun)
                    .WithMany()
                    .HasForeignKey(x => x.PromptRunId)
                    .OnDelete(DeleteBehavior.SetNull);
            });
        }
    }

    public class PromptRunMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<PromptRun>(b =>
            {
                b.ToTable("PromptRuns");
                b.Property(x => x.TemplateKey).HasMaxLength(80).IsRequired();
                b.Property(x => x.EntityType).HasMaxLength(60).IsRequired();
                b.Property(x => x.Model).HasMaxLength(80).IsRequired();
                b.Property(x => x.Error).HasMaxLength(500);
                b.HasIndex(x => x.StartedAt);
                b.HasIndex(x => new { x.EntityType, x.EntityId });
                b.HasOne(x => x.User)
                    .WithMany()
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }

    public class ScopeSuggestionMap : IMap
    {
        public void Visit(ModelBuilder builder)
        {
            builder.Entity<ScopeSuggestion>(b =>
            {
                b.ToTable("ScopeSuggestions");
                b.HasQueryFilter(x => !x.Evaluation.Deleted);   // follows its evaluation's soft delete
                b.Property(x => x.Title).HasMaxLength(300).IsRequired();
                b.Property(x => x.Rationale).HasMaxLength(2000).IsRequired();
                b.Property(x => x.ServiceLine).HasMaxLength(120).IsRequired();
                b.HasIndex(x => new { x.EvaluationId, x.Status });
                b.HasOne(x => x.Evaluation)
                    .WithMany()
                    .HasForeignKey(x => x.EvaluationId)
                    .OnDelete(DeleteBehavior.Cascade);
                b.HasOne(x => x.PromptRun)
                    .WithMany()
                    .HasForeignKey(x => x.PromptRunId)
                    .OnDelete(DeleteBehavior.SetNull);
                b.HasOne(x => x.DecidedBy)
                    .WithMany()
                    .HasForeignKey(x => x.DecidedById)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}
