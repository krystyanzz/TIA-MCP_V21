using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using TiaMcpServer.Models.Unified;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.ModelContextProtocol
{
    public static class UnifiedFiles
    {
        private static readonly string[] TagColumns =
            { "Name", "DataType", "Connection", "PlcTag", "AccessMode", "AcquisitionCycle", "Address", "TagTable" };

        public static List<UnifiedTagSpec> Tags(string csv)
        {
            return Csv.Parse(csv).Select((row, index) =>
            {
                var unknown = row.Keys.Where(k => !TagColumns.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
                if (unknown.Count > 0)
                    throw new InvalidDataException($"Unknown column(s): {string.Join(", ", unknown)}. Accepted: {string.Join(", ", TagColumns)}.");
                string Get(string column) => row.TryGetValue(column, out var value) ? value : "";
                if (Get("Name").Length == 0) throw new InvalidDataException($"CSV line {index + 2} has no Name.");
                return new UnifiedTagSpec
                {
                    Name = Get("Name"), DataType = Get("DataType"), Connection = Get("Connection"), PlcTag = Get("PlcTag"),
                    AccessMode = Get("AccessMode"), AcquisitionCycle = Get("AcquisitionCycle"), Address = Get("Address"),
                    TagTable = Get("TagTable")
                };
            }).ToList();
        }

        public static List<UnifiedShapeSpec> Shapes(string json) =>
            JsonSerializer.Deserialize<List<UnifiedShapeSpec>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("The file must hold a JSON array of shapes.");

        public static string Read(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException($"File not found: {path}");
            return File.ReadAllText(path, Encoding.UTF8);
        }
    }
}
