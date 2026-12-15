using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CarrierMappingBoundaryTests
    {
        public static void Run()
        {
            BareDevice();
            CompleteMapping();
            Numbers();
            FirstRow();
            SecondRow();
            NoDuplicateEnds();
            UniformPitch();
            RowGap();
            HeaderDepth();
            PackageEnds();
            BodyUnchanged();
            IdentityUnchanged();
            MissingTerminal();
            NullTerminal();
            ReplaceCarrier();
            RemoveCarrier();
            PwmMapping();
            BridgeMapping();
            ComparatorMapping();
            TwoTerminalMapping();
        }
        private static void BareDevice()
        {
            var p=Part();
            Check(p.Carrier==null,"catalog part starts without invented adapter");
            Check(p.Pins.Count>=2,"existing device has explicit terminals");
            Check(p.Pins.Distinct().Count()==p.Pins.Count,"fixture uses unique named device pins");
        }
        private static void CompleteMapping()
        {
            var bare=Part();
            var p=bare.WithCarrier();
            CheckPins(bare,p);
            Check(p.Carrier.Terminals.Count==bare.Pins.Count,"no supply, control or exposed device pin silently omitted");
            p.Carrier.RequireCompatible(p);
        }
        private static void Numbers()
        {
            var p=Adapted();
            Check(p.Carrier.Terminals.First().Number==1,"carrier orientation begins at header one");
            Check(p.Carrier.Terminals.Last().Number==p.Pins.Count,"last header number matches complete inventory");
            Check(p.Carrier.Terminals.All(t=>t.Number>0),"carrier numbers never zero-based display labels");
        }
        private static void FirstRow()
        {
            var c=Adapted().Carrier;
            var row=c.Terminals.Where(t=>t.Row==0).ToArray();
            Check(row.Length==c.Columns,"first row contains declared column count");
            Check(row.Select(t=>t.Column).SequenceEqual(Enumerable.Range(0,c.Columns)),"first row follows increasing DIP side numbering");
            Check(row.All(t=>t.HeaderEnd.Y<0),"first row on negative local-y side");
        }
        private static void SecondRow()
        {
            var c=Adapted().Carrier;
            var row=c.Terminals.Where(t=>t.Row==1).ToArray();
            Check(row.Select(t=>t.Column).SequenceEqual(Enumerable.Range(0,row.Length).Reverse()),"opposite DIP side runs back toward pin-one end");
            Check(row.All(t=>t.HeaderEnd.Y>0),"second row on positive local-y side");
            Check(row.First().Number>c.Columns,"second-row numbers continue rather than restart");
        }
        private static void NoDuplicateEnds()
        {
            var p=Adapted();
            var points=p.Carrier.Terminals.Select(t=>t.HeaderEnd).ToArray();
            Check(points.Select(point=>(point.X,point.Y,point.Z)).Distinct().Count()==points.Length,"no headers share geometric endpoint");
            Check(points.All(point=>double.IsFinite(point.X)&&double.IsFinite(point.Y)&&double.IsFinite(point.Z)),"all header endpoints finite");
        }
        private static void UniformPitch()
        {
            var c=Adapted().Carrier;
            var row=c.Terminals.Where(t=>t.Row==0).OrderBy(t=>t.Column).ToArray();
            for(int i=1;i<row.Length;i++)
            {
                Near(row[i].HeaderEnd.X-row[i-1].HeaderEnd.X,c.Pitch,"every adjacent header exactly one configured lattice pitch");
                Check(row[i].HeaderEnd.Y==row[i-1].HeaderEnd.Y,"same-side header y does not stagger");
            }
        }
        private static void RowGap()
        {
            var c=Adapted().Carrier;
            Near(c.Terminals.Max(t=>t.HeaderEnd.Y)-c.Terminals.Min(t=>t.HeaderEnd.Y),c.RowSpacing,"opposite header rows retain actual row separation");
            Near(c.RowSpacing,4*DipBreakoutCarrier.StandardPitch,"default row gap crosses existing standard board trench");
        }
        private static void HeaderDepth()
        {
            var c=Adapted().Carrier;
            Check(c.Terminals.All(t=>t.HeaderEnd.Z==-DipBreakoutCarrier.HeaderLength),"all header tips end at same independently declared insertion plane");
            Check(DipBreakoutCarrier.HeaderRadius>0,"header cross-section explicit rather than zero-radius wire");
        }
        private static void PackageEnds()
        {
            var bare=Part();
            var c=bare.WithCarrier().Carrier;
            foreach(var terminal in c.Terminals)
            {
                var original=bare.LocalEndpoint(terminal.Pin);
                Check(terminal.PackageEnd.X==original.X,"carrier routing starts at actual original package x");
                Check(terminal.PackageEnd.Y==original.Y,"carrier routing starts at actual original package y");
                Near(terminal.PackageEnd.Z,original.Z+c.BodyLift,"carrier lifts package as a rigid assembly");
            }
        }
        private static void BodyUnchanged()
        {
            var bare=Part();
            CheckOriginalPackage(bare,bare.WithCarrier());
            Check(Bytes(bare)==Bytes(bare.WithCarrier().WithoutCarrier()),"removing carrier reconstructs unchanged body record");
        }
        private static void IdentityUnchanged()
        {
            var bare=Part();
            var p=bare.WithCarrier();
            Check(p.Definition==bare.Definition,"DIP carrier is not a new device family");
            Check(p.Family==bare.Family,"DIP carrier cannot change constitutive family");
            Check(p.Name==bare.Name,"unbranded carrier cannot manufacture a commercial identity");
        }
        private static void MissingTerminal()
        {
            var c=Adapted().Carrier;
            Reject(()=>c.Terminal("missing"),"unknown named device pin cannot fall back to header one");
            Check(c.Terminals.Count==Part().Pins.Count,"failed lookup cannot synthesize header");
        }
        private static void NullTerminal()
        {
            var c=Adapted().Carrier;
            Reject(()=>c.Terminal(null),"null terminal identity refused");
            Reject(()=>c.Terminal(""),"empty terminal identity refused");
        }
        private static void ReplaceCarrier()
        {
            var p=Adapted();
            var replacement=p.WithCarrier(.002, .008);
            Check(replacement.Carrier.Pitch==.002,"explicit replacement carrier pitch adopted");
            Check(p.Carrier.Pitch==DipBreakoutCarrier.StandardPitch,"replacement leaves old immutable carrier unchanged");
            CheckOriginalPackage(p,replacement);
        }
        private static void RemoveCarrier()
        {
            var p=Adapted();
            var bare=p.WithoutCarrier();
            Check(bare.Carrier==null,"explicit removal returns original device without hidden header mapping");
            Check(p.Carrier!=null,"removal leaves source immutable carrier intact");
            CheckOriginalPackage(p,bare);
        }
        private static void PwmMapping()
        {
            var bare=Part(GeneralIcFunction.ExternalRampPwm);
            CheckPins(bare,bare.WithCarrier());
            CheckOriginalPackage(bare,bare.WithCarrier());
        }
        private static void BridgeMapping()
        {
            var bare=Part(GeneralIcFunction.HBridgeDriver);
            CheckPins(bare,bare.WithCarrier());
            CheckOriginalPackage(bare,bare.WithCarrier());
        }
        private static void ComparatorMapping()
        {
            var bare=Part(GeneralIcFunction.OpenDrainComparator);
            CheckPins(bare,bare.WithCarrier());
            CheckOriginalPackage(bare,bare.WithCarrier());
        }
        private static void TwoTerminalMapping()
        {
            var bare=Primitive();
            var p=bare.WithCarrier();
            Check(p.Carrier.Columns==1,"two-terminal carrier has one column on each side");
            CheckPins(bare,p);
            CheckOriginalPackage(bare,p);
        }
    }
}
