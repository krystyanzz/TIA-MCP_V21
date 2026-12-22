using System;
using System.IO;
using System.Linq;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Test
{
    [TestClass]
    [DoNotParallelize]
    public sealed class TestOpenBackup
    {
        [TestMethod]
        public void TargetedPortal_ExposesExpectedOpenProject()
        {
            var processIdText = Environment.GetEnvironmentVariable("TIA_MCP_PORTAL_PROCESS_ID");
            var expectedProjectPath = Environment.GetEnvironmentVariable("TIA_MCP_EXPECTED_PROJECT_PATH");

            Assert.IsTrue(int.TryParse(processIdText, out var processId) && processId > 0,
                "TIA_MCP_PORTAL_PROCESS_ID must contain a positive process id.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(expectedProjectPath),
                "TIA_MCP_EXPECTED_PROJECT_PATH must contain the exact open .ap21 path.");

            var expectedFullPath = Path.GetFullPath(expectedProjectPath!);

            Openness.Initialize();
            var portal = new Portal();

            try
            {
                var advertisedProcess = portal.GetPortalProcesses()
                    .SingleOrDefault(process => process.Id == processId);

                Assert.IsNotNull(advertisedProcess, $"TIA Portal process {processId} was not advertised by Openness.");
                Assert.IsFalse(string.IsNullOrWhiteSpace(advertisedProcess.ProjectPath),
                    $"TIA Portal process {processId} is running but does not advertise an open project.");
                Assert.AreEqual(expectedFullPath, Path.GetFullPath(advertisedProcess.ProjectPath), true,
                    "The selected TIA Portal process does not advertise the expected project.");

                Assert.IsTrue(portal.ConnectPortal(), $"Could not attach to TIA Portal process {processId}.");
                Assert.IsTrue(portal.IsConnected(), "The Portal wrapper did not report an active connection.");
                Assert.AreEqual(expectedFullPath, Path.GetFullPath(portal.CurrentProjectPath!), true,
                    "The attached project path differs from the authorized backup.");
                Assert.IsTrue(portal.ProjectIsValid, "The attached project is not a valid local TIA project.");

                Console.WriteLine($"Verified PID {processId}: {portal.CurrentProjectPath}");
            }
            finally
            {
                portal.DisconnectPortal();
            }
        }
    }
}
