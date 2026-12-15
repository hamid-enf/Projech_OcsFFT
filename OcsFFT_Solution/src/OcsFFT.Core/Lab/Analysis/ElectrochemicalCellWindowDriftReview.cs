using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellWindowDriftReview
    {
        public ElectrochemicalCellSnapshotReview Initial { get; }
        public ElectrochemicalCellSnapshotReview Final { get; }
        public double Duration => Final.Seconds-Initial.Seconds;
        public double TerminalChange => Final.Volts-Initial.Volts;
        public double OpenCircuitChange => Final.OpenCircuit-Initial.OpenCircuit;
        public double FastChange => Final.Fast-Initial.Fast;
        public double SlowChange => Final.Slow-Initial.Slow;
        public double FractionChange => Final.Fraction-Initial.Fraction;
        public double KelvinChange => Final.Kelvin-Initial.Kelvin;
        public double MeanTerminalSlope => TerminalChange/Duration;
        public double MaximumTerminalSlope { get; }
        public double MaximumFractionSlope { get; }
        public double MaximumThermalSlope { get; }
        public double SignedChargeThroughput { get; }
        public double AbsoluteChargeThroughput { get; }
        public double MeanPhysicalHeat { get; }
        public double MeanFastHeat { get; }
        public double MeanSlowHeat { get; }
        public ElectrochemicalCellWindowDriftReview(PhysicalAssemblyRun run,string component,int first,int last)
        {
            if(run==null||first<0||last<=first||last>=run.Samples.Count) throw new ArgumentException("Explicit actual nonempty cell drift-window indices required.");
            Initial=new ElectrochemicalCellSnapshotReview(run,component,first);
            Final=new ElectrochemicalCellSnapshotReview(run,component,last);
            double maxV=0,maxS=0,maxT=0,signed=0,absolute=0,heat=0,fastHeat=0,slowHeat=0;
            var previous=Initial;
            for(int i=first+1;i<=last;i++)
            {
                var current=new ElectrochemicalCellSnapshotReview(run,component,i);
                var p=new ElectrochemicalCellInterval(run,component,i).Reconstructed;
                double dt=current.Seconds-previous.Seconds;
                maxV=Math.Max(maxV,Math.Abs(current.Volts-previous.Volts)/dt);
                maxS=Math.Max(maxS,Math.Abs(current.Fraction-previous.Fraction)/dt);
                maxT=Math.Max(maxT,Math.Abs(current.Kelvin-previous.Kelvin)/dt);
                signed+=dt*p.DeliveredAmps;
                absolute+=dt*Math.Abs(p.DeliveredAmps);
                heat+=dt*p.Heat;
                fastHeat+=dt*p.FastHeat;
                slowHeat+=dt*p.SlowHeat;
                previous=current;
            }
            MaximumTerminalSlope=maxV;
            MaximumFractionSlope=maxS;
            MaximumThermalSlope=maxT;
            SignedChargeThroughput=signed;
            AbsoluteChargeThroughput=absolute;
            MeanPhysicalHeat=heat/Duration;
            MeanFastHeat=fastHeat/Duration;
            MeanSlowHeat=slowHeat/Duration;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual retained cell finite-window drift (no settling classification)\n");
            text.AppendLine("Window ["+N(Initial.Seconds)+", "+N(Final.Seconds)+"] s; terminal / OCV change "+N(TerminalChange)+" / "+N(OpenCircuitChange)+" V");
            text.AppendLine("Fast / slow polarization changes "+N(FastChange)+" / "+N(SlowChange)+" V; remaining-fraction change "+N(FractionChange)+"; temperature change "+N(KelvinChange)+" K");
            text.AppendLine("Mean / maximum absolute terminal slope "+N(MeanTerminalSlope)+" / "+N(MaximumTerminalSlope)+" V/s; maximum charge-fraction / thermal slopes "+N(MaximumFractionSlope)+" 1/s / "+N(MaximumThermalSlope)+" K/s");
            text.AppendLine("Signed / absolute delivered charge "+N(SignedChargeThroughput)+" / "+N(AbsoluteChargeThroughput)+" C; mean total / fast-relaxation / slow-relaxation heat "+N(MeanPhysicalHeat)+" / "+N(MeanFastHeat)+" / "+N(MeanSlowHeat)+" W");
            text.AppendLine("No quiet/settled threshold is silently selected. A nearly constant terminal voltage can coexist with chemical depletion or compensating polarization relaxation. Signed charge may cancel reversals while absolute throughput remains nonzero. The selected window can include actual source/chamber events; endpoint slopes do not bound unsampled extrema. This is not a steady-state battery equilibrium, remaining-runtime estimate, full-cycle efficiency, thermal safety or convergence certificate.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("initial_s,final_s,terminal_change_V,OCV_change_V,fast_change_V,slow_change_V,fraction_change,temperature_change_K,mean_terminal_slope_V_s,max_terminal_slope_V_s,max_fraction_slope_per_s,max_thermal_slope_K_s,signed_delivered_C,absolute_delivered_C,mean_heat_W,mean_fast_heat_W,mean_slow_heat_W\n");
            text.AppendLine(string.Join(",",N(Initial.Seconds),N(Final.Seconds),N(TerminalChange),N(OpenCircuitChange),N(FastChange),N(SlowChange),N(FractionChange),N(KelvinChange),N(MeanTerminalSlope),N(MaximumTerminalSlope),N(MaximumFractionSlope),N(MaximumThermalSlope),N(SignedChargeThroughput),N(AbsoluteChargeThroughput),N(MeanPhysicalHeat),N(MeanFastHeat),N(MeanSlowHeat)));
            return text.ToString();
        }
    }
}
