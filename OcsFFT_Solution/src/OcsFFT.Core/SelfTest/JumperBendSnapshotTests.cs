using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class JumperBendSnapshotTests
    {
        public static void Run()
        {
            InsertAtStart();
            InsertAtEnd();
            InsertAtInterior();
            ReplaceInterior();
            RemoveFirst();
            RemoveLast();
            RemoveOnlyControl();
            MoveForward();
            MoveBackward();
            MoveToSelf();
            TranslateAll();
            HeightAll();
            RotateAboutOrigin();
            RotateAboutOffset();
            MirrorAcrossX();
            MirrorAcrossY();
            ReverseTwice();
            RetargetWithoutRebase();
            SimplifyDuplicates();
            SimplifyCollinear();
            SimplifyKeepsCorner();
            IndexRefusals();
            TransformEnvelope();
            MetadataIsolation();
        }
        private static void Unchanged(JumperLifecycleFixture f,BreadboardJumper candidate)
        {
            Check(f.Current().Bends.Count==2,"functional bend operation retains original count");
            Check(f.Current().Bends[0].X==-.01&&f.Current().Bends[1].Z==.02,"functional bend operation retains original coordinates");
            Check(candidate.Id==Id,"bend operation retains stable identity");
            Check(candidate.Start.Equals(f.Hole(0))&&candidate.End.Equals(f.Hole(1)),"bend operation retains physical contact assignment");
            Check(candidate.Role==f.Current().Role&&candidate.ColorHex==f.Current().ColorHex,"bend operation retains appearance metadata");
            Check(JumperEditValue.Same(candidate.Resistance,f.Current().Resistance),"bend operation cannot reinterpret contact coefficient");
            Check(JumperEditValue.Same(candidate.Conductor,f.Current().Conductor),"bend operation cannot infer cut dimensions from rendered path");
            Check(candidate.ExactPolyline,"bend operation retains explicit path intent");
        }
        private static void InsertAtStart()
        {
            var f=new JumperLifecycleFixture();
            var point=new WireRoutePoint(.003,.004,.005);
            var candidate=JumperBendOperations.Insert(f.Current(),0,point);
            Check(candidate.Bends.Count==3,"start insertion grows candidate once");
            Check(candidate.Bends[0].Equals(point),"start insertion retains requested control");
            Check(candidate.Bends[1].Equals(f.Current().Bends[0]),"start insertion shifts original first control");
            Check(candidate.Bends[2].Equals(f.Current().Bends[1]),"start insertion retains original tail");
            Unchanged(f,candidate);
        }
        private static void InsertAtEnd()
        {
            var f=new JumperLifecycleFixture();
            var point=new WireRoutePoint(.003,.004,.005);
            var candidate=JumperBendOperations.Insert(f.Current(),2,point);
            Check(candidate.Bends.Count==3,"end insertion grows candidate once");
            Check(candidate.Bends[2].Equals(point),"count is legal append position");
            Check(candidate.Bends.Take(2).SequenceEqual(f.Current().Bends),"append retains original ordered prefix");
            Unchanged(f,candidate);
        }
        private static void InsertAtInterior()
        {
            var f=new JumperLifecycleFixture();
            var point=new WireRoutePoint(.003,.004,.005);
            var candidate=JumperBendOperations.Insert(f.Current(),1,point);
            Check(candidate.Bends.Count==3,"interior insertion grows once");
            Check(candidate.Bends[0].Equals(f.Current().Bends[0]),"interior insertion retains head");
            Check(candidate.Bends[1].Equals(point),"interior insertion keeps selected index");
            Check(candidate.Bends[2].Equals(f.Current().Bends[1]),"interior insertion shifts only tail");
            Unchanged(f,candidate);
        }
        private static void ReplaceInterior()
        {
            var f=new JumperLifecycleFixture();
            var point=new WireRoutePoint(.003,.004,.005);
            var candidate=JumperBendOperations.Replace(f.Current(),1,point);
            Check(candidate.Bends.Count==2,"replace retains candidate cardinality");
            Check(candidate.Bends[0].Equals(f.Current().Bends[0]),"replace retains untouched prefix");
            Check(candidate.Bends[1].Equals(point),"replace adopts full XYZ value");
            Unchanged(f,candidate);
        }
        private static void RemoveFirst()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Remove(f.Current(),0);
            Check(candidate.Bends.Count==1,"remove first shrinks once");
            Check(candidate.Bends[0].Equals(f.Current().Bends[1]),"remove first retains tail identity");
            Unchanged(f,candidate);
        }
        private static void RemoveLast()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Remove(f.Current(),1);
            Check(candidate.Bends.Count==1,"remove last shrinks once");
            Check(candidate.Bends[0].Equals(f.Current().Bends[0]),"remove last retains head identity");
            Unchanged(f,candidate);
        }
        private static void RemoveOnlyControl()
        {
            var f=new JumperLifecycleFixture();
            var one=JumperBendOperations.Remove(f.Current(),1);
            var direct=JumperBendOperations.Remove(one,0);
            Check(direct.Bends.Count==0,"removing last retained control yields direct segment");
            Check(direct.ExactPolyline&&direct.HasAuthoredPath,"removing controls does not restore automatic router implicitly");
            Check(one.Bends.Count==1,"removing from candidate cannot mutate prior generation");
            Unchanged(f,direct);
        }
        private static void MoveForward()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.MoveIndex(f.Current(),0,1);
            Check(candidate.Bends[0].Equals(f.Current().Bends[1]),"moving first forward shifts old tail");
            Check(candidate.Bends[1].Equals(f.Current().Bends[0]),"moving first forward retains moved point");
            Check(candidate.Bends.Count==2,"reorder does not duplicate control");
            Unchanged(f,candidate);
        }
        private static void MoveBackward()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.MoveIndex(f.Current(),1,0);
            Check(candidate.Bends[0].Equals(f.Current().Bends[1]),"moving tail backward retains selected value");
            Check(candidate.Bends[1].Equals(f.Current().Bends[0]),"moving tail backward shifts original head");
            Unchanged(f,candidate);
        }
        private static void MoveToSelf()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.MoveIndex(f.Current(),1,1);
            Same(candidate,f.Current(),"self reorder is semantically unchanged");
            Check(!ReferenceEquals(candidate.Resistance,f.Current().Resistance),"even no-op operation returns isolated mutable parameter");
            RejectArgument(()=>new JumperEditChange(f.Context,f.Current(),candidate,"no-op reorder"),"semantically unchanged reorder cannot occupy undo slot");
        }
        private static void TranslateAll()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Translate(f.Current(),new WireRoutePoint(.003,-.004,.005));
            Near(candidate.Bends[0].X,-.007,"translation applies X delta to first control");
            Near(candidate.Bends[0].Y,-.004,"translation applies Y delta to first control");
            Near(candidate.Bends[1].Y,.006,"translation applies Y delta to tail control");
            Near(candidate.Bends[1].Z,.025,"translation applies Z delta to tail control");
            Unchanged(f,candidate);
        }
        private static void HeightAll()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.SetHeight(f.Current(),-.005);
            Check(candidate.Bends.All(p=>p.Z==-.005),"height operation sets every control explicitly");
            Check(candidate.Bends[0].X==-.01&&candidate.Bends[1].Y==.01,"height operation cannot flatten XY route shape");
            Unchanged(f,candidate);
        }
        private static void RotateAboutOrigin()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Rotate(f.Current(),new WireRoutePoint(0,0,0),Math.PI*.5);
            Near(candidate.Bends[0].X,0,"quarter rotation first X");
            Near(candidate.Bends[0].Y,-.01,"quarter rotation first Y");
            Near(candidate.Bends[1].X,-.01,"quarter rotation tail X");
            Near(candidate.Bends[1].Y,.01,"quarter rotation tail Y");
            Check(candidate.Bends[1].Z==.02,"planar rotation retains height");
            Unchanged(f,candidate);
        }
        private static void RotateAboutOffset()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Rotate(f.Current(),new WireRoutePoint(.01,.02,.03),Math.PI);
            Near(candidate.Bends[0].X,.03,"offset half-turn first X");
            Near(candidate.Bends[0].Y,.04,"offset half-turn first Y");
            Near(candidate.Bends[1].X,.01,"offset half-turn tail X");
            Near(candidate.Bends[1].Y,.03,"offset half-turn tail Y");
            Check(candidate.Bends[0].Z==.01,"pivot Z does not alter planar rotation height");
            Unchanged(f,candidate);
        }
        private static void MirrorAcrossX()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Mirror(f.Current(),.003,true);
            Near(candidate.Bends[0].Y,.006,"mirror across offset X-axis reflects Y");
            Near(candidate.Bends[1].Y,-.004,"mirror across offset X-axis reflects tail Y");
            Check(candidate.Bends[0].X==-.01,"X-axis reflection retains X");
            Check(candidate.Bends[1].Z==.02,"reflection retains height");
            Unchanged(f,candidate);
        }
        private static void MirrorAcrossY()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Mirror(f.Current(),.003,false);
            Near(candidate.Bends[0].X,.016,"mirror across offset Y-axis reflects X");
            Near(candidate.Bends[1].X,-.004,"mirror across offset Y-axis reflects tail X");
            Check(candidate.Bends[1].Y==.01,"Y-axis reflection retains Y");
            var restored=JumperBendOperations.Mirror(candidate,.003,false);
            for(int i=0;i<restored.Bends.Count;i++)
            {
                Near(restored.Bends[i].X,f.Current().Bends[i].X,"double reflection restores X within roundoff");
                Near(restored.Bends[i].Y,f.Current().Bends[i].Y,"double reflection restores Y within roundoff");
                Near(restored.Bends[i].Z,f.Current().Bends[i].Z,"double reflection restores Z within roundoff");
            }
            Unchanged(f,candidate);
        }
        private static void ReverseTwice()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Reverse(f.Workspace,f.Current());
            Check(candidate.Start.Equals(f.Hole(1))&&candidate.End.Equals(f.Hole(0)),"reverse exchanges physical endpoint assignment");
            Check(candidate.Bends[0].Equals(f.Current().Bends[1]),"reverse reorders controls in common board frame");
            Check(JumperEditValue.Same(candidate.Conductor,f.Current().Conductor),"reverse cannot change material law");
            var restored=JumperBendOperations.Reverse(f.Workspace,candidate);
            Same(restored,f.Current(),"double reverse restores complete original wire");
            Check(f.Current().Start.Equals(f.Hole(0)),"reverse remains functional not adopted");
        }
        private static void RetargetWithoutRebase()
        {
            var f=new JumperLifecycleFixture();
            var candidate=JumperBendOperations.Retarget(f.Workspace,f.Current(),f.Hole(4),f.Hole(5),false);
            Check(candidate.Start.Equals(f.Hole(4))&&candidate.End.Equals(f.Hole(5)),"retarget adopts explicit contacts only in candidate");
            Check(candidate.Bends.SequenceEqual(f.Current().Bends),"nonpreserving retarget retains exact local controls");
            Check(JumperEditValue.Same(candidate.Conductor,f.Current().Conductor),"retarget does not estimate cut length from hole separation");
            Check(f.Current().Start.Equals(f.Hole(0)),"retarget preparation cannot disconnect live source");
        }
        private static void SimplifyDuplicates()
        {
            var f=new JumperLifecycleFixture();
            var a=f.Current().Bends[0];
            var b=f.Current().Bends[1];
            var source=JumperEditValue.WithBends(f.Current(),new[] {a,a,b,b});
            var candidate=JumperBendOperations.Simplify(source,0);
            Check(candidate.Bends.SequenceEqual(new[] {a,b}),"zero tolerance removes only consecutive exact duplicates");
            Check(source.Bends.Count==4,"simplification cannot mutate source controls");
            Unchanged(f,candidate);
        }
        private static void SimplifyCollinear()
        {
            var f=new JumperLifecycleFixture();
            var a=new WireRoutePoint(0,0,.01);
            var b=new WireRoutePoint(.001,0,.01);
            var c=new WireRoutePoint(.002,0,.01);
            var source=JumperEditValue.WithBends(f.Current(),new[] {a,b,c});
            var candidate=JumperBendOperations.Simplify(source,0);
            Check(candidate.Bends.SequenceEqual(new[] {a,c}),"exact collinear interior control removable");
            Check(source.Bends[1].Equals(b),"collinear source remains intact");
            Unchanged(f,candidate);
        }
        private static void SimplifyKeepsCorner()
        {
            var f=new JumperLifecycleFixture();
            var points=new[] {new WireRoutePoint(0,0,.01),new WireRoutePoint(.002,.002,.01),new WireRoutePoint(.004,0,.01)};
            var source=JumperEditValue.WithBends(f.Current(),points);
            var candidate=JumperBendOperations.Simplify(source,.001);
            Check(candidate.Bends.SequenceEqual(points),"off-segment corner beyond tolerance retained");
            Check(candidate.HasAuthoredPath,"simplification retains authored path intent");
            Unchanged(f,candidate);
        }
        private static void IndexRefusals()
        {
            var f=new JumperLifecycleFixture();
            var point=new WireRoutePoint(0,0,0);
            RejectArgument(()=>JumperBendOperations.Insert(f.Current(),-1,point),"negative insertion index refused");
            RejectArgument(()=>JumperBendOperations.Insert(f.Current(),3,point),"insertion beyond count refused");
            RejectArgument(()=>JumperBendOperations.Replace(f.Current(),2,point),"replace at count refused");
            RejectArgument(()=>JumperBendOperations.Remove(f.Current(),2),"remove at count refused");
            RejectArgument(()=>JumperBendOperations.MoveIndex(f.Current(),0,2),"move destination at count refused");
            RejectArgument(()=>JumperBendOperations.MoveIndex(f.Current(),-1,0),"negative move source refused");
            Check(f.Current().Bends.Count==2,"all invalid indices preserve source geometry");
        }
        private static void TransformEnvelope()
        {
            var f=new JumperLifecycleFixture();
            RejectArgument(()=>JumperBendOperations.Translate(f.Current(),new WireRoutePoint(11,0,0)),"translated geometry beyond envelope refused");
            RejectArgument(()=>JumperBendOperations.SetHeight(f.Current(),10.001),"height beyond envelope refused");
            RejectArgument(()=>JumperBendOperations.SetHeight(f.Current(),double.NaN),"nonfinite height refused");
            RejectArgument(()=>JumperBendOperations.Rotate(f.Current(),new WireRoutePoint(0,0,0),double.PositiveInfinity),"nonfinite rotation refused");
            RejectArgument(()=>JumperBendOperations.Mirror(f.Current(),double.NaN,true),"nonfinite mirror coordinate refused");
            RejectArgument(()=>JumperBendOperations.Simplify(f.Current(),-.001),"negative simplification tolerance refused");
            RejectArgument(()=>JumperBendOperations.Simplify(f.Current(),.010001),"over-budget simplification tolerance refused");
            Check(f.Current().Bends[0].X==-.01,"rejected transforms never partially alter source");
        }
        private static void MetadataIsolation()
        {
            var f=new JumperLifecycleFixture();
            f.Current().Resistance.ValidWithinFrequency(1,1000);
            var candidate=JumperBendOperations.Translate(f.Current(),new WireRoutePoint(.001,0,0));
            candidate.Resistance.ValidWithinFrequency(10,100);
            candidate.Conductor.Length.ValidWithin(.01,1);
            Check(f.Current().Resistance.FrequencyValidity.Min==1,"transform result cannot mutate source frequency support");
            Check(f.Current().Resistance.FrequencyValidity.Max==1000,"transform result cannot narrow source support");
            Check(f.Current().Conductor.Length.Validity==null,"transform result cannot mutate source conductor support");
            Check(candidate.Conductor.Length.Typ==.1,"transform retains explicit cut length regardless rendered control displacement");
        }
    }
}
