using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class AssemblyAnalogGeometry
    {
        public static AssemblyAnalogEnvelope ManualPotentiometer(PotentiometerPackage body)
        {
            if(body==null) throw new ArgumentNullException(nameof(body));
            double height=body.Height+body.ActuatorHeight;
            var pins=new List<AssemblyAnalogPin>();
            string[] names={"A","W","B"};
            for(int i=0;i<names.Length;i++)
            {
                double x=(i/2.0-.5)*body.Length*.7;
                var anchor=new IsolatedPackagePoint(x,0,-height*.5);
                var end=new IsolatedPackagePoint(x,0,-height*.5-.006);
                pins.Add(new AssemblyAnalogPin(names[i],anchor,end,.0003));
            }
            return new AssemblyAnalogEnvelope(body.Id,body.Length,body.Width,height,"Representative manual fixed housing and separate shaft/slider","Assumed plated copper-alloy terminals",body.Provenance,pins);
        }
        public static AssemblyAnalogEnvelope Lamp(LampPackage body)
        {
            if(body==null) throw new ArgumentNullException(nameof(body));
            double height=body.BulbHeight+2.4*body.BaseHeight;
            var centre=new IsolatedPackagePoint(0,0,-body.BulbHeight*.5-body.BaseHeight*1.13);
            var shell=new IsolatedPackagePoint(body.BaseRadius,0,-body.BulbHeight*.5-body.BaseHeight*.5);
            var pins=new[] {
                new AssemblyAnalogPin("P",centre,new IsolatedPackagePoint(centre.X,centre.Y,centre.Z-.006),.0003),
                new AssemblyAnalogPin("N",shell,new IsolatedPackagePoint(shell.X+.004,shell.Y,shell.Z-.004),.0003)
            };
            return new AssemblyAnalogEnvelope(body.Id,body.BulbRadius*2,body.BulbRadius*2,height,"Representative glass envelope, metal base, insulating contact separator","Assumed attached copper-alloy base leads",body.Provenance,pins);
        }
        public static double MaximumSpan(AssemblyAnalogConstruction a)
        {
            if(a==null) throw new ArgumentNullException(nameof(a));
            double span=a.Package.Span;
            if(a.Semiconductor!=null)
            {
                var p=a.Semiconductor.Package;
                double tabTop=p.HeightMetres*.5+p.TabHeightMetres*.8;
                span=Math.Max(span,tabTop*2);
                span=Math.Max(span,p.TabWidthMetres);
                span=Math.Max(span,p.DepthMetres+p.TabThicknessMetres*2);
            }
            if(a.Switch!=null)
            {
                var p=a.Switch.Assembly.Physical;
                double actuator=Math.Max(p.ActuatorHeight*2,Math.Max(p.ActuatorLength*2,p.ActuatorWidth));
                span=Math.Max(span,Math.Max(p.Height,p.Length)+actuator);
            }
            return span;
        }
        public static void RequireCanonicalAttachment(AssemblyAnalogConstruction a)
        {
            if(a==null) throw new ArgumentNullException(nameof(a));
            AssemblyAnalogEnvelope expected=null;
            if(a.Potentiometer!=null) expected=ManualPotentiometer(a.PotentiometerBody);
            if(a.Lamp!=null) expected=Lamp(a.LampBody);
            if(expected==null) return;
            foreach(var pin in expected.Pins)
            {
                var actual=a.Package.Pins.Single(p=>p.Id==pin.Id);
                if(Math.Abs(actual.Radius-pin.Radius)>1e-12) throw new ArgumentException("Declared canonical lead radius differs from rendered attachment.");
                RequirePoint(actual.Anchor,pin.Anchor);
                RequirePoint(actual.End,pin.End);
            }
        }
        private static void RequirePoint(IsolatedPackagePoint actual,IsolatedPackagePoint expected)
        {
            if(Math.Abs(actual.X-expected.X)>1e-12||Math.Abs(actual.Y-expected.Y)>1e-12||Math.Abs(actual.Z-expected.Z)>1e-12)
                throw new ArgumentException("Retained lead attachment differs from the actual separate package/actuator/base geometry.");
        }
        public static IReadOnlyList<string> DescribePins(AssemblyAnalogConstruction a)
        {
            if(a==null) throw new ArgumentNullException(nameof(a));
            var result=new List<string>();
            foreach(var pin in a.Package.Pins)
            {
                string meaning="Explicit independent external terminal";
                if(a.Semiconductor!=null)
                {
                    int index=a.Semiconductor.Model.TerminalNames.ToList().IndexOf(pin.Id);
                    var physical=a.Semiconductor.Package.Pins.Single(p=>p.TerminalIndex==index);
                    meaning="Physical label "+physical.Label+" maps to constitutive terminal "+index;
                    if(a.Semiconductor.Package.TabTerminalIndex==index) meaning+=" and to the explicitly declared power tab";
                }
                if(a.Transformer!=null)
                {
                    int winding=int.Parse(pin.Id.Substring(1,1),System.Globalization.CultureInfo.InvariantCulture)-1;
                    meaning="Winding "+(winding+1)+(pin.Id.EndsWith("D",StringComparison.Ordinal)?" declared dot endpoint":" declared end endpoint")+"; dot sign "+a.Transformer.Dot(winding);
                }
                if(a.Electrostatic!=null) meaning="Independent fixed electrostatic terminal "+pin.Id+"; moving electrode uses a compliant internal strap and never rewires package leads. Either voltage polarity produces attraction; positive displacement closes the actual modeled gap.";
                if(a.Piezoelectric!=null) meaning="Independent fixed piezoelectric terminal "+pin.Id+"; blade deformation never rewires the fixed clamp leads. Positive P-to-N voltage drives positive coordinate by declared reciprocal coupling.";
                if(a.ElectrochemicalCell!=null) meaning="Independent finite-charge cell "+pin.Id+"; P positive terminal, N negative terminal. Physical tabs do not imply chemistry, capacity, current rating or a BMS.";
                if(a.Photovoltaic!=null) meaning="Independent illuminated junction "+pin.Id+"; P cathode, N anode. Light is a prescribed optical boundary, not an electrical terminal or an ideal voltage source.";
                if(a.ShuntReference!=null) meaning="Independent avalanche shunt "+pin.Id+"; P is cathode, N anode, not commercial pin numbering or a forced nominal reference voltage";
                if(a.MovingCoil!=null) meaning="Independent fixed moving-coil electrical terminal "+pin.Id+"; diaphragm motion never rewires the electrical pin or changes package pose";
                if(a.Thermoelectric!=null) meaning="Independent reciprocal module electrical "+pin.Id+"; ceramic faces are thermal states, not extra electrical pins or manufacturer numbered leads";
                if(a.WeightedDac!=null) meaning="Independent nine-pin weighted resistor DAC "+pin.Id+"; actual reference and output energy paths, not an ideal code-voltage source or manufacturer numbered pin";
                if(a.TrackHold!=null) meaning="Independent six-pin track/hold "+pin.Id+" terminal; H is actual hold storage and OUT a finite supply-powered resistor buffer, not an ideal forced sampled voltage";
                if(a.Multiplexer!=null) meaning="Independent finite-gate mux "+pin.Id+" terminal; COM/X paths are bilateral actual conductances with gate feedthrough, not ideal selected voltages or commercial pin numbers";
                if(a.OpticalCoupler!=null) meaning="Independent fixed optical coupler "+pin.Id+" terminal; A/K are LED, C/E are bilateral light-controlled conductance. Finite cross-barrier leakage/C are explicit; no commercial pin numbering or isolation rating inferred";
                if(a.DifferentialLink!=null) meaning="Fixed educational differential link "+pin.Id+" terminal; A/B use actual shared graph nodes, REN is active low, RO is a finite loaded output; no commercial pin numbering inferred";
                if(a.ChargePump!=null) meaning="Fixed educational autonomous pump "+pin.Id+" electrical pin; CP/CN require external flying field, OUT is not a forced nominal rail; no commercial numbered pinout inferred";
                if(a.Motor!=null) meaning="Fixed "+pin.Id+" armature terminal; rotating shaft is a separate mechanical state, not an electrical pin or forced-speed command";
                if(a.Potentiometer!=null) meaning=pin.Id=="W"?"External wiper through separate finite contact resistance":"External resistive track end; no automatic wiper strap";
                if(a.Lamp!=null) meaning=pin.Id=="P"?"Attached base centre-contact lead":"Attached metal-shell return lead; polarity not an incandescent rectification law";
                if(a.DigitalPot!=null) meaning=pin.Id=="CS"||pin.Id=="SCLK"||pin.Id=="SDI"?"Actual external logic node; sampled threshold with no input-clamp/back-power model":"Independent IC analog or power terminal; supply domain enforced";
                if(a.Instrumentation!=null) meaning=pin.Id switch {
                    "RG1"=>"External noninverting front-stage feedback node; wire a real resistor to RG2 or leave independently loaded",
                    "RG2"=>"External inverting front-stage feedback node; no hidden gain resistor is inserted",
                    "REF"=>"Actual downstream reference input with independent finite loading to V-",
                    "OUT"=>"Independent final-stage finite output resistance and current compliance",
                    "V+" or "V-"=>"Actual rail supplies idle, input-loading and independently resolved stage load currents",
                    _=>"Actual signal input with explicit differential/common resistance, capacitance, bias and finite front gain"
                };
                result.Add(pin.Id+": "+meaning);
            }
            return result.AsReadOnly();
        }
    }
}
