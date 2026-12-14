using System;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class DielectricPackageTests
    {
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Explicit independent dielectric contract fixture; not manufacturer calibration");
        public static void Run()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>())
            {
                var original=CoupledFamilyExperiment.Educational(family);
                var pins=original.Package.Pins;
                var path=DielectricEducationalConstruction.Create(original.Package,"test-path",pins[0].Id,pins[1].Id);
                var network=new DielectricPackageNetwork("test-network",new[] {path});
                var complete=new CoupledFamilyExperiment(original.Id,family,original.ModelInputs,original.FixtureInputs,original.Package,network);
                string json=CoupledFamilyJson.Write(complete);
                SelfTestHost.Check(CoupledFamilyJson.Write(CoupledFamilyJson.Read(json))==json,"coupled family package retains independent dielectric path/evidence through format two");
                SelfTestHost.Check(complete.Dielectrics.Paths[0].Value("initialPolarizationVolts")==0,"independent absorption initialization is explicit, not copied from a terminal voltage");
                Reject(()=>complete.Solve());
                Reject(()=>new DielectricPackageNetwork("duplicate",new[] {path,path}));
                Reject(()=>DielectricEducationalConstruction.Create(original.Package,"invalid",pins[0].Id,pins[0].Id));
                var leaked=path.WithLeakage(ParameterSpec.Exact("leakageResistance","ohm",1e12,Evidence).ValidWithin(1e11,1e13));
                SelfTestHost.Check(leaked.LeakageResistance.Validity.Min==1e11&&leaked.LeakageResistance.Validity.Max==1e13,"optional original leakage retains its original scalar validity endpoints independently");
                var leakedJson=DielectricNetworkJson.Write(network.Replace(leaked));
                SelfTestHost.Check(DielectricNetworkJson.Read(leakedJson).Paths[0].LeakageResistance.Validity.Min==1e11,"optional leakage validity survives complete strict network roundtrip");
                Reject(()=>path.With("maximumKelvin",path.Value("minimumKelvin"),Evidence));
                Reject(()=>path.With("initialPolarizationVolts",path.Value("maximumVolts")+1,Evidence));
                SelfTestHost.Check(!path.HasRetainedConductiveLeakage&&path.LeakageResistance==null,"absent conductive leakage remains Unknown/not retained rather than a fabricated infinite resistor");
                var bad=JsonNode.Parse(DielectricNetworkJson.Write(network));
                bad["paths"][0]["coefficients"][0].AsObject().Remove("value");
                Reject(()=>DielectricNetworkJson.Read(bad.ToJsonString()));
                var oldJson=CoupledFamilyJson.Write(original);
                SelfTestHost.Check(!oldJson.Contains("dielectricNetwork"),"original format-one canonical records do not gain an unrequested null extension field");
            }
            var document=DielectricAssemblyRecipes.OptocouplerCommonMode();
            var run=PhysicalAssemblyRun.Solve(document);
            var history=new DielectricHistory(run,"opto","barrier");
            SelfTestHost.Check(history.Points[0].Interval==null&&!history.Points[0].HasInterval,"initial dielectric states have no invented current/work receipt");
            SelfTestHost.Check(history.Points.Count==run.Samples.Count,"all accepted dielectric endpoints remain represented");
            SelfTestHost.Check(Math.Abs(history.CombinedClosure)<1e-8,"actual added electrical field, thermal storage, ambient heat and BE defect close");
            var pathModel=run.Document.Components.Single(c=>c.Id=="opto").Coupled.Dielectrics.Paths.Single();
            var audit=new DielectricSupportAudit(run,"opto","barrier");
            SelfTestHost.Check(audit.OutsideCount==0,"actual accepted dielectric states remain within original declared support");
            SelfTestHost.Check(Math.Abs(audit.RelaxationContinuityResidual)<1e-12&&Math.Abs(audit.FastContinuityResidual)<1e-12,"independent absorption and fast displacement retain their separate charge continuity identities");
            var partition=new DielectricBoundaryHistory(run,"opto",new[] {"A","K"});
            SelfTestHost.Check(partition.CrossingPaths.SequenceEqual(new[] {"barrier"}),"explicit primary pin partition identifies the actual crossing path without inferring a barrier from package shape");
            SelfTestHost.Check(Math.Abs(partition.RetainedModelChargeClosure)<1e-12,"actual boundary displacement/absorption charge does not become a fictitious DC conductive transfer");
            SelfTestHost.Check(partition.Points[0].ActualCompleteBoundaryAmps==null,"initial boundary current remains unavailable");
            var local=new DielectricLocalResponse(run,"opto","barrier",run.Samples.Count-1,1000,false);
            double temperature=run.Samples.Last().State(run.Layout,run.Document.Components.Single(c=>c.Id=="opto"),pathModel.TemperatureKey);
            Complex s=new Complex(0,2*Math.PI*1000);
            Complex expected=s*pathModel.Value("fastCapacitance")+s*pathModel.Value("relaxationCapacitance")/(1+s*pathModel.RelaxationOhms(temperature)*pathModel.Value("relaxationCapacitance"));
            SelfTestHost.Check((local.Admittance-expected).Magnitude<1e-14,"isothermal local dielectric Y matches independently derived fast-C plus series-RC admittance");
            var dc=new DielectricLocalResponse(run,"opto","barrier",run.Samples.Count-1,0,false);
            SelfTestHost.Check(dc.Admittance.Magnitude<1e-15&&!dc.LeakageRetained,"no retained leakage means no invented DC dielectric admittance or insulation certificate");
            var ports=new DielectricNetworkPorts(run,"opto",run.Samples.Count-1,1000,false);
            foreach(string pin in ports.Pins)
                SelfTestHost.Check(ports.Pins.Aggregate(Complex.Zero,(sum,other)=>sum+ports.Admittance(pin,other)).Magnitude<1e-14,"added network port matrix has no unrequested ground admittance");
            var loaded=ports.Load(ports.Pins.Select(p=>new DielectricLocalTermination(p,50,p=="A"?Complex.One:Complex.Zero)));
            SelfTestHost.Check(Math.Abs(loaded.Closure)<1e-12&&loaded.MaximumKclResidual<1e-12,"explicit local added-network terminations close independent KCL and source/resistor/port power");
            var fine=PhysicalAssemblyRun.Solve(document,maximumStep:document.Step*.5);
            var comparison=new DielectricRefinementComparison(run,fine,"opto","barrier");
            SelfTestHost.Check(comparison.MatchedActualEndpoints>=2&&comparison.BothRunsComplete,"same-document actual refinement compares shared accepted endpoints without interpolation");
            var sweep=new DielectricFrequencySweep(run,"opto","barrier",run.Samples.Count-1,10,1e6,9);
            SelfTestHost.Check(sweep.Points.Count==9&&sweep.Points.First().Hertz==10&&sweep.Points.Last().Hertz==1e6,"local dielectric sweep preserves explicit finite range and count");
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            SelfTestHost.Check(rejected,"unsupported dielectric construction is refused before silently omitting physics");
        }
    }
}
