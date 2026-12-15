using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticAssemblyInventoryRow
    {
        public string Component { get; }
        public string PositiveNode { get; }
        public string NegativeNode { get; }
        public double InitialPosition { get; }
        public double FinalPosition { get; }
        public double InitialVelocity { get; }
        public double FinalVelocity { get; }
        public double InitialKelvin { get; }
        public double FinalKelvin { get; }
        public double InitialEnergy { get; }
        public double FinalEnergy { get; }
        public double ElectricalInput { get; }
        public double MechanicalExport { get; }
        public double ChamberExport { get; }
        public double MethodDefect { get; }
        public double Closure => ElectricalInput-(FinalEnergy-InitialEnergy)-MechanicalExport-ChamberExport-MethodDefect;
        internal ElectrostaticAssemblyInventoryRow(PhysicalAssemblyRun run,string component,int first,int last)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var a=new ElectrostaticSnapshotReview(run,component,first);
            var b=new ElectrostaticSnapshotReview(run,component,last);
            var work=new ElectrostaticHistory(run,component,first,last);
            Component=component;
            PositiveNode=part.Node("P");
            NegativeNode=part.Node("N");
            InitialPosition=a.Position;
            FinalPosition=b.Position;
            InitialVelocity=a.Velocity;
            FinalVelocity=b.Velocity;
            InitialKelvin=a.Kelvin;
            FinalKelvin=b.Kelvin;
            InitialEnergy=a.FieldEnergy+a.KineticEnergy+a.PotentialEnergy+a.SensibleEnergy;
            FinalEnergy=b.FieldEnergy+b.KineticEnergy+b.PotentialEnergy+b.SensibleEnergy;
            ElectricalInput=work.TerminalWork;
            MechanicalExport=work.MechanicalWork;
            ChamberExport=work.AmbientWork;
            MethodDefect=work.MethodDefect;
        }
    }
    public sealed class ElectrostaticAssemblyInventory
    {
        public IReadOnlyList<ElectrostaticAssemblyInventoryRow> Rows { get; }
        public double PositionSpread { get; }
        public double VelocitySpread { get; }
        public double KelvinSpread { get; }
        public double Closure => Rows.Sum(p=>p.Closure);
        public ElectrostaticAssemblyInventory(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained nonempty electrostatic assembly window required.");
            var parts=run.Document.Components.Where(p=>p.Analog?.Electrostatic!=null).ToArray();
            if(parts.Length==0) throw new ArgumentException("Actual independent electrostatic transducer inventory required.");
            Rows=Array.AsReadOnly(parts.Select(p=>new ElectrostaticAssemblyInventoryRow(run,p.Id,first,end)).ToArray());
            PositionSpread=Rows.Max(p=>p.FinalPosition)-Rows.Min(p=>p.FinalPosition);
            VelocitySpread=Rows.Max(p=>p.FinalVelocity)-Rows.Min(p=>p.FinalVelocity);
            KelvinSpread=Rows.Max(p=>p.FinalKelvin)-Rows.Min(p=>p.FinalKelvin);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independent electrostatic transducers sharing an electrical assembly\n");
            foreach(var p in Rows) text.AppendLine(p.Component+": "+p.PositiveNode+" -> "+p.NegativeNode+"; actual final coordinate "+N(p.FinalPosition)+" m, velocity "+N(p.FinalVelocity)+" m/s, electrode/suspension "+N(p.FinalKelvin)+" K; work closure "+N(p.Closure)+" J");
            text.AppendLine("Final coordinate / velocity / temperature spread "+N(PositionSpread)+" m / "+N(VelocitySpread)+" m/s / "+N(KelvinSpread)+" K; summed IC closures "+N(Closure)+" J");
            text.AppendLine("Distinct transducers have distinct mechanical and thermal states, even when pins share graph nodes. Electrical interaction is actual reciprocal node loading. No common mechanical beam, cross-coupled strain, mutual acoustic impedance or thermal contact is inferred from proximity, shared node names or equal parameters. Relative sensible-energy origins remain component-specific and cancel only in each component's own window difference. This sum is an IC-only inventory, not the complete external-source/load network closure.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,P_node,N_node,initial_position_m,final_position_m,initial_velocity_m_s,final_velocity_m_s,initial_K,final_K,initial_relative_store_J,final_relative_store_J,electrical_input_J,mechanical_export_J,chamber_export_J,method_defect_J,closure_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),InstrumentationComplexSystem.Quote(p.PositiveNode),InstrumentationComplexSystem.Quote(p.NegativeNode),N(p.InitialPosition),N(p.FinalPosition),N(p.InitialVelocity),N(p.FinalVelocity),N(p.InitialKelvin),N(p.FinalKelvin),N(p.InitialEnergy),N(p.FinalEnergy),N(p.ElectricalInput),N(p.MechanicalExport),N(p.ChamberExport),N(p.MethodDefect),N(p.Closure)));
            return text.ToString();
        }
    }
}
