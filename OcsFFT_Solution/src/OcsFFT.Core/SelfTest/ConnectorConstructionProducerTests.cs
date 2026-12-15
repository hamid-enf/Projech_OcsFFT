using System;
using System.Linq;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ConnectorConstructionProducerTests
    {
        public static void Run()
        {
            Exact();
            Maximum();
            Excess();
            Infinite();
            OnePass();
            Throwing();
            Null();
            Empty();
            NullRow();
            Duplicate();
            CaseDistinct();
            CallerArray();
            CallerList();
            ReadOnly();
            ModelPreflight();
            PathIndependent();
            PerPathAttribution();
            DefaultPaths();
            EducationalBounds();
            PackageBinding();
            FitRejectsMissingPath();
            Recovery();
        }
        private static ConnectorPath Path(int i) => new ConnectorPath("P"+(i+1),.01+i*.001,.005,.02,.01,Evidence);
        private static MatedConnectorConstruction Build(IEnumerable<ConnectorPath> paths) => new MatedConnectorConstruction("fixture.connector",InstrumentedInputs.Educational(MatedConnectorConstruction.Rules),paths);
        private static void Exact()
        {
            var p=Build(new[] {Path(0),Path(1)});
            Check(p.Paths.Count==2,"exact connector paths accepted");
            Check(p.Paths[0].Id=="P1","first explicit path retained");
            Check(p.Paths[1].Id=="P2","last explicit path retained");
            Check(p.Inputs.Id=="fixture.connector","independent law identity retained");
        }
        private static void Maximum()
        {
            var p=Build(Enumerable.Range(0,16).Select(Path));
            Check(p.Paths.Count==16,"maximum electrical connector paths accepted");
            Check(p.Paths[15].Id=="P16","maximum connector last path retained");
            Near(p.Paths[15].ContactOhms,.025,"maximum connector independent contact coefficient retained");
            Check(p.Paths[0].ContactOhms==.01,"maximum connector first coefficient not overwritten");
        }
        private static void Excess()
        {
            var input=new PackageBoundaryFixture.Producer<ConnectorPath>(Path,100);
            Reject(()=>Build(input),"connector 17th path refused before full materialization");
            Check(input.Reads==17,"connector stops at first excess path");
            Check(input.Enumerations==1,"oversized connector producer consumed once");
            Check(input.Disposed,"oversized connector producer disposed");
        }
        private static void Infinite()
        {
            var input=new PackageBoundaryFixture.Producer<ConnectorPath>(i=>Path(i%16));
            Reject(()=>Build(input),"infinite connector path source bounded");
            Check(input.Reads==17,"infinite connector source stops at path budget plus one");
            Check(input.Disposed,"infinite connector producer disposed");
        }
        private static void OnePass()
        {
            var input=new PackageBoundaryFixture.Producer<ConnectorPath>(Path,2);
            var p=Build(input);
            Check(p.Paths.Count==2,"one-pass connector source accepted");
            Check(input.Reads==2,"one-pass connector exact item count");
            Check(input.Enumerations==1,"connector source not reopened during validation");
            Check(input.Disposed,"successful connector producer disposed");
        }
        private static void Throwing()
        {
            var input=new PackageBoundaryFixture.Producer<ConnectorPath>(Path,2) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Build(input),"connector producer failure propagates without partial adoption");
            Check(input.Reads==2,"connector source stops at exact failure");
            Check(input.Disposed,"failed connector producer disposed");
            Check(input.Enumerations==1,"failed connector producer not retried");
        }
        private static void Null()
        {
            Reject(()=>Build(null),"null connector source refused");
            Check(Connector().Paths.Count==2,"null source refusal cannot corrupt subsequent valid construction");
        }
        private static void Empty()
        {
            Reject(()=>Build(Array.Empty<ConnectorPath>()),"connector cannot have zero electrical paths");
            Check(Build(new[] {Path(0)}).Paths.Count==1,"single explicit path remains accepted");
        }
        private static void NullRow()
        {
            Reject(()=>Build(new[] {Path(0),null}),"null connector path refused");
            Reject(()=>Build(new[] {null,Path(1)}),"null connector head refused");
            Check(Connector().Paths.Count==2,"null row cannot create partial shared connector");
        }
        private static void Duplicate()
        {
            Reject(()=>Build(new[] {Path(0),Path(0)}),"duplicate connector path identity refused");
            Check(Connector().Paths.Select(p=>p.Id).Distinct().Count()==2,"later valid connector identities distinct");
        }
        private static void CaseDistinct()
        {
            var a=new ConnectorPath("P",.01,.005,.02,.01,Evidence);
            var b=new ConnectorPath("p",.02,.005,.02,.01,Evidence);
            var p=Build(new[] {a,b});
            Check(p.Paths.Count==2,"case-distinct actual path identities retain ordinal semantics");
            Check(p.Paths[0].ContactOhms==.01,"uppercase path retains independent coefficient");
            Check(p.Paths[1].ContactOhms==.02,"lowercase path retains independent coefficient");
            Reject(()=>InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,2).RequireConnectorFit(p),"physical binding still requires explicit Pn order rather than arbitrary aliases");
        }
        private static void CallerArray()
        {
            var paths=new[] {Path(0),Path(1)};
            var p=Build(paths);
            paths[0]=null;
            Check(p.Paths[0]!=null,"caller array cannot null retained path");
            Check(p.Paths[0].Id=="P1","caller array cannot rename retained path");
            Check(p.Paths.Count==2,"caller array cannot change path count");
        }
        private static void CallerList()
        {
            var paths=new List<ConnectorPath> {Path(0),Path(1)};
            var p=Build(paths);
            paths.Clear();
            Check(p.Paths.Count==2,"caller list clear cannot erase connector paths");
            Check(p.Paths[1].Id=="P2","caller list clear retains final explicit path");
        }
        private static void ReadOnly()
        {
            var p=Connector();
            var paths=(IList<ConnectorPath>)p.Paths;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>paths.Clear(),"connector paths expose read-only snapshot");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>paths[0]=null,"connector path replacement externally refused");
            Check(p.Paths.Count==2,"failed external mutation preserves path inventory");
        }
        private static void ModelPreflight()
        {
            var input=new PackageBoundaryFixture.Producer<ConnectorPath>(Path);
            Reject(()=>new MatedConnectorConstruction("fixture.connector",Array.Empty<ParameterSpec>(),input),"invalid exact law inventory rejected before external paths");
            Check(input.Reads==0,"invalid model consumes no path item");
            Check(input.Enumerations==0,"invalid model does not open path source");
        }
        private static void PathIndependent()
        {
            var p=Build(new[] {Path(0),Path(1)});
            Check(p.Paths[0].ContactOhms!=p.Paths[1].ContactOhms,"bounded copy retains independent per-path contact coefficients");
            Check(p.Paths[0].LeadOhms==p.Paths[1].LeadOhms,"equal independent lead assumptions remain equal");
            Check(p.Paths[0].ThermalCapacity==.02,"thermal capacity not inferred from pin count");
            Check(p.Paths[0].AmbientConductance==.01,"ambient conductance not inferred from package body");
        }
        private static void PerPathAttribution()
        {
            var p=Build(new[] {Path(0)});
            Check(ReferenceEquals(p.Paths[0].Evidence,Evidence),"path retains exact immutable supplied attribution");
            Check(p.Paths[0].Evidence.Source==SourceKind.UserDefined,"path attribution not promoted to manufacturer qualification");
            Check(p.Paths[0].Evidence.Reference.Contains("Unrun"),"authored path remains explicitly unrun");
        }
        private static void DefaultPaths()
        {
            var paths=MatedConnectorConstruction.EducationalPaths(2);
            Check(paths.Count==2,"educational path factory keeps explicit cardinality");
            Check(paths[0].Id=="P1"&&paths[1].Id=="P2","educational path labels ordered for package binding");
            Check(paths[0].ContactOhms<paths[1].ContactOhms,"educational path coefficients remain independent not accidentally shared");
            Check(paths.All(p=>p.Evidence.Source==SourceKind.UserDefined),"educational path factory cannot claim measured source");
        }
        private static void EducationalBounds()
        {
            Reject(()=>MatedConnectorConstruction.EducationalPaths(0),"zero educational paths refused");
            Reject(()=>MatedConnectorConstruction.EducationalPaths(17),"17 educational paths refused");
            Reject(()=>MatedConnectorConstruction.EducationalPaths(int.MinValue),"negative huge educational paths refused");
            Check(MatedConnectorConstruction.EducationalPaths(16).Count==16,"maximum educational electrical paths retained");
        }
        private static void PackageBinding()
        {
            var p=Build(MatedConnectorConstruction.EducationalPaths(16));
            var body=InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,16);
            body.RequireConnectorFit(p);
            Check(body.Pins.Count==p.Paths.Count*2,"maximum actual electrical/physical connector inventory aligns");
            Check(body.MovingClearance>=p.Inputs["fullEngagement"],"separate body clearance contains insertion depth");
        }
        private static void FitRejectsMissingPath()
        {
            var p=Connector();
            var body=InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,1);
            Reject(()=>body.RequireConnectorFit(p),"one-path body cannot contain two independent electrical paths");
            Check(p.Paths.Count==2,"binding refusal cannot truncate electrical construction");
            Check(body.Pins.Count==2,"binding refusal cannot add physical pins implicitly");
        }
        private static void Recovery()
        {
            Reject(()=>Build(Array.Empty<ConnectorPath>()),"intermediate empty construction refused");
            var p=Connector();
            Check(p.Paths.Count==2,"valid construction remains available after path refusal");
            Check(p.Paths[0].Id=="P1","recovery retains declared first path");
            Check(p.Inputs["fullEngagement"]>p.Inputs["minimumEngagement"],"recovery retains strict insertion support ordering");
        }
    }
}
