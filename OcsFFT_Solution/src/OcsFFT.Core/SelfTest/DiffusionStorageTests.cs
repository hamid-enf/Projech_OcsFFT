using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class DiffusionStorageTests
    {
        private static bool Near(double a,double b,double relative=1e-6)
        {
            return double.IsFinite(a)&&double.IsFinite(b)&&Math.Abs(a-b)<=Math.Max(1e-27,Math.Max(Math.Abs(a),Math.Abs(b))*relative);
        }
        public static void Run()
        {
            foreach(string id in new[]{"diode.switching.diffusion.educational","diode.rectifier.diffusion.educational"})
            {
                var template=PartLibrary.Find(new ComponentDefinitionId(id));
                SelfTestHost.Check(template!=null,"diffusion profile has a physical template");
                if(template==null) continue;
                var value=template.NewValue();
                SelfTestHost.Check(value.Junction?.Diffusion!=null&&value.SeriesResistance.Typ==0,"diffusion default retains explicit zero-Rs PN charge law");
                if(value.Junction?.Diffusion==null) continue;
                foreach(double kelvin in new[]{273.15,300.0,350.0})
                {
                    var conduction=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,kelvin,extension:value.Junction);
                    var law=new DiffusionChargeLaw(value.Junction.Diffusion,conduction);
                    double c=law.Model.BaseCapacitance.Typ;
                    foreach(double voltage in new[]{-.3,-.001,0,.001,.2,.45})
                    {
                        law.ValidateState(voltage); double h=1e-7;
                        double dq=(law.Charge(c,voltage+h)-law.Charge(c,voltage-h))/(2*h);
                        double du=(law.Energy(c,voltage+h)-law.Energy(c,voltage-h))/(2*h);
                        SelfTestHost.Check(Near(dq,law.Differential(c,voltage),1e-5),"diffusion analytic dQ/dV matches actual temperature-bound conduction slope");
                        SelfTestHost.Check(Near(du,voltage*law.Differential(c,voltage),1e-5),"diffusion electrical storage derivative is V*dQ/dV");
                        SelfTestHost.Check(law.StoredCarrierCharge(voltage)>=0&&law.Energy(c,voltage)>=0,"diffusion mobile charge and constitutive energy remain nonnegative");
                    }
                    SelfTestHost.Check(law.Charge(c,0)==0&&law.Energy(c,0)==0,"diffusion zero-reference charge and energy datum");
                    SelfTestHost.CheckThrows<InvalidOperationException>(()=>law.ValidateState(law.AcceptedForwardCeiling+.001),"diffusion numerical exponential continuation is not accepted physics");
                    SelfTestHost.CheckThrows<ArgumentException>(()=>law.Charge(c*2,.1),"diffusion cannot silently rescale a bound intrinsic background capacitance");
                }
                var curve=DiffusionStorageCharacteristic.Create(value,25,-.2,.45,1000,33);
                SelfTestHost.Check(curve.Points.Count==33&&curve.ToCsv().Contains("mobile_carrier_C"),"diffusion bias table exposes actual mobile charge and finite tangent");
                var periodic=DiffusionPeriodicDrive.Create(value,25,.2,.1,1e4,512);
                SelfTestHost.Check(periodic.Points.Count==513&&periodic.EndpointChargeClosureCoulombs==0,"prescribed periodic PN voltage closes its charge datum");
                SelfTestHost.Check(Math.Abs(periodic.StorageChargeClosureCoulombs)<1e-18&&Math.Abs(periodic.ClosedCycleStorageWorkJoules)<1e-18,"prescribed periodic PN storage closes displacement charge and reversible work quadrature");
                var sensitivity=DiffusionChargeSensitivity.Create(curve.Law,.2);
                SelfTestHost.Check(sensitivity.Rows.Count==3&&sensitivity.Rows[1].ChargeDerivative==.2,"diffusion local derivatives expose linear background charge sensitivity");
                CompileAndRetain(template,value);
            }
        }
        private static void CompileAndRetain(PartTemplate template,PartValue value)
        {
            var owner=new ComponentInstanceId("pn.fixture"); var source=new ComponentInstanceId("pn.drive");
            var graph=new CircuitGraph(); var a=graph.AddNet(new NetId("pn.a"),false); var g=graph.AddNet(new NetId("pn.g"),true);
            graph.AddComponent(owner,template.Definition,"Dpn"); graph.SetPins(owner,template.Pins);
            graph.Connect(PinId.Of(owner,"anode"),a.Id); graph.Connect(PinId.Of(owner,"cathode"),g.Id);
            var values=new ValueMap(); values.Set(owner,value);
            var elements=CircuitBuilder.Build(graph,values,out var report);
            var compiled=PassiveNetwork.Compile(graph,elements,values,25);
            SelfTestHost.Check(report.Skipped.Count==0&&report.Diodes.Count==1&&compiled.StorageBindings.Count==1
                &&compiled.StorageBindings[0].Model.Diffusion!=null&&compiled.TerminalBindings.Count==1,"PN compiler binds shared physical terminals to actual conduction plus nonlinear injection charge");
            var provenance=new Provenance(SourceKind.UserDefined,"Source-only PN extraction fixture");
            compiled.Elements.Add(new LabElement(source,ElementKind.VoltageSource,a.Id,g.Id,null,ParameterSpec.Exact("V","V",.4,provenance)));
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{source,t=>.4-1e6*t}};
            var session=new TransientSession(compiled.Elements,compiled.Graph,drives,1e-8,1e-7,diodes:report.Diodes,storage:compiled.StorageBindings);
            session.Play(); session.Advance(1); var before=session.Snapshot();
            session.Advance(1); var after=session.Snapshot();
            SelfTestHost.Check(after.Ok&&after.RetainsEveryAcceptedStep&&after.LastRetainedStepIndex-after.FirstRetainedStepIndex+1==after.Time.Length,"PN snapshot certifies original accepted history adjacency",after.FailureDetail);
            if(after.Ok)
            {
                var evidence=DiffusionChargeEvidence.Create(owner,value,after,compiled.Elements,report.Diodes);
                double expected=(evidence.Law.Charge(value.Junction.Diffusion.BaseCapacitance.Typ,.38)-evidence.Law.Charge(value.Junction.Diffusion.BaseCapacitance.Typ,.39))/1e-8;
                SelfTestHost.Check(evidence.StorageAmps.HasValue&&Near(evidence.StorageAmps.Value,expected),"PN accepted displacement uses delta Q over actual BE step");
                var witness=DiffusionStepWitness.Create(owner,value,before,after,compiled.Elements,report.Diodes);
                SelfTestHost.Check(Math.Abs(witness.ChargeEquationResidualCoulombs)<1e-18,"PN one-step witness checks charge transport rather than a display animation");
                var extraction=ReverseChargeExtraction.Create(owner,value,after,compiled.Elements,report.Diodes,after.Time[0],after.Time[after.Time.Length-1],1e-6);
                SelfTestHost.Check(extraction.Intervals.Count==after.Time.Length-1&&Math.Abs(extraction.StorageTelescopingResidualCoulombs)<1e-20,"PN extraction uses every retained original accepted interval");
                after.RetainsEveryAcceptedStep=false;
                SelfTestHost.CheckThrows<ArgumentException>(()=>ReverseChargeExtraction.Create(owner,value,after,compiled.Elements,report.Diodes,0,after.Time[after.Time.Length-1],1e-6),"PN extraction refuses uncertified/sparse history");
            }
            var project=new LabProject(); project.Values.Set(owner,value); string json=project.ToJson();
            var loaded=LabProject.FromJson(json); PartValue restored=null;
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Values.TryGet(owner,out restored)&&restored.Junction.Diffusion.SameCoefficients(value.Junction.Diffusion)
                &&loaded.Project.ToJson()==json,"PN all five attributed diffusion coefficients round-trip strictly",loaded.Detail);
            var malformed=LabProject.FromJson(json.Replace("\"TT\":","\"unexpectedTT\":"));
            SelfTestHost.Check(!malformed.Ok,"PN persistence refuses an unknown/missing diffusion coefficient");
        }
    }
}
