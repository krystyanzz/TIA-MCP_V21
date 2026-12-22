using Siemens.Engineering;
using Siemens.Engineering.SW.Blocks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siemens.Engineering.SW.Types;

namespace TiaMcpServer.ModelContextProtocol
{
    public class Helper
    {
        public static List<Attribute> GetAttributeList(IEngineeringObject obj)
        {
            var attributes = new List<Attribute>();

            if (obj != null)
            {
                var infos = obj.GetAttributeInfos()
                    .Where(info => (info.AccessMode & EngineeringAttributeAccessMode.Read) != 0).ToList();
                var values = ReadTogether(obj, infos.Select(info => info.Name).ToList());
                for (int i = 0; i < infos.Count; i++)
                {
                    var attr = infos[i];
                    var value = values[i];
                    attributes.Add(new Attribute
                    {
                        Name = attr.Name,
                        // Openness references can have cyclic parent graphs.
                        Value = value switch
                        {
                            FileSystemInfo path => path.FullName,
                            null => null,
                            string or DateTime or DateTimeOffset or Guid or TimeSpan or decimal => value,
                            _ when value.GetType().IsPrimitive || value.GetType().IsEnum => value,
                            _ => value.ToString()
                        },
                        AccessMode = Enum.GetName(typeof(EngineeringAttributeAccessMode), attr.AccessMode)
                    });
                }
            }

            return attributes;
        }

        // One Openness round trip for all values; single reads only if TIA rejects the batch.
        private static IList<object?> ReadTogether(IEngineeringObject obj, IList<string> names)
        {
            try
            {
                return obj.GetAttributes(names).Cast<object?>().ToList();
            }
            catch (Exception)
            {
                return names.Select(name =>
                {
                    try { return (object?)obj.GetAttribute(name); }
                    catch (Exception) { return null; }
                }).ToList();
            }
        }

        // Path relative to the root folder, as accepted by the block and type tools.
        private static string Join(IEngineeringObject? parent, string name)
        {
            while (true)
            {
                if (parent is PlcBlockUserGroup blocks) name = blocks.Name + "/" + name;
                else if (parent is PlcTypeUserGroup types) name = types.Name + "/" + name;
                else return name;
                parent = parent.Parent;
            }
        }

        public static string PathOf(PlcBlock block) => Join(block.Parent, block.Name);

        public static string PathOf(PlcType type) => Join(type.Parent, type.Name);

        private static readonly string[] BlockSummary =
            { "Name", "Number", "ProgrammingLanguage", "IsConsistent", "ModifiedDate", "IsKnowHowProtected" };

        public static ResponseBlockInfo BlockInfo(PlcBlock block, bool details)
        {
            var values = ReadTogether((IEngineeringObject)block, BlockSummary);
            var name = values[0]?.ToString() ?? "";
            var info = new ResponseBlockInfo
            {
                Name = name,
                Path = Join(block.Parent, name),
                Number = values[1] as int?,
                TypeName = block.GetType().Name,
                ProgrammingLanguage = values[2]?.ToString(),
                IsConsistent = values[3] as bool?,
                ModifiedDate = values[4] as DateTime?,
                IsKnowHowProtected = values[5] as bool?
            };
            if (details)
            {
                info.Namespace = block.Namespace;
                info.MemoryLayout = Enum.GetName(typeof(MemoryLayout), block.MemoryLayout);
                info.HeaderName = block.HeaderName;
                info.Attributes = GetAttributeList(block);
            }
            return info;
        }

        public static ResponseTypeInfo TypeInfo(PlcType type, bool details)
        {
            var values = ReadTogether((IEngineeringObject)type, new[] { "Name", "IsConsistent", "ModifiedDate", "IsKnowHowProtected" });
            var name = values[0]?.ToString() ?? "";
            var info = new ResponseTypeInfo
            {
                Name = name,
                Path = Join(type.Parent, name),
                TypeName = type.GetType().Name,
                IsConsistent = values[1] as bool?,
                ModifiedDate = values[2] as DateTime?,
                IsKnowHowProtected = values[3] as bool?
            };
            if (details)
            {
                info.Namespace = type.Namespace;
                info.Attributes = GetAttributeList(type);
            }
            return info;
        }

        public static BlockGroupInfo BuildBlockHierarchy(PlcBlockGroup group, bool details = false)
        {
            return new BlockGroupInfo
            {
                Name = group.Name,
                Blocks = group.Blocks.Select(block => BlockInfo(block, details)).ToList(),
                Groups = group.Groups.Select(child => BuildBlockHierarchy(child, details)).ToList()
            };
        }
    }
}
