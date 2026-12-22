using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using TiaMcpServer.ModelContextProtocol;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Test
{
    // Pure tests: none of them connects to TIA Portal.
    [TestClass]
    public sealed class TestSafetyFixes
    {
        [TestMethod]
        [DataRow("Valve (2)")]
        [DataRow("valve (2)")]
        public void ExactName_DoesNotTreatNameAsRegex(string requested)
        {
            var names = new[] { "Valve 2", "Valve (2)" };

            Assert.AreEqual("Valve (2)", ExactName.Find(names, requested, n => n));
        }

        [TestMethod]
        [DataRow("Valve.2")]
        [DataRow("Valve")]
        [DataRow(".*")]
        public void ExactName_ReturnsNothingWithoutLiteralMatch(string requested)
        {
            var names = new[] { "Valve 2", "Valve (2)" };

            Assert.IsNull(ExactName.Find(names, requested, n => n));
        }

        [TestMethod]
        public void CloseGuard_RefusesUnsavedChanges()
        {
            Assert.ThrowsException<UnsavedChangesException>(() => CloseGuard.EnsureCanClose(true, false));
        }

        [TestMethod]
        public void CloseGuard_AllowsSavedProjectOrExplicitDiscard()
        {
            CloseGuard.EnsureCanClose(false, false);
            CloseGuard.EnsureCanClose(true, true);
        }

        [TestMethod]
        public void EveryTool_DeclaresReadOrWriteAccess()
        {
            var missing = ToolAttributes()
                .Where(tool => !tool.Value.ContainsKey("ReadOnly") ||
                    (!(bool)tool.Value["ReadOnly"] && !tool.Value.ContainsKey("Destructive")))
                .Select(tool => tool.Key)
                .ToList();

            Assert.AreEqual(0, missing.Count, string.Join(", ", missing));
        }

        [TestMethod]
        public void DestructiveTools_AreNotReadOnly()
        {
            var tools = ToolAttributes();
            foreach (var name in new[] { "DeletePlcBlock", "SaveProject", "CloseProject", "DownloadPlcToSimulation", "ImportBlock" })
            {
                Assert.IsFalse((bool)tools[name]["ReadOnly"], name);
                Assert.IsTrue((bool)tools[name]["Destructive"], name);
            }
        }

        [TestMethod]
        public void ScreenFromPlanTool_IsNotRegistered()
        {
            Assert.IsFalse(ToolAttributes().ContainsKey("CreateUnifiedScreenFromPlan"));
        }

        [TestMethod]
        public async Task ToolCallGate_RunsOneCallAtATime()
        {
            var gate = new ToolCallGate();
            var release = new TaskCompletionSource<bool>();
            var secondStarted = false;

            var first = gate.RunAsync(() => release.Task, CancellationToken.None);
            var second = gate.RunAsync(() => { secondStarted = true; return Task.FromResult(true); }, CancellationToken.None);

            Assert.IsFalse(secondStarted);
            release.SetResult(true);
            await Task.WhenAll(first, second);
            Assert.IsTrue(secondStarted);
        }

        private static Dictionary<string, Dictionary<string, object>> ToolAttributes()
        {
            Type?[] types;
            try
            {
                types = typeof(McpServer).Assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                // Types bound to Siemens assemblies may not load; tool classes are static and do.
                types = ex.Types;
            }

            return types
                .Where(type => type != null && type.Namespace == typeof(McpServer).Namespace)
                .SelectMany(type => type!.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .SelectMany(method => method.GetCustomAttributesData())
                .Where(data => data.AttributeType == typeof(McpServerToolAttribute))
                .Select(data => data.NamedArguments.ToDictionary(a => a.MemberName, a => a.TypedValue.Value!))
                .ToDictionary(arguments => (string)arguments["Name"]);
        }
    }
}
