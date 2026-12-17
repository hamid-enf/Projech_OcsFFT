using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class ExternalAuditAtomicityTests
    {
        internal static void Run()
        {
            var graph=new CircuitGraph();
            var editor=new LabEditor(graph);
            var owner=new ComponentInstanceId("audit.part");
            var pin=PinId.Of(owner,"P");
            var ground=new NetId("audit.ground");
            var target=new NetId("audit.target");
            graph.AddNet(ground,true);
            graph.AddNet(target,false);
            editor.Place(owner,new ComponentDefinitionId("resistor"),"R1",
                new[]{new PinDefinition("P",PinElectricalType.Passive,1)});
            graph.Connect(pin,ground);
            foreach(var absent in new[]{default(NetId),new NetId("missing")})
            {
                var result=editor.Rewire(pin,absent);
                SelfTestHost.Check(!result.Ok,"audit: missing rewire destination refused");
                SelfTestHost.Check(graph.NetOf(pin)==ground,"audit: refused rewire retains original connection");
                SelfTestHost.Check(graph.PinsOn(ground).Length==1,"audit: refused rewire retains reverse pin inventory");
            }
            var bad=new ComponentInstanceId("audit.invalid");
            var placed=editor.Place(bad,new ComponentDefinitionId("resistor"),"R2",
                new[]{new PinDefinition("P",(PinElectricalType)777,1)});
            SelfTestHost.Check(!placed.Ok&&graph.Component(bad)==null,"audit: invalid pin type cannot leave partial component");
            SelfTestHost.Check(editor.MergeNets(ground,target).Ok,"audit: ground net merge accepted");
            SelfTestHost.Check(graph.Ground.Id==target&&!graph.Net(ground).IsGround,
                "audit: surviving merged net owns the reference flag");
            SelfTestHost.Check(graph.NetOf(pin)==target,"audit: ground merge preserves terminal membership");
            var project=new LabProject {Title="Audit title retained",Graph=graph};
            project.Placements.Set(owner,new Placement(.2,-.2,.03,0));
            string json=project.ToJson();
            var reopened=LabProject.FromJson(json);
            SelfTestHost.Check(reopened.Ok&&reopened.Project.Title==project.Title,"audit: explicit document title roundtrips");
            var numberField=new System.Text.RegularExpressions.Regex("(\"number\"\\s*:\\s*)1(?=\\s*[,}])");
            foreach(string badNumber in new[]{"1.5","0","-1","2147483648","1e20"})
            {
                string corrupt=numberField.Replace(json,m=>m.Groups[1].Value+badNumber,1);
                SelfTestHost.Check(corrupt!=json,"audit: malformed pin fixture replaces actual serialized number");
                SelfTestHost.Check(!LabProject.FromJson(corrupt).Ok,"audit: fractional or out-of-range pin number refused: "+badNumber);
            }
            var history=new SendHistory(0);
            history.Add("one");history.Add("two");
            SelfTestHost.Check(history.Count==0&&history.NavigateUp()==null,"audit: zero history means no retained commands");
            history.Limit=3;
            history.Add("one");history.Add("two");history.Add("three");
            history.Limit=1;
            SelfTestHost.Check(history.Count==1&&history.NavigateUp()=="three","audit: reducing limit prunes immediately and resets cursor");
            history.Limit=0;
            SelfTestHost.Check(history.Count==0&&history.NavigateUp()==null,"audit: disabling history clears already retained commands");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>history.Limit=-1,"audit: negative history limit refused");
        }
    }
}
