using System;
using System.Threading;
using System.Threading.Tasks;

namespace TiaMcpServer.ModelContextProtocol
{
    // The SDK handles requests concurrently and Openness work must not overlap.
    public sealed class ToolCallGate
    {
        private readonly SemaphoreSlim _slot = new SemaphoreSlim(1, 1);

        public async Task<T> RunAsync<T>(Func<Task<T>> call, CancellationToken cancellationToken)
        {
            // A call cancelled while waiting never starts.
            await _slot.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await call().ConfigureAwait(false);
            }
            finally
            {
                _slot.Release();
            }
        }
    }
}
