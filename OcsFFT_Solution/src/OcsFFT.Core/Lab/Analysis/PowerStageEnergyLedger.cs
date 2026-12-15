using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageComponentWork
    {
        public string Component { get; }
        public string Family { get; }
        public double Start { get; }
        public double End { get; }
        public double TerminalWork { get; }
        public double FieldIncrement { get; }
        public double ThermalIncrement { get; }
        public double HeatOrAmbientExport { get; }
        public double MethodDefect { get; }
        public double SourceEmfWork { get; }
        public double OpticalInputWork { get; }
        public double OpticalExportWork { get; }
        public double CarrierIncrement { get; }
        public double ChemicalIncrement { get; }
        public double MechanicalExportWork { get; }
        public double MechanicalIncrement { get; }
        public double Closure => TerminalWork+SourceEmfWork+OpticalInputWork-OpticalExportWork-CarrierIncrement-ChemicalIncrement-MechanicalExportWork-MechanicalIncrement-FieldIncrement-ThermalIncrement-HeatOrAmbientExport-MethodDefect;
        internal PowerStageComponentWork(PhysicalAssemblyRun run,AssemblyComponent part,int index)
        {
            var before=run.Samples[index-1];
            var sample=run.Samples[index];
            Start=before.Seconds;
            End=sample.Seconds;
            double dt=End-Start;
            Component=part.Id;
            Family=part.FamilyName;
            double V(PhysicalAssemblySnapshot point,string p,string n) => point.NodeVolts[part.Node(p)]-point.NodeVolts[part.Node(n)];
            TerminalWork=dt*part.PinIds.Sum(pin=>sample.NodeVolts[part.Node(pin)]*sample.TerminalCurrents[part.Id+":"+pin]);
            if(part.Primitive.HasValue)
            {
                double v=V(sample,"P","N"),oldV=V(before,"P","N"),i=sample.TerminalCurrents[part.Id+":P"];
                switch(part.Primitive.Value)
                {
                    case AssemblyPrimitive.Resistor:
                        HeatOrAmbientExport=dt*v*v/part.Value.Typ;
                        break;
                    case AssemblyPrimitive.Capacitor:
                        FieldIncrement=.5*part.Value.Typ*(v*v-oldV*oldV);
                        MethodDefect=.5*part.Value.Typ*(v-oldV)*(v-oldV);
                        break;
                    case AssemblyPrimitive.Inductor:
                        double oldI=before.NextMemory.Get(part.Id+".inductor-current");
                        FieldIncrement=.5*part.Value.Typ*(i*i-oldI*oldI);
                        MethodDefect=.5*part.Value.Typ*(i-oldI)*(i-oldI);
                        HeatOrAmbientExport=dt*part.SeriesOhms*i*i;
                        break;
                    case AssemblyPrimitive.VoltageDriver:
                        double emf=part.Drive.At((Start+End)*.5);
                        SourceEmfWork=-dt*emf*i;
                        HeatOrAmbientExport=dt*part.SeriesOhms*i*i;
                        break;
                    default:
                        throw new ArgumentException("Unsupported primitive stage energy adapter.");
                }
                return;
            }
            if(part.Analog?.TrackHold!=null)
            {
                var receipt=new TrackHoldInterval(run,part.Id,index).Reconstructed;
                FieldIncrement=receipt.FieldIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.FieldDefect;
                return;
            }
            if(part.Analog?.Electrostatic!=null)
            {
                var receipt=new ElectrostaticInterval(run,part.Id,index).Reconstructed;
                FieldIncrement=receipt.FieldIncrement;
                MechanicalIncrement=receipt.KineticIncrement+receipt.PotentialIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MechanicalExportWork=receipt.LoadWork+receipt.DampingExport;
                MethodDefect=receipt.MethodDefect;
                return;
            }
            if(part.Analog?.Piezoelectric!=null)
            {
                var receipt=new PiezoelectricInterval(run,part.Id,index).Reconstructed;
                FieldIncrement=receipt.FieldIncrement;
                MechanicalIncrement=receipt.KineticIncrement+receipt.PotentialIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MechanicalExportWork=receipt.LoadWork+receipt.DampingExport;
                MethodDefect=receipt.MethodDefect;
                return;
            }
            if(part.Analog?.ElectrochemicalCell!=null)
            {
                var receipt=new ElectrochemicalCellInterval(run,part.Id,index).Reconstructed;
                ChemicalIncrement=receipt.ChemicalIncrement;
                FieldIncrement=receipt.PolarizationIncrement+receipt.PinIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.MethodDefect;
                return;
            }
            if(part.Analog?.Photovoltaic!=null)
            {
                var receipt=new PhotovoltaicInterval(run,part.Id,index).Reconstructed;
                FieldIncrement=receipt.FieldIncrement;
                CarrierIncrement=receipt.CarrierIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                OpticalInputWork=receipt.OpticalWork;
                OpticalExportWork=receipt.RadiationWork;
                MethodDefect=receipt.FieldDefect;
                return;
            }
            if(part.Analog?.ShuntReference!=null)
            {
                var receipt=new ShuntReferenceInterval(run,part.Id,index).Reconstructed;
                FieldIncrement=receipt.FieldIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.FieldDefect;
                return;
            }
            if(part.Analog?.MovingCoil!=null)
            {
                var receipt=new MovingCoilInterval(run,part.Id,index);
                FieldIncrement=receipt.Reconstructed.FieldIncrement+receipt.Reconstructed.KineticIncrement+receipt.Reconstructed.PotentialIncrement;
                ThermalIncrement=receipt.Reconstructed.ThermalIncrement;
                HeatOrAmbientExport=receipt.ExportWork;
                MethodDefect=receipt.MethodDefect;
                return;
            }
            if(part.Analog?.Thermoelectric!=null)
            {
                var receipt=new ThermoelectricInterval(run,part.Id,index).Reconstructed;
                FieldIncrement=receipt.FieldIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.FieldDefect;
                return;
            }
            if(part.Analog?.WeightedDac!=null)
            {
                var receipt=new WeightedDacInterval(run,part.Id,index).Reconstructed;
                FieldIncrement=receipt.FieldIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.FieldDefect;
                return;
            }
            if(part.Analog?.Multiplexer!=null)
            {
                var receipt=new MuxInterval(run,part.Id,index).Reconstructed;
                FieldIncrement=receipt.FieldIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.FieldDefect;
                return;
            }
            if(part.Analog?.OpticalCoupler!=null)
            {
                var receipt=new OpticalCouplerInterval(run,part.Id,index);
                FieldIncrement=receipt.FieldIncrement+receipt.OpticalIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork+receipt.Step*receipt.Escaped;
                MethodDefect=receipt.FieldDefect;
                return;
            }
            if(part.Analog?.DifferentialLink!=null)
            {
                var receipt=new DifferentialLinkInterval(run,part.Id,index);
                FieldIncrement=receipt.PinEnergyIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.PinMethodDefect;
                return;
            }
            if(part.Analog?.ChargePump!=null)
            {
                var receipt=new ChargePumpInterval(run,part.Id,index);
                FieldIncrement=receipt.PinEnergyIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.PinMethodDefect;
                return;
            }
            if(part.Analog?.GeneralIc!=null)
            {
                var receipt=new GeneralIcInterval(run,part.Id,index);
                FieldIncrement=receipt.PinCapacitorIncrement;
                ThermalIncrement=receipt.ThermalIncrement;
                HeatOrAmbientExport=receipt.AmbientWork;
                MethodDefect=receipt.PinCapacitorDefect;
                return;
            }
            if(part.Analog?.Transformer!=null)
            {
                var model=part.Analog.Transformer;
                double energy=0,oldEnergy=0,defect=0,copper=0;
                for(int row=0;row<model.WindingCount;row++)
                {
                    double current=sample.State(run.Layout,part,"winding-"+row);
                    double oldCurrent=before.State(run.Layout,part,"winding-"+row);
                    copper+=model.Resistance(row).Typ*current*current;
                    for(int col=0;col<model.WindingCount;col++)
                    {
                        double other=sample.State(run.Layout,part,"winding-"+col);
                        double oldOther=before.State(run.Layout,part,"winding-"+col);
                        double mutual=AssemblyAnalogStamp.Inductance(model,row,col);
                        energy+=.5*mutual*current*other;
                        oldEnergy+=.5*mutual*oldCurrent*oldOther;
                        defect+=.5*mutual*(current-oldCurrent)*(other-oldOther);
                    }
                }
                FieldIncrement=energy-oldEnergy;
                MethodDefect=defect;
                double primary=V(sample,"W1D","W1E");
                HeatOrAmbientExport=dt*(copper+primary*primary/model.Value("coreLossResistance"));
                double capIncrement=0,capDefect=0;
                void Capacitor(string p,string n,double farads)
                {
                    double now=V(sample,p,n),old=V(before,p,n);
                    capIncrement+=.5*farads*(now*now-old*old);
                    capDefect+=.5*farads*(now-old)*(now-old);
                }
                for(int winding=0;winding<model.WindingCount;winding++)
                {
                    string dot="W"+(winding+1)+"D",end="W"+(winding+1)+"E";
                    Capacitor(dot,end,model.Value(TransformerConstruction.Key(winding,"selfCapacitance")));
                    if(winding>0) Capacitor("W1D",dot,model.Value("interwindingCapacitance"));
                }
                FieldIncrement+=capIncrement;
                MethodDefect+=capDefect;
                return;
            }
            throw new ArgumentException("No explicit stage energy adapter for actual component "+part.Id+"; unrelated families are not assigned a fabricated passive identity.");
        }
    }
    public sealed class PowerStageEnergyLedger
    {
        public IReadOnlyList<PowerStageComponentWork> Entries { get; }
        public double TerminalWorkSum { get; }
        public double EmfWork { get; }
        public double OpticalInputWork { get; }
        public double OpticalExportWork { get; }
        public double CarrierIncrement { get; }
        public double ChemicalIncrement { get; }
        public double MechanicalExportWork { get; }
        public double MechanicalIncrement { get; }
        public double FieldIncrement { get; }
        public double ThermalIncrement { get; }
        public double HeatOrAmbientExport { get; }
        public double MethodDefect { get; }
        public double MaximumComponentClosure { get; }
        public double CombinedClosure => EmfWork+OpticalInputWork-OpticalExportWork-CarrierIncrement-ChemicalIncrement-MechanicalExportWork-MechanicalIncrement-FieldIncrement-ThermalIncrement-HeatOrAmbientExport-MethodDefect;
        public PowerStageEnergyLedger(PhysicalAssemblyRun run,PowerStagePorts ports)
        {
            if(run==null||ports==null) throw new ArgumentException("Actual stage run and explicit review window required.");
            var entries=new List<PowerStageComponentWork>();
            double tolerance=Math.Max(1e-15,run.Samples.Last().Seconds*1e-12);
            for(int index=1;index<run.Samples.Count;index++)
            {
                var before=run.Samples[index-1];
                var sample=run.Samples[index];
                if(before.Seconds<ports.WindowStart-tolerance||sample.Seconds>ports.WindowEnd+tolerance) continue;
                foreach(var part in run.Document.Components) entries.Add(new PowerStageComponentWork(run,part,index));
            }
            if(entries.Count==0) throw new ArgumentException("At least one complete actual accepted interval required.");
            Entries=entries.AsReadOnly();
            TerminalWorkSum=entries.Sum(p=>p.TerminalWork);
            EmfWork=entries.Sum(p=>p.SourceEmfWork);
            OpticalInputWork=entries.Sum(p=>p.OpticalInputWork);
            OpticalExportWork=entries.Sum(p=>p.OpticalExportWork);
            CarrierIncrement=entries.Sum(p=>p.CarrierIncrement);
            ChemicalIncrement=entries.Sum(p=>p.ChemicalIncrement);
            MechanicalExportWork=entries.Sum(p=>p.MechanicalExportWork);
            MechanicalIncrement=entries.Sum(p=>p.MechanicalIncrement);
            FieldIncrement=entries.Sum(p=>p.FieldIncrement);
            ThermalIncrement=entries.Sum(p=>p.ThermalIncrement);
            HeatOrAmbientExport=entries.Sum(p=>p.HeatOrAmbientExport);
            MethodDefect=entries.Sum(p=>p.MethodDefect);
            MaximumComponentClosure=entries.Max(p=>Math.Abs(p.Closure));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent complete actual stage energy ledger\n");
            text.AppendLine("Component interval rows = "+Entries.Count+"; signed terminal work sum = "+N(TerminalWorkSum)+" J");
            text.AppendLine("Actual EMF source work = "+N(EmfWork)+" J; field increment = "+N(FieldIncrement)+" J");
            text.AppendLine("Absorbed optical input / radiative export / excess-carrier increment = "+N(OpticalInputWork)+" / "+N(OpticalExportWork)+" / "+N(CarrierIncrement)+" J; these are not electrical source EMF work or electrostatic field storage.");
            text.AppendLine("Reversible chemical increment = "+N(ChemicalIncrement)+" J; distinct from electrical source EMF work and polarization/terminal fields.");
            text.AppendLine("Explicit mechanical kinetic/spring increment = "+N(MechanicalIncrement)+" J; distinct from electrostatic field storage.");
            text.AppendLine("Explicit signed mechanical load/damping export = "+N(MechanicalExportWork)+" J; not electrical source work or internal thermal heating.");
            text.AppendLine("Junction increment = "+N(ThermalIncrement)+" J; primitive heat + signed ambient export = "+N(HeatOrAmbientExport)+" J");
            text.AppendLine("Backward-Euler defects = "+N(MethodDefect)+" J; maximum component closure = "+N(MaximumComponentClosure)+" J; whole-stage closure = "+N(CombinedClosure)+" J");
            text.AppendLine("EMF work includes every actual finite driver, not just selected report sources. Pin-C/inductor/transformer method defects remain numerical, never physical heaters. Transformer copper/core-shunt losses have no solved temperature in the existing model. Control memory is not an invented energy reservoir.");
            foreach(var group in Entries.GroupBy(p=>p.Component,StringComparer.Ordinal))
                text.AppendLine(group.Key+": terminal="+N(group.Sum(p=>p.TerminalWork))+" J; physical field="+N(group.Sum(p=>p.FieldIncrement))+" J; thermal="+N(group.Sum(p=>p.ThermalIncrement))+" J; heat/ambient="+N(group.Sum(p=>p.HeatOrAmbientExport))+" J; defect="+N(group.Sum(p=>p.MethodDefect))+" J");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,family,start_s,end_s,terminal_J,source_emf_J,field_increment_J,thermal_increment_J,heat_ambient_J,method_defect_J,absorbed_optical_J,radiative_export_J,carrier_increment_J,chemical_increment_J,mechanical_export_J,mechanical_increment_J,closure_J\n");
            foreach(var p in Entries)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),InstrumentationComplexSystem.Quote(p.Family),N(p.Start),N(p.End),N(p.TerminalWork),N(p.SourceEmfWork),N(p.FieldIncrement),N(p.ThermalIncrement),N(p.HeatOrAmbientExport),N(p.MethodDefect),N(p.OpticalInputWork),N(p.OpticalExportWork),N(p.CarrierIncrement),N(p.ChemicalIncrement),N(p.MechanicalExportWork),N(p.MechanicalIncrement),N(p.Closure)));
            return text.ToString();
        }
    }
}
