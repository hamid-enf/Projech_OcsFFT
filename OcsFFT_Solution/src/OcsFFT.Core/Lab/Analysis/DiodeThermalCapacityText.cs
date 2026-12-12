using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class DiodeThermalCapacityText
    {
        public static IReadOnlyList<DiodeThermalCapacity> Parse(string text)
        {
            if (text == null || text.Length > 131072)
                throw new ArgumentException("Diode thermal capacity request exceeds 128 Ki characters or is null.");
            var result = new List<DiodeThermalCapacity>();
            var owners = new HashSet<ComponentInstanceId>();
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 256)
                throw new ArgumentException("Capacity request exceeds 256 lines.");
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string[] fields = line.Split('|');
                if (fields.Length != 3)
                    throw new ArgumentException("Capacity line " + (i + 1) + " needs diodeOwner|capacity_J_per_K|explicit basis.");
                for (int j = 0; j < fields.Length; j++)
                    fields[j] = fields[j].Trim();
                double capacity;
                if (!double.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out capacity))
                    throw new ArgumentException("Capacity line " + (i + 1) + " needs an invariant SI numeric capacity.");
                var model = new DiodeThermalCapacity(new ComponentInstanceId(fields[0]), capacity, fields[2]);
                if (!owners.Add(model.Component))
                    throw new ArgumentException("Duplicate owner in thermal capacity request.");
                result.Add(model);
                if (result.Count > 64)
                    throw new ArgumentException("Capacity request exceeds 64 diodes.");
            }
            return result.AsReadOnly();
        }
        public static string Format(IReadOnlyList<DiodeThermalCapacity> capacities)
        {
            if (capacities == null || capacities.Count > 64)
                throw new ArgumentException("Provide at most 64 capacity models for request text.");
            var text = new StringBuilder("# diodeOwner|capacity_J_per_K|explicit basis\n");
            var owners = new HashSet<ComponentInstanceId>();
            foreach (var capacity in capacities)
            {
                if (capacity == null || !owners.Add(capacity.Component))
                    throw new ArgumentException("Null or duplicate capacity model cannot be formatted.");
                string owner = capacity.Component.Value;
                if (owner != owner.Trim() || owner.StartsWith("#", StringComparison.Ordinal))
                    throw new ArgumentException("Capacity request cannot losslessly encode comment-leading/whitespace-padded owner.");
                foreach (string field in new[] { owner, capacity.Basis })
                    if (field.IndexOfAny(new[] { '|', '\n', '\r' }) >= 0)
                        throw new ArgumentException("Capacity request fields cannot contain pipes or newlines.");
                text.Append(owner).Append('|').Append(capacity.JoulesPerKelvin.ToString("G17", CultureInfo.InvariantCulture))
                    .Append('|').Append(capacity.Basis).AppendLine();
            }
            return text.ToString();
        }
    }
}
