using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Flux.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF-конфигурация таблицы inbound_registry.
/// </summary>
internal sealed class InboundRegistryConfiguration : IEntityTypeConfiguration<InboundRegistry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InboundRegistry> builder)
    {
        builder.ToTable("inbound_registry");
        builder.HasKey(x => new { x.SourceSystem, x.ExternalId });
        builder.Property(x => x.SourceSystem).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ExternalId).HasMaxLength(128).IsRequired();

        builder.HasOne(x => x.BusinessGoal)
            .WithMany()
            .HasForeignKey(x => x.BusinessGoalId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.BusinessGoalId);
    }
}

/// <summary>
/// EF-конфигурация таблицы giis_method.
/// </summary>
internal sealed class GiisMethodConfiguration : IEntityTypeConfiguration<GiisMethod>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GiisMethod> builder)
    {
        builder.ToTable("giis_method");
        builder.HasKey(x => x.MethodName);
        builder.Property(x => x.MethodName).HasMaxLength(64);
        builder.Property(x => x.ConstraintsJson).HasColumnType("nvarchar(max)").IsRequired();
    }
}
