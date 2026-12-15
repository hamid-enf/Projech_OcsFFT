using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentedPinContractBoundaryTests
    {
        public static void Run()
        {
            Thermistor();
            Platinum();
            Photodiode();
            Hall();
            LinearRegulator();
            SwitchingRegulator();
            InstrumentationAmplifier();
            HighSpeedAmplifier();
            ConnectorSinglePath();
            ConnectorMaximumPaths();
            ConnectorPathBounds();
            EducationalFamilyInventory();
            EducationalAnchors();
            EducationalEnds();
            EducationalNumbering();
            EducationalMaterials();
            EducationalEvidence();
            ConnectorSpanMonotonic();
            ClonePreservesLawIndependentGeometry();
            NonconnectorRequestedCount();
            ContractStableAfterFailure();
            InventoryStableAfterCopyFailure();
        }
        private static void Contract(InstrumentedFamily family,string[] names)
        {
            var expected=InstrumentedPackage.PinContract(family);
            var package=Package(family);
            Check(expected.SequenceEqual(names),"existing explicit electrical pin contract retained for "+family);
            Check(package.Pins.Select(p=>p.Id).SequenceEqual(names),"educational physical contract matches existing electrical labels for "+family);
            Check(expected.Count==package.Pins.Count,"declared/physical cardinality agrees for "+family);
            Check(package.Family==family,"physical construction retains requested family "+family);
        }
        private static void Thermistor()
        {
            Contract(InstrumentedFamily.NtcThermistor,new[] {"1","2"});
            var p=Package();
            Check(p.WindowDiameter==0,"thermistor retains nonoptical construction");
            Check(p.MovingClearance==0,"thermistor retains stationary construction");
        }
        private static void Platinum()
        {
            Contract(InstrumentedFamily.PlatinumRtd,new[] {"1","2"});
            var p=Package(InstrumentedFamily.PlatinumRtd);
            Check(p.Pins[0].Number!=p.Pins[1].Number,"RTD retains distinct physical numbers");
            Check(p.WindowDiameter==0,"RTD retains no invented optical aperture");
        }
        private static void Photodiode()
        {
            Contract(InstrumentedFamily.Photodiode,new[] {"A","K"});
            var p=Package(InstrumentedFamily.Photodiode);
            Check(p.WindowDiameter>0,"photodiode retains independently modeled aperture");
            Check(p.MovingClearance==0,"photodiode does not acquire moving connector half");
        }
        private static void Hall()
        {
            Contract(InstrumentedFamily.HallVoltageSensor,new[] {"VCC","GND","OUT"});
            var p=Package(InstrumentedFamily.HallVoltageSensor);
            Check(p.Pins[1].Id=="GND","Hall supply reference stays explicit physical label");
            Check(p.Pins[2].Id=="OUT","Hall output not interchanged with supply");
        }
        private static void LinearRegulator()
        {
            Contract(InstrumentedFamily.LinearRegulator,new[] {"IN","GND","OUT"});
            var p=Package(InstrumentedFamily.LinearRegulator);
            Check(p.Pins[0].Id=="IN","linear regulator input pin retained");
            Check(p.WindowDiameter==0,"linear regulator does not acquire optical construction");
        }
        private static void SwitchingRegulator()
        {
            Contract(InstrumentedFamily.SynchronousBuck,new[] {"VIN","GND","VOUT","EN"});
            var p=Package(InstrumentedFamily.SynchronousBuck);
            Check(p.Pins[3].Id=="EN","existing power-switching enable terminal remains required");
            Check(p.Length>0&&p.Width>0&&p.Height>0,"power-switching package keeps explicit body geometry");
        }
        private static void InstrumentationAmplifier()
        {
            Contract(InstrumentedFamily.InstrumentationAmplifier,new[] {"IN+","IN-","V-","RG1","RG2","REF","OUT","V+"});
            var p=Package(InstrumentedFamily.InstrumentationAmplifier);
            Check(p.Pins[3].Id=="RG1"&&p.Pins[4].Id=="RG2","instrumentation gain endpoints remain separately exposed");
            Check(p.Pins[5].Id=="REF","instrumentation output reference not omitted");
        }
        private static void HighSpeedAmplifier()
        {
            Contract(InstrumentedFamily.HighSpeedAmplifier,new[] {"IN+","IN-","V-","OUT","V+"});
            var p=Package(InstrumentedFamily.HighSpeedAmplifier);
            Check(p.Pins[0].Id!=p.Pins[1].Id,"differential amplifier inputs remain distinct");
            Check(p.Pins[2].Id=="V-"&&p.Pins[4].Id=="V+","amplifier supply polarities remain explicit");
        }
        private static void ConnectorSinglePath()
        {
            var p=InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,1);
            Check(p.Pins.Count==2,"single connector path retains both mating endpoints");
            Check(p.Pins[0].Id=="P1.A"&&p.Pins[1].Id=="P1.B","single path endpoints retain pair mapping");
            Check(p.MovingClearance>0,"single connector path retains physical moving-half clearance");
        }
        private static void ConnectorMaximumPaths()
        {
            var p=InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,16);
            Check(p.Pins.Count==32,"sixteen connector paths fit bounded maximum pin inventory");
            Check(p.Pins.Select(v=>v.Id).Distinct().Count()==32,"maximum connector identities remain distinct");
            Check(p.Pins.Select(v=>v.Number).Distinct().Count()==32,"maximum connector physical numbers remain distinct");
            Check(p.Pins[31].Id=="P16.B","last supported connector endpoint retained");
        }
        private static void ConnectorPathBounds()
        {
            Reject(()=>InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,0),"zero connector path inventory refused");
            Reject(()=>InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,-1),"negative connector path inventory refused");
            Reject(()=>InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,17),"connector path count beyond physical budget refused");
        }
        private static void EducationalFamilyInventory()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var p=Package(family);
                Check(p.Pins.Count>=2&&p.Pins.Count<=32,"existing family remains within supported physical pin budget");
                Check(p.Pins.All(pin=>pin!=null),"educational family cannot contain null physical terminal");
                Check(p.Pins.Select(pin=>pin.Id).Distinct(StringComparer.Ordinal).Count()==p.Pins.Count,"educational family actual ids distinct");
            }
        }
        private static void EducationalAnchors()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var p=Package(family);
                foreach(var pin in p.Pins)
                {
                    Check(Math.Abs(pin.X)<=p.Length/2+1e-12,"educational lead anchor inside body X support");
                    Check(Math.Abs(pin.Y)<=p.Width/2+1e-12,"educational lead anchor inside body Y support");
                    Check(Math.Abs(pin.Z)<=p.Height/2+1e-12,"educational lead anchor inside body Z support");
                }
            }
        }
        private static void EducationalEnds()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var p=Package(family);
                Check(p.Pins.All(pin=>double.IsFinite(pin.EndX)&&double.IsFinite(pin.EndY)&&double.IsFinite(pin.EndZ)),"all educational physical endpoints finite");
                Check(p.Pins.All(pin=>pin.X!=pin.EndX||pin.Y!=pin.EndY||pin.Z!=pin.EndZ),"all educational physical leads explicitly exposed");
                Check(p.MaximumSpan>0&&double.IsFinite(p.MaximumSpan),"all educational spans finite and positive");
            }
        }
        private static void EducationalNumbering()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var p=Package(family);
                Check(p.Pins.Select(pin=>pin.Number).SequenceEqual(Enumerable.Range(1,p.Pins.Count)),"educational numbering remains explicit one-based inventory");
                Check(p.Pins.All(pin=>pin.Number<=64),"educational physical number inside supported range");
            }
        }
        private static void EducationalMaterials()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var p=Package(family);
                Check(!string.IsNullOrWhiteSpace(p.BodyMaterial),"educational family body material retained");
                Check(!string.IsNullOrWhiteSpace(p.LeadMaterial),"educational family lead material retained");
                Check(p.LeadDiameter>0,"educational family exposed lead diameter retained");
            }
        }
        private static void EducationalEvidence()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var p=Package(family);
                Check(p.Evidence.Source==SourceKind.UserDefined,"educational package cannot claim calibrated manufacturer evidence");
                Check(p.Evidence.Reference.Contains("not manufacturer CAD"),"educational package retains CAD qualification limitation");
                Check(p.Evidence.Reference.Contains("not manufacturer CAD or a manufacturer part"),"educational attribution cannot imply a new manufacturer PN");
            }
        }
        private static void ConnectorSpanMonotonic()
        {
            var single=InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,1);
            var maximum=InstrumentedPackage.Educational(InstrumentedFamily.MatedConnector,16);
            Check(maximum.Width>=single.Width,"additional connector paths cannot shrink independent body width");
            Check(maximum.MaximumSpan>=single.MaximumSpan,"additional connector paths cannot shrink conservative placement span");
            Check(maximum.Pins.Count>single.Pins.Count,"connector growth retains actual new endpoint inventory");
        }
        private static void ClonePreservesLawIndependentGeometry()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>())
            {
                var p=Package(family);
                var copy=Copy(p,p.Pins);
                Check(copy.Length==p.Length&&copy.Width==p.Width&&copy.Height==p.Height,"bounded copy retains independent physical body dimensions");
                Check(copy.WindowDiameter==p.WindowDiameter,"bounded copy retains optical metadata");
                Check(copy.MovingClearance==p.MovingClearance,"bounded copy retains moving metadata");
                Check(copy.Evidence.Reference==p.Evidence.Reference,"bounded copy retains physical attribution");
            }
        }
        private static void NonconnectorRequestedCount()
        {
            var names=InstrumentedPackage.PinContract(InstrumentedFamily.NtcThermistor,32);
            Check(names.SequenceEqual(new[] {"1","2"}),"nonconnector family declares own fixed inventory rather than requested connector cardinality");
            Check(InstrumentedPackage.PinContract(InstrumentedFamily.InstrumentationAmplifier,2).Count==8,"fixed amplifier contract cannot be truncated by connector count hint");
        }
        private static void ContractStableAfterFailure()
        {
            Reject(()=>InstrumentedPackage.PinContract(InstrumentedFamily.MatedConnector,33),"invalid odd overbudget contract refused");
            var names=InstrumentedPackage.PinContract(InstrumentedFamily.MatedConnector,2);
            Check(names.SequenceEqual(new[] {"P1.A","P1.B"}),"valid contract still available after refused count");
            Check(Package().Pins.Count==2,"connector contract refusal cannot alter unrelated family inventory");
        }
        private static void InventoryStableAfterCopyFailure()
        {
            var source=Package(InstrumentedFamily.SynchronousBuck);
            var names=source.Pins.Select(pin=>pin.Id).ToArray();
            Reject(()=>Copy(source,source.Pins.Take(3)),"power-switching copy cannot omit enable pin");
            Check(source.Pins.Select(pin=>pin.Id).SequenceEqual(names),"failed power-switching copy preserves complete source inventory");
            Check(Copy(source,source.Pins).Pins.Count==4,"complete power-switching copy remains available after refusal");
        }
    }
}
