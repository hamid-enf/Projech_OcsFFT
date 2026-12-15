using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedFieldSupportBoundaryTests
    {
        public static void Run()
        {
            Identity();
            NumericMetadata();
            EvidenceMetadata();
            AbsentSupport();
            ClosedIntersection();
            OpenLowerIntersection();
            OpenUpperIntersection();
            OpenBothIntersection();
            FrequencyRestriction();
            RestrictedNoOp();
            RestrictedChange();
            FiniteRequirement();
            LowerRequirement();
            UpperRequirement();
            OptionalBounds();
            FieldSnapshot();
            ValueText();
            LimitsText();
            ChangeIdentity();
            ChangeValues();
            DifferenceIdentity();
            DifferenceDescription();
            PrimitiveFieldInventory();
            DriverFieldExclusion();
        }
        private static RetainedParameterField Make(ParameterSpec p=null,double? minimum=1,double? maximum=100)
        {
            return new RetainedParameterField("Original",p??P(),minimum,maximum,"Existing dimensional law coefficient");
        }
        private static void Identity()
        {
            var field=Make();
            Check(field.Path=="Original/coefficient","field identity retains original group and key");
            Check(field.Group=="Original","field retains group");
            Check(field.Key=="coefficient","field retains parameter key");
            Check(field.Unit=="ohm","field retains original unit");
            Check(field.Meaning=="Existing dimensional law coefficient","field retains coefficient explanation");
        }
        private static void NumericMetadata()
        {
            var field=Make();
            Check(field.Value==10,"field metadata retains original nominal");
            Check(field.Minimum==1,"field metadata retains hard lower");
            Check(field.Maximum==100,"field metadata retains hard upper");
            Check(field.ValueText=="10","field uses exact invariant scalar text");
        }
        private static void EvidenceMetadata()
        {
            var field=Make();
            Check(field.Evidence.Contains("UserDefined"),"field evidence exposes actual source tier");
            Check(field.Evidence.Contains(Source.Reference),"field evidence exposes source reference");
            Check(!field.Evidence.Contains("Verified"),"field cannot promote assumed coefficient to verified");
        }
        private static void AbsentSupport()
        {
            var field=Make();
            Check(!field.HasRestrictedValidity,"unrestricted original remains editable");
            field.Require(20);
            Check(field.Value==10,"value validation cannot mutate field snapshot");
            Check(field.Minimum==1&&field.Maximum==100,"value validation cannot widen hard bounds");
        }
        private static void ClosedIntersection()
        {
            var field=Make(P().ValidWithin(5,50));
            Check(field.HasRestrictedValidity,"closed support exposed as restricted");
            Check(field.Minimum==5,"field lower narrowed by original support");
            Check(field.Maximum==50,"field upper narrowed by original support");
            Check(field.Value==10,"intersection cannot clamp original nominal silently");
        }
        private static void OpenLowerIntersection()
        {
            var field=Make(P().ValidWithin(null,50));
            Check(field.Minimum==1,"open support lower does not erase model minimum");
            Check(field.Maximum==50,"open lower support retains narrower upper");
            Check(field.HasRestrictedValidity,"one-sided support still restricted");
        }
        private static void OpenUpperIntersection()
        {
            var field=Make(P().ValidWithin(5,null));
            Check(field.Minimum==5,"open upper support retains narrower lower");
            Check(field.Maximum==100,"open support upper does not erase model maximum");
            Check(field.HasRestrictedValidity,"other one-sided support still restricted");
        }
        private static void OpenBothIntersection()
        {
            var field=Make(P().ValidWithin(null,null));
            Check(field.Minimum==1,"explicit unbounded support retains hard minimum");
            Check(field.Maximum==100,"explicit unbounded support retains hard maximum");
            Check(field.HasRestrictedValidity,"explicit unbounded support remains an authored restriction record");
        }
        private static void FrequencyRestriction()
        {
            var field=Make(P().ValidWithinFrequency(1,1000));
            Check(field.HasRestrictedValidity,"frequency metadata marks scalar field advanced-only");
            Check(field.Minimum==1,"frequency lower must not be interpreted as scalar lower");
            Check(field.Maximum==100,"frequency upper must not be interpreted as scalar upper");
            field.Require(10);
        }
        private static void RestrictedNoOp()
        {
            var field=Make(P().ValidWithin(0,100));
            field.Require(10);
            Check(field.Value==10,"unchanged restricted nominal remains inspectable");
            Check(field.HasRestrictedValidity,"inspecting original cannot clear restriction flag");
        }
        private static void RestrictedChange()
        {
            var field=Make(P().ValidWithin(0,100));
            Reject(()=>field.Require(20),"simple field cannot discard support even for in-range changed value");
            Reject(()=>field.Require(0),"restricted out-of-hard-range value also refused");
            Check(field.Value==10,"restriction refusal cannot mutate original field nominal");
        }
        private static void FiniteRequirement()
        {
            var field=Make();
            Reject(()=>field.Require(double.NaN),"NaN scalar requirement refused");
            Reject(()=>field.Require(double.PositiveInfinity),"infinite scalar requirement refused");
            Reject(()=>field.Require(double.NegativeInfinity),"negative infinite scalar requirement refused");
            Check(field.Value==10,"failed requirements cannot change field nominal");
        }
        private static void LowerRequirement()
        {
            var field=Make();
            field.Require(1);
            Reject(()=>field.Require(.999),"field minimum inclusive and enforced");
            Check(field.Minimum==1,"field requirement cannot lower model support");
            Check(field.Value==10,"field lower check remains read-only");
        }
        private static void UpperRequirement()
        {
            var field=Make();
            field.Require(100);
            Reject(()=>field.Require(100.001),"field maximum inclusive and enforced");
            Check(field.Maximum==100,"field requirement cannot raise model support");
            Check(field.Value==10,"field upper check remains read-only");
        }
        private static void OptionalBounds()
        {
            var field=Make(minimum:null,maximum:null);
            field.Require(-double.MaxValue);
            field.Require(double.MaxValue);
            Check(!field.Minimum.HasValue,"absent lower hard bound remains absent");
            Check(!field.Maximum.HasValue,"absent upper hard bound remains absent");
            Reject(()=>field.Require(double.NaN),"absent hard bounds still require finite scalar");
        }
        private static void FieldSnapshot()
        {
            var source=P();
            var field=Make(source);
            source.ValidWithin(0,100);
            Check(!field.HasRestrictedValidity,"existing field metadata is a snapshot not mutable live validity view");
            Check(field.Value==10,"source metadata edit cannot change captured field nominal");
            var refreshed=Make(source);
            Check(refreshed.HasRestrictedValidity,"refresh reflects latest retained restriction");
        }
        private static void ValueText()
        {
            var field=Make(ParameterSpec.Exact("x","V",1.2345678901234567,Source));
            Check(double.Parse(field.ValueText,CultureInfo.InvariantCulture)==field.Value,"G17 field text recovers exact retained double");
            Check(field.ValueText.Contains('.'),"noninteger field text uses invariant decimal point");
            Check(field.Unit=="V","field text formatter cannot reinterpret unit");
        }
        private static void LimitsText()
        {
            var field=Make(minimum:1.25,maximum:99.75);
            var previous=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(field.LimitsText.Contains("1.25"),"limit metadata lower invariant");
                Check(field.LimitsText.Contains("99.75"),"limit metadata upper invariant");
                Check(field.ValueText=="10","value text invariant under current culture");
            }
            finally {CultureInfo.CurrentCulture=previous;}
        }
        private static void ChangeIdentity()
        {
            Reject(()=>new RetainedParameterChange(null,1),"null scalar change path refused");
            Reject(()=>new RetainedParameterChange(" ",1),"blank scalar change path refused");
            Reject(()=>new RetainedParameterChange(new string('x',201),1),"oversized scalar change path refused");
            Check(new RetainedParameterChange(new string('x',200),1).Path.Length==200,"maximum change path retained");
        }
        private static void ChangeValues()
        {
            Reject(()=>new RetainedParameterChange("x",double.NaN),"NaN change value refused at construction");
            Reject(()=>new RetainedParameterChange("x",double.PositiveInfinity),"infinite change value refused at construction");
            Reject(()=>new RetainedParameterChange("x",double.NegativeInfinity),"negative infinite change value refused at construction");
            Check(new RetainedParameterChange("x",0).Value==0,"explicit zero change representable before model-specific validation");
            Check(new RetainedParameterChange("x",-1).Value== -1,"signed generic change representable before model-specific validation");
        }
        private static void DifferenceIdentity()
        {
            var field=Make();
            var difference=new RetainedParameterDifference(field,20);
            Check(difference.Path==field.Path,"difference retains exact original field path");
            Check(difference.Unit==field.Unit,"difference retains original unit");
            Check(difference.Before==10,"difference retains original nominal");
            Check(difference.After==20,"difference retains candidate nominal");
            Check(field.Value==10,"difference construction cannot mutate original field");
        }
        private static void DifferenceDescription()
        {
            var difference=new RetainedParameterDifference(Make(),20);
            string text=difference.ToString();
            Check(text.Contains("Original/coefficient"),"difference description identifies original field");
            Check(text.Contains("10"),"difference description includes original nominal");
            Check(text.Contains("20"),"difference description includes requested nominal");
            Check(text.Contains("ohm"),"difference description includes original dimension");
        }
        private static void PrimitiveFieldInventory()
        {
            var resistor=RetainedParameterEditor.Fields(Primitive());
            var capacitor=RetainedParameterEditor.Fields(Primitive(AssemblyPrimitive.Capacitor));
            var inductor=RetainedParameterEditor.Fields(Primitive(AssemblyPrimitive.Inductor));
            Check(resistor.Count==1,"resistor exposes only retained primary coefficient");
            Check(capacitor.Count==2,"capacitor exposes primary and explicit existing loss");
            Check(inductor.Count==2,"inductor exposes primary and explicit existing loss");
            Check(capacitor.Any(f=>f.Key=="seriesOhms"),"capacitor loss has explicit original key");
            Check(inductor.Any(f=>f.Key=="seriesOhms"),"inductor loss has explicit original key");
        }
        private static void DriverFieldExclusion()
        {
            var source=Primitive(AssemblyPrimitive.VoltageDriver);
            var fields=RetainedParameterEditor.Fields(source);
            Check(fields.Count==0,"passive scalar grid cannot become a source waveform editor");
            Check(source.Value.Unit=="V","excluded source still retains declared support unit");
            Check(source.Value.Typ==10,"excluded source still retains declared support amplitude");
            Check(source.Drive.Before==1,"excluded source setup not changed by metadata query");
        }
    }
}
