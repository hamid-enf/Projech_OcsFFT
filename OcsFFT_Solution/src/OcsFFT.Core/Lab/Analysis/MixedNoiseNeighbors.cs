using System;
using System.Collections.Generic;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MixedNoiseNeighbor
    {
        public string Axis { get; internal set; }
        public int LeftScenario { get; internal set; }
        public int RightScenario { get; internal set; }
        public double LeftCoordinate { get; internal set; }
        public double RightCoordinate { get; internal set; }
        public double RmsChangeVolts { get; internal set; }
        public double VarianceChange { get; internal set; }
        public double RmsSecantPerAxisUnit { get; internal set; }
        public double? VarianceRatio { get; internal set; }
        public bool RmsLimitStatusChanged { get; internal set; }
    }
    public sealed partial class MixedNoiseMapReport
    {
        public IReadOnlyList<MixedNoiseNeighbor> Neighbors(CancellationToken cancellation = default(CancellationToken))
        {
            var result = new List<MixedNoiseNeighbor>();
            int na = OperatingMap.Request.Ambient.Values.Count;
            int nb = OperatingMap.Request.Bias.Values.Count;
            for (int ai = 0; ai < na; ai++)
                for (int bi = 0; bi < nb; bi++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int index = ai * nb + bi;
                    if (bi + 1 < nb)
                        result.Add(Neighbor(index, index + 1, "bias_" + OperatingMap.Request.Bias.Unit,
                            OperatingMap.Request.Bias.Values[bi], OperatingMap.Request.Bias.Values[bi + 1]));
                    if (ai + 1 < na)
                        result.Add(Neighbor(index, index + nb, "ambient_degC",
                            OperatingMap.Request.Ambient.Values[ai], OperatingMap.Request.Ambient.Values[ai + 1]));
                }
            return result.AsReadOnly();
        }
        private MixedNoiseNeighbor Neighbor(int left, int right, string axis, double x0, double x1)
        {
            var a = Scenarios[left];
            var b = Scenarios[right];
            double change = MixedNoiseArithmetic.Finite(b.Heated.RmsVolts - a.Heated.RmsVolts);
            double width = x1 - x0;
            if (!double.IsFinite(width) || width <= 0)
                throw new InvalidOperationException("Noise map neighbor coordinates are not ordered finite samples.");
            return new MixedNoiseNeighbor
            {
                Axis = axis,
                LeftScenario = left,
                RightScenario = right,
                LeftCoordinate = x0,
                RightCoordinate = x1,
                RmsChangeVolts = change,
                VarianceChange = MixedNoiseArithmetic.Finite(b.Heated.Variance - a.Heated.Variance),
                RmsSecantPerAxisUnit = MixedNoiseArithmetic.Finite(change / width),
                VarianceRatio = MixedNoiseArithmetic.Ratio(b.Heated.Variance, a.Heated.Variance),
                RmsLimitStatusChanged = a.SampledLimitsMet != b.SampledLimitsMet
            };
        }
        private string NeighborsToCsv(CancellationToken cancellation)
        {
            var text = new System.Text.StringBuilder("# Adjacent complete operating samples; secants are NOT derivatives or monotonicity/continuous-bound certification.\n");
            text.AppendLine("axis,left_scenario,right_scenario,left_coordinate,right_coordinate,RMS_change_V,variance_change,RMS_secant_per_axis_unit,variance_ratio,RMS_limit_status_changed");
            foreach (var row in Neighbors(cancellation))
                text.Append(Cell(row.Axis)).Append(',').Append(row.LeftScenario).Append(',').Append(row.RightScenario).Append(',')
                    .Append(N(row.LeftCoordinate)).Append(',').Append(N(row.RightCoordinate)).Append(',').Append(N(row.RmsChangeVolts)).Append(',')
                    .Append(N(row.VarianceChange)).Append(',').Append(N(row.RmsSecantPerAxisUnit)).Append(',').Append(O(row.VarianceRatio)).Append(',')
                    .Append(row.RmsLimitStatusChanged ? 1 : 0).AppendLine();
            return text.ToString();
        }
    }
}
