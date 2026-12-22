using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TiaMcpServer.Siemens
{
    internal static class PlcDesign
    {
        internal static List<(string Name, string Extension, string Source)> Structures(List<EngineeringRow> rows)
        {
            if (rows.Count == 0 || rows.Any(r => r.Sheet != "DBs" && r.Sheet != "UDTs"))
                throw new ArgumentException("Supply only DBs and UDTs data.");
            var comparer = StringComparer.OrdinalIgnoreCase;
            var groups = rows.GroupBy(r => r.Identifier(0), comparer).ToDictionary(g => g.Key, comparer);
            var primitive = new[] { "Bool", "Int", "DInt", "UInt", "UDInt", "Real" };
            var output = new List<(string, string, string)>();
            var active = new HashSet<string>(comparer);
            var done = new HashSet<string>(comparer);
            void Add(string name)
            {
                if (done.Contains(name)) return;
                var fields = groups[name];
                var first = fields.First();
                if (!active.Add(name) || active.Count > 16 || primitive.Contains(name, comparer))
                    throw first.Error("Circular, too deeply nested or reserved type: " + name);
                bool udt = first.Sheet == "UDTs";
                var body = new StringBuilder();
                var seen = new HashSet<string>(comparer);
                foreach (var r in fields)
                {
                    var field = r.Identifier(1);
                    if (r.Sheet != first.Sheet || r[0] != name || !seen.Add(field))
                        throw r.Error("Conflicting object or duplicate field.");
                    var type = primitive.FirstOrDefault(t => comparer.Equals(t, r[2]));
                    var value = udt ? "" : r[3];
                    if (type == null)
                    {
                        if (!groups.TryGetValue(r[2], out var nested) || nested.First().Sheet != "UDTs" || value != "")
                            throw r.Error("Expected a workbook UDT with blank initial value.");
                        Add(nested.Key);
                        type = "\"" + nested.Key + "\"";
                    }
                    else if (value != "")
                    {
                        if (type == "Bool")
                        {
                            if (!bool.TryParse(value, out var flag)) throw r.Error("Use TRUE or FALSE.");
                            value = flag ? "TRUE" : "FALSE";
                        }
                        else if (type == "Real")
                            value = ((float)r.Number(3)).ToString("0.00000000E+00", CultureInfo.InvariantCulture);
                        else
                        {
                            if (!long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)
                                || (type == "Int" && (n < short.MinValue || n > short.MaxValue))
                                || (type == "DInt" && (n < int.MinValue || n > int.MaxValue))
                                || (type == "UInt" && (n < 0 || n > ushort.MaxValue))
                                || (type == "UDInt" && (n < 0 || n > uint.MaxValue)))
                                throw r.Error("Invalid initial value for " + type);
                            value = n.ToString(CultureInfo.InvariantCulture);
                        }
                        value = " := " + value;
                    }
                    body.AppendLine($"    \"{field}\" : {type}{value};");
                }
                output.Add(udt
                    ? (name, ".udt", $"TYPE \"{name}\"\nVERSION : 0.1\n STRUCT\n{body} END_STRUCT;\nEND_TYPE")
                    : (name, ".db", $"DATA_BLOCK \"{name}\"\n{{ S7_Optimized_Access := 'TRUE' }}\nVERSION : 0.1\n VAR\n{body} END_VAR\nBEGIN\nEND_DATA_BLOCK"));
                active.Remove(name);
                done.Add(name);
            }
            foreach (var name in groups.Keys) Add(name);
            return output;
        }

        internal static string Valve(string name, int openMs, int closeMs)
        {
            if (!Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_]{0,47}\z") ||
                openMs < 1 || closeMs < 1 || Math.Max(openMs, closeMs) > 3600000)
                throw new ArgumentException("Invalid FB name or timeout outside 1..3600000 ms.");
            return $@"FUNCTION_BLOCK ""{name}""
{{ S7_Optimized_Access := 'TRUE' }}
VERSION : 0.1
VAR_INPUT
    RequestOpen, RequestClose, Permit, StopMotion, ResetFault : Bool;
    AtOpen, AtClosed : Bool;
    CycleMs : DInt;
END_VAR
VAR_OUTPUT
    DriveOpen, DriveClose : Bool;
    FaultCode : Int;
END_VAR
VAR
    PrevOpen, PrevClose : Bool := TRUE;
    Motion, FaultMemory : Int;
    ElapsedMs : DInt;
END_VAR
BEGIN
    IF #ResetFault AND NOT #RequestOpen AND NOT #RequestClose THEN
        #FaultMemory := 0;
        #Motion := 0;
    END_IF;
    IF #FaultMemory = 0 THEN
        IF #AtOpen AND #AtClosed THEN
            #FaultMemory := 1;
        ELSIF #RequestOpen AND #RequestClose THEN
            #FaultMemory := 2;
        ELSIF #StopMotion OR NOT #Permit THEN
            #Motion := 0;
        ELSIF (#CycleMs <= 0) OR (#CycleMs > 60000) THEN
            #FaultMemory := 3;
        ELSIF #Motion = 0 THEN
            #ElapsedMs := 0;
            IF #RequestOpen AND NOT #PrevOpen AND NOT #AtOpen THEN
                #Motion := 1;
            ELSIF #RequestClose AND NOT #PrevClose AND NOT #AtClosed THEN
                #Motion := 2;
            END_IF;
        ELSE
            #ElapsedMs := #ElapsedMs + #CycleMs;
            IF ((#Motion = 1) AND #RequestClose) OR ((#Motion = 2) AND #RequestOpen) THEN
                #FaultMemory := 4;
            ELSIF ((#Motion = 1) AND #AtOpen) OR ((#Motion = 2) AND #AtClosed) THEN
                #Motion := 0;
            ELSIF (#Motion = 1) AND (#ElapsedMs >= {openMs}) THEN
                #FaultMemory := 5;
            ELSIF (#Motion = 2) AND (#ElapsedMs >= {closeMs}) THEN
                #FaultMemory := 6;
            END_IF;
        END_IF;
    END_IF;
    IF #FaultMemory <> 0 THEN
        #Motion := 0;
    END_IF;
    #FaultCode := #FaultMemory;
    #DriveOpen := #Motion = 1;
    #DriveClose := #Motion = 2;
    #PrevOpen := #RequestOpen;
    #PrevClose := #RequestClose;
END_FUNCTION_BLOCK";
        }
    }
}
