// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / ImpedanceDividerTests.cs
// =====================================================================
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class ImpedanceDividerTests
    {
        private static double Db(double magnitude) { return 20.0 * Math.Log10(magnitude); }
        private static bool Near(double actual, double expected, double relative)
        {
            return Math.Abs(actual - expected) <= relative * Math.Max(1.0, Math.Abs(expected));
        }

        public static void Run()
        {
            SelfTestHost.Section("LCR divider transfer, conditioning and numeric range");
            Impedance matched = ImpedanceDivider.FromTransfer(Db(0.5), 0, 100);
            SelfTestHost.Check(Near(matched.ReOhms, 100, 1e-14) && matched.ImOhms == 0,
                "LCR divider: H=0.5 with Rref=100 gives a 100 ohm resistive estimate");

            double magnitude = Math.Sqrt(0.5 * 0.5 + 0.25 * 0.25);
            double phase = Math.Atan2(0.25, 0.5) * 180.0 / Math.PI;
            Impedance complex = ImpedanceDivider.FromTransfer(Db(magnitude), phase, 100);
            Impedance wrapped = ImpedanceDivider.FromTransfer(Db(magnitude), phase + 720, 100);
            SelfTestHost.Check(Near(complex.ReOhms, 60, 1e-13) && Near(complex.ImOhms, 80, 1e-13)
                && Near(complex.ReOhms, wrapped.ReOhms, 1e-13) && Near(complex.ImOhms, wrapped.ImOhms, 1e-13),
                "LCR divider: complex H=0.5+j0.25 gives 60+j80 ohms and whole-turn phase is equivalent");

            Impedance shortCircuit = ImpedanceDivider.FromTransfer(double.NegativeInfinity, 0, 100);
            SelfTestHost.Check(shortCircuit.ReOhms == 0 && shortCircuit.ImOhms == 0,
                "LCR divider: negative-infinite gain explicitly represents zero transfer, not an invalid phase");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { ImpedanceDivider.FromTransfer(0, 0, 100); },
                "LCR divider: exact H=1 is undefined and must not be reported as zero ohms");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { ImpedanceDivider.FromTransfer(Db(0.999999), 0, 100); },
                "LCR divider: near-open H=0.999999 is refused instead of clamping it to a false 100k ohms");
            Impedance nearButAdmitted = ImpedanceDivider.FromTransfer(Db(0.9999), 0, 100);
            SelfTestHost.Check(Near(nearButAdmitted.ReOhms, 999900, 1e-10) && nearButAdmitted.ImOhms == 0,
                "LCR divider: a point outside the conservative limit retains the full complex-division value");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { ImpedanceDivider.FromTransfer(Db(1.0 - 3e-5), 0, 100); },
                "LCR divider: just inside the inherited denominator limit is refused");
            Impedance justOutside = ImpedanceDivider.FromTransfer(Db(1.0 - 3.3e-5), 0, 100);
            SelfTestHost.Check(Near(justOutside.ReOhms, 100 * (1.0 - 3.3e-5) / 3.3e-5, 1e-10),
                "LCR divider: just outside the inherited denominator limit is computed, not clamped");
            double innerRe = 0.99998, innerIm = 0.00002;
            double innerGain = Db(Math.Sqrt(innerRe * innerRe + innerIm * innerIm));
            double innerPhase = Math.Atan2(innerIm, innerRe) * 180.0 / Math.PI;
            SelfTestHost.CheckThrows<ArgumentException>(delegate { ImpedanceDivider.FromTransfer(innerGain, innerPhase, 100); },
                "LCR divider: the near-open conditioning limit also accounts for complex phase");
            double outerRe = 0.99997, outerIm = 0.00002;
            double outerGain = Db(Math.Sqrt(outerRe * outerRe + outerIm * outerIm));
            double outerPhase = Math.Atan2(outerIm, outerRe) * 180.0 / Math.PI;
            double outerDen = (1.0 - outerRe) * (1.0 - outerRe) + outerIm * outerIm;
            Impedance complexOutside = ImpedanceDivider.FromTransfer(outerGain, outerPhase, 100);
            SelfTestHost.Check(Near(complexOutside.ReOhms, 100 * (outerRe * (1.0 - outerRe) - outerIm * outerIm) / outerDen, 1e-9)
                && Near(complexOutside.ImOhms, 100 * outerIm / outerDen, 1e-9),
                "LCR divider: a complex point just outside the conditioning limit keeps its real and imaginary parts");
            Impedance active = ImpedanceDivider.FromTransfer(Db(1.0001), 0, 100);
            SelfTestHost.Check(Near(active.ReOhms, -1000100, 1e-10) && active.ImOhms == 0,
                "LCR divider: negative resistance is not silently clamped or presented as a passive DUT");

            Impedance largeGain = ImpedanceDivider.FromTransfer(6000, 0, 100);
            SelfTestHost.Check(Near(largeGain.ReOhms, -100, 1e-14) && largeGain.ImOhms == 0,
                "LCR divider: scaled complex division avoids squaring overflow for large finite gain");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { ImpedanceDivider.FromTransfer(double.NaN, 0, 100); },
                "LCR divider: NaN gain is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { ImpedanceDivider.FromTransfer(double.PositiveInfinity, 0, 100); },
                "LCR divider: positive-infinite gain is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { ImpedanceDivider.FromTransfer(8000, 0, 100); },
                "LCR divider: gain whose linear magnitude overflows is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { ImpedanceDivider.FromTransfer(-8000, 0, 100); },
                "LCR divider: finite gain whose linear magnitude underflows is refused, not treated as a short");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { ImpedanceDivider.FromTransfer(-6, double.NaN, 100); },
                "LCR divider: non-finite phase is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { ImpedanceDivider.FromTransfer(-6, 0, 0); },
                "LCR divider: zero reference resistor is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { ImpedanceDivider.FromTransfer(-6, 0, double.PositiveInfinity); },
                "LCR divider: non-finite reference resistor is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { ImpedanceDivider.FromTransfer(Db(0.99), 0, double.MaxValue); },
                "LCR divider: an impedance outside the representable range is refused");

            Impedance large = ImpedanceDivider.FromTransfer(Db(0.5), 0, 1e200);
            Impedance small = ImpedanceDivider.FromTransfer(Db(0.5), 0, 1e-200);
            SelfTestHost.Check(Near(large.MagnitudeOhms / 1e200, 1, 1e-14)
                && Near(small.MagnitudeOhms / 1e-200, 1, 1e-14),
                "LCR divider: finite large and small magnitudes do not overflow or underflow when squared");
            Impedance largeComplex = new Impedance { ReOhms = 1e200, ImOhms = -1e200 };
            Impedance smallComplex = new Impedance { ReOhms = -1e-200, ImOhms = 1e-200 };
            SelfTestHost.Check(Near(largeComplex.MagnitudeOhms / 1e200, Math.Sqrt(2), 1e-14)
                && Near(smallComplex.MagnitudeOhms / 1e-200, Math.Sqrt(2), 1e-14),
                "impedance magnitude: scaled hypot preserves both complex components over a wide finite range");
            Impedance invalid = new Impedance { ReOhms = double.PositiveInfinity, ImOhms = double.NaN };
            Impedance infinite = new Impedance { ReOhms = double.PositiveInfinity, ImOhms = 1 };
            SelfTestHost.Check(double.IsNaN(invalid.MagnitudeOhms) && double.IsPositiveInfinity(infinite.MagnitudeOhms),
                "impedance magnitude: NaN and infinity retain their prior propagation semantics");
            double hugeHRe = 0.6, hugeHIm = 0.2;
            double hugeGain = Db(Math.Sqrt(hugeHRe * hugeHRe + hugeHIm * hugeHIm));
            double hugePhase = Math.Atan2(hugeHIm, hugeHRe) * 180.0 / Math.PI;
            SelfTestHost.CheckThrows<ArgumentException>(delegate { ImpedanceDivider.FromTransfer(hugeGain, hugePhase, 0.9 * double.MaxValue); },
                "LCR divider: finite components whose combined magnitude overflows are refused");
        }
    }
}
