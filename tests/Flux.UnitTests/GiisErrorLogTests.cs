using Flux.Application.Giis;
using Flux.Application.Ports;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class GiisErrorLogTests
{
    [Fact]
    public void DescribeCheck_JoinsGeneralErrorAndFailures()
    {
        var check = new GiisCheckResult(
            "PREPARED",
            false,
            false,
            "<xml/>",
            [],
            [
                new GiisObjectResult("a", null, "масса"),
                new GiisObjectResult("b", null, "огранка"),
            ],
            "E4012",
            "Несоответствие",
            null);

        Assert.Equal("Несоответствие; масса; огранка", GiisErrorLog.DescribeCheck(check));
    }

    [Fact]
    public void Create_TruncatesMessageAndKeepsRequestLink()
    {
        var request = new GiisRequest
        {
            Id = Guid.NewGuid(),
            ErrorCode = "send_failed",
            MessageId = Guid.NewGuid(),
        };
        var error = GiisErrorLog.Create(
            request,
            GiisRequestErrorKind.Send,
            DateTimeOffset.Parse("2026-12-14T10:00:00Z"),
            new string('я', 1200),
            GiisRequestStatus.Error);

        Assert.Equal(request.Id, error.GiisRequestId);
        Assert.Equal(GiisRequestStatus.Error, error.Status);
        Assert.Equal(1000, error.Message!.Length);
        Assert.Equal(request.MessageId, error.MessageId);
    }
}
