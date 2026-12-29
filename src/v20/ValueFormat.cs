using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace TiaStMonitor.V20
{
    internal static class ValueFormat
    {
        static readonly ConcurrentDictionary<string, string> KindKeys = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

        public static string KindKey(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return "";
            string key;
            if (KindKeys.TryGetValue(kind, out key)) return key;
            key = kind.Trim().Replace("_", "").Replace(" ", "").ToLowerInvariant();
            if (KindKeys.Count < 256) KindKeys[kind] = key;
            return key;
        }

        public static bool IsBoolKind(string kind)
        {
            string k = KindKey(kind);
            return k == "bool" || k == "boolean" || k == "bit";
        }

        public static bool IsScalarKind(string kind)
        {
            switch (KindKey(kind))
            {
                case "bool": case "boolean": case "bit":
                case "sint": case "int": case "dint": case "lint":
                case "usint": case "uint": case "udint": case "ulint":
                case "byte": case "word": case "dword": case "lword":
                case "real": case "lreal":
                case "char": case "wchar": case "string": case "wstring":
                case "time": case "ltime": case "s5time":
                case "date": case "tod": case "timeofday":
                case "dt": case "datetime": case "dateandtime": case "dtl":
                    return true;
                default:
                    return false;
            }
        }

        // Keep a type-level minimum so numeric slots do not jitter while the
        // live value changes. Strings and unknown types start at ten characters
        // and StlOverlay grows them via its per-view high-water mark.
        public static string WidthReference(string kind, string actual)
        {
            switch (KindKey(kind))
            {
                case "bool": case "boolean": return "FALSE";
                case "sint": return "-128";
                case "int": return "-32768";
                case "dint": return "-2147483648";
                case "lint": return "-9223372036854775808";
                case "usint": return "255";
                case "uint": return "65535";
                case "udint": return "4294967295";
                case "ulint": return "18446744073709551615";
                case "byte": return "16#FF";
                case "word": return "16#FFFF";
                case "dword": return "16#FFFF_FFFF";
                case "lword": return "16#FFFF_FFFF_FFFF_FFFF";
                case "char": return "CHAR#'\\x7F'";
                case "wchar": return "WCHAR#'\\x7F'";
                case "real": return "-3.402823E+38";
                case "lreal": return "-1.797693135E+308";
                case "time": return "T#-24d20h31m23s648ms";
                case "ltime": return "LT#-10675199d02h48m05s477ms580us";
                case "s5time": return "S5T#2H46M30S";
                case "date": return "D#2169-06-06";
                case "tod": case "timeofday": return "TOD#23:59:59.999";
                case "dt": case "datetime": case "dateandtime": return "DT#2080-12-31-23:59:59.999";
                case "dtl": return "2080-12-31 23:59:59.999";
                // Reserve a stable ten-character lane for string values. Longer
                // live strings grow naturally because ink width is the max of
                // this reference and the current formatted value.
                case "string": return "XXXXXXXXXX";
                case "wstring": return "XXXXXXXXXX";
                default: return "XXXXXXXXXX";
            }
        }

        // Type ceiling used when a high-water lane expands. Fixed-width types
        // may never grow beyond their longest legal text; variable-length
        // strings (and unknown types) have no type ceiling and are bounded only
        // by the 36-character inline display limit.
        public static string MaxWidthReference(string kind)
        {
            switch (KindKey(kind))
            {
                case "bool": case "boolean": return "FALSE";
                case "sint": return "-128";
                case "int": return "-32768";
                case "dint": return "-2147483648";
                case "lint": return "-9223372036854775808";
                case "usint": return "255";
                case "uint": return "65535";
                case "udint": return "4294967295";
                case "ulint": return "18446744073709551615";
                case "byte": return "16#FF";
                case "word": return "16#FFFF";
                case "dword": return "16#FFFF_FFFF";
                case "lword": return "16#FFFF_FFFF_FFFF_FFFF";
                case "char": return "CHAR#'\\x7F'";
                case "wchar": return "WCHAR#'\\x7F'";
                case "real": return "-1.23456789E+38";
                case "lreal": return "-1.2345678901234567E+308";
                case "time": return "T#-24d20h31m23s648ms";
                case "ltime": return "LT#-10675199d02h48m05s477ms580us";
                case "s5time": return "S5T#2H46M30S";
                case "date": return "D#2169-06-06";
                case "tod": case "timeofday": return "TOD#23:59:59.999";
                case "dt": case "datetime": case "dateandtime": return "DT#2080-12-31-23:59:59.999";
                case "dtl": return "2080-12-31 23:59:59.999999999";
                default: return null;
            }
        }

        public static string Format(string kind, string raw)
        {
            string k = KindKey(kind);
            string t = (raw ?? "").Trim();
            string hex = null;
            if (t.StartsWith("16#", StringComparison.OrdinalIgnoreCase))
                hex = t.Substring(3).Replace("_", "");
            try
            {
                switch (k)
                {
                    case "bool": case "boolean": case "bit":
                        if (hex != null) return Convert.ToUInt64(hex, 16) == 0 ? "FALSE" : "TRUE";
                        if (string.Equals(t, "TRUE", StringComparison.OrdinalIgnoreCase) || t == "1") return "TRUE";
                        if (string.Equals(t, "FALSE", StringComparison.OrdinalIgnoreCase) || t == "0") return "FALSE";
                        return t;
                    case "sint": return hex == null ? t : SignedHex(hex, 8).ToString(CultureInfo.InvariantCulture);
                    case "int": return hex == null ? t : SignedHex(hex, 16).ToString(CultureInfo.InvariantCulture);
                    case "dint": return hex == null ? t : SignedHex(hex, 32).ToString(CultureInfo.InvariantCulture);
                    case "lint": return hex == null ? t : SignedHex(hex, 64).ToString(CultureInfo.InvariantCulture);
                    case "usint": case "uint": case "udint": case "ulint":
                        return hex == null ? t : Convert.ToUInt64(hex, 16).ToString(CultureInfo.InvariantCulture);
                    case "byte": return hex == null ? BitStringHex(DecimalToHex(t), 2, 2) : BitStringHex(hex, 2, 2);
                    case "word": return hex == null ? BitStringHex(DecimalToHex(t), 4, 4) : BitStringHex(hex, 4, 4);
                    case "dword": return hex == null ? BitStringHex(DecimalToHex(t), 8, 4) : BitStringHex(hex, 8, 4);
                    case "lword": return hex == null ? BitStringHex(DecimalToHex(t), 16, 4) : BitStringHex(hex, 16, 4);
                    case "real":
                        return hex == null ? t : FloatText(BitConverter.ToSingle(BitConverter.GetBytes(Convert.ToUInt32(hex, 16)), 0), "G7");
                    case "lreal":
                        return hex == null ? t : FloatText(BitConverter.ToDouble(BitConverter.GetBytes(Convert.ToUInt64(hex, 16)), 0), "G10");
                    case "time":
                        if (hex != null) return TimeText(Convert.ToUInt32(hex, 16));
                        return t.StartsWith("T#", StringComparison.OrdinalIgnoreCase) ? "T#" + t.Substring(2).ToLowerInvariant() : t;
                    case "tod": case "timeofday":
                        if (hex != null) return TodText(Convert.ToUInt32(hex, 16));
                        {
                            int arrow = t.LastIndexOf('►');
                            if (arrow >= 0) t = t.Substring(arrow + 1).Trim();
                            return t;
                        }
                    case "date":
                        if (hex == null) return t;
                        return "D#" + new DateTime(1990, 1, 1).AddDays(Convert.ToInt32(hex, 16)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    case "char":
                        if (hex != null) return "CHAR#'" + EscapeValueChar((char)Convert.ToUInt32(hex, 16)) + "'";
                        return t.StartsWith("'") && t.EndsWith("'") && t.Length >= 2 ? "CHAR#" + t : t;
                    case "wchar":
                        if (hex != null) return "WCHAR#'" + EscapeValueChar((char)Convert.ToUInt32(hex, 16)) + "'";
                        if (t.StartsWith("WCHAR#", StringComparison.OrdinalIgnoreCase)) return t;
                        return t.StartsWith("'") && t.EndsWith("'") && t.Length >= 2 ? "WCHAR#" + t : t;
                    case "dtl":
                        if (t.StartsWith("X#", StringComparison.OrdinalIgnoreCase)) return DtlText(t);
                        if (t.StartsWith("DTL#", StringComparison.OrdinalIgnoreCase) && t.Length > 15)
                        {
                            string iso = t.Substring(4);
                            try { iso = iso.Substring(0, 10) + " " + iso.Substring(11); } catch { }
                            return iso;
                        }
                        return t;
                    case "string":
                        return hex == null && !t.StartsWith("X#", StringComparison.OrdinalIgnoreCase) ? t : StringText(t);
                    case "wstring":
                        return hex == null && !t.StartsWith("X#", StringComparison.OrdinalIgnoreCase) ? t : WStringText(t);
                    default: return t;
                }
            }
            catch { return t; }
        }

        static long SignedHex(string hex, int bits)
        {
            ulong u = Convert.ToUInt64(hex, 16);
            if (bits == 64) return unchecked((long)u);
            ulong sign = 1UL << (bits - 1);
            u &= (sign << 1) - 1;
            return unchecked((long)((u & sign) != 0 ? u - (sign << 1) : u));
        }

        static string DecimalToHex(string text)
        {
            ulong value = Convert.ToUInt64((text ?? "").Trim(), CultureInfo.InvariantCulture);
            return value.ToString("X", CultureInfo.InvariantCulture);
        }

        static string BitStringHex(string hex, int digits, int group)
        {
            string s = Convert.ToUInt64(hex, 16).ToString("X" + digits, CultureInfo.InvariantCulture).PadLeft(digits, '0');
            StringBuilder b = new StringBuilder("16#");
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && (s.Length - i) % group == 0) b.Append('_');
                b.Append(s[i]);
            }
            return b.ToString();
        }

        static string FloatText(double v, string format)
        {
            string s = v.ToString(format, CultureInfo.InvariantCulture);
            if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0
                && s.IndexOf("NaN", StringComparison.OrdinalIgnoreCase) < 0
                && s.IndexOf("Infinity", StringComparison.OrdinalIgnoreCase) < 0) s += ".0";
            return s;
        }

        static string TodText(uint totalMs)
        {
            uint ms = totalMs % 86400000u;
            uint h = ms / 3600000u; ms %= 3600000u;
            uint m = ms / 60000u; ms %= 60000u;
            uint s = ms / 1000u; ms %= 1000u;
            string head = string.Format(CultureInfo.InvariantCulture, "TOD#{0:00}:{1:00}:{2:00}", h, m, s);
            return ms == 0 ? head : head + "." + ms.ToString("000", CultureInfo.InvariantCulture);
        }

        static string TimeText(uint totalMs)
        {
            uint days = totalMs / 86400000u;
            uint ms = totalMs % 86400000u;
            uint hours = ms / 3600000u; ms %= 3600000u;
            uint minutes = ms / 60000u; ms %= 60000u;
            uint seconds = ms / 1000u; ms %= 1000u;
            StringBuilder b = new StringBuilder("T#");
            if (days > 0) b.Append(days.ToString(CultureInfo.InvariantCulture)).Append('d');
            if (hours > 0 || days > 0) b.Append(hours.ToString(CultureInfo.InvariantCulture)).Append('h');
            if (minutes > 0 || hours > 0 || days > 0) b.Append(minutes.ToString(CultureInfo.InvariantCulture)).Append('m');
            if (seconds > 0 || minutes > 0 || hours > 0 || days > 0) b.Append(seconds.ToString(CultureInfo.InvariantCulture)).Append('s');
            b.Append(ms.ToString(CultureInfo.InvariantCulture)).Append("ms");
            return b.ToString();
        }

        static byte[] RawBytes(string raw)
        {
            string t = (raw ?? "").Trim();
            if (!t.StartsWith("X#(", StringComparison.OrdinalIgnoreCase) || !t.EndsWith(")")) return null;
            string[] parts = t.Substring(3, t.Length - 4).Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            byte[] bytes = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!byte.TryParse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i])) return null;
            return bytes;
        }

        static string EscapeValueChar(char c)
        {
            if (c == '\'') return "\\'";
            if (c == '\r') return "\\r";
            if (c == '\n') return "\\n";
            if (c == '\t') return "\\t";
            if (char.IsControl(c)) return "\\x" + ((int)c).ToString("X2", CultureInfo.InvariantCulture);
            return c.ToString();
        }

        static string StringText(string raw)
        {
            byte[] b = RawBytes(raw);
            if (b == null || b.Length < 2 || b[1] > b[0] || 2 + b[1] > b.Length) return raw;
            StringBuilder s = new StringBuilder();
            for (int i = 0; i < b[1]; i++) s.Append(EscapeValueChar((char)b[2 + i]));
            return "'" + s + "'";
        }

        static string WStringText(string raw)
        {
            byte[] b = RawBytes(raw);
            if (b == null || b.Length < 4) return raw;
            int max = (b[0] << 8) | b[1], count = (b[2] << 8) | b[3];
            if (count > max || 4 + 2 * count > b.Length) return raw;
            StringBuilder s = new StringBuilder();
            for (int i = 0; i < count; i++) s.Append(EscapeValueChar((char)((b[4 + 2 * i] << 8) | b[5 + 2 * i])));
            return "WSTRING#'" + s + "'";
        }

        static string DtlText(string raw)
        {
            byte[] b = RawBytes(raw);
            if (b == null || b.Length < 12) return raw;
            int year = b[0] | (b[1] << 8), month = b[2], day = b[3];
            int hour = (b[5] >> 4) * 10 + (b[5] & 15);
            int minute = (b[6] >> 4) * 10 + (b[6] & 15);
            int second = (b[7] >> 4) * 10 + (b[7] & 15);
            if (year < 1970 || year > 2200 || month < 1 || month > 12 || day < 1 || day > 31
                || hour > 23 || minute > 59 || second > 59) return raw;
            return string.Format(CultureInfo.InvariantCulture, "{0:0000}-{1:00}-{2:00} {3:00}:{4:00}:{5:00}", year, month, day, hour, minute, second);
        }
    }
}
