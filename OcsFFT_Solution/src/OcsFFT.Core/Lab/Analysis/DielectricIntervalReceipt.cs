using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DielectricIntervalReceipt
    {
        public string Component { get; }
        public string Path { get; }
        public string PositivePin { get; }
        public string NegativePin { get; }
        public double Start { get; }
        public double End { get; }
        public double Seconds => End-Start;
        public double Voltage { get; }
        public double Polarization { get; }
        public double Temperature { get; }
        public double Ambient { get; }
        public double TotalAmps { get; }
        public double FastAmps { get; }
        public double RelaxationAmps { get; }
        public double? RetainedLeakageAmps { get; }
        public double TerminalWork { get; }
        public double StoredBefore { get; }
        public double StoredAfter { get; }
        public double FieldIncrement => StoredAfter-StoredBefore;
        public double MethodDefect { get; }
        public double RelaxationHeat { get; }
        public double LeakageHeat { get; }
        public double HeatGenerated => RelaxationHeat+LeakageHeat;
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double ElectricalClosure => TerminalWork-FieldIncrement-MethodDefect-HeatGenerated;
        public double ThermalClosure => HeatGenerated-ThermalIncrement-AmbientWork;
        public double CombinedClosure => TerminalWork-FieldIncrement-MethodDefect-ThermalIncrement-AmbientWork;
        public double PolarizationResidual { get; }
        public double ThermalResidual { get; }
        public double RepresentativeField { get; }
        public double RelaxationOhms { get; }
        public double? RetainedLeakageOhms { get; }
        public DielectricIntervalReceipt(PhysicalAssemblyRun run,string componentId,string pathId,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted dielectric interval required; initial conditions have no invented currents or work.");
            var component=run.Document.Components.Single(c=>c.Id==componentId);
            var path=component.Coupled?.Dielectrics?.Paths.SingleOrDefault(p=>p.Id==pathId)??throw new ArgumentException("Existing actual retained dielectric path required.");
            var previous=run.Samples[index-1];
            var sample=run.Samples[index];
            if(!sample.HasIntervalReceipt||sample.Seconds<=previous.Seconds) throw new ArgumentException("Strictly increasing actual dielectric accepted endpoints required.");
            Component=componentId;
            Path=pathId;
            PositivePin=path.PositivePin;
            NegativePin=path.NegativePin;
            Start=previous.Seconds;
            End=sample.Seconds;
            double O(string key,string unit)
            {
                if(!sample.Observations.TryGetValue(componentId+".dielectric."+pathId+"."+key,out var value)||value.Unit!=unit) throw new ArgumentException("Missing actual dimensioned dielectric observation: "+key);
                return value.Value;
            }
            Voltage=sample.NodeVolts[component.Node(path.PositivePin)]-sample.NodeVolts[component.Node(path.NegativePin)];
            Polarization=sample.State(run.Layout,component,path.PolarizationKey);
            Temperature=sample.State(run.Layout,component,path.TemperatureKey);
            Ambient=component.Environment.At(Start+Seconds*.5);
            double previousVolts=previous.NodeVolts[component.Node(path.PositivePin)]-previous.NodeVolts[component.Node(path.NegativePin)];
            double oldPolarization=previous.State(run.Layout,component,path.PolarizationKey);
            double oldKelvin=previous.State(run.Layout,component,path.TemperatureKey);
            RelaxationOhms=path.RelaxationOhms(Temperature);
            RetainedLeakageOhms=path.LeakageOhms(Temperature);
            FastAmps=path.Value("fastCapacitance")*(Voltage-previousVolts)/Seconds;
            RelaxationAmps=(Voltage-Polarization)/RelaxationOhms;
            RetainedLeakageAmps=RetainedLeakageOhms.HasValue?Voltage/RetainedLeakageOhms.Value:null;
            TotalAmps=FastAmps+RelaxationAmps+(RetainedLeakageAmps??0);
            double fast=path.Value("fastCapacitance"),slow=path.Value("relaxationCapacitance");
            StoredBefore=.5*(fast*previousVolts*previousVolts+slow*oldPolarization*oldPolarization);
            StoredAfter=.5*(fast*Voltage*Voltage+slow*Polarization*Polarization);
            MethodDefect=.5*(fast*(Voltage-previousVolts)*(Voltage-previousVolts)+slow*(Polarization-oldPolarization)*(Polarization-oldPolarization));
            TerminalWork=Voltage*TotalAmps*Seconds;
            RelaxationHeat=Seconds*RelaxationAmps*RelaxationAmps*RelaxationOhms;
            LeakageHeat=Seconds*Voltage*(RetainedLeakageAmps??0);
            ThermalIncrement=path.Value("thermalCapacity")*(Temperature-oldKelvin);
            AmbientWork=Seconds*path.Value("ambientConductance")*(Temperature-Ambient);
            PolarizationResidual=slow*(Polarization-oldPolarization)/Seconds-RelaxationAmps;
            ThermalResidual=ThermalIncrement/Seconds-(HeatGenerated-AmbientWork)/Seconds;
            RepresentativeField=Voltage/path.Geometry.Separation;
            void Agree(double actual,string key,string unit,double floor)
            {
                double observed=O(key,unit);
                if(Math.Abs(actual-observed)>floor+1e-10*Math.Max(Math.Abs(actual),Math.Abs(observed))) throw new ArgumentException("Accepted dielectric reconstruction differs from its original stamped evidence: "+key);
            }
            Agree(TotalAmps,"terminal-current","A",1e-15);
            Agree(TerminalWork,"terminal-work","J",1e-20);
            Agree(StoredAfter,"stored-after","J",1e-20);
            Agree(.5*fast*(Voltage-previousVolts)*(Voltage-previousVolts),"fast-defect","J",1e-20);
            Agree(.5*slow*(Polarization-oldPolarization)*(Polarization-oldPolarization),"polarization-defect","J",1e-20);
            Agree(ElectricalClosure,"electrical-closure","J",1e-20);
            Agree(ThermalClosure,"thermal-closure","J",1e-20);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual dielectric path interval / "+Component+" / "+Path+"\n");
            text.AppendLine(PositivePin+" → "+NegativePin+"; accepted ("+N(Start)+", "+N(End)+"] s");
            text.AppendLine("Actual terminal V = "+N(Voltage)+" V; independent polarization U = "+N(Polarization)+" V");
            text.AppendLine("Actual T = "+N(Temperature)+" K; actual interval-midpoint ambient boundary = "+N(Ambient)+" K");
            text.AppendLine("Total added path current = "+N(TotalAmps)+" A; fast displacement = "+N(FastAmps)+" A; relaxation = "+N(RelaxationAmps)+" A");
            text.AppendLine("Conductive leakage = "+(RetainedLeakageAmps.HasValue?N(RetainedLeakageAmps.Value)+" A":"UNKNOWN / not retained; omitted from model, NOT certified zero"));
            text.AppendLine("Actual relaxation R(T) = "+N(RelaxationOhms)+" ohm; retained leakage R(T) = "+(RetainedLeakageOhms.HasValue?N(RetainedLeakageOhms.Value)+" ohm":"Unknown"));
            text.AppendLine("Terminal work = "+N(TerminalWork)+" J; field before/after = "+N(StoredBefore)+" / "+N(StoredAfter)+" J");
            text.AppendLine("Field increment = "+N(FieldIncrement)+" J; BE method defect = "+N(MethodDefect)+" J");
            text.AppendLine("Relaxation heat = "+N(RelaxationHeat)+" J; retained leakage heat = "+N(LeakageHeat)+" J");
            text.AppendLine("Thermal stored increment = "+N(ThermalIncrement)+" J; signed heat exported to ambient = "+N(AmbientWork)+" J");
            text.AppendLine("Electrical / thermal / combined closures = "+N(ElectricalClosure)+" / "+N(ThermalClosure)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Polarization / thermal residuals = "+N(PolarizationResidual)+" A / "+N(ThermalResidual)+" W");
            text.AppendLine("Representative V / retained plate separation = "+N(RepresentativeField)+" V/m; this is NOT a spatial field solution, breakdown strength, creepage clearance approval or CMTI rating.");
            text.AppendLine("Only this added path's currents/work are shown here; original relay/opto/thyristor/fuse ports remain independently solved. Summing this receipt again into the already complete component terminal power would double-count it.");
            return text.ToString();
        }
    }
}
