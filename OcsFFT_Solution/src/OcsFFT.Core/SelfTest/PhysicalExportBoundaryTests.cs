using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PhysicalPersistenceFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalExportBoundaryTests
    {
        public static void Run()
        {
            ValidEvidenceBoundary();
            BodyEvidenceRefusals();
            ScalarEvidenceRefusals();
            DriveEvidenceRefusals();
            AnalogEvidenceRefusals();
            SourceKindRefusal();
            UncertaintyRefusal();
            PageAndRevisionRefusal();
            PortableAndFullParity();
        }
        private static AssemblyComponent Copy(AssemblyComponent before,Provenance body=null,ParameterSpec value=null,AssemblyDrive drive=null)
        {
            return new AssemblyComponent(before.Id,before.Primitive,value??before.Value,before.SeriesOhms,
                before.Length,before.Width,before.Height,before.Instrumented,before.Coupled,drive??before.Drive,
                before.Environment,before.Pose,before.Terminals,before.BodyMaterial,before.LeadMaterial,
                body??before.BodyEvidence,before.Analog,before.Infrastructure);
        }
        private static void RefuseExport(AssemblyComponent part,string message)
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.WriteComponentConstruction(part),
                "unreadable portable export refused: "+message);
            var graph=FunctionalEditFixture.Passive();
            var replaced=new PhysicalAssemblyDocument(graph.Id,graph.Step,graph.Duration,graph.Nodes,
                graph.Components.Select(before=>before.Id==part.Id?part:before));
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.Write(replaced),
                "unreadable complete export refused: "+message);
        }
        private static void ValidEvidenceBoundary()
        {
            var before=FunctionalEditFixture.Passive().Components.Single(part=>part.Id=="resistor");
            var provenance=new Provenance(SourceKind.UserDefined,new string('r',4000),new string('p',1000),100,new string('v',1000));
            var part=Copy(before,body:provenance);
            string text=PhysicalAssemblyJson.WriteComponentConstruction(part);
            var restored=PhysicalAssemblyJson.ReadComponentConstruction(text);
            Check(restored.BodyEvidence.Reference.Length==4000,"maximum supported source reference remains readable");
            Check(restored.BodyEvidence.PageOrFigure.Length==1000,"maximum supported page metadata remains readable");
            Check(restored.BodyEvidence.Revision.Length==1000,"maximum supported revision metadata remains readable");
            Check(restored.BodyEvidence.UncertaintyPct==100,"upper uncertainty percentage boundary remains readable");
            Check(PhysicalAssemblyJson.WriteComponentConstruction(restored)==text,"supported metadata boundary deterministically roundtrips");
        }
        private static void BodyEvidenceRefusals()
        {
            var before=FunctionalEditFixture.Passive().Components.Single(part=>part.Id=="resistor");
            var provenance=new Provenance(SourceKind.UserDefined,new string('r',4001));
            var part=Copy(before,body:provenance);
            RefuseExport(part,"body source reference exceeds matching import budget");
            Check(part.BodyEvidence.Reference.Length==4001,"refused export does not silently truncate original metadata");
        }
        private static void ScalarEvidenceRefusals()
        {
            var before=FunctionalEditFixture.Passive().Components.Single(part=>part.Id=="resistor");
            var provenance=new Provenance(SourceKind.UserDefined,new string('r',4001));
            var value=ParameterSpec.Exact("value","ohm",1000,provenance);
            var part=Copy(before,value:value);
            RefuseExport(part,"primitive coefficient source exceeds matching import budget");
            Check(part.Value.Provenance.Reference.Length==4001,"refused export preserves original coefficient attribution");
        }
        private static void DriveEvidenceRefusals()
        {
            var before=FunctionalEditFixture.Passive().Components.Single(part=>part.Id=="resistor");
            var evidence=new Provenance(SourceKind.UserDefined,new string('r',4001));
            var drive=new AssemblyDrive(0,0,0,.001,evidence);
            RefuseExport(Copy(before,drive:drive),"source boundary evidence cannot exceed reader metadata budget");
            Check(drive.Evidence.Reference.Length==4001,"refused export does not rewrite prescribed drive evidence");
        }
        private static void AnalogEvidenceRefusals()
        {
            var original=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.OperationalAmplifier);
            var package=original.Package;
            var oversized=new AssemblyAnalogEnvelope(package.Id,package.Length,package.Width,package.Height,
                package.BodyMaterial,package.LeadMaterial,new Provenance(SourceKind.UserDefined,new string('r',4001)),package.Pins);
            var analog=new AssemblyAnalogConstruction(original.Family,oversized,amplifier:original.Amplifier);
            SelfTestHost.CheckThrows<ArgumentException>(()=>AssemblyAnalogJson.Write(analog),
                "analog writer cannot emit package evidence its own reader refuses");
            Check(ReferenceEquals(analog.Amplifier,original.Amplifier),"rejected analog export does not retune electrical assumptions");
            Check(analog.Package.Evidence.Reference.Length==4001,"rejected analog export leaves actual provenance untruncated");
        }
        private static void SourceKindRefusal()
        {
            var before=FunctionalEditFixture.Passive().Components.Single(part=>part.Id=="resistor");
            var part=Copy(before,body:new Provenance((SourceKind)int.MaxValue,"Explicit invalid source-kind fixture"));
            RefuseExport(part,"source kind cannot export as unreadable numeric enum alias");
        }
        private static void UncertaintyRefusal()
        {
            var before=FunctionalEditFixture.Passive().Components.Single(part=>part.Id=="resistor");
            RefuseExport(Copy(before,body:new Provenance(SourceKind.UserDefined,"Explicit negative uncertainty fixture",uncertaintyPct:-1)),
                "negative metadata uncertainty");
            RefuseExport(Copy(before,body:new Provenance(SourceKind.UserDefined,"Explicit excessive uncertainty fixture",uncertaintyPct:101)),
                "uncertainty above explicit percentage support");
            RefuseExport(Copy(before,body:new Provenance(SourceKind.UserDefined,"Explicit nonfinite uncertainty fixture",uncertaintyPct:double.NaN)),
                "nonfinite uncertainty metadata");
        }
        private static void PageAndRevisionRefusal()
        {
            var before=FunctionalEditFixture.Passive().Components.Single(part=>part.Id=="resistor");
            RefuseExport(Copy(before,body:new Provenance(SourceKind.UserDefined,"Explicit page-budget fixture",new string('p',1001))),
                "page metadata exceeds matching import budget");
            RefuseExport(Copy(before,body:new Provenance(SourceKind.UserDefined,"Explicit revision-budget fixture",revision:new string('v',1001))),
                "revision metadata exceeds matching import budget");
        }
        private static void PortableAndFullParity()
        {
            var graph=FunctionalEditFixture.Passive();
            string full=PhysicalAssemblyJson.Write(graph);
            var read=PhysicalAssemblyJson.Read(full);
            foreach(var before in read.Components)
            {
                string portable=PhysicalAssemblyJson.WriteComponentConstruction(before);
                var restored=PhysicalAssemblyJson.ReadComponentConstruction(portable);
                Check(PhysicalAssemblyJson.WriteComponentConstruction(restored)==portable,"readable full construction remains independently portable: "+before.Id);
                Check(restored.BodyEvidence.Reference==before.BodyEvidence.Reference,"portable/full exports agree on physical provenance: "+before.Id);
                Check(restored.Value.Provenance.Reference==before.Value.Provenance.Reference,"portable/full exports agree on actual coefficient provenance: "+before.Id);
            }
        }
    }
}
