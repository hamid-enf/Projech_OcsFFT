using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class LoadedTwoPortTests
    {
        private static AcTwoPortReport Network(double frequency = 1000)
        {
            return new AcTwoPortReport
            {
                FrequencyHz = frequency,
                Port1 = new AcPort("one", new NetId("a"), new NetId("g"), 50),
                Port2 = new AcPort("two", new NetId("b"), new NetId("g"), 50),
                Z11 = 100, Z12 = 50, Z21 = 50, Z22 = 100
            };
        }
        public static void Run()
        {
            var network = Network();
            var r = new TwoPortTermination(50);
            var point = LoadedTwoPort.AtFrequency(network, r, r);
            SelfTestHost.Check(Math.Abs(point.InputCurrent.Real - .0075) < 1e-14 &&
                Math.Abs(point.OutputCurrentIntoNetwork.Real + .0025) < 1e-14 &&
                Math.Abs(point.LoadVoltage.Real - .125) < 1e-14,
                "loaded two-port: analytic resistive matrix, entering-port currents and output polarity");
            SelfTestHost.Check(Math.Abs(point.LoadWatts - .0003125) < 1e-15 &&
                Math.Abs(point.AvailableSourceWatts - .005) < 1e-15 && Math.Abs(point.TransducerGain - .0625) < 1e-14,
                "loaded two-port: RMS power has no erroneous half factor and GT uses available source power");
            SelfTestHost.Check(Math.Abs(point.LoadedInputImpedance.Value.Real - (100 - 2500.0 / 150)) < 1e-11 &&
                point.RelativePowerClosureResidual < 1e-13 && point.MaximumRelativeEquationResidual < 1e-13,
                "loaded two-port: loaded Zin and independent equation/power identities");
            var source = new TwoPortTermination(50, .001);
            var load = new TwoPortTermination(75, 0, 1e-6);
            var reactive = LoadedTwoPort.AtFrequency(network, source, load);
            SelfTestHost.Check(reactive.SourceReactanceVars > 0 && reactive.LoadVars < 0 &&
                reactive.RelativeReactiveClosureResidual < 1e-12 && reactive.RelativePowerClosureResidual < 1e-12,
                "loaded two-port: explicit L/C reactive signs and complex power closure");
            SelfTestHost.Check(Math.Abs(source.AtFrequency(2000).Imaginary / source.AtFrequency(1000).Imaginary - 2) < 1e-13 &&
                Math.Abs(load.AtFrequency(1000).Imaginary / load.AtFrequency(2000).Imaginary - 2) < 1e-13,
                "loaded two-port: L and C reactance follow frequency, not a constant imaginary load");
            network.Z12 = Complex.Zero;
            network.Z21 = Complex.Zero;
            var isolated = LoadedTwoPort.AtFrequency(network, r, r);
            SelfTestHost.Check(isolated.TransducerGain == 0 && !isolated.TransducerGainDb.HasValue,
                "loaded two-port: no coupling means zero gain with undefined finite dB");
            network.Z11 = -50;
            bool refused = false;
            try { LoadedTwoPort.AtFrequency(network, r, r); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "loaded two-port: singular loaded source equation refuses before division");
            var first = Network();
            var sweep = new AcTwoPortSweepReport
            {
                Port1 = first.Port1, Port2 = first.Port2,
                Points = new List<AcTwoPortSweepPoint>
                {
                    new AcTwoPortSweepPoint { FrequencyHz = 1000, Network = first },
                    new AcTwoPortSweepPoint { FrequencyHz = 2000, Failure = "original unavailable" }
                }.AsReadOnly()
            };
            var report = LoadedTwoPort.Run(sweep, r, r);
            SelfTestHost.Check(report.Refused == 1 && report.Points[0].Failure == null && report.Points[1].Failure != null &&
                report.MaximumGainFrequencyHz == 1000 && report.ToCsv().Contains("refused") && report.ToText().Contains("no new nonlinear operating point"),
                "loaded two-port: original per-frequency failure retained and qualified export excludes false zero rows");
            refused = false;
            try { LoadedTwoPort.Run(sweep, r, r, new CancellationToken(true)); }
            catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "loaded two-port: cancelled campaign publishes nothing");
            refused = false;
            try { new TwoPortTermination(0); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "loaded two-port: zero/active termination R unsupported rather than undefined available power");
        }
    }
}
