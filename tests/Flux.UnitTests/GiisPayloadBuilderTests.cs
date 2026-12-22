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

    [Fact]
    public void SendBatchEdit_WritesOnlySuppliedFieldsAndKeepsUin()
    {
        var json = """
            {
              "items": [
                {
                  "index": "1",
                  "uin": "6432300000021268",
                  "name": "Бриллиант",
                  "description": "редактирование реквизитов партии",
                  "okpd2": "32.12.11.120",
                  "tnved": "7102.39.000.0",
                  "weight": 100000,
                  "costs": [
                    {
                      "type": "P_CONTRACT",
                      "currency": "RUB",
                      "amount": 10000000,
                      "rateVat": "NDS_0",
                      "amountVat": 0
                    }
                  ]
                }
              ]
            }
            """;
        var xml = new SendBatchEditPayloadBuilder().BuildRequestXml(GiisMethodPair.SendBatchEdit, json);
        Assert.Contains("<UIN_INP", xml, StringComparison.Ordinal);
        Assert.Contains("6432300000021268", xml, StringComparison.Ordinal);
        Assert.Contains("Бриллиант", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("metalList", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("stoneList", xml, StringComparison.Ordinal);
        Assert.Contains(">100000</weight>", xml, StringComparison.Ordinal);
        Assert.Contains("P_CONTRACT", xml, StringComparison.Ordinal);
        Assert.Contains(">10000000</amount>", xml, StringComparison.Ordinal);
        Assert.Contains(">0</amountVAT>", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<type xmlns=", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("parentList", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("batchGemstone", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void SendBatchEdit_ScalesCaratsAndWritesCertBatch()
    {
        var json = """
            {
              "items": [
                {
                  "index": "P1",
                  "uin": "6432300000079635",
                  "weightCt": 0.5,
                  "cert": {
                    "type": "GEMSTONE",
                    "number": "2555",
                    "date": "2025-07-09",
                    "contractorId": "ИК4067021800",
                    "position": "Специалист",
                    "familyName": "Фамилия",
                    "firstName": "Имя",
                    "secondName": "Отечество"
                  }
                }
              ]
            }
            """;
        var xml = new SendBatchEditPayloadBuilder().BuildRequestXml(GiisMethodPair.SendBatchEdit, json);
        Assert.Contains(">10000</weight>", xml, StringComparison.Ordinal);
        Assert.Contains("<certBatch", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<cert ", xml, StringComparison.Ordinal);
        Assert.Contains("ИК4067021800", xml, StringComparison.Ordinal);
        Assert.Contains("Отечество", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void SendBatchEdit_MissingUin_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new SendBatchEditPayloadBuilder().BuildRequestXml(
                GiisMethodPair.SendBatchEdit,
                """{"items":[{"index":"1","name":"Бриллиант"}]}"""));
    }

    [Fact]
    public void SendBatchEdit_MetalField_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new SendBatchEditPayloadBuilder().BuildRequestXml(
                GiisMethodPair.SendBatchEdit,
                """{"items":[{"index":"1","uin":"6432300000021268","metal":"DM_GOLD"}]}"""));
    }

    [Fact]
    public void SendBatchReclassification_WritesParentAndNewBatch()
    {
        var json = """
            {
              "items": [
                {
                  "index": "1",
                  "name": "партия алмазов",
                  "type": "GEMSTONE",
                  "subType": "SUPPLY_ONLY_GEMSTONES",
                  "phase": "SORTING_GEMS",
                  "process": "STORED",
                  "okpd2": "08.99.21.110",
                  "tnved": "7102.10.000.0",
                  "producer": { "ogrn": "1167847225281", "kpp": "781301001" },
                  "owner": { "ogrn": "1167847225281", "kpp": "781301001" },
                  "quantity": 2000,
                  "weight": 2000,
                  "uom": "CTM",
                  "gemType": "DIAMOND_RAW",
                  "classCode": "110032013014010000",
                  "costs": [
                    { "type": "P_BEGIN", "currency": "USD", "amount": 10000000000, "rateVat": "NDS_0" }
                  ],
                  "parentUin": "6432100000012875"
                }
              ]
            }
            """;
        var xml = new SendBatchReclassificationPayloadBuilder()
            .BuildRequestXml(GiisMethodPair.SendBatchReclassification, json);
        Assert.Contains("SUPPLY_ONLY_GEMSTONES", xml, StringComparison.Ordinal);
        Assert.Contains("DIAMOND_RAW", xml, StringComparison.Ordinal);
        Assert.Contains(">2000</weight>", xml, StringComparison.Ordinal);
        Assert.Contains("<parentList", xml, StringComparison.Ordinal);
        Assert.Contains("6432100000012875", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<UIN_INP xmlns", xml, StringComparison.Ordinal);
        Assert.Contains("партия алмазов", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void SendBatchReclassification_WritesCert()
    {
        var json = """
            {
              "items": [
                {
                  "index": "1",
                  "name": "Реклассификация Бриллиант с сертификатом",
                  "type": "GEMSTONE",
                  "subType": "TREATED_GEMSTONES",
                  "phase": "DOMESTIC_TURNOVER",
                  "process": "STORED",
                  "quantity": 1,
                  "weight": 770,
                  "gemType": "DIAMOND",
                  "classCode": "910510007400401",
                  "parentUin": "6432500000008719",
                  "cert": {
                    "type": "GEMSTONE",
                    "number": "355",
                    "date": "2025-07-14",
                    "contractorId": "ИК4067021800",
                    "position": "экперт",
                    "familyName": "Фамилия",
                    "firstName": "Имя"
                  }
                }
              ]
            }
            """;
        var xml = new SendBatchReclassificationPayloadBuilder()
            .BuildRequestXml(GiisMethodPair.SendBatchReclassification, json);
        Assert.Contains("<cert xmlns=", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("certBatch", xml, StringComparison.Ordinal);
        Assert.Contains("6432500000008719", xml, StringComparison.Ordinal);
        Assert.Contains(">770</weight>", xml, StringComparison.Ordinal);
        Assert.Contains("<uom", xml, StringComparison.Ordinal);
        Assert.Contains("CTM", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void SendBatchReclassification_MissingParent_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new SendBatchReclassificationPayloadBuilder().BuildRequestXml(
                GiisMethodPair.SendBatchReclassification,
                """
                {"items":[{"index":"1","name":"n","type":"GEMSTONE","subType":"TREATED_GEMSTONES","phase":"DOMESTIC_TURNOVER","process":"STORED","quantity":1,"weight":770,"gemType":"DIAMOND"}]}
                """));
    }

    [Fact]
    public void SendBatchReclassification_NonDiamondGemType_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new SendBatchReclassificationPayloadBuilder().BuildRequestXml(
                GiisMethodPair.SendBatchReclassification,
                """
                {"items":[{"index":"1","name":"n","type":"GEMSTONE","subType":"TREATED_GEMSTONES","phase":"DOMESTIC_TURNOVER","process":"STORED","quantity":1,"weight":770,"gemType":"EMERALD","parentUin":"6432500000008719"}]}
                """));
    }

    [Fact]
    public void SendBatchReclassification_JewelrySubType_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new SendBatchReclassificationPayloadBuilder().BuildRequestXml(
                GiisMethodPair.SendBatchReclassification,
                """
                {"items":[{"index":"1","name":"n","type":"PRODUCT","subType":"JEWERLY","phase":"DOMESTIC_TURNOVER","process":"STORED","quantity":1,"weight":770,"gemType":"DIAMOND","parentUin":"6432500000008719"}]}
                """));
    }

    [Fact]
    public void CheckMethodFor_MapsEditAndReclassification()
    {
        Assert.Equal(GiisMethodPair.CheckBatchEdit, GiisMethodPair.CheckMethodFor(GiisMethodPair.SendBatchEdit));
        Assert.Equal(
            GiisMethodPair.CheckBatchReclassification,
            GiisMethodPair.CheckMethodFor(GiisMethodPair.SendBatchReclassification));
    }
}
