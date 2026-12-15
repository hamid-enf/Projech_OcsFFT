using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.JumperLifecycleFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ParameterSnapshotBoundaryTests
    {
        public static void Run()
        {
            ExactParameter();
            UncertainParameter();
            SignedParameter();
            DimensionlessParameter();
            EvidencePreservation();
            NoSupportInvented();
            ValueSupportPreserved();
            OpenLowerSupport();
            OpenUpperSupport();
            OpenBothSupport();
            ForeignQuantitySupport();
            FrequencySupport();
            BothDimensions();
            RepeatedCloning();
            EditingUsesDomainContract();
            EqualityDetectsValueSupport();
            EqualityDetectsFrequencySupport();
            EqualityDetectsEvidence();
            NullableCopies();
            ProfileUsesDomainContract();
        }
        private static ParameterSpec P() => new ParameterSpec("Rcontact","ohm",.01,.02,.03,Evidence);
        private static void ExactParameter()
        {
            var source=ParameterSpec.Exact("exact","ohm",.25,Evidence);
            var clone=source.Clone();
            Check(!ReferenceEquals(source,clone),"parameter clone independently owned");
            Check(clone.Name=="exact"&&clone.Unit=="ohm","exact clone retains dimension and name");
            Check(clone.Min==.25&&clone.Typ==.25&&clone.Max==.25,"exact clone retains every corner");
            Check(clone.IsExact,"copy does not introduce fake uncertainty");
            Check(JumperEditValue.Same(source,clone),"exact domain clone matches editing equality contract");
        }
        private static void UncertainParameter()
        {
            var source=P();
            var clone=source.Clone();
            Check(clone.Name==source.Name,"uncertain clone retains symbol");
            Check(clone.Unit==source.Unit,"uncertain clone retains unit");
            Check(clone.Min==.01,"uncertain clone retains lower bound");
            Check(clone.Typ==.02,"uncertain clone retains nominal");
            Check(clone.Max==.03,"uncertain clone retains upper bound");
            Check(!clone.IsExact,"copy cannot promote uncertain input to exact");
            Check(clone.ToString()==source.ToString(),"copy preserves invariant human description");
        }
        private static void SignedParameter()
        {
            var source=new ParameterSpec("offset","V",-.02,-.01,0,Evidence);
            var clone=source.Clone();
            Check(clone.Min==-.02&&clone.Typ==-.01&&clone.Max==0,"generic clone must not apply jumper nonnegative resistance rules");
            Check(clone.Unit=="V","generic clone cannot reinterpret voltage as resistance");
            Check(JumperEditValue.Same(source,clone),"signed parameter survives domain snapshot");
            clone.ValidWithin(-.1,.1);
            Check(source.Validity==null,"signed support remains independently mutable");
        }
        private static void DimensionlessParameter()
        {
            var source=ParameterSpec.Exact("gain","",10,Evidence);
            var clone=source.Clone();
            Check(clone.Unit=="","dimensionless empty unit preserved");
            Check(clone.Name=="gain"&&clone.Typ==10,"dimensionless nominal retained");
            var unnamed=ParameterSpec.Exact(null,null,0,Evidence).Clone();
            Check(unnamed.Name==""&&unnamed.Unit=="","existing null normalization retained");
            Check(unnamed.IsExact,"unnamed exact input remains exact");
        }
        private static void EvidencePreservation()
        {
            var evidence=new Provenance(SourceKind.Estimated,"measured fixture record","figure 2",37,"revision-x");
            var source=ParameterSpec.Exact("R","ohm",.02,evidence);
            var clone=source.Clone();
            Check(clone.Provenance.Source==SourceKind.Estimated,"copy cannot upgrade source tier");
            Check(clone.Provenance.Reference==evidence.Reference,"copy retains reference");
            Check(clone.Provenance.PageOrFigure==evidence.PageOrFigure,"copy retains page/figure");
            Check(clone.Provenance.Revision==evidence.Revision,"copy retains revision");
            Check(clone.Provenance.UncertaintyPct==37,"copy retains declared evidence uncertainty");
            Check(ReferenceEquals(clone.Provenance,evidence),"immutable evidence safely shared");
        }
        private static void NoSupportInvented()
        {
            var source=P();
            var clone=source.Clone();
            Check(source.Validity==null&&clone.Validity==null,"absent value support remains absent");
            Check(source.FrequencyValidity==null&&clone.FrequencyValidity==null,"absent frequency support remains absent");
            clone.ValidWithin(0,1);
            Check(source.Validity==null,"adding support to clone cannot add source claim");
            source.ValidWithinFrequency(1,100);
            Check(clone.FrequencyValidity==null,"adding frequency support to source cannot alter earlier snapshot");
        }
        private static void ValueSupportPreserved()
        {
            var source=P().ValidWithin(0,.1);
            var clone=source.Clone();
            Check(RangeSame(source.Validity,clone.Validity),"bounded value validity copied exactly");
            Check(!ReferenceEquals(source.Validity,clone.Validity),"bounded value range separately allocated");
            clone.ValidWithin(0,.2);
            Check(source.Validity.Max==.1,"clone support replacement cannot widen original support");
            source.ValidWithin(.01,.03);
            Check(clone.Validity.Max==.2,"source support replacement cannot narrow snapshot");
        }
        private static void OpenLowerSupport()
        {
            var source=P().ValidWithin(null,.1);
            var clone=source.Clone();
            Check(!clone.Validity.Min.HasValue,"open lower bound not replaced by zero");
            Check(clone.Validity.Max==.1,"open-lower support retains upper boundary");
            Check(clone.Validity.Unit=="ohm","open-lower support retains dimension");
            Check(RangeSame(source.Validity,clone.Validity),"open-lower support compares equal");
        }
        private static void OpenUpperSupport()
        {
            var source=P().ValidWithin(.001,null);
            var clone=source.Clone();
            Check(clone.Validity.Min==.001,"open-upper support retains lower boundary");
            Check(!clone.Validity.Max.HasValue,"open upper bound not replaced by infinity sentinel");
            Check(clone.Validity.Quantity==source.Name,"open-upper support retains quantity");
            clone.Validity=null;
            Check(source.Validity!=null,"clearing cloned open range cannot erase original support");
        }
        private static void OpenBothSupport()
        {
            var source=P().ValidWithin(null,null);
            var clone=source.Clone();
            Check(clone.Validity!=null,"explicit unbounded support remains distinct from missing support");
            Check(!clone.Validity.Min.HasValue&&!clone.Validity.Max.HasValue,"both open bounds preserved");
            Check(JumperEditValue.Same(source,clone),"explicit unbounded support preserved in snapshot equality");
            clone.Validity=null;
            Check(!JumperEditValue.Same(source,clone),"dropping explicit support record changes snapshot identity");
        }
        private static void ForeignQuantitySupport()
        {
            var source=P();
            source.Validity=new ValidityRange("ambient temperature","C",-20,85);
            var clone=source.Clone();
            Check(clone.Validity.Quantity=="ambient temperature","clone cannot relabel support quantity as parameter symbol");
            Check(clone.Validity.Unit=="C","clone cannot relabel foreign support units as ohm");
            Check(clone.Validity.Min== -20&&clone.Validity.Max==85,"foreign support boundaries retained");
            Check(RangeSame(source.Validity,clone.Validity),"foreign support copied losslessly");
        }
        private static void FrequencySupport()
        {
            var source=P().ValidWithinFrequency(1,1e6);
            var clone=source.Clone();
            Check(clone.FrequencyValidity.Quantity=="frequency","frequency quantity preserved");
            Check(clone.FrequencyValidity.Unit=="Hz","frequency unit preserved");
            Check(clone.FrequencyValidity.Min==1&&clone.FrequencyValidity.Max==1e6,"frequency support endpoints retained");
            Check(!ReferenceEquals(source.FrequencyValidity,clone.FrequencyValidity),"frequency range snapshot independently allocated");
            clone.ValidWithinFrequency(10,1000);
            Check(source.FrequencyValidity.Min==1&&source.FrequencyValidity.Max==1e6,"clone frequency edit cannot overwrite source support");
        }
        private static void BothDimensions()
        {
            var source=P().ValidWithin(0,.1).ValidWithinFrequency(2,2000);
            var clone=source.Clone();
            Check(clone.Validity.Unit=="ohm"&&clone.FrequencyValidity.Unit=="Hz","both independent support dimensions retained");
            Check(clone.Validity.Max==.1&&clone.FrequencyValidity.Max==2000,"both upper boundaries retained independently");
            clone.ValidWithin(0,.2);
            Check(clone.FrequencyValidity.Max==2000,"value support edit cannot change frequency support");
            clone.ValidWithinFrequency(5,500);
            Check(clone.Validity.Max==.2,"frequency support edit cannot change value support");
            Check(source.Validity.Max==.1&&source.FrequencyValidity.Max==2000,"both original dimensions remain immutable through copy edits");
        }
        private static void RepeatedCloning()
        {
            var source=P().ValidWithin(0,.1).ValidWithinFrequency(1,1000);
            var first=source.Clone();
            var second=first.Clone();
            Check(JumperEditValue.Same(source,second),"repeated clone has no semantic drift");
            first.Validity=null;
            first.ValidWithinFrequency(10,100);
            Check(second.Validity.Max==.1,"second generation independent of first support removal");
            Check(second.FrequencyValidity.Max==1000,"second generation independent of first frequency edit");
            Check(source.FrequencyValidity.Max==1000,"original independent of intermediate generation");
        }
        private static void EditingUsesDomainContract()
        {
            var source=P().ValidWithin(null,.1).ValidWithinFrequency(1,1000);
            source.Validity=new ValidityRange("thermal","C",null,100);
            var domain=source.Clone();
            var editing=JumperEditValue.Copy(source);
            Check(JumperEditValue.Same(domain,editing),"editing snapshot delegates complete domain contract");
            Check(!ReferenceEquals(domain,editing),"separate copy calls produce independent parameters");
            editing.Validity=null;
            Check(domain.Validity.Unit=="C","editing copy metadata cannot alter domain clone");
            Check(source.Validity.Unit=="C","editing copy metadata cannot alter live source");
        }
        private static void EqualityDetectsValueSupport()
        {
            var source=P();
            var clone=source.Clone();
            clone.ValidWithin(0,.1);
            Check(!JumperEditValue.Same(source,clone),"added validity detected by stale-state equality");
            source.ValidWithin(0,.1);
            Check(JumperEditValue.Same(source,clone),"independently equal ranges compare by value");
            clone.Validity=new ValidityRange("other","ohm",0,.1);
            Check(!JumperEditValue.Same(source,clone),"quantity-only support mutation detected");
            clone.Validity=new ValidityRange(source.Name,"V",0,.1);
            Check(!JumperEditValue.Same(source,clone),"unit-only support mutation detected");
        }
        private static void EqualityDetectsFrequencySupport()
        {
            var source=P().ValidWithinFrequency(1,1000);
            var clone=source.Clone();
            clone.ValidWithinFrequency(2,1000);
            Check(!JumperEditValue.Same(source,clone),"lower frequency support mutation detected");
            clone.ValidWithinFrequency(1,999);
            Check(!JumperEditValue.Same(source,clone),"upper frequency support mutation detected");
            clone.ValidWithinFrequency(1,1000);
            Check(JumperEditValue.Same(source,clone),"restored equal frequency support compares by value");
        }
        private static void EqualityDetectsEvidence()
        {
            var source=P();
            var changed=new ParameterSpec(source.Name,source.Unit,source.Min,source.Typ,source.Max,
                new Provenance(SourceKind.Estimated,"different source",uncertaintyPct:100));
            Check(!JumperEditValue.Same(source,changed),"identical numbers with different evidence are not same snapshot");
            var renamed=new ParameterSpec("other",source.Unit,source.Min,source.Typ,source.Max,source.Provenance);
            Check(!JumperEditValue.Same(source,renamed),"symbol-only difference detected");
            var reunit=new ParameterSpec(source.Name,"V",source.Min,source.Typ,source.Max,source.Provenance);
            Check(!JumperEditValue.Same(source,reunit),"dimension-only difference detected");
        }
        private static void NullableCopies()
        {
            Check(JumperEditValue.Copy((ParameterSpec)null)==null,"absent optional parameter copy stays absent");
            Check(JumperEditValue.Copy((JumperConductorModel)null)==null,"absent optional conductor copy stays absent");
            Check(JumperEditValue.Same((ParameterSpec)null,(ParameterSpec)null),"two absent optional parameters compare equal");
            Check(!JumperEditValue.Same(P(),(ParameterSpec)null),"present parameter differs from absent parameter");
            Check(!JumperEditValue.Same((ParameterSpec)null,P()),"absent parameter differs from present parameter symmetrically");
        }
        private static void ProfileUsesDomainContract()
        {
            var source=BreadboardElectricalProfile.CreateGenericEstimate();
            source.ContactResistance.Validity=new ValidityRange("ambient","C",-20,85);
            source.ContactResistance.ValidWithinFrequency(1,10000);
            var clone=source.Clone();
            Check(JumperEditValue.Same(source.ContactResistance.Clone(),clone.ContactResistance),"profile clone uses generic parameter support contract");
            clone.ContactResistance.Validity=null;
            Check(source.ContactResistance.Validity.Unit=="C","profile snapshot cannot rewrite live generic support dimension");
            Check(clone.ContactResistance.FrequencyValidity.Max==10000,"profile support copy retains independent frequency dimension");
            Check(!ReferenceEquals(source.ContactResistance,clone.ContactResistance),"profile clone owns contact parameter");
        }
    }
}
