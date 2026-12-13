using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MagneticWindingEvidence
    {
        public int Winding { get; }
        public double CurrentAmps { get; }
        public double InductiveVoltage { get; }
        public double CopperDropVolts { get; }
        public double TerminalVolts => InductiveVoltage+CopperDropVolts;
        public double FluxLinkage { get; }
        public double CopperPowerWatts { get; }
        internal MagneticWindingEvidence(int index,double amps,double volts,double flux,double resistance)
        {
            Winding=index+1; CurrentAmps=amps; InductiveVoltage=volts; FluxLinkage=flux;
            CopperDropVolts=amps*resistance; CopperPowerWatts=amps*amps*resistance;
            if(!double.IsFinite(CopperPowerWatts)||!double.IsFinite(TerminalVolts)) throw new ArgumentException("Magnetic readback overflow.");
        }
    }
    public sealed class MagneticAssemblyEvidence
    {
        public ComponentInstanceId Owner { get; }
        public double? PhysicalSeconds { get; }
        public double SharedFieldEnergyJoules { get; }
        public double CopperDissipationWatts { get; }
        public IReadOnlyList<MagneticWindingEvidence> Windings { get; }
        private MagneticAssemblyEvidence(ComponentInstanceId owner,PartValue value,double? time,double[] amps,double[] volts)
        {
            if(owner.IsEmpty||value?.Magnetic==null||amps.Length!=value.Magnetic.WindingCount||volts.Length!=amps.Length)
                throw new ArgumentException("Magnetic evidence needs a complete assembly state.");
            Owner=owner; PhysicalSeconds=time; SharedFieldEnergyJoules=value.Magnetic.Energy(value.Primary.Typ,amps);
            var flux=value.Magnetic.Flux(value.Primary.Typ,amps); var rows=new List<MagneticWindingEvidence>(); double copper=0;
            for(int i=0;i<amps.Length;i++)
            {
                var row=new MagneticWindingEvidence(i,amps[i],volts[i],flux[i],value.Magnetic.WindingResistance.Typ);
                rows.Add(row); copper+=row.CopperPowerWatts;
            }
            if(!double.IsFinite(copper)) throw new ArgumentException("Magnetic copper sum overflow.");
            CopperDissipationWatts=copper; Windings=new ReadOnlyCollection<MagneticWindingEvidence>(rows);
        }
        public static MagneticAssemblyEvidence FromTransient(ComponentInstanceId owner,PartValue value,TransientResult run)
        {
            if(value?.Magnetic==null||run?.Time==null||run.Time.Length==0||run.BranchStates==null)
                throw new ArgumentException("No retained accepted magnetic endpoint.");
            double time=run.Time[run.Time.Length-1]; var current=new double[value.Magnetic.WindingCount]; var voltage=new double[current.Length]; var seen=new bool[current.Length];
            foreach(var state in run.BranchStates)
                for(int i=0;i<current.Length;i++) if(state.Owner==MagneticWinding.Id(owner,i))
                {
                    if(seen[i]||state.Kind!=ElementKind.Inductor||state.PhysicalSeconds!=time||!state.IsCurrentDetermined)
                        throw new ArgumentException("Magnetic endpoint inventory is duplicated, stale or not a determined winding branch.");
                    seen[i]=true; current[i]=state.CurrentAtoBAmps; voltage[i]=state.VoltageAminusB;
                }
            foreach(bool found in seen) if(!found) throw new ArgumentException("A coupled winding is missing; no zero-current substitute.");
            return new MagneticAssemblyEvidence(owner,value,time,current,voltage);
        }
        public static MagneticAssemblyEvidence AtOperatingPoint(ComponentInstanceId owner,PartValue value,OperatingPointResult point,IList<LabElement> elements)
        {
            if(value?.Magnetic==null||point?.Ok!=true||elements==null) throw new ArgumentException("No successful magnetic operating point.");
            MagneticWinding.Inventory(elements); var current=new double[value.Magnetic.WindingCount]; var voltage=new double[current.Length]; var seen=new bool[current.Length];
            foreach(var e in elements) if(e?.Magnetic?.Assembly==owner)
            {
                int index=e.Magnetic.Index;
                if(seen[index]) throw new ArgumentException("Duplicate magnetic DC winding.");
                seen[index]=true;
                voltage[index]=point.VoltageBetween(e.NetA,e.NetB);
                // Ordinary DC inductors use the solver's explicitly finite
                // ideal-short conductance. Never pretend an exact branch row
                // exists when that DC assembly does not contain one.
                int row=-1;
                for(int r=point.System.NodeRows;r<point.System.Order;r++) if(point.System.RowLabels[r]=="branch:"+e.Owner) row=r;
                current[index]=row>=0?point.X[row]:voltage[index]*IdealShort.Conductance;
                if(!double.IsFinite(current[index])) throw new ArgumentException("Unavailable DC winding current.");
            }
            foreach(bool found in seen) if(!found) throw new ArgumentException("Missing compiled DC winding.");
            return new MagneticAssemblyEvidence(owner,value,null,current,voltage);
        }
        public string Describe()
        {
            var text=new StringBuilder(Owner+" shared magnetic assembly · ");
            text.AppendLine(PhysicalSeconds.HasValue?"accepted t="+N(PhysicalSeconds.Value)+" s":"solved DC, with solver short representation");
            text.AppendLine("winding\tdot_to_end_A\tinductive_V\tcopper_V\tterminal_V\tflux_Wb_turn\tcopper_W");
            foreach(var row in Windings)
                text.Append(row.Winding).Append('\t').Append(N(row.CurrentAmps)).Append('\t').Append(N(row.InductiveVoltage)).Append('\t').Append(N(row.CopperDropVolts)).Append('\t')
                    .Append(N(row.TerminalVolts)).Append('\t').Append(N(row.FluxLinkage)).Append('\t').AppendLine(N(row.CopperPowerWatts));
            text.Append("Shared field ").Append(N(SharedFieldEnergyJoules)).Append(" J; explicit copper loss ").Append(N(CopperDissipationWatts)).AppendLine(" W");
            text.AppendLine("Branch storage readouts allocate shared energy equally among windings so the aggregate ledger counts it once. This bookkeeping is not independent local winding energy. Per-winding quadrature defects include reversible interwinding exchange; inspect assembly totals. Copper loss is an explicit resistor branch, not hidden field dissipation. No core heating, saturation or insulation rating is inferred.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("owner,physical_s,winding,current_A,inductive_V,copper_V,terminal_V,flux_Wb_turn,copper_W,shared_field_J\n");
            foreach(var row in Windings)
                csv.Append(Owner.Value).Append(',').Append(PhysicalSeconds.HasValue?N(PhysicalSeconds.Value):"").Append(',').Append(row.Winding).Append(',').Append(N(row.CurrentAmps)).Append(',')
                    .Append(N(row.InductiveVoltage)).Append(',').Append(N(row.CopperDropVolts)).Append(',').Append(N(row.TerminalVolts)).Append(',').Append(N(row.FluxLinkage)).Append(',')
                    .Append(N(row.CopperPowerWatts)).Append(',').AppendLine(N(SharedFieldEnergyJoules));
            return csv.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
