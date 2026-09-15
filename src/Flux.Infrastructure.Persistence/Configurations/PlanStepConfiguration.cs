using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Flux.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF-конфигурация таблицы plan_step.
/// </summary>
internal sealed class PlanStepConfiguration : IEntityTypeConfiguration<PlanStep>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PlanStep> builder)
    {
        builder.ToTable("plan_step");
        ClusteredSeqId.Apply(builder);
        builder.Property(x => x.MethodName).HasMaxLength(64).IsRequired();
        builder.Property(x => x.PlannedParamsJson).HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(x => x.ObservedResultJson).HasColumnType("nvarchar(max)");
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.BusinessGoal)
            .WithMany(x => x.PlanSteps)
            .HasForeignKey(x => x.BusinessGoalId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.BusinessGoalId);
        builder.HasIndex(x => x.WaveNumber);
        builder.HasIndex(x => x.Status);
    }
}
