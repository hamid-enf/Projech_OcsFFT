using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class OpticalCouplerTests
    {
        // Authored and registered only. NotRun in this source-only round.
        public static void Construction()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit optical model test assumption; not manufacturer validation");
            const double cap=1e-6,allowance=cap*1e-10;
            var roundedStep=new OpticalCouplerSupportRow("step","s",1,cap,Math.BitIncrement(cap),0,cap,allowance);
            Check(roundedStep.Margin<0&&roundedStep.Inside,"raw negative step-roundoff margin remains visible while matching acceptance allowance");
            Check(!new OpticalCouplerSupportRow("step","s",1,cap,cap+2*allowance,0,cap,allowance).Inside,"step beyond disclosed allowance still fails support review");
            Check(!new OpticalCouplerSupportRow("optical-energy","J",1,cap,-double.Epsilon,0,1).Inside,"physical support rows retain exact lower limits");
            var model=OpticalCouplerModel.Educational();
            string json=OpticalCouplerJson.Write(model);
            Check(OpticalCouplerJson.Write(OpticalCouplerJson.Read(json))==json,"complete attributed optical model round trip");
            Check(model.EmittedWatts(-1,298.15)==0,"reverse leakage never emits invented light");
            Check(model.EmittedWatts(1.5,298.15)>0,"positive forward semiconductor work emits explicit fraction");
            Check(model.OutputSiemens(1e-9,298.15)>model.OutputSiemens(0,298.15),"actual optical inventory controls finite output conductance");
            Check(Math.Abs(model.AbsorbedWatts(1e-9)+model.EscapedWatts(1e-9)-1e-9/model.V("opticalSeconds"))<1e-12,"optical drain partitions exactly into absorbed and escaped power");
            Reject(()=>model.With("maximumStep",model.V("opticalSeconds")*2,evidence));
            Reject(()=>model.With("initialOpticalJoules",model.V("maximumOpticalJoules")*2,evidence));
            Reject(()=>OpticalCouplerJson.Read(json.Replace("\"Version\": 1","\"Version\": 1, \"Version\": 1")));
            foreach(var experiment in Enum.GetValues<OpticalCouplerExperiment>())
            {
                var design=OpticalCouplerDesign.Educational(experiment);
                string encoded=OpticalCouplerDesignJson.Write(design);
                Check(OpticalCouplerDesignJson.Write(OpticalCouplerDesignJson.Read(encoded))==encoded,"complete independent optical recipe round trip");
                var graph=OpticalCouplerRecipes.Create(design);
                var device=graph.Components.Single(p=>p.Analog?.OpticalCoupler!=null);
                Check(device.Analog.Package.Pins.Count==4,"independent fixed four-pin inventory");
                Check(new OpticalCouplerPackageReview(graph,device.Id).MinimumEndpointGap>0,"explicit educational terminal endpoints distinct");
                Check(device.Node("K")!=device.Node("E"),"independent input/output return nodes retained");
                string actual=PhysicalAssemblyJson.Write(graph);
                Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(actual))==actual,"actual sources fields package and optical law round trip");
                string analog=AssemblyAnalogJson.Write(device.Analog);
                Reject(()=>AssemblyAnalogJson.Read(analog.Replace("\"Version\": 8","\"Version\": 7")));
                var changed=OpticalCouplerEdits.Coefficient(graph,device.Id,"radiantFraction",.3,evidence);
                Check(changed.Components.Single(p=>p.Id==device.Id).Analog.OpticalCoupler.V("radiantFraction")==.3,"actual optical coefficient edited atomically");
                Check(device.Analog.OpticalCoupler.V("radiantFraction")==.2,"original independent model immutable");
                Check(new OpticalCouplerTopologyReview(graph,device.Id).HasExternalConductiveReturnPath,"actual finite barrier-offset-source path is not silently treated as ideal isolation");
                var inventory=new OpticalCouplerInitialInventory(graph,device.Id);
                Check(inventory.OpticalJoules==design.Model.V("initialOpticalJoules"),"explicit initial optical inventory not replaced by a power receipt");
            }
            var cascade=OpticalCouplerCascadeDesign.Educational();
            string cascadeJson=OpticalCouplerCascadeJson.Write(cascade);
            Check(OpticalCouplerCascadeJson.Write(OpticalCouplerCascadeJson.Read(cascadeJson))==cascadeJson,"two complete independent stage assumptions retained");
            var network=OpticalCouplerCascade.Create(cascade);
            Check(network.Components.Count(p=>p.Analog?.OpticalCoupler!=null)==2,"two independent optical/thermal state sets");
            Check(!network.Components.Any(p=>p.Id=="second.led-source"),"no independent second LED energy source hidden in cascade");
            var feed=network.Components.Single(p=>p.Id=="second.led-limit");
            Check(feed.Node("P")==network.Components.Single(p=>p.Id=="first.optical-link").Node("C"),"actual first collector loads second LED through real resistor");
        }
        public static void RetainedTrajectory()
        {
            var graph=OpticalCouplerRecipes.Create(OpticalCouplerDesign.Educational());
            var run=PhysicalAssemblyRun.Solve(graph);
            Check(run.IsComplete,"actual educational optical trajectory complete");
            var history=new OpticalCouplerHistory(run,"optical-link");
            Check(history.Intervals.Max(p=>p.MaximumPinResidual)<1e-5,"independent four-pin conduction/displacement reconstruction");
            Check(history.Intervals.Max(p=>Math.Abs(p.OpticalClosure))<1e-10,"explicit optical reservoir energy balance");
            Check(history.Intervals.Max(p=>Math.Abs(p.CombinedClosure))<1e-6,"actual electrical optical thermal combined work balance");
            var support=new OpticalCouplerSupportReview(run,"optical-link");
            Check(support.AllInside,"actual declared support margins: "+support.Describe());
            Check(new OpticalCouplerBarrierReview(run,"optical-link").MaximumSideCurrentResidual<1e-5,"separate-side currents include actual barrier leakage/displacement");
            Check(new OpticalCouplerClockReview(run).CapViolations==0,"common actual optical step support");
            Check(Math.Abs(new OpticalCouplerNetworkReview(run).Closure)<1e-5,"actual all-source network energy balance");
            var response=new OpticalCouplerLocalResponse(run,"optical-link",run.Samples.Count-1,1000);
            Check(response.MaximumRowSum<1e-8&&response.MaximumColumnSum<1e-8,"separate local four-port gauge/KCL matrix");
            Check(new OpticalCouplerPowerPartition(run,"optical-link").MaximumLedResidualIdentity<1e-8,"independent LED power-partition residual identity");
        }
        private static void Check(bool value,string message)
        {
            if(!value) throw new InvalidOperationException(message);
        }
        private static void Reject(Action action)
        {
            try {action();}
            catch(ArgumentException) {return;}
            throw new InvalidOperationException("Incomplete or unsupported independent optical assumptions accepted.");
        }
    }
}
