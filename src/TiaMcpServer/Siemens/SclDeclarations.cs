using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TiaMcpServer.Siemens
{
    public static class SclDeclarations
    {
        // Names of the blocks and types a source would create or replace.
        public static List<string> Names(string source)
        {
            var code = Regex.Replace(source ?? "", @"\(\*.*?\*\)|//[^\r\n]*", " ", RegexOptions.Singleline);
            return Regex.Matches(code,
                    @"^[ \t]*(?:FUNCTION_BLOCK|FUNCTION|ORGANIZATION_BLOCK|DATA_BLOCK|TYPE)[ \t]+(?:""([^""\r\n]+)""|([\p{L}_][\p{L}\p{Nd}_]*))",
                    RegexOptions.Multiline | RegexOptions.IgnoreCase)
                .Cast<Match>()
                .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
                .ToList();
        }
    }
}
