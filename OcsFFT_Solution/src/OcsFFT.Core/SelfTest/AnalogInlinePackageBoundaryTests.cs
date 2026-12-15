using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class AnalogInlinePackageBoundaryTests
    {
        public static void Run()
        {
            TwoPins();
            ThreePins();
            MaximumPins();
            EmptyNames();
            OneName();
            DuplicateNames();
            NullName();
            WhitespaceName();
            InvalidNameLength();
            TooManyNames();
            InfiniteNames();
            OnePassNames();
            ThrowingNames();
            CallerArray();
            CallerList();
            LengthLower();
            LengthUpper();
            WidthLower();
            WidthUpper();
            HeightLower();
            HeightUpper();
            NonfiniteDimensions();
            InvalidDimensionsBeforeEnumeration();
            AnchorPlane();
            ExposedLead();
            Span();
            EvidencePreserved();
        }
        private static AssemblyAnalogEnvelope Build(double length=.02,double width=.01,double height=.004,System.Collections.Generic.IEnumerable<string> names=null)
        {
            return AssemblyAnalogEnvelope.Inline("fixture.inline",length,width,height,names??new[] {"P","N"},Evidence);
        }
        private static void TwoPins()
        {
            var result=Build();
            Check(result.Pins.Count==2,"inline creates exact two-pin inventory");
            Check(result.Pins[0].Id=="P","inline retains first explicit name");
            Check(result.Pins[1].Id=="N","inline retains second explicit name");
            Check(result.Length==.02,"inline retains explicit body length");
            Check(result.Width==.01,"inline retains explicit body width");
            Check(result.Height==.004,"inline retains explicit body height");
            Check(result.Pins[0].End.X<result.Pins[1].End.X,"inline terminal order follows original naming order along body");
        }
        private static void ThreePins()
        {
            var result=Build(names:new[] {"A","W","B"});
            Check(result.Pins.Count==3,"three-terminal inline package accepted");
            Check(result.Pins[1].Id=="W","middle terminal retains wiper name");
            Near(result.Pins[1].Anchor.X,0,"odd terminal count centers middle lead");
            Near(result.Pins[0].Anchor.X,-.005,"first of three evenly spaced along length");
            Near(result.Pins[2].Anchor.X,.005,"last of three evenly spaced along length");
        }
        private static void MaximumPins()
        {
            var result=Build(names:Enumerable.Range(0,32).Select(i=>"pin"+i));
            Check(result.Pins.Count==32,"inline maximum supported pin count accepted");
            Check(result.Pins[0].Id=="pin0","maximum inline keeps first label");
            Check(result.Pins[31].Id=="pin31","maximum inline keeps last label");
            Check(result.Pins.All(p=>p.Radius==.0003),"maximum inline retains explicit existing lead radius");
            Check(result.Pins.All(p=>p.Anchor.Y==0),"maximum inline anchors lie in same lateral row");
        }
        private static void EmptyNames()
        {
            Reject(()=>Build(names:Array.Empty<string>()),"inline cannot synthesize a pinless package");
            Check(Build().Pins.Count==2,"empty inline refusal leaves later ordinary package usable");
        }
        private static void OneName()
        {
            Reject(()=>Build(names:new[] {"P"}),"inline requires at least two actual terminals");
            Check(Build().Pins[1].Id=="N","one-name refusal cannot change later default pin mapping");
        }
        private static void DuplicateNames()
        {
            Reject(()=>Build(names:new[] {"P","P"}),"inline duplicate physical terminal refused");
            Reject(()=>Build(names:new[] {"A","B","A"}),"inline later duplicate refused");
            var result=Build(names:new[] {"P","p"});
            Check(result.Pins.Count==2,"ordinal distinct names differing by case remain representable");
            Check(result.Pins[1].Id=="p","inline does not normalize terminal case");
        }
        private static void NullName()
        {
            Reject(()=>Build(names:new string[] {null,"N"}),"null first inline terminal refused");
            Reject(()=>Build(names:new string[] {"P",null}),"null last inline terminal refused");
            Check(Build().Pins.Count==2,"null-name refusal has no shared package state");
        }
        private static void WhitespaceName()
        {
            Reject(()=>Build(names:new[] {" ","N"}),"blank inline terminal refused");
            Reject(()=>Build(names:new[] {"P","N "}),"terminal containing whitespace refused by physical pin contract");
            Reject(()=>Build(names:new[] {"P","bad pin"}),"embedded terminal whitespace refused");
            Check(Build().Pins[0].Id=="P","invalid inline name cannot rewrite valid names");
        }
        private static void InvalidNameLength()
        {
            Reject(()=>Build(names:new[] {"P",new string('x',81)}),"analog pin label budget enforced");
            var result=Build(names:new[] {"P",new string('x',80)});
            Check(result.Pins[1].Id.Length==80,"maximum supported analog label accepted");
            Check(result.Pins[0].Id=="P","long valid label cannot alter peer label");
        }
        private static void TooManyNames()
        {
            var names=new Producer<string>(i=>"p"+i,33);
            Reject(()=>Build(names:names),"inline first excess terminal refused");
            Check(names.Reads==33,"inline names stop at first excess item");
            Check(names.Disposed,"inline excess producer disposed");
            Check(names.Enumerations==1,"inline excess producer consumed once");
        }
        private static void InfiniteNames()
        {
            var names=new Producer<string>(i=>"p"+i);
            Reject(()=>Build(names:names),"inline does not materialize infinite name stream");
            Check(names.Reads==33,"infinite inline names bounded at 33");
            Check(names.Disposed,"infinite inline names disposed on refusal");
            Check(names.Enumerations==1,"infinite inline names not retried");
        }
        private static void OnePassNames()
        {
            var names=new Producer<string>(i=>i==0?"P":"N",2);
            var result=Build(names:names);
            Check(result.Pins.Count==2,"finite one-pass inline names accepted");
            Check(names.Reads==2,"finite inline names consumed exactly once");
            Check(names.Disposed,"successful inline name producer disposed");
            Check(names.Enumerations==1,"successful inline names not re-enumerated");
        }
        private static void ThrowingNames()
        {
            var names=new Producer<string>(i=>"p"+i,3) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Build(names:names),"inline producer failure propagated");
            Check(names.Reads==2,"inline producer stops at authored failure");
            Check(names.Disposed,"failed inline producer disposed");
            Check(names.Enumerations==1,"failed inline producer not retried");
        }
        private static void CallerArray()
        {
            var names=new[] {"P","N"};
            var result=Build(names:names);
            names[0]="other";
            Check(result.Pins[0].Id=="P","caller replacing name array cannot rename retained terminal");
            Check(result.Pins[1].Id=="N","caller name mutation cannot affect peer terminal");
            Check(result.Pins.Count==2,"caller name mutation cannot change retained count");
        }
        private static void CallerList()
        {
            var names=new System.Collections.Generic.List<string> {"P","N"};
            var result=Build(names:names);
            names.Clear();
            Check(result.Pins.Count==2,"caller name list clear cannot erase created leads");
            Check(result.Pins[0].Id=="P","caller list clear cannot erase first label");
            Check(result.Pins[1].Id=="N","caller list clear cannot erase second label");
        }
        private static void LengthLower()
        {
            var result=Build(length:.0001);
            Check(result.Length==.0001,"minimum analog envelope length retained");
            Reject(()=>Build(length:.000099),"analog length below support refused");
            Check(result.Width==.01,"length limit does not rescale width");
            Check(result.Height==.004,"length limit does not rescale height");
        }
        private static void LengthUpper()
        {
            var result=Build(length:.3);
            Check(result.Length==.3,"maximum analog envelope length retained");
            Reject(()=>Build(length:.300001),"analog length above support refused");
            Check(result.Pins.Count==2,"large valid body keeps explicit pin count");
        }
        private static void WidthLower()
        {
            var result=Build(width:.0001);
            Check(result.Width==.0001,"minimum analog envelope width retained");
            Reject(()=>Build(width:.000099),"analog width below support refused");
            Check(result.Length==.02,"width limit does not rescale length");
        }
        private static void WidthUpper()
        {
            var result=Build(width:.3);
            Check(result.Width==.3,"maximum analog envelope width retained");
            Reject(()=>Build(width:.300001),"analog width above support refused");
            Check(result.Height==.004,"width limit does not rescale height");
        }
        private static void HeightLower()
        {
            var result=Build(height:.0001);
            Check(result.Height==.0001,"minimum analog envelope height retained");
            Reject(()=>Build(height:.000099),"analog height below support refused");
            Near(result.Pins[0].Anchor.Z,-.00005,"minimum height anchors on actual bottom plane");
        }
        private static void HeightUpper()
        {
            var result=Build(height:.3);
            Check(result.Height==.3,"maximum analog envelope height retained");
            Reject(()=>Build(height:.300001),"analog height above support refused");
            Near(result.Pins[0].Anchor.Z,-.15,"maximum height anchors remain body-relative");
        }
        private static void NonfiniteDimensions()
        {
            foreach(double value in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                Reject(()=>Build(length:value),"nonfinite inline length refused");
                Reject(()=>Build(width:value),"nonfinite inline width refused");
                Reject(()=>Build(height:value),"nonfinite inline height refused");
            }
        }
        private static void InvalidDimensionsBeforeEnumeration()
        {
            var names=new Producer<string>(i=>"p"+i);
            Reject(()=>Build(length:0,names:names),"invalid body support fails before consuming external names");
            Check(names.Reads==0,"invalid dimensions consume no producer item");
            Check(names.Enumerations==0,"invalid dimensions do not open producer");
        }
        private static void AnchorPlane()
        {
            var result=Build();
            Check(result.Pins.All(p=>p.Anchor.Y==0),"all inline anchors lie on center row");
            Check(result.Pins.All(p=>p.Anchor.Z==-.002),"all inline anchors lie on bottom face");
            Check(result.Pins.All(p=>Math.Abs(p.Anchor.X)<.01),"all inline anchors inside body length");
            Check(result.Pins.All(p=>p.End.X==p.Anchor.X),"inline exposure does not introduce lateral X offset");
        }
        private static void ExposedLead()
        {
            var result=Build();
            foreach(var pin in result.Pins)
            {
                Near(pin.Anchor.Z-pin.End.Z,.006,"each existing inline lead has explicit six-millimetre exposure");
                Check(pin.End.Y==pin.Anchor.Y,"inline exposure does not introduce Y offset");
                Check(pin.Radius==.0003,"existing lead radius retained without unit conversion");
            }
        }
        private static void Span()
        {
            var result=Build();
            Check(result.Span>=result.Length,"package span covers body length");
            Check(result.Span>=result.Width,"package span covers body width");
            Check(result.Span>=result.Height,"package span covers body height");
            Check(result.Pins.All(p=>result.Span>=2*Math.Abs(p.End.Z)),"package span covers actual exposed lead endpoints");
        }
        private static void EvidencePreserved()
        {
            var result=Build();
            Check(ReferenceEquals(result.Evidence,Evidence),"inline package keeps immutable supplied evidence");
            Check(result.Evidence.Source==SourceKind.UserDefined,"inline geometry cannot upgrade educational attribution");
            Check(result.BodyMaterial.Contains("Assumed"),"inline body material remains explicitly assumed");
            Check(result.LeadMaterial.Contains("Assumed"),"inline lead material remains explicitly assumed");
        }
    }
}
