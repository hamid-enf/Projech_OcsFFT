using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageStoredQuantity
    {
        public string Component { get; }
        public string Reservoir { get; }
        public double Joules { get; }
        public bool IsThermalReferenceOffset { get; }
        public string Convention { get; }
        internal PowerStageStoredQuantity(string component,string reservoir,double joules,bool thermal,string convention)
        {
            if(!double.IsFinite(joules)) throw new ArgumentException("Finite actual reservoir value required.");
            if(!thermal&&joules< -1e-16) throw new ArgumentException("Retained passive field energy cannot be negative.");
            Component=component;
            Reservoir=reservoir;
            Joules=joules;
            IsThermalReferenceOffset=thermal;
            Convention=convention;
        }
    }
    public sealed class PowerStageReservoirSnapshot
    {
        public double Seconds { get; }
        public bool IsInitialization { get; }
        public IReadOnlyList<PowerStageStoredQuantity> Reservoirs { get; }
        public double TotalFieldEnergy { get; }
        public double SignedThermalReferenceOffset { get; }
        public PowerStageReservoirSnapshot(PhysicalAssemblyRun run,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Actual retained endpoint required, including explicit initialization.");
            var sample=run.Samples[index];
            var rows=new List<PowerStageStoredQuantity>();
            foreach(var part in run.Document.Components)
            {
                double V(string p,string n) => sample.NodeVolts[part.Node(p)]-sample.NodeVolts[part.Node(n)];
                void Capacitor(string name,string p,string n,double farads)
                    => rows.Add(new PowerStageStoredQuantity(part.Id,name,.5*farads*Math.Pow(V(p,n),2),false,"Explicit terminal capacitor C*V^2/2, actual selected endpoint potential"));
                if(part.Primitive==AssemblyPrimitive.Capacitor) Capacitor("external-capacitor","P","N",part.Value.Typ);
                if(part.Primitive==AssemblyPrimitive.Inductor)
                {
                    double current=sample.NextMemory.Get(part.Id+".inductor-current");
                    rows.Add(new PowerStageStoredQuantity(part.Id,"external-inductor",.5*part.Value.Typ*current*current,false,"Actual accepted/initial inductor memory L*I^2/2; series resistance is not a reservoir"));
                }
                if(part.Analog?.GeneralIc!=null)
                {
                    var model=part.Analog.GeneralIc;
                    foreach(string pin in model.Pins.Where(p=>p!="VDD"&&p!="VSS")) Capacitor("pin-C."+pin,pin,"VSS",model.V("pinCapacitance"));
                    double kelvin=sample.State(run.Layout,part,GeneralIcModel.Junction);
                    rows.Add(new PowerStageStoredQuantity(part.Id,"junction-reference-offset",model.V("thermalCapacity")*(kelvin-model.V("referenceKelvin")),true,"Signed Cth*(T-Treference), NOT absolute thermodynamic energy or a positive available-energy reservoir"));
                }
                if(part.Analog?.Transformer!=null)
                {
                    var model=part.Analog.Transformer;
                    double magnetic=0;
                    for(int i=0;i<model.WindingCount;i++)
                        for(int j=0;j<model.WindingCount;j++)
                            magnetic+=.5*sample.State(run.Layout,part,"winding-"+i)*AssemblyAnalogStamp.Inductance(model,i,j)*sample.State(run.Layout,part,"winding-"+j);
                    rows.Add(new PowerStageStoredQuantity(part.Id,"mutual-magnetic-field",magnetic,false,"Full coupled I^T*L*I/2 including retained mutual signs; not a sum of uncoupled winding energies"));
                    for(int winding=0;winding<model.WindingCount;winding++)
                    {
                        string dot="W"+(winding+1)+"D",end="W"+(winding+1)+"E";
                        Capacitor("winding-C."+winding,dot,end,model.Value(TransformerConstruction.Key(winding,"selfCapacitance")));
                        if(winding>0) Capacitor("interwinding-C.0-"+winding,"W1D",dot,model.Value("interwindingCapacitance"));
                    }
                }
                if(!part.Primitive.HasValue&&part.Analog?.GeneralIc==null&&part.Analog?.Transformer==null)
                    throw new ArgumentException("No explicit complete reservoir adapter for "+part.Id+"; missing fields are not fabricated as zero.");
            }
            Seconds=sample.Seconds;
            IsInitialization=!sample.HasIntervalReceipt;
            Reservoirs=rows.AsReadOnly();
            TotalFieldEnergy=rows.Where(p=>!p.IsThermalReferenceOffset).Sum(p=>p.Joules);
            SignedThermalReferenceOffset=rows.Where(p=>p.IsThermalReferenceOffset).Sum(p=>p.Joules);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual retained field / thermal-reference reservoirs\n");
            text.AppendLine("Endpoint = "+N(Seconds)+" s; explicit initialization = "+IsInitialization+"; total represented field energy = "+N(TotalFieldEnergy)+" J");
            text.AppendLine("Signed thermal reference offset = "+N(SignedThermalReferenceOffset)+" J (kept separate from positive field energy)");
            foreach(var p in Reservoirs) text.AppendLine(p.Component+" / "+p.Reservoir+" = "+N(p.Joules)+" J | "+p.Convention);
            text.AppendLine("Initialization contains explicit assumed potentials/currents/temperatures, not a solved DC equilibrium. It has no current/work receipt. These retained reservoirs can release energy later, so a finite-window load/source work ratio must not be relabelled as steady-state efficiency. Logical control/register memory is not assigned invented capacitor energy.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,is_initialization,component,reservoir,joules,is_thermal_reference_offset,convention\n");
            foreach(var p in Reservoirs)
                text.AppendLine(string.Join(",",N(Seconds),IsInitialization?"true":"false",InstrumentationComplexSystem.Quote(p.Component),InstrumentationComplexSystem.Quote(p.Reservoir),N(p.Joules),p.IsThermalReferenceOffset?"true":"false",InstrumentationComplexSystem.Quote(p.Convention)));
            return text.ToString();
        }
    }
}
