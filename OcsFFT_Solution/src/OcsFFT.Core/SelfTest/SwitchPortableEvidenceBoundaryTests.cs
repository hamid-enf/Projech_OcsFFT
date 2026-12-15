using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPortableEvidenceBoundaryTests
    {
        public static void Run()
        {
            ExactEvidence();
            MaximumReference();
            MaximumPage();
            MaximumRevision();
            NullOptional();
            EmptyOptional();
            OversizedReference();
            OversizedPage();
            OversizedRevision();
            NegativeUncertainty();
            NaNUncertainty();
            InfiniteUncertainty();
            ZeroUncertainty();
            MissingReference();
            ImportedReferenceBudget();
            ImportedPageBudget();
            ImportedRevisionBudget();
            ImportedNegativeUncertainty();
            ImportedWrongUncertainty();
            PhysicalReferenceBudget();
            PhysicalBlankReference();
            Recovery();
        }
        private static SwitchExperimentDocument WithEvidence(Provenance evidence)
        {
            var a=Assembly();
            var values=Inputs(a.Electrical);
            values["closedResistance"]=ParameterSpec.Exact("closedResistance","ohm",.05,evidence);
            var model=Rebuild(a.Electrical,values:values);
            return Document(new SwitchEducationalAssembly(model,a.Physical,a.Bounce));
        }
        private static void ExactEvidence()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source","page",2,"revision"));
            var q=SwitchExperimentDocument.FromJson(p.ToJson()).Assembly.Electrical["closedResistance"].Provenance;
            Check(q.Reference=="source","exact evidence source retained");
            Check(q.PageOrFigure=="page","exact evidence page retained");
            Check(q.Revision=="revision","exact evidence revision retained");
            Check(q.UncertaintyPct==2,"exact evidence uncertainty retained");
        }
        private static void MaximumReference()
        {
            string label=new string('r',4096);
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,label));
            var q=SwitchExperimentDocument.FromJson(p.ToJson());
            Check(q.Assembly.Electrical["closedResistance"].Provenance.Reference==label,"maximum portable reference accepted without truncation");
        }
        private static void MaximumPage()
        {
            string label=new string('p',4096);
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",label));
            Check(SwitchExperimentDocument.FromJson(p.ToJson()).Assembly.Electrical["closedResistance"].Provenance.PageOrFigure==label,"maximum portable page retained");
        }
        private static void MaximumRevision()
        {
            string label=new string('v',4096);
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",revision:label));
            Check(SwitchExperimentDocument.FromJson(p.ToJson()).Assembly.Electrical["closedResistance"].Provenance.Revision==label,"maximum portable revision retained");
        }
        private static void NullOptional()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source"));
            var q=SwitchExperimentDocument.FromJson(p.ToJson()).Assembly.Electrical["closedResistance"].Provenance;
            Check(q.UncertaintyPct==null,"absent evidence uncertainty retained");
            Check(q.PageOrFigure==p.Assembly.Electrical["closedResistance"].Provenance.PageOrFigure,"optional page follows immutable evidence normalization");
        }
        private static void EmptyOptional()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source","",revision:""));
            var q=SwitchExperimentDocument.FromJson(p.ToJson()).Assembly.Electrical["closedResistance"].Provenance;
            Check(q.PageOrFigure==""&&q.Revision=="","explicit empty optional evidence labels retained");
        }
        private static void OversizedReference()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,new string('r',4097)));
            Reject(()=>p.ToJson(),"writer refuses reference reader cannot import");
            Check(p.Assembly.Electrical["closedResistance"].Provenance.Reference.Length==4097,"writer cannot truncate retained evidence");
        }
        private static void OversizedPage()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",new string('p',4097)));
            Reject(()=>p.ToJson(),"writer refuses oversized page before emitting unreadable record");
        }
        private static void OversizedRevision()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",revision:new string('v',4097)));
            Reject(()=>p.ToJson(),"writer refuses oversized revision");
        }
        private static void NegativeUncertainty()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",uncertaintyPct:-1));
            Reject(()=>p.ToJson(),"writer refuses negative user-defined evidence uncertainty");
        }
        private static void NaNUncertainty()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",uncertaintyPct:double.NaN));
            Reject(()=>p.ToJson(),"writer refuses NaN evidence before JSON numeric writer");
        }
        private static void InfiniteUncertainty()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",uncertaintyPct:double.PositiveInfinity));
            Reject(()=>p.ToJson(),"writer refuses infinite evidence uncertainty");
        }
        private static void ZeroUncertainty()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",uncertaintyPct:0));
            var q=SwitchExperimentDocument.FromJson(p.ToJson());
            Check(q.Assembly.Electrical["closedResistance"].Provenance.UncertaintyPct==0,"explicit zero uncertainty retained separately from absent");
        }
        private static void MissingReference()
        {
            var root=Record();
            Check(Setting(root)["provenance"].AsObject().Remove("reference"),"fixture removes required evidence reference");
            Refuse(root,"missing reference cannot become blank assumed attribution");
        }
        private static void ImportedReferenceBudget()
        {
            var root=Record();
            Setting(root)["provenance"].AsObject()["reference"]=new string('r',4097);
            Refuse(root,"reader enforces same reference budget as writer");
        }
        private static void ImportedPageBudget()
        {
            var root=Record();
            Setting(root)["provenance"].AsObject()["pageOrFigure"]=new string('p',4097);
            Refuse(root,"reader enforces same page budget as writer");
        }
        private static void ImportedRevisionBudget()
        {
            var root=Record();
            Setting(root)["provenance"].AsObject()["revision"]=new string('v',4097);
            Refuse(root,"reader enforces same revision budget as writer");
        }
        private static void ImportedNegativeUncertainty()
        {
            var root=Record();
            Setting(root)["provenance"].AsObject()["uncertaintyPct"]=-1;
            Refuse(root,"negative imported uncertainty refused for user-defined evidence too");
        }
        private static void ImportedWrongUncertainty()
        {
            var root=Record();
            Setting(root)["provenance"].AsObject()["uncertaintyPct"]="2";
            Refuse(root,"quoted uncertainty cannot be silently coerced");
        }
        private static void PhysicalReferenceBudget()
        {
            var a=Assembly();
            var p=a.Physical;
            var body=new SwitchPackageModel(p.Id,p.Style,p.BodyMaterial,p.Length,p.Width,p.Height,p.ActuatorLength,p.ActuatorWidth,p.ActuatorHeight,p.ActuatorAngleRadians,p.Pins,new Provenance(SourceKind.UserDefined,new string('r',4097)));
            var doc=Document(new SwitchEducationalAssembly(a.Electrical,body,a.Bounce));
            Reject(()=>doc.ToJson(),"physical writer obeys same evidence budget as electrical writer");
        }
        private static void PhysicalBlankReference()
        {
            var a=Assembly();
            var p=a.Physical;
            var body=new SwitchPackageModel(p.Id,p.Style,p.BodyMaterial,p.Length,p.Width,p.Height,p.ActuatorLength,p.ActuatorWidth,p.ActuatorHeight,p.ActuatorAngleRadians,p.Pins,new Provenance(SourceKind.UserDefined," "));
            var doc=Document(new SwitchEducationalAssembly(a.Electrical,body,a.Bounce));
            Reject(()=>doc.ToJson(),"physical blank attribution cannot produce record rejected by reader");
        }
        private static void Recovery()
        {
            var p=WithEvidence(new Provenance(SourceKind.UserDefined,"source",uncertaintyPct:-1));
            Reject(()=>p.ToJson(),"invalid evidence writer refused");
            var next=SwitchExperimentDocument.FromJson(Document().ToJson());
            Check(next.Assembly.Physical.Provenance.Reference.Length>0,"valid write/read remains available after evidence refusal");
            Check(next.Assembly.Electrical["closedResistance"].Typ==.05,"evidence refusal cannot change subsequent valid scalar");
        }
    }
}
