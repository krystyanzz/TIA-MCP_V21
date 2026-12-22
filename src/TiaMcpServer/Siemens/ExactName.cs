using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    public static class ExactName
    {
        // TIA object names are case-insensitive and may contain ( ) [ ] . + and similar,
        // so a lookup that selects one object to delete or export never treats them as regex.
        public static T? Find<T>(IEnumerable<T> items, string name, Func<T, string> getName) where T : class
        {
            return items.FirstOrDefault(item => string.Equals(getName(item), name, StringComparison.OrdinalIgnoreCase));
        }
    }
}
