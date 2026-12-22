using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TiaMcpServer.Siemens
{
    public static class Csv
    {
        // Header row plus records; ";" (Excel pt-BR) or "," as separator, quotes escape both.
        public static List<Dictionary<string, string>> Parse(string text)
        {
            var rows = Split((text ?? "").TrimStart('\uFEFF'));
            if (rows.Count == 0) throw new InvalidDataException("The CSV file is empty.");
            var header = rows[0].Select(h => h.Trim()).ToList();
            return rows.Skip(1).Where(row => row.Any(cell => cell.Trim().Length > 0)).Select((row, index) =>
            {
                if (row.Count > header.Count) throw new InvalidDataException($"CSV line {index + 2} has more cells than the header.");
                return header.Select((name, i) => (name, value: i < row.Count ? row[i].Trim() : ""))
                    .ToDictionary(x => x.name, x => x.value, StringComparer.OrdinalIgnoreCase);
            }).ToList();
        }

        private static List<List<string>> Split(string text)
        {
            var firstLine = text.Split('\n')[0];
            var separator = firstLine.Count(c => c == ';') >= firstLine.Count(c => c == ',') ? ';' : ',';
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            var quoted = false;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (quoted)
                {
                    if (c != '"') cell.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == separator) { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n') { row.Add(cell.ToString()); cell.Clear(); rows.Add(row); row = new List<string>(); }
                else if (c != '\r') cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
            return rows;
        }
    }
}
