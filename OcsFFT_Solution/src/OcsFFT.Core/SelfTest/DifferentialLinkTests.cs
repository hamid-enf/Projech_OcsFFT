using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class DifferentialLinkTests
    {
        // Authored only in this round: NotRun. No compilation/runtime claim.
        public static void Construction()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational differential link self-test assumption, not commercial qualification");
            var model=DifferentialLinkModel.Educational();
            string encoded=DifferentialLinkJson.Write(model);
            Check(DifferentialLinkJson.Write(DifferentialLinkJson.Read(encoded))==encoded,"complete attributed link model round trip");
            Check(model.ReceiverDecision(.1,false),"actual positive differential decision");
            Check(!model.ReceiverDecision(-.1,true),"actual negative differential decision");
            Check(model.ReceiverDecision(0,true)&&!model.ReceiverDecision(0,false),"receiver gray band holds state; no hidden failsafe bit");
            Check(model.DriverResistance(350)>model.DriverResistance(298.15),"declared positive active path temperature slope");
            Reject(()=>model.With("powerOn",model.V("powerOff"),evidence));
            Reject(()=>model.With("initialReceiver",.5,evidence));
            Reject(()=>DifferentialLinkJson.Read(encoded.Replace("\"Version\": 1","\"Version\": 1, \"Version\": 1")));
            foreach(var experiment in Enum.GetValues<DifferentialBusExperiment>())
            {
                var design=DifferentialBusDesign.Educational(experiment);
                string complete=DifferentialBusDesignJson.Write(design);
                Check(DifferentialBusDesignJson.Write(DifferentialBusDesignJson.Read(complete))==complete,"strict complete two-model bus design round trip");
                var graph=DifferentialBusRecipes.Create(design);
                Check(graph.Components.Count(p=>p.Analog?.DifferentialLink!=null)==2,"two independent actual link devices");
                Check(graph.Components.All(p=>p.Analog?.DifferentialLink==null||p.Analog.Package.Pins.Count==8),"independent eight-pin physical inventories");
                Check(graph.Components.Any(p=>p.Id=="conductor-a")&&graph.Components.Any(p=>p.Id=="conductor-b"),"actual external independent A/B line branches");
                string json=PhysicalAssemblyJson.Write(graph);
                Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(json))==json,"actual graph law wiring fields and body preserved");
                Check(new DifferentialLinkPackageReview(graph,"local-link").MinimumEndpointGap>0,"fixed educational lead endpoints distinct");
                var changed=DifferentialLinkEdits.Coefficient(graph,"local-link","driverOhms",15,evidence);
                Check(changed.Components.Single(p=>p.Id=="local-link").Analog.DifferentialLink.V("driverOhms")==15,"actual local law edited atomically");
                Check(graph.Components.Single(p=>p.Id=="local-link").Analog.DifferentialLink.V("driverOhms")==12,"prior actual graph unchanged");
                string analog=AssemblyAnalogJson.Write(graph.Components.Single(p=>p.Id=="local-link").Analog);
                Reject(()=>AssemblyAnalogJson.Read(analog.Replace("\"Version\": 7","\"Version\": 6")));
            }
            var memory=new Dictionary<string,double>();
            DifferentialLinkHybrid.Initialize(model,"test-link",memory);
            double Relative(string pin) => pin=="VDD"||pin=="DE"?5:pin=="A"?1:0;
            DifferentialLinkHybrid.Commit(model,"test-link",0,Relative,298.15,memory);
            Check(memory[DifferentialLinkHybrid.Key("test-link","pending")]==1,"actual differential candidate starts inertial delay");
            Check(memory[DifferentialLinkHybrid.Key("test-link","receiver")]==0,"receiver output bit not changed before due");
            DifferentialLinkHybrid.Commit(model,"test-link",model.V("receiverRise"),Relative,298.15,memory);
            Check(memory[DifferentialLinkHybrid.Key("test-link","receiver")]==1,"due candidate commits without forcing RO voltage");
            DifferentialLinkHybrid.Commit(model,"test-link",2*model.V("receiverRise"),Relative,430,memory);
            Check(memory[DifferentialLinkHybrid.Key("test-link","driver-enabled")]==0,"actual thermal shutdown gates driver paths");
        }
        public static void RetainedTrajectory()
        {
            var run=PhysicalAssemblyRun.Solve(DifferentialBusRecipes.Create(DifferentialBusDesign.Educational()));
            Check(run.IsComplete,"actual finite shared bus trajectory complete");
            foreach(string id in new[] {"local-link","remote-link"})
            {
                var history=new DifferentialLinkHistory(run,id);
                Check(history.MaximumCurrentResidual<1e-5,"independent actual all-pin reconstruction");
                Check(history.MaximumElectricalClosure<1e-7,"actual electrical work closure");
                Check(new DifferentialLinkDecisionAudit(run,id).Mismatches.Count==0,"independently reconstructed endpoint decisions");
                Check(new DifferentialLinkPortReview(run,id).MaximumInstantaneousPinSum<1e-5,"all-eight-pin KCL");
                var support=new DifferentialLinkSupportReview(run,id);
                Check(support.AllInside,"declared actual support margins: "+id+"; "+support.Describe());
                var frozen=new DifferentialLinkFrozenPorts(run,id,1,1000);
                Check(frozen.MaximumRowSum<1e-8&&frozen.MaximumColumnSum<1e-8,"separate frozen gauge/KCL matrix");
                Check(frozen.Excite(frozen.DifferentialExcitation(.001)).Sum(p=>p.AbsorbedPower.Real)>=-1e-12,"separate frozen passive electrical power");
            }
            Check(new DifferentialLinkClockReview(run).ActiveDueStraddles==0,"actual active receiver deadlines are grid boundaries");
            Check(Math.Abs(new DifferentialBusNetworkReview(run).Closure)<1e-5,"independent actual full-network work balance");
        }
        private static void Check(bool value,string message)
        {
            if(!value) throw new InvalidOperationException(message);
        }
        private static void Reject(Action action)
        {
            try {action();}
            catch(ArgumentException) {return;}
            throw new InvalidOperationException("Invalid or incomplete independent differential link assumptions were accepted.");
        }
    }
}
