// R555: the sweep's constructor refusals — the rate and frequency contract
// applied at the source, before any sample exists.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class SweepConstructorGuardTests
    {
        private const double Fs = 10000.0;

        private static SweepGenerator Make(double start, double end, double period)
        {
            return new SweepGenerator(Fs, start, end, period, 1.0, 0.0, SweepMode.Linear);
        }

        private static bool Refused(Func<SweepGenerator> build)
        {
            try { build(); }
            catch (ArgumentOutOfRangeException) { return true; }
            return false;
        }

        public static void Run()
        {
            SelfTestHost.Section("Sweep constructor guards (R555)");

            SelfTestHost.Check(Refused(() => Make(0.0, 1000.0, 0.1)) && Refused(() => Make(-100.0, 1000.0, 0.1)),
                "R555: a zero or negative start frequency is not a sweep start",
                "0 Hz and -100 Hz both refused");

            SelfTestHost.Check(Refused(() => Make(Fs / 2.0, 1000.0, 0.1)) && Refused(() => Make(1000.0, Fs / 2.0, 0.1)),
                "R555: a Nyquist start or end is refused (the sweep would sit on the fold)",
                "5000 Hz at fs 10000 refused on both ends");

            SelfTestHost.Check(Refused(() => Make(double.NaN, 1000.0, 0.1)) && Refused(() => Make(1000.0, double.NaN, 0.1)),
                "R555: NaN slips past no clause — it is refused at both ends (GPT-F10)",
                "NaN start and NaN end both throw");

            SelfTestHost.Check(Refused(() => Make(1000.0, 2000.0, 0.0)) && Refused(() => Make(1000.0, 2000.0, -0.1)),
                "R555: a zero or negative sweep period is refused",
                "0 s and -0.1 s refused");

            SelfTestHost.Check(Refused(() => Make(1000.0, 2000.0, double.NaN)) && Refused(() => Make(1000.0, 2000.0, double.PositiveInfinity)),
                "R555: a NaN or infinite period is refused",
                "NaN and +Inf refused");

            SelfTestHost.Check(Refused(() => new SweepGenerator(double.NaN, 1000.0, 2000.0, 0.1, 1.0, 0.0, SweepMode.Linear)),
                "R555: a NaN sample rate is refused", "NaN fs -> ArgumentOutOfRangeException");

            var ok = Make(1000.0, 2000.0, 0.1);
            SelfTestHost.Check(ok.SampleRateHz == Fs && ok.SamplesEmitted == 0 && ok.Generate(10).Length == 10,
                "R555: a legal sweep still starts clean and emits what it is asked for",
                "fs 10000, emitted 0 before, 10 samples after");
        }
    }
}
