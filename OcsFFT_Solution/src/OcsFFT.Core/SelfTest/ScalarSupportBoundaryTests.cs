using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ScalarSupportBoundaryTests
    {
        public static void Run()
        {
            Bounded();
            LowerOpen();
            UpperOpen();
            BothOpen();
            Singleton();
            Reversed();
            NonfiniteLower();
            NonfiniteUpper();
            NonfiniteQueries();
            FactoryLower();
            FactoryUpper();
            Labels();
            SignedSupport();
            ExtremeSupport();
            FailedValueUpdate();
            FrequencySeparation();
            CopySupport();
            Diagnostic();
            DiagnosticCulture();
            ParameterRestriction();
        }
        private static void Bounded()
        {
            var range=new ValidityRange("coefficient","ohm",1,100);
            Check(range.Contains(1),"closed support includes lower endpoint");
            Check(range.Contains(100),"closed support includes upper endpoint");
            Check(range.Contains(10),"closed support includes interior nominal");
            Check(!range.Contains(.999),"closed support excludes below lower");
            Check(!range.Contains(100.001),"closed support excludes above upper");
            Check(range.Quantity=="coefficient","support retains quantity identity");
            Check(range.Unit=="ohm","support retains physical dimension");
        }
        private static void LowerOpen()
        {
            var range=new ValidityRange("offset","V",null,10);
            Check(!range.Min.HasValue,"open lower remains null");
            Check(range.Max==10,"open lower retains upper bound");
            Check(range.Contains(-double.MaxValue),"open lower allows finite negative extreme");
            Check(range.Contains(0),"open lower allows finite zero");
            Check(range.Contains(10),"open lower retains inclusive upper");
            Check(!range.Contains(11),"open lower does not erase upper");
            Check(!range.Contains(double.NegativeInfinity),"open lower is not permission for nonfinite query");
        }
        private static void UpperOpen()
        {
            var range=new ValidityRange("current","A",0,null);
            Check(range.Min==0,"open upper retains lower bound");
            Check(!range.Max.HasValue,"open upper remains null");
            Check(range.Contains(0),"open upper includes finite lower");
            Check(range.Contains(double.MaxValue),"open upper permits finite large query");
            Check(!range.Contains(-double.Epsilon),"open upper retains lower restriction");
            Check(!range.Contains(double.PositiveInfinity),"open upper rejects infinite query");
        }
        private static void BothOpen()
        {
            var range=new ValidityRange("generic","1",null,null);
            Check(range.Contains(0),"explicit unbounded support contains zero");
            Check(range.Contains(-double.MaxValue),"explicit unbounded support contains negative finite extreme");
            Check(range.Contains(double.MaxValue),"explicit unbounded support contains positive finite extreme");
            Check(!range.Contains(double.NaN),"unbounded support cannot accept NaN");
            Check(!range.Contains(double.PositiveInfinity),"unbounded support cannot accept positive infinity");
            Check(!range.Contains(double.NegativeInfinity),"unbounded support cannot accept negative infinity");
        }
        private static void Singleton()
        {
            var range=new ValidityRange("fixed","ohm",10,10);
            Check(range.Contains(10),"singleton scalar support remains valid");
            Check(!range.Contains(9.999),"singleton support excludes lower neighbor");
            Check(!range.Contains(10.001),"singleton support excludes upper neighbor");
            Check(range.Min==range.Max,"singleton support not widened");
            Check(!range.Contains(double.NaN),"singleton support excludes NaN");
        }
        private static void Reversed()
        {
            Reject(()=>new ValidityRange("R","ohm",100,1),"reversed bounded support refused");
            Reject(()=>ValidityRange.AtLeast("R","ohm",double.NaN),"lower factory rejects NaN");
            Reject(()=>ValidityRange.AtMost("R","ohm",double.NaN),"upper factory rejects NaN");
            var valid=new ValidityRange("R","ohm",1,100);
            Check(valid.Contains(10),"refused construction has no shared support side effect");
        }
        private static void NonfiniteLower()
        {
            Reject(()=>new ValidityRange("R","ohm",double.NaN,100),"NaN lower support refused");
            Reject(()=>new ValidityRange("R","ohm",double.PositiveInfinity,null),"positive infinite open-upper lower bound refused");
            Reject(()=>new ValidityRange("R","ohm",double.NegativeInfinity,100),"negative infinity cannot encode open lower");
            Reject(()=>new ValidityRange("R","ohm",double.NegativeInfinity,null),"nonfinite lower refused even without upper");
            Check(new ValidityRange("R","ohm",null,100).Contains(-1),"null remains explicit open boundary syntax");
        }
        private static void NonfiniteUpper()
        {
            Reject(()=>new ValidityRange("R","ohm",0,double.NaN),"NaN upper support refused");
            Reject(()=>new ValidityRange("R","ohm",null,double.PositiveInfinity),"positive infinity cannot encode open upper");
            Reject(()=>new ValidityRange("R","ohm",0,double.NegativeInfinity),"negative infinite upper refused");
            Reject(()=>new ValidityRange("R","ohm",null,double.NegativeInfinity),"nonfinite upper refused without lower");
            Check(new ValidityRange("R","ohm",0,null).Contains(1),"null upper remains explicit open syntax");
        }
        private static void NonfiniteQueries()
        {
            foreach(var range in new[] {new ValidityRange("R","ohm",0,100),new ValidityRange("R","ohm",null,100),new ValidityRange("R","ohm",0,null),new ValidityRange("R","ohm",null,null)})
            {
                Check(!range.Contains(double.NaN),"all support shapes reject NaN query");
                Check(!range.Contains(double.PositiveInfinity),"all support shapes reject positive infinite query");
                Check(!range.Contains(double.NegativeInfinity),"all support shapes reject negative infinite query");
                Check(range.Contains(10),"finite interior remains accepted for every shape");
            }
        }
        private static void FactoryLower()
        {
            var range=ValidityRange.AtLeast("temperature","C",-20);
            Check(range.Min== -20,"lower factory retains signed boundary");
            Check(!range.Max.HasValue,"lower factory leaves upper open");
            Check(range.Quantity=="temperature","lower factory retains quantity");
            Check(range.Unit=="C","lower factory retains unit");
            Check(range.Contains(85),"lower factory accepts finite above bound");
            Check(!range.Contains(-21),"lower factory refuses below bound");
        }
        private static void FactoryUpper()
        {
            var range=ValidityRange.AtMost("temperature","C",85);
            Check(!range.Min.HasValue,"upper factory leaves lower open");
            Check(range.Max==85,"upper factory retains finite upper");
            Check(range.Quantity=="temperature","upper factory retains quantity");
            Check(range.Unit=="C","upper factory retains unit");
            Check(range.Contains(-20),"upper factory permits negative finite interior");
            Check(!range.Contains(86),"upper factory refuses above bound");
        }
        private static void Labels()
        {
            var range=new ValidityRange(null,null,0,1);
            Check(range.Quantity=="","legacy null quantity normalization retained");
            Check(range.Unit=="","legacy null support unit normalization retained");
            Check(range.Contains(.5),"label normalization cannot change membership");
            var value=P();
            value.Validity=range;
            Check(value.Clone().Validity.Quantity=="","snapshot retains normalized support label");
        }
        private static void SignedSupport()
        {
            var range=new ValidityRange("offset","V",-100,-1);
            Check(range.Contains(-100),"negative support includes lower endpoint");
            Check(range.Contains(-1),"negative support includes upper endpoint");
            Check(range.Contains(-10),"negative support includes interior");
            Check(!range.Contains(0),"negative support excludes zero");
            Check(!range.Contains(-101),"negative support excludes too-negative value");
        }
        private static void ExtremeSupport()
        {
            var range=new ValidityRange("span","V",-double.MaxValue,double.MaxValue);
            Check(range.Contains(-double.MaxValue),"finite negative extreme can be explicit support endpoint");
            Check(range.Contains(double.MaxValue),"finite positive extreme can be explicit support endpoint");
            Check(range.Contains(double.Epsilon),"subnormal query retained within finite support");
            Check(!range.Contains(double.NaN),"extreme finite bounds do not admit NaN");
        }
        private static void FailedValueUpdate()
        {
            var value=P().ValidWithin(1,100);
            var original=value.Validity;
            Reject(()=>value.ValidWithin(double.NaN,100),"invalid replacement value support refused");
            Check(ReferenceEquals(value.Validity,original),"invalid value support does not erase prior record");
            Check(value.Validity.Min==1,"invalid value support retains lower boundary");
            Check(value.Validity.Max==100,"invalid value support retains upper boundary");
            Check(value.Typ==10,"invalid support cannot rewrite nominal");
        }
        private static void FrequencySeparation()
        {
            var value=P().ValidWithin(0,100).ValidWithinFrequency(1,1000);
            Reject(()=>value.ValidWithin(0,double.PositiveInfinity),"bad value upper support refused");
            Check(value.FrequencyValidity.Min==1,"bad value support cannot erase frequency lower");
            Check(value.FrequencyValidity.Max==1000,"bad value support cannot erase frequency upper");
            Check(value.FrequencyValidity.Unit=="Hz","frequency unit remains separate");
            Check(value.Validity.Unit=="ohm","value unit remains original");
        }
        private static void CopySupport()
        {
            var value=P();
            value.Validity=new ValidityRange("ambient","C",null,85);
            var copy=value.Clone();
            Range(copy.Validity,value.Validity,"open foreign-dimension support clone");
            Check(!ReferenceEquals(copy.Validity,value.Validity),"support clone owns range object");
            copy.Validity=null;
            Check(value.Validity.Max==85,"copy clearing cannot erase source support");
        }
        private static void Diagnostic()
        {
            var range=new ValidityRange("ambient","C",-20,85);
            string message=range.DescribeViolation(100);
            Check(message.Contains("ambient"),"violation identifies quantity");
            Check(message.Contains("C"),"violation identifies unit");
            Check(message.Contains("-20"),"violation includes lower bound");
            Check(message.Contains("85"),"violation includes upper bound");
            Check(message.Contains("100"),"violation includes requested value");
        }
        private static void DiagnosticCulture()
        {
            var range=new ValidityRange("voltage","V",.25,1.75);
            string expected=range.DescribeViolation(2.5);
            var previous=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(range.DescribeViolation(2.5)==expected,"support diagnostic invariant under Swedish culture");
                Check(expected.Contains("2.5"),"diagnostic retains invariant query decimal point");
            }
            finally {CultureInfo.CurrentCulture=previous;}
        }
        private static void ParameterRestriction()
        {
            var value=P().ValidWithin(null,100);
            Check(value.Validity.Contains(value.Typ),"ordinary nominal remains inside open support");
            value.ValidWithin(10,10);
            Check(value.Validity.Contains(value.Typ),"nominal remains inside singleton support");
            Check(value.Validity.Min==10,"singleton lower retained");
            Check(value.Validity.Max==10,"singleton upper retained");
            Check(value.FrequencyValidity==null,"value support cannot invent frequency claim");
        }
    }
}
