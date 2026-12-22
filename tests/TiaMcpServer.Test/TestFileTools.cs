using System.IO;
using System.Linq;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Test
{
    // Pure tests: none of them connects to TIA Portal.
    [TestClass]
    public sealed class TestFileTools
    {
        [TestMethod]
        public void PlcTags_ReadPortugueseColumnsAndNormalizeAddresses()
        {
            var tag = PlcFiles.ParseTags("Tabela;Nome;Tipo;Endereco\nT;A;Int;mw10").Single();

            Assert.AreEqual(("T", "A", "Int", "%MW10", ""), (tag.Table, tag.Name, tag.DataType, tag.Address, tag.Comment));
        }

        [TestMethod]
        public void PlcTags_WrittenFileReadsBackUnchanged()
        {
            var tag = new PlcTagRow { Table = "T", Name = "A", DataType = "Bool", Address = "%M0.0", Comment = "liga; \"B1\"" };

            Assert.AreEqual(tag.Comment, PlcFiles.ParseTags(PlcFiles.FormatTags(new[] { tag })).Single().Comment);
        }

        [TestMethod]
        [DataRow("Name;Foo\nA;1")]
        [DataRow("Name\nA\na")]
        [DataRow("Name;Table\n;T")]
        public void PlcTags_RejectBadFiles(string csv) => Assert.ThrowsException<InvalidDataException>(() => PlcFiles.ParseTags(csv));

        [TestMethod]
        public void TypeIdentifier_SplitsArticleAndFirmware()
        {
            Assert.AreEqual(("6ES7 515-2AM01-0AB0", "V2.9"), PlcFiles.SplitTypeIdentifier("OrderNumber:6ES7 515-2AM01-0AB0/V2.9"));
            Assert.AreEqual(("6ES7 590-1AB60-0AA0", ""), PlcFiles.SplitTypeIdentifier("OrderNumber:6ES7 590-1AB60-0AA0"));
        }

        [TestMethod]
        [DataRow(@"..\zzEsc")]
        [DataRow("../x")]
        [DataRow("..")]
        [DataRow(@"C:\Windows\x")]
        [DataRow(@"\\server\share\x")]
        [DataRow("a. ")]
        public void ExportPath_KeepsProjectNamesInsideTheChosenFolder(string name)
        {
            var root = Path.Combine(Path.GetTempPath(), "export");

            var file = Path.GetFullPath(PlcFiles.ExportPath(root, "", name, ".xml"));
            var folder = Path.GetFullPath(PlcFiles.ExportDirectory(root, "Program blocks/" + name));

            Assert.AreEqual(root, Path.GetDirectoryName(file));
            StringAssert.StartsWith(folder, Path.Combine(root, "Program blocks") + Path.DirectorySeparatorChar);
        }

        [TestMethod]
        public void SafeFileName_KeepsNormalNamesAndSeparatesEncodedOnes()
        {
            Assert.AreEqual("Motor (2).v1", PlcFiles.SafeFileName("Motor (2).v1"));
            Assert.AreNotEqual(PlcFiles.SafeFileName(@"a\b"), PlcFiles.SafeFileName("a_b"));
        }

        [TestMethod]
        [DataRow(@"C:\x\poc.cmd")]
        [DataRow(@"C:\x\tags")]
        [DataRow(@"C:\x\tags.csv.bat")]
        [DataRow(@"C:\x\poc.cmd:tags.csv")]
        public void RequireExtension_RejectsOtherFiles(string path)
        {
            var refused = false;
            try { PlcFiles.RequireExtension(path, ".csv"); }
            catch (System.Exception ex) when (ex is System.ArgumentException || ex is System.NotSupportedException) { refused = true; }

            Assert.IsTrue(refused, path);
        }

        [TestMethod]
        public void ReplaceInDirectory_HandsTiaAnAbsoluteFolderAndKeepsTheFiles()
        {
            var target = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                var printed = SafeExport.ReplaceInDirectory(target, folder =>
                {
                    File.WriteAllText(Path.Combine(folder.FullName, "Main.s7dcl"), "x");
                    return folder.ToString();
                });

                Assert.IsTrue(Path.IsPathRooted(printed), printed);
                CollectionAssert.AreEqual(new[] { "Main.s7dcl" }, Directory.GetFileSystemEntries(target).Select(Path.GetFileName).ToArray());
            }
            finally { Directory.Delete(target, true); }
        }

        private static ExportFolder Export(string root, string plc, params (string File, string Text)[] files)
        {
            var folder = ExportFolder.Open(root, plc);
            foreach (var (file, text) in files) folder.Write(file, target => File.WriteAllText(target.FullName, text));
            folder.Finish(files.Select(f => f.File.Substring(0, f.File.LastIndexOf('.'))).ToList());
            return folder;
        }

        private static void InTempFolder(System.Action<string> test)
        {
            var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try { test(root); }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [TestMethod]
        public void ExportFolder_RemovesOnlyUntouchedFilesOfDeletedObjects() => InTempFolder(root =>
        {
            Export(root, "P/PLC_1", ("Blocks/A.scl", "a"), ("Blocks/B.scl", "b"), ("Blocks/C.scl", "c"));
            File.WriteAllText(Path.Combine(root, "Blocks", "C.scl"), "edited");

            var folder = Export(root, "P/PLC_1", ("Blocks/A.scl", "a"));

            CollectionAssert.AreEqual(new[] { "Blocks/B.scl" }, folder.Removed);
            CollectionAssert.AreEqual(new[] { "Blocks/C.scl" }, folder.Kept);
            Assert.AreEqual("edited", File.ReadAllText(Path.Combine(root, "Blocks", "C.scl")));
        });

        [TestMethod]
        public void ExportFolder_BacksUpEditedFilesButNotPlcChanges() => InTempFolder(root =>
        {
            Export(root, "P/PLC_1", ("A.scl", "one\r\n"), ("B.scl", "one"));
            File.WriteAllText(Path.Combine(root, "A.scl"), "one\n");   // only line endings, as after a checkout
            Assert.AreEqual(0, Export(root, "P/PLC_1", ("A.scl", "two"), ("B.scl", "two")).BackedUp.Count);

            File.WriteAllText(Path.Combine(root, "A.scl"), "mine");
            var folder = Export(root, "P/PLC_1", ("A.scl", "three"), ("B.scl", "two"));

            CollectionAssert.AreEqual(new[] { "A.scl.bak" }, folder.BackedUp);
            Assert.AreEqual("mine", File.ReadAllText(Path.Combine(root, "A.scl.bak")));
            Assert.AreEqual("three", File.ReadAllText(Path.Combine(root, "A.scl")));
        });

        [TestMethod]
        public void ExportFolder_RefusesAnotherPlcAndTrustsNoHashInTheOldManifest() => InTempFolder(root =>
        {
            Export(root, "P/PLC_1", ("A.scl", "a"));
            Assert.ThrowsException<System.InvalidOperationException>(() => ExportFolder.Open(root, "P/PLC_2"));

            File.WriteAllText(Path.Combine(root, ExportFolder.ManifestName), "[\"A.scl\"]");
            var folder = Export(root, "P/PLC_2", ("B.scl", "b"));

            CollectionAssert.AreEqual(new[] { "A.scl" }, folder.Kept);
            Assert.IsTrue(File.Exists(Path.Combine(root, "A.scl")));
        });

        [TestMethod]
        public void SclDeclarations_FollowsTheNameToTheNextLine()
        {
            var source = "FUNCTION_BLOCK\r\n// note\r\n\"Valve\"\r\nVAR\r\n  s : String := 'FUNCTION x';\r\n  \"TYPE\" : Int;\r\n  Type : Int;\r\n" +
                "END_VAR\r\nBEGIN\r\n  /* FUNCTION y */ #Function := 1;\r\nEND_FUNCTION_BLOCK TYPE udtB\r\nEND_TYPE";

            CollectionAssert.AreEqual(new[] { "Valve", "udtB" }, SclDeclarations.Names(source));
        }

        [TestMethod]
        public void StaleFiles_RemovesDeletedObjectsAndKeepsFailedOnes()
        {
            var stale = PlcFiles.StaleFiles(
                new[] { "Blocks/Gone.scl", "Blocks/Failed.scl", "Blocks/Changed.xml", "Blocks/Same.scl" },
                new[] { "Blocks/Changed.scl", "Blocks/Same.scl" },
                new[] { "Blocks/Failed", "Blocks/Changed", "Blocks/Same" });

            CollectionAssert.AreEquivalent(new[] { "Blocks/Gone.scl", "Blocks/Changed.xml" }, stale);
        }

        [TestMethod]
        [DataRow("Motor", "\"Motor\"")]
        [DataRow("DB.Run", "\"DB\".Run")]
        [DataRow("\"DB\".Run", "\"DB\".Run")]
        [DataRow("%MW2", "%MW2")]
        public void WatchEntry_QuotesSymbolicNames(string entry, string expected) => Assert.AreEqual(expected, PlcFiles.WatchEntry(entry));

        [TestMethod]
        public void WatchTableXml_SeparatesAddressesFromNames()
        {
            var xml = PlcFiles.WatchTableXml("W", new[] { "Motor", "%M0.0" }, 21).ToString();

            StringAssert.Contains(xml, "<Name>\"Motor\"</Name>");
            StringAssert.Contains(xml, "<Address>%M0.0</Address>");
            Assert.IsFalse(xml.Contains("Modify"));
        }
    }
}
