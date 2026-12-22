using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace TiaMcpServer.Siemens
{
    // A folder that receives repeated exports of one PLC. It only deletes files that still hold what it
    // wrote there, and keeps a copy of an edited file before writing over it.
    public sealed class ExportFolder
    {
        public const string ManifestName = "plc-export.json";

        private sealed class Manifest
        {
            public string Plc { get; set; } = string.Empty;
            public Dictionary<string, string> Files { get; set; } = new Dictionary<string, string>();
        }

        private readonly string _root;
        private readonly string _plc;
        private readonly Dictionary<string, string> _previous = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _written = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public List<string> Removed { get; } = new List<string>();

        // Files of objects that no longer exist, left in place because they were edited.
        public List<string> Kept { get; } = new List<string>();

        public List<string> BackedUp { get; } = new List<string>();

        public int Count { get; private set; }

        private ExportFolder(string root, string plc)
        {
            _root = root;
            _plc = plc;
        }

        public static ExportFolder Open(string directory, string plc)
        {
            var folder = new ExportFolder(Path.GetFullPath(directory).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, plc);
            var path = folder._root + ManifestName;
            if (!File.Exists(path)) return folder;

            var text = File.ReadAllText(path);
            // The first format was a bare list of names: nothing in it can be proven unchanged.
            var manifest = text.TrimStart().StartsWith("[")
                ? new Manifest { Files = JsonSerializer.Deserialize<List<string>>(text)!.ToDictionary(file => file, _ => string.Empty) }
                : JsonSerializer.Deserialize<Manifest>(text)!;
            if (manifest.Plc.Length > 0 && !string.Equals(manifest.Plc, plc, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"This folder holds the export of {manifest.Plc}. Use another folder for {plc}, or delete {ManifestName} to reuse it.");
            foreach (var pair in manifest.Files) folder._previous[pair.Key] = pair.Value;
            return folder;
        }

        // file is relative to the folder, with "/" between folders.
        public void Write(string file, Action<FileInfo> export)
        {
            var target = Resolve(file) ?? throw new InvalidOperationException($"Outside the export folder: {file}");
            SafeExport.Replace(target, temporary =>
            {
                export(temporary);
                temporary.Refresh();
                if (!temporary.Exists) throw new InvalidOperationException($"No file was produced for {file}.");
                if (File.Exists(target)) BackUpIfEdited(file, target, temporary.FullName);
            });
            _written[file] = Hash(target);
        }

        public void Finish(ICollection<string> objectStems)
        {
            foreach (var file in PlcFiles.StaleFiles(_previous.Keys, _written.Keys, objectStems))
            {
                var path = Resolve(file);
                if (path == null || !File.Exists(path)) continue;
                if (Hash(path) != _previous[file])
                {
                    Kept.Add(file);
                    continue;
                }
                File.Delete(path);
                Removed.Add(file);
            }

            var files = new SortedDictionary<string, string>(_written, StringComparer.OrdinalIgnoreCase);
            Count = files.Count;
            // Objects that could not be exported this time keep their entry, so they stay tracked.
            foreach (var pair in _previous)
                if (!files.ContainsKey(pair.Key) && !Kept.Contains(pair.Key) && Resolve(pair.Key) is string path && File.Exists(path))
                    files[pair.Key] = pair.Value;

            var manifest = new Manifest { Plc = _plc, Files = files.ToDictionary(pair => pair.Key, pair => pair.Value) };
            SafeExport.Replace(_root + ManifestName, temporary => File.WriteAllText(temporary.FullName,
                JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true })));
        }

        private void BackUpIfEdited(string file, string target, string replacement)
        {
            var current = Hash(target);
            if (current == Hash(replacement) || (_previous.TryGetValue(file, out var exported) && exported == current)) return;

            var copy = target + ".bak";
            for (var n = 2; File.Exists(copy); n++) copy = target + ".bak" + n;
            File.Copy(target, copy);
            BackedUp.Add(file + copy.Substring(target.Length));
        }

        private string? Resolve(string file)
        {
            var path = Path.GetFullPath(_root + file.Replace('/', Path.DirectorySeparatorChar));
            return path.StartsWith(_root, StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        // Line endings are ignored: Git may rewrite them on checkout.
        private static string Hash(string path)
        {
            using var sha = SHA256.Create();
            var bytes = File.ReadAllBytes(path).Where(b => b != '\r').ToArray();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }
    }
}
