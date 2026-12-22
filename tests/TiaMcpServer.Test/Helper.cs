using System.Text.RegularExpressions;

namespace TiaMcpServer.Test
{
    internal class Helper
    {
        private static string DecodeUnicodeEscapes(string text)
        {

            // Decodes 4-digit Unicode escapes.
            return Regex.Replace(text, @"\\u([0-9a-fA-F]{4})", match =>
            {
                return ((char)int.Parse(match.Groups[1].Value, System.Globalization.NumberStyles.HexNumber)).ToString();
            });
        }
        
    }
}
