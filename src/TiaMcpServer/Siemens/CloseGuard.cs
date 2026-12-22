using System;

namespace TiaMcpServer.Siemens
{
    public sealed class UnsavedChangesException : InvalidOperationException
    {
        public UnsavedChangesException()
            : base("The project has unsaved changes. Call SaveProject first, or pass discardChanges=true to CloseProject to throw them away.")
        {
        }
    }

    public static class CloseGuard
    {
        public static void EnsureCanClose(bool isModified, bool discardChanges)
        {
            if (isModified && !discardChanges)
            {
                throw new UnsavedChangesException();
            }
        }
    }
}
