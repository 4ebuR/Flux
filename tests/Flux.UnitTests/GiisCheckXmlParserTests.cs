using Flux.Application.Giis;
using Flux.Domain.Enums;
using Flux.Infrastructure.Giis;

namespace Flux.UnitTests;

/// <summary>
/// Фикстуры Check: pending, Message not found, PREPARED Get, PartialSuccess, все failure.
/// </summary>
public class GiisCheckXmlParserTests
{
    [Fact]
    public void Processing_IsPending()
    {
        var xml = """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
              <s:Body>
                <CheckGetBatchResponse>
                  <ResponseData>
                    <status>PROCESSING</status>
                  </ResponseData>
                </CheckGetBatchResponse>
              </s:Body>
            </s:Envelope>
            """;

        var result = GiisCheckXmlParser.Parse("CheckGetBatch", xml);
        Assert.True(result.IsPending);
        Assert.Equal("PROCESSING", result.GiisStatus);
        Assert.False(result.IsFatal);
    }

    [Fact]
    public void MessageNotFound_IsPendingNotFatal()
    {
        var xml = """
            <ResponseData>
              <error>
                <code>MessageIdNotFound</code>
                <msg>Message not found</msg>
              </error>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckBatch", xml);
        Assert.True(result.IsPending);
        Assert.False(result.IsFatal);
        Assert.Contains("Message not found", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PreparedWithoutParty_IsTerminalError()
    {
        var xml = """
            <ResponseData>
              <status>PREPARED</status>
              <page>1</page>
              <pages>0</pages>
              <size>0</size>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckGetBatch", xml);
        Assert.False(result.IsPending);
        Assert.Equal("PREPARED", result.GiisStatus);
        Assert.Equal(0, result.Pages);
        Assert.Equal(0, result.Size);
        Assert.Equal(GiisRequestStatus.Error, GiisRequestCheckMapper.ToStatus(result));
        Assert.Equal(GiisRequestCheckMapper.PartyNotFoundMessage, result.ErrorMessage);
    }

    [Fact]
    public void PreparedEmptyPage_StaysSuccessWhenMorePagesExist()
    {
        var xml = """
            <ResponseData>
              <status>PREPARED</status>
              <page>2</page>
              <pages>3</pages>
              <size>0</size>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckGetBatchHierarchy", xml);
        Assert.False(result.IsPending);
        Assert.Equal(3, result.Pages);
        Assert.Equal(GiisRequestStatus.Success, GiisRequestCheckMapper.ToStatus(result));
    }

    [Fact]
    public void PreparedGetBatch_ReadsWeight()
    {
        var xml = """
            <ResponseData>
              <status>PREPARED</status>
              <result>
                <UIN_INP>UIN_PARENT</UIN_INP>
                <weight>246800</weight>
              </result>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckGetBatch", xml);
        Assert.False(result.IsPending);
        Assert.Equal(246800, result.WeightRaw);
        Assert.Equal("PREPARED", result.GiisStatus);
    }

    [Fact]
    public void CheckBatch_ReadsAllSuccessAndFailure()
    {
        var xml = """
            <ResponseData>
              <status>PREPARED</status>
              <success>
                <result>
                  <index>aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa</index>
                  <UIN_INP>UIN_P1</UIN_INP>
                </result>
              </success>
              <failure>
                <result>
                  <index>bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb</index>
                  <msg>first fail</msg>
                </result>
              </failure>
              <failure>
                <result>
                  <index>cccccccc-cccc-cccc-cccc-cccccccccccc</index>
                  <msg>second fail</msg>
                </result>
              </failure>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckBatch", xml);
        Assert.False(result.IsPending);
        Assert.Single(result.Success);
        Assert.Equal("UIN_P1", result.Success[0].Inp);
        Assert.Equal(2, result.Failure.Count);
        Assert.Equal("first fail", result.Failure[0].Message);
        Assert.Equal("second fail", result.Failure[1].Message);
    }

    [Fact]
    public void CheckBatchEdit_ReadsSameUinAndIndex()
    {
        var xml = """
            <ResponseData>
              <status>PREPARED</status>
              <success>
                <result>
                  <UIN_INP>6432300000021268</UIN_INP>
                  <index>1</index>
                </result>
              </success>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckBatchEdit", xml);
        Assert.False(result.IsPending);
        Assert.Single(result.Success);
        Assert.Equal("1", result.Success[0].Index);
        Assert.Equal("6432300000021268", result.Success[0].Inp);
    }

    [Fact]
    public void CheckBatchReclassification_ReadsNewUinAndIndex()
    {
        var xml = """
            <ResponseData>
              <status>PREPARED</status>
              <success>
                <result>
                  <index>1</index>
                  <UIN_INP>6432200004512374</UIN_INP>
                </result>
              </success>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckBatchReclassification", xml);
        Assert.False(result.IsPending);
        Assert.Single(result.Success);
        Assert.Equal("1", result.Success[0].Index);
        Assert.Equal("6432200004512374", result.Success[0].Inp);
    }

    [Fact]
    public void ValidateXml_IsFatal()
    {
        var xml = """
            <ResponseData>
              <error>
                <code>ValidateXML</code>
                <msg>schema</msg>
              </error>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckBatch", xml);
        Assert.False(result.IsPending);
        Assert.True(result.IsFatal);
    }

    [Fact]
    public void Hierarchy_ReadsChildrenPagesAndIgnoresNestedWeight()
    {
        var xml = """
            <ResponseData>
              <status>PREPARED</status>
              <result>
                <UIN_INP>A</UIN_INP>
                <name>Первый</name>
                <description>1001</description>
                <weight>40000</weight>
                <metalList><weight>1</weight></metalList>
                <batchGemstone><weightRaw>999999</weightRaw></batchGemstone>
              </result>
              <result>
                <UIN_INP>B</UIN_INP>
                <name>Второй</name>
                <description>1002</description>
                <weight>20000</weight>
              </result>
              <page>1</page>
              <pages>2</pages>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckGetBatchHierarchy", xml);
        Assert.False(result.IsPending);
        Assert.Null(result.WeightRaw);
        Assert.Equal(2, result.Pages);
        Assert.Equal(2, result.Batches!.Count);
        Assert.Equal(40000, result.Batches[0].Weight);
        Assert.Equal("1001", result.Batches[0].Description);
        Assert.Equal("Второй", result.Batches[1].Name);
        var fields = result.Batches[0].Fields;
        Assert.NotNull(fields);
        var gemstone = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(fields["batchGemstone"]);
        Assert.Equal(999999L, gemstone["weightRaw"]);
        var metal = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(fields["metalList"]);
        Assert.Equal(1L, metal["weight"]);
    }

    [Fact]
    public void Hierarchy_EmptyPageIsTerminal()
    {
        var xml = """
            <ResponseData>
              <status>PREPARED</status>
              <page>1</page>
              <pages>1</pages>
            </ResponseData>
            """;

        var result = GiisCheckXmlParser.Parse("CheckGetBatchHierarchy", xml);
        Assert.False(result.IsPending);
        Assert.Equal(1, result.Pages);
        Assert.Empty(result.Batches!);
    }
}
