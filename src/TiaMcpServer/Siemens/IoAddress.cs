using System.Text.RegularExpressions;

namespace TiaMcpServer.Siemens
{
    public static class IoAddress
    {
        // %I0.0, %QW64, %ID10... (German E/A accepted). Area is 'I' or 'Q'.
        public static bool TryParse(string? logicalAddress, out char area, out int startBit, out int bits)
        {
            area = ' '; startBit = 0; bits = 0;
            var match = Regex.Match((logicalAddress ?? "").Trim(), @"\A%?([IQEA])(?:([0-9]{1,6})\.([0-7])|([BWDL])([0-9]{1,6}))\z", RegexOptions.IgnoreCase);
            if (!match.Success) return false;
            area = "IE".IndexOf(char.ToUpperInvariant(match.Groups[1].Value[0])) >= 0 ? 'I' : 'Q';
            if (match.Groups[2].Success)
            {
                startBit = int.Parse(match.Groups[2].Value) * 8 + int.Parse(match.Groups[3].Value);
                bits = 1;
            }
            else
            {
                startBit = int.Parse(match.Groups[5].Value) * 8;
                bits = 8 << "BWDL".IndexOf(char.ToUpperInvariant(match.Groups[4].Value[0]));
            }
            return true;
        }

        public static string Format(char area, int startBit, int bits) =>
            bits == 1 ? $"%{area}{startBit / 8}.{startBit % 8}"
            : $"%{area}{(bits == 8 ? "B" : bits == 16 ? "W" : bits == 32 ? "D" : "L")}{startBit / 8}";
    }
}
