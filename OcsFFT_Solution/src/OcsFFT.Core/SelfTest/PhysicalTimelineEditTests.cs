using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalTimelineEditTests
    {
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Authored unrun immutable timeline edit witness");
        public static void Run()
        {
            ConstructorCopiesInput();
            ConstructorRefusals();
            ValueSupport();
            EdgeClockSupport();
            InitialDominatesMaximum();
            LookupAtBoundaries();
            LookupBetweenEdges();
            LookupOutsideSupport();
            ReplaceOneEdge();
            ReplaceEdgeIndexRefusals();
            ReplaceEdgeOrderRefusals();
            AppendEdge();
            AppendEdgeRefusals();
            RemoveMiddleEdge();
            RemoveFirstEdge();
            RemoveLastEdge();
            RemoveOnlyEdgeRefused();
            RemoveIndexRefusals();
            ReadOnlyEdgeInventory();
        }
        private static AssemblyDriveTimeline Timeline()
        {
            return new AssemblyDriveTimeline(-1,new[] {new AssemblyDriveEdge(.1,2),new AssemblyDriveEdge(.2,-3),new AssemblyDriveEdge(.3,4)},Evidence);
        }
        private static void ConstructorCopiesInput()
        {
            var edges=new List<AssemblyDriveEdge> {new AssemblyDriveEdge(.1,1),new AssemblyDriveEdge(.2,2)};
            var timeline=new AssemblyDriveTimeline(0,edges,Evidence);
            edges[0]=new AssemblyDriveEdge(.05,9);
            edges.Clear();
            SelfTestHost.Check(timeline.Edges.Count==2,"timeline isolation: caller clear cannot erase retained schedule");
            SelfTestHost.Check(timeline.Edges[0].Seconds==.1&&timeline.Edges[0].ValueAfter==1,"timeline isolation: caller replacement cannot change retained first edge");
            SelfTestHost.Check(timeline.Evidence.Reference==Evidence.Reference,"timeline isolation: explicit original source attribution retained");
            SelfTestHost.Check(timeline.At(.15)==1,"timeline isolation: retained lookup remains based on copied edge array");
        }
        private static void ConstructorRefusals()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new AssemblyDriveTimeline(0,null,Evidence),"timeline constructor: null edge source refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,Array.Empty<AssemblyDriveEdge>(),Evidence),"timeline constructor: no-edge timeline is not inferred to be constant source");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new AssemblyDriveEdge[] {null},Evidence),"timeline constructor: null edge record refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(.1,1)},null),"timeline constructor: missing source evidence refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(.1,1)},new Provenance(SourceKind.UserDefined," ")),"timeline constructor: blank source attribution refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(.2,1),new AssemblyDriveEdge(.1,2)},Evidence),"timeline constructor: unordered edge array refused rather than sorted");
        }
        private static void ValueSupport()
        {
            foreach(double invalid in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,10000.01,-10000.01})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(.1,invalid),"timeline value support: unsupported edge plateau refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(invalid,new[] {new AssemblyDriveEdge(.1,0)},Evidence),"timeline value support: unsupported initial boundary refused");
            }
            var boundary=new AssemblyDriveTimeline(-10000,new[] {new AssemblyDriveEdge(.1,10000)},Evidence);
            SelfTestHost.Check(boundary.At(0)==-10000&&boundary.At(.1)==10000,"timeline value support: exact signed supported endpoints retained");
            SelfTestHost.Check(boundary.MaximumAbsoluteValue==10000,"timeline value support: maximum is an absolute magnitude");
        }
        private static void EdgeClockSupport()
        {
            foreach(double invalid in new[] {0,-1,double.NaN,double.PositiveInfinity,double.NegativeInfinity,1e-12,10.0001})
                SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(invalid,1),"timeline clock support: nonfinite or unsupported edge time refused");
            var first=new AssemblyDriveEdge(1e-10,1);
            var last=new AssemblyDriveEdge(10,2);
            var timeline=new AssemblyDriveTimeline(0,new[] {first,last},Evidence);
            SelfTestHost.Check(timeline.At(0)==0&&timeline.At(1e-10)==1,"timeline clock support: exact first representable edge remains right-continuous");
            SelfTestHost.Check(timeline.At(10)==2,"timeline clock support: exact terminal supported edge remains visible");
        }
        private static void InitialDominatesMaximum()
        {
            var timeline=new AssemblyDriveTimeline(-9,new[] {new AssemblyDriveEdge(.1,2),new AssemblyDriveEdge(.2,-3)},Evidence);
            SelfTestHost.Check(timeline.MaximumAbsoluteValue==9,"timeline maximum: explicit initial boundary included in support review");
            var modified=timeline.WithEdge(0,.1,10);
            SelfTestHost.Check(modified.MaximumAbsoluteValue==10,"timeline maximum: replacement plateau included in new magnitude review");
            SelfTestHost.Check(timeline.MaximumAbsoluteValue==9,"timeline maximum: replacing edge does not mutate old support magnitude");
        }
        private static void LookupAtBoundaries()
        {
            var timeline=Timeline();
            SelfTestHost.Check(timeline.At(0)==-1,"timeline lookup: time zero is explicit initial boundary");
            SelfTestHost.Check(timeline.At(.1)==2,"timeline lookup: exact first edge uses post-edge boundary");
            SelfTestHost.Check(timeline.At(.2)==-3,"timeline lookup: exact middle edge uses post-edge boundary");
            SelfTestHost.Check(timeline.At(.3)==4,"timeline lookup: exact final edge uses post-edge boundary");
            SelfTestHost.Check(timeline.At(10)==4,"timeline lookup: final boundary holds to supported end");
        }
        private static void LookupBetweenEdges()
        {
            var timeline=Timeline();
            SelfTestHost.Check(timeline.At(.05)==-1,"timeline lookup: no interpolation before first prescribed jump");
            SelfTestHost.Check(timeline.At(.15)==2,"timeline lookup: first boundary is held rather than interpolated");
            SelfTestHost.Check(timeline.At(.25)==-3,"timeline lookup: second boundary is held rather than averaged");
            SelfTestHost.Check(timeline.At(.1-1e-8)==-1&&timeline.At(.1+1e-8)==2,"timeline lookup: distinguish both sides of first edge");
            SelfTestHost.Check(timeline.At(.3-1e-8)==-3&&timeline.At(.3+1e-8)==4,"timeline lookup: distinguish both sides of final edge");
        }
        private static void LookupOutsideSupport()
        {
            var timeline=Timeline();
            foreach(double invalid in new[] {-.0001,10.0001,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
                SelfTestHost.CheckThrows<ArgumentException>(()=>timeline.At(invalid),"timeline lookup support: invalid sample clock is not clamped or extrapolated");
            SelfTestHost.Check(timeline.At(.15)==2,"timeline lookup support: rejected samples leave retained schedule unchanged");
        }
        private static void ReplaceOneEdge()
        {
            var original=Timeline();
            var replacement=original.WithEdge(1,.22,-5);
            SelfTestHost.Check(replacement.Edges.Count==3,"timeline replacement: count stays unchanged");
            SelfTestHost.Check(replacement.Edges[1].Seconds==.22&&replacement.Edges[1].ValueAfter==-5,"timeline replacement: exact selected edge clock/value replaced");
            SelfTestHost.Check(replacement.Edges[0].Seconds==.1&&replacement.Edges[2].Seconds==.3,"timeline replacement: neighboring edge clocks preserved");
            SelfTestHost.Check(replacement.Initial==original.Initial,"timeline replacement: initial boundary remains independent");
            SelfTestHost.Check(replacement.Evidence.Reference==Evidence.Reference,"timeline replacement: retained source attribution preserved");
            SelfTestHost.Check(original.Edges[1].Seconds==.2&&original.Edges[1].ValueAfter==-3,"timeline replacement: original schedule remains unchanged");
            SelfTestHost.Check(replacement.At(.21)==2&&replacement.At(.22)==-5,"timeline replacement: lookup follows new explicit edge clock");
        }
        private static void ReplaceEdgeIndexRefusals()
        {
            var original=Timeline();
            foreach(int index in new[] {-1,3,int.MaxValue})
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>original.WithEdge(index,.15,1),"timeline replacement index: missing target edge refused");
            SelfTestHost.Check(original.Edges[1].Seconds==.2,"timeline replacement index: refusal does not alter existing clocks");
        }
        private static void ReplaceEdgeOrderRefusals()
        {
            var original=Timeline();
            foreach(double clock in new[] {.05,.1,.3,.35})
                SelfTestHost.CheckThrows<ArgumentException>(()=>original.WithEdge(1,clock,1),"timeline replacement order: selected edge cannot cross or coincide with neighbor");
            SelfTestHost.CheckThrows<ArgumentException>(()=>original.WithEdge(1,.1+1e-12,1),"timeline replacement order: selected edge cannot violate clock resolution");
            SelfTestHost.Check(original.Edges[1].ValueAfter==-3,"timeline replacement order: rejected edits retain original boundary");
        }
        private static void AppendEdge()
        {
            var original=Timeline();
            var appended=original.Append(.4,-5);
            SelfTestHost.Check(appended.Edges.Count==4&&appended.Edges[3].Seconds==.4,"timeline append: exactly one declared edge added at tail");
            SelfTestHost.Check(appended.At(.35)==4&&appended.At(.4)==-5,"timeline append: final hold ends only at appended clock");
            SelfTestHost.Check(appended.Initial==original.Initial,"timeline append: initial boundary unchanged");
            SelfTestHost.Check(appended.Evidence.Reference==original.Evidence.Reference,"timeline append: attribution preserved");
            SelfTestHost.Check(original.Edges.Count==3&&original.At(.4)==4,"timeline append: original edge inventory and hold unchanged");
        }
        private static void AppendEdgeRefusals()
        {
            var original=Timeline();
            foreach(double clock in new[] {.2,.3,.3+1e-12,10.01,double.NaN})
                SelfTestHost.CheckThrows<ArgumentException>(()=>original.Append(clock,1),"timeline append order: invalid tail edge refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>original.Append(.4,10001),"timeline append amplitude: out-of-support tail boundary refused");
            SelfTestHost.Check(original.Edges.Count==3,"timeline append refusal: no partial edge added to original");
        }
        private static void RemoveMiddleEdge()
        {
            var original=Timeline();
            var removed=original.Remove(1);
            SelfTestHost.Check(removed.Edges.Count==2,"timeline remove middle: exactly one explicit edge removed");
            SelfTestHost.Check(removed.Edges[0].Seconds==.1&&removed.Edges[1].Seconds==.3,"timeline remove middle: survivor clocks are not retimed");
            SelfTestHost.Check(removed.At(.25)==2,"timeline remove middle: prior boundary now holds to next retained edge");
            SelfTestHost.Check(original.At(.25)==-3,"timeline remove middle: original middle plateau remains unchanged");
            SelfTestHost.Check(removed.Evidence.Reference==Evidence.Reference,"timeline remove middle: attribution preserved");
        }
        private static void RemoveFirstEdge()
        {
            var original=Timeline();
            var removed=original.Remove(0);
            SelfTestHost.Check(removed.Initial==-1,"timeline remove first: initial boundary is not replaced by discarded first edge");
            SelfTestHost.Check(removed.At(.15)==-1&&removed.At(.2)==-3,"timeline remove first: explicit initial holds to new first clock");
            SelfTestHost.Check(removed.Edges.Count==2&&removed.Edges[0].Seconds==.2,"timeline remove first: next edge retains its original clock");
            SelfTestHost.Check(original.At(.15)==2,"timeline remove first: source schedule remains unchanged");
        }
        private static void RemoveLastEdge()
        {
            var original=Timeline();
            var removed=original.Remove(2);
            SelfTestHost.Check(removed.Edges.Count==2,"timeline remove last: count decreases exactly once");
            SelfTestHost.Check(removed.At(10)==-3,"timeline remove last: new final plateau holds to supported end");
            SelfTestHost.Check(removed.MaximumAbsoluteValue==3,"timeline remove last: removed amplitude no longer contributes to support magnitude");
            SelfTestHost.Check(original.MaximumAbsoluteValue==4,"timeline remove last: original amplitude inventory unchanged");
        }
        private static void RemoveOnlyEdgeRefused()
        {
            var original=new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(.1,1)},Evidence);
            SelfTestHost.CheckThrows<ArgumentException>(()=>original.Remove(0),"timeline remove only: deleting all edges requires explicit constant-boundary operation rather than ambiguous empty timeline");
            SelfTestHost.Check(original.Edges.Count==1&&original.At(.1)==1,"timeline remove only: refusal retains sole prescribed edge");
        }
        private static void RemoveIndexRefusals()
        {
            var original=Timeline();
            foreach(int index in new[] {-1,3,int.MaxValue})
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>original.Remove(index),"timeline remove index: absent edge index refused");
            SelfTestHost.Check(original.Edges.Count==3,"timeline remove index: refusal does not trim any valid edge");
        }
        private static void ReadOnlyEdgeInventory()
        {
            var timeline=Timeline();
            var collection=(IList<AssemblyDriveEdge>)timeline.Edges;
            SelfTestHost.Check(collection.IsReadOnly,"timeline inventory: exported edge list is read-only");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>collection.Add(new AssemblyDriveEdge(.4,1)),"timeline inventory: cannot append through exposed read-only interface");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>collection[0]=new AssemblyDriveEdge(.05,1),"timeline inventory: cannot overwrite through exposed read-only interface");
            SelfTestHost.Check(timeline.Edges.Count==3&&timeline.Edges[0].Seconds==.1,"timeline inventory: rejected external mutations leave schedule intact");
        }
    }
}
