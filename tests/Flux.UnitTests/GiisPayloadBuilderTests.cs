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
        Assert.DoesNotContain("page", xml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SendGetBatch_Uin_AllowsOptionalPage()
    {
        var xml = new SendGetBatchPayloadBuilder().BuildRequestXml(
            GiisMethodPair.SendGetBatch,
            """{"uin":"UIN_PARENT","page":1,"size":1}""");
        Assert.Equal("<UIN_INP>UIN_PARENT</UIN_INP><page>1</page><size>1</size>", xml);
    }

    [Fact]
    public void SendGetBatch_SetId_IncludesPageAndSize()
    {
        var xml = new SendGetBatchPayloadBuilder().BuildRequestXml(
            GiisMethodPair.SendGetBatch,
            """{"setId":"SET-1","page":2,"size":100}""");
        Assert.Equal("<setID>SET-1</setID><page>2</page><size>100</size>", xml);
    }

    [Fact]
    public void SendGetBatch_ProtocolAndSpecification_AllowPaging()
    {
        var protocol = new SendGetBatchPayloadBuilder().BuildRequestXml(
            GiisMethodPair.SendGetBatch,
            """{"protocolCertGemId":"P-1","page":1,"size":50}""");
        var specification = new SendGetBatchPayloadBuilder().BuildRequestXml(
            GiisMethodPair.SendGetBatch,
            """{"specificationId":"S-1","size":20}""");
        Assert.Contains("<protocolCertGemID>P-1</protocolCertGemID>", protocol, StringComparison.Ordinal);
        Assert.Contains("<page>1</page>", protocol, StringComparison.Ordinal);
        Assert.Contains("<specificationID>S-1</specificationID>", specification, StringComparison.Ordinal);
        Assert.Contains("<size>20</size>", specification, StringComparison.Ordinal);
    }

    [Fact]
    public void SendGetBatchHierarchy_BuildsChildAndOptionalPage()
    {
        var xml = new SendGetBatchHierarchyPayloadBuilder().BuildRequestXml(
            GiisMethodPair.SendGetBatchHierarchy,
            """{"uin":"INP-1","relation":"child","page":1,"size":50}""");
        Assert.Equal("<UIN_INP>INP-1</UIN_INP><type><child>1</child></type><page>1</page><size>50</size>", xml);
    }

    [Fact]
    public void SendGetBatchHierarchy_ParentOmitsEmptyPage()
    {
        var xml = new SendGetBatchHierarchyPayloadBuilder().BuildRequestXml(
            GiisMethodPair.SendGetBatchHierarchy,
            """{"uin":"INP-1","relation":"parent"}""");
        Assert.Equal("<UIN_INP>INP-1</UIN_INP><type><parent>1</parent></type>", xml);
    }

    [Fact]
    public void SendGetBatch_TwoKeys_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new SendGetBatchPayloadBuilder().BuildRequestXml(
                GiisMethodPair.SendGetBatch,
                """{"uin":"UIN_PARENT","setId":"SET-1"}"""));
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
        Assert.Contains("batchGemstone", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<Item", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("STORING", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("virtual>false", xml, StringComparison.OrdinalIgnoreCase);
    }
}
