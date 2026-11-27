// R183.COMPLIANCE — Full market compliance engine: 12 standards, mask database, BER sweep
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class ComplianceSpec
    {
        public string Name;
        public double BitRateHz;
        public double EyeWidthUiMin;
        public double EyeHeightVMn;
        public double RjMaxPs;
        public double DjMaxPs;
        public double TjMaxPs;
        public double[] BerLevels;
    }

    public static class JitterComplianceEngine
    {
        public static readonly ComplianceSpec[] AllSpecs = new[]
        {
            new ComplianceSpec { Name="OIF CEI-28G-SR", BitRateHz=28e9, EyeWidthUiMin=0.50, EyeHeightVMn=0.10, RjMaxPs=1.2, DjMaxPs=15, TjMaxPs=32, BerLevels=new[]{1e-12,1e-15} },
            new ComplianceSpec { Name="OIF CEI-56G-VSR", BitRateHz=56e9, EyeWidthUiMin=0.46, EyeHeightVMn=0.08, RjMaxPs=0.9, DjMaxPs=12, TjMaxPs=28, BerLevels=new[]{1e-12,1e-15} },
            new ComplianceSpec { Name="OIF CEI-112G-XSR", BitRateHz=112e9, EyeWidthUiMin=0.40, EyeHeightVMn=0.06, RjMaxPs=0.6, DjMaxPs=9, TjMaxPs=22, BerLevels=new[]{1e-12,1e-15} },
            new ComplianceSpec { Name="IEEE 802.3 25GBASE", BitRateHz=25.78e9, EyeWidthUiMin=0.55, EyeHeightVMn=0.11, RjMaxPs=1.3, DjMaxPs=16, TjMaxPs=35, BerLevels=new[]{1e-12} },
            new ComplianceSpec { Name="IEEE 802.3 100GBASE", BitRateHz=25.78e9, EyeWidthUiMin=0.50, EyeHeightVMn=0.09, RjMaxPs=1.0, DjMaxPs=13, TjMaxPs=30, BerLevels=new[]{1e-12} },
            new ComplianceSpec { Name="PCIe Gen5", BitRateHz=32e9, EyeWidthUiMin=0.48, EyeHeightVMn=0.09, RjMaxPs=0.8, DjMaxPs=11, TjMaxPs=26, BerLevels=new[]{1e-12} },
            new ComplianceSpec { Name="PCIe Gen6", BitRateHz=64e9, EyeWidthUiMin=0.42, EyeHeightVMn=0.07, RjMaxPs=0.65, DjMaxPs=9, TjMaxPs=23, BerLevels=new[]{1e-12} },
            new ComplianceSpec { Name="USB4 Gen3", BitRateHz=20e9, EyeWidthUiMin=0.50, EyeHeightVMn=0.09, RjMaxPs=1.1, DjMaxPs=14, TjMaxPs=31, BerLevels=new[]{1e-12} },
            new ComplianceSpec { Name="CXL 2.0", BitRateHz=32e9, EyeWidthUiMin=0.47, EyeHeightVMn=0.08, RjMaxPs=0.85, DjMaxPs=11.5, TjMaxPs=27, BerLevels=new[]{1e-12,1e-15} },
            new ComplianceSpec { Name="InfiniBand HDR", BitRateHz=50e9, EyeWidthUiMin=0.45, EyeHeightVMn=0.08, RjMaxPs=0.9, DjMaxPs=12, TjMaxPs=28, BerLevels=new[]{1e-12} },
            new ComplianceSpec { Name="OTN OTU4", BitRateHz=27.95e9, EyeWidthUiMin=0.52, EyeHeightVMn=0.10, RjMaxPs=1.15, DjMaxPs=14, TjMaxPs=32, BerLevels=new[]{1e-12} },
            new ComplianceSpec { Name="Custom", BitRateHz=10e9, EyeWidthUiMin=0.60, EyeHeightVMn=0.12, RjMaxPs=1.5, DjMaxPs=18, TjMaxPs=38, BerLevels=new[]{1e-12} },
        };

        public static string Audit(EyeResult eye, TieReport tie, DualDiracReport dd, ComplianceSpec spec)
        {
            double ui = 1.0 / spec.BitRateHz;
            double w = eye.EyeWidthSeconds / ui;
            double h = eye.EyeHeightV;
            bool pass = w >= spec.EyeWidthUiMin && h >= spec.EyeHeightVMn && dd.RjRmsSeconds*1e12 <= spec.RjMaxPs && dd.DjPeakToPeakSeconds*1e12 <= spec.DjMaxPs && dd.TjBer12Seconds*1e12 <= spec.TjMaxPs;
            return $"{spec.Name}: {(pass?"PASS":"FAIL")} — W {w:F3}UI/{spec.EyeWidthUiMin:F2} H {h:F3}V/{spec.EyeHeightVMn:F2} RJ {dd.RjRmsSeconds*1e12:F2}ps/{spec.RjMaxPs} DJ {dd.DjPeakToPeakSeconds*1e12:F1}ps/{spec.DjMaxPs} TJ {dd.TjBer12Seconds*1e12:F1}ps/{spec.TjMaxPs}";
        }

        public static string AuditAll(EyeResult eye, TieReport tie, DualDiracReport dd)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var s in AllSpecs) sb.AppendLine(Audit(eye, tie, dd, s));
            return sb.ToString();
        }

        public static string SweepBer(DualDiracReport dd)
        {
            var bers = new[] { 1e-3, 1e-6, 1e-9, 1e-12, 1e-15, 1e-18 };
            var d = JitterProMarketAnalyzer.BathtubMultiBer(dd, bers);
            var sb = new System.Text.StringBuilder("BER sweep:\n");
            foreach (var kv in d) sb.AppendLine($"BER {kv.Key:E1} -> TJ {kv.Value*1e12:F1} ps");
            return sb.ToString();
        }
    }
}
