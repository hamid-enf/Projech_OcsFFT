using System;
using System.Collections.Generic;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class ResistiveTemperatureConstruction
    {
        public InstrumentedFamily Family { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules(InstrumentedFamily family)
        {
            var list=new List<InstrumentedRule> {
                Rule("heatCapacity","J/K",1e-7,10,.002,"Effective sensing element sensible heat capacity"),
                Rule("thermalConductance","W/K",1e-6,10,.001,"Element to imposed environment thermal conductance"),
                Rule("minimumKelvin","K",150,300,230,"Lower supported sensing-element temperature"),
                Rule("maximumKelvin","K",301,1000,450,"Upper supported sensing-element temperature"),
                Rule("maximumVolts","V",.001,1000,25,"Absolute terminal-voltage refusal boundary, not an insulation rating"),
                Rule("maximumWatts","W",1e-6,100,.1,"Instantaneous supported element dissipation")
            };
            if(family==InstrumentedFamily.NtcThermistor)
            {
                list.Add(Rule("referenceOhms","ohm",1,1e8,10000,"Resistance at reference temperature"));
                list.Add(Rule("referenceKelvin","K",200,500,298.15,"Reference temperature of beta law"));
                list.Add(Rule("betaKelvin","K",100,10000,3950,"Constant educational beta; not a calibrated R/T table"));
            }
            else if(family==InstrumentedFamily.PlatinumRtd)
            {
                list.Add(Rule("zeroOhms","ohm",1,100000,100,"Resistance at zero Celsius"));
                list.Add(Rule("A","1/K",.001,.01,.0039083,"Assumed platinum linear coefficient"));
                list.Add(Rule("B","1/K2",-.00001,0,-5.775e-7,"Assumed platinum quadratic coefficient"));
                list.Add(Rule("C","1/K4",-1e-9,0,-4.183e-12,"Negative-Celsius branch coefficient"));
            }
            else throw new ArgumentException("Temperature construction requires an explicit NTC or RTD law.");
            return list.AsReadOnly();
        }
        public ResistiveTemperatureConstruction(string id,InstrumentedFamily family,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules(family),values);
            Family=family;
            if(Inputs["minimumKelvin"]>=Inputs["maximumKelvin"]) throw new ArgumentException("Ordered temperature support required.");
            for(int i=0;i<=128;i++)
            {
                double t=Inputs["minimumKelvin"]+(Inputs["maximumKelvin"]-Inputs["minimumKelvin"])*i/128;
                if(Resistance(t)<=0) throw new ArgumentException("Resistance law must remain positive throughout configured support.");
                if(family==InstrumentedFamily.PlatinumRtd&&Derivative(t)<=0) throw new ArgumentException("RTD fixture requires monotonic increasing resistance over support.");
            }
        }
        public double Resistance(double kelvin)
        {
            Range(kelvin,Inputs["minimumKelvin"],Inputs["maximumKelvin"],"Sensing element temperature");
            if(Family==InstrumentedFamily.NtcThermistor) return Inputs["referenceOhms"]*Math.Exp(Inputs["betaKelvin"]*(1/kelvin-1/Inputs["referenceKelvin"]));
            double c=kelvin-273.15;
            return Inputs["zeroOhms"]*(1+Inputs["A"]*c+Inputs["B"]*c*c+(c<0?Inputs["C"]*(c-100)*c*c*c:0));
        }
        public double Derivative(double kelvin)
        {
            double r=Resistance(kelvin);
            if(Family==InstrumentedFamily.NtcThermistor) return -r*Inputs["betaKelvin"]/(kelvin*kelvin);
            double c=kelvin-273.15;
            return Inputs["zeroOhms"]*(Inputs["A"]+2*Inputs["B"]*c+(c<0?Inputs["C"]*(4*c*c*c-300*c*c):0));
        }
        public double DividerCurrent(double source,double seriesOhms,double kelvin)
        {
            Finite(source,"temperature circuit source");
            Range(seriesOhms,1e-6,1e12,"Temperature circuit series resistance");
            double r=Resistance(kelvin),current=source/(seriesOhms+r),volts=current*r;
            if(Math.Abs(volts)>Inputs["maximumVolts"]||current*volts>Inputs["maximumWatts"]) throw new InvalidOperationException("Resistive sensor electrical support exceeded; failure behavior is not guessed.");
            return current;
        }
        public double MaximumPowerSlope(double source,double seriesOhms)
        {
            Finite(source,"sensor source");
            Range(seriesOhms,1e-6,1e12,"Sensor series resistance");
            // Analytic conservative bound: |dP/dT| <= V² |R'| / Rs².
            double slope;
            if(Family==InstrumentedFamily.NtcThermistor)
            {
                double t=Inputs["minimumKelvin"];
                slope=Resistance(t)*Inputs["betaKelvin"]/(t*t);
            }
            else
            {
                double c=Math.Max(Math.Abs(Inputs["minimumKelvin"]-273.15),Math.Abs(Inputs["maximumKelvin"]-273.15));
                slope=Inputs["zeroOhms"]*(Math.Abs(Inputs["A"])+2*Math.Abs(Inputs["B"])*c+Math.Abs(Inputs["C"])*(4*c*c*c+300*c*c));
            }
            return source*source*slope/(seriesOhms*seriesOhms);
        }
        public double IndicatedKelvin(double measuredOhms)
        {
            Finite(measuredOhms,"measured resistance");
            double lo=Inputs["minimumKelvin"],hi=Inputs["maximumKelvin"];
            double a=Resistance(lo),b=Resistance(hi);
            if(measuredOhms<Math.Min(a,b)||measuredOhms>Math.Max(a,b)) throw new ArgumentException("Measured resistance cannot be extrapolated beyond supported calibration law.");
            for(int i=0;i<80;i++)
            {
                double mid=lo+(hi-lo)*.5;
                if((Resistance(mid)<measuredOhms)==(Family==InstrumentedFamily.PlatinumRtd)) lo=mid;
                else hi=mid;
            }
            return lo+(hi-lo)*.5;
        }
    }
}
