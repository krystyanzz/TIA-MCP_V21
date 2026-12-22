using System;
using System.Globalization;

namespace TiaMcpServer.Siemens.Unified
{
    public static class MappingValue
    {
        public static (object From, object To) Range(string key)
        {
            var parts = (key ?? "").Split(new[] { ".." }, StringSplitOptions.None);
            var from = Scalar(parts[0]);
            var to = parts.Length == 2 ? Scalar(parts[1]) : from;
            if (parts.Length > 2 || from == null || to == null)
                throw new ArgumentException($"Unsupported mapping key '{key}'. Use true, false, a number or a range such as 10..20.");
            return (from is bool b ? (b ? 1 : 0) : from, to is bool c ? (c ? 1 : 0) : to);
        }

        // Boolean or number; null when the text is something else, such as a color.
        public static object? Scalar(string text)
        {
            var value = (text ?? "").Trim();
            if (bool.TryParse(value, out var flag)) return flag;
            if (int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer)) return integer;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return number;
            return null;
        }
    }
}
