using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.RetainedScalarFixture;

namespace Enf.OcsFFT.Core
{
    internal static class EngineeringRepresentabilityTests
    {
        public static void Run()
        {
            PlainUnderflow();
            SignedUnderflow();
            ExplicitUnitUnderflow();
            PrefixUnderflow();
            ScalarAndPrefixUnderflow();
            ZeroExponent();
            SignedZero();
            ZeroWithPrefix();
            SubnormalPlain();
            SubnormalWithUnit();
            FiniteExtreme();
            OverflowPlain();
            OverflowPrefix();
            NonfiniteTokens();
            WrongDimension();
            MissingValue();
            DecimalComma();
            FieldLength();
            PrefixCase();
            MicroAliases();
            CompoundUnits();
            Whitespace();
            Culture();
            Recovery();
        }
        private static void Accept(string text,string unit,double expected)
        {
            bool ok=RetainedEngineeringNumber.TryParse(text,unit,out double actual,out string error);
            Check(ok,"representable input accepted: "+text);
            Check(error=="","representable input has no error: "+text);
            Check(actual==expected,"representable input retains exact expected numeric value: "+text);
        }
        private static void Refuse(string text,string unit)
        {
            bool ok=RetainedEngineeringNumber.TryParse(text,unit,out _,out string error);
            Check(!ok,"nonrepresentable or ambiguous input refused: "+text);
            Check(!string.IsNullOrWhiteSpace(error),"refused input explains boundary: "+text);
        }
        private static void PlainUnderflow()
        {
            Refuse("1e-999","ohm");
            Refuse("9e-9999","A");
            Refuse(".1e-999","V");
            Refuse("0.00001e-999","F");
            Check(P().Typ==10,"parser underflow refusal cannot mutate model parameter");
        }
        private static void SignedUnderflow()
        {
            Refuse("-1e-999","V");
            Refuse("+1e-999","A");
            Refuse("-.1e-999","A");
            Refuse("+.1E-999","V");
        }
        private static void ExplicitUnitUnderflow()
        {
            Refuse("1e-999ohm","ohm");
            Refuse("1e-999Ω","ohm");
            Refuse("-1e-999V","V");
            Refuse("1e-999F","F");
            Refuse("1e-999H","H");
        }
        private static void PrefixUnderflow()
        {
            Refuse("5e-324p","A");
            Refuse("5e-324nF","F");
            Refuse("-5e-324uV","V");
            Refuse("5e-324mohm","ohm");
            Refuse("5e-324µH","H");
            Refuse("5e-324μA","A");
        }
        private static void ScalarAndPrefixUnderflow()
        {
            Refuse("1e-999k","ohm");
            Refuse("1e-999MΩ","ohm");
            Refuse("-1e-999G","Hz");
            Refuse("1e-999pF","F");
            Refuse("0.001e-999mA","A");
        }
        private static void ZeroExponent()
        {
            Accept("0e-999","ohm",0);
            Accept("0e999","V",0);
            Accept("0.000E-999","A",0);
            Accept("0.000E+999","F",0);
            Accept("0e12345","H",0);
        }
        private static void SignedZero()
        {
            Accept("-0","V",0);
            Accept("+0","A",0);
            Accept("-0.000e-999","V",0);
            Accept("+0.000E999","ohm",0);
            Accept("-.0e-999","V",0);
        }
        private static void ZeroWithPrefix()
        {
            Accept("0pF","F",0);
            Accept("0nH","H",0);
            Accept("0uA","A",0);
            Accept("0µV","V",0);
            Accept("0μV","V",0);
            Accept("0mohm","ohm",0);
            Accept("0kΩ","ohm",0);
            Accept("0M","ohm",0);
            Accept("0G","Hz",0);
        }
        private static void SubnormalPlain()
        {
            Accept(double.Epsilon.ToString("G17",CultureInfo.InvariantCulture),"A",double.Epsilon);
            Accept((-double.Epsilon).ToString("G17",CultureInfo.InvariantCulture),"V",-double.Epsilon);
            Accept((2*double.Epsilon).ToString("G17",CultureInfo.InvariantCulture),"F",2*double.Epsilon);
            Accept("5e-324","A",double.Epsilon);
        }
        private static void SubnormalWithUnit()
        {
            Accept("5e-324A","A",double.Epsilon);
            Accept("-5e-324V","V",-double.Epsilon);
            Accept("5e-324ohm","ohm",double.Epsilon);
            Accept("5e-324Ω","ohm",double.Epsilon);
        }
        private static void FiniteExtreme()
        {
            string maximum=double.MaxValue.ToString("G17",CultureInfo.InvariantCulture);
            Accept(maximum,"V",double.MaxValue);
            Accept("-"+maximum,"V",-double.MaxValue);
            Accept(maximum+"ohm","ohm",double.MaxValue);
            Accept("1e300","ohm",1e300);
        }
        private static void OverflowPlain()
        {
            Refuse("1e999","ohm");
            Refuse("-1e999","V");
            Refuse("1e999F","F");
            Refuse("1e999Ω","ohm");
        }
        private static void OverflowPrefix()
        {
            Refuse("1e308k","ohm");
            Refuse("-1e308M","V");
            Refuse("1e308GHz","Hz");
            Refuse("1e308kohm","ohm");
        }
        private static void NonfiniteTokens()
        {
            Refuse("NaN","V");
            Refuse("Infinity","ohm");
            Refuse("-Infinity","A");
            Refuse("NaNF","F");
            Refuse("Infinityk","ohm");
            Refuse("∞","V");
        }
        private static void WrongDimension()
        {
            Refuse("1e-3A","V");
            Refuse("1e-3V","A");
            Refuse("1e-3F","H");
            Refuse("1e-3H","F");
            Refuse("10kohm","V");
            Refuse("1e-999V","ohm");
        }
        private static void MissingValue()
        {
            Refuse(null,"ohm");
            Refuse("","ohm");
            Refuse(" ","ohm");
            Refuse("ohm","ohm");
            Refuse("Ω","ohm");
            Refuse("m","A");
            Refuse("1",null);
        }
        private static void DecimalComma()
        {
            Refuse("1,5","V");
            Refuse("1,000","ohm");
            Refuse("1,5kΩ","ohm");
            Refuse("0,0e-999","V");
            Accept("1.5","V",1.5);
        }
        private static void FieldLength()
        {
            Refuse(new string('0',121),"V");
            Accept(new string('0',120),"V",0);
            Refuse(new string(' ',120)+"1","V");
            Accept(new string(' ',119)+"1","V",1);
        }
        private static void PrefixCase()
        {
            Accept("1m","A",.001);
            Accept("1M","A",1e6);
            Accept("1k","ohm",1000);
            Refuse("1K","ohm");
            Refuse("1g","ohm");
            Accept("1G","Hz",1e9);
        }
        private static void MicroAliases()
        {
            Accept("1uA","A",1e-6);
            Accept("1µA","A",1e-6);
            Accept("1μA","A",1e-6);
            Refuse("1UA","A");
            Refuse("1microA","A");
        }
        private static void CompoundUnits()
        {
            Accept("1mV/s","V/s",.001);
            Accept("1mJ/K","J/K",.001);
            Accept("1kW/K","W/K",1000);
            Refuse("1e-999V/s","V/s");
            Refuse("1e-999J/K","J/K");
            Refuse("1V/s","A/s");
        }
        private static void Whitespace()
        {
            Accept("  1.5  ","V",1.5);
            Accept("1.5 V","V",1.5);
            Accept("1 kΩ","ohm",1000);
            Refuse("1 2","V");
            Refuse("1 e3","V");
            Refuse("1e- 999","V");
        }
        private static void Culture()
        {
            var previous=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Accept("1.5mA","A",.0015);
                Refuse("1,5mA","A");
                Refuse("1e-999A","A");
                Accept("0e-999A","A",0);
            }
            finally {CultureInfo.CurrentCulture=previous;}
        }
        private static void Recovery()
        {
            Refuse("1e-999","V");
            Accept("0","V",0);
            Accept("1","V",1);
            Refuse("1e999","V");
            Accept("-1","V",-1);
            Check(P().Typ==10,"parser sequence does not retain mutable numeric state");
        }
    }
}
