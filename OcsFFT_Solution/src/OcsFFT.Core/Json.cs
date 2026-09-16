// =====================================================================
// ENF OcsFFT — Core / Json.cs
// ---------------------------------------------------------------------------
// Minimal, dependency-free JSON support:
//
//   * Json.Write  — deterministic, indented serialisation of the
//                   Dictionary/List/primitive trees our models produce, so
//                   config.json and exported profiles stay hand-editable.
//   * Json.Read   — parsing via the framework's JavaScriptSerializer
//                   (System.Web.Extensions, always present on .NET Framework),
//                   which returns Dictionary<string, object> trees the
//                   model layer knows how to repair.
//
// Zero NuGet packages by design: the product must build on a clean machine
// with no internet connection.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Enf.OcsFFT.Core
{
    public static class Json
    {
        /// <summary>Serialize a tree of Dictionary&lt;string, object&gt;,
        /// List&lt;object&gt;, string, bool, numbers and nulls — indented, stable
        /// key order, round-trippable by <see cref="Read"/>.</summary>
        public static string Write(object value)
        {
            var sb = new StringBuilder(4096);
            WriteValue(sb, value, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        /// <summary>Parse a JSON document into Dictionary/List/string/bool/
        /// number trees. Returns null for null/empty input.</summary>
        public static object Read(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var serializer = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            return NormalizeNumbers(serializer.DeserializeObject(json));
        }

        // ------------------------------------------------------------------
        // Number normalization
        // ------------------------------------------------------------------
        // JavaScriptSerializer returns FRACTIONAL JSON numbers as
        // System.Decimal, but every model in this codebase reads numbers
        // back as double/int/long (Dicts.AsDouble, recipe tables, capture
        // headers). A decimal slipping through used to silently become the
        // caller's fallback value -- round-18 bug: a sweep period of 0.2 s
        // read back as 0 and every fractional tone amplitude/arbitrary
        // sample was lost or zeroed on load. Normalizing ONCE, at the
        // source, fixes every consumer and keeps the tree shape the
        // models expect: decimals/floats become doubles, everything else
        // passes through untouched.
        private static object NormalizeNumbers(object value)
        {
            var dict = value as IDictionary<string, object>;
            if (dict != null)
            {
                foreach (string key in new List<string>(dict.Keys))
                {
                    dict[key] = NormalizeNumbers(dict[key]);
                }
                return dict;
            }

            var list = value as System.Collections.IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    list[i] = NormalizeNumbers(list[i]);
                }
                return list;
            }

            if (value is decimal) return (double)(decimal)value;
            if (value is float) return (double)(float)value;
            return value;
        }

        // ------------------------------------------------------------------
        private static void WriteValue(StringBuilder sb, object value, int depth)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            if (value is string)
            {
                WriteString(sb, (string)value);
                return;
            }

            if (value is bool)
            {
                sb.Append((bool)value ? "true" : "false");
                return;
            }

            if (value is double)
            {
                double d = (double)value;
                if (double.IsNaN(d)) sb.Append("NaN");
                else if (d == double.PositiveInfinity) sb.Append("Infinity");
                else if (d == double.NegativeInfinity) sb.Append("-Infinity");
                else sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (value is float)
            {
                float f = (float)value;
                if (float.IsNaN(f)) sb.Append("NaN");
                else if (f == float.PositiveInfinity) sb.Append("Infinity");
                else if (f == float.NegativeInfinity) sb.Append("-Infinity");
                else sb.Append(f.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (value is int || value is long || value is short || value is byte ||
                value is uint || value is ulong || value is ushort || value is sbyte)
            {
                sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }

            var dict = value as IDictionary<string, object>;
            if (dict != null)
            {
                WriteDictionary(sb, dict, depth);
                return;
            }

            // Accept any string→string dictionary shape (used by tests and helpers).
            var stringDict = value as System.Collections.IDictionary;
            if (stringDict != null)
            {
                bool wrote = false;
                sb.Append('{');
                foreach (System.Collections.DictionaryEntry entry in stringDict)
                {
                    if (wrote) sb.Append(',');
                    sb.Append('\n');
                    Indent(sb, depth + 1);
                    WriteString(sb, Convert.ToString(entry.Key, CultureInfo.InvariantCulture));
                    sb.Append(": ");
                    WriteValue(sb, entry.Value, depth + 1);
                    wrote = true;
                }
                if (wrote)
                {
                    sb.Append('\n');
                    Indent(sb, depth);
                }
                sb.Append('}');
                return;
            }

            var list = value as System.Collections.IEnumerable;
            if (list != null && !(value is string))
            {
                sb.Append('[');
                bool wrote = false;
                foreach (object item in list)
                {
                    if (wrote) sb.Append(',');
                    sb.Append('\n');
                    Indent(sb, depth + 1);
                    WriteValue(sb, item, depth + 1);
                    wrote = true;
                }
                if (wrote)
                {
                    sb.Append('\n');
                    Indent(sb, depth);
                }
                sb.Append(']');
                return;
            }

            // Fallback: dates and anything else become strings.
            WriteString(sb, Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        private static void WriteDictionary(StringBuilder sb, IDictionary<string, object> dict, int depth)
        {
            if (dict.Count == 0)
            {
                sb.Append("{}");
                return;
            }
            sb.Append('{');
            bool wrote = false;
            foreach (KeyValuePair<string, object> pair in dict)
            {
                if (wrote) sb.Append(',');
                sb.Append('\n');
                Indent(sb, depth + 1);
                WriteString(sb, pair.Key ?? "");
                sb.Append(": ");
                WriteValue(sb, pair.Value, depth + 1);
                wrote = true;
            }
            sb.Append('\n');
            Indent(sb, depth);
            sb.Append('}');
        }

        private static void WriteString(StringBuilder sb, string text)
        {
            sb.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }

        private static void Indent(StringBuilder sb, int depth)
        {
            for (int i = 0; i < depth; i++) sb.Append("  ");
        }
    }

    /// <summary>Convenience wrapper for the read path used by ConfigStore and profile import.</summary>
    public static class JsonDict
    {
        /// <summary>Read a JSON file and return it as a dictionary; null on
        /// missing file, empty content, invalid JSON or a non-object root.</summary>
        public static Dictionary<string, object> ReadFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string text = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(text)) return null;
                return Json.Read(text) as Dictionary<string, object>;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
