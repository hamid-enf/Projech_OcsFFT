using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CarrierDimensionBoundaryTests
    {
        public static void Run()
        {
            NullPart();
            PitchZero();
            PitchNegative();
            PitchLower();
            PitchUpper();
            PitchNonfinite();
            GapMinimum();
            GapUpper();
            GapNonfinite();
            FractionalGap();
            IntegralGap();
            BoardThickness();
            DeviceClearance();
            OriginalEndsClear();
            BoardLength();
            BoardWidth();
            AllHeadersInsideBoard();
            CarrierSpan();
            BareSpanRestored();
            DifferentLattices();
        }
        private static void NullPart()
        {
            Reject(()=>DipBreakoutCarrier.Create(null),"carrier cannot infer a package from absent device");
        }
        private static void PitchZero()
        {
            Reject(()=>Part().WithCarrier(0,.01),"zero pitch cannot collapse headers");
            Reject(()=>Part().WithCarrier(-0.0,.01),"signed zero pitch refused");
        }
        private static void PitchNegative()
        {
            Reject(()=>Part().WithCarrier(-.00254,.01),"negative pitch cannot reverse numbering implicitly");
        }
        private static void PitchLower()
        {
            Reject(()=>Part().WithCarrier(.000999,.004),"pitch below existing geometric support refused");
            var p=Part().WithCarrier(.001,.004);
            Check(p.Carrier.Pitch==.001,"minimum supported explicit lattice retained");
            Check(p.Carrier.RowSpacing==.004,"minimum pitch does not silently reduce row separation");
        }
        private static void PitchUpper()
        {
            Reject(()=>Part().WithCarrier(.010001,.04),"pitch above mechanical support refused");
            var p=Part().WithCarrier(.01,.04);
            Check(p.Carrier.Pitch==.01,"maximum supported pitch retained");
            Check(p.Carrier.Columns==(p.Pins.Count+1)/2,"large lattice cannot change header inventory");
        }
        private static void PitchNonfinite()
        {
            Reject(()=>Part().WithCarrier(double.NaN,.01),"NaN pitch refused");
            Reject(()=>Part().WithCarrier(double.PositiveInfinity,.01),"infinite pitch refused");
            Reject(()=>Part().WithCarrier(double.NegativeInfinity,.01),"negative infinite pitch refused");
        }
        private static void GapMinimum()
        {
            Reject(()=>Part().WithCarrier(.002,.003),"row separation below two lattice pitches refused");
            var p=Part().WithCarrier(.002,.004);
            Check(p.Carrier.RowSpacing==.004,"minimum explicit row separation retained");
            Check(p.Carrier.Terminals.All(t=>Math.Abs(t.HeaderEnd.Y)==.002),"minimum row separation reflected by actual header points");
        }
        private static void GapUpper()
        {
            Reject(()=>Part().WithCarrier(.002,.102),"carrier separation above supported mechanical envelope refused");
            var p=Part().WithCarrier(.002,.1);
            Check(p.Carrier.RowSpacing==.1,"maximum supported explicit row separation retained");
        }
        private static void GapNonfinite()
        {
            Reject(()=>Part().WithCarrier(.002,double.NaN),"NaN row separation refused");
            Reject(()=>Part().WithCarrier(.002,double.PositiveInfinity),"infinite row separation refused");
            Reject(()=>Part().WithCarrier(.002,double.NegativeInfinity),"negative infinite separation refused");
        }
        private static void FractionalGap()
        {
            Reject(()=>Part().WithCarrier(.00254,.01),"off-lattice row spacing cannot be rounded into a fabricated hole fit");
            Reject(()=>Part().WithCarrier(.002,.009),"half-pitch row spacing refused");
        }
        private static void IntegralGap()
        {
            var p=Part().WithCarrier(.002, .012);
            Check(p.Carrier.RowSpacing==.012,"explicit six-pitch row spacing retained exactly");
            Near(p.Carrier.RowSpacing/p.Carrier.Pitch,6,"row separation independently integral");
            Check(p.Carrier.Terminals.Count==p.Pins.Count,"row separation cannot change terminal count");
        }
        private static void BoardThickness()
        {
            Check(DipBreakoutCarrier.BoardThickness==.0016,"PCB thickness explicit independent geometry");
            Check(DipBreakoutCarrier.HeaderLength==.006,"header length explicit independent geometry");
            Near(DipBreakoutCarrier.HeaderRadius,DipBreakoutCarrier.HeaderWidth/Math.Sqrt(2),"square header uses circumscribed radius for aperture clearance");
        }
        private static void DeviceClearance()
        {
            var bare=Part();
            var p=bare.WithCarrier();
            var original=ProjectPhysicalEnvelope.Create(bare,new Placement(0,0,0,0));
            Check(original.MinZ+p.Carrier.BodyLift>DipBreakoutCarrier.BoardThickness*.5,"entire original body clears top of carrier");
            Check(p.Carrier.BodyLift>0,"carrier lifts device rather than sinking headers through device");
        }
        private static void OriginalEndsClear()
        {
            var c=Adapted().Carrier;
            Check(c.Terminals.All(t=>t.PackageEnd.Z>DipBreakoutCarrier.BoardThickness*.5),"original lead ends not sunk into breadboard or PCB by display rescaling");
            Check(c.Terminals.All(t=>t.HeaderEnd.Z<0),"only separate header terminals enter breadboard plane");
        }
        private static void BoardLength()
        {
            var c=Adapted().Carrier;
            Check(c.Length>=(c.Columns+1)*c.Pitch,"carrier length includes header end margins");
            Check(c.Length>0&&c.Length<=.5,"carrier length within declared mechanical support");
        }
        private static void BoardWidth()
        {
            var c=Adapted().Carrier;
            Check(c.Width>=c.RowSpacing+.002,"carrier width includes margin outside header rows");
            Check(c.Width>0&&c.Width<=.5,"carrier width finite and bounded");
        }
        private static void AllHeadersInsideBoard()
        {
            var c=Adapted().Carrier;
            Check(c.Terminals.All(t=>Math.Abs(t.HeaderEnd.X)<c.Length*.5),"all headers lie inside carrier x outline");
            Check(c.Terminals.All(t=>Math.Abs(t.HeaderEnd.Y)<c.Width*.5),"all headers lie inside carrier y outline");
            Check(c.Terminals.All(t=>t.PackageEnd.Z>t.HeaderEnd.Z),"package routing starts above header tips");
        }
        private static void CarrierSpan()
        {
            var bare=Part();
            var p=bare.WithCarrier();
            Check(p.Span>=bare.Span,"carrier never shrinks placement clearance");
            Check(p.Span>=p.Carrier.Length&&p.Span>=p.Carrier.Width,"staging clearance includes carrier outline");
        }
        private static void BareSpanRestored()
        {
            var bare=Part();
            var stripped=bare.WithCarrier().WithoutCarrier();
            Check(stripped.Span==bare.Span,"removing mechanical carrier restores original span");
            Check(stripped.Pins.SequenceEqual(bare.Pins),"removing outline cannot remove device terminal");
        }
        private static void DifferentLattices()
        {
            var bare=Part();
            var first=bare.WithCarrier(.002,.008);
            var second=bare.WithCarrier(.003,.012);
            Check(first.Carrier.Pitch!=second.Carrier.Pitch,"different boards retain different actual header lattices");
            CheckPins(bare,first);
            CheckPins(bare,second);
            CheckOriginalPackage(first,second);
        }
    }
}
