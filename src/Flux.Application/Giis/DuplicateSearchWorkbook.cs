using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Flux.Application.Giis;

/// <summary>
/// Книга Excel с таблицей дубликатов. Без сторонней библиотеки.
/// </summary>
public static class DuplicateSearchWorkbook
{
    /// <summary>Файл xlsx: номер пакета, ИНП, наименование, вес в каратах.</summary>
    public static byte[] Build(IReadOnlyList<DuplicateSearchRow> rows, string sheetName = "Дубликаты")
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                  <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
                </Types>
                """);
            Write(zip, "_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            var sheet = SecurityElement.Escape(sheetName);
            Write(zip, "xl/workbook.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets>
                    <sheet name="{sheet}" sheetId="1" r:id="rId1"/>
                  </sheets>
                </workbook>
                """);
            Write(zip, "xl/_rels/workbook.xml.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                  <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
                </Relationships>
                """);
            Write(zip, "xl/styles.xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <fonts count="2">
                    <font><sz val="11"/><name val="Calibri"/></font>
                    <font><b/><sz val="11"/><name val="Calibri"/></font>
                  </fonts>
                  <fills count="2">
                    <fill><patternFill patternType="none"/></fill>
                    <fill><patternFill patternType="gray125"/></fill>
                  </fills>
                  <borders count="1"><border/></borders>
                  <cellStyleXfs count="1"><xf/></cellStyleXfs>
                  <cellXfs count="2">
                    <xf/>
                    <xf fontId="1" applyFont="1"/>
                  </cellXfs>
                </styleSheet>
                """);
            Write(zip, "xl/worksheets/sheet1.xml", Sheet(rows));
        }

        return stream.ToArray();
    }

    private static string Sheet(IReadOnlyList<DuplicateSearchRow> rows)
    {
        var sb = new StringBuilder();
        sb.Append("""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <sheetData>
            """);
        sb.Append("<row r=\"1\">");
        TextCell(sb, "A1", "Номер пакета", header: true);
        TextCell(sb, "B1", "ИНП", header: true);
        TextCell(sb, "C1", "Наименование", header: true);
        TextCell(sb, "D1", "Вес в каратах", header: true);
        sb.Append("</row>");
        for (var i = 0; i < rows.Count; i++)
        {
            var line = i + 2;
            var row = rows[i];
            sb.Append("<row r=\"").Append(line.ToString(CultureInfo.InvariantCulture)).Append("\">");
            TextCell(sb, "A" + line, row.Description, header: false);
            TextCell(sb, "B" + line, row.Uin, header: false);
            TextCell(sb, "C" + line, row.Name, header: false);
            NumberCell(sb, "D" + line, row.WeightCt);
            sb.Append("</row>");
        }

        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    private static void TextCell(StringBuilder sb, string reference, string text, bool header)
    {
        sb.Append("<c r=\"").Append(reference).Append("\" t=\"inlineStr\"");
        if (header)
        {
            sb.Append(" s=\"1\"");
        }

        sb.Append("><is><t>");
        sb.Append(XmlEscape(text));
        sb.Append("</t></is></c>");
    }

    private static void NumberCell(StringBuilder sb, string reference, decimal value)
    {
        sb.Append("<c r=\"").Append(reference).Append("\"><v>");
        sb.Append(value.ToString(CultureInfo.InvariantCulture));
        sb.Append("</v></c>");
    }

    private static string XmlEscape(string text) =>
        string.IsNullOrEmpty(text) ? string.Empty : SecurityElement.Escape(text) ?? string.Empty;

    private static void Write(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(text);
    }
}
