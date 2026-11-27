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
#if !NET10_0_OR_GREATER
using System.Web.Script.Serialization;   // net472: the in-box reader (stage A keeps it)
#endif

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
#if NET10_0_OR_GREATER
            // R282at-B38 (migration stage A): System.Text.Json is IN-BOX on
            // .NET 10 — the zero-package law holds. The returned tree matches
            // the net472 path shape-for-shape: Dictionary<string,object>,
            // object[], string, bool, and numbers as int/long/double — NEVER
            // decimal (the round-18 law, enforced at the source on both
            // runtimes).
            //
            // R282at-B44 — two parity repairs, both proven by his first net10
            // self-test run (2839/2845, 6 failures, one root cause each):
            //   (1) NUMBER SHAPE: JavaScriptSerializer returns small integers
            //       as INT (the hardening case asserts `is int`); the number
            //       case now tries int -> long -> double.
            //   (2) LEGACY FLOAT LITERALS: our own writer (WriteValue below)
            //       emits bare NaN / Infinity / -Infinity for non-finite
            //       doubles (WindowLeft/Top default to NaN in Settings.cs) —
            //       JSS accepted them; System.Text.Json is strict and THREW,
            //       which made ConfigStore QUARANTINE a perfectly good
            //       config.json (-> defaults, no .bak). The strict parse
            //       stays the fast path; on JsonException with a legacy
            //       literal present, the text is normalized (outside strings
            //       only) into sentinel strings and re-parsed; the sentinels
            //       convert back to the exact double values in ElementToTree.
            try
            {
                using (var doc = System.Text.Json.JsonDocument.Parse(json))
                {
                    return ElementToTree(doc.RootElement);
                }
            }
            catch (System.Text.Json.JsonException)
            {
                if (json.IndexOf("NaN", StringComparison.Ordinal) < 0
                    && json.IndexOf("Infinity", StringComparison.Ordinal) < 0)
                {
                    throw;   // genuinely invalid — the same throw contract the net472 path has (callers catch)
                }
                using (var doc = System.Text.Json.JsonDocument.Parse(NormalizeLegacyFloatLiterals(json)))
                {
                    return ElementToTree(doc.RootElement);
                }
            }
#else
            var serializer = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            return NormalizeNumbers(serializer.DeserializeObject(json));
#endif
        }

#if NET10_0_OR_GREATER
        /// <summary>R282at-B38: the net10 reader's tree builder — the exact
        /// shape the models expect (the LabTemplate law: arrays are
        /// object[], dictionaries are Dictionary&lt;string,object&gt;).</summary>
        private static object ElementToTree(System.Text.Json.JsonElement e)
        {
            switch (e.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Object:
                {
                    var dict = new Dictionary<string, object>();
                    foreach (var prop in e.EnumerateObject())
                    {
                        dict[prop.Name] = ElementToTree(prop.Value);
                    }
                    return dict;
                }
                case System.Text.Json.JsonValueKind.Array:
                {
                    var array = new object[e.GetArrayLength()];
                    int i = 0;
                    foreach (var item in e.EnumerateArray())
                    {
                        array[i++] = ElementToTree(item);
                    }
                    return array;
                }
                case System.Text.Json.JsonValueKind.String:
                {
                    string text = e.GetString();
                    // R282at-B44: the legacy-literal sentinels (see Read) come
                    // back as the exact non-finite doubles the net472 path returns.
                    if (text == "\u0002NaN\u0002") return double.NaN;
                    if (text == "\u0002Infinity\u0002") return double.PositiveInfinity;
                    if (text == "\u0002-Infinity\u0002") return double.NegativeInfinity;
                    return text;
                }
                case System.Text.Json.JsonValueKind.True:
                    return true;
                case System.Text.Json.JsonValueKind.False:
                    return false;
                case System.Text.Json.JsonValueKind.Number:
                    // R282at-B44: the JSS shape — int when it fits (loaders and
                    // the hardening case expect it), then long, then double.
                    if (e.TryGetInt32(out int small)) return small;
                    if (e.TryGetInt64(out long whole)) return whole;
                    return e.GetDouble();
                default:
                    return null;   // null (and undefined) — the net472 path's shape
            }
        }

        /// <summary>R282at-B44: outside strings only (escape-aware), rewrite
        /// the writer's legacy NaN / Infinity / -Infinity value literals into
        /// sentinel strings the strict parser accepts. A raw U+0002 can never
        /// occur in our own output — WriteString escapes every char below
        /// 0x20 — so the sentinels are collision-proof.</summary>
        private static string NormalizeLegacyFloatLiterals(string json)
        {
            var sb = new StringBuilder(json.Length + 16);
            bool inString = false, escaped = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    sb.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') { inString = true; sb.Append(c); continue; }
                if (c == '-' && MatchAt(json, i + 1, "Infinity"))
                {
                    sb.Append("\"\\u0002-Infinity\\u0002\"");
                    i += "-Infinity".Length - 1;
                    continue;
                }
                if (c == 'N' && MatchAt(json, i, "NaN"))
                {
                    sb.Append("\"\\u0002NaN\\u0002\"");
                    i += "NaN".Length - 1;
                    continue;
                }
                if (c == 'I' && MatchAt(json, i, "Infinity"))
                {
                    sb.Append("\"\\u0002Infinity\\u0002\"");
                    i += "Infinity".Length - 1;
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool MatchAt(string s, int index, string token)
        {
            if (index < 0 || index + token.Length > s.Length) return false;
            for (int i = 0; i < token.Length; i++)
            {
                if (s[index + i] != token[i]) return false;
            }
            return true;
        }
#endif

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
#if !NET10_0_OR_GREATER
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
#endif

        // Format finite Double values for both the strict reader and the
        // Framework JavaScriptSerializer reader. Without an exponent the
        // latter first parses fractional values as Decimal, whose conversion
        // back to Double can change an ulp. This spelling remains JSON numeric.
        internal static string FormatFiniteDouble(double value)
        {
            string number = value.ToString("G17", CultureInfo.InvariantCulture);
            if (number.IndexOf('.') >= 0 && number.IndexOf('E') < 0 && number.IndexOf('e') < 0)
                return number + "E0";
            return number;
        }

        // Shared by the tree writer and streaming exporters so that both
        // the finite representation and legacy non-finite literals agree.
        internal static string FormatDouble(double value)
        {
            if (double.IsNaN(value)) return "NaN";
            if (value == double.PositiveInfinity) return "Infinity";
            if (value == double.NegativeInfinity) return "-Infinity";
            return FormatFiniteDouble(value);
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
                sb.Append(FormatDouble((double)value));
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
