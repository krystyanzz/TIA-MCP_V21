using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private static void WriteManual(Stream output, string project, List<ReportTable> sheets)
        {
            using var w = new StreamWriter(output, new UTF8Encoding(false));
            w.Write("<!doctype html><html lang='pt-BR'><meta charset='utf-8'><title>Documentação de engenharia</title>");
            w.Write("<style>body{font:14px Segoe UI, sans-serif;color:#132e44;margin:3%}h2{color:#006863}th,td{padding:6px 10px;border-bottom:1px solid #dce6ed;text-align:left;overflow-wrap:anywhere}th{background:#123953;color:white;position:sticky;top:0}tr:nth-child(even){background:#edf5f6}table{border-collapse:collapse;width:100%}section{overflow:auto}a{color:#006863;margin-right:16px}@media print{@page{size:landscape}body{font-size:9px}section{overflow:visible}h2{break-after:avoid}tr{break-inside:avoid}}</style>");
            w.Write($"<h1>{WebUtility.HtmlEncode(Path.GetFileNameWithoutExtension(project))} · Engenharia</h1><p>{WebUtility.HtmlEncode(project)} · {DateTime.Now:dd/MM/yyyy HH:mm}</p>");
            w.Write("<p>Configuração offline. As verificações apontam itens para revisão. As faixas sem mapeamento confirmado aparecem sem canal ou tag.</p>");
            for (int i = 0; i < sheets.Count; i++) w.Write($"<a href='#t{i}'>{WebUtility.HtmlEncode(sheets[i].Title)}</a>");
            for (int i = 0; i < sheets.Count; i++)
            {
                var sheet = sheets[i];
                w.Write($"<h2 id='t{i}'>{WebUtility.HtmlEncode(sheet.Title)} · {sheet.Rows.Count - 1}</h2><section><table>");
                foreach (var row in sheet.Rows)
                {
                    string cell = row == sheet.Rows[0] ? "th" : "td";
                    w.Write("<tr>");
                    foreach (var value in row) w.Write($"<{cell}>{WebUtility.HtmlEncode(value)}</{cell}>");
                    w.Write("</tr>");
                }
                w.Write("</table></section>");
            }
            w.Write("</html>");
        }

        private static void WriteWorkbook(Stream output, List<ReportTable> sheets)
        {
            using var zip = new ZipArchive(output, ZipArchiveMode.Create, true);
            XNamespace x = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XNamespace ct = "http://schemas.openxmlformats.org/package/2006/content-types";
            void Save(string path, XElement root)
            {
                using var stream = zip.CreateEntry(path).Open();
                root.Save(stream, SaveOptions.DisableFormatting);
            }
            XElement Link(string id, string type, string path) => new XElement(rel + "Relationship",
                new XAttribute("Id", id), new XAttribute("Type", r.NamespaceName + "/" + type), new XAttribute("Target", path));
            XElement Part(string path, string type) => new XElement(ct + "Override", new XAttribute("PartName", "/xl/" + path),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml." + type + "+xml"));
            var content = new XElement(ct + "Types", new XElement(ct + "Default", new XAttribute("Extension", "rels"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")), Part("workbook.xml", "sheet.main"), Part("styles.xml", "styles"));
            Save("_rels/.rels", new XElement(rel + "Relationships", Link("rId1", "officeDocument", "xl/workbook.xml")));
            var links = new XElement(rel + "Relationships", Link("styles", "styles", "styles.xml"));
            var list = new XElement(x + "sheets");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Save("xl/styles.xml", XElement.Parse(@"<styleSheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'>
<fonts count='2'><font><sz val='11'/><name val='Calibri'/></font><font><b/><color rgb='FFFFFFFF'/><sz val='11'/><name val='Calibri'/></font></fonts>
<fills count='3'><fill><patternFill patternType='none'/></fill><fill><patternFill patternType='gray125'/></fill><fill><patternFill patternType='solid'><fgColor rgb='FF153D54'/></patternFill></fill></fills>
<borders count='1'><border/></borders><cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs>
<cellXfs count='2'><xf numFmtId='0' fontId='0' fillId='0' borderId='0' xfId='0'/><xf numFmtId='0' fontId='1' fillId='2' borderId='0' xfId='0' applyFont='1' applyFill='1'/></cellXfs>
<cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles></styleSheet>"));
            int i = 0;
            foreach (var table in sheets)
            {
                ++i;
                string id = "rId" + i, path = $"worksheets/sheet{i}.xml";
                string title = Regex.Replace(table.Title, @"[\[\]:?*/\\]", "_").Trim('\'');
                if (title.Length == 0) title = "PLC";
                var name = title.Substring(0, Math.Min(31, title.Length)).TrimEnd('\'');
                for (int n = 2; !names.Add(name); n++) name = title.Substring(0, Math.Min(24, title.Length)) + "_" + n;
                list.Add(new XElement(x + "sheet", new XAttribute("name", name), new XAttribute("sheetId", i), new XAttribute(r + "id", id)));
                links.Add(Link(id, "worksheet", path));
                content.Add(Part(path, "worksheet"));
                var data = new XElement(x + "sheetData");
                var cols = new XElement(x + "cols");
                int width = table.Rows[0].Length;
                for (int j = 0; j < width; j++)
                    cols.Add(new XElement(x + "col", new XAttribute("min", j + 1), new XAttribute("max", j + 1),
                        new XAttribute("width", Math.Min(60, table.Rows.Max(row => row[j]?.Length ?? 0) + 6)), new XAttribute("customWidth", 1)));
                for (int k = 0; k < table.Rows.Count; k++)
                {
                    var row = new XElement(x + "row", new XAttribute("r", k + 1));
                    for (int j = 0; j < width; j++)
                    {
                        string value = table.Rows[k][j] ?? "";
                        if (value.Length > 32767) throw new InvalidOperationException("Excel cell exceeds 32767 characters.");
                        row.Add(new XElement(x + "c", new XAttribute("r", $"{(char)('A' + j)}{k + 1}"), new XAttribute("t", "inlineStr"),
                            new XAttribute("s", k == 0 ? 1 : 0), new XElement(x + "is", new XElement(x + "t", value))));
                    }
                    data.Add(row);
                }
                Save("xl/" + path, new XElement(x + "worksheet",
                    new XElement(x + "sheetViews", new XElement(x + "sheetView", new XAttribute("workbookViewId", 0),
                        new XElement(x + "pane", new XAttribute("ySplit", 1), new XAttribute("topLeftCell", "A2"), new XAttribute("state", "frozen")))),
                    cols, data, new XElement(x + "autoFilter", new XAttribute("ref", $"A1:{(char)('A' + width - 1)}{table.Rows.Count}"))));
            }
            Save("xl/workbook.xml", new XElement(x + "workbook", new XAttribute(XNamespace.Xmlns + "r", r), list));
            Save("xl/_rels/workbook.xml.rels", links);
            Save("[Content_Types].xml", content);
        }
    }
}
