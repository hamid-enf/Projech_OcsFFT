using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal sealed class JumperLifecycleFixture
    {
        internal readonly BreadboardWorkspace Workspace=BreadboardWorkspace.CreateDefault(null);
        internal readonly BreadboardSeatMap Seats=new BreadboardSeatMap();
        internal BreadboardInstance Board => Workspace.Boards[0];
        internal JumperEditContext Context => new JumperEditContext(Workspace,Seats);
        internal const string Id="fixture.jumper";
        internal static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Authored unrun jumper lifecycle fixture");
        internal JumperLifecycleFixture(bool conductor=true,bool exact=true)
        {
            Workspace.AddJumper(Wire(Id,0,1,conductor,exact));
        }
        internal BreadboardContactLocation Hole(int strip,int position=0)
        {
            var s=Board.Definition.Strips[strip];
            return new BreadboardContactLocation(Board.Id,new NetId(s.Id),position,s.Kind);
        }
        internal BreadboardJumper Wire(string id,int start,int end,bool conductor=true,bool exact=true)
        {
            return new BreadboardJumper(id,Hole(start),Hole(end),JumperRole.Signal,"#1234AB",
                ParameterSpec.Exact("R","ohm",.02,Evidence),
                new[] {new WireRoutePoint(-.01,0,.01),new WireRoutePoint(.01,.01,.02)},
                conductor?JumperConductorModel.Estimate(false,.1,.0005,1e-7):null,exact);
        }
        internal BreadboardJumper Current(string id=Id) => JumperEditValue.Find(Workspace,id);
        internal BreadboardJumper Moved(string id=Id)
        {
            return JumperBendOperations.Replace(Current(id),0,new WireRoutePoint(-.02,.01,.015));
        }
        internal JumperEditChange Change(string reason="authored geometry")
        {
            return new JumperEditChange(Context,Current(),Moved(),reason);
        }
        internal BreadboardJumper Peer()
        {
            var wire=Wire("fixture.peer",2,3);
            Workspace.AddJumper(wire);
            return wire;
        }
        internal static void Check(bool condition,string name) => SelfTestHost.Check(condition,"jumper lifecycle: "+name);
        internal static void Same(BreadboardJumper actual,BreadboardJumper expected,string name)
        {
            Check(JumperEditValue.Same(actual,expected),name);
        }
        internal static void RejectArgument(Action action,string name) => SelfTestHost.CheckThrows<ArgumentException>(action,"jumper boundary: "+name);
        internal static void RejectState(Action action,string name) => SelfTestHost.CheckThrows<InvalidOperationException>(action,"jumper state: "+name);
        internal static void Near(double actual,double expected,string name)
        {
            Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-10,name);
        }
        internal static bool RangeSame(ValidityRange a,ValidityRange b)
        {
            if(a==null||b==null) return a==b;
            return a.Quantity==b.Quantity&&a.Unit==b.Unit&&a.Min==b.Min&&a.Max==b.Max;
        }
        internal static string DraftText(JumperGeometryDraft draft,string newline="\n")
        {
            return JumperGeometryText.Format(draft).Replace("\r\n","\n").Replace("\n",newline);
        }
    }
}
