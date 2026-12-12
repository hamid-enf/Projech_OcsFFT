using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class JunctionNoiseText
    {
        private static double Number(string value)
        {
            double result;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) || !double.IsFinite(result))
                throw new ArgumentException("Junction noise requires finite invariant SI numbers.");
            return result;
        }
        private static void Need(string[] fields, int count)
        {
            if (fields.Length != count)
                throw new ArgumentException("Wrong junction noise field count for " + fields[0]);
        }
        public static JunctionNoiseRequest Parse(string text)
        {
            if (text == null || text.Length > 131072)
                throw new ArgumentException("Junction noise text exceeds 128 Ki characters.");
            string[] lines = text.Replace("\r", "").Split('\n');
            if (lines.Length > 128)
                throw new ArgumentException("Junction noise text exceeds 128 lines.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var specifications = new List<DiodeChargeSpecification>();
            ElectrothermalMapBand band = null;
            double step = 0, ceiling = 0, poleA = 0, poleB = 0;
            NetId a = default(NetId), b = default(NetId), reference = default(NetId);
            string basis = null;
            bool frozen = false;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                var fields = line.Split('|');
                for (int i = 0; i < fields.Length; i++)
                    fields[i] = fields[i].Trim();
                string key = fields[0];
                if (key != "diode" && !seen.Add(key))
                    throw new ArgumentException("Duplicate junction noise singleton: " + key);
                switch (key)
                {
                    case "band":
                        Need(fields, 4);
                        int count;
                        if (!int.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out count))
                            throw new ArgumentException("Junction noise sample count must be integer.");
                        band = new ElectrothermalMapBand(Number(fields[1]), Number(fields[2]), count, 1e-12);
                        break;
                    case "outputs":
                        Need(fields, 4);
                        a = new NetId(fields[1]);
                        b = new NetId(fields[2]);
                        reference = new NetId(fields[3]);
                        break;
                    case "receiver":
                        Need(fields, 3);
                        poleA = Number(fields[1]);
                        poleB = Number(fields[2]);
                        break;
                    case "white":
                        Need(fields, 3);
                        if (fields[1] != "n1-independent-carriers")
                            throw new ArgumentException("Explicit white|n1-independent-carriers|ceiling_Hz acknowledgement required.");
                        ceiling = Number(fields[2]);
                        break;
                    case "audit":
                        Need(fields, 2);
                        step = Number(fields[1]);
                        break;
                    case "thermal":
                        Need(fields, 2);
                        if (fields[1] != "refuse" && fields[1] != "frozen")
                            throw new ArgumentException("Choose thermal refuse or frozen explicitly.");
                        frozen = fields[1] == "frozen";
                        break;
                    case "basis":
                        Need(fields, 2);
                        basis = fields[1];
                        break;
                    case "diode":
                        Need(fields, 11);
                        specifications.Add(new DiodeChargeSpecification(new ComponentInstanceId(fields[1]), Number(fields[2]),
                            Number(fields[3]), Number(fields[4]), Number(fields[5]), Number(fields[6]), Number(fields[7]),
                            Number(fields[8]), Number(fields[9]), fields[10]));
                        if (specifications.Count > 64)
                            throw new ArgumentException("At most 64 junction noise diode specifications.");
                        break;
                    default:
                        throw new ArgumentException("Unknown junction noise row: " + key);
                }
            }
            foreach (string key in new[] { "band", "outputs", "receiver", "white", "audit", "thermal", "basis" })
                if (!seen.Contains(key))
                    throw new ArgumentException("Missing required junction noise row: " + key);
            return new JunctionNoiseRequest(band, step, ceiling, poleA, poleB, a, b, reference, specifications, basis, frozen);
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Field(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('|') || value.Contains('\r') || value.Contains('\n'))
                throw new ArgumentException("Junction noise request field cannot roundtrip losslessly.");
            return value;
        }
        public static string Format(JunctionNoiseRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            var text = new StringBuilder("# White low-frequency independent-carrier noise through explicit junction charge; NOT calibrated wideband noise\n");
            text.Append("band|").Append(N(request.Band.StartHz)).Append('|').Append(N(request.Band.StopHz)).Append('|').Append(request.Band.Points).AppendLine();
            text.Append("outputs|").Append(Field(request.OutputA.Value)).Append('|').Append(Field(request.OutputB.Value)).Append('|').Append(Field(request.Reference.Value)).AppendLine();
            text.Append("receiver|").Append(N(request.ReceiverAPoleHz)).Append('|').Append(N(request.ReceiverBPoleHz)).AppendLine();
            text.Append("white|n1-independent-carriers|").Append(N(request.WhiteNoiseCeilingHz)).AppendLine();
            text.Append("audit|").Append(N(request.DerivativeStepVolts)).AppendLine();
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
