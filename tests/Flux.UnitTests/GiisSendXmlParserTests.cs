using Flux.Infrastructure.Giis;

namespace Flux.UnitTests;

public class GiisSendXmlParserTests
{
    [Fact]
    public void Parse_ReadsMessageId()
    {
        var xml = """
            <ResponseData>
              <messageId>aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa</messageId>
            </ResponseData>
            """;
        var result = GiisSendXmlParser.Parse(xml);
        Assert.Equal(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), result.MessageId);
        Assert.Null(result.ErrorMessage);
    }
}
