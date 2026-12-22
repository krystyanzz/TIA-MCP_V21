using Siemens.Engineering;
using System;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private bool _inTransaction;

        // Groups the writes of one call: they apply together or not at all, and faster than one by one.
        // Nested calls join the outer transaction, which decides whether to keep the changes.
        public T InTransaction<T>(string description, Func<T> work, Func<T, bool>? keep = null)
        {
            if (_inTransaction || _portal == null || !((object?)_project is ITransactionSupport target)) return work();

            using var access = _portal.ExclusiveAccess(description);
            using var transaction = access.Transaction(target, description);
            _inTransaction = true;
            try
            {
                var result = work();
                if (keep == null || keep(result)) transaction.CommitOnDispose();
                return result;
            }
            finally
            {
                _inTransaction = false;
            }
        }
    }
}
