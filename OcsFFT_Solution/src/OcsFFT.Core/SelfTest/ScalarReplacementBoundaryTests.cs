using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ScalarReplacementBoundaryTests
    {
        public static void Run()
        {
            ChangedNominal();
            ChangedEvidence();
            OriginalUntouched();
            ExactReplacement();
            NoOpPreservesTolerance();
            NoOpPreservesEvidence();
            NoOpIsIsolated();
            BoundedSupport();
            OpenLowerSupport();
            OpenUpperSupport();
            OpenBothSupport();
            SingletonSupport();
            ForeignSupport();
            FrequencySupport();
            BothSupports();
            ChangedCopyIsolation();
            NoOpCopyIsolation();
            NullEvidence();
            NonfiniteReplacement();
            SignedReplacement();
            ZeroReplacement();
            SubnormalReplacement();
            RepeatedReplacement();
            LegacyReplacementAdapter();
            LegacyNoOpAdapter();
        }
        private static void ChangedNominal()
        {
            var source=P();
            var next=source.WithExactValue(20,Changed);
            Check(next.Typ==20,"explicit replacement adopts requested nominal");
            Check(next.Name==source.Name,"replacement retains original symbol");
            Check(next.Unit==source.Unit,"replacement retains original dimension");
            Check(!ReferenceEquals(next,source),"changed replacement returns independent parameter");
        }
        private static void ChangedEvidence()
        {
            var next=P().WithExactValue(20,Changed);
            Check(next.Provenance.Source==SourceKind.UserDefined,"replacement remains explicit user assumption");
            Check(next.Provenance.Reference==Changed.Reference,"replacement retains entered source");
            Check(next.Provenance.PageOrFigure==Changed.PageOrFigure,"replacement retains entered page");
            Check(next.Provenance.Revision==Changed.Revision,"replacement retains entered revision");
            Check(next.Provenance.UncertaintyPct==Changed.UncertaintyPct,"replacement retains entered uncertainty attribution");
        }
        private static void OriginalUntouched()
        {
            var source=P().ValidWithin(0,100);
            var next=source.WithExactValue(20,Changed);
            Check(source.Typ==10,"replacement cannot mutate source nominal");
            Check(source.Min==10,"replacement cannot mutate source lower corner");
            Check(source.Max==10,"replacement cannot mutate source upper corner");
            Check(source.Provenance.Reference==Source.Reference,"replacement cannot relabel source evidence");
            Check(next.Typ!=source.Typ,"replacement fixture actually changes value");
        }
        private static void ExactReplacement()
        {
            var source=new ParameterSpec("R","ohm",9,10,11,Source);
            var next=source.WithExactValue(20,Changed);
            Check(next.Min==20,"explicit replacement sets lower corner explicitly");
            Check(next.Typ==20,"explicit replacement sets nominal explicitly");
            Check(next.Max==20,"explicit replacement sets upper corner explicitly");
            Check(next.IsExact,"scalar edit does not scale unknown numerical tolerance implicitly");
            Check(!source.IsExact,"original uncertainty retained in old parameter");
        }
        private static void NoOpPreservesTolerance()
        {
            var source=new ParameterSpec("R","ohm",9,10,11,Source);
            var next=source.WithExactValue(10,Changed);
            Check(next.Min==9,"unchanged submission retains original lower uncertainty");
            Check(next.Typ==10,"unchanged submission retains original nominal");
            Check(next.Max==11,"unchanged submission retains original upper uncertainty");
            Check(!next.IsExact,"unchanged nominal cannot silently collapse tolerance");
            Same(source,next,"unchanged submission retains complete parameter value");
        }
        private static void NoOpPreservesEvidence()
        {
            var source=P();
            var next=source.WithExactValue(10,Changed);
            Check(next.Provenance.Reference==Source.Reference,"no-op cannot replace original source");
            Check(next.Provenance.PageOrFigure==Source.PageOrFigure,"no-op retains original page");
            Check(next.Provenance.Revision==Source.Revision,"no-op retains original revision");
            Check(next.Provenance.UncertaintyPct==Source.UncertaintyPct,"no-op retains original uncertainty attribution");
        }
        private static void NoOpIsIsolated()
        {
            var source=P();
            var next=source.WithExactValue(10,Changed);
            Check(!ReferenceEquals(next,source),"no-op returns isolated snapshot rather than live parameter");
            next.ValidWithin(0,100);
            Check(source.Validity==null,"no-op snapshot support edit cannot mutate original");
            source.ValidWithinFrequency(1,1000);
            Check(next.FrequencyValidity==null,"source support edit cannot mutate earlier no-op snapshot");
        }
        private static void BoundedSupport()
        {
            var source=P().ValidWithin(0,100);
            var next=source.WithExactValue(20,Changed);
            Range(next.Validity,source.Validity,"replacement bounded support");
            Check(!ReferenceEquals(next.Validity,source.Validity),"replacement support separately allocated");
            Check(next.Validity.Contains(20),"replacement nominal remains in original bounded support");
        }
        private static void OpenLowerSupport()
        {
            var source=P().ValidWithin(null,100);
            var next=source.WithExactValue(20,Changed);
            Check(!next.Validity.Min.HasValue,"replacement preserves open lower");
            Check(next.Validity.Max==100,"replacement preserves finite upper");
            Check(next.Validity.Quantity==source.Name,"replacement preserves support quantity");
            Check(next.Validity.Unit==source.Unit,"replacement preserves support unit");
        }
        private static void OpenUpperSupport()
        {
            var source=P().ValidWithin(0,null);
            var next=source.WithExactValue(20,Changed);
            Check(next.Validity.Min==0,"replacement preserves finite lower");
            Check(!next.Validity.Max.HasValue,"replacement preserves open upper");
            Check(next.Validity.Contains(double.MaxValue),"open upper not replaced with invented model cap");
            Check(!next.Validity.Contains(-1),"open upper not confused with completely unbounded support");
        }
        private static void OpenBothSupport()
        {
            var source=P().ValidWithin(null,null);
            var next=source.WithExactValue(20,Changed);
            Check(next.Validity!=null,"explicit unbounded support record not collapsed into absence");
            Check(!next.Validity.Min.HasValue,"explicit unbounded lower retained");
            Check(!next.Validity.Max.HasValue,"explicit unbounded upper retained");
            Check(next.FrequencyValidity==null,"unbounded value support cannot invent frequency claim");
        }
        private static void SingletonSupport()
        {
            var source=P().ValidWithin(10,10);
            var next=source.WithExactValue(10,Changed);
            Check(next.Validity.Min==10,"no-op singleton lower retained");
            Check(next.Validity.Max==10,"no-op singleton upper retained");
            Check(next.Validity.Contains(10),"no-op singleton still contains original");
            Check(!ReferenceEquals(next.Validity,source.Validity),"singleton support separately copied");
        }
        private static void ForeignSupport()
        {
            var source=P();
            source.Validity=new ValidityRange("ambient","C",-20,85);
            var next=source.WithExactValue(20,Changed);
            Check(next.Validity.Quantity=="ambient","replacement cannot relabel foreign support quantity");
            Check(next.Validity.Unit=="C","replacement cannot relabel foreign support dimension");
            Check(next.Validity.Min== -20,"foreign lower bound retained");
            Check(next.Validity.Max==85,"foreign upper bound retained");
        }
        private static void FrequencySupport()
        {
            var source=P().ValidWithinFrequency(1,10000);
            var next=source.WithExactValue(20,Changed);
            Range(next.FrequencyValidity,source.FrequencyValidity,"replacement frequency support");
            Check(!ReferenceEquals(next.FrequencyValidity,source.FrequencyValidity),"replacement frequency record independent");
            Check(next.Validity==null,"frequency support not miscopied into value support");
        }
        private static void BothSupports()
        {
            var source=P().ValidWithin(0,100).ValidWithinFrequency(1,10000);
            var next=source.WithExactValue(20,Changed);
            Check(next.Validity.Unit=="ohm","replacement retains value support dimension");
            Check(next.FrequencyValidity.Unit=="Hz","replacement retains frequency dimension");
            Check(next.Validity.Max==100,"replacement retains value upper");
            Check(next.FrequencyValidity.Max==10000,"replacement retains frequency upper");
        }
        private static void ChangedCopyIsolation()
        {
            var source=P().ValidWithin(0,100).ValidWithinFrequency(1,10000);
            var next=source.WithExactValue(20,Changed);
            next.Validity=null;
            next.ValidWithinFrequency(10,1000);
            Check(source.Validity.Max==100,"clearing changed copy support cannot erase original");
            Check(source.FrequencyValidity.Min==1,"changed copy cannot move original frequency lower");
            Check(source.FrequencyValidity.Max==10000,"changed copy cannot narrow original frequency upper");
        }
        private static void NoOpCopyIsolation()
        {
            var source=P().ValidWithin(0,100).ValidWithinFrequency(1,10000);
            var next=source.WithExactValue(10,Changed);
            source.Validity=null;
            source.ValidWithinFrequency(10,1000);
            Check(next.Validity.Max==100,"no-op snapshot independent of later source support removal");
            Check(next.FrequencyValidity.Min==1,"no-op snapshot independent of source frequency lower edit");
            Check(next.FrequencyValidity.Max==10000,"no-op snapshot independent of source frequency upper edit");
        }
        private static void NullEvidence()
        {
            var source=P();
            Reject(()=>source.WithExactValue(20,null),"changed exact replacement requires evidence");
            var noOp=source.WithExactValue(10,null);
            Same(noOp,source,"legacy-compatible no-op needs no new evidence and retains old source");
            Check(!ReferenceEquals(noOp,source),"null-evidence no-op still returns isolated snapshot");
            Check(source.Typ==10,"null evidence refusal leaves original nominal");
            Check(source.Provenance.Reference==Source.Reference,"null evidence cannot erase source attribution");
        }
        private static void NonfiniteReplacement()
        {
            var source=P();
            Reject(()=>source.WithExactValue(double.NaN,Changed),"NaN replacement refused");
            Reject(()=>source.WithExactValue(double.PositiveInfinity,Changed),"positive infinite replacement refused");
            Reject(()=>source.WithExactValue(double.NegativeInfinity,Changed),"negative infinite replacement refused");
            Check(source.Typ==10,"invalid replacements cannot mutate source");
        }
        private static void SignedReplacement()
        {
            var source=ParameterSpec.Exact("offset","V",1,Source);
            var next=source.WithExactValue(-1,Changed);
            Check(next.Min== -1,"signed replacement lower retained");
            Check(next.Typ== -1,"signed replacement nominal retained");
            Check(next.Max== -1,"signed replacement upper retained");
            Check(next.Unit=="V","generic replacement cannot impose passive nonnegative rule");
        }
        private static void ZeroReplacement()
        {
            var next=P().WithExactValue(0,Changed);
            Check(next.IsExact,"explicit zero replacement remains exact");
            Check(next.Typ==0,"explicit zero replacement not interpreted as missing");
            Check(next.Provenance.Reference==Changed.Reference,"explicit zero still attributed");
            Check(next.Validity==null,"zero replacement cannot invent support");
        }
        private static void SubnormalReplacement()
        {
            var next=P().WithExactValue(double.Epsilon,Changed);
            Check(next.Min==double.Epsilon,"subnormal replacement lower retained");
            Check(next.Typ==double.Epsilon,"subnormal replacement not rounded to zero by copying");
            Check(next.Max==double.Epsilon,"subnormal replacement upper retained");
            Check(next.IsExact,"subnormal replacement exactness retained");
        }
        private static void RepeatedReplacement()
        {
            var source=P().ValidWithin(0,100);
            var first=source.WithExactValue(20,Changed);
            var second=first.WithExactValue(30,Source);
            Check(source.Typ==10,"replacement chain leaves original nominal");
            Check(first.Typ==20,"replacement chain leaves intermediate nominal");
            Check(second.Typ==30,"replacement chain adopts latest nominal only in final value");
            Range(second.Validity,source.Validity,"replacement chain support");
            Check(second.Provenance.Reference==Source.Reference,"latest explicit evidence retained");
        }
        private static void LegacyReplacementAdapter()
        {
            var source=P().ValidWithin(0,100).ValidWithinFrequency(1,10000);
            var next=WoundInductorModel.Replacement(source,20,Changed);
            Check(next.Typ==20,"existing winding replacement adapter adopts exact nominal");
            Range(next.Validity,source.Validity,"legacy adapter value support");
            Range(next.FrequencyValidity,source.FrequencyValidity,"legacy adapter frequency support");
            Check(next.Provenance.Reference==Changed.Reference,"legacy adapter evidence retained");
        }
        private static void LegacyNoOpAdapter()
        {
            var source=P().ValidWithin(0,100);
            var next=WoundInductorModel.Replacement(source,10,Changed);
            Check(!ReferenceEquals(next,source),"legacy no-op adapter no longer leaks live parameter");
            Same(source,next,"legacy no-op adapter retains complete value");
            next.Validity=null;
            Check(source.Validity!=null,"legacy no-op copy cannot erase source support");
            Reject(()=>WoundInductorModel.Replacement(null,10,Changed),"legacy adapter null source refused");
        }
    }
}
