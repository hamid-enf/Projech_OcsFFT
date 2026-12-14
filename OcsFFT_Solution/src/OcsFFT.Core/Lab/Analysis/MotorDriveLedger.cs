using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorDriveWork
    {
        public string Component { get; }
        public string Family { get; }
        public double TerminalWork { get; private set; }
        public double ElectricalSourceWork { get; private set; }
        public double ShaftSourceWork { get; private set; }
        public double MagneticOrCapacitiveIncrement { get; private set; }
        public double MechanicalIncrement { get; private set; }
        public double ThermalIncrement { get; private set; }
        public double HeatOrAmbientExport { get; private set; }
        public double MethodDefect { get; private set; }
        public double MaximumIntervalClosure { get; private set; }
        public double Closure => TerminalWork+ElectricalSourceWork+ShaftSourceWork-MagneticOrCapacitiveIncrement-MechanicalIncrement-ThermalIncrement-HeatOrAmbientExport-MethodDefect;
        internal MotorDriveWork(PhysicalAssemblyRun run,AssemblyComponent part,int first,int last)
        {
            Component=part.Id;
            Family=part.FamilyName;
            for(int index=first+1;index<=last;index++)
            {
                double terminal,source=0,shaft=0,field,mechanical=0,thermal,export,defect;
                if(part.Analog?.Motor!=null)
                {
                    var p=new BrushMotorInterval(run,part.Id,index);
                    terminal=p.TerminalWork;
                    shaft=p.ShaftSourceWork;
                    field=p.MagneticIncrement;
                    mechanical=p.KineticIncrement+p.SpringIncrement;
                    thermal=p.ThermalIncrement;
                    export=p.AmbientWork+p.Step*p.LoadFrictionHeat;
                    defect=p.MethodDefect;
                }
                else
                {
                    var p=new PowerStageComponentWork(run,part,index);
                    terminal=p.TerminalWork;
                    source=p.SourceEmfWork;
                    field=p.FieldIncrement;
                    thermal=p.ThermalIncrement;
                    export=p.HeatOrAmbientExport;
                    defect=p.MethodDefect;
                }
                TerminalWork+=terminal;
                ElectricalSourceWork+=source;
                ShaftSourceWork+=shaft;
                MagneticOrCapacitiveIncrement+=field;
                MechanicalIncrement+=mechanical;
                ThermalIncrement+=thermal;
                HeatOrAmbientExport+=export;
                MethodDefect+=defect;
                MaximumIntervalClosure=Math.Max(MaximumIntervalClosure,Math.Abs(terminal+source+shaft-field-mechanical-thermal-export-defect));
            }
        }
    }
    public sealed class MotorDriveLedger
    {
        public IReadOnlyList<MotorDriveWork> Components { get; }
        public double Start { get; }
        public double End { get; }
        public double MaximumNodeResidual { get; }
        public double TerminalWorkSum { get; }
        public double ElectricalSourceWork { get; }
        public double ShaftSourceWork { get; }
        public double FieldIncrement { get; }
        public double MechanicalIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientAndHeatExport { get; }
        public double MethodDefect { get; }
        public double CombinedClosure => ElectricalSourceWork+ShaftSourceWork-FieldIncrement-MechanicalIncrement-ThermalIncrement-AmbientAndHeatExport-MethodDefect;
        public MotorDriveLedger(PhysicalAssemblyRun run,int first,int last)
        {
            if(run==null||first<0||last<=first||last>=run.Samples.Count) throw new ArgumentException("Actual nonempty motor-drive endpoint window required.");
            if(!run.Document.Components.Any(p=>p.Analog?.Motor!=null)) throw new ArgumentException("Actual motor construction required, not a resistor relabelled as a motor.");
            Start=run.Samples[first].Seconds;
            End=run.Samples[last].Seconds;
            var rows=run.Document.Components.Select(p=>new MotorDriveWork(run,p,first,last)).ToArray();
            Components=Array.AsReadOnly(rows);
            ElectricalSourceWork=rows.Sum(p=>p.ElectricalSourceWork);
            ShaftSourceWork=rows.Sum(p=>p.ShaftSourceWork);
            FieldIncrement=rows.Sum(p=>p.MagneticOrCapacitiveIncrement);
            MechanicalIncrement=rows.Sum(p=>p.MechanicalIncrement);
            ThermalIncrement=rows.Sum(p=>p.ThermalIncrement);
            AmbientAndHeatExport=rows.Sum(p=>p.HeatOrAmbientExport);
            MethodDefect=rows.Sum(p=>p.MethodDefect);
            TerminalWorkSum=rows.Sum(p=>p.TerminalWork);
            double residual=0;
            for(int index=first+1;index<=last;index++)
            {
                var sample=run.Samples[index];
                var currents=run.Document.Nodes.ToDictionary(n=>n.Id,n=>0.0,StringComparer.Ordinal);
                foreach(var part in run.Document.Components)
                    foreach(string pin in part.PinIds) currents[part.Node(pin)]+=sample.TerminalCurrents[part.Id+":"+pin];
                residual=Math.Max(residual,currents.Values.Max(Math.Abs));
            }
            MaximumNodeResidual=residual;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual whole motor-drive source / electrical / shaft / thermal ledger\n");
            text.AppendLine("Accepted window "+N(Start)+" to "+N(End)+" s; maximum all-node KCL "+N(MaximumNodeResidual)+" A; all-terminal work sum "+N(TerminalWorkSum)+" J");
            text.AppendLine("Electrical EMF export "+N(ElectricalSourceWork)+" J; prescribed shaft source work "+N(ShaftSourceWork)+" J");
            text.AppendLine("Electrical field increment "+N(FieldIncrement)+" J; kinetic/spring increment "+N(MechanicalIncrement)+" J; junction thermal increment "+N(ThermalIncrement)+" J");
            text.AppendLine("Ambient/resistive/load friction export "+N(AmbientAndHeatExport)+" J; BE method defect "+N(MethodDefect)+" J; combined closure "+N(CombinedClosure)+" J");
            foreach(var p in Components)
                text.AppendLine(p.Component+" | "+p.Family+" | terminal "+N(p.TerminalWork)+" J | electrical/shaft sources "+N(p.ElectricalSourceWork)+" / "+N(p.ShaftSourceWork)+" J | field/mechanical/thermal "+N(p.MagneticOrCapacitiveIncrement)+" / "+N(p.MechanicalIncrement)+" / "+N(p.ThermalIncrement)+" J | export "+N(p.HeatOrAmbientExport)+" J | defect "+N(p.MethodDefect)+" J | closure "+N(p.Closure)+" J");
            text.AppendLine("Actual external rectifiers and switch junctions retain their own currents, capacitor storage and thermal receipts. A generator can charge the DC link or force finite Thevenin source absorption. Neither sink capability of real hardware nor safe regenerative braking follows from this mathematical source. Unsupported unrelated part families throw rather than disappearing from conservation accounting. This is not an executed regression or manufacturer efficiency verdict.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,family,terminal_J,electrical_source_J,shaft_source_J,electrical_field_increment_J,mechanical_increment_J,thermal_increment_J,heat_or_ambient_export_J,method_defect_J,closure_J,max_interval_closure_J\n");
            foreach(var p in Components)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),InstrumentationComplexSystem.Quote(p.Family),N(p.TerminalWork),N(p.ElectricalSourceWork),N(p.ShaftSourceWork),N(p.MagneticOrCapacitiveIncrement),N(p.MechanicalIncrement),N(p.ThermalIncrement),N(p.HeatOrAmbientExport),N(p.MethodDefect),N(p.Closure),N(p.MaximumIntervalClosure)));
            return text.ToString();
        }
    }
}
