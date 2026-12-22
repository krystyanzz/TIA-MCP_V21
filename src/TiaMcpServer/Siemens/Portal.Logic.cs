using Siemens.Engineering;
using Siemens.Engineering.SW.Blocks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        // Only local Boolean parameters. No absolute operands, OB calls or physical outputs.
        public object BuildBooleanFunction(string expectedProjectPath, string softwarePath, string blockName,
            string language, string[] conditions, bool apply)
        {
            RequireHardwareProject(expectedProjectPath);
            bool fbd = language == "FBD";
            bool graphical = fbd || language == "LAD";
            if (!graphical && language != "SCL") throw new ArgumentException("Select LAD, FBD or SCL.");
            if (conditions == null || conditions.Length < 1 || conditions.Length > 32 || conditions.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Provide 1 to 32 names, optionally prefixed with ! for negation.");
            var groups = conditions.Select(c => fbd ? c.Split('|') : new[] { c }).ToArray();
            conditions = groups.SelectMany(g => g).ToArray();
            if (fbd && (conditions.Length < 2 || conditions.Length > 32))
                throw new ArgumentException("FBD requires 2 to 32 inputs across all groups.");
            var inputs = conditions.Select(x => x.StartsWith("!") ? x.Substring(1) : x).ToArray();
            var identifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ResultOk", "Ret_Val", "EN", "ENO" };
            foreach (var name in inputs.Concat(new[] { blockName }))
                if (string.IsNullOrEmpty(name) || !Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_]{0,63}\z") || !identifiers.Add(name))
                    throw new ArgumentException("Invalid, duplicate or reserved identifier: " + name);
            var plc = GetPlcSoftware(softwarePath) ?? throw new ArgumentException("PLC not found.");
            bool Exists(PlcBlockGroup g) => g.Blocks.Any(b => string.Equals(b.Name, blockName, StringComparison.OrdinalIgnoreCase)) ||
                g.Groups.Any(child => Exists(child));
            if (Exists(plc.BlockGroup)) throw new InvalidOperationException("Block already exists.");
            var occupied = new HashSet<int>();
            void CollectNumbers(PlcBlockGroup group)
            {
                foreach (var block in group.Blocks)
                    if (block is FC) occupied.Add(block.Number);
                foreach (var child in group.Groups) CollectNumbers(child);
            }
            if (graphical) CollectNumbers(plc.BlockGroup);
            int number = Enumerable.Range(1, 65535).First(n => !occupied.Contains(n));
            string Term(string term) => term.StartsWith("!") ? "NOT #" + term.Substring(1) : "#" + term;
            var expression = string.Join(" AND ", groups.Select(g => g.Length == 1
                ? Term(g[0]) : "(" + string.Join(" OR ", g.Select(Term)) + ")"));
            string content = graphical ? MakeGraphicalFc(blockName, conditions, inputs, number, language, groups) :
                $"FUNCTION \"{blockName}\" : Void\r\nVERSION : 0.1\r\nVAR_INPUT\r\n" +
                string.Concat(inputs.Select(n => $"   {n} : Bool;\r\n")) +
                $"END_VAR\r\nVAR_OUTPUT\r\n   ResultOk : Bool;\r\nEND_VAR\r\nBEGIN\r\n   #ResultOk := {expression};\r\nEND_FUNCTION\r\n";
            if (!apply) return new { blockName, language, expression, content, changed = false };
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + (graphical ? ".xml" : ".scl"));
            try
            {
                File.WriteAllText(file, content, new UTF8Encoding(true));
                RequireHardwareProject(expectedProjectPath);
                if (Exists(plc.BlockGroup)) throw new InvalidOperationException("Block name now occupied.");
                return InTransaction<object>("Create boolean FC", () =>
                {
                    if (graphical) plc.BlockGroup.Blocks.Import(new FileInfo(file), ImportOptions.None);
                    else GeneratePlcBlocksFromScl(softwarePath, "MCP_" + blockName, file);
                    var result = plc.BlockGroup.Blocks.Find(blockName);
                    if (result == null || result.ProgrammingLanguage.ToString() != language)
                        throw new InvalidOperationException("Readback failed; nothing was created.");
                    return new { blockName, language, expression, result.Number, changed = true, saved = false };
                });
            }
            finally { if (File.Exists(file)) File.Delete(file); }
        }

        private static string MakeGraphicalFc(string name, string[] conditions, string[] inputs, int number, string language, string[][] groups)
        {
            XNamespace f = "http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v5";
            XNamespace s = "http://www.siemens.com/automation/Openness/SW/Interface/v5";
            XElement Member(string id) => new XElement(s + "Member", new XAttribute("Name", id), new XAttribute("Datatype", "Bool"));
            XElement Section(string id, params object[] children) => new XElement(s + "Section", new XAttribute("Name", id), children);
            var sections = new XElement(s + "Sections", Section("Input", inputs.Select(Member)), Section("Output", Member("ResultOk")),
                Section("InOut"), Section("Temp"), Section("Constant"), Section("Return",
                    new XElement(s + "Member", new XAttribute("Name", "Ret_Val"), new XAttribute("Datatype", "Void"))));
            int uid = 20;
            var parts = new XElement(f + "Parts");
            var wires = new XElement(f + "Wires");
            XElement Pin(int id, string pin) => new XElement(f + "NameCon", new XAttribute("UId", id), new XAttribute("Name", pin));
            void Wire(XElement from, XElement to) => wires.Add(new XElement(f + "Wire", new XAttribute("UId", uid++), from, to));
            if (language == "FBD")
            {
                XElement Operand(string variable)
                {
                    int id = uid++;
                    parts.Add(new XElement(f + "Access", new XAttribute("Scope", "LocalVariable"), new XAttribute("UId", id),
                        new XElement(f + "Symbol", new XElement(f + "Component", new XAttribute("Name", variable)))));
                    return new XElement(f + "IdentCon", new XAttribute("UId", id));
                }

                XElement Gate(string operation, XElement[] sources, string[] terms)
                {
                    int id = uid++;
                    var gate = new XElement(f + "Part", new XAttribute("Name", operation), new XAttribute("UId", id),
                        new XElement(f + "TemplateValue", new XAttribute("Name", "Card"),
                            new XAttribute("Type", "Cardinality"), sources.Length));
                    for (int i = 0; i < sources.Length; i++)
                    {
                        string pin = "in" + (i + 1);
                        if (terms[i].StartsWith("!")) gate.Add(new XElement(f + "Negated", new XAttribute("Name", pin)));
                        Wire(sources[i], Pin(id, pin));
                    }
                    parts.Add(gate);
                    return Pin(id, "out");
                }

                var branches = groups.Select(group =>
                {
                    var values = group.Select(term => Operand(term.TrimStart('!'))).ToArray();
                    return values.Length == 1 ? values[0] : Gate("O", values, group);
                }).ToArray();
                var outputPin = branches.Length == 1 ? branches[0] :
                    Gate("A", branches, groups.Select(g => g.Length == 1 ? g[0] : "").ToArray());
                var target = Operand("ResultOk");
                int coil = uid++;
                parts.Add(new XElement(f + "Part", new XAttribute("Name", "Coil"), new XAttribute("UId", coil)));
                Wire(outputPin, Pin(coil, "in"));
                Wire(target, Pin(coil, "operand"));
            }
            else
            {
                XElement previous = new XElement(f + "Powerrail");
                for (int i = 0; i <= inputs.Length; i++)
                {
                    bool output = i == inputs.Length;
                    int access = uid++, part = uid++;
                    parts.Add(new XElement(f + "Access", new XAttribute("Scope", "LocalVariable"), new XAttribute("UId", access),
                        new XElement(f + "Symbol", new XElement(f + "Component", new XAttribute("Name", output ? "ResultOk" : inputs[i])))));
                    var element = new XElement(f + "Part", new XAttribute("Name", output ? "Coil" : "Contact"), new XAttribute("UId", part));
                    if (!output && conditions[i].StartsWith("!")) element.Add(new XElement(f + "Negated", new XAttribute("Name", "operand")));
                    parts.Add(element);
                    Wire(previous, Pin(part, "in"));
                    Wire(new XElement(f + "IdentCon", new XAttribute("UId", access)), Pin(part, "operand"));
                    previous = Pin(part, "out");
                }
            }
            var net = new XElement(f + "FlgNet", parts, wires);
            return new XElement("Document", new XElement("Engineering", new XAttribute("version", "V21")),
                new XElement("SW.Blocks.FC", new XAttribute("ID", "0"),
                    new XElement("AttributeList", new XElement("Interface", sections), new XElement("MemoryLayout", "Optimized"),
                        new XElement("Name", name), new XElement("Namespace"), new XElement("Number", number), new XElement("ProgrammingLanguage", language)),
                    new XElement("ObjectList", new XElement("SW.Blocks.CompileUnit", new XAttribute("ID", "1"),
                        new XAttribute("CompositionName", "CompileUnits"), new XElement("AttributeList",
                            new XElement("NetworkSource", net), new XElement("ProgrammingLanguage", language)))))).ToString();
        }
    }
}
