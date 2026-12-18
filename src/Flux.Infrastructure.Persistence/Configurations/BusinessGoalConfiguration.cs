using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Flux.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF-конфигурация таблицы business_goal.
/// </summary>
internal sealed class BusinessGoalConfiguration : IEntityTypeConfiguration<BusinessGoal>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<BusinessGoal> builder)
    {
        builder.ToTable("business_goal");
        ClusteredSeqId.Apply(builder);
        builder.Property(x => x.GoalType).HasMaxLength(64).IsRequired();
        builder.Property(x => x.IsManual).IsRequired();
        builder.Property(x => x.TargetParamsJson).HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.SourceDocument).HasMaxLength(128).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.SourceDocument);
    }
}
