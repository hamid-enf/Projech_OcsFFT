using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PackageRotationTests
    {
        internal static void Run()
        {
            StepPolicy();
            EightHeadings(NativeSource());
            EightHeadings(Project(Primitive()));
            EightHeadings(Project(Adapted()));
            ExplicitDetachment();
            NoImplicitDetachment();
            IndependentCandidates();
            MeasurementOverlayHeadings();
            ConsistentWholeTurn();
        }

        private static void ConsistentWholeTurn()
        {
            foreach(var source in new[]{NativeSource(),Project(Primitive()),Project(Adapted())})
            {
                source.State=new StateSnapshot();
                source.State.Set(new StateVariableId("rotation.saved.receipt"),.125);
                string saved=source.ToJson();
                foreach(double degrees in new[]{-360.0,0,360})
                {
                    var plan=PackageRotation.Exact(source,Owner,degrees);
                    Check(!plan.ChangesDocument,"every package uses the same full-turn no-op contract");
                    Check(plan.After().ToJson()==saved,"full-turn no-op preserves accepted state and all package data");
                    Check(source.ToJson()==saved,"full-turn planning leaves original package untouched");
                }
            }
        }

        private static void MeasurementOverlayHeadings()
        {
            var source=DropFixture.Overlay();
            var owner=DropFixture.Probe;
            source.Placements.TryGet(owner,out var original);
            string before=source.ToJson();
            foreach(int direction in new[]{-1,1})
                for(int step=1;step<=8;step++)
                {
                    var plan=PackageRotation.Exact(source,owner,direction*step*45);
                    var next=plan.After();
                    next.Placements.TryGet(owner,out var actual);
                    Near(actual.X,original.X,"passive probe rotation keeps glyph centre X");
                    Near(actual.Y,original.Y,"passive probe rotation keeps glyph centre Y");
                    Near(actual.Z,original.Z,"passive probe rotation keeps glyph height");
                    Near(NativePoseGeometry.Normalize(actual.RotationRadians-original.RotationRadians-direction*step*Math.PI/4),0,
                        "passive probe accepts every 45-degree heading in both directions");
                    ProjectDocumentChangeInventory.Inspect(source,next).RequireOnlySections(new[]{"placements"});
                    foreach(var pin in source.Graph.Component(owner).Pins)
                        Check(next.Graph.NetOf(PinId.Of(owner,pin.Name))==source.Graph.NetOf(PinId.Of(owner,pin.Name)),
                            "probe rotation keeps named loading/reference terminal "+pin.Name);
                    Check(!next.BreadboardSeats.ContainsOwner(owner),"probe heading does not invent a package insertion");
                    Check(LabProject.FromJson(next.ToJson()).Ok,"diagonal passive probe document strictly reopens");
                    Check(source.ToJson()==before,"probe heading planning preserves original accepted document");
                }
        }

        private static void StepPolicy()
        {
            foreach(double degrees in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity,
                22.5,-22.5,361,405,-405})
                Reject(()=>PackageRotation.RequireStep(degrees),"rotation rejects non-step or unbounded input");
            foreach(double degrees in new[]{-360.0,-315,-270,-225,-180,-135,-90,-45,0,45,90,135,180,225,270,315,360})
                PackageRotation.RequireStep(degrees);
            Near(PackageRotation.StepRadians,Math.PI/4,"one step is exactly 45 degrees");
        }

        private static void EightHeadings(LabProject source)
        {
            string before=source.ToJson();
            source.Placements.TryGet(Owner,out var initial);
            var current=source;
            for(int step=1;step<=8;step++)
            {
                var plan=PackageRotation.Exact(current,Owner,45);
                Check(plan.ChangesDocument,"each 45-degree step changes actual placement");
                var next=plan.After();
                Check(next.Placements.TryGet(Owner,out var pose),"rotated package retains authoritative pose");
                Near(NativePoseGeometry.Normalize(pose.RotationRadians-initial.RotationRadians-step*Math.PI/4),0,
                    "actual heading follows all eight 45-degree steps");
                Near(pose.X,initial.X,"rotation preserves free package centre X");
                Near(pose.Y,initial.Y,"rotation preserves free package centre Y");
                Near(pose.Z,initial.Z,"rotation preserves free package height");
                Check(!next.BreadboardSeats.ContainsOwner(Owner),"free heading does not fabricate contacts");
                Check(next.Graph.Component(Owner).Definition==source.Graph.Component(Owner).Definition,
                    "heading preserves real component definition");
                foreach(var pin in source.Graph.Component(Owner).Pins)
                    Check(next.Graph.NetOf(PinId.Of(Owner,pin.Name))==source.Graph.NetOf(PinId.Of(Owner,pin.Name)),
                        "heading preserves named logical net "+pin.Name);
                if(source.PhysicalParts.TryGet(Owner,out var part))
                    Check(Bytes(next.PhysicalParts.Require(Owner))==Bytes(part),
                        "rotation never rewrites retained device or carrier geometry");
                var reopened=LabProject.FromJson(next.ToJson());
                Check(reopened.Ok,"45-degree candidate strictly reopens");
                Check(source.ToJson()==before,"all headings leave original document immutable");
                current=next;
            }
            current.Placements.TryGet(Owner,out var final);
            Check(NativePoseGeometry.Same(initial,final),"eight steps return to the original pose");
            var inverse=PackageRotation.Exact(source,Owner,-45).After();
            inverse.Placements.TryGet(Owner,out var reversed);
            Near(NativePoseGeometry.Normalize(reversed.RotationRadians-initial.RotationRadians),-Math.PI/4,
                "Shift direction rotates backwards by one step");
            Reject(()=>PackageRotation.ToBench(source,Owner,45),"already free package cannot request seated detachment");
        }

        private static void ExplicitDetachment()
        {
            var source=NativePrepared(NativeSource()).Candidate();
            string before=source.ToJson();
            var plan=PackageRotation.ToBench(source,Owner,45);
            Check(source.ToJson()==before,"offered detachment is preview only until accepted");
            Check(plan.Before().ToJson()==before,"cancel/undo baseline contains original contacts");
            var candidate=plan.After();
            Check(!candidate.BreadboardSeats.ContainsOwner(Owner),"confirmed bench alternative removes every actual contact");
            Check(!candidate.Breadboards.TryGetMount(Owner,out _),"confirmed bench alternative removes mount");
            candidate.Placements.TryGet(Owner,out var pose);
            source.Placements.TryGet(Owner,out var original);
            Near(NativePoseGeometry.Normalize(pose.RotationRadians-original.RotationRadians),Math.PI/4,
                "detachment alternative retains exact requested diagonal heading");
            Check(!NativeBenchMotion.IsOverBoard(candidate,pose),"detached diagonal package is actually beside a board");
            foreach(var pin in source.Graph.Component(Owner).Pins)
                Check(candidate.Graph.NetOf(PinId.Of(Owner,pin.Name))==source.Graph.NetOf(PinId.Of(Owner,pin.Name)),
                    "explicit detachment preserves authored net identity "+pin.Name);
            Check(LabProject.FromJson(candidate.ToJson()).Ok,"detached rotated document reopens");
            Check(plan.Before().BreadboardSeats.ContainsOwner(Owner),"undo document restores actual insertion");
        }

        private static void NoImplicitDetachment()
        {
            var source=NativePrepared(NativeSource()).Candidate();
            string before=source.ToJson();
            Reject(()=>PackageRotation.Exact(source,Owner,45),"incompatible exact diagonal cannot silently unseat");
            Check(source.ToJson()==before,"failed exact diagonal preserves all original contacts and pose");
            Reject(()=>PackageRotation.ToBench(source,Owner,360),"full-turn no-op never detaches");
            Reject(()=>PackageRotation.ToBench(source,Owner,22.5),"non-step request never detaches");
            Check(source.ToJson()==before,"invalid detachment requests preserve document");
        }

        private static void IndependentCandidates()
        {
            var source=NativePrepared(NativeSource()).Candidate();
            var first=PackageRotation.ToBench(source,Owner,45);
            var second=PackageRotation.ToBench(source,Owner,-45);
            var changed=first.After();
            changed.Placements.Set(Owner,new Placement(.3,.3,.1,0));
            first.After().Placements.TryGet(Owner,out var firstPose);
            second.After().Placements.TryGet(Owner,out var secondPose);
            Check(firstPose.Z!=.1,"candidate retrieval does not expose mutable plan storage");
            Near(Math.Abs(NativePoseGeometry.Normalize(firstPose.RotationRadians-secondPose.RotationRadians)),Math.PI/2,
                "independent candidates retain opposite requested directions");
            Check(source.BreadboardSeats.ContainsOwner(Owner),"planning multiple offers never unseats source");
        }
    }
}
