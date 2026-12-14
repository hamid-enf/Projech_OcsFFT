using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalJunctionPoint
    {
        public double TerminalVoltage { get; }
        public double Current { get; }
        public double Conductance { get; }
        public double JunctionVoltage { get; }
        public double SeriesLoss { get; }
        public double JunctionPower { get; }
        public bool NumericalContinuation { get; }
        internal PhysicalJunctionPoint(InfrastructureJunctionLaw law,double voltage)
        {
            TerminalVoltage=voltage;
            Current=law.Current(voltage,out double conductance,true);
            Conductance=conductance;
            JunctionVoltage=voltage-Current*law.SeriesResistance.Selected;
            SeriesLoss=Current*Current*law.SeriesResistance.Selected;
            JunctionPower=JunctionVoltage*Current;
            NumericalContinuation=law.UsesContinuation(voltage,Current);
        }
    }
    public sealed class PhysicalJunctionCharacterization
    {
        public string Origin { get; }
        public IReadOnlyList<PhysicalJunctionPoint> Points { get; }
        public double Kelvin { get; }
        public double MinimumVoltage => Points[0].TerminalVoltage;
        public double MaximumVoltage => Points.Last().TerminalVoltage;
        private PhysicalJunctionCharacterization(InfrastructureBranch branch,double minimum,double maximum,int intervals)
        {
            var law=branch?.JunctionLaw??throw new ArgumentException("An independently retained actual junction branch is required.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum||Math.Abs(minimum)>1000||Math.Abs(maximum)>1000||intervals<8||intervals>2048)
                throw new ArgumentException("Bounded explicit voltage window and 8..2048 intervals required.");
            Origin=branch.Origin;
            Kelvin=law.Kelvin;
            var points=new List<PhysicalJunctionPoint>();
            for(int index=0;index<=intervals;index++)
            {
                double voltage=index==intervals?maximum:minimum+(maximum-minimum)*index/intervals;
                points.Add(new PhysicalJunctionPoint(law,voltage));
            }
            Points=points.AsReadOnly();
        }
        public static PhysicalJunctionCharacterization Sample(InfrastructureBranch branch,double minimum,double maximum,int intervals=256)
        {
            return new PhysicalJunctionCharacterization(branch,minimum,maximum,intervals);
        }
        public string Describe()
        {
            var text=new StringBuilder("Independent retained junction terminal I/V\n");
            text.Append(Origin).Append(" | ").Append(N(Kelvin)).AppendLine(" K");
            text.Append(Points.Count).Append(" material-law samples; terminal window ").Append(N(MinimumVoltage)).Append("..").Append(N(MaximumVoltage)).AppendLine(" V");
            text.Append("Signed current range: ").Append(N(Points.Min(p=>p.Current))).Append("..").Append(N(Points.Max(p=>p.Current))).AppendLine(" A");
            text.Append("Conductance range: ").Append(N(Points.Min(p=>p.Conductance))).Append("..").Append(N(Points.Max(p=>p.Conductance))).AppendLine(" S");
            text.Append("Numerical continuation points: ").Append(Points.Count(p=>p.NumericalContinuation)).AppendLine();
            text.AppendLine("Series resistance is solved implicitly by the original terminal model. This is a fixed-temperature conduction characteristic, not a circuit operating point or transient. Breakdown and voltage validity remain independently enforced. Numerical continuation is explicitly identified; it is not manufacturer-calibrated avalanche/forward behavior. No junction charge, reverse recovery, carrier reservoir, thermal self-heating, photon efficiency or optical output is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("terminal_V,into_anode_A,conductance_S,junction_V,series_loss_W,junction_power_W,numerical_continuation\n");
            foreach(var point in Points)
                text.Append(N(point.TerminalVoltage)).Append(',').Append(N(point.Current)).Append(',').Append(N(point.Conductance)).Append(',').Append(N(point.JunctionVoltage)).Append(',').Append(N(point.SeriesLoss)).Append(',').Append(N(point.JunctionPower)).Append(',').Append(point.NumericalContinuation).AppendLine();
            return text.ToString();
        }
        public static string AcceptedHistory(ProjectPhysicalRun run,string componentId,string branchId)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Accepted shared-network junction history required.");
            var component=run.Run.Document.Components.Single(c=>c.Id==componentId);
            var branch=component.Infrastructure?.Branches.SingleOrDefault(b=>b.Id==branchId&&b.JunctionLaw!=null)??throw new ArgumentException("Actual retained junction branch required.");
            double series=0,junction=0,terminal=0,maximum=0;
            int continued=0;
            var text=new StringBuilder(run.IsComplete?"COMPLETE finite accepted junction record\n":"ACCEPTED PREFIX ONLY\n");
            for(int index=1;index<run.Samples.Count;index++)
            {
                var sample=run.Run.Samples[index];
                double step=sample.Seconds-run.Samples[index-1].Seconds;
                double Read(string key) => sample.Observations[component.Id+"."+branch.Id+"."+key].Value;
                series+=step*Read("series-joule");
                junction+=step*Read("junction-power");
                terminal+=step*Read("terminal-power");
                maximum=Math.Max(maximum,Math.Abs(Read("terminal-power")-Read("series-joule")-Read("junction-power")));
                if(Read("numerical-continuation")!=0) continued++;
            }
            text.Append(branch.Origin).AppendLine();
            text.Append("Terminal work: ").Append(N(terminal)).AppendLine(" J");
            text.Append("Series loss: ").Append(N(series)).AppendLine(" J");
            text.Append("Junction electrical dissipation: ").Append(N(junction)).AppendLine(" J");
            text.Append("Work split residual: ").Append(N(terminal-series-junction)).AppendLine(" J");
            text.Append("Largest accepted power split residual: ").Append(N(maximum)).AppendLine(" W");
            text.Append("Intervals touching mathematical continuation: ").Append(continued).AppendLine();
            text.AppendLine("These are electrical conduction receipts. Junction electrical dissipation is not automatically visible light, an optical spectrum or a spatial heat distribution. No unretained conversion coefficient or thermal mass is fabricated.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
