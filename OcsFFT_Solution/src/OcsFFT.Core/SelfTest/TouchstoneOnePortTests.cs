// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / TouchstoneOnePortTests.cs
// =====================================================================
using System;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class TouchstoneOnePortTests
    {
        private static Impedance Z(double re, double im)
        {
            return new Impedance { ReOhms = re, ImOhms = im };
        }

        private static bool Near(double actual, double expected, double tolerance)
        {
            return Math.Abs(actual - expected) <= tolerance * Math.Max(1.0, Math.Abs(expected));
        }

        public static void Run()
        {
            SelfTestHost.Section("One-port Touchstone from impedance");
            OnePortReflection match = TouchstoneOnePort.FromImpedance(Z(50, 0), 50);
            OnePortReflection shorted = TouchstoneOnePort.FromImpedance(Z(0, 0), 50);
            OnePortReflection real = TouchstoneOnePort.FromImpedance(Z(100, 0), 50);
            SelfTestHost.Check(match.Real == 0 && match.Imaginary == 0
                && shorted.Real == -1 && shorted.Imaginary == 0
                && Near(real.Real, 1.0 / 3.0, 1e-15) && real.Imaginary == 0,
                "S11: match, short and 100-ohm resistor at a 50-ohm port reference");

            OnePortReflection positive = TouchstoneOnePort.FromImpedance(Z(50, 50), 50);
            OnePortReflection negative = TouchstoneOnePort.FromImpedance(Z(50, -50), 50);
            OnePortReflection reactive = TouchstoneOnePort.FromImpedance(Z(0, 50), 50);
            SelfTestHost.Check(Near(positive.Real, 0.2, 1e-15) && Near(positive.Imaginary, 0.4, 1e-15)
                && Near(negative.Real, 0.2, 1e-15) && Near(negative.Imaginary, -0.4, 1e-15)
                && reactive.Real == 0 && Near(reactive.Imaginary, 1, 1e-15),
                "S11: positive and negative reactance preserve the complex sign");

            OnePortReflection active = TouchstoneOnePort.FromImpedance(Z(-100, 0), 50);
            SelfTestHost.Check(active.Real == 3 && active.Imaginary == 0,
                "S11: negative resistance is retained, not clipped to a passive reflection");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.FromImpedance(Z(-50, 0), 50); },
                "S11: the exact Z=-Z0 pole is refused");
            OnePortReflection nearPole = TouchstoneOnePort.FromImpedance(Z(-50, 0.000001), 50);
            SelfTestHost.Check(Near(nearPole.Real, 1, 1e-15) && Near(nearPole.Imaginary, 1e8, 1e-14),
                "S11: a finite point near the pole is not clamped");

            OnePortReflection huge = TouchstoneOnePort.FromImpedance(Z(double.MaxValue, 0), double.MaxValue);
            OnePortReflection tiny = TouchstoneOnePort.FromImpedance(Z(1e-200, 1e-200), 1e-200);
            OnePortReflection wide = TouchstoneOnePort.FromImpedance(Z(1e200, -1e200), 1e200);
            SelfTestHost.Check(huge.Real == 0 && huge.Imaginary == 0
                && Near(tiny.Real, 0.2, 1e-14) && Near(tiny.Imaginary, 0.4, 1e-14)
                && Near(wide.Real, 0.2, 1e-14) && Near(wide.Imaginary, -0.4, 1e-14),
                "S11: scaled division handles very large and small finite impedances");
            OnePortReflection smallPhase = TouchstoneOnePort.FromImpedance(Z(1e200, 1e-100), 1e200);
            SelfTestHost.Check(smallPhase.Imaginary > 0 && Near(smallPhase.Imaginary / 5e-301, 1, 1e-14),
                "S11: tiny but representable reactive reflection is not canceled away");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.FromImpedance(Z(-1e308, 1), 1e308); },
                "S11: a result beyond the finite range is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.FromImpedance(Z(double.NaN, 0), 50); },
                "S11: NaN impedance is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.FromImpedance(Z(0, double.PositiveInfinity), 50); },
                "S11: infinite impedance is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { TouchstoneOnePort.FromImpedance(Z(1, 0), 0); },
                "S11: zero port reference is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { TouchstoneOnePort.FromImpedance(Z(1, 0), double.NaN); },
                "S11: non-finite port reference is refused");

            double[] f = { 0, 1.5, 1000 };
            Impedance[] z = { Z(50, 0), Z(0, 0), Z(50, 50) };
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            string model;
            try
            {
                var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                comma.NumberFormat.NumberDecimalSeparator = ",";
                Thread.CurrentThread.CurrentCulture = comma;
                model = TouchstoneOnePort.Format(f, z, 50, ImpedanceSweepOrigin.Model);
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
            SelfTestHost.Check(model.Contains("# Hz S RI R 50\r\n")
                && model.Contains("1.5 -1 0\r\n") && !model.Contains("1,5")
                && model.Contains("simulated impedance model")
                && model.Contains("not a hardware measurement"),
                "S1P: ASCII option line, invariant decimal, DC and honest model provenance");
            string hardware = TouchstoneOnePort.Format(new double[] { 100 }, new Impedance[] { Z(50, 0) },
                75, ImpedanceSweepOrigin.HardwareDividerEstimate);
            SelfTestHost.Check(hardware.Contains("# Hz S RI R 75\r\n")
                && hardware.Contains("hardware LCR divider impedance estimate")
                && hardware.Contains("No S-parameter port calibration")
                && hardware.Contains("Port Z0 is independent"),
                "S1P: hardware-estimate provenance, explicit distinct port reference and calibration limitation");
            bool asciiCrlf = true;
            for (int i = 0; i < model.Length; i++)
            {
                char c = model[i];
                if (c > 126 || (c < 32 && c != '\r' && c != '\n')
                    || (c == '\n' && (i == 0 || model[i - 1] != '\r'))
                    || (c == '\r' && (i + 1 == model.Length || model[i + 1] != '\n'))) asciiCrlf = false;
            }
            SelfTestHost.Check(asciiCrlf, "S1P: output has ASCII-only content, CRLF and no BOM");

            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(f, z, 50, ImpedanceSweepOrigin.Unspecified); },
                "S1P: unknown origin is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(new double[0], new Impedance[0], 50, ImpedanceSweepOrigin.Model); },
                "S1P: an empty sweep is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(new double[] { 1, 2 }, new Impedance[] { Z(1, 0) }, 50, ImpedanceSweepOrigin.Model); },
                "S1P: mismatched frequency and impedance lengths are refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(new double[] { 1, 1 }, new Impedance[] { Z(1, 0), Z(1, 0) }, 50, ImpedanceSweepOrigin.Model); },
                "S1P: duplicate frequencies are refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(new double[] { 2, 1 }, new Impedance[] { Z(1, 0), Z(1, 0) }, 50, ImpedanceSweepOrigin.Model); },
                "S1P: descending frequencies are refused, not reordered");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(new double[] { -1 }, new Impedance[] { Z(1, 0) }, 50, ImpedanceSweepOrigin.Model); },
                "S1P: negative frequencies are refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(new double[] { double.PositiveInfinity }, new Impedance[] { Z(1, 0) }, 50, ImpedanceSweepOrigin.Model); },
                "S1P: non-finite frequencies are refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(new double[] { 1, 2 }, new Impedance[] { Z(50, 0), Z(-50, 0) }, 50, ImpedanceSweepOrigin.Model); },
                "S1P: a later invalid point fails the whole formatted output");
            SelfTestHost.CheckThrows<ArgumentException>(delegate { TouchstoneOnePort.Format(new double[TouchstoneOnePort.MaximumPoints + 1], new Impedance[TouchstoneOnePort.MaximumPoints + 1], 50, ImpedanceSweepOrigin.Model); },
                "S1P: the formatter rejects sweeps over its documented memory bound");
        }
    }
}
