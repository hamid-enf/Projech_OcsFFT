using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class DepletionStorageTests
    {
        private static bool Near(double a,double b,double relative=1e-7)
        { return double.IsFinite(a)&&double.IsFinite(b)&&Math.Abs(a-b)<=Math.Max(1e-30,Math.Abs(b)*relative); }
        public static void Run()
        {
            foreach(double grading in new[]{0.0,.3,.5,.95})
            {
                var model=JunctionDepletionModel.Educational(30e-12,.7,grading,-20,1e9,"Analytic source fixture");
                double c=model.ZeroBiasCapacitance.Typ;
                foreach(double voltage in new[]{-19.0,-2.0,-.01,-1e-6})
                {
                    double h=Math.Abs(voltage)*1e-4;
                    double derivative=(model.Charge(c,voltage+h)-model.Charge(c,voltage-h))/(2*h);
                    double energyDerivative=(model.Energy(c,voltage+h)-model.Energy(c,voltage-h))/(2*h);
                    SelfTestHost.Check(Near(derivative,model.Differential(c,voltage),1e-5),"depletion: dQ/dV equals constitutive C(V), including near-zero charge");
                    SelfTestHost.Check(Near(energyDerivative,voltage*model.Differential(c,voltage),1e-5),"depletion: field-energy derivative is V*dQ/dV");
                }
                SelfTestHost.Check(model.Charge(c,0)==0&&model.Energy(c,0)==0&&model.Differential(c,0)==c,
                    "depletion: zero-bias datum has zero charge/energy and explicit Cj0");
                SelfTestHost.Check(Near(model.Energy(c,-1e-10),.5*c*1e-20,1e-8),"depletion: small-state energy has cancellation-safe linear limit");
                SelfTestHost.CheckThrows<InvalidOperationException>(()=>model.ValidateState(.001),"depletion: accepted forward injection is refused");
                SelfTestHost.CheckThrows<InvalidOperationException>(()=>model.CheckFrequency(1.01e9),"depletion: explicit frequency ceiling is enforced");
                var preview=DepletionStorageCharacteristic.Sample(model,-10);
                SelfTestHost.Check(preview.Points.Count==129&&preview.ToCsv().Contains("field_energy_J"),"depletion: bounded characteristic exports integrated energy, not half C(V)V squared");
            }
            BuilderAndPersistence();
            MaterialPreviews();
        }
        private static void MaterialPreviews()
        {
            foreach(var profile in DiscreteLibraryProfiles.All)
            {
                if(profile.IsDiode||profile.Family==DiscreteFamily.Resistor||MagneticAssemblyModel.IsDefinition(profile.DefinitionId)) continue;
                var template=PartLibrary.Find(new ComponentDefinitionId(profile.DefinitionId));
                var value=template.NewValue();
                var law=value.Passive.NonlinearStorage;
                double extent=law==null?.01:Math.Min(law.Knee.Typ,law.MaximumAbsoluteState.Typ);
                var curve=MaterialStorageCharacteristic.Sample(value,-extent,extent,25,17);
                SelfTestHost.Check(curve.Points.Count==17&&curve.AdjustedNominal==value.Primary.Typ
                    &&curve.Points[8].State==0&&curve.Points[8].StoredEnergyJoules==0,
                    "material preview: actual saved C/L model retains zero-energy datum and ambient nominal");
                // Material models do not share one bandwidth (e.g. porous
                // storage is deliberately low-frequency). Intersect the saved
                // coefficient bands instead of forcing every model to 100..10k Hz.
                double lower=double.Epsilon,upper=1e4;
                foreach(var coefficient in value.All())
                    if(coefficient.FrequencyValidity!=null)
                    {
                        lower=Math.Max(lower,coefficient.FrequencyValidity.Min??double.Epsilon);
                        upper=Math.Min(upper,coefficient.FrequencyValidity.Max??double.MaxValue);
                    }
                lower=Math.Max(lower,Math.Min(100,upper/100));
                if(!double.IsFinite(lower)||!double.IsFinite(upper)||lower<=0||lower>=upper)
                    throw new InvalidOperationException("Material preview fixture has no positive-width supported frequency interval: "+profile.DefinitionId);
                var impedance=DiscreteBiasedImpedance.Sweep(template,value,extent,25,lower,upper,5);
                SelfTestHost.Check(impedance.Points.Count==5&&impedance.DifferentialStorage>0
                    &&impedance.Points[0].FrequencyHz==lower&&impedance.Points[4].FrequencyHz==upper,
                    "biased impedance: explicit passive storage tangent uses retained frequency support: "+profile.DefinitionId);
                foreach(var coefficient in value.All())
                    if(coefficient.FrequencyValidity!=null)
                        foreach(var point in impedance.Points)
                            SelfTestHost.Check(coefficient.FrequencyValidity.Contains(point.FrequencyHz),
                                "material preview stays inside coefficient band: "+profile.DefinitionId+" / "+coefficient.Name);
                var series=value.Passive["seriesR"];
                double ceiling=series.FrequencyValidity?.Max??double.MaxValue;
                if(ceiling>0&&ceiling<1e9)
                    SelfTestHost.CheckThrows<InvalidOperationException>(
                        ()=>DiscreteBiasedImpedance.Sweep(template,value,extent,25,lower,Math.Min(1e9,ceiling*2),5),
                        "biased impedance still refuses extrapolation beyond retained seriesR ceiling: "+profile.DefinitionId);
            }
        }
        private static void BuilderAndPersistence()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId("diode.varactor.educational"));
            var owner=new ComponentInstanceId("varactor.fixture");
            var graph=new CircuitGraph(); var a=graph.AddNet(new NetId("a"),false); var g=graph.AddNet(new NetId("g"),true);
            graph.AddComponent(owner,template.Definition,"Dvar"); graph.SetPins(owner,template.Pins);
            graph.Connect(PinId.Of(owner,"anode"),a.Id); graph.Connect(PinId.Of(owner,"cathode"),g.Id);
            var values=new ValueMap(); var value=template.NewValue(); values.Set(owner,value);
            var elements=CircuitBuilder.Build(graph,values,out var report);
            var compiled=PassiveNetwork.Compile(graph,elements,values,25);
            SelfTestHost.Check(report.Diodes.Count==1&&report.Skipped.Count==0&&compiled.StorageBindings.Count==1
                &&compiled.StorageBindings[0].Owner==owner&&compiled.StorageBindings[0].Model.Depletion!=null,
                "varactor: palette/default/build/compile retains conduction and actual nonlinear charge binding");
            // Defaulted values must also bind when no saved value exists.
            var defaults=new ValueMap();
            var defaultElements=CircuitBuilder.Build(graph,defaults,out var defaultReport);
            var defaultCompiled=PassiveNetwork.Compile(graph,defaultElements,defaults,25);
            SelfTestHost.Check(defaultReport.Defaulted.Count==1&&defaultCompiled.StorageBindings.Count==1,"varactor: explicit default report does not degrade charge to a constant C");
            var project=new LabProject(); project.Values.Set(owner,value);
            string text=project.ToJson(); var load=LabProject.FromJson(text);
            PartValue restored=null;
            bool found=load.Ok&&load.Project.Values.TryGet(owner,out restored);
            SelfTestHost.Check(found&&restored.Junction.Depletion.ZeroBiasCapacitance.Typ==30e-12
                &&restored.Junction.Depletion.Grading.Typ==.5&&load.Project.ToJson()==text,
                "varactor: all attributed depletion parameters and explicit terminal interval round-trip",load.Detail);
            var biased=DiscreteBiasedImpedance.Sweep(template,value,-2,25,100,1e4,7);
            SelfTestHost.Check(Near(biased.DifferentialStorage.Value,value.Junction.Depletion.Differential(30e-12,-2)),
                "varactor: explicit-bias analytic impedance uses reverse C(V), not Cj0");
            var binding=compiled.StorageBindings[0];
            var source=new ComponentInstanceId("bias");
            var p=new Provenance(SourceKind.UserDefined,"Reverse-bias source fixture");
            compiled.Elements.Add(new LabElement(source,ElementKind.VoltageSource,a.Id,g.Id,null,ParameterSpec.Exact("V","V",-2,p)));
            var op=NonlinearStorageSolver.OperatingPoint(compiled.Graph,compiled.Elements,report.Diodes,null,compiled.StorageBindings);
            SelfTestHost.Check(op.Ok,"varactor: reverse DC bias solves with nonzero conduction and open DC charge",op.FailureDetail);
            if(op.Ok)
            {
                var linear=NonlinearStorageSolver.LinearizeAtBias(compiled.Elements,compiled.StorageBindings,op);
                foreach(var element in linear) if(element.Owner==binding.Primitive)
                    SelfTestHost.Check(Near(element.Primary.Typ,binding.Model.Depletion.Differential(30e-12,-2))
                        &&element.Primary.FrequencyValidity.Min==double.Epsilon
                        &&element.Primary.FrequencyValidity.Max==1e9,"varactor: biased AC uses dQ/dV and retains charge frequency ceiling");
            }
            var session=new TransientSession(compiled.Elements,compiled.Graph,null,1e-8,1e-7,diodes:report.Diodes,storage:compiled.StorageBindings);
            session.Play(); session.Advance(2); var run=session.Snapshot();
            SelfTestHost.Check(run.Ok&&run.NonlinearStorageByComponent.ContainsKey(owner)
                &&Near(run.NonlinearStorageByComponent[owner].StoredEnergyJoules,value.Junction.Depletion.Energy(30e-12,-2)),
                "varactor: accepted transient exposes the actual reverse-charge and integrated energy readback",run.FailureDetail);
            if(run.Ok)
            {
                var evidence=JunctionStorageEvidence.Create(owner,value,run);
                SelfTestHost.Check(evidence.TerminalCurrentAmps.HasValue&&evidence.DisplacementCurrentAmps.HasValue
                    &&Near(evidence.TerminalCurrentAmps.Value,evidence.ConductionCurrentAmps+evidence.DisplacementCurrentAmps.Value),
                    "varactor: terminal current includes displacement plus conduction, not just diode current");
            }
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{source,t=>-2-1e6*t}};
            var ramp=new TransientSession(compiled.Elements,compiled.Graph,drives,1e-8,1e-7,diodes:report.Diodes);
            ramp.Play(); ramp.Advance(2); var rampResult=ramp.Snapshot();
            SelfTestHost.Check(rampResult.Ok,"varactor: intrinsic storage marker survives direct session construction without an external bindings list",rampResult.FailureDetail);
            if(rampResult.Ok)
            {
                var evidence=JunctionStorageEvidence.Create(owner,value,rampResult);
                double expected=(value.Junction.Depletion.Charge(30e-12,-2.02)-value.Junction.Depletion.Charge(30e-12,-2.01))/1e-8;
                SelfTestHost.Check(evidence.DisplacementCurrentAmps.HasValue&&Near(evidence.DisplacementCurrentAmps.Value,expected,1e-6),
                    "varactor: ramp displacement is accepted delta-Q/delta-time, not Cj0 times voltage slope");
            }
            SelfTestHost.Check(compiled.TerminalBindings.Count==1&&compiled.TerminalBindings[0].Primitives.Count==2,
                "varactor: compiler publishes both physical parallel branches to terminal overlays");
        }
    }
}
