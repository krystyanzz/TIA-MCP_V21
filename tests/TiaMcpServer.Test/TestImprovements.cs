using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TiaMcpServer.ModelContextProtocol;
using TiaMcpServer.Siemens;
using TiaMcpServer.Siemens.Unified;

namespace TiaMcpServer.Test
{
    // Pure tests: none of them connects to TIA Portal.
    [TestClass]
    public sealed class TestImprovements
    {
        private sealed class Node
        {
            public string Name = "";
            public Node[] Children = Array.Empty<Node>();
        }

        private static Node N(string name, params Node[] children) => new Node { Name = name, Children = children };

        private static List<Node> Find(string path, params Node[] roots) =>
            PathMatcher.Find(path, roots, n => n.Name, n => n.Children);

        [TestMethod]
        public void PathMatcher_KeepsSlashesInsideNames()
        {
            var root = N("S7-1500/ET200MP station_1", N("PLC_1"));

            Assert.AreEqual("PLC_1", Find("S7-1500/ET200MP station_1/PLC_1", root).Single().Name);
        }

        [TestMethod]
        public void PathMatcher_DoesNotReturnTheParentForAnUnknownChild()
        {
            Assert.AreEqual(0, Find("Station/Missing", N("Station", N("PLC"))).Count);
        }

        [TestMethod]
        [DataRow("%I0.0", 'I', 0, 1)]
        [DataRow("%Q4.7", 'Q', 39, 1)]
        [DataRow("%IW64", 'I', 512, 16)]
        [DataRow("%QD10", 'Q', 80, 32)]
        [DataRow("%E1.2", 'I', 10, 1)]
        public void IoAddress_ReadsInputsAndOutputs(string text, char area, int start, int bits)
        {
            Assert.IsTrue(IoAddress.TryParse(text, out var a, out var s, out var b));
            Assert.AreEqual((area, start, bits), (a, s, b));
        }

        [TestMethod]
        [DataRow("%M0.0")]
        [DataRow("%I0")]
        [DataRow("")]
        public void IoAddress_RejectsOtherAddresses(string text) => Assert.IsFalse(IoAddress.TryParse(text, out _, out _, out _));

        [TestMethod]
        public void MappingValue_KeepsMoreThanTwoStates()
        {
            Assert.AreEqual(((object)2, (object)2), MappingValue.Range("2"));
            Assert.AreEqual(((object)3, (object)5), MappingValue.Range("3..5"));
            Assert.AreEqual(((object)1, (object)1), MappingValue.Range("true"));
            Assert.ThrowsException<ArgumentException>(() => MappingValue.Range("aberto"));
            Assert.IsNull(MappingValue.Scalar("#FF0000"));
        }

        [TestMethod]
        public void Csv_HandlesExcelSeparatorQuotesAndShortRows()
        {
            var rows = Csv.Parse("\uFEFFName;DataType;PlcTag\r\nA;Int;\"x;\"\"y\"\"\"\r\nB\r\n\r\n");

            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("x;\"y\"", rows[0]["plctag"]);
            Assert.AreEqual("", rows[1]["DataType"]);
        }

        [TestMethod]
        public void TagFile_RejectsUnknownColumns()
        {
            Assert.ThrowsException<InvalidDataException>(() => UnifiedFiles.Tags("Name;Tipo\nA;Int"));
        }

        [TestMethod]
        public void TagFile_LeavesOmittedDataTypeEmpty()
        {
            Assert.AreEqual("", UnifiedFiles.Tags("Name\nA").Single().DataType);
        }

        [TestMethod]
        public void ToolArguments_NamesMissingAndUnknownArguments()
        {
            var schema = JsonDocument.Parse(
                "{\"type\":\"object\",\"properties\":{\"cpuPath\":{\"type\":\"array\"}},\"required\":[\"cpuPath\"]}").RootElement;

            var problem = ToolArguments.Problem(schema, new[] { "softwarePath" });

            StringAssert.Contains(problem, "Missing required argument(s): cpuPath.");
            StringAssert.Contains(problem, "Unknown argument(s): softwarePath.");
            Assert.IsNull(ToolArguments.Problem(schema, new[] { "cpuPath" }));
        }

        [TestMethod]
        public void SclDeclarations_FindsNamesAndIgnoresComments()
        {
            var source = "// FUNCTION \"Old\"\n(* DATA_BLOCK X *)\nFUNCTION_BLOCK \"My Valve\"\nEND_FUNCTION_BLOCK\n" +
                "TYPE udtA\nEND_TYPE\nFUNCTION \"Sum\" : Void\nEND_FUNCTION";

            CollectionAssert.AreEqual(new[] { "My Valve", "udtA", "Sum" }, SclDeclarations.Names(source));
        }

        [TestMethod]
        public void CompileReport_GroupsMessagesUnderTheirObject()
        {
            var tree = new[] { (Path: "PLC", State: "Error", Text: "", Children: new[] { (Path: "FC1", State: "Error", Text: "Tag x not defined.") }) };

            var report = CompileReport.Build(tree.Select(t => (t.Path, t.State, t.Text, Level: 0)),
                m => m.Path, m => m.State, m => m.Text,
                m => m.Level == 0 ? tree[0].Children.Select(c => (c.Path, c.State, c.Text, Level: 1)) : Enumerable.Empty<(string, string, string, int)>());

            StringAssert.Contains(report, "PLC/FC1\n  [Error] Tag x not defined.");
        }

        [TestMethod]
        public void SafeExport_KeepsTheOldFileWhenExportFails()
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
            try
            {
                var path = Path.Combine(directory.FullName, "Main.xml");
                File.WriteAllText(path, "old");

                Assert.ThrowsException<InvalidOperationException>(() => SafeExport.Replace(path, file =>
                {
                    File.WriteAllText(file.FullName, "partial");
                    throw new InvalidOperationException("TIA failed");
                }));
                Assert.AreEqual("old", File.ReadAllText(path));

                SafeExport.Replace(path, file => File.WriteAllText(file.FullName, "new"));
                Assert.AreEqual("new", File.ReadAllText(path));
                Assert.AreEqual(1, directory.GetFiles().Length);
            }
            finally { directory.Delete(true); }
        }

        [TestMethod]
        public void BulkExport_SeparatesWhatTiaRefusesFromFailures()
        {
            var export = new BulkExport<string>();

            export.AddError("FOB", new Exception("x", new Exception("Error.\n\nThe export of block 'FOB' is not permitted.")));
            export.AddError("FC1", new Exception("disk full"));

            Assert.AreEqual(1, export.Skipped.Count);
            Assert.AreEqual(1, export.Failures.Count);
        }
    }
}
