using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class ThermalModulationText
    {
        private static double Number(string text, int line)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
                throw new ArgumentException("Thermal modulation line " + line + " requires finite invariant SI numbers.");
            return value;
        }
        public static ThermalModulationRequest Parse(string text)
        {
            if (text == null || text.Length > 32768)
                throw new ArgumentException("Thermal modulation request exceeds 32768 characters.");
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 64)
                throw new ArgumentException("Thermal modulation request exceeds 64 lines.");
            double start = 0;
            double stop = 0;
            int points = 0;
            double budget = 0;
            double floor = 0;
            double portFloor = 0;
            bool requireDecay = true;
            string basis = null;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var drives = new List<ThermalHarmonicDrive>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string[] fields = line.Split('|');
                for (int j = 0; j < fields.Length; j++)
                    fields[j] = fields[j].Trim();
                string key = fields[0];
                if (key != "heat" && !seen.Add(key))
                    throw new ArgumentException("Duplicate thermal modulation singleton field: " + key);
                switch (key)
                {
                    case "band":
                        if (fields.Length != 4 || !int.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out points))
                            throw new ArgumentException("Thermal band needs band|start_Hz|stop_Hz|integer_points.");
                        start = Number(fields[1], i + 1);
                        stop = Number(fields[2], i + 1);
                        break;
                    case "excursion":
                        if (fields.Length != 3)
                            throw new ArgumentException("Thermal excursion needs excursion|max_peak_K|phase_floor_K.");
                        budget = Number(fields[1], i + 1);
                        floor = Number(fields[2], i + 1);
                        break;
                    case "portfloor":
                        if (fields.Length != 2)
                            throw new ArgumentException("Unit thermal impedance phase floor needs portfloor|K_per_W.");
                        portFloor = Number(fields[1], i + 1);
                        break;
                    case "decay":
                        if (fields.Length != 2 || fields[1] != "required" && fields[1] != "formal")
                            throw new ArgumentException("Thermal decay policy must be decay|required or decay|formal.");
                        requireDecay = fields[1] == "required";
                        break;
                    case "basis":
                        if (fields.Length != 2)
                            throw new ArgumentException("Thermal modulation needs basis|explicit quasi-static/small-signal assumption.");
                        basis = fields[1];
                        break;
                    case "heat":
                        if (fields.Length != 5)
                            throw new ArgumentException("Heat row needs heat|owner|real_peak_W|imag_peak_W|basis.");
                        drives.Add(new ThermalHarmonicDrive(new ComponentInstanceId(fields[1]), Number(fields[2], i + 1), Number(fields[3], i + 1), fields[4]));
                        if (drives.Count > 16)
                            throw new ArgumentException("Thermal request exceeds sixteen heat drives.");
                        break;
                    default:
                        throw new ArgumentException("Unknown thermal modulation field: " + key);
                }
            }
            foreach (string key in new[] { "band", "excursion", "decay", "basis", "portfloor" })
                if (!seen.Contains(key))
                    throw new ArgumentException("Missing thermal modulation request field: " + key);
            return new ThermalModulationRequest(start, stop, points, budget, floor, drives, basis, requireDecay, portFloor);
        }
        private static string Field(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Contains('|') || value.Contains('\r') || value.Contains('\n'))
                throw new ArgumentException("Thermal request field cannot be losslessly encoded.");
            return value;
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        public static string Format(ThermalModulationRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            var text = new StringBuilder("# Small-signal external heat modulation; electrically quasi-static, not full coupled electrical AC\n");
            text.Append("band|").Append(N(request.StartHz)).Append('|').Append(N(request.StopHz)).Append('|')
                .Append(request.Points.ToString(CultureInfo.InvariantCulture)).AppendLine();
            text.Append("excursion|").Append(N(request.MaximumPeakKelvin)).Append('|').Append(N(request.PhaseFloorKelvin)).AppendLine();
            text.Append("portfloor|").Append(N(request.UnitHeatPhaseFloorKelvinPerWatt)).AppendLine();
            text.Append("decay|").AppendLine(request.RequireComputedDecay ? "required" : "formal");
            text.Append("basis|").Append(Field(request.Basis)).AppendLine();
            foreach (var drive in request.Drives)
                text.Append("heat|").Append(Field(drive.Owner.Value)).Append('|').Append(N(drive.PeakWatts.Real)).Append('|')
                    .Append(N(drive.PeakWatts.Imaginary)).Append('|').Append(Field(drive.Basis)).AppendLine();
            string result = text.ToString();
            Parse(result);
            return result;
        }
    }
}
