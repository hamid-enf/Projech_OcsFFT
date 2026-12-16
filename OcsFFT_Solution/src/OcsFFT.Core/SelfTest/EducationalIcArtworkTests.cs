using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class EducationalIcArtworkTests
    {
        public static void Run()
        {
            ChannelInventory();
            PackageContainment();
            ExtremeAspectRatios();
            ScaledBoxes();
            ScaledLines();
            RoleCoverage();
            StageSeparation();
            CompensationGap();
            PositiveVolumes();
            FiniteLines();
            DeterministicInventory();
            IndependentPlans();
            ImmutableCollections();
            InvalidDimensions();
            InvalidChannels();
            InvalidBoxes();
            InvalidLines();
            ScopeIsExplicit();
        }

        private static EducationalIcArtwork Plan(int channels = 1)
        {
            return EducationalIcArtwork.Amplifier(.020, .008, .003, channels);
        }

        private static void ChannelInventory()
        {
            foreach(int channels in new[] {1, 2, 3, 4})
            {
                var plan = Plan(channels);
                Check(plan.Channels == channels, "IC artwork retains requested independent channel count");
                Check(plan.Boxes.Count(b => b.Role == IcArtworkRole.InputStage) == channels * 2, "IC artwork has differential input pair per channel");
                Check(plan.Boxes.Count(b => b.Role == IcArtworkRole.GainStage) == channels, "IC artwork has separate gain stage per channel");
                Check(plan.Boxes.Count(b => b.Role == IcArtworkRole.OutputStage) == channels * 2, "IC artwork has illustrative output pair per channel");
                Check(plan.Boxes.Count(b => b.Role == IcArtworkRole.Compensation) == channels * 2, "IC artwork has paired compensation plates per channel");
                Check(plan.Boxes.Count(b => b.Role == IcArtworkRole.BondPad) == channels * 6, "IC artwork pads scale with channels without changing solver pin inventory");
                Check(plan.Boxes.Count(b => b.Role == IcArtworkRole.Die) == 1, "IC artwork shares one die substrate");
                Check(plan.Boxes.Count(b => b.Role == IcArtworkRole.Index) == 1, "IC artwork has one orientation index");
            }
        }

        private static void PackageContainment()
        {
            foreach(int channels in new[] {1, 2, 3, 4})
            {
                var plan = Plan(channels);
                Check(plan.IsContained(), "IC functional artwork remains inside package dimensions");
                foreach(var box in plan.Boxes)
                {
                    Check(Math.Abs(box.X) + box.Length * .5 <= plan.Length * .5, "IC artwork box length remains internal");
                    Check(Math.Abs(box.Y) + box.Width * .5 <= plan.Width * .5, "IC artwork box width remains internal");
                    Check(Math.Abs(box.Z) + box.Height * .5 <= plan.Height * .5, "IC artwork box height remains internal");
                }
            }
        }

        private static void ExtremeAspectRatios()
        {
            foreach(var dimensions in new[]
            {
                (1e-6, 1e-6, 1e-6),
                (1.0, 1e-6, 1e-6),
                (1e-6, 1.0, 1e-6),
                (1e-6, 1e-6, 1.0),
                (1.0, 1.0, 1e-6),
                (.012, .006, .001),
                (.05, .02, .006)
            })
            {
                foreach(int channels in new[] {1, 2, 3, 4})
                {
                    var plan = EducationalIcArtwork.Amplifier(dimensions.Item1, dimensions.Item2, dimensions.Item3, channels);
                    Check(plan.IsContained(), "IC stroke radius scales to smallest package dimension");
                    Check(plan.Lines.All(l => l.Radius > 0), "IC extremely thin package still has positive represented stroke");
                }
            }
        }

        private static void ScaledBoxes()
        {
            foreach(int channels in new[] {1, 2, 3, 4})
            {
                var original = Plan(channels);
                var scaled = EducationalIcArtwork.Amplifier(.04, .016, .006, channels);
                Check(original.Boxes.Count == scaled.Boxes.Count, "IC scaling does not duplicate box topology");
                for(int i = 0; i < original.Boxes.Count; i++)
                {
                    var a = original.Boxes[i];
                    var b = scaled.Boxes[i];
                    Check(a.Role == b.Role, "IC scaling keeps semantic role");
                    Near(b.X, a.X * 2, "IC box centre x scales");
                    Near(b.Y, a.Y * 2, "IC box centre y scales");
                    Near(b.Z, a.Z * 2, "IC box centre z scales");
                    Near(b.Length, a.Length * 2, "IC box length scales");
                    Near(b.Width, a.Width * 2, "IC box width scales");
                    Near(b.Height, a.Height * 2, "IC box height scales");
                }
            }
        }

        private static void ScaledLines()
        {
            var original = Plan(3);
            var scaled = EducationalIcArtwork.Amplifier(.04, .016, .006, 3);
            Check(original.Lines.Count == scaled.Lines.Count, "IC scaling keeps interconnect inventory");
            for(int i = 0; i < original.Lines.Count; i++)
            {
                var a = original.Lines[i];
                var b = scaled.Lines[i];
                Near(b.Start.X, a.Start.X * 2, "IC line start x scales");
                Near(b.Start.Y, a.Start.Y * 2, "IC line start y scales");
                Near(b.Start.Z, a.Start.Z * 2, "IC line start z scales");
                Near(b.End.X, a.End.X * 2, "IC line end x scales");
                Near(b.End.Y, a.End.Y * 2, "IC line end y scales");
                Near(b.End.Z, a.End.Z * 2, "IC line end z scales");
                Near(b.Radius, a.Radius * 2, "IC line thickness scales");
            }
        }

        private static void RoleCoverage()
        {
            var plan = Plan(4);
            foreach(var role in new[] {IcArtworkRole.Die, IcArtworkRole.Passivation,
                IcArtworkRole.BondPad, IcArtworkRole.InputStage, IcArtworkRole.GainStage,
                IcArtworkRole.OutputStage, IcArtworkRole.Compensation, IcArtworkRole.Index})
                Check(plan.Boxes.Any(b => b.Role == role), "IC artwork implements visual role: " + role);
            Check(plan.Lines.All(l => l.Role == IcArtworkRole.Interconnect), "IC functional wiring uses explicit metal role");
        }

        private static void StageSeparation()
        {
            foreach(int channels in new[] {1, 2, 3, 4})
            {
                var plan = Plan(channels);
                var gains = plan.Boxes.Where(b => b.Role == IcArtworkRole.GainStage).OrderBy(b => b.X).ToArray();
                for(int i = 1; i < gains.Length; i++)
                    Check(gains[i - 1].X + gains[i - 1].Length * .5 < gains[i].X - gains[i].Length * .5,
                        "IC repeated channel stages have visible isolation gap");
                var inputs = plan.Boxes.Where(b => b.Role == IcArtworkRole.InputStage).ToArray();
                Check(inputs.All(b => Math.Abs(b.Y) > b.Width * .5), "IC differential input halves remain visually distinct");
            }
        }

        private static void CompensationGap()
        {
            foreach(int channels in new[] {1, 2, 3, 4})
            {
                var plates = Plan(channels).Boxes.Where(b => b.Role == IcArtworkRole.Compensation).ToArray();
                for(int i = 0; i < plates.Length; i += 2)
                {
                    Check(plates[i].X + plates[i].Length * .5 < plates[i + 1].X - plates[i + 1].Length * .5,
                        "IC compensation capacitor plates do not merge into one block");
                    Near(plates[i].Y, plates[i + 1].Y, "IC compensation plates align in y");
                    Near(plates[i].Z, plates[i + 1].Z, "IC compensation plates align in z");
                }
            }
        }

        private static void PositiveVolumes()
        {
            foreach(var box in Plan(4).Boxes)
            {
                Check(double.IsFinite(box.Length * box.Width * box.Height), "IC artwork volume remains finite");
                Check(box.Length * box.Width * box.Height > 0, "IC artwork volume remains positive");
                Check(Enum.IsDefined(typeof(IcArtworkRole), box.Role), "IC box role is a known material semantic");
            }
        }

        private static void FiniteLines()
        {
            foreach(var line in Plan(4).Lines)
            {
                double dx = line.End.X - line.Start.X;
                double dy = line.End.Y - line.Start.Y;
                double dz = line.End.Z - line.Start.Z;
                Check(dx * dx + dy * dy + dz * dz > 0, "IC artwork has no zero-length rods");
                Check(double.IsFinite(line.Radius) && line.Radius > 0, "IC artwork line radius finite and positive");
            }
        }

        private static void DeterministicInventory()
        {
            var first = Plan(4);
            var second = Plan(4);
            Check(first.Boxes.Count == second.Boxes.Count && first.Lines.Count == second.Lines.Count, "IC artwork deterministic topology");
            for(int i = 0; i < first.Boxes.Count; i++)
            {
                Check(first.Boxes[i].X == second.Boxes[i].X, "IC deterministic box x");
                Check(first.Boxes[i].Y == second.Boxes[i].Y, "IC deterministic box y");
                Check(first.Boxes[i].Role == second.Boxes[i].Role, "IC deterministic box role");
            }
        }

        private static void IndependentPlans()
        {
            var first = Plan(1);
            var second = Plan(4);
            Check(first.Channels == 1 && second.Channels == 4, "IC plan construction has no global mutable channel state");
            Check(first.Boxes.Count != second.Boxes.Count, "IC independent channel inventories stay distinct");
            Check(first.IsContained() && second.IsContained(), "IC independent plan creation preserves earlier geometry");
        }

        private static void ImmutableCollections()
        {
            var plan = Plan();
            Check(!(plan.Boxes is IcArtworkBox[]), "IC artwork does not expose mutable box array");
            Check(!(plan.Lines is IcArtworkLine[]), "IC artwork does not expose mutable line array");
            var boxes = (System.Collections.Generic.IList<IcArtworkBox>)plan.Boxes;
            var lines = (System.Collections.Generic.IList<IcArtworkLine>)plan.Lines;
            SelfTestHost.CheckThrows<NotSupportedException>(() => boxes.Clear(), "IC boxes cannot be cleared through collection interface");
            SelfTestHost.CheckThrows<NotSupportedException>(() => lines.Clear(), "IC lines cannot be cleared through collection interface");
        }

        private static void InvalidDimensions()
        {
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1, 1e-7, 1.001})
            {
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => EducationalIcArtwork.Amplifier(invalid, .01, .003), "IC invalid length rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => EducationalIcArtwork.Amplifier(.02, invalid, .003), "IC invalid width rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => EducationalIcArtwork.Amplifier(.02, .01, invalid), "IC invalid height rejected");
            }
        }

        private static void InvalidChannels()
        {
            foreach(int invalid in new[] {int.MinValue, -1, 0, 5, int.MaxValue})
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => EducationalIcArtwork.Amplifier(.02, .01, .003, invalid), "IC invalid channel count rejected");
        }

        private static void InvalidBoxes()
        {
            Reject(() => new IcArtworkBox(0, 0, 0, .1, .1, .1, (IcArtworkRole)99), "IC unknown box role rejected");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new IcArtworkBox(double.NaN, 0, 0, .1, .1, .1, IcArtworkRole.Die), "IC nonfinite box origin rejected");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new IcArtworkBox(0, 0, 0, 0, .1, .1, IcArtworkRole.Die), "IC zero box dimension rejected");
        }

        private static void InvalidLines()
        {
            var origin = new IsolatedPackagePoint(0, 0, 0);
            var end = new IsolatedPackagePoint(.01, 0, 0);
            Reject(() => new IcArtworkLine(origin, origin, .001, IcArtworkRole.Interconnect), "IC zero-length line rejected");
            Reject(() => new IcArtworkLine(origin, end, .001, (IcArtworkRole)99), "IC unknown line role rejected");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new IcArtworkLine(origin, end, double.NaN, IcArtworkRole.Interconnect), "IC nonfinite radius rejected");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new IcArtworkLine(origin, end, 0, IcArtworkRole.Interconnect), "IC zero radius rejected");
        }

        private static void ScopeIsExplicit()
        {
            Check(EducationalIcArtwork.Scope.Contains("not manufacturer"), "IC artwork does not claim manufacturer die fidelity");
            Check(EducationalIcArtwork.Scope.Contains("No solver terminals"), "IC artwork cannot be interpreted as new electrical topology");
        }
    }
}
