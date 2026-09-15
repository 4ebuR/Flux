using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Flux.Infrastructure.Persistence.Configurations;

/// <summary>
/// Guid — UNIQUE NONCLUSTERED PK, SeqId — clustered IDENTITY.
/// </summary>
internal static class ClusteredSeqId
{
    internal static void Apply<T>(EntityTypeBuilder<T> builder)
        where T : class
    {
        builder.HasKey("Id").IsClustered(false);
        builder.Property<long>("SeqId").ValueGeneratedOnAdd().UseIdentityColumn();
        builder.HasIndex("SeqId").IsUnique().IsClustered();
    }
}
