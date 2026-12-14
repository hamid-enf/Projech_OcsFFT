using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyOpticalCouplerStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> initialPin)
        {
            var m=part.Analog?.OpticalCoupler;
            if(m==null) return;
            m.RequireVoltages((a,b)=>initialPin(a)-initialPin(b));
            m.RequireKelvin(part.Environment.Before);
            m.RequireKelvin(part.Environment.During);
            if(part.Environment.Timeline!=null)
                foreach(var edge in part.Environment.Timeline.Edges) m.RequireKelvin(edge.ValueAfter);
            add(OpticalCouplerModel.Current,"A",m.V("initialCurrent"),-m.V("maximumCurrent"),m.V("maximumCurrent"),.01,1e-10);
            add(OpticalCouplerModel.PhotonEnergy,"J",m.V("initialOpticalJoules"),0,m.V("maximumOpticalJoules"),1e-8,1e-14);
            add(OpticalCouplerModel.LedKelvin,"K",m.V("initialLedKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
            add(OpticalCouplerModel.DetectorKelvin,"K",m.V("initialDetectorKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.OpticalCoupler;
            double i=e.State(part,OpticalCouplerModel.Current),u=e.State(part,OpticalCouplerModel.PhotonEnergy);
            double led=e.State(part,OpticalCouplerModel.LedKelvin),detector=e.State(part,OpticalCouplerModel.DetectorKelvin);
            double oldU=layout.State(t.Previous,part,OpticalCouplerModel.PhotonEnergy);
            double oldLed=layout.State(t.Previous,part,OpticalCouplerModel.LedKelvin),oldDetector=layout.State(t.Previous,part,OpticalCouplerModel.DetectorKelvin);
            double input=e.Voltage(part,"A","K"),output=e.Voltage(part,"C","E"),junction=input-m.V("ledSeriesOhms")*i;
            double emitted=m.EmittedWatts(junction,led),absorbed=m.AbsorbedWatts(u),escaped=m.EscapedWatts(u);
            double g=m.OutputSiemens(u,detector),outputCurrent=g*output;
            double ledHeat=input*i-emitted,outputHeat=output*outputCurrent;
            double barrierHeat=0,stored=0,oldStored=0,defect=0,capacitorWork=0;
            double ambient=part.Environment.At(t.Midpoint),interdie=m.V("interdieConductance")*(led-detector);
            void O(string key,string unit,double value) => e.Observe(part,"optical-coupler."+key,unit,value);
            e.Pair(part,"A","K",i);
            e.Pair(part,"C","E",outputCurrent);
            foreach(string left in new[] {"A","K"})
                foreach(string right in new[] {"C","E"})
                {
                    double v=e.Voltage(part,left,right),amps=v/m.V("isolationOhms");
                    e.Pair(part,left,right,amps);
                    barrierHeat+=v*amps;
                    O("barrier."+left+right+".volts","V",v);
                    O("barrier."+left+right+".amps","A",amps);
                }
            void Capacitor(string name,string from,string to,double farads)
            {
                double v=e.Voltage(part,from,to),old=layout.Pin(t.Previous,part,from)-layout.Pin(t.Previous,part,to);
                double amps=farads*(v-old)/t.Step;
                e.Pair(part,from,to,amps);
                stored+=.5*farads*v*v;
                oldStored+=.5*farads*old*old;
                defect+=.5*farads*(v-old)*(v-old);
                capacitorWork+=t.Step*v*amps;
                O(name+".charge","C",farads*v);
                O(name+".displacement","A",amps);
            }
            Capacitor("led","A","K",m.V("ledFarads"));
            Capacitor("detector","C","E",m.V("outputFarads"));
            foreach(string left in new[] {"A","K"})
                foreach(string right in new[] {"C","E"}) Capacitor("barrier."+left+right,left,right,m.V("isolationFarads"));
            double ledThermal=m.V("ledThermalCapacity")*(led-oldLed),detectorThermal=m.V("detectorThermalCapacity")*(detector-oldDetector);
            double ledAmbient=t.Step*m.V("ledAmbientConductance")*(led-ambient),detectorAmbient=t.Step*m.V("detectorAmbientConductance")*(detector-ambient);
            e.Equation(part,OpticalCouplerModel.Current,i-m.JunctionCurrent(junction,led));
            e.Equation(part,OpticalCouplerModel.PhotonEnergy,u-oldU-t.Step*(emitted-absorbed-escaped));
            e.Equation(part,OpticalCouplerModel.LedKelvin,ledThermal+ledAmbient+t.Step*interdie-t.Step*(ledHeat+.5*barrierHeat));
            e.Equation(part,OpticalCouplerModel.DetectorKelvin,detectorThermal+detectorAmbient-t.Step*interdie-t.Step*(outputHeat+absorbed+.5*barrierHeat));
            O("input-volts","V",input);
            O("junction-volts","V",junction);
            O("led-current","A",i);
            O("semiconductor-current","A",m.SemiconductorCurrent(junction,led));
            O("output-volts","V",output);
            O("output-current","A",outputCurrent);
            O("output-siemens","S",g);
            O("photo-siemens","S",m.PhotoSiemens(absorbed));
            O("led-kelvin","K",led);
            O("detector-kelvin","K",detector);
            O("ambient","K",ambient);
            O("optical-energy","J",u);
            O("optical-increment","J",u-oldU);
            O("emitted","W",emitted);
            O("absorbed","W",absorbed);
            O("escaped","W",escaped);
            O("led-heat","W",ledHeat);
            O("output-heat","W",outputHeat);
            O("barrier-heat","W",barrierHeat);
            O("interdie","W",interdie);
            O("led-thermal-increment","J",ledThermal);
            O("detector-thermal-increment","J",detectorThermal);
            O("led-ambient-work","J",ledAmbient);
            O("detector-ambient-work","J",detectorAmbient);
            O("field-energy","J",stored);
            O("field-increment","J",stored-oldStored);
            O("field-defect","J",defect);
            O("capacitor-work","J",capacitorWork);
            if(e.Strict)
            {
                m.RequireVoltages((a,b)=>e.Voltage(part,a,b));
                m.RequireKelvin(led);
                m.RequireKelvin(detector);
                m.RequireKelvin(ambient);
                InstrumentedInputs.Range(junction,m.V("minimumJunctionVolts"),m.V("maximumJunctionVolts"),"Actual LED junction voltage");
                InstrumentedInputs.Range(junction/m.ThermalVolts(led),-1e6,40,"Accepted LED exponential region; continuation is trial-only");
                InstrumentedInputs.Range(u,0,m.V("maximumOpticalJoules"),"Actual optical reservoir energy");
                foreach(string pin in OpticalCouplerModel.Pins)
                    InstrumentedInputs.Range(e.Currents[part.Id+":"+pin],-m.V("maximumPinAmps"),m.V("maximumPinAmps"),"Actual optical-coupler terminal current, no current clamp");
                if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Actual accepted optical interval exceeds declared cap.");
            }
        }
    }
}
