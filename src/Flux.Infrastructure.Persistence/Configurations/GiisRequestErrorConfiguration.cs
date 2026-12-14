using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Flux.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF-конфигурация таблицы giis_request_error. Без внешнего ключа на giis_request.
/// </summary>
internal sealed class GiisRequestErrorConfiguration : IEntityTypeConfiguration<GiisRequestError>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GiisRequestError> builder)
    {
        builder.ToTable("giis_request_error");
        ClusteredSeqId.Apply(builder);
        builder.Property(x => x.GiisRequestId).IsRequired();
        builder.Property(x => x.AttemptNo).IsRequired();
        builder.Property(x => x.Kind).HasConversion<int>().IsRequired();
        builder.Property(x => x.Status).HasConversion<int>().IsRequired();
        builder.Property(x => x.GiisStatus).HasMaxLength(16);
        builder.Property(x => x.ErrorCode).HasMaxLength(64);
        builder.Property(x => x.Message).HasMaxLength(1000);
        builder.HasIndex(x => new { x.GiisRequestId, x.AttemptNo }).IsUnique();
    }
}
