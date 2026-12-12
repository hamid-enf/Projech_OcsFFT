using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class NoiseBandAuditTests
    {
        private static DiffusionNoiseReport Fixture(double left, double right)
        {
            var ledger = new NoiseSpectrumLedger();
            var owner = new ComponentInstanceId("=source");
            ledger.Append(10, new[] { new CircuitNoiseRow { Primitive = owner, Model = "test", OutputPowerDensity = left } });
            ledger.Append(30, new[] { new CircuitNoiseRow { Primitive = owner, Model = "test", OutputPowerDensity = right } });
            double variance = 10 * left + 10 * right;
            return new DiffusionNoiseReport
            {
                Points = new List<ResistorNoisePoint>
                {
                    new ResistorNoisePoint { FrequencyHz = 10, OutputPowerDensity = left, CumulativeVariance = 0 },
                    new ResistorNoisePoint { FrequencyHz = 30, OutputPowerDensity = right, CumulativeVariance = variance }
                }.AsReadOnly(),
                SourceSpectra = ledger.Seal(variance),
                Variance = variance
            };
        }
        public static void Run()
        {
            var flat = Fixture(2, 2);
            var audit = NoiseBandAudit.Create(flat.Points, flat.SourceSpectra, new[] { 15.0, 25.0 }, new[] { 0.0, .5, 1.0 });
            SelfTestHost.Check(Math.Abs(audit.Bands[1].Variance - 20) < 1e-12 && audit.PartitionResidual < 1e-12,
                "noise bands: off-grid boundary clipping partitions a flat spectrum without double-counted edges");
            SelfTestHost.Check(Math.Abs(audit.Quantiles[1].FrequencyHz.Value - 20) < 1e-12 && Math.Abs(audit.PowerCentroidHz.Value - 20) < 1e-12,
                "noise bands: analytic flat PSD median and centroid");
            var ramp = Fixture(0, 4);
            var equal = NoiseBandAudit.EqualPower(ramp, 2);
            SelfTestHost.Check(Math.Abs(equal.Bands[0].StopHz - (10 + 20 / Math.Sqrt(2))) < 1e-11 &&
                Math.Abs(equal.Bands[0].Variance - equal.Bands[1].Variance) < 1e-11,
                "noise bands: rising linear PSD quadratic CDF inversion and equal-power partition");
            SelfTestHost.Check(Math.Abs(equal.PowerCentroidHz.Value - (10 + 40.0 / 3)) < 1e-11,
                "noise bands: exact first moment of piecewise-linear PSD, not midpoint approximation");
            var falling = NoiseBandAudit.EqualPower(Fixture(4, 0), 2);
            SelfTestHost.Check(Math.Abs(falling.Bands[0].StopHz - (30 - 20 / Math.Sqrt(2))) < 1e-11,
                "noise bands: falling ramp CDF remains monotone and numerically bracketed");
            var zero = NoiseBandAudit.Logarithmic(Fixture(0, 0), 2);
            SelfTestHost.Check(!zero.Quantiles[1].FrequencyHz.HasValue && !zero.PowerCentroidHz.HasValue && !zero.Bands[0].FractionOfTotal.HasValue,
                "noise bands: zero modeled power does not fabricate percentages or quantiles");
            bool refused = false;
            try { NoiseBandAudit.Create(flat.Points, flat.SourceSpectra, new[] { 30.0 }, new double[0]); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "noise bands: exterior or endpoint interior boundary refuses");
            refused = false;
            try { NoiseBandAudit.Logarithmic(flat, 2, new CancellationToken(true)); }
            catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "noise bands: cancellation before any publication");
            flat.Points[1].OutputPowerDensity = 3;
            refused = false;
            try { NoiseBandAudit.Logarithmic(flat, 2); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "noise bands: inconsistent total/source PSD refuses");
            SelfTestHost.Check(audit.ToCsv().Contains("'=source") && audit.ToText().Contains("NOT error bounds"),
                "noise bands: spreadsheet-safe source identity and explicit sampling limits");
        }
    }
}
