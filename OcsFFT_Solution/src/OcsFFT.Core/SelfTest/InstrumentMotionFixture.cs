using System;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentMotionFixture
    {
        internal const string Scope="$scope";
        internal const string Supply="$supply";
        internal const string Generator="$generator";
        internal static readonly string[] Instruments={Supply,Generator,Scope};
        internal static void Check(bool value,string detail)=>SelfTestHost.Check(value,"instrument motion: "+detail);
        internal static void Near(double actual,double expected,string detail)=>Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-10,detail);
        internal static void Bad(Action action,string detail)=>SelfTestHost.CheckThrows<ArgumentException>(action,"instrument motion: "+detail);
        internal static void Closed(Action action,string detail)=>SelfTestHost.CheckThrows<InvalidOperationException>(action,"instrument motion: "+detail);
        internal static LabProject Source()
        {
            var source=new LabProject();
            source.Title="Instrument movement regression document";
            source.State=new StateSnapshot();
            source.State.Set(new StateVariableId("saved.capacitor.voltage"),.75);
            source.State.ModelVersions["capacitor.ceramic"]=1;
            return ProjectPhysicalEdits.Copy(source);
        }
        internal static WorkbenchProjectionFrame Frame(double elevation=1.035)
        {
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,elevation),
                new ExteriorPoint(0,0,-1),new ExteriorPoint(0,1,0),90,800,600,out var frame),"instrument top-down frame available");
            return frame;
        }
        internal static BenchInstrumentDragSession Drag(LabProject source,string id=Scope)
        {
            return new BenchInstrumentDragSession(source,id,Frame(),400,300);
        }
        internal static bool Move(BenchInstrumentDragSession drag,LabProject baseline,double x,double y)
        {
            // Camera is one metre above the .035 m plane, at horizontal 90 FOV.
            double px=400+(x-baseline.InstrumentLayout.X(drag.Instrument))*400;
            double py=300-(y-baseline.InstrumentLayout.Y(drag.Instrument))*400;
            return drag.Propose(Frame(),px,py);
        }
        internal static bool MoveClear(BenchInstrumentDragSession drag,LabProject baseline)
        {
            return Move(drag,baseline,baseline.InstrumentLayout.X(drag.Instrument),.4);
        }
        internal static void Same(LabProject actual,LabProject expected,string detail)
        {
            Check(ProjectPublicationPlan.Encode(actual)==ProjectPublicationPlan.Encode(expected),detail);
        }
        internal static void Layout(BenchInstrumentLayout actual,BenchInstrumentLayout expected,string detail)
        {
            Check(actual.ToJson()==expected.ToJson(),detail);
        }
        internal static void OnlyLayout(ProjectPublicationPlan plan,string detail)
        {
            plan.InspectChanges().RequireOnlySections(new[] {"instrumentLayout"});
            using(var before=JsonDocument.Parse(plan.Before().ToJson()))
            using(var after=JsonDocument.Parse(plan.After().ToJson()))
            {
                foreach(var property in before.RootElement.EnumerateObject())
                    if(property.Name!="instrumentLayout")
                        Check(after.RootElement.GetProperty(property.Name).GetRawText()==property.Value.GetRawText(),detail+" preserves "+property.Name);
            }
        }
        internal static ProjectPublicationReceipt Apply(ProjectPublicationJournal journal,PublicationFixture.Workspace workspace,string id=Scope,double y=.4)
        {
            return journal.Apply("Move instrument body",workspace.Read(),
                p=>BenchInstrumentMotion.MoveTo(p,id,p.InstrumentLayout.X(id),y).After(),workspace.Read,workspace.Publish);
        }
    }
}
