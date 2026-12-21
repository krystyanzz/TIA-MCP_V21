using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TiaMcpServer.Siemens
{
    internal sealed class EngineeringRow
    {
        public string Sheet { get; }
        public int Row { get; }
        public string[] Cells { get; }
        public string this[int i] => Cells[i];
        public EngineeringRow(string sheet, int row, string[] cells)
        {
            Sheet = sheet;
            Row = row;
            Cells = cells;
        }

        public Exception Error(string detail) => new InvalidDataException($"{Sheet}!{Row}: {detail}");
        public string Identifier(int index)
        {
            if (!Regex.IsMatch(this[index], @"\A[A-Za-z][A-Za-z0-9_]{0,47}\z"))
                throw Error("Invalid identifier: " + this[index]);
            return this[index];
        }

        public double Number(int index)
        {
            if (!double.TryParse(this[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
                || double.IsNaN(n) || double.IsInfinity(n) || Math.Abs(n) > 1e30)
                throw Error("Invalid number: " + this[index]);
            return n;
        }

        public uint Integer(int index, uint max)
        {
            if (!uint.TryParse(this[index], out var n) || n == 0 || n > max)
                throw Error($"Expected an integer from 1 to {max}.");
            return n;
        }
    }

    internal static class EngineeringBook
    {
        private static readonly Dictionary<string, string> Schema = new Dictionary<string, string>
        {
            ["TagsPLC"] = "Nome|Tipo|Endereco",
            ["TagsHMI"] = "Nome|Tipo|TagPLC|Conexao",
            ["Escalas"] = "Nome|MinBruto|MaxBruto|MinEng|MaxEng|Unidade|Saturar",
            ["Alarmes"] = "Nome|Tag|Tipo|Limite|Classe|Texto|Histerese",
            ["Tendencias"] = "Tela|Historico|Tag|Ciclo|Dias|Min|Max|Unidade",
            ["Equipamentos"] = "Nome|Tipo|TempoMs",
            ["Matriz"] = "Bloco|Causa|Efeito|Estado",
            ["UDTs"] = "Nome|Campo|Tipo",
            ["DBs"] = "Nome|Campo|Tipo|ValorInicial",
        };

        public static List<EngineeringRow> Read(string path, bool structures = false)
        {
            if (!Path.IsPathRooted(path) || !path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Provide an absolute local .xlsx path.");
            using var stream = File.OpenRead(path);
            if (stream.Length > 12 * 1024 * 1024) throw new InvalidDataException("Workbook exceeds 12 MiB.");
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            if (zip.Entries.Count > 512 || zip.Entries.Sum(e => e.Length) > 32 * 1024 * 1024)
                throw new InvalidDataException("Workbook exceeds decompression budget.");
            XElement Part(string name)
            {
                using var input = (zip.GetEntry(name) ?? throw new InvalidDataException("Missing " + name)).Open();
                using var reader = XmlReader.Create(input, new XmlReaderSettings
                    { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16000000 });
                return XElement.Load(reader);
            }
            XNamespace x = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            string Text(XElement cell) => string.Concat(cell.Descendants(x + "t").Select(t => t.Value));
            var shared = zip.GetEntry("xl/sharedStrings.xml") == null ? Array.Empty<string>() :
                Part("xl/sharedStrings.xml").Elements(x + "si").Select(Text).ToArray();
            var targets = Part("xl/_rels/workbook.xml.rels").Elements()
                .ToDictionary(n => (string)n.Attribute("Id")!, n => (string)n.Attribute("Target")!);
            var result = new List<EngineeringRow>();
            var seen = new HashSet<string>();
            foreach (var sheet in Part("xl/workbook.xml").Descendants(x + "sheet"))
            {
                string name = (string)sheet.Attribute("name")!;
                if (!Schema.TryGetValue(name, out var header) || !seen.Add(name))
                    throw new InvalidDataException($"Unknown or duplicate worksheet {name}. DB and UDT imports are not supported.");
                string target = targets[(string)sheet.Attribute(rel + "id")!];
                var xml = Part(target.StartsWith("/") ? target.Substring(1) : "xl/" + target);
                int last = 0;
                foreach (var row in xml.Descendants(x + "row"))
                {
                    int index = (int)row.Attribute("r")!;
                    if (index <= last || (last == 0 && index != 1)) throw new InvalidDataException($"{name}!{index}: row order");
                    last = index;
                    var cells = Enumerable.Repeat("", header.Split('|').Length).ToArray();
                    var columns = new HashSet<int>();
                    foreach (var cell in row.Elements(x + "c"))
                    {
                        string id = (string)cell.Attribute("r")!;
                        string type = (string?)cell.Attribute("t") ?? "n";
                        if (cell.Element(x + "f") != null || type == "e") throw new InvalidDataException($"{name}!{id}: formula or error");
                        string value = type == "inlineStr" ? Text(cell) : cell.Element(x + "v")?.Value ?? "";
                        if (type == "s")
                        {
                            if (!int.TryParse(value, out int key) || key < 0 || key >= shared.Length)
                                throw new InvalidDataException($"{name}!{id}: invalid shared string");
                            value = shared[key];
                        }
                        if (value.Length == 0) continue;
                        int col = id[0] - 'A';
                        if (col < 0 || col >= cells.Length || id.Substring(1) != index.ToString() || !columns.Add(col) || value.Length > 512)
                            throw new InvalidDataException($"{name}!{id}: invalid cell or unexpected column");
                        cells[col] = value.Trim();
                        if (cells[col].StartsWith("=")) throw new InvalidDataException($"{name}!{id}: formula text");
                    }
                    if (index == 1)
                    {
                        if (string.Join("|", cells) != header) throw new InvalidDataException($"{name}!1: expected {header}");
                    }
                    else if (cells.Any(c => c.Length != 0))
                    {
                        if (!structures && (name == "DBs" || name == "UDTs"))
                            throw new InvalidDataException($"{name}!{index}: use GeneratePlcDataBlocks.");
                        result.Add(new EngineeringRow(name, index, cells));
                    }
                    if (result.Count > 1500) throw new InvalidDataException("Maximum 1500 data rows.");
                }
                if (last == 0) throw new InvalidDataException($"{name}!1: missing header");
            }
            return result;
        }
    }
}
