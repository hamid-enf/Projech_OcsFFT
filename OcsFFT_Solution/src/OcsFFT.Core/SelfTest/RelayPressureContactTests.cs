using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class RelayPressureContactTests
    {
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Explicit independent relay pressure/thermal contract fixture; not manufacturer calibration");
        public static void Run()
        {
            var original=CoupledFamilyExperiment.Educational(CoupledDeviceFamily.Relay);
            var model=RelayContactPhysics.Educational(original.Package);
            model.RequireRelay(original.Relay,original.Package);
            double travel=original.Relay.Value("travel");
            var restNo=model.Contact(original.Relay,true,0,0,298.15);
            var restNc=model.Contact(original.Relay,false,0,0,298.15);
            SelfTestHost.Check(restNo.NormalForce==0&&restNo.Conductance==0&&restNc.NormalForce>0,"rest contact conduction follows actual compressive force, not a prescribed operate flag");
            double middle=(model.Value("noTouchFraction")+model.Value("ncTouchFraction"))*.5*travel;
            SelfTestHost.Check(model.Contact(original.Relay,true,middle,0,298.15).Conductance==0&&model.Contact(original.Relay,false,middle,0,298.15).Conductance==0,"actual finite break-before-make travel interval has both pressure paths open");
            var compressed=model.Contact(original.Relay,true,travel,0,298.15);
            var hotter=model.Contact(original.Relay,true,travel,0,350);
            SelfTestHost.Check(compressed.NormalForce>0&&compressed.Conductance>hotter.Conductance,"actual contact heating increases retained film/constriction resistance independently from its spring force");
            var release=model.Contact(original.Relay,true,travel,-100,298.15);
            SelfTestHost.Check(release.NormalForce>=0&&release.DampingWatts>=0,"unilateral release never fabricates tensile contact force or negative viscous heat");
            SelfTestHost.Check(model.CoilOhms(original.Relay,350)>model.CoilOhms(original.Relay,298.15),"solved coil temperature feeds original retained copper TCR");
            string json=RelayContactPhysicsJson.Write(model);
            SelfTestHost.Check(RelayContactPhysicsJson.Write(RelayContactPhysicsJson.Read(json))==json,"independent contact mechanical/thermal/geometry evidence survives strict roundtrip");
            var damaged=JsonNode.Parse(json);
            damaged["inputs"][0].AsObject().Remove("value");
            Reject(()=>RelayContactPhysicsJson.Read(damaged.ToJsonString()));
            Reject(()=>model.With("ncTouchFraction",model.Value("noTouchFraction"),Evidence));
            var complete=new CoupledFamilyExperiment(original.Id,original.Family,original.ModelInputs,original.FixtureInputs,original.Package,relayContacts:model);
            string coupled=CoupledFamilyJson.Write(complete);
            SelfTestHost.Check(CoupledFamilyJson.Write(CoupledFamilyJson.Read(coupled))==coupled&&coupled.Contains("\"version\": 3"),"coupled format three preserves complete compliant relay physics");
            Reject(()=>CoupledFamilyJson.Read(coupled.Replace("\"version\": 3","\"version\": 2")));
            Reject(()=>complete.Solve());
            double oldX=travel*.1,newX=travel*.3,oldLambda=.0001,newLambda=.0002;
            double energyChange=original.Relay.MagneticEnergy(newLambda,newX)-original.Relay.MagneticEnergy(oldLambda,oldX);
            double physicalCoilWork=original.Relay.Current(newLambda,newX)*(newLambda-oldLambda);
            double splitMechanical=original.Relay.Force(oldLambda)*(newX-oldX);
            double defect=.5*Math.Pow(newLambda-oldLambda,2)/original.Relay.Inductance(newX);
            Close(physicalCoilWork-splitMechanical-energyChange,defect,1e-16,"independent passive force partition gives the exact positive magnetic BE defect");
            var start=model.With("initialTravelFraction",.5,Evidence).With("initialVelocity",.001,Evidence).With("initialTesla",.1,Evidence);
            start.RequireRelay(original.Relay,original.Package);
            SelfTestHost.Check(start.InitialPosition(original.Relay)==travel*.5&&start.InitialLinkage(original.Relay)>0,"initial field, motion and thermal reservoirs remain independent from a solved DC state");
            var document=RelayContactRecipes.Wired();
            var shortDocument=new PhysicalAssemblyDocument(document.Id,document.Step,.0004,document.Nodes,document.Components);
            var run=PhysicalAssemblyRun.Solve(shortDocument);
            var history=new RelayContactHistory(run,"relay");
            SelfTestHost.Check(history.Intervals.Count==run.Samples.Count-1,"relay history has real intervals and no fabricated initial work");
            SelfTestHost.Check(history.Intervals.All(p=>p.No.NormalForce>=0&&p.Nc.NormalForce>=0&&p.TotalMethodDefect>=-1e-14),"accepted retained contact/splitting construction preserves passive signs within dimensional roundoff");
            SelfTestHost.Check(Math.Abs(history.Closure)<1e-6,"actual core magnetic/mechanical/thermal/ambient and explicit numerical defect accounting closes");
            var nodes=new RelayThermalNodeLedger(run,"relay");
            SelfTestHost.Check(Math.Abs(nodes.InternalExchangeCancellation)<1e-15,"independently reconstructed reciprocal thermal link work cancels across actual nodes");
            var audit=new RelayContactSupportAudit(run,"relay");
            SelfTestHost.Check(audit.OutsideCount==0,"actual accepted compliant relay states remain inside their retained explicit support");
            var thermal=new RelayThermalResponse(run,"relay",run.Samples.Count-1,1);
            SelfTestHost.Check(thermal.MaximumLinearResidual<1e-8,"explicit local frozen-mechanism heat/source perturbations satisfy their own linear system");
            var geometry=new RelayContactGeometrySnapshot(run.Document.Components.Single(p=>p.Id=="relay"),run,run.Samples.Last());
            SelfTestHost.Check(geometry.Surfaces.Count==2&&geometry.HasAcceptedInterval,"moving contact rendering and geometry export use the same actual retained SI state");
            var section=new RelayStaticForceSection(run,"relay",run.Samples.Count-1,12,10,17);
            SelfTestHost.Check(section.Points.Count==17&&section.Points.First().Position==0&&section.Points.Last().Position==travel,"separate local static section preserves explicit real travel endpoints");
            var fine=PhysicalAssemblyRun.Solve(shortDocument,maximumStep:shortDocument.Step*.5);
            var comparison=new RelayContactRefinement(run,fine,"relay");
            SelfTestHost.Check(comparison.MatchedEndpoints>=2&&comparison.ActualMaximumStepReduced,"actual same-document refinement distinguishes real reduced intervals from requested-step-only changes");
        }
        private static void Close(double actual,double expected,double tolerance,string label) => SelfTestHost.Check(Math.Abs(actual-expected)<=tolerance,label);
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            SelfTestHost.Check(rejected,"unsupported/incomplete relay physics is refused rather than silently replaced by the older logical fixture");
        }
    }
}
