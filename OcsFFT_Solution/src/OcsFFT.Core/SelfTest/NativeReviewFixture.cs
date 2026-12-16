using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeReviewFixture
    {
        internal static Placement Pose(LabProject project)
        {
            Check(project.Placements.TryGet(Owner, out var pose), "native review fixture owns explicit pose");
            return pose;
        }
        internal static PartFootprint Footprint(LabProject project)
        {
            return PartLibrary.Resolve(project.Graph.Component(Owner), project.Values).Footprint;
        }
        internal static PinId Pin(LabProject project, int index = 0)
        {
            return PinId.Of(Owner, project.Graph.Component(Owner).Pins[index].Name);
        }
        internal static NativePoseReview Review(LabProject project, Placement? pose = null, bool allowShunt = false)
        {
            return NativePoseReview.Inspect(project, Owner, Board(project).Id, pose ?? Pose(project), allowShunt);
        }
        internal static BreadboardContactLocation Contact(LabProject project, int index = 0)
        {
            Check(project.BreadboardSeats.TryGet(Pin(project, index), out var hole), "native review fixture has requested actual contact");
            return hole;
        }
        internal static LabProject Seated(string definition = "resistor.metal-film")
        {
            return NativeKeyboardMotionTests.Centre(definition);
        }
        internal static Placement Next(LabProject project)
        {
            return NativeKeyboardMotion.Prepare(project, Owner, Board(project).Definition.PitchM, 0).Accepted;
        }
        internal static BreadboardContactLocation Target(LabProject project, Placement proposed, int index = 0)
        {
            int count = project.Graph.Component(Owner).Pins.Count;
            var point = NativePoseGeometry.Terminal(proposed, Footprint(project), index, count);
            Check(NativeSeatGeometry.TryExactHole(Board(project), point, out var hole), "authored target is an exact real aperture");
            return hole;
        }
        internal static NativeRotationDraft FreeTurn(LabProject project, double angle = .5)
        {
            return NativeRotationDraft.Prepare(project, Owner, angle);
        }
        internal static NativeLeadGeometry Lead(LabProject source, Placement? pose = null, int index = 0,
            bool legacy = false, NetId? net = null, BreadboardSeatMap seats = null)
        {
            var component = source.Graph.Component(Owner);
            return NativeLeadGeometry.Create(component, Footprint(source), pose ?? Pose(source), index,
                seats ?? source.BreadboardSeats, source.Breadboards, net ?? source.Graph.NetOf(Pin(source, index)), legacy);
        }
        internal static LabProject TerminalFixture(string definition, double turn)
        {
            var source = Native(definition);
            var footprint = Footprint(source);
            var component = source.Graph.Component(Owner);
            foreach(var strip in Board(source).Definition.Strips.Where(s => s.Kind == BreadboardContactKind.TerminalStrip))
            {
                for(int position = 0; position < 5; position++)
                {
                    var hole = new BreadboardContactLocation(Board(source).Id, new NetId(strip.Id), position, strip.Kind);
                    foreach(double heading in new[] {0.0, Math.PI / 2, Math.PI, -Math.PI / 2})
                    {
                        var pose = NativeSeatGeometry.AtTerminal(Board(source), footprint, component.Pins.Count, 0, hole, heading);
                        var insertion = NativeProjectInsertion.Prepare(source, Owner, pose);
                        if(!insertion.Ready || !NativePoseGeometry.Same(pose, insertion.Plan.Placement)) continue;
                        var seated = insertion.Candidate();
                        try
                        {
                            NativeRotationDraft.Prepare(seated, Owner, turn, NativeRotationPivot.SelectedTerminal, Pin(seated));
                            return seated;
                        }
                        catch(ArgumentException) { }
                    }
                }
            }
            throw new ArgumentException("Authored fixture found no accepted exact terminal turn for " + definition);
        }
        internal static void Has(NativePoseReview review, NativePoseProblem problem, string detail)
        {
            Check(review.Has(problem), detail);
            Check(review.Findings.Any(f => f.Problem == problem), detail + " typed retained evidence");
        }
        internal static void Stable(LabProject source, Action action, string detail)
        {
            string saved = source.ToJson();
            action();
            Check(saved == source.ToJson(), detail);
        }
    }
}
