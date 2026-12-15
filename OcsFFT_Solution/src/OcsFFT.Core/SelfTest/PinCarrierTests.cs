using System;
using System.Collections.Generic;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class PinCarrierTests
    {
        private static bool Near(double a,double b,double relative=1e-6,double absolute=1e-24)
        {
            return double.IsFinite(a)&&double.IsFinite(b)&&Math.Abs(a-b)<=absolute+relative*Math.Max(Math.Abs(a),Math.Abs(b));
        }
        private static ParameterSpec P(string name,string unit,double value)
        {
            return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"Synthetic PIN carrier fixture; no manufacturer evidence"));
        }
        public static void Run()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId("diode.pin.carrier.educational"));
            SelfTestHost.Check(template!=null&&template.Pins.Count==2&&template.Footprint.AxialLeads,"PIN library uses real two-lead axial geometry");
            if(template==null) return;
            var value=template.NewValue();
            var electrical=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,300,extension:value.Junction);
            var law=new PinCarrierLaw(value.Junction.Pin,electrical);
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>electrical.Current(.5,out _),"PIN cannot fall back to stateless Shockley current");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>law.Accepted(-.1,-1e-20),"PIN accepted negative population is refused");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>law.ValidateSmallSignalBias(0,0),"PIN empty zero-bias cusp has no invented two-sided AC tangent");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>law.Accepted(-20,0),"PIN low-field mobility ceiling refuses high-field reverse extrapolation");
            foreach(double q in new[]{1e-16,1e-13,1e-10,1e-8})
            foreach(double v in new[]{-.5,.2,.8})
            {
                var point=law.Accepted(v,q); double hv=1e-7,hq=q*1e-4;
                var vp=law.Evaluate(v+hv,q); var vm=law.Evaluate(v-hv,q);
                var qp=law.Evaluate(v,q+hq); var qm=law.Evaluate(v,q-hq);
                SelfTestHost.Check(Near((vp.TerminalAmps-vm.TerminalAmps)/(2*hv),point.TerminalVoltageDerivative,1e-5),"PIN analytic terminal voltage Jacobian includes gated bulk plus explicit contact R");
                SelfTestHost.Check(Near((qp.TerminalAmps-qm.TerminalAmps)/(2*hq),point.TerminalChargeDerivative,1e-5),"PIN analytic carrier-to-terminal Jacobian matches independent Q perturbation");
                SelfTestHost.Check(Near((qp.ChargeRate-qm.ChargeRate)/(2*hq),point.RateChargeDerivative,1e-5),"PIN state Jacobian includes recombination derivative");
                SelfTestHost.Check(Near((qp.ElectricalStorageJoules-qm.ElectricalStorageJoules)/(2*hq),point.JunctionPotential,1e-5),"PIN electrical carrier energy derivative equals charge-dependent junction potential");
                double power=v*point.TerminalAmps;
                SelfTestHost.Check(Near(power,point.DissipationWatts+point.JunctionPotential*point.ChargeRate,1e-10),"PIN continuous passivity identity separates contact, bulk, recombination and leakage");
                SelfTestHost.Check(point.DissipationWatts>=0&&point.ElectricalStorageJoules>=0,"PIN electrical dissipation and carrier free-energy storage are nonnegative");
            }
            double cold=law.Accepted(-.5,0).TerminalAmps;
            double populated=law.Accepted(-.5,1e-9).TerminalAmps;
            SelfTestHost.Check(Math.Abs(populated)>Math.Abs(cold)*100,"PIN reverse current depends on independently retained carrier population at the same terminal voltage");
            var curve=PinCarrierCharacteristic.Create(value,.6,300,100,1e7,17);
            SelfTestHost.Check(curve.EquilibriumChargeCoulombs>0&&Math.Abs(curve.DcChargeRateResidualAmps)<1e-12&&curve.Points.Count==17,"PIN imposed-bias equilibrium closes independent carrier continuity and produces coupled response");
            var project=new LabProject(); var owner=new ComponentInstanceId("pin.fixture"); project.Values.Set(owner,value);
            string json=project.ToJson(); var load=LabProject.FromJson(json); PartValue restored=null;
            SelfTestHost.Check(load.Ok&&load.Project.Values.TryGet(owner,out restored)&&restored.Junction.Pin.SameCoefficients(value.Junction.Pin)&&load.Project.ToJson()==json,"PIN all attributed carrier/field coefficients round-trip strictly",load.Detail);
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"tauPIN\":","\"unknownLifetime\":")).Ok,"PIN persistence refuses unknown/missing lifetime coefficient");
            CompileTransientAndAc(template,value,owner,curve);
        }
        private static void CompileTransientAndAc(PartTemplate template,PartValue value,ComponentInstanceId owner,PinCarrierCharacteristic curve)
        {
            var graph=new CircuitGraph(); var a=graph.AddNet(new NetId("pin.a"),false); var g=graph.AddNet(new NetId("pin.g"),true);
            graph.AddComponent(owner,template.Definition,"Dpin"); graph.SetPins(owner,template.Pins); graph.Connect(PinId.Of(owner,"anode"),a.Id); graph.Connect(PinId.Of(owner,"cathode"),g.Id);
            var values=new ValueMap(); values.Set(owner,value);
            var elements=CircuitBuilder.Build(graph,values,out var report);
            SelfTestHost.Check(report.Skipped.Count==0&&report.Diodes.Count==1&&report.Diodes[0].Pin!=null,"PIN builder emits an independently bound terminal/state model");
            var compiled=PassiveNetwork.Compile(graph,elements,values,26.85);
            var pin=report.Diodes[0].Pin;
            SelfTestHost.Check(graph.Net(pin.StateNet)==null&&compiled.Graph.Net(pin.StateNet)!=null,"PIN private numerical state is not inserted into document connectivity");
            var drive=new ComponentInstanceId("pin.source");
            compiled.Elements.Add(new LabElement(drive,ElementKind.VoltageSource,a.Id,g.Id,null,P("V","V",.6)));
            var policy=PinCarrierSamplingPolicy.Create(compiled.Elements,1e-6);
            SelfTestHost.Check(policy.CarrierStateCount==1&&Near(policy.MaximumStepSeconds,value.Junction.Pin.Lifetime.Min/20),"PIN sampling policy derives lifetime ceiling from attributed minimum");
            SelfTestHost.CheckThrows<ArgumentException>(()=>policy.ValidateFixedStep(1e-6),"PIN coarse fixed-step trajectory is refused instead of silently skipping carrier dynamics");
            var clock=BenchClockSelection.Resolve(1e-3,null,null,null,carrier:policy);
            SelfTestHost.Check(clock.RequestedStepSeconds==1e-3&&clock.InternalStepSeconds==policy.MaximumStepSeconds&&clock.Refined,
                "PIN live clock preserves owner's requested maximum while disclosing the actual lifetime sampling ceiling");
            var dc=DcAnalysis.OperatingPoint(compiled.Graph,compiled.Elements,report.Diodes);
            SelfTestHost.Check(dc.Ok,"PIN coupled DC numerical carrier row solves with its physical terminal law",dc.FailureDetail);
            if(dc.Ok)
                SelfTestHost.Check(Near(pin.Charge(dc.System,dc.X),curve.EquilibriumChargeCoulombs,1e-5),"PIN connected DC carrier state agrees with independently bounded imposed-bias equilibrium");
            var biased=BiasedAcCircuit.Create(compiled.Graph,compiled.Elements,report.Diodes);
            bool boundedTangent=false;
            foreach(var element in biased.Elements)
                if(element.Owner==owner&&element.Kind==ElementKind.Resistor&&element.Primary.Name=="PIN_fixed_Q_R")
                    boundedTangent=element.Primary.FrequencyValidity.Min==double.Epsilon
                        &&element.Primary.FrequencyValidity.Max==pin.Law.Model.MaximumFrequency.Typ;
            SelfTestHost.Check(boundedTangent,"PIN frozen-carrier tangent retains a positive-frequency band and its original ceiling");
            var ac=AcAnalysis.Assemble(new List<LabElement>(biased.Elements),compiled.Graph,curve.Points[8].FrequencyHz,out var failure,out var detail,
                new Dictionary<ComponentInstanceId,AcExcitation> {{drive,new AcExcitation(1,0)}});
            SelfTestHost.Check(ac!=null,"PIN biased AC retains full numerical carrier pole and cross-coupling stamps",detail);
            if(ac!=null)
            {
                AcAnalysis.SolveComplex(ac,out var real,out var imaginary);
                int sourceRow=-1;
                for(int i=ac.NodeRows;i<ac.Order;i++) if(ac.RowLabels[i]=="branch:"+drive.Value) sourceRow=i;
                if(sourceRow>=0)
                {
                    var input=new Complex(-real[sourceRow],-imaginary[sourceRow]); var expected=curve.Points[8];
                    SelfTestHost.Check(Near(input.Real,expected.ConductanceSiemens,1e-5)&&Near(input.Imaginary,expected.SusceptanceSiemens,1e-5),"PIN full complex circuit AC equals carrier-pole analytic admittance, not frozen-Q resistor");
                }
            }
            var unenergized=new TransientSession(compiled.Elements,compiled.Graph,null,1e-8,1e-7,diodes:report.Diodes,initialState:TransientInitialState.UnenergizedStorage);
            SelfTestHost.Check(unenergized.State!=SimulationRunState.Faulted&&unenergized.Snapshot().PinCarrierByComponent[owner].ChargeCoulombs==0,
                "PIN explicit unenergized preparation starts with zero independent carriers, not the DC equilibrium population");
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{drive,t=>t<2e-8?.6:-.3}};
            var session=new TransientSession(compiled.Elements,compiled.Graph,drives,1e-8,1e-7,diodes:report.Diodes,adaptive:true);
            session.Play(); session.Advance(12); var run=session.Snapshot();
            SelfTestHost.Check(run.Ok&&run.PinCarrierByComponent.ContainsKey(owner),"PIN transient publishes accepted independent carrier state",run.FailureDetail);
            if(run.Ok)
            {
                var evidence=PinCarrierEvidence.Create(owner,value,run,compiled.Elements,report.Diodes,graph);
                SelfTestHost.Check(evidence.Endpoint.ChargeCoulombs>=0&&evidence.Endpoint.ElectricalDissipationWatts>=0,"PIN accepted physical evidence is nonnegative and matches exact compiled binding");
                foreach(var state in run.BranchStates) SelfTestHost.Check(state.Owner!=pin.Primitive,"PIN numerical capacitor never leaks into physical branch-current/energy balances");
                var history=PinCarrierHistory.Create(owner,value,run);
                SelfTestHost.Check(history.Intervals.Count==run.Time.Length-1&&history.ExtractedCarrierCoulombs>=0&&history.RecombinedCarrierCoulombs>0,"PIN original-step history distinguishes carrier extraction and recombination");
                SelfTestHost.Check(history.MaximumChargeResidualCoulombs<1e-17,"PIN accepted BE intervals satisfy independent carrier continuity");
                run.RetainsEveryAcceptedStep=false;
                SelfTestHost.CheckThrows<ArgumentException>(()=>PinCarrierHistory.Create(owner,value,run),"PIN history rejects sparse/uncertified original-step metadata");
            }
            SelfTestHost.CheckThrows<ArgumentException>(()=>new TransientSession(compiled.Elements,compiled.Graph,drives,1e-8,1e-7,IntegrationMethod.Trapezoidal,report.Diodes),"PIN TR state evolution is explicitly refused until genuine matching histories exist");
            var stripped=new List<LabElement>();
            foreach(var e in compiled.Elements) stripped.Add(e.PinCarrier==null?e:new LabElement(e.Owner,e.Kind,e.NetA,e.NetB,e.Primary));
            SelfTestHost.CheckThrows<ArgumentException>(()=>DcAnalysis.OperatingPoint(compiled.Graph,stripped,report.Diodes),"PIN marker loss cannot degrade numerical state into a physical capacitor");
        }
    }
}
