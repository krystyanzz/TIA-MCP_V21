using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    // Names may contain "/" (S7-1500/ET200MP station_1), so a path is matched name by name, not split.
    public static class PathMatcher
    {
        public static List<T> Find<T>(string path, IEnumerable<T> roots, Func<T, string> nameOf, Func<T, IEnumerable<T>> childrenOf)
        {
            var found = new List<T>();
            Visit(path ?? "", roots);
            return found.Distinct().ToList();

            void Visit(string rest, IEnumerable<T> candidates)
            {
                if (rest.Length == 0) return;
                foreach (var candidate in candidates)
                {
                    var name = nameOf(candidate);
                    if (!rest.StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (rest.Length == name.Length) found.Add(candidate);
                    else if (rest[name.Length] == '/') Visit(rest.Substring(name.Length + 1), childrenOf(candidate));
                }
            }
        }
    }
}
