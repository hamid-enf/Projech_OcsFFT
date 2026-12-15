using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyAnalogStamp
    {
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout l,AssemblyComponent p,AssemblyInterval t)
        {
            var a=p.Analog??throw new ArgumentException("Retained analog construction required.");
            if(a.Electrostatic!=null) AssemblyElectrostaticStamp.Apply(e,l,p,t);
            else if(a.Piezoelectric!=null) AssemblyPiezoelectricStamp.Apply(e,l,p,t);
            else if(a.ElectrochemicalCell!=null) AssemblyElectrochemicalCellStamp.Apply(e,l,p,t);
            else if(a.Photovoltaic!=null) AssemblyPhotovoltaicStamp.Apply(e,l,p,t);
            else if(a.ShuntReference!=null) AssemblyShuntReferenceStamp.Apply(e,l,p,t);
            else if(a.MovingCoil!=null) AssemblyMovingCoilStamp.Apply(e,l,p,t);
            else if(a.Thermoelectric!=null) AssemblyThermoelectricStamp.Apply(e,l,p,t);
            else if(a.WeightedDac!=null) AssemblyWeightedDacStamp.Apply(e,l,p,t);
            else if(a.TrackHold!=null) AssemblyTrackHoldStamp.Apply(e,l,p,t);
            else if(a.Multiplexer!=null) AssemblyMuxStamp.Apply(e,l,p,t);
            else if(a.OpticalCoupler!=null) AssemblyOpticalCouplerStamp.Apply(e,l,p,t);
            else if(a.DifferentialLink!=null) AssemblyDifferentialLinkStamp.Apply(e,l,p,t);
            else if(a.ChargePump!=null) AssemblyChargePumpStamp.Apply(e,l,p,t);
            else if(a.Motor!=null) AssemblyBrushMotorStamp.Apply(e,l,p,t);
            else if(a.GeneralIc!=null) AssemblyGeneralIcStamp.Apply(e,l,p,t);
            else if(a.LinearPass!=null) AssemblyLinearPassStamp.Apply(e,l,p,t);
            else if(a.Instrumentation!=null) AssemblyInstrumentationStageStamp.Apply(e,l,p,t);
            else if(a.DigitalPot!=null) AssemblyDigitalPotAdapter.Stamp(e,p,t);
            else if(a.Semiconductor!=null) Semiconductor(e,l,p,t);
            else if(a.Transformer!=null) Transformer(e,l,p,t);
            else if(a.Switch!=null) Contact(e,p,t);
            else if(a.Potentiometer!=null) Potentiometer(e,p);
            else if(a.Lamp!=null) Lamp(e,l,p,t);
            else if(a.Amplifier!=null) Amplifier(e,l,p,t);
            else throw new ArgumentException("Missing analog assembly constitutive adapter.");
        }
        private static void Semiconductor(AssemblyEvaluation e,AssemblyUnknownLayout l,AssemblyComponent p,AssemblyInterval t)
        {
            var model=p.Analog.Semiconductor.Model;
            var pins=model.TerminalNames;
            var voltage=pins.Select(pin=>e.Pin(p,pin)).ToArray();
            var previousVoltage=pins.Select(pin=>l.Pin(t.Previous,p,pin)).ToArray();
            var auxiliary=Enumerable.Range(0,model.AuxiliaryCount).Select(i=>e.State(p,"carrier-"+i)).ToArray();
            var previousAuxiliary=Enumerable.Range(0,model.AuxiliaryCount).Select(i=>l.State(t.Previous,p,"carrier-"+i)).ToArray();
            var current=DeviceLaws.Evaluate(model,voltage,auxiliary,previousAuxiliary,t.Step,false);
            var before=DeviceLaws.Evaluate(model,previousVoltage,previousAuxiliary,previousAuxiliary,t.Step,false);
            double chargeWork=0,displacementNorm=0;
            for(int i=0;i<3;i++)
            {
                double displacement=(current.Charges[i].Value-before.Charges[i].Value)/t.Step;
                double total=current.Currents[i].Value+displacement;
                e.Current(p,pins[i],total);
                e.Observe(p,"conduction-"+pins[i],"A",current.Currents[i].Value);
                e.Observe(p,"displacement-"+pins[i],"A",displacement);
                e.Observe(p,"charge-"+pins[i],"C",current.Charges[i].Value);
                chargeWork+=voltage[i]*displacement;
                displacementNorm+=Math.Abs(displacement);
            }
            for(int i=0;i<auxiliary.Length;i++) e.Equation(p,"carrier-"+i,current.AuxiliaryResiduals[i].Value);
            e.Observe(p,"conduction-power","W",current.ConductionPowerWatts);
            e.Observe(p,"charge-terminal-work-rate","W",chargeWork);
            e.Observe(p,"absolute-displacement-current-sum","A",displacementNorm);
            e.Observe(p,"junction-continuation","1",current.UsesExponentialContinuation?1:0);
            if(e.Strict) DeviceLaws.RequireAcceptedValidity(model,voltage,current,auxiliary);
        }
        internal static double Inductance(TransformerConstruction m,int row,int column)
        {
            double primary=m.Primary().Typ;
            double ratio=m.Ratio(row)*m.Ratio(column);
            if(row==column) return primary*ratio;
            return primary*m.Value("coupling")*ratio*m.Dot(row)*m.Dot(column);
        }
        private static void Capacitor(AssemblyEvaluation e,AssemblyUnknownLayout l,AssemblyComponent p,AssemblyInterval t,string plus,string minus,double farads,string name)
        {
            if(farads==0) return;
            double voltage=e.Voltage(p,plus,minus);
            double prior=l.Pin(t.Previous,p,plus)-l.Pin(t.Previous,p,minus);
            double current=farads*(voltage-prior)/t.Step;
            e.Pair(p,plus,minus,current);
            e.Observe(p,name+".energy","J",.5*farads*voltage*voltage);
            e.Observe(p,name+".numerical-loss","J",.5*farads*(voltage-prior)*(voltage-prior));
        }
        private static void Transformer(AssemblyEvaluation e,AssemblyUnknownLayout l,AssemblyComponent p,AssemblyInterval t)
        {
            var m=p.Analog.Transformer;
            int count=m.WindingCount;
            var currents=Enumerable.Range(0,count).Select(i=>e.State(p,"winding-"+i)).ToArray();
            var previous=Enumerable.Range(0,count).Select(i=>l.State(t.Previous,p,"winding-"+i)).ToArray();
            double energy=0,numericalLoss=0,copperLoss=0;
            for(int i=0;i<count;i++)
            {
                string dot="W"+(i+1)+"D",end="W"+(i+1)+"E";
                double derivative=0;
                for(int j=0;j<count;j++)
                {
                    double mutual=Inductance(m,i,j);
                    derivative+=mutual*(currents[j]-previous[j])/t.Step;
                    energy+=.5*currents[i]*mutual*currents[j];
                    numericalLoss+=.5*(currents[i]-previous[i])*mutual*(currents[j]-previous[j]);
                }
                double resistance=m.Resistance(i).Typ;
                double drop=e.Voltage(p,dot,end);
                e.Equation(p,"winding-"+i,drop-resistance*currents[i]-derivative);
                e.Pair(p,dot,end,currents[i]);
                copperLoss+=resistance*currents[i]*currents[i];
                e.Observe(p,"w"+(i+1)+".voltage","V",drop);
                e.Observe(p,"w"+(i+1)+".copper-power","W",resistance*currents[i]*currents[i]);
                Capacitor(e,l,p,t,dot,end,m.Value(TransformerConstruction.Key(i,"selfCapacitance")),"w"+(i+1)+".cap");
                if(i>0) Capacitor(e,l,p,t,"W1D",dot,m.Value("interwindingCapacitance"),"inter-1-"+(i+1));
            }
            double primaryVoltage=e.Voltage(p,"W1D","W1E");
            double coreLoss=primaryVoltage*primaryVoltage/m.Value("coreLossResistance");
            e.Pair(p,"W1D","W1E",primaryVoltage/m.Value("coreLossResistance"));
            e.Observe(p,"magnetic-energy","J",energy);
            e.Observe(p,"magnetic-numerical-loss","J",numericalLoss);
            e.Observe(p,"copper-power","W",copperLoss);
            e.Observe(p,"core-shunt-power","W",coreLoss);
            e.Observe(p,"flux-density","T",m.CoreFluxDensity(m.Primary().Typ,currents));
            if(e.Strict)
            {
                m.RequireLinearState(m.Primary().Typ,currents);
                if(energy< -1e-16||numericalLoss< -1e-16) throw new InvalidOperationException("Passive transformer inductance matrix lost positive energy.");
            }
        }
        private static void Contact(AssemblyEvaluation e,AssemblyComponent p,AssemblyInterval t)
        {
            var document=p.Analog.Switch;
            var model=document.Assembly.Electrical;
            double ambient=p.Environment.At(t.End)-273.15;
            int closedCount=0;
            foreach(var route in model.Routes)
            {
                bool closed=document.Plan.ClosedAt(route.Id,t.Midpoint,true);
                double resistance=model.Resistance(closed,ambient);
                double voltage=e.Voltage(p,route.CommonPin,route.ThrowPin);
                double current=voltage/resistance;
                e.Pair(p,route.CommonPin,route.ThrowPin,current);
                e.Observe(p,route.Id+".closed","1",closed?1:0);
                e.Observe(p,route.Id+".current","A",current);
                e.Observe(p,route.Id+".power","W",voltage*current);
                if(closed) closedCount++;
            }
            e.Observe(p,"closed-route-count","1",closedCount);
            for(int pole=0;pole<model.PoleCount;pole++) e.Observe(p,"pole-"+pole+".position","1",document.Plan.PositionAt(pole,t.End));
        }
        private static void Potentiometer(AssemblyEvaluation e,AssemblyComponent p)
        {
            var model=p.Analog.Potentiometer;
            double a=e.Pin(p,"A"),w=e.Pin(p,"W"),b=e.Pin(p,"B");
            double upper=model.UpperOhms,lower=model.LowerOhms,contact=model.ContactOhms;
            double tap=(a/upper+b/lower+w/contact)/(1/upper+1/lower+1/contact);
            double ia=(a-tap)/upper,ib=(b-tap)/lower,iw=(w-tap)/contact;
            double track=ia*ia*upper+ib*ib*lower;
            double contactPower=iw*iw*contact;
            e.Current(p,"A",ia);
            e.Current(p,"B",ib);
            e.Current(p,"W",iw);
            e.Observe(p,"tap-voltage","V",tap);
            e.Observe(p,"track-power","W",track);
            e.Observe(p,"contact-power","W",contactPower);
            e.Observe(p,"mechanical-position","1",model.Position);
            e.Observe(p,"electrical-fraction","1",model.Fraction);
            if(e.Strict)
            {
                if(track>model.Value("maximumTrackWatts")) throw new InvalidOperationException("Manual pot track-power boundary exceeded.");
                if(Math.Abs(iw)>model.Value("maximumWiperAmps")) throw new InvalidOperationException("Manual pot contact-current boundary exceeded.");
                if(new[] {a,w,b}.Max()-new[] {a,w,b}.Min()>model.Value("maximumTerminalVolts")) throw new InvalidOperationException("Manual pot terminal-span boundary exceeded.");
            }
        }
        private static void Lamp(AssemblyEvaluation e,AssemblyUnknownLayout l,AssemblyComponent p,AssemblyInterval t)
        {
            var model=p.Analog.Lamp;
            double temperature=e.State(p,"filament"),prior=l.State(t.Previous,p,"filament");
            double ambient=p.Environment.At(t.End);
            double resistance=model.Resistance(temperature);
            double voltage=e.Voltage(p,"P","N"),current=voltage/resistance;
            double input=voltage*current;
            double radiation=model.RadiationToAmbient(temperature,ambient);
            double conduction=model.ConductionToAmbient(temperature,ambient);
            double capacity=model.HeatCapacityJoulesPerKelvin;
            e.Pair(p,"P","N",current);
            e.Equation(p,"filament",capacity*(temperature-prior)/t.Step-input+radiation+conduction);
            e.Observe(p,"resistance","ohm",resistance);
            e.Observe(p,"electrical-heating","W",input);
            e.Observe(p,"radiation-to-ambient","W",radiation);
            e.Observe(p,"support-conduction","W",conduction);
            e.Observe(p,"thermal-increment","J",capacity*(temperature-prior));
            e.Observe(p,"transmitted-gray-radiation","W",radiation*model.EnvelopeTransmission);
            if(e.Strict&&Math.Abs(current)>model.MaximumAbsAmps) throw new InvalidOperationException("Filament current outside declared validity; no melting/failure law invented.");
        }
        private static void Amplifier(AssemblyEvaluation e,AssemblyUnknownLayout l,AssemblyComponent p,AssemblyInterval t)
        {
            var model=p.Analog.Amplifier;
            double positive=e.Pin(p,"V+"),negative=e.Pin(p,"V-");
            double plus=e.Pin(p,"IN+"),minus=e.Pin(p,"IN-");
            double span=positive-negative;
            if(span<=0)
            {
                if(e.Strict) throw new InvalidOperationException("General opamp needs positive supported supply span.");
                span=Math.Max(span,.001);
            }
            double signal=e.State(p,"signal");
            double prior=l.State(t.Previous,p,"signal");
            double internalVolts=negative+signal;
            double target;
            if(e.Strict)
            {
                model.RequireRails(positive,negative);
                if(signal<model.OutputHeadroomVolts-1e-8||signal>span-model.OutputHeadroomVolts+1e-8)
                    throw new InvalidOperationException("Retained opamp signal state lies outside actual supported rail headroom; arbitrary supply-collapse recovery is not modeled.");
                if(e.Pin(p,"OUT")<negative-1e-8||e.Pin(p,"OUT")>positive+1e-8)
                    throw new InvalidOperationException("Externally forced opamp output outside supply rails requires an unavailable protection/back-power law.");
                foreach(double input in new[] {plus,minus})
                    if(input<negative+model.InputHeadroomVolts||input>positive-model.InputHeadroomVolts)
                        throw new InvalidOperationException("General opamp input is outside declared common-mode domain.");
            }
            double half=Math.Max(.001,span*.5-model.OutputHeadroomVolts);
            target=span*.5+half*Math.Tanh(model.DcOpenLoopGain*(plus-minus+model.InputOffsetVolts)/half);
            double rate=Math.Clamp(2*Math.PI*model.DominantPoleHz*(target-signal),-model.SlewVoltsPerSecond,model.SlewVoltsPerSecond);
            e.Equation(p,"signal",signal-prior-t.Step*rate);
            double output=model.OutputCurrent(internalVolts,e.Pin(p,"OUT"));
            double inputCurrent=(plus-minus)/model.InputDifferentialOhms;
            e.Pair(p,"IN+","IN-",inputCurrent);
            e.Current(p,"OUT",-output);
            double fromPositive=output>0?output:0;
            double fromNegative=output<0?output:0;
            e.Current(p,"V+",fromPositive+model.QuiescentAmps);
            e.Current(p,"V-",fromNegative-model.QuiescentAmps);
            e.Observe(p,"internal-source","V",internalVolts);
            e.Observe(p,"output-delivery","A",output);
            e.Observe(p,"signal-rate","V/s",rate);
            e.Observe(p,"supply-quiescent-power","W",(positive-negative)*model.QuiescentAmps);
            e.Observe(p,"output-stage-power","W",positive*fromPositive+negative*fromNegative-e.Pin(p,"OUT")*output);
        }
    }
}
