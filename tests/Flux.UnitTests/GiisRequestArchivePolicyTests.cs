using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class GiisRequestArchivePolicyTests
{
    [Theory]
    [InlineData(GiisRequestStatus.New, false)]
    [InlineData(GiisRequestStatus.SentToProxy, false)]
    [InlineData(GiisRequestStatus.Processing, false)]
    [InlineData(GiisRequestStatus.Success, true)]
    [InlineData(GiisRequestStatus.PartialSuccess, true)]
    [InlineData(GiisRequestStatus.Error, true)]
    [InlineData(GiisRequestStatus.Stopped, true)]
    public void IsArchivable_OnlyTerminalTransport(GiisRequestStatus status, bool expected)
    {
        Assert.Equal(expected, GiisRequestArchivePolicy.IsArchivable(status));
    }

    [Fact]
    public void From_CopiesSeqIdAndId()
    {
        var source = new GiisRequest
        {
            Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            SeqId = 42,
            MethodName = "SendGetBatch",
            SourceDocument = "T1",
            RequestId = "parent:UIN",
            IdempotencyKey = "k",
            Status = GiisRequestStatus.Success,
        };
        var archivedAt = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
        var archive = GiisRequestArchive.From(source, archivedAt);
        Assert.Equal(source.Id, archive.Id);
        Assert.Equal(42, archive.SeqId);
        Assert.Equal(archivedAt, archive.ArchivedAt);
        Assert.Equal(GiisRequestStatus.Success, archive.Status);
    }
}
