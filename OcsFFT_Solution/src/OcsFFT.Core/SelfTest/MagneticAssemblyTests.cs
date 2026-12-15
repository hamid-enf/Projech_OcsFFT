using System;
using System.Collections.Generic;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class MagneticAssemblyTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"Synthetic magnetic source fixture; no manufacturer evidence")); }
        private static bool Near(double a,double b,double relative=1e-6)
        { return double.IsFinite(a)&&double.IsFinite(b)&&Math.Abs(a-b)<=relative*Math.Max(1e-20,Math.Abs(b)); }
        public static void Run()
        {
            foreach(string definition in new[]{"inductor.coupled.educational","inductor.common-mode.educational","inductor.three-winding.educational"})
            {
                var template=PartLibrary.Find(new ComponentDefinitionId(definition)); var value=template.NewValue();
                var model=value.Magnetic; int n=model.WindingCount;
                SelfTestHost.Check(template.Pins.Count==n*2&&value.Passive==null,"magnetic library retains all winding ends and no independent-passive substitution");
                var current=new double[n]; for(int i=0;i<n;i++) current[i]=.01*(i+1)*(i%2==0?1:-1);
                var flux=model.Flux(value.Primary.Typ,current);
                double energy=0;
                for(int i=0;i<n;i++)
                {
                    energy+=.5*current[i]*flux[i];
                    for(int j=0;j<n;j++) SelfTestHost.Check(model.Inductance(value.Primary.Typ,i,j)==model.Inductance(value.Primary.Typ,j,i),"magnetic mutual matrix is reciprocal");
                }
                SelfTestHost.Check(energy>=0&&Near(energy,model.Energy(value.Primary.Typ,current)),"magnetic shared energy agrees with quadratic reciprocal flux law");
                var open=new Complex?[n-1]; var shorted=new Complex?[n-1]; for(int i=0;i<n-1;i++) shorted[i]=Complex.Zero;
                var a=MagneticLoadedPort.Evaluate(value,1000,Complex.One,open);
                var b=MagneticLoadedPort.Evaluate(value,1000,Complex.One,shorted);
                SelfTestHost.Check(Near(a.InputOhms.Imaginary,2*Math.PI*1000*value.Primary.Typ),"all-open secondary fixture retains primary self inductance");
                SelfTestHost.Check(b.InputOhms.Imaginary<a.InputOhms.Imaginary&&Math.Abs(b.RealPowerResidualWatts)<1e-8,"shorted secondary reflects real copper loss and lower input reactance without discarding mutual terms");
                var loaded=new Complex?[n-1]; for(int i=0;i<n-1;i++) loaded[i]=new Complex(100,10);
                var c=MagneticLoadedPort.Evaluate(value,1000,Complex.One,loaded);
                SelfTestHost.Check(c.LoadPowerWatts>0&&Math.Abs(c.RealPowerResidualWatts)<1e-8&&c.MaximumWindingResidualVolts<1e-8,"loaded multiwinding matrix conserves RMS real power and satisfies each winding equation");
                var sweep=MagneticOpenShortCharacteristic.Sweep(value,10,1e5,9);
                SelfTestHost.Check(sweep.Points.Count==9&&sweep.ToCsv().Contains("shorted_apparent_H"),"open/short fixture exports full nonzero-DCR frequency dependence");
                var project=new LabProject(); var owner=new ComponentInstanceId("magnetic.fixture");
                project.Values.Set(owner,value); string json=project.ToJson(); var restore=LabProject.FromJson(json); PartValue restored=null;
                SelfTestHost.Check(restore.Ok&&restore.Project.Values.TryGet(owner,out restored)&&restored.Magnetic.WindingCount==n&&restore.Project.ToJson()==json,"magnetic coefficient attribution and winding topology roundtrip canonically");
                SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"magnetic\":{","\"magnetic\":{\"unknown\":1,")).Ok,"magnetic nested unknown fields are refused");
                SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"windings\":","\"windings\":2,\"windings\":")).Ok,"magnetic duplicate winding-count fields are refused");
                SolveAndSeat(template,value,owner);
            }
            var invalid=MagneticAssemblyModel.Educational("inductor.coupled.educational");
            var reverse=new MagneticAssemblyModel(2,true,invalid.Coupling,invalid.TurnsRatio,invalid.WindingResistance);
            SelfTestHost.Check(reverse.Inductance(.001,0,1)==-invalid.Inductance(.001,0,1),"reversed secondary swaps mutual sign without changing self inductance");
            SelfTestHost.Check(Near(reverse.Energy(.001,new[]{.1,-.1}),invalid.Energy(.001,new[]{.1,.1})),"reversed dot convention swaps aiding/opposing modal energy");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new MagneticAssemblyModel(2,false,P("k","1",1),invalid.TurnsRatio,invalid.WindingResistance),"perfect singular coupling cannot be silently regularized");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new MagneticAssemblyModel(4,false,invalid.Coupling,invalid.TurnsRatio,invalid.WindingResistance),"unsupported winding count is refused explicitly");
        }
        private static void SolveAndSeat(PartTemplate template,PartValue value,ComponentInstanceId owner)
        {
            var graph=new CircuitGraph(); graph.AddComponent(owner,template.Definition,"Lmag"); graph.SetPins(owner,template.Pins);
            var ground=new NetId("g"); graph.AddNet(ground,true);
            for(int i=0;i<value.Magnetic.WindingCount;i++)
            {
                var dot=new NetId("dot"+i); graph.AddNet(dot,false);
                graph.Connect(PinId.Of(owner,MagneticCircuitCompiler.Pin(i,true)),dot);
                graph.Connect(PinId.Of(owner,MagneticCircuitCompiler.Pin(i,false)),ground);
            }
            var values=new ValueMap(); values.Set(owner,value);
            var raw=CircuitBuilder.Build(graph,values,out var report);
            SelfTestHost.Check(report.Skipped.Count==0&&raw.Count==value.Magnetic.WindingCount,"compiler atomically emits complete marked winding group");
            var network=PassiveNetwork.Compile(graph,raw,values,25);
            var source=new ComponentInstanceId("drive");
            network.Elements.Add(new LabElement(source,ElementKind.VoltageSource,new NetId("dot0"),ground,null,P("V","V",0)));
            for(int i=1;i<value.Magnetic.WindingCount;i++) network.Elements.Add(new LabElement(new ComponentInstanceId("load"+i),ElementKind.Resistor,new NetId("dot"+i),ground,P("R","ohm",100)));
            var binding=MagneticAssemblyBinding.Create(graph,graph.Component(owner),value,network.Elements);
            var ac=AcAnalysis.Assemble(network.Elements,network.Graph,1000,out _,out var acDetail);
            SelfTestHost.Check(ac!=null,"complete magnetic AC system assembles",acDetail);
            if(ac!=null)
            {
                int row=-1,column=-1;
                for(int i=ac.NodeRows;i<ac.Order;i++)
                {
                    if(ac.RowLabels[i]=="branch:"+MagneticWinding.Id(owner,0)) row=i;
                    if(ac.RowLabels[i]=="branch:"+MagneticWinding.Id(owner,1)) column=i;
                }
                SelfTestHost.Check(row>=0&&column>=0&&Near(ac.Imaginary[row*ac.Order+column],-2*Math.PI*1000*value.Magnetic.Inductance(value.Primary.Typ,0,1)),"AC stamp retains signed mutual off-diagonal impedance");
            }
            foreach(var method in new[]{IntegrationMethod.BackwardEuler,IntegrationMethod.Trapezoidal})
            {
                var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{source,t=>100*t}};
                var session=new TransientSession(network.Elements,network.Graph,drives,1e-6,1e-5,method);
                session.Play(); session.Advance(1); var before=session.Snapshot(); session.Advance(1); var after=session.Snapshot();
                SelfTestHost.Check(after.Ok,"coupled BE/TR transient reaches accepted states",after.FailureDetail);
                if(!after.Ok) continue;
                var evidence=binding.Endpoint(after);
                SelfTestHost.Check(evidence.SharedFieldEnergyJoules>=0&&evidence.Windings.Count==value.Magnetic.WindingCount,"accepted magnetic evidence includes shared energy and every winding current");
                var witness=MagneticStepWitness.Create(binding,before,after);
                SelfTestHost.Check(Math.Abs(witness.MaximumFluxEquationResidual)<1e-9&&Math.Abs(witness.DefectIdentityResidualJoules)<1e-9,"magnetic companion obeys coupled flux integration and method-specific quadrature identity");
                double allocated=0;
                foreach(var state in after.BranchStates) if(state.Kind==ElementKind.Inductor) allocated+=state.StoredEnergyJoules;
                SelfTestHost.Check(Near(allocated,evidence.SharedFieldEnergyJoules),"shared magnetic field is counted exactly once in accepted branch storage totals");
            }
            var seats=new BreadboardSeatMap(); var poses=new Dictionary<ComponentInstanceId,Placement>(); var boards=new BreadboardWorkspace();
            foreach(var pin in template.Pins) graph.Disconnect(PinId.Of(owner,pin.Name));
            bool found=BreadboardInsertion.FindFreePlacement(graph,poses,boards,seats,owner,BreadboardWorkspace.MainBoardId,out var plan,values:values);
            SelfTestHost.Check(found&&plan.Contacts.Count==template.Pins.Count,"magnetic placement finds every inline lead and clear body envelope");
            if(found)
            {
                var result=BreadboardInsertion.Insert(graph,poses,boards,seats,owner,plan.Placement,false,out _,values:values);
                SelfTestHost.Check(result.Ok&&seats.Count==template.Pins.Count,"magnetic insertion commits all four/six physical contacts atomically");
            }
        }
    }
}
