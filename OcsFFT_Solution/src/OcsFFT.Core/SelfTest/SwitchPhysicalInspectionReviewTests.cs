using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPhysicalInspectionReviewTests
    {
        public static void Run()
        {
            NullAssembly();
            CompleteInventory();
            PhysicalOrder();
            IndependentRoles();
            PoleAttribution();
            ExposedLength();
            Diameter();
            BoundingBox();
            NearestIdentity();
            NearestDistance();
            NonnegativeGap();
            ReedBody();
            RotaryBody();
            BankBody();
            ReversedDeclaration();
            SourceUnchanged();
            PortableInspection();
            ProvenanceDisclosure();
            GeometricLimitations();
            ReportDeterministic();
        }
        private static SwitchEducationalAssembly Assembly(SwitchPackageStyle style = SwitchPackageStyle.Toggle, int poles = 1, int positions = 2)
        {
            return SwitchEducationalFactory.Create(style, poles, positions);
        }
        private static void NullAssembly()
        {
            Reject(() => new SwitchPhysicalInspection(null), "physical inspection needs actual assembly authority");
        }
        private static void CompleteInventory()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.Count == a.Physical.Pins.Count, "every retained physical pin inspected");
            Check(report.Terminals.Select(t => t.TerminalId).Distinct().Count() == report.Terminals.Count, "physical inspection cannot duplicate terminal identity");
            Check(report.Terminals.All(t => a.Electrical.TerminalIds.Contains(t.TerminalId)), "every inspection row has actual electrical authority");
        }
        private static void PhysicalOrder()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.Select(t => t.TerminalId).SequenceEqual(a.Physical.Pins.Select(p => p.Id)), "inspection preserves independent physical declaration order");
        }
        private static void IndependentRoles()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.Count(t => t.ElectricalRole == "common") == 1, "two-way pole has one explicit common role");
            Check(report.Terminals.Count(t => t.ElectricalRole == "throw 0") == 1, "first throw role retained");
            Check(report.Terminals.Count(t => t.ElectricalRole == "throw 1") == 1, "second throw role retained");
        }
        private static void PoleAttribution()
        {
            var a = Assembly(poles: 3);
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.Count == 9, "three independent two-way poles expose nine terminals");
            Check(report.Terminals.Count(t => t.Pole == 2) == 3, "last pole owns actual common plus two throws");
            Check(report.Terminals.Select(t => t.Pole).Distinct().Count() == 3, "inspection cannot gang distinct terminal poles");
        }
        private static void ExposedLength()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            foreach (var terminal in report.Terminals)
            {
                var pin = a.Physical.Pin(terminal.TerminalId);
                Near(terminal.ExposedLengthMetres, .006, "educational exposed terminal length");
                Check(terminal.ExposedLengthMetres == pin.BodyAnchor.Distance(pin.TerminalEnd), "inspection length derived from retained endpoints");
            }
        }
        private static void Diameter()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.All(t => t.DiameterMetres == .0006), "educational diameter retained in metres");
            Check(report.Terminals.All(t => t.DiameterMetres == a.Physical.Pin(t.TerminalId).Diameter), "inspection cannot infer diameter from exposed length");
        }
        private static void BoundingBox()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            Check(report.BoundingBoxVolumeCubicMetres == a.Physical.Length * a.Physical.Width * a.Physical.Height, "inspection reports explicit bounding-box product");
            Check(report.BoundingBoxVolumeCubicMetres > 0, "body bounding volume positive");
            Check(double.IsFinite(report.BoundingBoxVolumeCubicMetres), "body bounding volume finite");
        }
        private static void NearestIdentity()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.All(t => t.TerminalId != t.NearestTerminalId), "terminal never its own nearest neighbor");
            Check(report.Terminals.All(t => a.Physical.Pins.Any(p => p.Id == t.NearestTerminalId)), "nearest neighbor resolves actual retained pin");
        }
        private static void NearestDistance()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            foreach (var t in report.Terminals)
            {
                var pin = a.Physical.Pin(t.TerminalId);
                var nearest = a.Physical.Pin(t.NearestTerminalId);
                double expected = pin.TerminalEnd.Distance(nearest.TerminalEnd) - (pin.Diameter + nearest.Diameter) / 2;
                Check(t.NearestEndpointGapMetres == expected, "reported gap uses endpoint sphere radii not anchor separation");
                Check(a.Physical.Pins.Where(p => p.Id != pin.Id).All(p => pin.TerminalEnd.Distance(p.TerminalEnd) >= pin.TerminalEnd.Distance(nearest.TerminalEnd)), "reported nearest minimizes actual endpoint separation");
            }
        }
        private static void NonnegativeGap()
        {
            var report = new SwitchPhysicalInspection(Assembly());
            Check(report.Terminals.All(t => t.NearestEndpointGapMetres > 0), "factory terminal endpoint gap strictly positive");
            Check(report.Terminals.All(t => double.IsFinite(t.NearestEndpointGapMetres)), "factory endpoint gap finite");
        }
        private static void ReedBody()
        {
            var a = Assembly(SwitchPackageStyle.GlassReed);
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.Count == 2, "reed single throw has exactly two external terminals");
            Check(a.Physical.BodyMaterial == SwitchBodyMaterial.GlassEnvelope, "reed inspection retains glass envelope authority");
            Check(report.Terminals.Count(t => t.ElectricalRole == "common") == 1, "reed terminal roles not inferred from body material");
        }
        private static void RotaryBody()
        {
            var a = Assembly(SwitchPackageStyle.Rotary, positions: 8);
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.Count == 9, "eight-way rotary retains common and all eight throws");
            Check(report.Terminals.Any(t => t.ElectricalRole == "throw 7"), "last rotary throw explicitly inspected");
        }
        private static void BankBody()
        {
            var a = Assembly(SwitchPackageStyle.DipBank, poles: 8);
            var report = new SwitchPhysicalInspection(a);
            Check(report.Terminals.Count == 16, "eight-pole bank retains sixteen physical terminals");
            Check(report.Terminals.Count(t => t.ElectricalRole == "common") == 8, "bank common inventory independent per pole");
            Check(report.Terminals.Count(t => t.Pole == 7) == 2, "last bank pole has exactly common and throw");
        }
        private static void ReversedDeclaration()
        {
            var a = Assembly();
            var reversed = new SwitchEducationalAssembly(a.Electrical, Body(a.Physical, a.Physical.Pins.Reverse()), a.Bounce);
            var report = new SwitchPhysicalInspection(reversed);
            Check(report.Terminals.First().TerminalId == a.Physical.Pins.Last().Id, "reordered body preserves independent physical declaration");
            Check(report.Terminals.Single(t => t.ElectricalRole == "common").TerminalId == a.Electrical.Routes[0].CommonPin, "role binding uses identity not physical row position");
        }
        private static void SourceUnchanged()
        {
            var doc = Document();
            string before = doc.ToJson();
            new SwitchPhysicalInspection(doc.Assembly).Report();
            Check(doc.ToJson() == before, "physical inspection and report cannot mutate retained document");
        }
        private static void PortableInspection()
        {
            var source = Document();
            var loaded = SwitchExperimentDocument.FromJson(source.ToJson());
            var a = new SwitchPhysicalInspection(source.Assembly);
            var b = new SwitchPhysicalInspection(loaded.Assembly);
            Check(a.Csv() == b.Csv(), "portable source reconstructs identical geometric inspection rows");
            Check(a.BoundingBoxVolumeCubicMetres == b.BoundingBoxVolumeCubicMetres, "portable dimensions reconstruct identical bounding volume");
        }
        private static void ProvenanceDisclosure()
        {
            var a = Assembly();
            var report = new SwitchPhysicalInspection(a);
            Check(report.ProvenanceText == a.Physical.Provenance.ToString(), "physical inspection quotes actual body evidence");
            Check(report.Report().Contains("no manufacturer ordering code"), "physical report retains educational provenance limitation");
        }
        private static void GeometricLimitations()
        {
            string text = new SwitchPhysicalInspection(Assembly()).Report();
            Check(text.Contains("not material volume"), "bounding volume not mass or material volume claim");
            Check(text.Contains("not a shortest conductor-to-conductor distance"), "endpoint gap not clearance proof");
            Check(text.Contains("Rendered cutaway internals are illustrative"), "inspection cannot upgrade illustrative internals to evidence");
        }
        private static void ReportDeterministic()
        {
            var report = new SwitchPhysicalInspection(Assembly());
            Check(report.Report() == report.Report(), "physical report repeatable");
            Check(report.Csv() == report.Csv(), "physical CSV repeatable");
        }
    }
}
