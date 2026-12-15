using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class AssemblyAnalogOperatingReview
    {
        public static string Describe(PhysicalAssemblyRun run,int sampleIndex)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            if(sampleIndex<0||sampleIndex>=run.Samples.Count) throw new ArgumentOutOfRangeException(nameof(sampleIndex));
            var sample=run.Samples[sampleIndex];
            var text=new StringBuilder("Accepted shared-node analog operating review\n");
            text.Append("Endpoint ").Append(N(sample.Seconds)).AppendLine(" s");
            if(!sample.HasIntervalReceipt)
            {
                text.AppendLine("Initial node/state conditions only. No solved conduction current, operating region or power receipt is available.");
                return text.ToString();
            }
            foreach(var p in run.Document.Components.Where(p=>p.Analog!=null))
            {
                var a=p.Analog;
                double Pin(string pin) => sample.NodeVolts[p.Node(pin)];
                double State(string key) => sample.State(run.Layout,p,key);
                double Observation(string key) => sample.Observation(p.Id,key);
                text.AppendLine();
                text.Append(p.Id).Append(" / ").AppendLine(p.FamilyName);
                foreach(string pin in p.PinIds)
                    text.Append("  ").Append(pin).Append(" → ").Append(p.Node(pin)).Append(" : ").Append(N(Pin(pin))).Append(" V; into device ").Append(N(sample.TerminalCurrents[p.Id+":"+pin])).AppendLine(" A");
                if(a.Electrostatic!=null) text.AppendLine(new ElectrostaticInterval(run,p.Id,sampleIndex).Describe());
                else if(a.Piezoelectric!=null) text.AppendLine(new PiezoelectricInterval(run,p.Id,sampleIndex).Describe());
                else if(a.ElectrochemicalCell!=null) text.AppendLine(new ElectrochemicalCellInterval(run,p.Id,sampleIndex).Describe());
                else if(a.Photovoltaic!=null) text.AppendLine(new PhotovoltaicInterval(run,p.Id,sampleIndex).Describe());
                else if(a.ShuntReference!=null) text.AppendLine(new ShuntReferenceInterval(run,p.Id,sampleIndex).Describe());
                else if(a.MovingCoil!=null) text.AppendLine(new MovingCoilInterval(run,p.Id,sampleIndex).Describe());
                else if(a.Thermoelectric!=null) text.AppendLine(new ThermoelectricInterval(run,p.Id,sampleIndex).Describe());
                else if(a.WeightedDac!=null) text.AppendLine(new WeightedDacInterval(run,p.Id,sampleIndex).Describe());
                else if(a.TrackHold!=null) text.AppendLine(new TrackHoldInterval(run,p.Id,sampleIndex).Describe());
                else if(a.Multiplexer!=null) text.AppendLine(new MuxInterval(run,p.Id,sampleIndex).Describe());
                if(a.OpticalCoupler!=null) text.AppendLine(new OpticalCouplerInterval(run,p.Id,sampleIndex).Describe());
                if(a.DifferentialLink!=null) text.AppendLine(new DifferentialLinkInterval(run,p.Id,sampleIndex).Describe());
                if(a.ChargePump!=null) text.AppendLine(new ChargePumpInterval(run,p.Id,sampleIndex).Describe());
                if(a.Motor!=null) text.AppendLine(new BrushMotorInterval(run,p.Id,sampleIndex).Describe());
                if(a.GeneralIc!=null) text.AppendLine(new GeneralIcInterval(run,p.Id,sampleIndex).Describe());
                if(a.LinearPass!=null) text.AppendLine(new LinearPassInterval(run,p.Id,sampleIndex).Describe());
                if(a.Semiconductor!=null)
                {
                    var model=a.Semiconductor.Model;
                    double[] voltage=model.TerminalNames.Select(Pin).ToArray();
                    double[] auxiliary=Enumerable.Range(0,model.AuxiliaryCount).Select(i=>State("carrier-"+i)).ToArray();
                    var previous=run.Samples[Math.Max(0,sampleIndex-1)];
                    double[] prior=Enumerable.Range(0,model.AuxiliaryCount).Select(i=>previous.State(run.Layout,p,"carrier-"+i)).ToArray();
                    double step=sample.Seconds-previous.Seconds;
                    var point=DeviceLaws.Evaluate(model,voltage,auxiliary,prior,step,false);
                    text.Append("  Constitutive region: ").AppendLine(point.Region);
                    text.Append("  Conduction terminal power ").Append(N(point.ConductionPowerWatts)).AppendLine(" W");
                    text.Append("  Charge terminal work rate ").Append(N(Observation("charge-terminal-work-rate"))).AppendLine(" W; not a junction heat estimate");
                    for(int i=0;i<auxiliary.Length;i++) text.Append("  Retained normalized carrier state ").Append(i).Append(" = ").AppendLine(N(auxiliary[i]));
                    text.AppendLine("  Terminal currents include endpoint charge displacement. Package color is not a die-temperature or carrier-speed measurement.");
                }
                if(a.Transformer!=null)
                {
                    var m=a.Transformer;
                    for(int i=0;i<m.WindingCount;i++)
                    {
                        string dot="W"+(i+1)+"D",end="W"+(i+1)+"E";
                        text.Append("  Winding ").Append(i+1).Append(" dot-minus-end ").Append(N(Pin(dot)-Pin(end))).Append(" V; copper current ").Append(N(State("winding-"+i))).AppendLine(" A");
                        text.Append("  Signed open-circuit construction ratio to winding 1: ").Append(N(m.Dot(i)*m.Ratio(i))).AppendLine("; actual loaded voltage is solved, not imposed by this ratio");
                    }
                    text.Append("  Core flux density ").Append(N(Observation("flux-density"))).Append(" T; linear boundary ±").Append(N(m.Value("maximumAbsFluxDensity"))).AppendLine(" T");
                    text.Append("  Field energy ").Append(N(Observation("magnetic-energy"))).AppendLine(" J");
                    text.AppendLine("  Step-up/down follows which winding is driven. Dot reversal is a terminal connection edit; no permanent step-up family label is assigned.");
                }
                if(a.Potentiometer!=null)
                {
                    var m=a.Potentiometer;
                    text.Append("  Shaft fraction ").Append(N(m.Position)).Append("; unloaded taper fraction ").AppendLine(N(m.Fraction));
                    text.Append("  Actual tap ").Append(N(Observation("tap-voltage"))).Append(" V; external wiper ").Append(N(Pin("W"))).AppendLine(" V");
                    double span=Pin("A")-Pin("B");
                    text.Append("  Loaded W fraction relative to actual A/B: ").AppendLine(Math.Abs(span)>1e-12?N((Pin("W")-Pin("B"))/span):"undefined: A and B have equal potential");
                    text.Append("  Track work rate ").Append(N(Observation("track-power"))).Append(" W; separate contact ").Append(N(Observation("contact-power"))).AppendLine(" W");
                    text.AppendLine("  W/B are not automatically strapped. External loading, finite end resistance and wiper contact change the output.");
                }
                if(a.Switch!=null)
                {
                    foreach(var route in a.Switch.Assembly.Electrical.Routes)
                    {
                        bool closed=Observation(route.Id+".closed")!=0;
                        text.Append("  ").Append(route.Id).Append(closed?" closed":" open, finite declared leakage").Append("; ").Append(N(Observation(route.Id+".current"))).AppendLine(" A");
                    }
                    text.AppendLine("  Contact receipts describe the preceding interval. Endpoint moving geometry may already show the next right-sided contact state.");
                    text.AppendLine("  Bounce and motion are prescribed by the retained plan; no arc, contact welding, wear or operating-force integration is claimed.");
                }
                if(a.Lamp!=null)
                {
                    text.Append("  Filament ").Append(N(State("filament"))).Append(" K; resistance ").Append(N(Observation("resistance"))).AppendLine(" ohm");
                    text.Append("  Electrical heating ").Append(N(Observation("electrical-heating"))).AppendLine(" W");
                    text.Append("  Radiation to ambient ").Append(N(Observation("radiation-to-ambient"))).Append(" W; support exchange ").Append(N(Observation("support-conduction"))).AppendLine(" W");
                    text.AppendLine("  Glow uses accepted temperature only. Gray transmitted radiation is not a lumen, lux, spectral-color or lifetime qualification.");
                }
                if(a.Amplifier!=null)
                {
                    var m=a.Amplifier;
                    double delivered=Observation("output-delivery");
                    text.Append("  Differential input ").Append(N(Pin("IN+")-Pin("IN-"))).AppendLine(" V");
                    text.Append("  Relative retained signal state ").Append(N(State("signal"))).AppendLine(" V above actual negative rail");
                    text.Append("  Output delivery ").Append(N(delivered)).Append(" A / smooth compliance ±").Append(N(m.OutputLimitAmps)).AppendLine(" A");
                    text.Append("  Signal rate ").Append(N(Observation("signal-rate"))).Append(" V/s / slew boundary ±").Append(N(m.SlewVoltsPerSecond)).AppendLine(" V/s");
                    text.AppendLine("  Supply terminals carry output sourcing/sinking and quiescent currents. Internal signal state is a macro state, not a physical storage-energy capacitor.");
                }
                if(a.DigitalPot!=null)
                {
                    text.Append("  Held volatile code ").Append(N(Observation("register-code"))).Append(" / ").Append(a.DigitalPot.Codes-1).AppendLine();
                    text.Append("  Captured bits ").Append(N(Observation("captured-frame-bits"))).Append("; committed frames ").AppendLine(N(Observation("committed-commands")));
                    text.Append("  Powered ").Append(Observation("powered")!=0?"yes":"no").Append("; shutdown ").AppendLine(Observation("shutdown")!=0?"yes":"no");
                    text.AppendLine("  CS/SCLK/SDI come from actual explicit nodes sampled at accepted interval starts. Thresholds 0.3/0.7 of actual rails; undefined levels are refused.");
                    text.AppendLine("  Sampling delay is at most the accepted step for a resolved source edge, not asynchronous event localization. Refine timing before interpreting setup margins.");
                    text.AppendLine("  This is an independent volatile IC with an explicitly educational protocol, not a manual-pot alias or a manufacturer SPI implementation.");
                }
            }
            return text.ToString();
        }
        public static string Extremes(PhysicalAssemblyRun run)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var samples=run.Samples.Where(s=>s.HasIntervalReceipt).ToArray();
            if(samples.Length==0) return "No accepted analog operating intervals.";
            var text=new StringBuilder("Accepted endpoint extrema; not a continuous-time peak guarantee\n");
            foreach(var p in run.Document.Components.Where(p=>p.Analog!=null))
            {
                text.AppendLine(p.Id+" / "+p.FamilyName);
                foreach(string pin in p.PinIds)
                {
                    string key=p.Id+":"+pin;
                    var maximum=samples.OrderByDescending(s=>Math.Abs(s.TerminalCurrents[key])).First();
                    text.Append("  ").Append(pin).Append(" max |into-device current| ").Append(N(Math.Abs(maximum.TerminalCurrents[key]))).Append(" A at ").Append(N(maximum.Seconds)).AppendLine(" s");
                }
                foreach(var variable in run.Layout.Variables.Where(v=>v.Key.StartsWith(p.Id+".",StringComparison.Ordinal)))
                {
                    string key=variable.Key.Substring(p.Id.Length+1);
                    double min=samples.Min(s=>s.State(run.Layout,p,key));
                    double max=samples.Max(s=>s.State(run.Layout,p,key));
                    text.Append("  ").Append(key).Append(" : ").Append(N(min)).Append(" .. ").Append(N(max)).Append(' ').AppendLine(variable.Unit);
                }
            }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G9",CultureInfo.InvariantCulture);
    }
}
