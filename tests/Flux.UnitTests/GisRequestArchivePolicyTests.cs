using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class GisRequestArchivePolicyTests
{
    [Theory]
    [InlineData(GisRequestStatus.New, false)]
    [InlineData(GisRequestStatus.SentToProxy, false)]
    [InlineData(GisRequestStatus.Processing, false)]
    [InlineData(GisRequestStatus.Success, true)]
    [InlineData(GisRequestStatus.PartialSuccess, true)]
    [InlineData(GisRequestStatus.Error, true)]
    [InlineData(GisRequestStatus.Stopped, true)]
    public void IsArchivable_OnlyTerminalTransport(GisRequestStatus status, bool expected)
    {
        Assert.Equal(expected, GisRequestArchivePolicy.IsArchivable(status));
    }

    [Fact]
    public void From_CopiesSeqIdAndId()
    {
        var source = new GisRequest
        {
            Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            SeqId = 42,
            MethodName = "SendGetBatch",
            SourceDocument = "T1",
            RequestId = "parent:UIN",
            IdempotencyKey = "k",
            Status = GisRequestStatus.Success,
        };
        var archivedAt = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
        var archive = GisRequestArchive.From(source, archivedAt);
        Assert.Equal(source.Id, archive.Id);
        Assert.Equal(42, archive.SeqId);
        Assert.Equal(archivedAt, archive.ArchivedAt);
        Assert.Equal(GisRequestStatus.Success, archive.Status);
    }
}
