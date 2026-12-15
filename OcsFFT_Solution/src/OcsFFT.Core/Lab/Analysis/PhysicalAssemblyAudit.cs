using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PhysicalAssemblyAudit
    {
        public static string Topology(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var adjacent=document.Nodes.ToDictionary(n=>n.Id,n=>new HashSet<string>(StringComparer.Ordinal),StringComparer.Ordinal);
            void Group(AssemblyComponent part,IEnumerable<string> pins)
            {
                var nodes=pins.Select(part.Node).Distinct(StringComparer.Ordinal).ToArray();
                foreach(string a in nodes)
                    foreach(string b in nodes) if(a!=b) adjacent[a].Add(b);
            }
            foreach(var part in document.Components)
            {
                if(part.Analog?.Transformer!=null)
                {
                    var m=part.Analog.Transformer;
                    for(int i=0;i<m.WindingCount;i++)
                    {
                        Group(part,new[] {"W"+(i+1)+"D","W"+(i+1)+"E"});
                        if(i>0&&m.Value("interwindingCapacitance")>0) Group(part,new[] {"W1D","W"+(i+1)+"D"});
                    }
                }
                else if(part.Coupled?.Optocoupler!=null)
                {
                    Group(part,new[] {"A","K"});
                    Group(part,new[] {"C","E"});
                }
                else if(part.Coupled?.Relay!=null)
                {
                    Group(part,new[] {"coil+","coil-"});
                    Group(part,new[] {"COM","NC","NO"});
                }
                else if(part.Instrumented?.Connector!=null)
                    foreach(var path in part.Instrumented.Connector.Paths) Group(part,new[] {path.Id+".A",path.Id+".B"});
                else Group(part,part.PinIds);
                if(part.Coupled?.Dielectrics!=null)
                    foreach(var path in part.Coupled.Dielectrics.Paths) Group(part,new[] {path.PositivePin,path.NegativePin});
            }
            var seen=new HashSet<string>(StringComparer.Ordinal) {"0"};
            var pending=new Queue<string>();
            pending.Enqueue("0");
            while(pending.Count>0)
            {
                string node=pending.Dequeue();
                foreach(string neighbor in adjacent[node]) if(seen.Add(neighbor)) pending.Enqueue(neighbor);
            }
            var floating=document.Nodes.Where(n=>!seen.Contains(n.Id)).Select(n=>n.Id).ToArray();
            var text=new StringBuilder("Physical terminal/node topology review\n");
            text.AppendLine("Coordinates and rendered wire crossings never imply a node join. Open contacts retain declared finite leakage; capacitor branches count as dynamic reference paths, not DC short circuits.");
            text.AppendLine(floating.Length==0?"All nodes have a structural path to explicit reference 0. This is NOT a rank, DC, Newton or isolation certificate.":"Potentially floating nodes: "+string.Join(", ",floating)+". No artificial shunt/reference is added.");
            foreach(var node in document.Nodes)
            {
                var terminals=document.Components.SelectMany(c=>c.PinIds.Where(pin=>c.Node(pin)==node.Id).Select(pin=>c.Id+":"+pin));
                text.AppendLine(node.Id+" initial="+N(node.InitialVolts)+" V | "+string.Join(", ",terminals));
            }
            foreach(var part in document.Components.Where(c=>c.Instrumented?.Amplifier!=null))
            {
                text.AppendLine(part.Id+": high-speed feedback MUST be an actual external branch; controlled input leakage returns through V- and its declared signal reference is measured from the rail midpoint, not hidden world ground.");
                if(part.Instrumented.Family==InstrumentedFamily.InstrumentationAmplifier)
                    text.AppendLine("  RG1/RG2 are ideal driven sense/gain ports. Actual external RG network currents set gain; the standalone gainResistor fixture coefficient is not inserted as a hidden branch. This is a network macro, not a three-op-amp transistor-level power model.");
            }
            text.AppendLine("Grounding both sides of an optocoupler explicitly connects those grounds. Its original core adds no barrier conductance. Only independently retained dielectric paths add displacement/relaxation and optional explicit conductive leakage. Their structural dynamic reference is not a DC short or isolation certificate; no unrequested reference shunt is inserted.");
            foreach(var part in document.Components.Where(p=>p.Coupled?.Dielectrics!=null))
                foreach(var path in part.Coupled.Dielectrics.Paths)
                    text.AppendLine(part.Id+" / dielectric "+path.Id+": actual "+path.PositivePin+" -> "+path.NegativePin+"; independent polarization + thermal states; conductive leakage "+(path.HasRetainedConductiveLeakage?"explicitly retained":"UNKNOWN / not modeled, not verified absent"));
            text.AppendLine("Fuse projects conservatively exclude all inductive components until an inductive-clearing law exists, including isolated combinations not proved safe by this adapter.");
            return text.ToString();
        }
        public static string Inspect(PhysicalAssemblyRun run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var receipts=new Dictionary<string,(string Unit,double Residual,double Time)>(StringComparer.Ordinal);
            void Observe(string key,string unit,double value,double time)
            {
                if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite reconstructed assembly receipt.");
                if(!receipts.TryGetValue(key,out var prior)||Math.Abs(value)>prior.Residual) receipts[key]=(unit,Math.Abs(value),time);
            }
            for(int index=1;index<run.Samples.Count;index++)
            {
                var a=run.Samples[index-1];
                var b=run.Samples[index];
                double dt=b.Seconds-a.Seconds,totalPower=0;
                foreach(var node in run.Document.Nodes)
                {
                    double kcl=0;
                    foreach(var part in run.Document.Components)
                        foreach(string pin in part.PinIds.Where(pin=>part.Node(pin)==node.Id)) kcl+=b.TerminalCurrents[part.Id+":"+pin];
                    Observe("KCL at actual node "+node.Id,"A",kcl,b.Seconds);
                }
                foreach(var part in run.Document.Components)
                {
                    double sum=0,power=0;
                    foreach(string pin in part.PinIds)
                    {
                        double current=b.TerminalCurrents[part.Id+":"+pin];
                        sum+=current;
                        power+=b.NodeVolts[part.Node(pin)]*current;
                    }
                    totalPower+=power;
                    Observe(part.Id+" terminal-current sum","A",sum,b.Seconds);
                    Observe(part.Id+" recorded versus reconstructed terminal power","W",power-b.Observation(part.Id,"terminal-power"),b.Seconds);
                    if(part.Primitive.HasValue)
                    {
                        double v=b.NodeVolts[part.Node("P")]-b.NodeVolts[part.Node("N")];
                        double oldV=a.NodeVolts[part.Node("P")]-a.NodeVolts[part.Node("N")];
                        double i=b.TerminalCurrents[part.Id+":P"],value=part.Value.Typ;
                        if(part.Primitive==AssemblyPrimitive.Resistor) Observe(part.Id+" actual Ohm law","V",v-i*value,b.Seconds);
                        if(part.Primitive==AssemblyPrimitive.Capacitor)
                        {
                            double delta=.5*value*(v*v-oldV*oldV),defect=.5*value*Math.Pow(v-oldV,2);
                            Observe(part.Id+" actual capacitor derivative","A",i-value*(v-oldV)/dt,b.Seconds);
                            Observe(part.Id+" actual capacitor BE work identity","J",dt*power-delta-defect,b.Seconds);
                        }
                        if(part.Primitive==AssemblyPrimitive.Inductor)
                        {
                            double oldI=a.HasIntervalReceipt?a.TerminalCurrents[part.Id+":P"]:0;
                            double delta=.5*value*(i*i-oldI*oldI),defect=.5*value*Math.Pow(i-oldI,2);
                            Observe(part.Id+" actual inductor derivative","V",v-part.SeriesOhms*i-value*(i-oldI)/dt,b.Seconds);
                            Observe(part.Id+" actual inductor BE work identity","J",dt*(power-part.SeriesOhms*i*i)-delta-defect,b.Seconds);
                        }
                        if(part.Primitive==AssemblyPrimitive.VoltageDriver)
                        {
                            double emf=part.Drive.At(a.Seconds+dt*.5);
                            Observe(part.Id+" actual driver source/series-R law","V",v-emf-part.SeriesOhms*i,b.Seconds);
                        }
                    }
                    if(part.Analog?.TrackHold!=null)
                    {
                        var hold=new TrackHoldInterval(run,part.Id,index);
                        Observe(part.Id+" hold internal gate KCL","A",hold.Reconstructed.GateResidual,b.Seconds);
                        Observe(part.Id+" hold dielectric KCL","A",hold.Reconstructed.AbsorptionResidual,b.Seconds);
                        Observe(part.Id+" hold pin reconstruction","A",hold.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" hold electrical work","J",hold.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" hold thermal work","J",hold.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" hold combined work","J",hold.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.Electrostatic!=null)
                    {
                        var receipt=new ElectrostaticInterval(run,part.Id,index);
                        Observe(part.Id+" electrostatic terminal reconstruction","A",receipt.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" electrostatic kinematic equation","m",receipt.Reconstructed.KinematicResidual,b.Seconds);
                        Observe(part.Id+" electrostatic force equation","N",receipt.Reconstructed.MechanicalResidual,b.Seconds);
                        Observe(part.Id+" dielectric relaxation equation","C",receipt.Reconstructed.AbsorptionResidual,b.Seconds);
                        Observe(part.Id+" ceramic thermal equation","J",receipt.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" reciprocal field/mechanical/thermal work","J",receipt.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.Piezoelectric!=null)
                    {
                        var receipt=new PiezoelectricInterval(run,part.Id,index);
                        Observe(part.Id+" piezo terminal reconstruction","A",receipt.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" piezo kinematic equation","m",receipt.Reconstructed.KinematicResidual,b.Seconds);
                        Observe(part.Id+" piezo force equation","N",receipt.Reconstructed.MechanicalResidual,b.Seconds);
                        Observe(part.Id+" dielectric relaxation equation","C",receipt.Reconstructed.AbsorptionResidual,b.Seconds);
                        Observe(part.Id+" ceramic thermal equation","J",receipt.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" reciprocal field/mechanical/thermal work","J",receipt.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.ElectrochemicalCell!=null)
                    {
                        var receipt=new ElectrochemicalCellInterval(run,part.Id,index);
                        Observe(part.Id+" cell terminal reconstruction","A",receipt.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" remaining-charge equation","C",receipt.Reconstructed.ChargeResidual,b.Seconds);
                        Observe(part.Id+" fast polarization equation","C",receipt.Reconstructed.FastResidual,b.Seconds);
                        Observe(part.Id+" slow polarization equation","C",receipt.Reconstructed.SlowResidual,b.Seconds);
                        Observe(part.Id+" internal cell thermal equation","J",receipt.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" chemical/electrical/thermal work","J",receipt.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.Photovoltaic!=null)
                    {
                        var receipt=new PhotovoltaicInterval(run,part.Id,index);
                        Observe(part.Id+" illuminated junction pin reconstruction","A",receipt.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" illuminated junction charge equation","A",receipt.Reconstructed.JunctionResidual,b.Seconds);
                        Observe(part.Id+" excess-carrier balance","C",receipt.Reconstructed.CarrierResidual,b.Seconds);
                        Observe(part.Id+" illuminated die thermal equation","J",receipt.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" optical-electrical-thermal work","J",receipt.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.ShuntReference!=null)
                    {
                        var receipt=new ShuntReferenceInterval(run,part.Id,index);
                        Observe(part.Id+" shunt reference pin reconstruction","A",receipt.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" shunt junction charge equation","A",receipt.Reconstructed.JunctionResidual,b.Seconds);
                        Observe(part.Id+" shunt thermal equation","J",receipt.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" shunt combined work","J",receipt.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.MovingCoil!=null)
                    {
                        var receipt=new MovingCoilInterval(run,part.Id,index);
                        Observe(part.Id+" moving-coil pin reconstruction","A",receipt.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" voice-coil electrical equation","V",receipt.Reconstructed.ElectricalResidual,b.Seconds);
                        Observe(part.Id+" diaphragm force equation","N",receipt.Reconstructed.MechanicalResidual,b.Seconds);
                        Observe(part.Id+" diaphragm kinematic equation","m",receipt.Reconstructed.KinematicResidual,b.Seconds);
                        Observe(part.Id+" back-cavity pressure-flow equation","m3/s",receipt.Reconstructed.PressureResidual,b.Seconds);
                        Observe(part.Id+" voice-coil thermal equation","J",receipt.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" moving-coil combined work","J",receipt.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.Thermoelectric!=null)
                    {
                        var receipt=new ThermoelectricInterval(run,part.Id,index);
                        Observe(part.Id+" thermoelectric pin reconstruction","A",receipt.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" thermoelectric branch equation","V",receipt.Reconstructed.ElectricalResidual,b.Seconds);
                        Observe(part.Id+" hot-face heat equation","W",receipt.Reconstructed.HotResidual,b.Seconds);
                        Observe(part.Id+" cold-face heat equation","W",receipt.Reconstructed.ColdResidual,b.Seconds);
                        Observe(part.Id+" thermoelectric combined work","J",receipt.CombinedClosure,b.Seconds);
                        Observe(part.Id+" thermoelectric entropy equation","J/K",receipt.Reconstructed.EntropyClosure,b.Seconds);
                    }
                    if(part.Analog?.WeightedDac!=null)
                    {
                        var dac=new WeightedDacInterval(run,part.Id,index);
                        Observe(part.Id+" DAC internal gate KCL","A",dac.MaximumGateResidual,b.Seconds);
                        Observe(part.Id+" DAC pin reconstruction","A",dac.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" DAC electrical work","J",dac.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" DAC thermal work","J",dac.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" DAC combined work","J",dac.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.Multiplexer!=null)
                    {
                        var mux=new MuxInterval(run,part.Id,index);
                        Observe(part.Id+" mux internal gate KCL","A",mux.MaximumGateResidual,b.Seconds);
                        Observe(part.Id+" mux pin reconstruction","A",mux.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" mux electrical work","J",mux.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" mux thermal work","J",mux.Reconstructed.ThermalResidual,b.Seconds);
                        Observe(part.Id+" mux combined work","J",mux.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.OpticalCoupler!=null)
                    {
                        var optical=new OpticalCouplerInterval(run,part.Id,index);
                        Observe(part.Id+" optical pin reconstruction","A",optical.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" optical LED current law","A",optical.CurrentLawResidual,b.Seconds);
                        Observe(part.Id+" optical electrical work","J",optical.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" optical transport work","J",optical.OpticalClosure,b.Seconds);
                        Observe(part.Id+" optical LED thermal work","J",optical.LedThermalClosure,b.Seconds);
                        Observe(part.Id+" optical detector thermal work","J",optical.DetectorThermalClosure,b.Seconds);
                        Observe(part.Id+" optical combined work","J",optical.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.DifferentialLink!=null)
                    {
                        var link=new DifferentialLinkInterval(run,part.Id,index);
                        Observe(part.Id+" link current reconstruction","A",link.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" link weight law","1",link.WeightResidual,b.Seconds);
                        Observe(part.Id+" link electrical work","J",link.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" link thermal work","J",link.ThermalClosure,b.Seconds);
                        Observe(part.Id+" link combined work","J",link.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.ChargePump!=null)
                    {
                        var pump=new ChargePumpInterval(run,part.Id,index);
                        Observe(part.Id+" pump current reconstruction","A",pump.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" pump electrical work","J",pump.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" pump thermal work","J",pump.ThermalClosure,b.Seconds);
                        Observe(part.Id+" pump combined work","J",pump.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.Motor!=null)
                    {
                        var motor=new BrushMotorInterval(run,part.Id,index);
                        Observe(part.Id+" motor pin reconstruction","A",motor.MaximumPinResidual,b.Seconds);
                        Observe(part.Id+" motor electrical work","J",motor.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" motor mechanical work","J",motor.MechanicalClosure,b.Seconds);
                        Observe(part.Id+" motor combined field/shaft/thermal work","J",motor.CombinedClosure,b.Seconds);
                        Observe(part.Id+" motor voltage residual","V",motor.VoltageLawResidual,b.Seconds);
                        Observe(part.Id+" motor shaft torque residual","N*m",motor.TorqueLawResidual,b.Seconds);
                        Observe(part.Id+" motor thermal residual","J",motor.ThermalResidual,b.Seconds);
                    }
                    if(part.Analog?.GeneralIc!=null)
                    {
                        var ic=new GeneralIcInterval(run,part.Id,index);
                        Observe(part.Id+" general IC pin reconstruction","A",ic.MaximumPinReconstructionResidual,b.Seconds);
                        Observe(part.Id+" general IC electrical closure","J",ic.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" general IC combined closure","J",ic.CombinedClosure,b.Seconds);
                    }
                    if(part.Analog?.LinearPass!=null)
                    {
                        var pass=new LinearPassInterval(run,part.Id,index);
                        Observe(part.Id+" signed linear pass electrical reconstruction","J",pass.ElectricalClosure,b.Seconds);
                        Observe(part.Id+" signed linear pass combined work","J",pass.CombinedClosure,b.Seconds);
                    }
                    if(part.Coupled?.RelayContacts!=null)
                    {
                        var relay=new RelayContactInterval(run,part.Id,index);
                        Observe(part.Id+" compliant relay core combined closure","J",relay.Closure,b.Seconds);
                        Observe(part.Id+" compliant relay kinematic residual","m/s",relay.KinematicResidual,b.Seconds);
                        Observe(part.Id+" compliant relay coil thermal residual","W",relay.CoilThermalResidual,b.Seconds);
                        Observe(part.Id+" compliant relay NO thermal residual","W",relay.NoThermalResidual,b.Seconds);
                        Observe(part.Id+" compliant relay NC thermal residual","W",relay.NcThermalResidual,b.Seconds);
                    }
                    if(part.Coupled?.Dielectrics!=null)
                        foreach(var path in part.Coupled.Dielectrics.Paths)
                        {
                            var dielectric=new DielectricIntervalReceipt(run,part.Id,path.Id,index);
                            string prefix=part.Id+" dielectric "+path.Id+" ";
                            Observe(prefix+"electrical work closure","J",dielectric.ElectricalClosure,b.Seconds);
                            Observe(prefix+"thermal work closure","J",dielectric.ThermalClosure,b.Seconds);
                            Observe(prefix+"combined field/thermal closure","J",dielectric.CombinedClosure,b.Seconds);
                            Observe(prefix+"polarization charge-rate residual","A",dielectric.PolarizationResidual,b.Seconds);
                            Observe(prefix+"thermal rate residual","W",dielectric.ThermalResidual,b.Seconds);
                        }
                    if(part.Coupled?.Fuse!=null&&a.NextMemory.Get(part.Id+".opened")!=0&&b.NextMemory.Get(part.Id+".opened")==0) throw new InvalidOperationException("An irreversible assembly fuse reclosed.");
                    foreach(string mode in new[] {"opened","operated","shutdown","engaged","mode"})
                    {
                        double before=a.NextMemory.Get(part.Id+"."+mode),after=b.NextMemory.Get(part.Id+"."+mode);
                        if(before!=after) Observe(part.Id+" endpoint transition "+mode+" "+N(before)+" -> "+N(after),"1",0,b.Seconds);
                    }
                }
                Observe("All-component terminal-power sum (network Tellegen receipt)","W",totalPower,b.Seconds);
            }
            var text=new StringBuilder("Independent graph/terminal/history reconstruction. Small receipts do NOT certify accuracy, convergence, device heat or manufacturer calibration.\n");
            text.AppendLine("Equation | unit | max absolute residual | endpoint s");
            foreach(var receipt in receipts) text.AppendLine(receipt.Key+" | "+receipt.Value.Unit+" | "+N(receipt.Value.Residual)+" | "+N(receipt.Value.Time));
            text.AppendLine("Initial row is excluded. Capacitor/inductor defects are numerical, not physical heat. Endpoint hybrid changes apply to the following interval.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
