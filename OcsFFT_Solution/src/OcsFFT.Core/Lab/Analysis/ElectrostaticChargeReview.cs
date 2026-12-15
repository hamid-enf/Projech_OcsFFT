using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticChargeRow
    {
        public double Seconds { get; }
        public double TerminalCoulombs { get; }
        public double ClampedChange { get; }
        public double MotionChange { get; }
        public double AbsorptionCharge { get; }
        public double LeakCharge { get; }
        public double InternalAbsorptionChange { get; }
        public double TerminalBalance => TerminalCoulombs-ClampedChange-MotionChange-AbsorptionCharge-LeakCharge;
        public double DielectricBalance => InternalAbsorptionChange-AbsorptionCharge;
        internal ElectrostaticChargeRow(double seconds,double terminal,double clamped,double motion,double absorption,double leakage,double internalChange)
        {
            Seconds=seconds;
            TerminalCoulombs=terminal;
            ClampedChange=clamped;
            MotionChange=motion;
            AbsorptionCharge=absorption;
            LeakCharge=leakage;
            InternalAbsorptionChange=internalChange;
        }
    }
    public sealed class ElectrostaticChargeReview
    {
        public IReadOnlyList<ElectrostaticChargeRow> Rows { get; }
        public ElectrostaticChargeReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained electrostatic charge window required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal electrostatic construction required.");
            var initial=new ElectrostaticSnapshotReview(run,component,first);
            var rows=new List<ElectrostaticChargeRow>();
            double terminal=0,absorption=0,leak=0,clamped=0,motion=0;
            for(int i=first+1;i<=end;i++)
            {
                var p=new ElectrostaticInterval(run,component,i).Reconstructed;
                terminal+=p.Step*run.Samples[i].TerminalCurrents[component+":P"];
                absorption+=p.Step*p.AbsorptionAmps;
                leak+=p.Step*p.LeakAmps;
                clamped+=p.Step*p.ClampedAmps;
                motion+=p.Step*p.MotionAmps;
                double internalChange=m.V("absorptionFarads")*(p.AbsorptionVolts-initial.Absorption);
                rows.Add(new ElectrostaticChargeRow(run.Samples[i].Seconds,terminal,clamped,motion,absorption,leak,internalChange));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Rows.Last();
            var text=new StringBuilder("Actual terminal-charge / reciprocal motion-charge inventory\n");
            text.AppendLine("Integrated terminal / clamped-field / motion / dielectric-branch / leakage charge "+N(p.TerminalCoulombs)+" / "+N(p.ClampedChange)+" / "+N(p.MotionChange)+" / "+N(p.AbsorptionCharge)+" / "+N(p.LeakCharge)+" C");
            text.AppendLine("Internal dielectric capacitor charge change "+N(p.InternalAbsorptionChange)+" C; maximum terminal / dielectric cumulative balance "+N(Rows.Max(r=>Math.Abs(r.TerminalBalance)))+" / "+N(Rows.Max(r=>Math.Abs(r.DielectricBalance)))+" C");
            text.AppendLine("The exact interval motion split is oldVoltage*deltaCapacitance; the field split is endpointCapacitance*deltaVoltage. Their sum telescopes to delta(C(x)*v), but their individual sums depend on the actual path. It is not free charge created from nothing: electrical charge flow and mechanical force share the reciprocal coupling. Dielectric relaxation branch storage is separate from the variable-gap charge contract. Leakage carries charge without storing it. This accounting does not establish microscopic bound-charge distribution, domain polarization, noise, pyroelectric response or commercial sensitivity calibration.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,terminal_C,clamped_change_C,motion_change_C,dielectric_branch_C,leak_C,internal_dielectric_change_C,terminal_balance_C,dielectric_balance_C\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.TerminalCoulombs),N(p.ClampedChange),N(p.MotionChange),N(p.AbsorptionCharge),N(p.LeakCharge),N(p.InternalAbsorptionChange),N(p.TerminalBalance),N(p.DielectricBalance)));
            return text.ToString();
        }
    }
}
