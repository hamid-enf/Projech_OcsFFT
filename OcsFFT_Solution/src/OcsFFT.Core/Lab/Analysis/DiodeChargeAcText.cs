using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class DiodeChargeAcText
    {
        private static double Number(string text, int line)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
                throw new ArgumentException("Diode charge request line " + line + " requires finite invariant SI numbers.");
            return value;
        }
        private static void Need(string[] fields, int count, int line)
        {
            if (fields.Length != count)
                throw new ArgumentException("Diode charge request line " + line + " requires exactly " + count + " pipe-separated fields.");
        }
        public static DiodeChargeAcRequest Parse(string text)
        {
            if (text == null || text.Length > 131072)
                throw new ArgumentException("Charge AC request must be bounded text <=128 Ki characters.");
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 128)
                throw new ArgumentException("Charge AC request exceeds 128 lines.");
            ComponentInstanceId source = default(ComponentInstanceId);
            AcExcitation drive = default(AcExcitation);
            ElectrothermalMapBand band = null;
            double step = 0;
            double peak = 0;
            bool frozen = false;
            string basis = null;
            var specifications = new List<DiodeChargeSpecification>();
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
                if (key != "diode" && !seen.Add(key))
                    throw new ArgumentException("Duplicate charge AC singleton field: " + key);
                switch (key)
                {
                    case "source":
                        Need(fields, 4, i + 1);
                        source = new ComponentInstanceId(fields[1]);
                        drive = new AcExcitation(Number(fields[2], i + 1), Number(fields[3], i + 1));
                        break;
                    case "band":
                        Need(fields, 5, i + 1);
                        int points;
                        if (!int.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out points))
                            throw new ArgumentException("Charge AC band point count must be an integer.");
                        band = new ElectrothermalMapBand(Number(fields[1], i + 1), Number(fields[2], i + 1), points, Number(fields[4], i + 1));
                        break;
                    case "audit":
                        Need(fields, 3, i + 1);
                        step = Number(fields[1], i + 1);
                        peak = Number(fields[2], i + 1);
                        break;
                    case "thermal":
                        Need(fields, 2, i + 1);
                        if (fields[1] != "refuse" && fields[1] != "frozen")
                            throw new ArgumentException("Charge AC thermal policy must explicitly be 'refuse' or 'frozen'.");
                        frozen = fields[1] == "frozen";
                        break;
                    case "basis":
                        Need(fields, 2, i + 1);
                        basis = fields[1];
                        break;
                    case "diode":
                        Need(fields, 11, i + 1);
                        specifications.Add(new DiodeChargeSpecification(new ComponentInstanceId(fields[1]), Number(fields[2], i + 1),
                            Number(fields[3], i + 1), Number(fields[4], i + 1), Number(fields[5], i + 1), Number(fields[6], i + 1),
                            Number(fields[7], i + 1), Number(fields[8], i + 1), Number(fields[9], i + 1), fields[10]));
                        if (specifications.Count > 64)
                            throw new ArgumentException("Charge AC request exceeds 64 diode models.");
                        break;
                    default:
                        throw new ArgumentException("Unknown charge AC request field: " + key);
                }
            }
            foreach (string key in new[] { "source", "band", "audit", "thermal", "basis" })
                if (!seen.Contains(key))
                    throw new ArgumentException("Missing explicit charge AC field: " + key);
            return new DiodeChargeAcRequest(source, drive, band, step, peak, specifications, basis, frozen);
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Field(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('|') || value.Contains('\r') || value.Contains('\n'))
                throw new ArgumentException("Charge AC text field cannot be encoded losslessly.");
            return value;
        }
        public static string Format(DiodeChargeAcRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            var text = new StringBuilder("# Explicit diode depletion/diffusion charge AC; not reverse recovery, avalanche or noise\n");
            text.Append("source|").Append(Field(request.DrivenSource.Value)).Append('|').Append(N(request.Drive.Real)).Append('|').Append(N(request.Drive.Imaginary)).AppendLine();
            text.Append("band|").Append(N(request.Band.StartHz)).Append('|').Append(N(request.Band.StopHz)).Append('|')
                .Append(request.Band.Points.ToString(CultureInfo.InvariantCulture)).Append('|').Append(N(request.Band.PhaseFloorVolts)).AppendLine();
            text.Append("audit|").Append(N(request.DerivativeStepVolts)).Append('|').Append(N(request.MaximumJunctionPeakVolts)).AppendLine();
            text.Append("thermal|").AppendLine(request.AcceptFrozenThermalModels ? "frozen" : "refuse");
            text.Append("basis|").Append(Field(request.Basis)).AppendLine();
            foreach (var spec in request.Specifications)
                text.Append("diode|").Append(Field(spec.Owner.Value)).Append('|').Append(N(spec.ZeroBiasFarads)).Append('|')
                    .Append(N(spec.JunctionPotentialVolts)).Append('|').Append(N(spec.GradingCoefficient)).Append('|')
                    .Append(N(spec.ForwardContinuationFraction)).Append('|').Append(N(spec.TransitSeconds)).Append('|')
                    .Append(N(spec.MinimumJunctionVolts)).Append('|').Append(N(spec.MaximumJunctionVolts)).Append('|')
                    .Append(N(spec.MaximumFrequencyHz)).Append('|').Append(Field(spec.Basis)).AppendLine();
            string result = text.ToString();
            Parse(result);
            return result;
        }
    }
}
