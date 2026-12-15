using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperConstructionBoundaryTests
    {
        public static void Run()
        {
            IdBoundaries();
            ContactBoundaries();
            RoleBoundaries();
            ColourGrammar();
            ResistanceUnits();
            ResistanceBounds();
            ExactZeroResistance();
            OptionalPath();
            ExplicitDirectPath();
            BendsCopied();
            BendBudget();
            BendProducerStopsEarly();
            BendProducerDisposedOnFailure();
            BendEnvelope();
            EstimatedWireIsExplicit();
            ConductorIsNotInferredFromPath();
        }
        private static BreadboardJumper Build(JumperLifecycleFixture f,string id=Id,ParameterSpec resistance=null,
            IEnumerable<WireRoutePoint> points=null,JumperRole role=JumperRole.Signal,string colour="#123ABC",bool exact=false)
        {
            return new BreadboardJumper(id,f.Hole(0),f.Hole(1),role,colour,
                resistance??ParameterSpec.Exact("R","ohm",.02,Evidence),points,null,exact);
        }
        private static void IdBoundaries()
        {
            var f=new JumperLifecycleFixture();
            foreach(string id in new[] {null,""," ","bad/id","bad id","bad\"id"})
                RejectArgument(()=>Build(f,id:id),"invalid stable jumper id refused");
            var dotted=Build(f,id:"owner.child-1_$");
            Check(dotted.Id=="owner.child-1_$","supported stable alphabet preserved");
            Check(dotted.Start.Equals(f.Hole(0)),"valid identity cannot alter contact");
        }
        private static void ContactBoundaries()
        {
            var f=new JumperLifecycleFixture();
            var r=ParameterSpec.Exact("R","ohm",.02,Evidence);
            RejectArgument(()=>new BreadboardJumper(Id,default(BreadboardContactLocation),f.Hole(1),JumperRole.Signal,"#000000",r),"empty start contact refused");
            RejectArgument(()=>new BreadboardJumper(Id,f.Hole(0),default(BreadboardContactLocation),JumperRole.Signal,"#000000",r),"empty end contact refused");
            RejectArgument(()=>new BreadboardJumper(Id,f.Hole(0),f.Hole(0),JumperRole.Signal,"#000000",r),"same physical hole cannot hold both ends");
            var other=new BreadboardContactLocation(new BoardId("other"),f.Hole(0).StripId,0,f.Hole(0).Kind);
            var cross=new BreadboardJumper(Id,f.Hole(0),other,JumperRole.Signal,"#000000",r);
            Check(cross.Start.BoardId!=cross.End.BoardId,"board identity distinguishes otherwise equal local contact labels");
        }
        private static void RoleBoundaries()
        {
            var f=new JumperLifecycleFixture();
            foreach(var role in Enum.GetValues<JumperRole>())
            {
                var wire=Build(f,role:role);
                Check(wire.Role==role,"all existing jumper roles retained");
                Check(wire.Resistance.Typ==.02,"role cannot impose source voltage or zero resistance");
                Check(wire.Conductor==null,"role cannot infer conductor geometry");
            }
            RejectArgument(()=>Build(f,role:(JumperRole)999),"unknown role refused");
            RejectArgument(()=>Build(f,role:(JumperRole)(-1)),"negative role refused");
        }
        private static void ColourGrammar()
        {
            foreach(string colour in new[] {null,"","123ABC","#123AB","#123ABCD","#123ABG","#12 456"," #123456"})
                RejectArgument(()=>BreadboardJumper.NormalizeColor(colour),"ambiguous RGB grammar refused");
            Check(BreadboardJumper.NormalizeColor("#abcdef")=="#ABCDEF","lowercase RGB normalized losslessly");
            Check(BreadboardJumper.NormalizeColor("#000000")=="#000000","black is visible RGB not transparent ARGB");
            Check(BreadboardJumper.NormalizeColor("#FFFFFF")=="#FFFFFF","white remains supported");
            var f=new JumperLifecycleFixture();
            Check(Build(f,colour:"#abcdef").ColorHex=="#ABCDEF","constructor applies canonical colour grammar");
            RejectArgument(()=>Build(f,colour:"#00123456"),"ARGB is not silently reinterpreted as jumper RGB");
        }
        private static void ResistanceUnits()
        {
            var f=new JumperLifecycleFixture();
            foreach(string unit in new[] {"V","H","m","ohms","Ohm",""})
                RejectArgument(()=>Build(f,resistance:ParameterSpec.Exact("R",unit,.02,Evidence)),"jumper resistance requires exact ohm dimension");
            var wire=Build(f,resistance:new ParameterSpec("measured","ohm",.01,.02,.03,Evidence));
            Check(wire.Resistance.Name=="measured","independent contact parameter name retained");
            Check(wire.Resistance.Min==.01&&wire.Resistance.Max==.03,"uncertainty endpoints retained");
        }
        private static void ResistanceBounds()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>Build(f,resistance:ParameterSpec.Exact("R","ohm",-.01,Evidence)),"negative wire resistance refused");
            RejectArgument(()=>Build(f,resistance:new ParameterSpec("R","ohm",-.01,.02,.03,Evidence)),"negative lower uncertainty bound refused");
            RejectArgument(()=>Build(f,resistance:new ParameterSpec("R","ohm",0,.02,double.PositiveInfinity,Evidence)),"infinite maximum bound refused");
            RejectArgument(()=>Build(f,resistance:new ParameterSpec("R","ohm",double.NaN,.02,.03,Evidence)),"NaN minimum bound refused");
            RejectArgument(()=>new BreadboardJumper(Id,f.Hole(0),f.Hole(1),JumperRole.Signal,"#123456",null),"missing resistance is not guessed");
        }
        private static void ExactZeroResistance()
        {
            var f=new JumperLifecycleFixture();
            var wire=Build(f,resistance:ParameterSpec.Exact("R","ohm",0,Evidence));
            Check(wire.Resistance.Min==0&&wire.Resistance.Typ==0&&wire.Resistance.Max==0,"established explicit zero resistance remains representable");
            Check(wire.Conductor==null,"zero resistance does not synthesize geometric conductor");
            Check(wire.Start.Equals(f.Hole(0)),"zero resistance cannot silently merge physical contact identities");
        }
        private static void OptionalPath()
        {
            var f=new JumperLifecycleFixture();
            var wire=Build(f);
            Check(wire.Bends.Count==0,"null controls retain automatic path semantics");
            Check(!wire.ExactPolyline&&!wire.HasAuthoredPath,"automatic path is not claimed as authored");
            var empty=Build(f,points:Array.Empty<WireRoutePoint>());
            Check(empty.Bends.Count==0&&!empty.HasAuthoredPath,"explicit empty legacy controls remain automatic");
        }
        private static void ExplicitDirectPath()
        {
            var f=new JumperLifecycleFixture();
            var wire=Build(f,exact:true);
            Check(wire.Bends.Count==0,"exact direct path needs no intermediate controls");
            Check(wire.ExactPolyline&&wire.HasAuthoredPath,"exact flag distinguishes straight authored segment from automatic router");
            Check(wire.Clone().HasAuthoredPath,"copying preserves straight authored intent");
        }
        private static void BendsCopied()
        {
            var f=new JumperLifecycleFixture();
            var points=new List<WireRoutePoint> {new WireRoutePoint(.01,.02,.03)};
            var wire=Build(f,points:points);
            points[0]=new WireRoutePoint(.04,.05,.06);
            points.Clear();
            Check(wire.Bends.Count==1,"caller list clear cannot erase retained bends");
            Check(wire.Bends[0].X==.01,"caller replacement cannot alter retained bend");
            Check(wire.HasAuthoredPath&&!wire.ExactPolyline,"legacy anchors remain distinct from exact polyline");
            Check(((IList<WireRoutePoint>)wire.Bends).IsReadOnly,"exposed bend inventory is read-only");
        }
        private static void BendBudget()
        {
            var f=new JumperLifecycleFixture();
            var points=Enumerable.Range(0,256).Select(i=>new WireRoutePoint(i*.001,0,.01)).ToArray();
            var wire=Build(f,points:points);
            Check(wire.Bends.Count==256,"exact persisted bend budget accepted");
            Check(wire.Bends[255].X==.255,"last allowed bend retained");
            RejectArgument(()=>Build(f,points:points.Concat(new[] {new WireRoutePoint(0,0,0)})),"257th bend refused");
            Check(wire.Bends.Count==256,"over-budget copy attempt cannot alter existing wire");
        }
        private sealed class Points : IEnumerable<WireRoutePoint>
        {
            internal int Reads;
            internal bool Disposed;
            internal bool Throw;
            public IEnumerator<WireRoutePoint> GetEnumerator()
            {
                try
                {
                    for(int i=0;i<int.MaxValue;i++)
                    {
                        Reads++;
                        if(Reads>257||Throw) throw new InvalidOperationException("authored producer refusal");
                        yield return new WireRoutePoint(0,0,.01);
                    }
                }
                finally {Disposed=true;}
            }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
        private static void BendProducerStopsEarly()
        {
            var f=new JumperLifecycleFixture();
            var points=new Points();
            RejectArgument(()=>Build(f,points:points),"unbounded producer refused at first excess item");
            Check(points.Reads==257,"constructor does not materialize unbounded bend source");
            Check(points.Disposed,"over-budget enumerator disposed");
        }
        private static void BendProducerDisposedOnFailure()
        {
            var f=new JumperLifecycleFixture();
            var points=new Points {Throw=true};
            RejectState(()=>Build(f,points:points),"producer exception propagated");
            Check(points.Reads==1,"producer failure stops immediately");
            Check(points.Disposed,"throwing producer disposed");
            Check(f.Current().Bends.Count==2,"producer failure cannot mutate existing workspace wire");
        }
        private static void BendEnvelope()
        {
            var f=new JumperLifecycleFixture();
            foreach(double v in new[] {-10.001,10.001})
            {
                RejectArgument(()=>Build(f,points:new[] {new WireRoutePoint(v,0,0)}),"unsupported local X refused");
                RejectArgument(()=>Build(f,points:new[] {new WireRoutePoint(0,v,0)}),"unsupported local Y refused");
                RejectArgument(()=>Build(f,points:new[] {new WireRoutePoint(0,0,v)}),"unsupported local Z refused");
            }
            var edge=Build(f,points:new[] {new WireRoutePoint(-10,10,-10)});
            Check(edge.Bends[0].X==-10&&edge.Bends[0].Y==10,"exact local support endpoints retained");
        }
        private static void EstimatedWireIsExplicit()
        {
            var f=new JumperLifecycleFixture();
            var wire=BreadboardJumper.Estimated("estimate",f.Hole(0),f.Hole(1),JumperRole.Ground,"#123456");
            Check(wire.Resistance.Provenance.Source==SourceKind.Estimated,"generic wire stays estimated");
            Check(wire.Resistance.Provenance.UncertaintyPct==100,"generic wire uncertainty explicit");
            Check(wire.Conductor==null,"generic contact estimate does not imply bulk geometry");
            Check(wire.Role==JumperRole.Ground,"ground role does not fabricate graph datum");
        }
        private static void ConductorIsNotInferredFromPath()
        {
            var f=new JumperLifecycleFixture();
            var wire=f.Current();
            var clone=wire.Clone();
            Check(clone.Conductor.Length.Typ==.1,"explicit cut length retained independently of drawn route");
            var changed=JumperBendOperations.SetHeight(clone,.05);
            Check(changed.Conductor.Length.Typ==.1,"raising route cannot infer new cut length");
            Check(changed.Conductor.Inductance.Typ==1e-7,"geometry edits cannot infer new lumped inductance");
            Check(changed.Resistance.Typ==.02,"geometry edits cannot infer new contact resistance");
        }
    }
}
