using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchFactoryAuthorityReviewTests
    {
        public static void Run()
        {
            UnknownStyle();
            UnknownDefault();
            UnknownTransfer();
            UnknownAction();
            PoleBounds();
            PositionBounds();
            PushDefault();
            ToggleDefault();
            RockerDefault();
            SlideDefault();
            RotaryDefault();
            MicroDefault();
            LimitDefault();
            BankDefault();
            ReedDefault();
            SingleThrowPositions();
            SelectorNormallyClosed();
            BankPositions();
            NormallyClosedPush();
            NormallyClosedReed();
            NormallyClosedBank();
            EvidenceNotManufacturer();
            IndependentFactories();
            NoUnknownParameters();
        }
        private static void UnknownStyle()
        {
            Reject(() => SwitchEducationalFactory.Create((SwitchPackageStyle)999), "factory refuses unknown package style");
            Reject(() => SwitchEducationalFactory.Create((SwitchPackageStyle)(-1)), "factory refuses negative package style");
        }
        private static void UnknownDefault()
        {
            Reject(() => SwitchEducationalFactory.DefaultAction((SwitchPackageStyle)999), "public default-action query cannot silently map unknown style to maintained");
            Reject(() => SwitchEducationalFactory.DefaultAction((SwitchPackageStyle)(-1)), "negative default-action style refused");
        }
        private static void UnknownTransfer()
        {
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle, transfer: (ContactTransfer)999), "factory refuses unsupported transfer semantics");
        }
        private static void UnknownAction()
        {
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.PushButton, actionOverride: (ContactSwitchAction)999), "factory cannot accept unknown override action");
        }
        private static void PoleBounds()
        {
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle, poles: 0), "zero-pole factory body refused");
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle, poles: 9), "ninth factory pole refused");
            Check(SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle, poles: 8).Electrical.PoleCount == 8, "eighth educational pole retained");
        }
        private static void PositionBounds()
        {
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.Rotary, positions: 1), "one-position factory selector refused");
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.Rotary, positions: 9), "ninth educational position refused");
            Check(SwitchEducationalFactory.Create(SwitchPackageStyle.Rotary, positions: 8).Electrical.PositionCount == 8, "eighth educational selector position retained");
        }
        private static void PushDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.PushButton);
            Check(a.Electrical.Action == ContactSwitchAction.Momentary, "push button defaults momentary");
            Check(a.Electrical.Routes.Count == 1, "push button has explicit single throw");
            Check(SwitchEducationalFactory.DefaultAction(a.Physical.Style) == a.Electrical.Action, "push default query agrees with actual model");
        }
        private static void ToggleDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            Check(a.Electrical.Action == ContactSwitchAction.Maintained, "toggle defaults maintained");
            Check(a.Electrical.Routes.Count == 2, "toggle defaults two actual throws");
        }
        private static void RockerDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Rocker);
            Check(a.Electrical.Action == ContactSwitchAction.Maintained, "rocker defaults maintained");
            Check(a.Physical.Style == SwitchPackageStyle.Rocker, "rocker default cannot substitute toggle body");
        }
        private static void SlideDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Slide);
            Check(a.Electrical.Action == ContactSwitchAction.Maintained, "slide defaults maintained");
            Check(a.Physical.Style == SwitchPackageStyle.Slide, "slide retains independent body style");
        }
        private static void RotaryDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Rotary, positions: 4);
            Check(a.Electrical.Action == ContactSwitchAction.Maintained, "rotary defaults maintained selector");
            Check(a.Electrical.Routes.Count == 4, "rotary retains every requested actual throw");
        }
        private static void MicroDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.MicroLever);
            Check(a.Electrical.Action == ContactSwitchAction.Momentary, "micro lever defaults momentary");
            Check(a.Electrical.Routes.Count == 2, "micro lever retains actual transfer routes");
        }
        private static void LimitDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.LimitLever);
            Check(a.Electrical.Action == ContactSwitchAction.Momentary, "limit lever defaults momentary");
            Check(a.Physical.Style == SwitchPackageStyle.LimitLever, "limit lever style not converted to hidden push button");
        }
        private static void BankDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.DipBank, poles: 4);
            Check(a.Electrical.Action == ContactSwitchAction.IndependentBank, "bank defaults independent pole actuation");
            Check(a.Electrical.TerminalIds.Count == 8, "four bank poles retain eight independent terminals");
        }
        private static void ReedDefault()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.GlassReed);
            Check(a.Electrical.Action == ContactSwitchAction.MagneticHysteresis, "reed defaults explicit field hysteresis");
            Check(a.Physical.BodyMaterial == SwitchBodyMaterial.GlassEnvelope, "reed body remains glass envelope");
        }
        private static void SingleThrowPositions()
        {
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.PushButton, positions: 3), "single-throw push body cannot invent third mechanical position");
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.GlassReed, positions: 3), "reed body cannot invent third field position");
        }
        private static void SelectorNormallyClosed()
        {
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle, normallyClosed: true), "NC flag cannot overwrite explicit selector rest topology");
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.Rotary, normallyClosed: true), "rotary selector cannot infer NC closure from checkbox");
        }
        private static void BankPositions()
        {
            Reject(() => SwitchEducationalFactory.Create(SwitchPackageStyle.DipBank, positions: 3), "bank retains two positions per actual pole");
            Check(SwitchEducationalFactory.Create(SwitchPackageStyle.DipBank).Electrical.PositionCount == 2, "default bank position inventory remains explicit");
        }
        private static void NormallyClosedPush()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.PushButton, normallyClosed: true);
            Check(a.Electrical.Routes.Single().ClosedAt(0), "NC push route closes at retained rest");
            Check(!a.Electrical.Routes.Single().ClosedAt(1), "NC push route opens when actuated");
        }
        private static void NormallyClosedReed()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.GlassReed, normallyClosed: true);
            Check(a.Electrical.Routes.Single().ClosedAt(0), "NC reed explicit rest closure retained");
            Check(a.Electrical.Action == ContactSwitchAction.MagneticHysteresis, "NC reed cannot change actuation family");
        }
        private static void NormallyClosedBank()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.DipBank, poles: 4, normallyClosed: true);
            Check(a.Electrical.Routes.All(r => r.ClosedAt(0)), "NC bank explicitly closes all independent rest routes");
            Check(a.Electrical.Routes.All(r => !r.ClosedAt(1)), "NC bank explicitly opens each selected pole");
        }
        private static void EvidenceNotManufacturer()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            Check(a.Electrical.Parameters.All(p => p.Provenance.Source == SourceKind.UserDefined), "factory coefficients not promoted to manufacturer evidence");
            Check(a.Physical.Provenance.Source == SourceKind.UserDefined, "factory dimensions not promoted to dimensional drawing evidence");
            Check(a.Physical.Provenance.Reference.Contains("no manufacturer ordering code"), "factory evidence discloses absent manufacturer identity");
        }
        private static void IndependentFactories()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var b = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            Check(!ReferenceEquals(a.Electrical, b.Electrical), "separate factory calls own electrical authorities");
            Check(!ReferenceEquals(a.Physical, b.Physical), "separate factory calls own physical authorities");
            Check(!ReferenceEquals(a.Bounce, b.Bounce), "separate factory calls own bounce authorities");
        }
        private static void NoUnknownParameters()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            Check(a.Electrical.Parameters.Select(p => p.Name).OrderBy(x => x).SequenceEqual(ContactSwitchModel.Keys.OrderBy(x => x)), "factory retains exactly existing scalar input vocabulary");
            Check(a.Bounce.NormalizedToggleTimes.SequenceEqual(new[] { .1, .25, .45, .7 }), "factory deterministic bounce pattern retained not randomized");
        }
    }
}
