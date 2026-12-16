using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeConstructionReserveTests
    {
        public static void Run()
        {
            AllManualPackages();
            AllLayeredPackages();
            ActuatorTravel();
            ShaftPositionDoesNotResize();
            LayerCoordinatesAreContained();
            RotatedConstruction();
            TranslatedConstruction();
            ConstructionReviewIsReadOnly();
            KnownCollisionStillRefused();
            SeparatedConstructionClear();
            CompoundConstructionHasDedicatedReserve();
            ProposedPoseDoesNotMutate();
        }

        private static PartTemplate[] Pots()
        {
            return PartLibrary.All.Where(t => t.NewValue().Potentiometer != null).ToArray();
        }

        private static PartTemplate[] Layered()
        {
            return PartLibrary.All.Where(t => t.NewValue().Passive?.Layered != null).ToArray();
        }

        private static NativeBodyBounds Inspect(PartTemplate template, Placement pose)
        {
            return NativeBodyBounds.Inspect(AddNative(new LabProject(), Other, pose, template), Other);
        }

        private static void AllManualPackages()
        {
            var templates = Pots();
            Check(templates.Length == 3, "native pot reserves cover rotary, slide and screw packages");
            foreach(var template in templates)
            {
                var row = Inspect(template, new Placement());
                Check(row.Coverage == NativeBodyCoverage.DeclaredFootprint, "manual package gets dedicated supported reserve: " + template.Definition);
                Check(row.Bodies != null && row.Bodies.Boxes.Count == 1, "manual reserve is explicit single complete-travel volume");
                Check(row.Bodies.Boxes[0].Role == "native-potentiometer-full-actuator-travel", "manual reserve does not masquerade as generic footprint");
                Check(row.Reason.Contains("travel"), "manual reserve scope discloses full actuator travel");
                var f = template.Footprint;
                Check(row.Bodies.Envelope.MinX <= -f.BodyLengthM * .5, "manual reserve includes declared left shell");
                Check(row.Bodies.Envelope.MaxX >= f.BodyLengthM * .5, "manual reserve includes declared right shell");
                Check(row.Bodies.Envelope.MinY <= -f.BodyWidthM * .5, "manual reserve includes declared front shell");
                Check(row.Bodies.Envelope.MaxY >= f.BodyWidthM * .5, "manual reserve includes declared rear shell");
                Check(row.Bodies.Envelope.MinZ <= -f.BodyHeightM * .5, "manual reserve includes body underside");
                Check(row.Bodies.Envelope.MaxZ >= f.BodyHeightM * .5, "manual reserve includes actuator top");
            }
        }

        private static void AllLayeredPackages()
        {
            var templates = Layered();
            Check(templates.Length > 0, "layered reserve suite has real library coverage");
            foreach(var template in templates)
            {
                var row = Inspect(template, new Placement());
                Check(row.Coverage == NativeBodyCoverage.DeclaredFootprint, "validated layer construction gets supported reserve: " + template.Definition);
                Check(row.Bodies.Boxes[0].Role == "native-layered-capacitor-construction-and-shell", "layer reserve has dedicated construction identity");
                Check(row.Reason.Contains("layer") || row.Reason.Contains("Layer"), "layer reserve scope identifies construction");
                Check(row.Bodies.Boxes[0].HalfLength > 0, "layer reserve has positive length");
                Check(row.Bodies.Boxes[0].HalfWidth > 0, "layer reserve has positive width");
                Check(row.Bodies.Boxes[0].HalfHeight > 0, "layer reserve has positive height");
            }
        }

        private static void ActuatorTravel()
        {
            foreach(var template in Pots())
            {
                var package = PotentiometerPackage.ForDefinition(template.Definition.Value);
                var bodies = Inspect(template, new Placement()).Bodies;
                foreach(double position in new[] {0.0, .25, .5, .75, 1.0})
                {
                    double x = package.ActuatorX(position);
                    double z = template.Footprint.BodyHeightM * .5 - package.ActuatorHeight * .5;
                    foreach(double sx in new[] {-1.0, 1.0})
                        foreach(double sy in new[] {-1.0, 1.0})
                            foreach(double sz in new[] {-1.0, 1.0})
                            {
                                var point = new IsolatedPackagePoint(x + sx * package.ActuatorWidth * .5,
                                    sy * package.ActuatorWidth * .5, z + sz * package.ActuatorHeight * .5);
                                Check(bodies.Contains(point), "native complete-travel reserve contains actuator corners: " + template.Definition);
                            }
                }
            }
        }

        private static void ShaftPositionDoesNotResize()
        {
            foreach(var template in Pots())
            {
                var source = AddNative(new LabProject(), Other, new Placement(), template);
                var first = NativeBodyBounds.Inspect(source, Other).Bodies.Boxes[0];
                source.Values.TryGet(Other, out var value);
                foreach(double position in new[] {0.0, .33, 1.0})
                {
                    var model = value.Potentiometer.At(position);
                    source.Values.Set(Other, new PartValue(model.Primary(), potentiometer:model));
                    var second = NativeBodyBounds.Inspect(source, Other).Bodies.Boxes[0];
                    Near(first.HalfLength, second.HalfLength, "shaft position cannot shrink reserved x travel");
                    Near(first.HalfWidth, second.HalfWidth, "shaft position cannot shrink reserved y travel");
                    Near(first.HalfHeight, second.HalfHeight, "shaft position cannot shrink reserved z travel");
                }
            }
        }

        private static void LayerCoordinatesAreContained()
        {
            foreach(var template in Layered())
            {
                var model = template.NewValue().Passive.Layered;
                var geometry = LayeredCapacitorGeometry.Create(model, template.Footprint);
                var bodies = Inspect(template, new Placement()).Bodies;
                foreach(double x in new[] {-geometry.HalfLength, geometry.HalfLength})
                    foreach(double stack in new[] {-model.StackThickness * .5, model.StackThickness * .5})
                        foreach(double width in new[] {-geometry.HalfWidth, geometry.HalfWidth})
                        {
                            var point = geometry.ToPackage(x, stack, width);
                            Check(bodies.Contains(new IsolatedPackagePoint(point.X, point.Y, point.Z)),
                                "native layer reserve contains active coordinate corners: " + template.Definition);
                        }
                if(model.IsDisc)
                {
                    for(int i = 0; i < 32; i++)
                    {
                        var point = geometry.EdgePoint(i * 2 * Math.PI / 32, model.StackThickness * .5);
                        Check(bodies.Contains(new IsolatedPackagePoint(point.X, point.Y, point.Z)),
                            "native disc reserve contains circular layer perimeter");
                    }
                }
            }
        }

        private static void RotatedConstruction()
        {
            foreach(var template in Pots().Concat(Layered()))
            {
                var zero = Inspect(template, new Placement()).Bodies.Boxes[0];
                foreach(double angle in new[] {-Math.PI, -.7, 0, Math.PI * .5, Math.PI * 2})
                {
                    var rotated = Inspect(template, new Placement(.1, -.1, .03, angle)).Bodies.Boxes[0];
                    Near(rotated.Angle, angle, "dedicated native reserve preserves represented rotation");
                    Near(rotated.HalfLength, zero.HalfLength, "native rotation does not resize local length");
                    Near(rotated.HalfWidth, zero.HalfWidth, "native rotation does not resize local width");
                    Near(rotated.HalfHeight, zero.HalfHeight, "native rotation does not resize local height");
                }
            }
        }

        private static void TranslatedConstruction()
        {
            foreach(var template in Pots().Concat(Layered()))
            {
                var a = Inspect(template, new Placement()).Bodies.Envelope;
                var b = Inspect(template, new Placement(.1, -.1, .03, 0)).Bodies.Envelope;
                Near(b.MinX - a.MinX, .1, "dedicated reserve translates lower x");
                Near(b.MaxX - a.MaxX, .1, "dedicated reserve translates upper x");
                Near(b.MinY - a.MinY, -.1, "dedicated reserve translates lower y");
                Near(b.MaxY - a.MaxY, -.1, "dedicated reserve translates upper y");
                Near(b.MinZ - a.MinZ, .03, "dedicated reserve translates lower z");
                Near(b.MaxZ - a.MaxZ, .03, "dedicated reserve translates upper z");
            }
        }

        private static void ConstructionReviewIsReadOnly()
        {
            foreach(var template in Pots().Concat(Layered()))
            {
                var source = AddNative(new LabProject(), Other, new Placement(.1, .1, .03, .3), template);
                string saved = source.ToJson();
                var first = NativeBodyBounds.Inspect(source, Other).Describe();
                var second = NativeBodyBounds.Inspect(source, Other).Describe();
                Check(first == second, "dedicated native review deterministic report");
                Check(source.ToJson() == saved, "dedicated native review does not tune model or alter pose");
            }
        }

        private static void KnownCollisionStillRefused()
        {
            foreach(var template in Pots().Concat(Layered()))
            {
                var source = AddNative(new LabProject(), Other, new Placement(.2, .1, .03, 0), template);
                source = AddRetained(source, Owner.Value, new Placement(.2, .1, .03, 0));
                var review = MixedBodyClearance.Inspect(source, Other, new Placement(.2, .1, .03, 0));
                Check(!review.Clear, "new construction support does not bypass known body collisions");
                Reject(() => review.RequireKnownClear(), "dedicated native construction collision still blocks movement");
            }
        }

        private static void SeparatedConstructionClear()
        {
            foreach(var template in Pots().Concat(Layered()))
            {
                var source = AddNative(new LabProject(), Other, new Placement(.2, .1, .03, 0), template);
                source = AddRetained(source, Owner.Value, new Placement(-.2, -.1, .03, 0));
                var review = MixedBodyClearance.Inspect(source, Other, new Placement(.2, .1, .03, 0));
                Check(review.Clear && review.Complete, "dedicated native reserve can establish known mixed-body separation");
                review.RequireKnownClear();
                Check(review.CheckedRetainedOwners == 1, "mixed-body review actually checked retained obstacle");
            }
        }

        private static void CompoundConstructionHasDedicatedReserve()
        {
            var templates = PartLibrary.All.Where(t => t.NewValue().Magnetic != null || t.NewValue().Passive?.Tuning != null).ToArray();
            Check(templates.Length > 0, "compound construction witness is not empty");
            foreach(var template in templates)
            {
                var row = Inspect(template, new Placement());
                Check(row.Coverage == NativeBodyCoverage.DeclaredFootprint, "compound family has dedicated reviewed construction path");
                Check(row.Bodies != null && row.Bodies.Boxes.All(b=>b.Role!="declared-native-package-reserve"),
                    "compound family does not use generic footprint substitution");
            }
        }

        private static void ProposedPoseDoesNotMutate()
        {
            foreach(var template in Pots().Concat(Layered()))
            {
                var source = AddNative(new LabProject(), Other, new Placement(), template);
                string saved = source.ToJson();
                var row = NativeBodyBounds.Inspect(source, Other, new Placement(.2, .1, .05, .7));
                Near(row.Bodies.Boxes[0].X, .2, "construction review uses requested candidate x");
                Near(row.Bodies.Boxes[0].Y, .1, "construction review uses requested candidate y");
                Check(source.ToJson() == saved, "proposed construction review keeps authoritative placement unchanged");
            }
        }
    }
}
