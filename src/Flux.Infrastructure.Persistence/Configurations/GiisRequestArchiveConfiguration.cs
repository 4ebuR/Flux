using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Flux.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF-конфигурация giis_request_archive.
/// </summary>
internal sealed class GiisRequestArchiveConfiguration : IEntityTypeConfiguration<GiisRequestArchive>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GiisRequestArchive> builder)
    {
        builder.ToTable("giis_request_archive");
        builder.HasKey(x => x.SeqId).IsClustered();
        builder.Property(x => x.SeqId).ValueGeneratedNever();
        builder.HasIndex(x => x.Id).IsUnique();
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
        builder.Property(x => x.IsManual).IsRequired();
        builder.Property(x => x.ErrorInfoJson).HasColumnType("nvarchar(max)");
        builder.HasIndex(x => x.IdempotencyKey);
        builder.HasIndex(x => x.ArchivedAt);
    }
}
