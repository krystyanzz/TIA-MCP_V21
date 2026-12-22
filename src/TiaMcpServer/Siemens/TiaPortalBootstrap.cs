using Siemens.Engineering;
using System;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    internal static class TiaPortalBootstrap
    {
        public static object AttachToProcess(int processId)
        {
            var process = TiaPortal.GetProcesses().SingleOrDefault(candidate => candidate.Id == processId);
            if (process == null)
            {
                throw new InvalidOperationException($"TIA Portal process {processId} was not found.");
            }

            return process.Attach();
        }
    }
}
