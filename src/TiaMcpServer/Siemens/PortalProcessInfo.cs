using System;
using System.Collections.Generic;

namespace TiaMcpServer.Siemens
{
    public sealed class PortalProcessInfo
    {
        public int Id { get; set; }
        public string Mode { get; set; } = string.Empty;
        public string ExecutablePath { get; set; } = string.Empty;
        public string ProjectPath { get; set; } = string.Empty;
        public IReadOnlyList<PortalSessionInfo> AttachedSessions { get; set; } = Array.Empty<PortalSessionInfo>();
    }

    public sealed class PortalSessionInfo
    {
        public int ProcessId { get; set; }
        public string ProcessPath { get; set; } = string.Empty;
        public DateTime AttachTime { get; set; }
        public string AccessLevel { get; set; } = string.Empty;
        public string TrustAuthority { get; set; } = string.Empty;
    }
}
