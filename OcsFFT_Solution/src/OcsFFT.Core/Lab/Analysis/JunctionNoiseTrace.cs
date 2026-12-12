using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class JunctionNoiseTracePoint
    {
        public double FrequencyHz { get; internal set; }
        public JunctionNoisePower Charged { get; internal set; }
        public JunctionNoisePower Memoryless { get; internal set; }
        public JunctionNoisePower CumulativeCharged { get; internal set; }
        public JunctionNoisePower CumulativeMemoryless { get; internal set; }
    }
    public sealed class JunctionNoiseTrace
    {
        public IReadOnlyList<int> SourceIndices { get; private set; }
        public IReadOnlyList<JunctionNoiseTracePoint> Points { get; private set; }
        public JunctionNoisePower Charged { get; private set; }
        public JunctionNoisePower Memoryless { get; private set; }
        public string Label { get; private set; }
        private JunctionNoiseTrace()
        {
        }
        public static JunctionNoiseTrace Create(JunctionNoiseReport report, IEnumerable<int> sourceIndices, string label,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null || string.IsNullOrWhiteSpace(label) || label.Length > 1024)
                throw new ArgumentException("A source trace requires a complete report and explicit label.");
            report.Validate(cancellation);
            var indices = new List<int>();
            var seen = new HashSet<int>();
            if (sourceIndices == null)
                for (int i = 0; i < report.Sources.Count; i++)
                    indices.Add(i);
            else
                foreach (int index in sourceIndices)
                {
                    if (index < 0 || index >= report.Sources.Count || !seen.Add(index))
                        throw new ArgumentException("Noise trace source indices must be unique and retained.");
                    indices.Add(index);
                }
            if (indices.Count == 0)
                throw new ArgumentException("Select at least one independent source for a trace.");
            indices.Sort();
            var rows = new List<JunctionNoiseTracePoint>();
            var ci = JunctionNoiseAlgebra.Empty();
            var mi = JunctionNoiseAlgebra.Empty();
            foreach (var point in report.Points)
            {
                cancellation.ThrowIfCancellationRequested();
                var cp = new List<JunctionNoisePower>();
                var mp = new List<JunctionNoisePower>();
                foreach (int index in indices)
                {
                    cp.Add(JunctionNoiseAlgebra.Source(point.Transfers[index], report.Sources[index], point.FrequencyHz, report.Request, true));
                    mp.Add(JunctionNoiseAlgebra.Source(point.Transfers[index], report.Sources[index], point.FrequencyHz, report.Request, false));
                }
                var c = JunctionNoiseAlgebra.Sum(cp);
                var m = JunctionNoiseAlgebra.Sum(mp);
                if (rows.Count > 0)
                {
                    var left = rows[rows.Count - 1];
                    ci = JunctionNoiseAlgebra.Trapezoid(ci, left.Charged, c, point.FrequencyHz - left.FrequencyHz);
                    mi = JunctionNoiseAlgebra.Trapezoid(mi, left.Memoryless, m, point.FrequencyHz - left.FrequencyHz);
                }
                rows.Add(new JunctionNoiseTracePoint
                {
                    FrequencyHz = point.FrequencyHz,
                    Charged = c,
                    Memoryless = m,
                    CumulativeCharged = ci,
                    CumulativeMemoryless = mi
                });
            }
            return new JunctionNoiseTrace
            {
                SourceIndices = indices.AsReadOnly(),
                Label = label.Trim(),
                Points = rows.AsReadOnly(),
                Charged = ci,
                Memoryless = mi
            };
        }
        public static JunctionNoiseTrace ForOwner(JunctionNoiseReport report, Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId owner,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null || owner.IsEmpty)
                throw new ArgumentException("Trace owner must be specified.");
            var indices = new List<int>();
            for (int i = 0; i < report.Sources.Count; i++)
                if (report.Sources[i].Owner == owner)
                    indices.Add(i);
            return Create(report, indices, "Owner " + owner.Value, cancellation);
        }
        public static JunctionNoiseTrace ForKind(JunctionNoiseReport report, JunctionNoiseKind kind,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null || !Enum.IsDefined(typeof(JunctionNoiseKind), kind))
                throw new ArgumentException("Select a defined noise source kind.");
            var indices = new List<int>();
            for (int i = 0; i < report.Sources.Count; i++)
                if (report.Sources[i].Kind == kind)
                    indices.Add(i);
            return Create(report, indices, "Kind " + kind, cancellation);
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        public string ToCsv()
        {
            string text = Label;
            if ("=+-@".IndexOf(text.TrimStart()[0]) >= 0)
                text = "'" + text;
            var csv = new StringBuilder("# Selected independent source trace; PSDs add before coherence, RMS or phase is calculated\n");
            csv.Append("# label,\"").Append(text.Replace("\"", "\"\"")).AppendLine("\"");
            csv.Append("# source_indices");
            foreach (int index in SourceIndices)
                csv.Append(',').Append(index);
            csv.AppendLine();
            csv.AppendLine("frequency_Hz,model,A_PSD_V2_per_Hz,B_PSD_V2_per_Hz,cross_real_V2_per_Hz,cross_imag_V2_per_Hz,difference_PSD_V2_per_Hz,cumulative_A_V2,cumulative_B_V2,cumulative_difference_V2");
            foreach (var point in Points)
                foreach (bool charged in new[] { true, false })
                {
                    var power = charged ? point.Charged : point.Memoryless;
                    var integral = charged ? point.CumulativeCharged : point.CumulativeMemoryless;
                    csv.Append(N(point.FrequencyHz)).Append(',').Append(charged ? "charged" : "memoryless").Append(',')
                        .Append(N(power.A)).Append(',').Append(N(power.B)).Append(',').Append(N(power.Cross.Real)).Append(',')
                        .Append(N(power.Cross.Imaginary)).Append(',').Append(N(power.Difference)).Append(',')
                        .Append(N(integral.A)).Append(',').Append(N(integral.B)).Append(',').Append(N(integral.Difference)).AppendLine();
                }
            return csv.ToString();
        }
    }
}
