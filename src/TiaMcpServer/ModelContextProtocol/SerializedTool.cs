using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TiaMcpServer.ModelContextProtocol
{
    internal sealed class SerializedTool : McpServerTool
    {
        private readonly McpServerTool _inner;
        private readonly ToolCallGate _gate;

        private SerializedTool(McpServerTool inner, ToolCallGate gate)
        {
            _inner = inner;
            _gate = gate;
        }

        public override Tool ProtocolTool => _inner.ProtocolTool;

        public override ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request,
            CancellationToken cancellationToken = default)
        {
            return new ValueTask<CallToolResult>(_gate.RunAsync(
                async () => await _inner.InvokeAsync(request, cancellationToken).ConfigureAwait(false),
                cancellationToken));
        }

        public static void WrapAll(McpServerOptions options, ToolCallGate gate)
        {
            var tools = options.Capabilities?.Tools?.ToolCollection;
            if (tools == null)
            {
                return;
            }

            foreach (var tool in tools.ToArray())
            {
                tools.Remove(tool);
                tools.Add(new SerializedTool(tool, gate));
            }
        }
    }
}
