using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TiaMcpServer.Siemens
{
    public static class SclDeclarations
    {
        private const string Keyword = "FUNCTION_BLOCK|FUNCTION|ORGANIZATION_BLOCK|DATA_BLOCK|TYPE";

        // Comments and strings come first, so a keyword inside them is never read as a declaration.
        private static readonly Regex Token = new Regex(
            @"(?<skip>//[^\r\n]*|\(\*.*?\*\)|/\*.*?\*/|'(?:\$.|[^'$])*')" +
            @"|""(?<quoted>[^""\r\n]*)""" +
            @"|(?<word>\#?[\p{L}_][\p{L}\p{Nd}_]*)" +
            @"|(?<other>\S)",
            RegexOptions.Singleline);

        // Names of the blocks and types a source would create or replace. The name may sit on a later
        // line than its keyword.
        public static List<string> Names(string source)
        {
            var names = new List<string>();
            var declaring = false;
            foreach (Match token in Token.Matches(source ?? ""))
            {
                if (token.Groups["skip"].Success) continue;
                var word = token.Groups["word"].Value;
                if (declaring)
                {
                    if (token.Groups["quoted"].Success) names.Add(token.Groups["quoted"].Value);
                    else if (word.Length > 0 && word[0] != '#') names.Add(word);
                }
                declaring = Regex.IsMatch(word, "^(?:" + Keyword + ")$", RegexOptions.IgnoreCase);
            }
            return names;
        }
    }
}
