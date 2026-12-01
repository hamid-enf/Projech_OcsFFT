using System;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfAuditRegressionTests
    {
        public static void Run()
        {
            SelfTestHost.Section("RF audit numerical regressions");

            // K > 1 alone is insufficient when |delta| > 1.
            const string feedback = "# GHZ S MA R 50\n"
                + "0.5 0.95 0 3 0 0.1 180 0.93 0\n"
                + "0.6 0.95 0 3 0 0.1 180 0.93 0\n";
            var unstable = RfPhaseV2Engine.DesignLnaFromRealS2pAndZeroIf(feedback);
            SelfTestHost.Check(unstable.MinStabilityK > 1.0 && unstable.Summary.Contains("NOT UNCONDITIONALLY STABLE"),
                "RF-82: high delta defeats a misleading K-only stability verdict");
            const string unilateral = "# GHZ S MA R 50\n"
                + "1 0.2 0 2 0 0 0 0.3 0\n"
                + "2 0.2 0 2 0 0 0 0.3 0\n";
            var stable = RfPhaseV2Engine.DesignLnaFromRealS2pAndZeroIf(unilateral);
            SelfTestHost.Check(stable.Summary.Contains("UNCONDITIONALLY STABLE")
                && !stable.Summary.Contains("NOT UNCONDITIONALLY STABLE"),
                "RF-82: stable unilateral ports are handled without a denominator clamp");
            const string unilateralUnstable = "# GHZ S MA R 50\n"
                + "1 1.1 0 2 0 0 0 0.3 0\n"
                + "2 1.1 0 2 0 0 0 0.3 0\n";
            var badPort = RfPhaseV2Engine.DesignLnaFromRealS2pAndZeroIf(unilateralUnstable);
            SelfTestHost.Check(badPort.Summary.Contains("NOT UNCONDITIONALLY STABLE"),
                "RF-82: unilateral two-port with an active reflection is not unconditionally stable");

            var emi = RfPhaseAA2FrontierEngine.RunRadar2dSarStapCrtAndCispr17Aa2(10.5, 13.0, 4.7, 4.7);
            int peak = 0;
            for (int i = 1; i < emi.EmiFilterInsertionLossDb.Length; i++)
                if (emi.EmiFilterInsertionLossDb[i] > emi.EmiFilterInsertionLossDb[peak]) peak = i;
            SelfTestHost.Check(peak != emi.EmiFilterInsertionLossDb.Length / 2
                && emi.Summary.Contains("peak IL=" + emi.EmiFilterInsertionLossDb[peak].ToString("F1", CultureInfo.InvariantCulture)
                    + " dB at " + emi.CisprFreqMhz[peak].ToString("F2", CultureInfo.InvariantCulture) + " MHz"),
                "RF-19: sampled EMI insertion-loss peak and frequency match the plotted trace");

            // Fixed numerical reference values, independent of the production algebra.
            var paLowGain = RfAnalogEquivalentsEngine.SimulateRfPaClasses(RfPaClassKind.ClassAB, 6.0);
            var paHighGain = RfAnalogEquivalentsEngine.SimulateRfPaClasses(RfPaClassKind.ClassAB, 26.0);
            var detector = RfAnalogEquivalentsEngine.AnalyzePatchYagiAndSwrDetector();
            SelfTestHost.Check(Math.Abs(paLowGain.P1dBDbm - 23.1317467562) < 1e-8
                && Math.Abs(paHighGain.P1dBDbm - 23.1317467562) < 1e-8,
                "RF-63: class AB output P1dB matches a fixed reference at two gains");
            SelfTestHost.Check(Math.Abs(detector.DetectorOutMv[24] - 85.45610482) < 1e-5
                && Math.Abs(detector.DetectorOutMv[25] - 115.90336222) < 1e-5
                && Math.Abs(detector.DetectorOutMv[26] - 156.63203463) < 1e-5,
                "RF-79: fixed detector points bracket the square-law to linear transition");

            var e12Low = RfPhaseAF2MasterLabEngine.RunSmdE24AndTouchstoneSoltAf2(9.0, 0.95, null);
            var e12High = RfPhaseAF2MasterLabEngine.RunSmdE24AndTouchstoneSoltAf2(9.2, 1.10, null);
            var e12Next = RfPhaseAF2MasterLabEngine.RunSmdE24AndTouchstoneSoltAf2(92.0, 9.9, null);
            SelfTestHost.Check(Math.Abs(e12Low.SnappedInductorNh - 8.2) < 1e-10
                && Math.Abs(e12Low.SnappedCapPf - 1.0) < 1e-10
                && Math.Abs(e12High.SnappedInductorNh - 10.0) < 1e-10
                && Math.Abs(e12High.SnappedCapPf - 1.2) < 1e-10
                && Math.Abs(e12Next.SnappedInductorNh - 100.0) < 1e-10
                && Math.Abs(e12Next.SnappedCapPf - 10.0) < 1e-10,
                "RF-20: E12 selection uses relative distance across decade boundaries");

            var cheb3 = RfPhaseS2Engine.RunMultiSectionAndCarrierSync(50.0, 120.0, 3);
            var cheb2 = RfPhaseS2Engine.RunMultiSectionAndCarrierSync(50.0, 120.0, 2);
            var chebMatched = RfPhaseS2Engine.RunMultiSectionAndCarrierSync(50.0, 50.0, 3);
            int lastCheb = cheb3.ChebyshevS11Db.Length - 1;
            SelfTestHost.Check(Math.Abs(cheb3.ChebyshevS11Db[0] - (-17.5246176234)) < 1e-8
                && Math.Abs(cheb3.ChebyshevS11Db[lastCheb] - (-13.3933799857)) < 1e-8
                && Math.Abs(cheb2.ChebyshevS11Db[0] - (-13.6260783599)) < 1e-8
                && chebMatched.ChebyshevS11Db[0] == -80.0,
                "RF-64: Chebyshev response uses its out-of-band branch and load-derived ripple");

            var pll20 = RfFrontierEngine.SimulateAnalogModAndPll(20.0);
            var pll120 = RfFrontierEngine.SimulateAnalogModAndPll(120.0);
            bool stayedInBand = true;
            for (int i = 16; i < pll20.PllPhaseErrorRad.Length; i++)
                if (Math.Abs(pll20.PllPhaseErrorRad[i]) >= 0.08) stayedInBand = false;
            SelfTestHost.Check(Math.Abs(pll20.LockTimeSec - 0.004) < 1e-10 && stayedInBand
                && double.IsNaN(pll120.LockTimeSec) && pll120.Summary.Contains("NOT OBSERVED")
                && Math.Abs(pll120.PllPhaseErrorRad[0] + 0.85) < 1e-10,
                "RF-75: settling requires a sustained in-band tail and phase error is in radians");

            const string onePoint = "# GHZ S MA R 50\n0.5 0 0 0.5 0 0 0 0 0\n";
            var singleS2p = RfPhaseAF2MasterLabEngine.RunSmdE24AndTouchstoneSoltAf2(1, 1, onePoint);
            const string twoPoints = "# GHZ S MA R 50\n"
                + "0.5 0 0 0.5 0 0 0 0 0\n6 0 0 1 0 0 0 0 0\n";
            var twoS2p = RfPhaseAF2MasterLabEngine.RunSmdE24AndTouchstoneSoltAf2(1, 1, twoPoints);
            double dbHalf = 20.0 * Math.Log10(0.5);
            SelfTestHost.Check(singleS2p.TouchstonePointsParsed == 1
                && Math.Abs(singleS2p.CalibratedS21Db[0] - dbHalf) < 1e-10
                && double.IsNaN(singleS2p.CalibratedS21Db[1])
                && Math.Abs(twoS2p.CalibratedS21Db[0] - dbHalf) < 1e-10
                && Math.Abs(twoS2p.CalibratedS21Db[63]) < 1e-10
                && Math.Abs(twoS2p.CalibratedS21Db[31] - dbHalf * (1.0 - 31.0 / 63.0)) < 1e-10,
                "RF-06: Touchstone interpolation handles one point, endpoints, and interior without extrapolation");

            var load = new Complex(25.0, -30.0);
            var smith = RfAdvancedLabEngine.ComputeInteractiveSmithTrajectory(load, 50.0, 2.4e9,
                new[] { new SmithStepSpec { Kind = SmithElementKind.SeriesC, Value = 1e-12 } });
            Complex zQuarter = load + new Complex(0.0, -0.25 / (2.0 * Math.PI * 2.4e9 * 1e-12));
            Complex gammaQuarter = (zQuarter - 50.0) / (zQuarter + 50.0);
            SelfTestHost.Check(Complex.Abs(new Complex(smith.GammaRe[3], smith.GammaIm[3]) - gammaQuarter) < 1e-10,
                "RF L-06: series-capacitor trajectory passes through quarter reactance");

            var waterfill = typeof(RfLabEngine).GetMethod("WaterfillingCapacity", BindingFlags.NonPublic | BindingFlags.Static);
            double capacity = (double)waterfill.Invoke(null, new object[] { new[] { 1e-4, 1e-4, 1e-4, 1e-4 }, 1000.0 });
            double expectedCapacity = 4.0 * Math.Log(1.0 + 250.0e-4, 2.0);
            SelfTestHost.Check(Math.Abs(capacity - expectedCapacity) < 1e-8,
                "RF L-01: waterfilling brackets weak eigenmodes");
            double noModes = (double)waterfill.Invoke(null, new object[] { new[] { 0.0, -1.0 }, 1000.0 });
            SelfTestHost.Check(noModes == 0.0, "RF L-01: no usable modes have zero capacity");

            var nr = RfFrontierEngine.Simulate5gNrAndAlamoutiMimo(1);
            double inBand = 0.0, lower = 0.0, upper = 0.0;
            for (int i = 0; i < nr.FreqOffsetMhz.Length; i++)
            {
                double f = nr.FreqOffsetMhz[i];
                double power = Math.Pow(10.0, nr.NrPsdDb[i] / 10.0);
                if (Math.Abs(f) <= 9.0) inBand += power;
                else if (Math.Abs(f) >= 10.0 && Math.Abs(f) <= 28.0)
                {
                    if (f < 0.0) lower += power; else upper += power;
                }
            }
            double expectedAclr = 10.0 * Math.Log10(inBand / Math.Max(lower, upper));
            SelfTestHost.Check(Math.Abs(nr.AclrDb - expectedAclr) < 1e-9,
                "RF-76: ACLR uses the worse individual adjacent channel");
            double ebN0 = Math.Pow(10.0, nr.EbN0Db[3] / 10.0);
            double theoreticalBer = 0.5 * (1.0 - Math.Sqrt(ebN0 / (1.0 + ebN0)));
            SelfTestHost.Check(Math.Abs(nr.SisoRayleighBer[3] - theoreticalBer) < 0.025,
                "RF-77: QPSK Rayleigh BER agrees with Eb/N0 theory at 6 dB");

            var superhet = RfDeepFrontierAndAnalogEngine.SimulateSuperhetAndZeroIfRx();
            double fLo = (2.45 - 0.35) * 1e9;
            double leeson = 1e-16 * (1.0 + Math.Pow(fLo / (2.0 * 28.0 * 100e3), 2.0)) * (1.0 + 45e3 / 100e3);
            double exact = Math.Max(-155.0, 10.0 * Math.Log10(leeson));
            SelfTestHost.Check(superhet.Summary.Contains("L(100kHz)=" + exact.ToString("F1", CultureInfo.InvariantCulture)),
                "RF-71: 100 kHz readout evaluates the actual offset");
        }
    }
}
