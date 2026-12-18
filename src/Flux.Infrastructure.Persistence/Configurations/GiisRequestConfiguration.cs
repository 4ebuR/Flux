using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Flux.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF-конфигурация таблицы giis_request.
/// </summary>
internal sealed class GiisRequestConfiguration : IEntityTypeConfiguration<GiisRequest>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GiisRequest> builder)
    {
        builder.ToTable("giis_request");
        ClusteredSeqId.Apply(builder);
        builder.Property(x => x.MethodName).HasMaxLength(64).IsRequired();
        builder.Property(x => x.SourceDocument).HasMaxLength(128).IsRequired();
        builder.Property(x => x.RequestId).HasMaxLength(128).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(256).IsRequired();
        builder.Property(x => x.GiisStatus).HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.SendRequestXml).HasColumnType("xml");
        builder.Property(x => x.SendResponseXml).HasColumnType("xml");
        builder.Property(x => x.CheckResponseXml).HasColumnType("xml");
        builder.Property(x => x.ErrorCode).HasMaxLength(64);
        builder.Property(x => x.ErrorInfoJson).HasColumnType("nvarchar(max)");
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.PlanStep)
            .WithOne(x => x.GiisRequest)
            .HasForeignKey<GiisRequest>(x => x.PlanStepId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Property(x => x.IsManual).IsRequired();
        builder.Property(x => x.CheckAttemptCount).IsRequired();
        builder.Property(x => x.CheckDelaySeconds).IsRequired();
        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.NextCheckAt);
        builder.HasIndex(x => x.MessageId);
        builder.HasIndex(x => x.PlanStepId);
    }
}
