using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.FunctionalEditFixture;

namespace Enf.OcsFFT.Core
{
    internal static class AssemblyDriveBoundaryTests
    {
        private static Provenance Evidence => new Provenance(SourceKind.UserDefined,Attribution);
        public static void Run()
        {
            RightSidedEdges();
            BinarySearchIntervals();
            CallerArrayIsolation();
            ReplaceEdge();
            AppendEdge();
            RemoveEdge();
            EdgeRefusals();
            TimelineRefusals();
            SampleRefusals();
            PulsePlateaus();
            RampedPulse();
            SignedRamp();
            ConstantDrive();
            DriveRefusals();
            FullGraphRoundTrip();
        }
        private static void RightSidedEdges()
        {
            var timeline=new AssemblyDriveTimeline(-1,new[] {
                new AssemblyDriveEdge(.001,2),new AssemblyDriveEdge(.003,-3),new AssemblyDriveEdge(.005,0)
            },Evidence);
            Near(timeline.At(0),-1,0,"timeline starts with explicit initial level");
            Near(timeline.At(.0009),-1,0,"timeline before first edge retains initial value");
            Near(timeline.At(.001),2,0,"first edge equality selects value after edge");
            Near(timeline.At(.002),2,0,"first plateau holds without interpolation");
            Near(timeline.At(.003),-3,0,"middle signed edge equality selects new value");
            Near(timeline.At(.004),-3,0,"negative plateau remains signed");
            Near(timeline.At(.005),0,0,"final edge equality selects return level");
            Near(timeline.At(10),0,0,"final level remains available throughout source clock domain");
            Near(timeline.MaximumAbsoluteValue,3,0,"support bound includes all signed plateaus");
        }
        private static void BinarySearchIntervals()
        {
            var timeline=new AssemblyDriveTimeline(9,new[] {
                new AssemblyDriveEdge(.1,1),new AssemblyDriveEdge(.2,2),new AssemblyDriveEdge(.3,3),
                new AssemblyDriveEdge(.4,4),new AssemblyDriveEdge(.5,5),new AssemblyDriveEdge(.6,6),
                new AssemblyDriveEdge(.7,7)
            },Evidence);
            Near(timeline.At(.05),9,0,"binary lookup before entire edge inventory");
            Near(timeline.At(.15),1,0,"binary lookup lower partition");
            Near(timeline.At(.25),2,0,"binary lookup second plateau");
            Near(timeline.At(.35),3,0,"binary lookup before middle split");
            Near(timeline.At(.45),4,0,"binary lookup after middle split");
            Near(timeline.At(.55),5,0,"binary lookup upper partition");
            Near(timeline.At(.65),6,0,"binary lookup final interior plateau");
            Near(timeline.At(.75),7,0,"binary lookup after final edge");
            Near(timeline.MaximumAbsoluteValue,9,0,"initial level participates in maximum support");
        }
        private static void CallerArrayIsolation()
        {
            var first=new AssemblyDriveEdge(.001,1);
            var edges=new[] {first,new AssemblyDriveEdge(.002,2)};
            var evidence=Evidence;
            var timeline=new AssemblyDriveTimeline(0,edges,evidence);
            edges[0]=new AssemblyDriveEdge(.001,9);
            Near(timeline.At(.001),1,0,"caller edge-array replacement cannot mutate accepted timeline");
            Check(ReferenceEquals(timeline.Edges[0],first),"timeline retains immutable validated edge object");
            Check(ReferenceEquals(timeline.Evidence,evidence),"timeline retains explicit source provenance object");
            var list=new List<AssemblyDriveEdge> {new AssemblyDriveEdge(.001,3)};
            var copied=new AssemblyDriveTimeline(0,list,evidence);
            list.Add(new AssemblyDriveEdge(.002,8));
            Check(copied.Edges.Count==1,"caller collection growth cannot add hidden accepted source event");
            Near(copied.At(.003),3,0,"caller collection growth cannot alter final accepted plateau");
        }
        private static void ReplaceEdge()
        {
            var timeline=new AssemblyDriveTimeline(0,new[] {
                new AssemblyDriveEdge(.001,1),new AssemblyDriveEdge(.003,3)
            },Evidence);
            var changed=timeline.WithEdge(0,.002,-2);
            Check(!ReferenceEquals(timeline,changed),"edge replacement creates independent immutable timeline");
            Near(timeline.At(.001),1,0,"old edge remains in original snapshot");
            Near(changed.At(.001),0,0,"changed edge is not applied before its new time");
            Near(changed.At(.002),-2,0,"changed edge stores signed new plateau");
            Near(changed.At(.003),3,0,"replacement preserves following edge");
            Check(ReferenceEquals(changed.Edges[1],timeline.Edges[1]),"unmodified edge object remains exact");
            Check(ReferenceEquals(changed.Evidence,timeline.Evidence),"edge replacement preserves explicit timeline attribution");
            SelfTestHost.CheckThrows<ArgumentException>(()=>timeline.WithEdge(0,.004,2),"replacement cannot reorder subsequent edge");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>timeline.WithEdge(-1,.002,2),"replacement requires nonnegative existing index");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>timeline.WithEdge(2,.004,2),"replacement cannot append through out-of-range index");
        }
        private static void AppendEdge()
        {
            var timeline=new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(.001,1)},Evidence);
            var changed=timeline.Append(.002,-1);
            Check(timeline.Edges.Count==1&&changed.Edges.Count==2,"append creates new inventory without mutating original");
            Near(timeline.At(.003),1,0,"old final plateau remains unchanged");
            Near(changed.At(.002),-1,0,"new appended event participates at equality");
            Check(ReferenceEquals(timeline.Edges[0],changed.Edges[0]),"append retains existing immutable edge");
            Check(ReferenceEquals(timeline.Evidence,changed.Evidence),"append preserves retained attribution");
            SelfTestHost.CheckThrows<ArgumentException>(()=>timeline.Append(.001,2),"append cannot overwrite same-clock edge");
            SelfTestHost.CheckThrows<ArgumentException>(()=>timeline.Append(.0005,2),"append cannot insert an out-of-order edge");
        }
        private static void RemoveEdge()
        {
            var timeline=new AssemblyDriveTimeline(0,new[] {
                new AssemblyDriveEdge(.001,1),new AssemblyDriveEdge(.002,2),new AssemblyDriveEdge(.003,3)
            },Evidence);
            var changed=timeline.Remove(1);
            Check(timeline.Edges.Count==3&&changed.Edges.Count==2,"remove creates independent smaller inventory");
            Near(timeline.At(.002),2,0,"original removed plateau remains immutable");
            Near(changed.At(.002),1,0,"removal exposes preceding held plateau, not interpolated value");
            Near(changed.At(.003),3,0,"remaining following edge stays at original clock");
            Check(ReferenceEquals(changed.Edges[0],timeline.Edges[0]),"remove preserves earlier edge identity");
            Check(ReferenceEquals(changed.Edges[1],timeline.Edges[2]),"remove preserves later edge identity");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>timeline.Remove(3),"remove cannot address index beyond inventory");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(()=>timeline.Remove(-1),"remove rejects negative index");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new[] {timeline.Edges[0]},Evidence).Remove(0),
                "removing final edge cannot silently invent constant-drive representation");
        }
        private static void EdgeRefusals()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(0,1),"explicit edge must be after initial endpoint");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(1e-11,1),"edge must respect retained clock resolution");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(double.NaN,1),"edge cannot carry NaN time");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(double.PositiveInfinity,1),"edge cannot carry infinite time");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(10.01,1),"edge beyond explicit source clock domain");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(.001,double.NaN),"edge cannot carry NaN level");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(.001,10001),"edge level above positive source bound");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveEdge(.001,-10001),"edge level below negative source bound");
        }
        private static void TimelineRefusals()
        {
            var edge=new AssemblyDriveEdge(.001,1);
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(double.NaN,new[] {edge},Evidence),"timeline needs finite initial level");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,null,Evidence),"timeline needs explicit edge inventory");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,Array.Empty<AssemblyDriveEdge>(),Evidence),"timeline cannot have zero edges");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new AssemblyDriveEdge[] {null},Evidence),"timeline cannot retain null edge");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new[] {edge},null),"timeline needs explicit evidence");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new[] {edge},new Provenance(SourceKind.UserDefined," ")),"timeline evidence cannot be blank");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,new[] {edge,edge},Evidence),"duplicate timeline edge cannot certify two events");
            var reversed=new[] {new AssemblyDriveEdge(.002,1),edge};
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,reversed,Evidence),"timeline cannot silently sort invalid source events");
            var crowded=new[] {edge,new AssemblyDriveEdge(.001+1e-11,2)};
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDriveTimeline(0,crowded,Evidence),"timeline cannot represent edges below supported separation");
        }
        private static void SampleRefusals()
        {
            var timeline=new AssemblyDriveTimeline(0,new[] {new AssemblyDriveEdge(.001,1)},Evidence);
            SelfTestHost.CheckThrows<ArgumentException>(()=>timeline.At(-1e-6),"timeline refuses negative sample clock");
            SelfTestHost.CheckThrows<ArgumentException>(()=>timeline.At(double.NaN),"timeline refuses NaN sample clock");
            SelfTestHost.CheckThrows<ArgumentException>(()=>timeline.At(double.PositiveInfinity),"timeline refuses infinite sample clock");
            SelfTestHost.CheckThrows<ArgumentException>(()=>timeline.At(10.01),"timeline refuses sample beyond explicit domain");
            var drive=new AssemblyDrive(timeline);
            SelfTestHost.CheckThrows<ArgumentException>(()=>drive.At(-1e-6),"timeline adapter preserves negative-clock refusal");
            SelfTestHost.CheckThrows<ArgumentException>(()=>drive.At(double.NaN),"timeline adapter preserves nonfinite-clock refusal");
        }
        private static void PulsePlateaus()
        {
            var pulse=new AssemblyDrive(-1,3,.002,.004,Evidence);
            Near(pulse.At(0),-1,0,"pulse before state");
            Near(pulse.At(.001),-1,0,"pulse does not begin early");
            Near(pulse.At(.002),3,0,"zero-ramp pulse includes onset equality");
            Near(pulse.At(.003),3,0,"pulse active plateau");
            Near(pulse.At(.004),-1,0,"zero-ramp pulse excludes off equality");
            Near(pulse.At(.005),-1,0,"pulse returns to explicit before state");
            Check(pulse.Timeline==null,"parametric pulse does not fabricate explicit timeline edges");
        }
        private static void RampedPulse()
        {
            var pulse=new AssemblyDrive(0,4,.002,.006,Evidence,.002);
            Near(pulse.At(.002),0,0,"linear rising ramp starts at before value");
            Near(pulse.At(.003),2,1e-14,"rising ramp midpoint");
            Near(pulse.At(.004),4,1e-14,"rising ramp finishes at during level");
            Near(pulse.At(.005),4,1e-14,"between-ramp plateau remains constant");
            Near(pulse.At(.006),4,1e-14,"falling ramp starts at off edge");
            Near(pulse.At(.007),2,1e-14,"falling ramp midpoint");
            Near(pulse.At(.008),0,1e-14,"falling ramp tail returns to before state");
            Near(pulse.At(.009),0,1e-14,"ramp does not leave residual source offset");
        }
        private static void SignedRamp()
        {
            var pulse=new AssemblyDrive(2,-2,.002,.006,Evidence,.002);
            Near(pulse.At(.002),2,0,"negative-going ramp starts from actual positive before level");
            Near(pulse.At(.003),0,1e-14,"negative-going ramp crosses zero without clipping");
            Near(pulse.At(.004),-2,1e-14,"negative active level retained");
            Near(pulse.At(.007),0,1e-14,"return ramp crosses zero with independent sign");
            Near(pulse.At(.008),2,1e-14,"return ramp restores signed before level");
            Near(pulse.RampSeconds,.002,0,"explicit ramp duration retained");
        }
        private static void ConstantDrive()
        {
            var drive=AssemblyDrive.Constant(-3);
            Near(drive.At(0),-3,0,"constant drive includes zero clock");
            Near(drive.At(5),-3,0,"constant drive remains constant at interior clock");
            Near(drive.At(10),-3,0,"constant drive includes supported terminal clock");
            Check(drive.Before==drive.During,"constant drive has no fictitious change");
            Check(drive.Timeline==null,"constant helper does not fabricate source-edge inventory");
            Check(!string.IsNullOrWhiteSpace(drive.Evidence.Reference),"constant helper explicitly identifies assumed evidence");
        }
        private static void DriveRefusals()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,1,.002,.001,Evidence),"pulse cannot have reversed bounds");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,1,.002,.002,Evidence),"pulse cannot have zero supported active span");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,1,-.001,.001,Evidence),"pulse cannot start at negative clock");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,1,0,10.1,Evidence),"pulse cannot exceed explicit clock domain");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(double.NaN,1,0,.001,Evidence),"pulse before level must be finite");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,double.PositiveInfinity,0,.001,Evidence),"pulse during level must be finite");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,1,0,.001,null),"pulse must carry attributed source assumptions");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,1,0,.001,Evidence,-1),"negative ramp duration");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,1,0,.001,Evidence,.002),"ramp cannot exceed active span");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new AssemblyDrive(0,1,0,.001,Evidence,1e-11),"ramp below supported clock resolution");
        }
        private static void FullGraphRoundTrip()
        {
            var graph=Passive();
            var session=new Enf.OcsFFT.Core.Lab.Analysis.FunctionalGraphSession(graph);
            session.Source("source",-1,new[] {new AssemblyDriveEdge(.00025,2),new AssemblyDriveEdge(.00075,-3)},15,Attribution);
            string json=Bytes(session.Current);
            var restored=PhysicalAssemblyJson.Read(json);
            Check(Bytes(restored)==json,"source timeline persists exact full graph with branch/source assumptions");
            var drive=Part(restored,"source").Drive;
            Near(drive.At(0),-1,0,"restored timeline initial condition");
            Near(drive.At(.00025),2,0,"restored timeline first edge equality");
            Near(drive.At(.00075),-3,0,"restored timeline last edge equality");
            Near(Part(restored,"source").SeriesOhms,15,0,"restored timeline keeps actual source loading");
            Check(drive.Timeline.Evidence.Reference==Attribution,"restored timeline preserves explicit owner evidence");
        }
    }
}
