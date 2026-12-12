using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class ThermalLinkText
    {
        public static IReadOnlyList<ThermalConductanceLink> Parse(string text)
        {
            if (text == null || text.Length > 262144)
                throw new ArgumentException("Thermal-link request must be text no larger than 256 Ki characters.");
            var result = new List<ThermalConductanceLink>();
            var pairs = new HashSet<string>(StringComparer.Ordinal);
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 1024)
                throw new ArgumentException("Thermal-link request exceeds 1024 lines.");
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string[] fields = line.Split('|');
                if (fields.Length != 4)
                    throw new ArgumentException("Thermal-link line " + (i + 1) + " needs ownerA|ownerB|G_W_per_K|explicit basis; pipe characters are not allowed inside fields.");
                for (int j = 0; j < fields.Length; j++)
                    fields[j] = fields[j].Trim();
                double conductance;
                if (!double.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out conductance))
                    throw new ArgumentException("Thermal-link line " + (i + 1) + " conductance must be an invariant SI number.");
                var link = new ThermalConductanceLink(new ComponentInstanceId(fields[0]),
                    new ComponentInstanceId(fields[1]), conductance, fields[3]);
                string first = string.CompareOrdinal(fields[0], fields[1]) < 0 ? fields[0] : fields[1];
                string second = first == fields[0] ? fields[1] : fields[0];
                string key = first.Length + ":" + first + ":" + second;
                if (!pairs.Add(key))
                    throw new ArgumentException("Thermal-link line " + (i + 1) + " duplicates an undirected owner pair.");
                result.Add(link);
                if (result.Count > 256)
                    throw new ArgumentException("Thermal-link request exceeds 256 explicit links.");
            }
            return result.AsReadOnly();
        }
        public static string Format(IReadOnlyList<ThermalConductanceLink> links)
        {
            if (links == null || links.Count > 256)
                throw new ArgumentException("Provide zero to 256 thermal links for request export.");
            var text = new StringBuilder("# ownerA|ownerB|G_W_per_K|explicit basis\n");
            foreach (var link in links)
            {
                if (link == null)
                    throw new ArgumentException("Cannot format a null thermal link.");
                if (link.From.Value.TrimStart().StartsWith("#", StringComparison.Ordinal) ||
                    link.From.Value != link.From.Value.Trim() || link.To.Value != link.To.Value.Trim())
                    throw new ArgumentException("Request text cannot losslessly represent comment-leading or whitespace-padded owner IDs.");
                foreach (string field in new[] { link.From.Value, link.To.Value, link.Basis })
                    if (field.IndexOfAny(new[] { '|', '\n', '\r' }) >= 0)
                        throw new ArgumentException("Thermal-link request text does not support pipes or newlines inside fields.");
                text.Append(link.From.Value).Append('|').Append(link.To.Value).Append('|')
                    .Append(link.WattsPerKelvin.ToString("G17", CultureInfo.InvariantCulture)).Append('|').Append(link.Basis).AppendLine();
            }
            return text.ToString();
        }
    }
}
