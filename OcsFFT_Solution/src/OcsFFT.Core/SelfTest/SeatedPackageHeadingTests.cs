using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    /// <summary>
    /// A diagonal package cannot obtain fictitious contacts on a rectangular
    /// breadboard. Verify exact insertion or the separately confirmed bench
    /// alternative, including the original real insertion in Undo/Redo.
    /// </summary>
    internal static class SeatedPackageHeadingTests
    {
        private static readonly ComponentInstanceId Owner=CarrierBoundaryFixture.Owner;
        internal static void Run()
        {
            foreach(string definition in new[]{"resistor.metal-film","capacitor.ceramic.x7r","led.red.generic",
                "potentiometer.rotary.educational","potentiometer.slide.educational","potentiometer.trimmer.educational"})
            {
                try { Inspect(DropFixture.Seated(definition),definition); }
                catch(Exception error) { Failure(definition,error); }
            }
            foreach(var create in new Func<LabProject>[] {MountMotionFixture.SeatedPrimitive,MountMotionFixture.SeatedIc})
            {
                try
                {
                    var source=create();
                    Inspect(source,source.Graph.Component(Owner).Definition.Value+" / explicit carrier");
                }
                catch(Exception error) { Failure("retained seated fixture",error); }
            }
        }
        private static void Inspect(LabProject source,string label)
        {
            Check(source.BreadboardSeats.ContainsOwner(Owner),label+" / fixture has actual original insertion");
            string saved=source.ToJson();
            source.Placements.TryGet(Owner,out var original);
            for(int direction=-1;direction<=1;direction+=2)
                for(int step=1;step<8;step++)
                {
                    try
                    {
                        double degrees=direction*step*45;
                        ProjectPublicationPlan exact=null;
                        try { exact=PackageRotation.Exact(source,Owner,degrees); }
                        catch(ArgumentException) { }
                        if(exact!=null)
                        {
                            var candidate=exact.After();
                            candidate.Placements.TryGet(Owner,out var pose);
                            Near(pose.X,original.X,label+" / exact turn preserves centre X");
                            Near(pose.Y,original.Y,label+" / exact turn preserves centre Y");
                            Near(pose.Z,original.Z,label+" / exact turn preserves insertion depth");
                            Heading(pose,original,degrees,label);
                            Check(candidate.BreadboardSeats.ContainsOwner(Owner),label+" / exact turn retains actual insertion");
                            Check(candidate.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner)==source.Graph.Component(Owner).Pins.Count,
                                label+" / exact turn has one actual contact per named terminal");
                            Connections(source,candidate,label);
                            VerifyHistory(source,exact,label+" / exact "+degrees);
                        }
                        // This is an explicit independent option, never an
                        // automatic consequence of a failed renderer publish.
                        var alternative=PackageRotation.ToBench(source,Owner,degrees);
                        Check(alternative.MatchesBefore(source),label+" / detachment offer retains exact reviewed insertion");
                        var detached=alternative.After();
                        detached.Placements.TryGet(Owner,out var benchPose);
                        Heading(benchPose,original,degrees,label);
                        Check(!detached.BreadboardSeats.ContainsOwner(Owner),label+" / confirmed alternative removes all owned actual seats");
                        Check(!detached.Breadboards.TryGetMount(Owner,out _),label+" / alternative has no misleading old board mount");
                        Check(!NativeBenchMotion.IsOverBoard(detached,benchPose),label+" / alternative is on clear bench, not visibly inserted");
                        Connections(source,detached,label);
                        if(source.PhysicalParts.TryGet(Owner,out var physical))
                            Check(CarrierBoundaryFixture.Bytes(physical)==CarrierBoundaryFixture.Bytes(detached.PhysicalParts.Require(Owner)),
                                label+" / native device and carrier construction unchanged");
                        VerifyHistory(source,alternative,label+" / confirmed detachment "+degrees);
                        Check(source.ToJson()==saved,label+" / both reviewed options leave original insertion untouched");
                    }
                    catch(Exception error) { Failure(label+" / "+direction*step*45,error); }
                }
        }
        private static void Heading(Placement actual,Placement original,double degrees,string label)
            =>Near(NativePoseGeometry.Normalize(actual.RotationRadians-original.RotationRadians-degrees*Math.PI/180),0,
                label+" / original package follows exact requested 45-degree multiple");
        private static void Connections(LabProject before,LabProject after,string label)
        {
            var component=before.Graph.Component(Owner);
            Check(component.Definition==after.Graph.Component(Owner).Definition,label+" / original component model retained");
            foreach(var pin in component.Pins)
                Check(before.Graph.NetOf(PinId.Of(Owner,pin.Name))==after.Graph.NetOf(PinId.Of(Owner,pin.Name)),
                    label+" / original authored net follows named terminal "+pin.Name);
            Check(LabProject.FromJson(after.ToJson()).Ok,label+" / exact diagonal candidate strictly reopens");
        }
        private static void VerifyHistory(LabProject source,ProjectPublicationPlan plan,string label)
        {
            var workspace=new PublicationFixture.Workspace(source);
            var journal=new ProjectPublicationJournal(source);
            journal.Apply(plan.Label,plan.Before(),ignored=>plan.After(),workspace.Read,workspace.Publish).RequireAccepted();
            Check(plan.MatchesAfter(workspace.Read()),label+" / accepted candidate readback");
            journal.Undo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(plan.MatchesBefore(workspace.Read()),label+" / undo restores whole original insertion document");
            foreach(var seat in source.BreadboardSeats.Seats)
                Check(workspace.Current.BreadboardSeats.TryGet(seat.Pin,out var location)&&location.Equals(seat.Location),
                    label+" / undo restores original named real aperture "+seat.Pin);
            journal.Redo(workspace.Read,workspace.Publish).RequireAccepted();
            Check(plan.MatchesAfter(workspace.Read()),label+" / redo restores exact approved candidate without a new fit search");
        }
        private static void Near(double actual,double expected,string detail)
            =>Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-9,detail);
        private static void Failure(string label,Exception error)
            =>Check(false,label+" / "+error.GetType().Name+": "+error.Message);
        private static void Check(bool value,string detail)
            =>SelfTestHost.Check(value,"seated eight-heading package: "+detail);
    }
}
