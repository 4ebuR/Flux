using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Flux.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF-конфигурация таблицы batch.
/// </summary>
internal sealed class BatchConfiguration : IEntityTypeConfiguration<Batch>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Batch> builder)
    {
        builder.ToTable("batch");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.SourceDocument).HasMaxLength(128).IsRequired();
        builder.HasIndex(x => x.SourceDocument);
    }
}

/// <summary>
/// EF-конфигурация таблицы batch_version.
/// </summary>
internal sealed class BatchVersionConfiguration : IEntityTypeConfiguration<BatchVersion>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<BatchVersion> builder)
    {
        builder.ToTable("batch_version");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Inp).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Weight).HasPrecision(18, 6);
        builder.Property(x => x.CharacteristicsJson).HasColumnType("nvarchar(max)");

        builder.HasOne(x => x.Batch)
            .WithMany(x => x.Versions)
            .HasForeignKey(x => x.BatchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.BatchId);
        builder.HasIndex(x => x.Inp).IsUnique();
        builder.HasIndex(x => x.IsCurrent);
    }
}

/// <summary>
/// EF-конфигурация таблицы batch_lineage.
/// </summary>
internal sealed class BatchLineageConfiguration : IEntityTypeConfiguration<BatchLineage>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<BatchLineage> builder)
    {
        builder.ToTable("batch_lineage");
        builder.HasKey(x => new { x.ParentVersionId, x.ChildVersionId });

        builder.HasOne(x => x.ParentVersion)
            .WithMany()
            .HasForeignKey(x => x.ParentVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ChildVersion)
            .WithMany()
            .HasForeignKey(x => x.ChildVersionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
