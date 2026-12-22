using System;
using System.Collections.Generic;
using System.IO;

namespace TiaMcpServer.Siemens
{
    // Keeps the previous file until the new export exists.
    public static class SafeExport
    {
        public static void Replace(string path, Action<FileInfo> export)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, Path.GetRandomFileName() + Path.GetExtension(path));
            try
            {
                export(new FileInfo(temporary));
                Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        // For exports that write several files into a folder.
        public static T ReplaceInDirectory<T>(string directory, Func<DirectoryInfo, T> export)
        {
            Directory.CreateDirectory(directory);
            // Not Directory.CreateDirectory: on .NET Framework its result prints as the bare folder name,
            // and TIA Portal refuses it as a relative path.
            var temporary = new DirectoryInfo(Path.Combine(Path.GetFullPath(directory), Path.GetRandomFileName()));
            temporary.Create();
            try
            {
                var result = export(temporary);
                foreach (var file in temporary.GetFiles())
                    Move(file.FullName, Path.Combine(directory, file.Name));
                return result;
            }
            finally
            {
                temporary.Delete(true);
            }
        }

        private static void Move(string source, string target)
        {
            if (!File.Exists(source)) return;
            if (File.Exists(target)) File.Replace(source, target, null);
            else File.Move(source, target);
        }
    }

    public sealed class BulkExport<T> : List<T>
    {
        public int Total { get; set; }
        public List<T> Inconsistent { get; } = new List<T>();
        public List<string> Failures { get; } = new List<string>();

        // Objects TIA never exports, such as F-OBs: expected, so they do not fail the batch.
        public List<string> Skipped { get; } = new List<string>();

        public void AddError(string name, Exception error)
        {
            var reason = Deepest(error);
            (reason.IndexOf("is not permitted", StringComparison.OrdinalIgnoreCase) >= 0 ? Skipped : Failures).Add($"{name}: {reason}");
        }

        private static string Deepest(Exception error)
        {
            while (error.InnerException != null) error = error.InnerException;
            var lines = error.Message.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return lines.Length == 0 ? error.GetType().Name : lines[lines.Length - 1].Trim();
        }
    }
}
