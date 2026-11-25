// Synthetic System.Web.Extensions substitute for the focused Linux probes.
// Models the documented Framework primitive-number selection and the product's
// legacy non-finite literals, not all JavaScriptSerializer behavior. This is
// NOT Microsoft System.Web.Extensions and must never be shipped with the app.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
[assembly: AssemblyVersion("4.0.0.0")]
namespace System.Web.Script.Serialization
{
    public sealed class JavaScriptSerializer
    {
        public int MaxJsonLength { get; set; }
        public object DeserializeObject(string input)
        {
            if (input == null) throw new ArgumentNullException("input");
            if (MaxJsonLength > 0 && input.Length > MaxJsonLength) throw new ArgumentException("JSON exceeds the synthetic model limit.");
            string prefix = "\u0002model-" + Guid.NewGuid().ToString("N") + "-";
            try
            {
                using (var doc = JsonDocument.Parse(NormalizeNonFinite(input, prefix), new JsonDocumentOptions { MaxDepth = 100 }))
                    return Read(doc.RootElement, prefix);
            }
            catch (JsonException ex) { throw new ArgumentException("Invalid JSON in the synthetic Framework reader model.", ex); }
        }
        private static bool Boundary(char c)
        { return char.IsWhiteSpace(c) || c == ',' || c == ']' || c == '}' || c == ':' || c == '[' || c == '{'; }
        private static string NormalizeNonFinite(string input, string prefix)
        {
            var output = new StringBuilder(input.Length); bool quoted = false, escaped = false;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (quoted)
                {
                    output.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') quoted = false;
                    continue;
                }
                if (c == '"') { quoted = true; output.Append(c); continue; }
                string token = null;
                if (i + 9 <= input.Length && string.CompareOrdinal(input, i, "-Infinity", 0, 9) == 0) token = "-Infinity";
                else if (i + 8 <= input.Length && string.CompareOrdinal(input, i, "Infinity", 0, 8) == 0) token = "Infinity";
                else if (i + 3 <= input.Length && string.CompareOrdinal(input, i, "NaN", 0, 3) == 0) token = "NaN";
                if (token != null && (i == 0 || Boundary(input[i - 1]))
                    && (i + token.Length == input.Length || Boundary(input[i + token.Length])))
                {
                    // U+0002 is escaped so the strict parser accepts it.
                    output.Append('"').Append("\\u0002").Append(prefix.Substring(1)).Append(token).Append('"');
                    i += token.Length - 1;
                }
                else output.Append(c);
            }
            return output.ToString();
        }
        private static object Read(JsonElement e, string prefix)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                    var d = new Dictionary<string, object>();
                    foreach (var p in e.EnumerateObject()) d[p.Name] = Read(p.Value, prefix);
                    return d;
                case JsonValueKind.Array:
                    var a = new List<object>(); foreach (var x in e.EnumerateArray()) a.Add(Read(x, prefix)); return a.ToArray();
                case JsonValueKind.String:
                    string text = e.GetString();
                    if (text == prefix + "NaN") return double.NaN;
                    if (text == prefix + "Infinity") return double.PositiveInfinity;
                    if (text == prefix + "-Infinity") return double.NegativeInfinity;
                    return text;
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                case JsonValueKind.Null: return null;
                case JsonValueKind.Number:
                    string s = e.GetRawText(); int i; long l; decimal m;
                    if (s.IndexOf('e') < 0 && s.IndexOf('E') < 0)
                    {
                        if (s.IndexOf('.') < 0 && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) return i;
                        if (s.IndexOf('.') < 0 && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
                        if (decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out m)) return m;
                    }
                    return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
                default: throw new InvalidOperationException("Unsupported synthetic JSON token.");
            }
        }
    }
}
