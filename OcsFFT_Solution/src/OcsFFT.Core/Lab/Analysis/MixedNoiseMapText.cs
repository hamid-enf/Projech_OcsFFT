using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class MixedNoiseMapText
    {
        private static double Number(string text, int line)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
                throw new ArgumentException("Mixed-noise request line " + line + " requires finite invariant SI numbers.");
            return value;
        }
        public static MixedNoiseMapSettings Parse(string text)
        {
            if (text == null || text.Length > 32768)
                throw new ArgumentException("Mixed-noise settings text exceeds 32768 characters.");
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 64)
                throw new ArgumentException("Mixed-noise settings exceed 64 lines.");
            double pole = 0;
            int bands = 0;
            bool hasPole = false;
            bool hasBands = false;
            var limits = new List<MixedNoiseMapLimit>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;
                string[] fields = line.Split('|');
                for (int j = 0; j < fields.Length; j++)
                    fields[j] = fields[j].Trim();
                switch (fields[0])
                {
                    case "receiver":
                        if (hasPole || fields.Length != 2)
                            throw new ArgumentException("Noise settings need one receiver|pole_Hz row; zero explicitly disables weighting.");
                        pole = Number(fields[1], i + 1);
                        hasPole = true;
                        break;
                    case "bands":
                        if (hasBands || fields.Length != 2 || !int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out bands))
                            throw new ArgumentException("Noise settings need one bands|integer_count row.");
                        hasBands = true;
                        break;
                    case "limit":
                        if (fields.Length != 6)
                            throw new ArgumentException("Noise limit row needs limit|name|start_Hz|stop_Hz|max_RMS_V|basis.");
                        limits.Add(new MixedNoiseMapLimit(fields[1], Number(fields[2], i + 1), Number(fields[3], i + 1),
                            Number(fields[4], i + 1), fields[5]));
                        if (limits.Count > 16)
                            throw new ArgumentException("Mixed-noise request exceeds sixteen limits.");
                        break;
                    default:
                        throw new ArgumentException("Unknown mixed-noise setting on line " + (i + 1) + ": " + fields[0]);
                }
            }
            if (!hasPole || !hasBands)
                throw new ArgumentException("Explicit receiver and bands rows are required; no silently assumed receiver model.");
            return new MixedNoiseMapSettings(pole, bands, limits);
        }
        private static string Field(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text != text.Trim() || text.Contains('|') || text.Contains('\r') || text.Contains('\n'))
                throw new ArgumentException("Noise request field cannot be encoded losslessly as one pipe-separated field.");
            return text;
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        public static string Format(MixedNoiseMapSettings settings)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));
            var text = new StringBuilder("# Mixed thermal/noise map settings. Operating/thermal requests are separate.\n");
            text.Append("receiver|").Append(N(settings.ReceiverPoleHz)).AppendLine();
            text.Append("bands|").Append(settings.AuditBands.ToString(CultureInfo.InvariantCulture)).AppendLine();
            foreach (var limit in settings.Limits)
                text.Append("limit|").Append(Field(limit.Name)).Append('|').Append(N(limit.StartHz)).Append('|').Append(N(limit.StopHz))
                    .Append('|').Append(N(limit.MaximumRmsVolts)).Append('|').Append(Field(limit.Basis)).AppendLine();
            string result = text.ToString();
            Parse(result);
            return result;
        }
    }
}
