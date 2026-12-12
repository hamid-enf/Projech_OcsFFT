using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class ElectrothermalMapText
    {
        private static double Number(string value, int line)
        {
            double result;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) || !double.IsFinite(result))
                throw new ArgumentException("Map request line " + line + " needs finite invariant SI numbers.");
            return result;
        }
        private static int Integer(string value, int line)
        {
            int result;
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
                throw new ArgumentException("Map request line " + line + " needs an integer count.");
            return result;
        }
        private static double? Bound(string value, int line)
        {
            return value == "-" ? (double?)null : Number(value, line);
        }
        private static ElectrothermalMapAxis Axis(string values, string unit, string basis, int line)
        {
            string[] fields = values.Split(',');
            if (fields.Length > 32)
                throw new ArgumentException("Map axis exceeds 32 explicit values.");
            var result = new List<double>();
            foreach (string field in fields)
                result.Add(Number(field.Trim(), line));
            return new ElectrothermalMapAxis(result, unit, basis);
        }
        public static ElectrothermalMapRequest Parse(string text)
        {
            if (text == null || text.Length > 65536)
                throw new ArgumentException("Operating-map request must be <=65536 characters.");
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 128)
                throw new ArgumentException("Operating-map request exceeds 128 lines.");
            ComponentInstanceId source = default(ComponentInstanceId);
            ElectrothermalMapAxis ambient = null;
            ElectrothermalMapAxis bias = null;
            ElectrothermalMapBand band = null;
            AcExcitation drive = default(AcExcitation);
            string driveBasis = null;
            var limits = new List<ElectrothermalMapLimit>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string[] fields = line.Split('|');
                for (int j = 0; j < fields.Length; j++)
                    fields[j] = fields[j].Trim();
                string key = fields[0];
                if (key != "limit" && !seen.Add(key))
                    throw new ArgumentException("Duplicate map request field: " + key);
                switch (key)
                {
                    case "source":
                        Need(fields, 2, i + 1);
                        source = new ComponentInstanceId(fields[1]);
                        break;
                    case "ambient":
                        Need(fields, 3, i + 1);
                        ambient = Axis(fields[1], "degC", fields[2], i + 1);
                        break;
                    case "bias":
                        Need(fields, 4, i + 1);
                        bias = Axis(fields[2], fields[1], fields[3], i + 1);
                        break;
                    case "band":
                        Need(fields, 5, i + 1);
                        band = new ElectrothermalMapBand(Number(fields[1], i + 1), Number(fields[2], i + 1),
                            Integer(fields[3], i + 1), Number(fields[4], i + 1));
                        break;
                    case "drive":
                        Need(fields, 4, i + 1);
                        drive = new AcExcitation(Number(fields[1], i + 1), Number(fields[2], i + 1));
                        driveBasis = fields[3];
                        break;
                    case "limit":
                        Need(fields, 7, i + 1);
                        ElectrothermalMapMetric metric;
                        if (!Enum.TryParse(fields[2], false, out metric) || !Enum.IsDefined(typeof(ElectrothermalMapMetric), metric) ||
                            metric.ToString() != fields[2])
                            throw new ArgumentException("Map request limit needs an exact named metric, not an enum number.");
                        var owner = fields[3] == "-" ? default(ComponentInstanceId) : new ComponentInstanceId(fields[3]);
                        limits.Add(new ElectrothermalMapLimit(fields[1], metric, owner, Bound(fields[4], i + 1),
                            Bound(fields[5], i + 1), fields[6]));
                        if (limits.Count > 32)
                            throw new ArgumentException("Map request exceeds 32 limit rows.");
                        break;
                    default:
                        throw new ArgumentException("Unknown operating-map request field on line " + (i + 1) + ": " + key);
                }
            }
            foreach (string required in new[] { "source", "ambient", "bias", "band", "drive" })
                if (!seen.Contains(required))
                    throw new ArgumentException("Missing operating-map request field: " + required);
            return new ElectrothermalMapRequest(source, ambient, bias, band, drive, driveBasis, limits);
        }
        private static void Need(string[] fields, int count, int line)
        {
            if (fields.Length != count)
                throw new ArgumentException("Operating-map request line " + line + " requires exactly " + count + " pipe-separated fields.");
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string B(double? value)
        {
            return value.HasValue ? N(value.Value) : "-";
        }
        private static string Field(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('|') || value.Contains('\r') || value.Contains('\n'))
                throw new ArgumentException("Map request field cannot be losslessly encoded as a single pipe-separated field.");
            return value;
        }
        private static string Values(IReadOnlyList<double> values)
        {
            var text = new StringBuilder();
            foreach (double value in values)
            {
                if (text.Length > 0)
                    text.Append(',');
                text.Append(N(value));
            }
            return text.ToString();
        }
        public static string Format(ElectrothermalMapRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            var text = new StringBuilder("# Explicit operating-map request. DC bias and AC drive are independent.\n");
            text.Append("source|").Append(Field(request.Source.Value)).AppendLine();
            text.Append("ambient|").Append(Values(request.Ambient.Values)).Append('|').Append(Field(request.Ambient.Basis)).AppendLine();
            text.Append("bias|").Append(request.Bias.Unit).Append('|').Append(Values(request.Bias.Values)).Append('|')
                .Append(Field(request.Bias.Basis)).AppendLine();
            text.Append("band|").Append(N(request.Band.StartHz)).Append('|').Append(N(request.Band.StopHz)).Append('|')
                .Append(request.Band.Points.ToString(CultureInfo.InvariantCulture)).Append('|').Append(N(request.Band.PhaseFloorVolts)).AppendLine();
            text.Append("drive|").Append(N(request.Drive.Real)).Append('|').Append(N(request.Drive.Imaginary)).Append('|')
                .Append(Field(request.DriveBasis)).AppendLine();
            foreach (var limit in request.Limits)
                text.Append("limit|").Append(Field(limit.Name)).Append('|').Append(limit.Metric).Append('|')
                    .Append(limit.Owner.IsEmpty ? "-" : Field(limit.Owner.Value)).Append('|').Append(B(limit.Minimum))
                    .Append('|').Append(B(limit.Maximum)).Append('|').Append(Field(limit.Basis)).AppendLine();
            string result = text.ToString();
            // Reparse for bounds and all cross-field constraints, not just formatting.
            Parse(result);
            return result;
        }
    }
}
