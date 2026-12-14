using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialBusNetworkInterval
    {
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public int EnabledDrivers { get; }
        public bool OpposedDrivers { get; }
        public double DeviceHeatWork { get; }
        public double SourceWork { get; }
        public double ReturnSourceWork { get; }
        public double PassiveHeatWork { get; }
        public double FieldIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double MethodDefect { get; }
        public double TerminalClosure { get; }
        public double Closure => SourceWork-PassiveHeatWork-FieldIncrement-ThermalIncrement-AmbientWork-MethodDefect;
        public double MinimumDifferential { get; }
        public double MaximumDifferential { get; }
        public double MaximumKelvin { get; }
        public double MaximumPinResidual { get; }
        public IReadOnlyList<DifferentialLinkInterval> Devices { get; }
        public DifferentialBusNetworkInterval(PhysicalAssemblyRun run,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted shared bus interval required.");
            var links=run.Document.Components.Where(p=>p.Analog?.DifferentialLink!=null).ToArray();
            if(links.Length==0) throw new ArgumentException("At least one actual finite differential link required.");
            if(run.Document.Components.Any(p=>p.Analog!=null&&p.Analog.DifferentialLink==null)) throw new ArgumentException("This independent bus balance supports only explicit primitives and differential links.");
            var rows=links.Select(p=>new DifferentialLinkInterval(run,p.Id,index)).ToArray();
            var enabled=rows.Where(p=>p.DriverEnabled).ToArray();
            Start=run.Samples[index-1].Seconds;
            End=run.Samples[index].Seconds;
            EnabledDrivers=enabled.Length;
            OpposedDrivers=enabled.Any(p=>p.Target<0)&&enabled.Any(p=>p.Target>0);
            MinimumDifferential=rows.Min(p=>p.Differential);
            MaximumDifferential=rows.Max(p=>p.Differential);
            MaximumKelvin=rows.Max(p=>p.Kelvin);
            MaximumPinResidual=rows.Max(p=>p.MaximumPinResidual);
            DeviceHeatWork=rows.Sum(p=>p.Step*p.Heat);
            double source=0,returnSource=0,passiveHeat=0,field=rows.Sum(p=>p.PinEnergyIncrement),thermal=rows.Sum(p=>p.ThermalIncrement);
            double ambient=rows.Sum(p=>p.AmbientWork),defect=rows.Sum(p=>p.PinMethodDefect),terminal=rows.Sum(p=>p.TerminalWork);
            var point=run.Samples[index];
            var previous=run.Samples[index-1];
            foreach(var part in run.Document.Components.Where(p=>p.Primitive.HasValue))
            {
                double v=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
                double old=previous.NodeVolts[part.Node("P")]-previous.NodeVolts[part.Node("N")];
                double amps=point.TerminalCurrents[part.Id+":P"],work=Step*v*amps;
                terminal+=work;
                switch(part.Primitive.Value)
                {
                    case AssemblyPrimitive.Resistor:
                        passiveHeat+=Step*amps*amps*part.Value.Typ;
                        break;
                    case AssemblyPrimitive.Capacitor:
                        field+=.5*part.Value.Typ*(v*v-old*old);
                        defect+=.5*part.Value.Typ*(v-old)*(v-old);
                        break;
                    case AssemblyPrimitive.Inductor:
                        double oldAmps=previous.HasIntervalReceipt?previous.TerminalCurrents[part.Id+":P"]:0;
                        field+=.5*part.Value.Typ*(amps*amps-oldAmps*oldAmps);
                        defect+=.5*part.Value.Typ*(amps-oldAmps)*(amps-oldAmps);
                        passiveHeat+=Step*part.SeriesOhms*amps*amps;
                        break;
                    case AssemblyPrimitive.VoltageDriver:
                        double emf=part.Drive.At((Start+End)*.5),delivered=-Step*emf*amps;
                        source+=delivered;
                        if(part.Id=="return-offset-source") returnSource+=delivered;
                        passiveHeat+=Step*part.SeriesOhms*amps*amps;
                        break;
                    default:
                        throw new ArgumentException("Unsupported independent bus passive/source branch.");
                }
            }
            SourceWork=source;
            ReturnSourceWork=returnSource;
            PassiveHeatWork=passiveHeat;
            FieldIncrement=field;
            ThermalIncrement=thermal;
            AmbientWork=ambient;
            MethodDefect=defect;
            TerminalClosure=terminal;
            Devices=Array.AsReadOnly(rows);
        }
    }
    public sealed class DifferentialBusNetworkReview
    {
        public IReadOnlyList<DifferentialBusNetworkInterval> Intervals { get; }
        public double SourceWork => Intervals.Sum(p=>p.SourceWork);
        public double ReturnSourceWork => Intervals.Sum(p=>p.ReturnSourceWork);
        public double DeviceHeatWork => Intervals.Sum(p=>p.DeviceHeatWork);
        public double PassiveHeatWork => Intervals.Sum(p=>p.PassiveHeatWork);
        public double FieldIncrement => Intervals.Sum(p=>p.FieldIncrement);
        public double ThermalIncrement => Intervals.Sum(p=>p.ThermalIncrement);
        public double AmbientWork => Intervals.Sum(p=>p.AmbientWork);
        public double MethodDefect => Intervals.Sum(p=>p.MethodDefect);
        public double OpposedDuration => Intervals.Where(p=>p.OpposedDrivers).Sum(p=>p.Step);
        public double MultipleDriverDuration => Intervals.Where(p=>p.EnabledDrivers>1).Sum(p=>p.Step);
        public double OpposedDeviceHeat => Intervals.Where(p=>p.OpposedDrivers).Sum(p=>p.DeviceHeatWork);
        public double Closure => SourceWork-PassiveHeatWork-FieldIncrement-ThermalIncrement-AmbientWork-MethodDefect;
        public DifferentialBusNetworkReview(PhysicalAssemblyRun run,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Nonempty actual shared-bus endpoint window required.");
            Intervals=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new DifferentialBusNetworkInterval(run,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independent lumped shared-bus network balance\n");
            text.AppendLine("Window ["+N(Intervals[0].Start)+", "+N(Intervals.Last().End)+"] s; actual accepted intervals "+Intervals.Count);
            text.AppendLine("Source delivered work (all control/supply/return EMFs) "+N(SourceWork)+" J; subset return-offset EMF work "+N(ReturnSourceWork)+" J");
            text.AppendLine("External passive/series-R heat "+N(PassiveHeatWork)+" J; internal device heat "+N(DeviceHeatWork)+" J (already represented by junction + ambient, not double-subtracted)");
            text.AppendLine("Total electrical field increment "+N(FieldIncrement)+" J; junction increment "+N(ThermalIncrement)+" J; signed ambient work "+N(AmbientWork)+" J; numerical BE defect "+N(MethodDefect)+" J");
            text.AppendLine("Network work closure "+N(Closure)+" J; maximum interval closure "+N(Intervals.Max(p=>Math.Abs(p.Closure)))+" J; terminal Tellegen closure "+N(Intervals.Max(p=>Math.Abs(p.TerminalClosure)))+" J");
            text.AppendLine("Multiple-enabled-driver duration "+N(MultipleDriverDuration)+" s; opposed-target subset "+N(OpposedDuration)+" s; actual device heat in opposed subset "+N(OpposedDeviceHeat)+" J");
            text.AppendLine("Peak declared junction "+N(Intervals.Max(p=>p.MaximumKelvin))+" K; maximum reconstructed pin residual "+N(Intervals.Max(p=>p.MaximumPinResidual))+" A");
            text.AppendLine("Opposed target is a memory classification, not a fault detector or arbitration protocol. Heat includes crossover/load/leakage and is not causally labelled collision-only. Ground-offset source work is included with its true sign. Initial reservoir/line fields are assumptions and are accounted only through increments; source absorption is mathematical, not hardware sink qualification. Lumped R/L/C wiring is not a distributed cable/reflection model.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,enabled_drivers,opposed_targets,source_J,return_source_J,external_heat_J,internal_heat_J,field_increment_J,thermal_increment_J,ambient_J,BE_defect_J,closure_J,tellegen_J,min_diff_V,max_diff_V,max_K\n");
            foreach(var p in Intervals)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),p.EnabledDrivers,p.OpposedDrivers?"1":"0",N(p.SourceWork),N(p.ReturnSourceWork),N(p.PassiveHeatWork),N(p.DeviceHeatWork),N(p.FieldIncrement),N(p.ThermalIncrement),N(p.AmbientWork),N(p.MethodDefect),N(p.Closure),N(p.TerminalClosure),N(p.MinimumDifferential),N(p.MaximumDifferential),N(p.MaximumKelvin)));
            return text.ToString();
        }
    }
}
