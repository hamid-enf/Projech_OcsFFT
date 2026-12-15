using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ScalarFiniteBoundaryTests
    {
        public static void Run()
        {
            LowerNaN();
            UpperNaN();
            NominalNaN();
            LowerInfinity();
            UpperInfinity();
            NominalInfinity();
            FiniteExtremes();
            OrderedCorners();
            SingletonCorners();
            SignedCorners();
            ZeroCorners();
            SubnormalCorners();
            EvidenceRequired();
            NullLabels();
            SymmetricTolerance();
            SymmetricOverflow();
            FrequencyLower();
            FrequencyUpper();
            FrequencyOrder();
            FrequencyFiniteLimits();
            FailedFrequencyKeepsSupport();
            ValueSupportIndependent();
            SnapshotFiniteLimits();
            CultureDescription();
        }
        private static void LowerNaN()
        {
            Reject(()=>new ParameterSpec("R","ohm",double.NaN,1,2,Source),"NaN minimum cannot bypass ordered interval validation");
            var valid=new ParameterSpec("R","ohm",0,1,2,Source);
            Check(valid.Min==0,"finite minimum remains representable after NaN refusal");
            Check(valid.Typ==1,"minimum validation does not alter nominal");
            Check(valid.Max==2,"minimum validation does not alter upper corner");
        }
        private static void UpperNaN()
        {
            Reject(()=>new ParameterSpec("R","ohm",0,1,double.NaN,Source),"NaN maximum cannot masquerade as unbounded support");
            var valid=new ParameterSpec("R","ohm",0,1,2,Source);
            Check(valid.Min==0,"upper validation preserves lower corner");
            Check(valid.Max==2,"finite maximum remains representable");
        }
        private static void NominalNaN()
        {
            Reject(()=>new ParameterSpec("R","ohm",0,double.NaN,2,Source),"NaN nominal refused");
            Reject(()=>ParameterSpec.Exact("R","ohm",double.NaN,Source),"exact NaN refused");
            Check(P().Typ==10,"invalid constructor cannot alter later independent parameter");
        }
        private static void LowerInfinity()
        {
            Reject(()=>new ParameterSpec("R","ohm",double.NegativeInfinity,1,2,Source),"negative infinite minimum is not a tolerance endpoint");
            Reject(()=>new ParameterSpec("R","ohm",double.PositiveInfinity,1,2,Source),"positive infinite minimum refused");
            var value=P();
            Check(double.IsFinite(value.Min),"ordinary exact lower corner stays finite");
            Check(value.IsExact,"finite validation does not create uncertainty");
        }
        private static void UpperInfinity()
        {
            Reject(()=>new ParameterSpec("R","ohm",0,1,double.PositiveInfinity,Source),"positive infinite maximum refused");
            Reject(()=>new ParameterSpec("R","ohm",0,1,double.NegativeInfinity,Source),"negative infinite maximum refused");
            Check(P().Max==10,"finite maximum not replaced by sentinel");
        }
        private static void NominalInfinity()
        {
            Reject(()=>ParameterSpec.Exact("R","ohm",double.PositiveInfinity,Source),"positive infinite exact value refused");
            Reject(()=>ParameterSpec.Exact("R","ohm",double.NegativeInfinity,Source),"negative infinite exact value refused");
            Check(P().Name=="coefficient","finite validation cannot alter parameter identity");
        }
        private static void FiniteExtremes()
        {
            var value=new ParameterSpec("span","V",-double.MaxValue,0,double.MaxValue,Source);
            Check(value.Min== -double.MaxValue,"largest finite negative corner allowed by generic parameter");
            Check(value.Typ==0,"generic span may cross zero");
            Check(value.Max==double.MaxValue,"largest finite positive corner allowed");
            Check(!value.IsExact,"wide span remains uncertain");
            Same(value.Clone(),value,"finite extreme corners clone without narrowing");
        }
        private static void OrderedCorners()
        {
            Reject(()=>new ParameterSpec("R","ohm",2,1,3,Source),"lower above nominal refused");
            Reject(()=>new ParameterSpec("R","ohm",0,2,1,Source),"nominal above upper refused");
            Reject(()=>new ParameterSpec("R","ohm",3,2,1,Source),"fully reversed corners refused");
            var value=new ParameterSpec("R","ohm",1,2,3,Source);
            Check(value.Min<=value.Typ&&value.Typ<=value.Max,"ordinary finite interval ordered");
        }
        private static void SingletonCorners()
        {
            var value=ParameterSpec.Exact("exact","1",3,Source);
            Check(value.Min==3,"exact lower retained");
            Check(value.Typ==3,"exact nominal retained");
            Check(value.Max==3,"exact upper retained");
            Check(value.IsExact,"singleton classified exact");
            Check(value.Unit=="1","dimensionless explicit unit retained");
        }
        private static void SignedCorners()
        {
            var negative=new ParameterSpec("offset","V",-3,-2,-1,Source);
            Check(negative.Min== -3,"generic scalar retains negative lower corner");
            Check(negative.Typ== -2,"generic scalar retains negative nominal");
            Check(negative.Max== -1,"generic scalar retains negative upper corner");
            Check(negative.Unit=="V","generic parameter is not restricted to passive resistance");
            Same(negative.Clone(),negative,"negative finite interval snapshots exactly");
        }
        private static void ZeroCorners()
        {
            var zero=ParameterSpec.Exact("zero","A",0,Source);
            Check(zero.IsExact,"explicit zero scalar remains legal");
            Check(zero.Min==0&&zero.Max==0,"explicit zero bounds retained");
            var negativeZero=ParameterSpec.Exact("zero","A",-0.0,Source);
            Check(negativeZero.Typ==0,"signed zero remains numeric zero");
            Check(double.IsFinite(negativeZero.Typ),"signed zero remains finite");
        }
        private static void SubnormalCorners()
        {
            var value=new ParameterSpec("tiny","A",0,double.Epsilon,2*double.Epsilon,Source);
            Check(value.Min==0,"subnormal interval may start at zero");
            Check(value.Typ==double.Epsilon,"smallest representable nonzero scalar retained");
            Check(value.Max==2*double.Epsilon,"subnormal upper corner retained");
            Check(!value.IsExact,"subnormal interval does not collapse to zero");
            Same(value.Clone(),value,"subnormal corners survive snapshot");
        }
        private static void EvidenceRequired()
        {
            Reject(()=>new ParameterSpec("R","ohm",0,1,2,null),"finite values still require evidence");
            Reject(()=>ParameterSpec.Exact("R","ohm",1,null),"exact value still requires evidence");
            var value=P();
            Check(ReferenceEquals(value.Provenance,Source),"immutable original attribution retained");
            Check(value.Provenance.Source==SourceKind.UserDefined,"finite validation does not promote quality tier");
        }
        private static void NullLabels()
        {
            var value=ParameterSpec.Exact(null,null,1,Source);
            Check(value.Name=="","legacy null name normalization retained");
            Check(value.Unit=="","legacy null unit normalization retained");
            Check(value.Typ==1,"label normalization does not change coefficient");
            Check(value.Clone().Name=="","normalized labels survive copy");
        }
        private static void SymmetricTolerance()
        {
            var value=ParameterSpec.Symmetric("R","ohm",100,5,Source);
            Check(value.Min==95,"symmetric lower finite corner");
            Check(value.Typ==100,"symmetric nominal finite corner");
            Check(value.Max==105,"symmetric upper finite corner");
            Check(!value.IsExact,"nonzero tolerance remains visible");
            Check(ParameterSpec.Symmetric("R","ohm",100,0,Source).IsExact,"zero tolerance remains exact");
        }
        private static void SymmetricOverflow()
        {
            Reject(()=>ParameterSpec.Symmetric("R","ohm",double.MaxValue,200,Source),"overflowed symmetric bounds refused");
            Reject(()=>ParameterSpec.Symmetric("R","ohm",1,double.PositiveInfinity,Source),"infinite tolerance refused");
            Reject(()=>ParameterSpec.Symmetric("R","ohm",1,double.NaN,Source),"NaN tolerance refused");
            Check(P().Typ==10,"bad tolerance construction has no shared-state side effect");
        }
        private static void FrequencyLower()
        {
            var value=P();
            Reject(()=>value.ValidWithinFrequency(0,100),"DC cannot be smuggled into positive frequency contract");
            Reject(()=>value.ValidWithinFrequency(-1,100),"negative frequency lower refused");
            Reject(()=>value.ValidWithinFrequency(double.NaN,100),"NaN frequency lower refused");
            Reject(()=>value.ValidWithinFrequency(double.NegativeInfinity,100),"negative infinite lower refused");
            Check(value.FrequencyValidity==null,"failed lower frequency edits create no support record");
        }
        private static void FrequencyUpper()
        {
            var value=P();
            Reject(()=>value.ValidWithinFrequency(1,double.PositiveInfinity),"positive infinite upper frequency refused");
            Reject(()=>value.ValidWithinFrequency(1,double.NegativeInfinity),"negative infinite upper frequency refused");
            Reject(()=>value.ValidWithinFrequency(1,double.NaN),"NaN upper frequency refused");
            Check(value.FrequencyValidity==null,"failed upper frequency edits preserve absence");
        }
        private static void FrequencyOrder()
        {
            var value=P();
            Reject(()=>value.ValidWithinFrequency(10,10),"singleton frequency support refused");
            Reject(()=>value.ValidWithinFrequency(100,10),"reversed frequency support refused");
            value.ValidWithinFrequency(1,100);
            Check(value.FrequencyValidity.Min==1,"valid lower frequency retained");
            Check(value.FrequencyValidity.Max==100,"valid upper frequency retained");
            Check(value.FrequencyValidity.Unit=="Hz","frequency support retains separate unit");
        }
        private static void FrequencyFiniteLimits()
        {
            var value=P().ValidWithinFrequency(double.Epsilon,double.MaxValue);
            Check(value.FrequencyValidity.Min==double.Epsilon,"smallest positive finite lower frequency retained");
            Check(value.FrequencyValidity.Max==double.MaxValue,"largest finite upper frequency retained");
            Check(value.FrequencyValidity.Quantity=="frequency","frequency dimension retained");
            Same(value.Clone(),value,"extreme supported frequency limits snapshot exactly");
        }
        private static void FailedFrequencyKeepsSupport()
        {
            var value=P().ValidWithinFrequency(1,1000);
            var original=value.FrequencyValidity;
            Reject(()=>value.ValidWithinFrequency(1,double.PositiveInfinity),"invalid widening refused");
            Check(ReferenceEquals(original,value.FrequencyValidity),"failed frequency update cannot replace old support object");
            Check(value.FrequencyValidity.Min==1,"failed update retains old lower support");
            Check(value.FrequencyValidity.Max==1000,"failed update retains old upper support");
        }
        private static void ValueSupportIndependent()
        {
            var value=P().ValidWithin(0,100).ValidWithinFrequency(1,1000);
            Reject(()=>value.ValidWithinFrequency(1,double.PositiveInfinity),"bad frequency does not affect valid value support");
            Check(value.Validity.Min==0,"value lower support independent");
            Check(value.Validity.Max==100,"value upper support independent");
            Check(value.Validity.Unit=="ohm","value support unit not replaced with Hz");
        }
        private static void SnapshotFiniteLimits()
        {
            var value=new ParameterSpec("extreme","V",-double.MaxValue,0,double.MaxValue,Source);
            value.ValidWithin(null,double.MaxValue);
            var copy=value.Clone();
            Same(copy,value,"finite parameter corners and open support snapshot together");
            copy.Validity=null;
            Check(value.Validity.Max==double.MaxValue,"copy support clear cannot erase original extreme support");
        }
        private static void CultureDescription()
        {
            var value=ParameterSpec.Exact("R","ohm",1.25,Source);
            var previous=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(value.ToString()=="R=1.25 ohm","finite scalar description uses invariant decimal point");
                Check(value.Clone().ToString()==value.ToString(),"finite snapshot description stable under Swedish culture");
            }
            finally {CultureInfo.CurrentCulture=previous;}
        }
    }
}
