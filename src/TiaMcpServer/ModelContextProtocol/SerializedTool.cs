using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
            var problem = ToolArguments.Problem(ProtocolTool.InputSchema, request.Params?.Arguments?.Keys);
            if (problem != null)
            {
                return new ValueTask<CallToolResult>(Error($"{ProtocolTool.Name}: {problem}"));
            }

            return new ValueTask<CallToolResult>(_gate.RunAsync(() => Run(request, cancellationToken), cancellationToken));
        }

        private async Task<CallToolResult> Run(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken)
        {
            var writes = ProtocolTool.Annotations?.ReadOnlyHint != true;
            var watch = Stopwatch.StartNew();
            var failed = true;
            try
            {
                var result = await _inner.InvokeAsync(request, cancellationToken).ConfigureAwait(false);
                failed = result.IsError == true;

                // The SDK hides the cause when the argument values cannot be converted.
                if (failed && result.Content.Count == 1 && result.Content[0] is TextContentBlock text &&
                    text.Text == $"An error occurred invoking '{ProtocolTool.Name}'.")
                {
                    text.Text += " Check the argument types: " + ToolArguments.Describe(ProtocolTool.InputSchema) + ".";
                }

                return result;
            }
            finally
            {
                if (writes) McpServer.Portal?.ClearLookupCache();
                McpServer.Logger?.LogInformation("Tool {Tool} {Outcome} in {Milliseconds} ms ({Kind})",
                    ProtocolTool.Name, failed ? "failed" : "succeeded", watch.ElapsedMilliseconds, writes ? "write" : "read");
            }
        }

        private static CallToolResult Error(string message) => new CallToolResult
        {
            IsError = true,
            Content = new List<ContentBlock> { new TextContentBlock { Text = message } }
        };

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
