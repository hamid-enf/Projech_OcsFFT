using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageLinearUnknown
    {
        public string Name { get; }
        public string Unit { get; }
        public string ResidualUnit { get; }
        public Complex Value { get; }
        public Complex Residual { get; }
        internal PowerStageLinearUnknown(string name,string unit,string residualUnit,Complex value,Complex residual)
        {
            Name=name;
            Unit=unit;
            ResidualUnit=residualUnit;
            Value=value;
            Residual=residual;
        }
    }
    public sealed class PowerStageFrozenResponse
    {
        public double Seconds { get; }
        public double Hertz { get; }
        public bool ThermalFeedback { get; }
        public IReadOnlyList<PowerStageLinearUnknown> Unknowns { get; }
        public IReadOnlyDictionary<string,Complex> NodeVolts { get; }
        public IReadOnlyDictionary<string,Complex> SourceIntoDeviceAmps { get; }
        public IReadOnlyDictionary<string,Complex> JunctionKelvin { get; }
        public double MaximumKclResidual { get; }
        public double MaximumThermalResidual { get; }
        public double MaximumWindingResidual { get; }
        public PowerStageFrozenResponse(PhysicalAssemblyRun run,int index,double hertz,
            IReadOnlyDictionary<string,Complex> sourcePhasors,IReadOnlyDictionary<string,Complex> ambientPhasors,bool thermalFeedback)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted stage endpoint required.");
            if(!double.IsFinite(hertz)||hertz<0||hertz>1e8) throw new ArgumentException("Explicit finite bounded local frequency required.");
            var parts=run.Document.Components;
            var drivers=parts.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).ToArray();
            var devices=parts.Where(p=>p.Analog?.GeneralIc!=null||p.Analog?.ChargePump!=null).ToArray();
            var transformers=parts.Where(p=>p.Analog?.Transformer!=null).ToArray();
            void Finite(Complex value)
            {
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new ArgumentException("Finite explicit local phasors required.");
            }
            if(sourcePhasors==null||sourcePhasors.Count!=drivers.Length||drivers.Any(p=>!sourcePhasors.ContainsKey(p.Id)))
                throw new ArgumentException("Every actual finite driver needs its own explicit local EMF phasor, including zero.");
            if(ambientPhasors==null||ambientPhasors.Count!=devices.Length||devices.Any(p=>!ambientPhasors.ContainsKey(p.Id)))
                throw new ArgumentException("Every actual IC needs its own explicit local ambient phasor, including zero.");
            foreach(var value in sourcePhasors.Values.Concat(ambientPhasors.Values)) Finite(value);
            var names=new List<string>();
            var units=new List<string>();
            var residualUnits=new List<string>();
            int AddUnknown(string name,string unit,string residualUnit)
            {
                int position=names.Count;
                names.Add(name);
                units.Add(unit);
                residualUnits.Add(residualUnit);
                return position;
            }
            var nodeIndex=run.Document.Nodes.Where(n=>n.Id!="0").ToDictionary(n=>n.Id,n=>AddUnknown("node."+n.Id,"V","A"),StringComparer.Ordinal);
            var thermalIndex=devices.ToDictionary(p=>p.Id,p=>AddUnknown("junction."+p.Id,"K","W"),StringComparer.Ordinal);
            var windingIndex=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var part in transformers)
                for(int winding=0;winding<part.Analog.Transformer.WindingCount;winding++)
                    windingIndex.Add(part.Id+"."+winding,AddUnknown("winding."+part.Id+"."+winding,"A","V"));
            int count=names.Count;
            if(count<1||count>32) throw new ArgumentException("This explicit local stage response supports at most 32 electrical/thermal/winding unknowns; no reduced or hidden grounding approximation is inserted.");
            var matrix=new Complex[count,count];
            var rhs=new Complex[count];
            Complex s=new Complex(0,2*Math.PI*hertz);
            int Node(string id) => id=="0"?-1:nodeIndex[id];
            void Entry(int row,int col,Complex value)
            {
                if(row>=0&&col>=0) matrix[row,col]+=value;
            }
            void Right(int row,Complex value)
            {
                if(row>=0) rhs[row]+=value;
            }
            void Pair(string positive,string negative,Complex admittance)
            {
                int p=Node(positive),n=Node(negative);
                Entry(p,p,admittance);
                Entry(n,n,admittance);
                Entry(p,n,-admittance);
                Entry(n,p,-admittance);
            }
            var sample=run.Samples[index];
            foreach(var part in parts)
            {
                if(part.Primitive.HasValue)
                {
                    string p=part.Node("P"),n=part.Node("N");
                    switch(part.Primitive.Value)
                    {
                        case AssemblyPrimitive.Resistor:
                            Pair(p,n,1/part.Value.Typ);
                            break;
                        case AssemblyPrimitive.Capacitor:
                            Pair(p,n,s*part.Value.Typ);
                            break;
                        case AssemblyPrimitive.Inductor:
                            Pair(p,n,1/(part.SeriesOhms+s*part.Value.Typ));
                            break;
                        case AssemblyPrimitive.VoltageDriver:
                            Pair(p,n,1/part.SeriesOhms);
                            Right(Node(p),sourcePhasors[part.Id]/part.SeriesOhms);
                            Right(Node(n),-sourcePhasors[part.Id]/part.SeriesOhms);
                            break;
                        default:
                            throw new ArgumentException("Unsupported explicit primitive frequency law.");
                    }
                    continue;
                }
                if(part.Analog?.ChargePump!=null)
                {
                    var model=part.Analog.ChargePump;
                    var point=new ChargePumpInterval(run,part.Id,index);
                    int t=thermalIndex[part.Id];
                    Entry(t,t,s*model.V("thermalCapacity")+model.V("ambientConductance"));
                    Right(t,model.V("ambientConductance")*ambientPhasors[part.Id]);
                    void Branch(string from,string to,double ohms,double dIdT)
                    {
                        string p=part.Node(from),n=part.Node(to);
                        double volts=sample.NodeVolts[p]-sample.NodeVolts[n],g=1/ohms;
                        Pair(p,n,g);
                        if(thermalFeedback)
                        {
                            Entry(Node(p),t,dIdT);
                            Entry(Node(n),t,-dIdT);
                            Entry(t,t,-volts*dIdT);
                        }
                        Entry(t,Node(p),-2*volts*g);
                        Entry(t,Node(n),2*volts*g);
                    }
                    foreach(var path in point.Paths)
                    {
                        double dRdT=path.Active?model.V("onOhms")*model.V("switchAlpha"):0;
                        Branch(path.From,path.To,path.Ohms,-path.Volts*dRdT/(path.Ohms*path.Ohms));
                    }
                    Branch("EN","VSS",model.V("enableOhms"),0);
                    Branch("OUT","VSS",model.V("outputBleedOhms"),0);
                    Branch("VDD","VSS",model.V("offSupplyOhms"),0);
                    bool enabled=ChargePumpHybrid.Enabled(run.Samples[index-1].NextMemory,part.Id)&&!ChargePumpHybrid.Shutdown(run.Samples[index-1].NextMemory,part.Id);
                    double bias=enabled?model.V("idleAmps"):0;
                    Entry(t,Node(part.Node("VDD")),-bias);
                    Entry(t,Node(part.Node("VSS")),bias);
                    foreach(string pin in ChargePumpModel.Pins.Where(p=>p!="VDD"&&p!="VSS"))
                        Pair(part.Node(pin),part.Node("VSS"),s*model.V("pinFarads"));
                    continue;
                }
                if(part.Analog?.GeneralIc!=null)
                {
                    var model=part.Analog.GeneralIc;
                    var point=new GeneralIcInterval(run,part.Id,index);
                    int t=thermalIndex[part.Id];
                    Entry(t,t,s*model.V("thermalCapacity")+model.V("ambientConductance"));
                    Right(t,model.V("ambientConductance")*ambientPhasors[part.Id]);
                    foreach(var branch in point.Branches)
                    {
                        double g=1/branch.Ohms,dIdT=0;
                        bool custom=PowerTransferBranches.LocalDerivatives(model,point,branch,out double powerG,out double powerT);
                        if(custom)
                        {
                            g=powerG;
                            dIdT=powerT;
                        }
                        else if(model.IsAnalog&&point.IntervalEnabled)
                        {
                            bool active=model.Function==GeneralIcFunction.BilateralSwitch
                                ?(point.DrivenWord&1)!=0&&branch.Name=="channel.A-B"
                                :(point.DrivenWord&4)!=0&&branch.Name=="channel.COM-X"+(point.DrivenWord&3);
                            if(active)
                            {
                                double factor=1+model.V("switchAlpha")*(point.Kelvin-model.V("referenceKelvin"));
                                dIdT=-branch.Amps*model.V("switchAlpha")/factor;
                            }
                        }
                        string p=part.Node(branch.From),n=part.Node(branch.To);
                        Pair(p,n,g);
                        if(thermalFeedback)
                        {
                            Entry(Node(p),t,dIdT);
                            Entry(Node(n),t,-dIdT);
                        }
                        double heatSlope=branch.Amps+branch.Voltage*g;
                        Entry(t,Node(p),-heatSlope);
                        Entry(t,Node(n),heatSlope);
                        if(thermalFeedback) Entry(t,t,-branch.Voltage*dIdT);
                    }
                    Entry(t,Node(part.Node("VDD")),-point.IdleAmps);
                    Entry(t,Node(part.Node("VSS")),point.IdleAmps);
                    foreach(string pin in model.Pins.Where(p=>p!="VDD"&&p!="VSS"))
                        Pair(part.Node(pin),part.Node("VSS"),s*model.V("pinCapacitance"));
                    continue;
                }
                if(part.Analog?.Transformer!=null)
                {
                    var model=part.Analog.Transformer;
                    for(int row=0;row<model.WindingCount;row++)
                    {
                        int current=windingIndex[part.Id+"."+row];
                        string p=part.Node("W"+(row+1)+"D"),n=part.Node("W"+(row+1)+"E");
                        Entry(Node(p),current,1);
                        Entry(Node(n),current,-1);
                        Entry(current,Node(p),1);
                        Entry(current,Node(n),-1);
                        for(int col=0;col<model.WindingCount;col++)
                        {
                            Complex impedance=s*AssemblyAnalogStamp.Inductance(model,row,col);
                            if(row==col) impedance+=model.Resistance(row).Typ;
                            Entry(current,windingIndex[part.Id+"."+col],-impedance);
                        }
                        Pair(p,n,s*model.Value(TransformerConstruction.Key(row,"selfCapacitance")));
                        if(row>0) Pair(part.Node("W1D"),p,s*model.Value("interwindingCapacitance"));
                    }
                    Pair(part.Node("W1D"),part.Node("W1E"),1/model.Value("coreLossResistance"));
                    continue;
                }
                throw new ArgumentException("No actual frozen-frequency adapter for "+part.Id+"; unrelated laws are never replaced by a guessed resistor.");
            }
            var solution=InstrumentationComplexSystem.Solve(matrix,rhs);
            var unknowns=new List<PowerStageLinearUnknown>();
            for(int row=0;row<count;row++)
            {
                Complex residual=-rhs[row];
                for(int column=0;column<count;column++) residual+=matrix[row,column]*solution[column];
                unknowns.Add(new PowerStageLinearUnknown(names[row],units[row],residualUnits[row],solution[row],residual));
            }
            var nodeVolts=nodeIndex.ToDictionary(p=>p.Key,p=>solution[p.Value],StringComparer.Ordinal);
            nodeVolts.Add("0",Complex.Zero);
            var sourceCurrent=drivers.ToDictionary(p=>p.Id,p=>(nodeVolts[p.Node("P")]-nodeVolts[p.Node("N")]-sourcePhasors[p.Id])/p.SeriesOhms,StringComparer.Ordinal);
            Seconds=sample.Seconds;
            Hertz=hertz;
            ThermalFeedback=thermalFeedback;
            Unknowns=unknowns.AsReadOnly();
            NodeVolts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(nodeVolts);
            SourceIntoDeviceAmps=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(sourceCurrent);
            JunctionKelvin=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(thermalIndex.ToDictionary(p=>p.Key,p=>solution[p.Value],StringComparer.Ordinal));
            MaximumKclResidual=unknowns.Where(p=>p.ResidualUnit=="A").Select(p=>p.Residual.Magnitude).DefaultIfEmpty(0).Max();
            MaximumThermalResidual=unknowns.Where(p=>p.ResidualUnit=="W").Select(p=>p.Residual.Magnitude).DefaultIfEmpty(0).Max();
            MaximumWindingResidual=unknowns.Where(p=>p.ResidualUnit=="V").Select(p=>p.Residual.Magnitude).DefaultIfEmpty(0).Max();
        }
        public Complex Output(string positive,string negative)
        {
            if(!NodeVolts.ContainsKey(positive)||!NodeVolts.ContainsKey(negative)) throw new ArgumentException("Actual retained local output nodes required.");
            return NodeVolts[positive]-NodeVolts[negative];
        }
        public string Describe()
        {
            var text=new StringBuilder("Separate LOCAL whole-stage frozen-switch response\n");
            text.AppendLine("Actual endpoint = "+Seconds.ToString("G17",CultureInfo.InvariantCulture)+" s; frequency = "+Hertz.ToString("G17",CultureInfo.InvariantCulture)+" Hz; thermal feedback = "+ThermalFeedback);
            foreach(var p in Unknowns)
                text.AppendLine(p.Name+" = "+InstrumentationComplexSystem.Format(p.Value)+" "+p.Unit+"; residual = "+InstrumentationComplexSystem.Format(p.Residual)+" "+p.ResidualUnit);
            text.AppendLine("All actual wiring, finite driver impedances, resistor/DCR paths, L/C, mutual winding matrix, actual differential rectifier slope and declared junction dynamics remain explicit. Accepted switch/control/protocol state and schedules are FROZEN. This is not PWM averaged loop response, duty-to-output transfer, sideband spectrum, converter stability, isolation certification or manufacturer PSRR/bandwidth.");
            text.AppendLine("Setting thermal feedback false removes temperature-to-electrical/heat feedback but still reports heating driven by electrical perturbations. No new ground, hidden load, supply clamp or ideal output source is inserted. Inputs are infinitesimal peak phasors; no large-signal support is implied.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,hertz,thermal_feedback,unknown,unit,real,imaginary,residual_unit,residual_real,residual_imaginary\n");
            foreach(var p in Unknowns)
                text.AppendLine(string.Join(",",N(Seconds),N(Hertz),ThermalFeedback?"true":"false",InstrumentationComplexSystem.Quote(p.Name),p.Unit,N(p.Value.Real),N(p.Value.Imaginary),p.ResidualUnit,N(p.Residual.Real),N(p.Residual.Imaginary)));
            return text.ToString();
        }
    }
}
