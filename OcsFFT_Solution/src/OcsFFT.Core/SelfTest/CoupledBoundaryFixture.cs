using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core
{
    internal static class CoupledBoundaryFixture
    {
        internal static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Unrun retained coupled construction boundary witness");
        internal static void Check(bool condition,string name) => SelfTestHost.Check(condition,"coupled boundary: "+name);
        internal static void Reject(Action action,string name) => SelfTestHost.CheckThrows<ArgumentException>(action,"coupled refusal: "+name);
        internal static void Near(double actual,double expected,string name) => Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-12,name);
        internal static IsolatedFamilyPackage Package(CoupledDeviceFamily family=CoupledDeviceFamily.Relay) => IsolatedFamilyPackage.Educational(family);
        internal static IsolatedFamilyPackage Copy(IsolatedFamilyPackage p,IEnumerable<IsolatedPackagePin> pins)
        {
            return new IsolatedFamilyPackage(p.Id,p.Family,p.Style,p.Length,p.Width,p.Height,p.LeadDiameter,p.MotionClearance,pins,p.Provenance);
        }
        internal static RelayConstruction Relay(IEnumerable<ParameterSpec> values=null) => new RelayConstruction("fixture.relay",values??RelayConstruction.Educational().Parameters);
        internal static TransformerConstruction Transformer(int count=2)
        {
            return TransformerPresets.Create(count==2?"transformer.power.educational":"transformer.audio.educational");
        }
        internal static TransformerConstruction Rebuild(TransformerConstruction p,IEnumerable<ParameterSpec> values)
        {
            return new TransformerConstruction(p.Id,p.Style,p.WindingCount,values);
        }
        internal static MatedConnectorConstruction Connector(IEnumerable<ConnectorPath> paths=null)
        {
            return new MatedConnectorConstruction("fixture.connector",InstrumentedInputs.Educational(MatedConnectorConstruction.Rules),paths??MatedConnectorConstruction.EducationalPaths(2));
        }
        internal static CoupledFamilyExperiment Experiment(CoupledDeviceFamily family=CoupledDeviceFamily.Relay) => CoupledFamilyExperiment.Educational(family);
        internal static CoupledFamilyExperiment Rebuild(CoupledFamilyExperiment p,IEnumerable<ParameterSpec> model=null,IEnumerable<ParameterSpec> fixture=null)
        {
            return new CoupledFamilyExperiment(p.Id,p.Family,model??p.ModelInputs,fixture??p.FixtureInputs,p.Package,p.Dielectrics,p.RelayContacts);
        }
        internal static ParameterSpec Support(ParameterSpec p,double? low=null,double? high=null)
        {
            var result=p.Clone();
            result.Validity=new ValidityRange("retained support axis","fixture unit",low,high);
            return result;
        }
        internal static JsonObject CoupledRecord(CoupledFamilyExperiment p=null) => JsonNode.Parse(CoupledFamilyJson.Write(p??Experiment())).AsObject();
        internal static JsonObject TransformerRecord(TransformerConstruction p=null) => JsonNode.Parse(TransformerConstructionJson.Write(p??Transformer())).AsObject();
        internal static JsonObject ModelRow(JsonObject root,int index=0) => root["model"].AsArray()[index].AsObject();
        internal static JsonObject FixtureRow(JsonObject root,int index=0) => root["fixture"].AsArray()[index].AsObject();
        internal static JsonObject TransformerRow(JsonObject root,int index=0) => root["Parameters"].AsArray()[index].AsObject();
        internal static void CheckSupport(ParameterSpec p,double? low,double? high,string name)
        {
            Check(p.Validity!=null,name+" exists");
            Check(p.Validity.Quantity=="retained support axis",name+" retains quantity");
            Check(p.Validity.Unit=="fixture unit",name+" retains unit");
            Check(p.Validity.Min==low,name+" retains lower bound");
            Check(p.Validity.Max==high,name+" retains upper bound");
        }
        internal static SwitchPackagePin SwitchPin(int i)
        {
            double x=(i%17-8)*.002,y=(i/17-3.5)*.002;
            return new SwitchPackagePin("p"+i,new SwitchPoint(x,y,-.01),new SwitchPoint(x,y,-.02),.0005);
        }
        internal static SwitchPackageModel Switch(IEnumerable<SwitchPackagePin> pins=null)
        {
            return new SwitchPackageModel("fixture.switch",SwitchPackageStyle.Toggle,SwitchBodyMaterial.Polymer,.05,.05,.02,.01,.01,.01,.5,
                pins??new[] {SwitchPin(0),SwitchPin(1)},Evidence);
        }
    }
}
