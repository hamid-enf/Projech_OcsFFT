using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchBoundaryFixture
    {
        internal static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Unrun switch lifecycle boundary witness");
        internal static void Check(bool value,string name) => SelfTestHost.Check(value,"switch boundary: "+name);
        internal static void Reject(Action action,string name) => SelfTestHost.CheckThrows<ArgumentException>(action,"switch refusal: "+name);
        internal static void Near(double a,double b,string name) => Check(double.IsFinite(a)&&Math.Abs(a-b)<1e-12,name);
        internal static SwitchEducationalAssembly Assembly(SwitchPackageStyle style=SwitchPackageStyle.Toggle,int poles=1,int positions=2,ContactSwitchAction? action=null)
        {
            return SwitchEducationalFactory.Create(style,poles,positions,actionOverride:action);
        }
        internal static ContactSwitchModel Model() => Assembly().Electrical;
        internal static Dictionary<string,ParameterSpec> Inputs(ContactSwitchModel model=null)
        {
            return (model??Model()).Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
        }
        internal static ContactSwitchModel Rebuild(ContactSwitchModel model,IEnumerable<SwitchContactRoute> routes=null,IDictionary<string,ParameterSpec> values=null)
        {
            return new ContactSwitchModel(model.Id,model.Action,model.Transfer,model.PoleCount,model.PositionCount,model.RestPosition,routes??model.Routes,values??Inputs(model));
        }
        internal static SwitchContactRoute Route(int index=0,IEnumerable<int> positions=null)
        {
            return new SwitchContactRoute("route."+index,0,index,"common","throw."+index,positions??new[] {index%2});
        }
        internal static SwitchActuationCommand Command(int i,int position=0)
        {
            return new SwitchActuationCommand("command."+i,.02+i*.02,SwitchCommandKind.Select,position);
        }
        internal static SwitchActuationPlan Plan(ContactSwitchModel model=null,IEnumerable<SwitchActuationCommand> commands=null,SwitchBouncePattern bounce=null)
        {
            return new SwitchActuationPlan(model??Model(),bounce??new SwitchBouncePattern(Array.Empty<double>()),commands??new[] {Command(0,1),Command(1,0)});
        }
        internal static SwitchExperimentDocument Document(SwitchEducationalAssembly assembly=null,IEnumerable<SwitchActuationCommand> commands=null)
        {
            var a=assembly??Assembly();
            var plan=new SwitchActuationPlan(a.Electrical,a.Bounce,commands??SwitchEducationalFactory.ExampleCommands(a.Electrical));
            var settings=new SwitchExperimentSettings(SwitchExperimentLoad.ResistorCapacitor,5,1,100,.000001,100000,25,.0001,.5,IntegrationMethod.BackwardEuler);
            return new SwitchExperimentDocument(a,plan,settings);
        }
        internal static JsonObject Record(SwitchExperimentDocument document=null) => JsonNode.Parse((document??Document()).ToJson()).AsObject();
        internal static JsonObject Electrical(JsonObject root) => root["electrical"].AsObject();
        internal static JsonObject Setting(JsonObject root,string key="closedResistance") => Electrical(root)["settings"].AsObject()[key].AsObject();
        internal static JsonObject Physical(JsonObject root) => root["physical"].AsObject();
        internal static JsonObject Pin(JsonObject root,int i=0) => Physical(root)["pins"].AsArray()[i].AsObject();
        internal static JsonObject Row(JsonObject root,int i=0) => Electrical(root)["routes"].AsArray()[i].AsObject();
        internal static void Refuse(JsonObject root,string name)
        {
            string before=root.ToJsonString();
            Reject(()=>SwitchExperimentDocument.FromJson(before),name);
            Check(root.ToJsonString()==before,"failed import cannot sanitize caller JSON");
        }
        internal static SwitchExperimentDocument Supported(double? low=null,double? high=null,string quantity="retained axis",string unit="retained unit")
        {
            var a=Assembly();
            var values=Inputs(a.Electrical);
            values["closedResistance"].Validity=new ValidityRange(quantity,unit,low,high);
            var model=Rebuild(a.Electrical,values:values);
            return Document(new SwitchEducationalAssembly(model,a.Physical,a.Bounce));
        }
        internal static void CheckSupport(ParameterSpec p,double? low,double? high)
        {
            Check(p.Validity!=null,"explicit switch support exists");
            Check(p.Validity.Quantity=="retained axis","switch support quantity retained");
            Check(p.Validity.Unit=="retained unit","switch support unit retained");
            Check(p.Validity.Min==low,"switch lower support retained");
            Check(p.Validity.Max==high,"switch upper support retained");
        }
    }
}
