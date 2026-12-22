using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TiaMcpServer.ModelContextProtocol
{
    // TIA returns a tree where only the upper levels carry the object path.
    public static class CompileReport
    {
        public static string Build<T>(IEnumerable<T> messages, Func<T, string?> pathOf, Func<T, string> stateOf,
            Func<T, string?> textOf, Func<T, IEnumerable<T>> childrenOf, int limit = 100)
        {
            var found = new List<(string Path, string State, string Text)>();
            void Visit(IEnumerable<T> nodes, string parent)
            {
                foreach (var node in nodes)
                {
                    var own = pathOf(node);
                    var path = string.IsNullOrWhiteSpace(own) ? parent : parent.Length == 0 ? own! : parent + "/" + own;
                    var text = textOf(node);
                    var state = stateOf(node);
                    if (!string.IsNullOrWhiteSpace(text) && (state == "Error" || state == "Warning"))
                        found.Add((path, state, text!.Trim()));
                    Visit(childrenOf(node), path);
                }
            }
            Visit(messages, "");
            if (found.Count == 0) return "No errors or warnings.";

            var report = new StringBuilder();
            var shown = found.OrderBy(f => f.State == "Error" ? 0 : 1).Take(limit).ToList();
            foreach (var group in shown.GroupBy(f => f.Path))
            {
                report.Append('\n').Append(group.Key.Length == 0 ? "(general)" : group.Key);
                foreach (var item in group) report.Append("\n  [").Append(item.State).Append("] ").Append(item.Text);
            }
            if (found.Count > shown.Count) report.Append("\n... ").Append(found.Count - shown.Count).Append(" more message(s).");
            return report.ToString();
        }
    }
}
