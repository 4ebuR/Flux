using Flux.Domain;
using Flux.Infrastructure.Giis.Adapters;

namespace Flux.UnitTests;

public class GiisPayloadBuilderTests
{
    [Fact]
    public void SendGetBatch_BuildsUinWithoutVirtualFalse()
    {
        var xml = new SendGetBatchPayloadBuilder().BuildRequestXml(
            GiisMethodPair.SendGetBatch,
            """{"uin":"UIN_PARENT"}""");
        Assert.Equal("<UIN_INP>UIN_PARENT</UIN_INP>", xml);
        Assert.DoesNotContain("virtual", xml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SendBatch_ScalesCaratsAndParentList()
    {
        var json = """
            {
              "parentInp": "UIN_PARENT",
              "items": [
                {
                  "index": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                  "weightCt": 0.5,
                  "usedWeightCt": 1.2,
                  "subType": "TREATED_GEMSTONES"
                }
              ]
            }
            """;
        var xml = new SendBatchPayloadBuilder().BuildRequestXml(GiisMethodPair.SendBatch, json);
        Assert.Contains("TREATED_GEMSTONES", xml, StringComparison.Ordinal);
        Assert.Contains("<weight", xml, StringComparison.Ordinal);
        Assert.Contains("10000", xml, StringComparison.Ordinal);
        Assert.Contains("24000", xml, StringComparison.Ordinal);
        Assert.Contains("UIN_PARENT", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("virtual>false", xml, StringComparison.OrdinalIgnoreCase);
    }
}
