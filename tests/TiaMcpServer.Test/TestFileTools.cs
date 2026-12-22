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
