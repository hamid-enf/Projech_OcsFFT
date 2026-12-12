using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class ThermalSurfaceText
    {
        public static IReadOnlyList<ThermalSurfaceBoundary> Parse(string text)
        {
            if (text == null || text.Length > 131072)
                throw new ArgumentException("Thermal surface request must be bounded text <=128 Ki characters.");
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 256)
                throw new ArgumentException("Thermal surface request exceeds 256 lines.");
            var result = new List<ThermalSurfaceBoundary>();
            var owners = new HashSet<ComponentInstanceId>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string[] fields = line.Split('|');
                if (fields.Length != 5)
                    throw new ArgumentException("Surface line " + (i + 1) + " needs owner|area_m2|emissivity|h_W_per_m2K|explicit basis.");
                for (int j = 0; j < fields.Length; j++)
                    fields[j] = fields[j].Trim();
                var values = new double[3];
                for (int j = 0; j < values.Length; j++)
                    if (!double.TryParse(fields[j + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out values[j]))
                        throw new ArgumentException("Surface line " + (i + 1) + " requires invariant SI numeric fields.");
                var boundary = new ThermalSurfaceBoundary(new ComponentInstanceId(fields[0]), values[0], values[1], values[2], fields[4]);
                if (!owners.Add(boundary.Component))
                    throw new ArgumentException("Duplicate thermal surface owner; combine area/mechanisms explicitly.");
                result.Add(boundary);
                if (result.Count > 64)
                    throw new ArgumentException("Thermal surface request exceeds 64 explicit owners.");
            }
            return result.AsReadOnly();
        }
        public static string Format(IReadOnlyList<ThermalSurfaceBoundary> boundaries)
        {
            if (boundaries == null || boundaries.Count > 64)
                throw new ArgumentException("Provide up to 64 explicit thermal surfaces for request text.");
            var text = new StringBuilder("# owner|area_m2|emissivity|h_W_per_m2K|explicit basis\n");
            var owners = new HashSet<ComponentInstanceId>();
            foreach (var boundary in boundaries)
            {
                if (boundary == null || !owners.Add(boundary.Component))
                    throw new ArgumentException("Null or duplicate thermal boundary cannot be formatted.");
                string owner = boundary.Component.Value;
                if (owner != owner.Trim() || owner.StartsWith("#", StringComparison.Ordinal))
                    throw new ArgumentException("Surface owner cannot roundtrip comment-leading/whitespace-padded request text.");
                foreach (string field in new[] { owner, boundary.Basis })
                    if (field.IndexOfAny(new[] { '|', '\r', '\n' }) >= 0)
                        throw new ArgumentException("Surface request does not allow pipes/newlines inside fields.");
                text.Append(owner).Append('|').Append(boundary.AreaSquareMetres.ToString("G17", CultureInfo.InvariantCulture))
                    .Append('|').Append(boundary.Emissivity.ToString("G17", CultureInfo.InvariantCulture))
                    .Append('|').Append(boundary.ConvectionWattsPerSquareMetreKelvin.ToString("G17", CultureInfo.InvariantCulture))
                    .Append('|').Append(boundary.Basis).AppendLine();
            }
            return text.ToString();
        }
    }
}
