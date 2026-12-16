using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeConstructionSafetyTests
    {
        public static void Run()
        {
            FullSliderTravelReserve();
            RotaryTopReserve();
            LayerStackCorners();
            CollectorEdges();
            FinishAllowance();
            MixedReviewReportsIdentity();
            MissingValueRemainsUnresolved();
            RetainedCannotUseNativeReserve();
            EveryReserveOwnsOriginalPackageId();
            FinishReserveRotatesRigidly();
            NoForcedElectricalChanges();
            AllSupportedVolumesFinite();
        }

        private static PartTemplate Pot(string kind)
        {
            return PartLibrary.Find(new ComponentDefinitionId("potentiometer." + kind + ".educational"));
        }

        private static LabProject Source(PartTemplate template)
        {
            return AddNative(new LabProject(), Other, new Placement(), template);
        }

        private static PartTemplate[] Supported()
        {
            return PartLibrary.All.Where(t => t.NewValue().Potentiometer != null || t.NewValue().Passive?.Layered != null).ToArray();
        }

        private static void FullSliderTravelReserve()
        {
            var template = Pot("slide");
            var source = Source(template);
            var package = PotentiometerPackage.ForDefinition(template.Definition.Value);
            var row = NativeBodyBounds.Inspect(source, Other);
            double right = package.Travel * .5 + package.ActuatorWidth * .5;
            double left = -right;
            Check(row.Bodies.Envelope.MaxX > right, "native slider reserve includes complete positive handle travel plus finish");
            Check(row.Bodies.Envelope.MinX < left, "native slider reserve includes complete negative handle travel plus finish");
            source.Values.TryGet(Other, out var value);
            var model = value.Potentiometer.At(0);
            source.Values.Set(Other, new PartValue(model.Primary(), potentiometer:model));
            var atLeft = NativeBodyBounds.Inspect(source, Other);
            Check(atLeft.Bodies.Envelope.MaxX == row.Bodies.Envelope.MaxX, "leftmost shaft cannot release future right-travel obstacle reserve");
            Check(atLeft.Bodies.Envelope.MinX == row.Bodies.Envelope.MinX, "leftmost shaft retains symmetric full-travel reserve");
        }

        private static void RotaryTopReserve()
        {
            var template = Pot("rotary");
            var source = Source(template);
            var package = PotentiometerPackage.ForDefinition(template.Definition.Value);
            var row = NativeBodyBounds.Inspect(source, Other);
            double top = template.Footprint.BodyHeightM * .5;
            Check(row.Bodies.Contains(new IsolatedPackagePoint(0, 0, top)), "native rotary reserve contains shaft top");
            Check(row.Bodies.Envelope.MaxZ > top, "native rotary reserve includes pointer finish above shaft top");
            Check(row.Bodies.Contains(new IsolatedPackagePoint(package.ActuatorWidth * .5, 0, top)), "native rotary reserve includes shaft outer edge");
            Check(row.Bodies.Envelope.MinZ < -template.Footprint.BodyHeightM * .5, "native rotary reserve includes underside terminals finish");
        }

        private static void LayerStackCorners()
        {
            foreach(var template in Supported().Where(t => t.NewValue().Passive?.Layered != null))
            {
                var model = template.NewValue().Passive.Layered;
                var geometry = LayeredCapacitorGeometry.Create(model, template.Footprint);
                var row = NativeBodyBounds.Inspect(Source(template), Other);
                foreach(var layer in geometry.Layers)
                {
                    var low = geometry.ToPackage(geometry.HalfLength, layer.Low, geometry.HalfWidth);
                    var high = geometry.ToPackage(-geometry.HalfLength, layer.High, -geometry.HalfWidth);
                    Check(row.Bodies.Contains(new IsolatedPackagePoint(low.X, low.Y, low.Z)), "native construction reserve contains every retained layer lower corner");
                    Check(row.Bodies.Contains(new IsolatedPackagePoint(high.X, high.Y, high.Z)), "native construction reserve contains every retained layer upper corner");
                }
            }
        }

        private static void CollectorEdges()
        {
            foreach(var template in Supported().Where(t => t.NewValue().Passive?.Layered != null))
            {
                var model = template.NewValue().Passive.Layered;
                var geometry = LayeredCapacitorGeometry.Create(model, template.Footprint);
                var row = NativeBodyBounds.Inspect(Source(template), Other);
                foreach(bool first in new[] {false, true})
                {
                    var collector = geometry.TerminalPath(first)[0];
                    Check(row.Bodies.Contains(new IsolatedPackagePoint(collector.X, collector.Y, collector.Z)), "layer reserve includes collector transition at active stack edge");
                }
                Check(row.Bodies.Envelope.MaxX > geometry.HalfLength + geometry.EdgeReserve, "layer reserve includes edge finish without scaling active area");
            }
        }

        private static void FinishAllowance()
        {
            foreach(var template in Supported())
            {
                var f = template.Footprint;
                var row = NativeBodyBounds.Inspect(Source(template), Other);
                var b = row.Bodies.Boxes[0];
                Check(b.HalfLength > f.BodyLengthM * .5, "dedicated reserve has nonzero length finish allowance");
                Check(b.HalfWidth > f.BodyWidthM * .5, "dedicated reserve has nonzero width finish allowance");
                Check(b.HalfHeight > f.BodyHeightM * .5, "dedicated reserve has nonzero height finish allowance");
                Check(b.Role != "declared-native-package-reserve", "dedicated construction remains distinguishable from footprint-only support");
            }
        }

        private static void MixedReviewReportsIdentity()
        {
            var template = Pot("trimmer");
            var source = Source(template);
            source = AddRetained(source, Owner.Value, new Placement());
            var review = MixedBodyClearance.Inspect(source, Other, new Placement());
            Check(!review.Clear && review.Conflicts.Count == 1, "dedicated trimmer collision reports actual retained owner");
            Check(review.Conflicts[0].Owner == Owner, "dedicated native collision does not reverse obstacle identity");
            Check(review.Conflicts[0].IsRetained, "dedicated native collision keeps retained role");
            Check(review.Conflicts[0].Contacts.Any(c => c.FirstRole == "native-potentiometer-full-actuator-travel"), "dedicated native collision reports actual actuator reserve role");
        }

        private static void MissingValueRemainsUnresolved()
        {
            foreach(var template in Supported())
            {
                var source = Source(template);
                source.Values.Remove(Other);
                var row = NativeBodyBounds.Inspect(source, Other);
                Check(row.Coverage == NativeBodyCoverage.Unresolved, "dedicated native coverage never invents missing construction value");
                Check(row.Bodies == null, "missing construction value has no fabricated body");
                Check(row.Reason.Contains("Missing"), "missing construction diagnosis stays actionable");
            }
        }

        private static void RetainedCannotUseNativeReserve()
        {
            var source = Project(Primitive());
            Reject(() => NativeBodyBounds.Inspect(source, Owner), "retained construction must not inherit native compound reserve");
            Check(source.PhysicalParts.Require(Owner).Carrier == null, "refused native inspection does not attach carrier");
        }

        private static void EveryReserveOwnsOriginalPackageId()
        {
            foreach(var template in Supported())
            {
                var source = Source(template);
                var row = NativeBodyBounds.Inspect(source, Other);
                Check(row.PackageId == template.Footprint.PackageId, "dedicated native reserve preserves original package identity");
                Check(row.Owner == Other, "dedicated native reserve preserves selected main owner");
                Check(source.Graph.Component(Other).Definition == template.Definition, "dedicated reserve does not convert graph definition");
            }
        }

        private static void FinishReserveRotatesRigidly()
        {
            foreach(var template in Supported())
            {
                var source = Source(template);
                var a = NativeBodyBounds.Inspect(source, Other).Bodies.Boxes[0];
                var pose = new Placement(.1, -.1, .03, Math.PI * .5);
                var b = NativeBodyBounds.Inspect(source, Other, pose).Bodies.Boxes[0];
                Near(a.HalfLength, b.HalfLength, "dedicated finish allowance rotates without changing length");
                Near(a.HalfWidth, b.HalfWidth, "dedicated finish allowance rotates without changing width");
                Near(a.HalfHeight, b.HalfHeight, "dedicated finish allowance rotates without changing height");
                Near(b.Angle, Math.PI * .5, "dedicated finish reserve follows actual quarter-turn");
            }
        }

        private static void NoForcedElectricalChanges()
        {
            foreach(var template in Supported())
            {
                var source = Source(template);
                string saved = source.ToJson();
                NativeBodyBounds.Inspect(source, Other, new Placement(.1, .1, .03, .7));
                Check(source.ToJson() == saved, "dedicated geometry inspection cannot change primary, netlist or actuator");
                Check(!source.PhysicalParts.TryGet(Other, out _), "dedicated native geometry does not force DIP variant");
                Check(source.BreadboardSeats.Seats.Count() == 0, "geometry support itself does not claim insertion");
            }
        }

        private static void AllSupportedVolumesFinite()
        {
            foreach(var template in Supported())
            {
                var row = NativeBodyBounds.Inspect(Source(template), Other);
                foreach(var box in row.Bodies.Boxes)
                {
                    double volume = 8 * box.HalfLength * box.HalfWidth * box.HalfHeight;
                    Check(double.IsFinite(volume) && volume > 0, "dedicated native body reserve has finite positive volume");
                    Check(box.HalfLength < 1 && box.HalfWidth < 1 && box.HalfHeight < 1, "dedicated native reserve remains in bounded interaction domain");
                }
                Check(row.Describe().Contains(row.PackageId), "dedicated native report includes original package for reproduction");
            }
        }
    }
}
