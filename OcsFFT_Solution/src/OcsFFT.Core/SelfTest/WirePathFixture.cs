using System;
using System.Collections.Generic;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathFixture
    {
        internal static readonly WireRouteId Id=new WireRouteId("board.route");
        internal static void Check(bool value,string detail)=>SelfTestHost.Check(value,"authored path: "+detail);
        internal static void Near(double a,double b,string detail)=>Check(double.IsFinite(a)&&Math.Abs(a-b)<1e-10,detail);
        internal static void Bad(Action action,string detail)=>SelfTestHost.CheckThrows<ArgumentException>(action,"authored path: "+detail);
        internal static void Closed(Action action,string detail)=>SelfTestHost.CheckThrows<InvalidOperationException>(action,"authored path: "+detail);
        internal static WireRoutePoint P(double x=0,double y=.03,double z=.01)=>new WireRoutePoint(x,y,z);
        internal static LabProject Source()=>BoardMotionFixture.WithRoute(BoardMotionFixture.Legacy());
        internal static WireRoute Route(LabProject source,WireRouteId? id=null)
        {
            Check(source.WireRoutes.TryGet(id??Id,out var route),"explicit fixture route exists");
            return route;
        }
        internal static LabProject Controls(params WireRoutePoint[] points)
        {
            var source=Source();
            source.WireRoutes.Set(Route(source).WithControlPoints(points));
            return ProjectPhysicalEdits.Copy(source);
        }
        internal static LabProject Poly(params WireRoutePoint[] points)
        {
            var source=Controls(points);
            source.WireRoutes.Set(Route(source).WithMode(WireRoutingMode.Polyline));
            return source;
        }
        internal static WirePathDraft Draft(LabProject source,WirePathEdit edit)=>WirePathDraft.Prepare(source,Id,edit);
        internal static WirePathSession Session(LabProject source=null)=>new WirePathSession(source??Source(),Id);
        internal static void Same(LabProject a,LabProject b,string detail)=>Check(ProjectPublicationPlan.Encode(a)==ProjectPublicationPlan.Encode(b),detail);
        internal static void Point(WireRoutePoint a,WireRoutePoint b,string detail)
        {
            Near(a.X,b.X,detail+" X");
            Near(a.Y,b.Y,detail+" Y");
            Near(a.Z,b.Z,detail+" Z");
        }
        internal static void Identity(WireRoute a,WireRoute b)
        {
            Check(a.Id==b.Id,"stable route identity preserved");
            Check(a.StartPin==b.StartPin,"named start terminal unchanged");
            Check(a.EndPin==b.EndPin,"named end terminal unchanged");
        }
        internal static void Sections(LabProject before,LabProject after)
        {
            using(var a=JsonDocument.Parse(before.ToJson()))
            using(var b=JsonDocument.Parse(after.ToJson()))
                foreach(var property in a.RootElement.EnumerateObject())
                    if(property.Name!="wireRoutes")
                        Check(property.Value.GetRawText()==b.RootElement.GetProperty(property.Name).GetRawText(),"route edit preserves serialized "+property.Name);
        }
        internal static ProjectPublicationReceipt Apply(ProjectPublicationJournal journal,PublicationFixture.Workspace workspace,WirePathEdit edit=null)
        {
            var source=workspace.Read();
            var plan=Draft(source,edit??WirePathEdit.Append(P())).Authorize(source);
            return journal.Apply(plan.Label,source,p=>plan.After(),workspace.Read,workspace.Publish);
        }
        internal static WirePathInspection Inspect(WireRoute route,WireRoutePoint? start=null,WireRoutePoint? end=null)
            =>WirePathInspection.Inspect(route,start??P(-.1,0,0),end??P(.1,0,0));
        internal static IEnumerable<WirePathEdit> TooMany()
        {
            for(int i=0;i<=WirePathDraft.MaximumInstructions;i++) yield return WirePathEdit.Clear();
        }
    }
}
