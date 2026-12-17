using Flux.Application.Giis;
using Flux.Application.Ports;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class GiisRequestCheckMapperTests
{
    [Fact]
    public void PartialSuccess_WhenBothArraysPresent()
    {
        var check = new GiisCheckResult(
            "PREPARED",
            IsPending: false,
            IsFatal: false,
            "<xml/>",
            [new GiisObjectResult("P1", "UIN_P1", null)],
            [new GiisObjectResult("P2", null, "fail")],
            null,
            null,
            null);

        Assert.Equal(GiisRequestStatus.PartialSuccess, GiisRequestCheckMapper.ToStatus(check));
        var json = GiisRequestCheckMapper.ToObservedResultJson(check);
        Assert.Contains("P1", json, StringComparison.Ordinal);
        Assert.Contains("P2", json, StringComparison.Ordinal);
    }

    [Fact]
    public void GetBatchWeight_ToObservedCarats()
    {
        var check = new GiisCheckResult(
            "PREPARED",
            false,
            false,
            "<xml/>",
            [],
            [],
            null,
            null,
            20000);

        Assert.Equal(GiisRequestStatus.Success, GiisRequestCheckMapper.ToStatus(check));
        Assert.Contains("1", GiisRequestCheckMapper.ToObservedResultJson(check), StringComparison.Ordinal);
    }

    [Fact]
    public void HierarchyList_IsSuccessWithPages()
    {
        var check = new GiisCheckResult(
            "PREPARED",
            false,
            false,
            "<xml/>",
            [],
            [],
            null,
            null,
            null,
            [
                new GiisBatchBrief("A", "имя", "1001", 40000, new Dictionary<string, object?>
                {
                    ["UIN_INP"] = "A",
                    ["name"] = "имя",
                    ["description"] = "1001",
                    ["weight"] = 40000L,
                    ["batchGemstone"] = new Dictionary<string, object?> { ["weightRaw"] = 999999L },
                }),
                new GiisBatchBrief("B", "имя", "1001", 20000),
            ],
            1,
            2);

        Assert.Equal(GiisRequestStatus.Success, GiisRequestCheckMapper.ToStatus(check));
        var json = GiisRequestCheckMapper.ToObservedResultJson(check);
        Assert.Contains("1001", json, StringComparison.Ordinal);
        Assert.Contains("имя", json, StringComparison.Ordinal);
        Assert.Contains("batchGemstone", json, StringComparison.Ordinal);
        Assert.Contains("\"UIN_INP\":\"A\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u", json, StringComparison.Ordinal);
        Assert.Contains("\"pages\":2", json, StringComparison.Ordinal);
        Assert.Contains("\"weight\":40000", json, StringComparison.Ordinal);
    }
}
