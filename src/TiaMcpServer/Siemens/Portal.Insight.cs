using Siemens.Engineering;
using Siemens.Engineering.CrossReference;
using Siemens.Engineering.Library;
using Siemens.Engineering.Library.MasterCopies;
using Siemens.Engineering.Library.Types;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using Siemens.Engineering.SW.Units;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    public sealed class LibraryTypeSummary
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public string Kind { get; set; } = "";
        public string? DefaultVersion { get; set; }
        public List<string> Versions { get; set; } = new List<string>();
    }

    public partial class Portal
    {
        // Where a block, data type or PLC tag is used, from the TIA cross-reference list.
        public object FindReferences(string softwarePath, string objectName, int limit)
        {
            var plc = GetPlcSoftware(softwarePath) ?? throw new PortalException(PortalErrorCode.NotFound, $"PLC software '{softwarePath}' not found.");
            IEngineeringServiceProvider? target = GetBlock(softwarePath, objectName) as IEngineeringServiceProvider
                ?? GetType(softwarePath, objectName)
                ?? (IEngineeringServiceProvider?)Tags(plc.TagTableGroup.TagTables, plc.TagTableGroup.Groups)
                    .FirstOrDefault(t => t.Name.Equals(objectName, StringComparison.OrdinalIgnoreCase));
            if (target == null)
                throw new PortalException(PortalErrorCode.NotFound, $"No block, data type or PLC tag named '{objectName}' in '{softwarePath}'.");
            var service = target.GetService<CrossReferenceService>()
                ?? throw new NotSupportedException($"TIA Portal provides no cross references for '{objectName}'.");

            var uses = new List<object>();
            var total = 0;
            void Visit(SourceObject source, string prefix)
            {
                var name = prefix + source.Name;
                foreach (var reference in source.References)
                {
                    foreach (var location in reference.Locations)
                    {
                        total++;
                        if (limit > 0 && uses.Count >= limit) continue;
                        uses.Add(new
                        {
                            item = name, usedBy = reference.Name, path = reference.Path, type = reference.TypeName,
                            access = location.Access.ToString(), relation = location.ReferenceType.ToString(), location = location.Name
                        });
                    }
                }
                foreach (var child in source.Children) Visit(child, name + ".");
            }
            foreach (var source in service.GetCrossReferences(CrossReferenceFilter.ObjectsWithReferences).Sources) Visit(source, "");
            return new { softwarePath, objectName, total, returned = uses.Count, uses };
        }

        public object ListSoftwareUnits(string softwarePath)
        {
            var plc = GetPlcSoftware(softwarePath) ?? throw new PortalException(PortalErrorCode.NotFound, $"PLC software '{softwarePath}' not found.");
            var provider = plc.GetService<PlcUnitProvider>()
                ?? throw new NotSupportedException($"PLC '{softwarePath}' does not support software units.");
            object Describe(PlcUnitBase unit, string name, string kind, PlcBlockGroup blockGroup, PlcTypeGroup typeGroup)
            {
                var blocks = new List<PlcBlock>();
                var types = new List<PlcType>();
                GetBlocksRecursive(blockGroup, blocks);
                GetTypesRecursive(typeGroup, types);
                return new
                {
                    name, kind,
                    blocks = blocks.Select(b => ModelContextProtocol.Helper.PathOf(b)).ToArray(),
                    types = types.Select(t => ModelContextProtocol.Helper.PathOf(t)).ToArray()
                };
            }
            var units = provider.UnitGroup.Units.Select(u => Describe(u, u.Name, "Unit", u.BlockGroup, u.TypeGroup))
                .Concat(provider.UnitGroup.SafetyUnits.Select(u => Describe(u, u.Name, "SafetyUnit", u.BlockGroup, u.TypeGroup)))
                .ToList();
            return new { softwarePath, count = units.Count, units };
        }

        public List<LibraryTypeSummary> ProjectLibraryTypes() => TypesOf(RequireProjectLibrary().TypeFolder, "");

        private ProjectLibrary RequireProjectLibrary() =>
            (_project as Project)?.ProjectLibrary ?? throw new InvalidOperationException("Open a local project first.");

        private static List<LibraryTypeSummary> TypesOf(LibraryTypeFolder folder, string prefix)
        {
            var result = folder.Types.Select(type => new LibraryTypeSummary
            {
                Name = type.Name,
                Path = prefix + type.Name,
                Kind = type.GetType().Name,
                DefaultVersion = type.Versions.FirstOrDefault(v => v.IsDefault)?.VersionNumber.ToString(),
                Versions = type.Versions.Select(v => v.VersionNumber.ToString()).ToList()
            }).ToList();
            foreach (var child in folder.Folders) result.AddRange(TypesOf(child, prefix + child.Name + "/"));
            return result;
        }

        // Reference types only: a value holding a Siemens type would make the assembly load while
        // the tools are being registered, before the Siemens resolver exists.
        private static List<Tuple<string, MasterCopy>> CopiesOf(MasterCopyFolder folder, string prefix)
        {
            var result = folder.MasterCopies.Select(copy => Tuple.Create(prefix + copy.Name, copy)).ToList();
            foreach (var child in folder.Folders) result.AddRange(CopiesOf(child, prefix + child.Name + "/"));
            return result;
        }

        // Empty path = project library. A global library that was not open is closed again afterwards.
        private T UseLibrary<T>(string libraryPath, Func<MasterCopyFolder, LibraryTypeFolder, T> use)
        {
            if (string.IsNullOrWhiteSpace(libraryPath))
            {
                var local = RequireProjectLibrary();
                return use(local.MasterCopyFolder, local.TypeFolder);
            }

            var file = new FileInfo(libraryPath);
            if (!file.Exists) throw new FileNotFoundException($"Global library not found: {libraryPath}");
            if (_portal == null) throw new InvalidOperationException("Not connected to TIA Portal.");
            var open = _portal.GlobalLibraries.FirstOrDefault(l => string.Equals(l.Path?.FullName, file.FullName, StringComparison.OrdinalIgnoreCase));
            if (open != null) return use(open.MasterCopyFolder, open.TypeFolder);

            var library = _portal.GlobalLibraries.Open(file, OpenMode.ReadOnly);
            try { return use(library.MasterCopyFolder, library.TypeFolder); }
            finally { library.Close(); }
        }

        public object ListLibraryContent(string libraryPath) => UseLibrary(libraryPath, (copies, types) => (object)new
        {
            library = string.IsNullOrWhiteSpace(libraryPath) ? "project" : libraryPath,
            masterCopies = CopiesOf(copies, "").Select(c => c.Item1).ToArray(),
            types = TypesOf(types, "")
        });

        // Stores blocks in the project library so they can be reused.
        public object SaveToProjectLibrary(string softwarePath, string[] blockPaths)
        {
            if (blockPaths == null || blockPaths.Length == 0) throw new ArgumentException("Give at least one block path.");
            var folder = RequireProjectLibrary().MasterCopyFolder;
            var blocks = blockPaths.Select(path => GetBlock(softwarePath, path)
                ?? throw new PortalException(PortalErrorCode.NotFound, $"Block '{path}' not found.")).ToList();
            return InTransaction("Add to project library", () =>
                (object)new { masterCopies = blocks.Select(block => folder.MasterCopies.Create(block as IMasterCopySource
                    ?? throw new NotSupportedException($"Block '{block.Name}' cannot become a master copy.")).Name).ToArray(), saved = false });
        }

        // Creates blocks or data types from library master copies and types (equipment templates).
        public object CreateFromLibrary(string softwarePath, string groupPath, string[] items, string libraryPath)
        {
            if (items == null || items.Length == 0) throw new ArgumentException("Give at least one library item path.");
            var group = RequireBlockGroup(softwarePath, groupPath);
            var typeGroup = GetPlcTypeGroupByPath(softwarePath, "")!;
            return UseLibrary(libraryPath, (copyFolder, typeFolder) =>
            {
                var copies = CopiesOf(copyFolder, "").ToDictionary(c => c.Item1, c => c.Item2, StringComparer.OrdinalIgnoreCase);
                var types = TypesOf(typeFolder, "").ToDictionary(t => t.Path, StringComparer.OrdinalIgnoreCase);
                var unknown = items.Where(i => !copies.ContainsKey(i) && !types.ContainsKey(i)).ToArray();
                if (unknown.Length > 0)
                    throw new PortalException(PortalErrorCode.NotFound, $"Not in the library: {string.Join(", ", unknown)}. Use ListLibraryContent.");

                return InTransaction("Create from library", () =>
                {
                    var created = new List<string>();
                    foreach (var item in items)
                    {
                        if (copies.TryGetValue(item, out var copy))
                        {
                            var isType = copy.ContentDescriptions.Any(d => typeof(PlcType).IsAssignableFrom(d.ContentType));
                            created.Add(isType ? typeGroup.Types.CreateFrom(copy).Name : group.Blocks.CreateFrom(copy).Name);
                            continue;
                        }

                        var version = LibraryTypeAt(typeFolder, item).Versions.FirstOrDefault(v => v.IsDefault) as CodeBlockLibraryTypeVersion
                            ?? throw new NotSupportedException($"Library type '{item}' is not a PLC code block with a default version.");
                        created.Add(group.Blocks.CreateFrom(version).Name);
                    }
                    return (object)new { created, saved = false };
                });
            });
        }

        private static LibraryType LibraryTypeAt(LibraryTypeFolder folder, string path)
        {
            var parts = path.Split('/');
            foreach (var part in parts.Take(parts.Length - 1))
                folder = folder.Folders.First(f => f.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            return folder.Types.First(t => t.Name.Equals(parts[parts.Length - 1], StringComparison.OrdinalIgnoreCase));
        }
    }
}
