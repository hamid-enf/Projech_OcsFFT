using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalTerminalOperatingState
    {
        public string Pin { get; }
        public string Node { get; }
        public double Volts { get; }
        public double? IntoComponentAmps { get; }
        public double? AbsorbedWatts { get; }
        public IsolatedPackagePoint LocalEndpoint { get; }
        public IsolatedPackagePoint WorldEndpoint { get; }
        internal PhysicalTerminalOperatingState(AssemblyComponent component,string pin,PhysicalAssemblySnapshot sample)
        {
            Pin=pin;
            Node=component.Node(pin);
            Volts=sample.NodeVolts[Node];
            if(sample.HasIntervalReceipt)
            {
                if(!sample.TerminalCurrents.TryGetValue(component.Id+":"+pin,out double current)) throw new ArgumentException("Missing accepted actual terminal current; it cannot be replaced by zero.");
                IntoComponentAmps=current;
                AbsorbedWatts=Volts*current;
            }
            double depth=component.Instrumented?.Connector==null?0:component.Drive.At(sample.Seconds);
            LocalEndpoint=component.LocalEnd(pin,depth);
            double theta=component.Pose.Degrees*Math.PI/180,cos=Math.Cos(theta),sin=Math.Sin(theta);
            WorldEndpoint=new IsolatedPackagePoint(component.Pose.X+LocalEndpoint.X*cos-LocalEndpoint.Y*sin,component.Pose.Y+LocalEndpoint.X*sin+LocalEndpoint.Y*cos,component.Pose.Z+LocalEndpoint.Z);
        }
    }
    public sealed class PhysicalStateOperatingValue
    {
        public string Key { get; }
        public string Unit { get; }
        public double Value { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double DomainFraction { get; }
        public double Headroom { get; }
        internal PhysicalStateOperatingValue(AssemblyVariable variable,double value)
        {
            if(!double.IsFinite(value)) throw new ArgumentException("Actual accepted physical state must be finite.");
            Key=variable.Key;
            Unit=variable.Unit;
            Value=value;
            Minimum=variable.Minimum;
            Maximum=variable.Maximum;
            Headroom=Math.Min(value-Minimum,Maximum-value);
            DomainFraction=Maximum==Minimum?0:(value-Minimum)/(Maximum-Minimum);
        }
    }
    public sealed class PhysicalFamilyOperatingSnapshot
    {
        public string Component { get; }
        public string Family { get; }
        public double Seconds { get; }
        public int AcceptedIndex { get; }
        public bool HasInterval { get; }
        public bool CompleteRecord { get; }
        public double? KclResidual { get; }
        public double? TerminalPower { get; }
        public double Drive { get; }
        public double Environment { get; }
        public IReadOnlyList<PhysicalTerminalOperatingState> Terminals { get; }
        public IReadOnlyList<PhysicalStateOperatingValue> States { get; }
        public IReadOnlyDictionary<string,AssemblyQuantity> Quantities { get; }
        public IReadOnlyList<string> Interpretation { get; }
        public PhysicalFamilyOperatingSnapshot(PhysicalAssemblyRun run,string componentId,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Actual retained run and existing accepted endpoint required.");
            var component=run.Document.Components.Single(c=>c.Id==componentId);
            var sample=run.Samples[index];
            var terminals=component.PinIds.Select(pin=>new PhysicalTerminalOperatingState(component,pin,sample)).ToArray();
            var states=new List<PhysicalStateOperatingValue>();
            string prefix=component.Id+".";
            foreach(var variable in run.Layout.Variables.Where(v=>Owns(run.Document,component.Id,v.Key)))
                states.Add(new PhysicalStateOperatingValue(variable,sample.State(run.Layout,component,variable.Key.Substring(prefix.Length))));
            var observations=sample.Observations.Where(p=>Owns(run.Document,component.Id,p.Key)).ToDictionary(p=>p.Key.Substring(prefix.Length),p=>p.Value,StringComparer.Ordinal);
            Component=component.Id;
            Family=component.FamilyName;
            Seconds=sample.Seconds;
            AcceptedIndex=index;
            HasInterval=sample.HasIntervalReceipt;
            CompleteRecord=run.IsComplete;
            Terminals=Array.AsReadOnly(terminals);
            States=states.AsReadOnly();
            Quantities=new System.Collections.ObjectModel.ReadOnlyDictionary<string,AssemblyQuantity>(observations);
            Drive=component.Drive.At(Seconds);
            Environment=component.Environment.At(Seconds);
            if(HasInterval)
            {
                KclResidual=terminals.Sum(p=>p.IntoComponentAmps.Value);
                TerminalPower=terminals.Sum(p=>p.AbsorbedWatts.Value);
            }
            Interpretation=DescribeFamily(component).AsReadOnly();
        }
        private static bool Owns(PhysicalAssemblyDocument document,string component,string key)
        {
            var owner=document.Components.Where(c=>key.StartsWith(c.Id+".",StringComparison.Ordinal)).OrderByDescending(c=>c.Id.Length).FirstOrDefault();
            return owner?.Id==component;
        }
        private static List<string> DescribeFamily(AssemblyComponent part)
        {
            var result=new List<string>();
            var a=part.Analog;
            if(a?.GeneralIc!=null) result.Add(a.GeneralIc.Describe());
            if(a?.LinearPass!=null) result.Add(a.LinearPass.Describe());
            var e=part.Instrumented;
            var c=part.Coupled;
            if(a?.Semiconductor!=null)
            {
                result.Add("Actual base/gate and collector/drain/emitter/source nodes drive the retained semiconductor law. Terminal current includes declared charge displacement; package sharing does not share electrical coefficients.");
                result.Add("Normalized semiconductor carrier states are not spatial carrier density, die temperature or manufacturer switching-energy measurements. IGBT carrier memory is independent from the MOSFET law.");
            }
            if(a?.Switch!=null)
            {
                result.Add("Actuator motion comes from its explicit saved contact plan. Contact conductance includes finite closed resistance, open leakage, transfer state and prescribed bounce. Moving actuator is not the fixed housing.");
                result.Add("No electromagnetic coil force, arc plasma, contact welding or safety isolation is inferred for this manual prescribed actuator.");
            }
            if(a?.Transformer!=null||part.Infrastructure?.MutualFields.Count>0)
            {
                result.Add("Actual winding nodes determine excitation and loaded step-up/down behavior. The shared magnetic matrix is reciprocal; winding copper and electrical reference topology remain independent.");
                result.Add("Half I times linked flux per winding is only a partition and may be signed. Only the complete common-field energy is a physical nonnegative storage amount. No magnetic coupling creates a galvanic connection.");
                result.Add("A declared linear field is not hysteresis, saturation, core-loss or insulation certification. Turns/dots are construction coefficients, not forced measured voltage ratios.");
            }
            if(a?.Potentiometer!=null)
                result.Add("Actual A/W/B wiring loads the separate track and wiper resistance. Position is a manual mechanical parameter, not an independent digital IC register or an automatically strapped rheostat.");
            if(a?.DigitalPot!=null)
            {
                result.Add("Supply, CS, clock and data are actual main nodes. Accepted sampled logic transitions control the retained register. Analog ladder/contact current follows actual A/W/B loading.");
                result.Add("A digital-pot body is not a mechanical variable resistor. No hidden bus frame or code injection is generated by this inspection.");
            }
            if(a?.Lamp!=null)
            {
                result.Add("Filament temperature is an independent thermal state driven by actual electrical heating, support conduction and gray radiation exchange with the prescribed environment.");
                result.Add("Displayed glow is illustrative. Electrical watts or gray radiation are not calibrated visible lumens, spectral color, melting or lifetime.");
            }
            if(a?.Amplifier!=null)
                result.Add("General opamp internal signal has a retained dominant pole and slew, finite output resistance/current limit, actual rails and input headroom. Its signal state is not a physically identified storage capacitor.");
            if(e?.Amplifier!=null)
            {
                result.Add(e.Family==InstrumentedFamily.InstrumentationAmplifier?
                    "Independent instrumentation macro: both signal inputs, actual gain-port terminals RG1/RG2 and REF participate in the shared equations; no fixed-fixture gain resistor is silently inserted.":
                    "Independent high-speed macro: separate retained first/second poles, slew, finite output current and actual wired rails/load. A package does not imply bandwidth or stable feedback.");
                result.Add("These are the retained macro equations, not transistor-level recovery, rail-collapse, back-power or manufacturer-calibrated CMRR-versus-frequency behavior.");
            }
            if(e?.Temperature!=null)
                result.Add("Sensor temperature is independently integrated from actual Joule heating and ambient exchange. Resistance follows the declared NTC/RTD law; ambient is not a forced reading and package color is not calibration.");
            if(e?.Photodiode!=null)
                result.Add("Prescribed incident radiant power drives the declared photocurrent response; actual terminal voltage, dark conduction and declared capacitance determine electrical output. Optical power is not lux.");
            if(e?.Hall!=null)
                result.Add("Signed prescribed magnetic field drives a powered ratiometric sensor through its declared response. Actual supply and output loading remain part of the electrical solve.");
            if(e?.Connector!=null)
            {
                result.Add("Actual prescribed insertion depth moves only the mating half. Each retained contact path has its own engagement, finite resistance and thermal state; body overlap alone is not electrical mating.");
                result.Add("Insertion is a prescribed boundary, not a solved mechanical force/friction trajectory. Contact ratings and hot-plug arc behavior are not inferred.");
            }
            if(e?.Regulator!=null)
                result.Add("Actual input/output/ground wiring and retained dropout/current-limit/thermal-shutdown model determine regulator behavior. A setpoint is not a forced ideal output source.");
            if(e?.Buck!=null)
            {
                result.Add("Actual retained switch phase, inductor current, construction temperature and sampled control memory advance with accepted network steps. Output capacitor and load must be real wired parts.");
                result.Add("PWM state is not a precomputed animation. Switching edges are represented by the existing accepted-step policy, not certified substep event localization or unmodeled dead-time/body-diode physics.");
            }
            if(c?.Relay!=null)
            {
                result.Add("Actual coil terminals drive linkage, armature position/velocity and accepted contact state. The moving armature is separate from fixed body/core. No driver command directly forces contact operation.");
                result.Add("The original relay core keeps coil and contact circuits galvanically distinct. Explicit added dielectric paths, when retained, independently contribute displacement and optional conductive leakage. Contact bounce/arcing/welding beyond the retained relay law is not invented.");
            }
            if(c?.RelayContacts!=null) result.Add(c.RelayContacts.Describe()+" The legacy operated hybrid flag is retained compatibility metadata only; inspect actual NO/NC compression, normal force and pressure conductance instead.");
            if(c?.Dielectrics!=null) result.Add(c.Dielectrics.Describe()+" Retained added-path displacement/leakage currents already contribute to these complete actual terminal currents; do not sum them a second time. Individual dielectric thermal states do not replace original coil/semiconductor/fuse thermal laws.");
            if(c?.Optocoupler!=null)
                result.Add("Actual LED current drives the independent optocoupler carrier reservoir. Receiver current follows actual output wiring and charge extraction; an isolation package is not an automatic electrical short.");
            if(c?.Fuse!=null)
                result.Add("Actual current heats retained fuse enthalpy and accepted irreversible opening state. An open fuse is retained memory, not a temporary display color; rating/certification is not inferred from its envelope.");
            if(c!=null&&c.Relay==null&&c.Optocoupler==null&&c.Fuse==null)
                result.Add("Retained coupled-family conduction and accepted switching memory use actual external terminals. Latching/holding and clamp behavior apply only inside the explicit model domain; no generic package equivalence is substituted.");
            if(part.Infrastructure!=null)
            {
                if(part.Infrastructure.Branches.Any(b=>b.JunctionLaw?.PinLaw!=null)) result.Add("PIN charge is an independently solved population; terminal voltage does not uniquely determine memory. Recovery is actual circuit extraction/recombination, not a prescribed trr waveform.");
                if(part.Infrastructure.Branches.Any(b=>b.JunctionLaw?.DiffusionLaw!=null)) result.Add("Diffusion current is the accepted difference of original Q(V), not capacitance(V) times dV alone. Transit coefficient is not a manufacturer recovery time.");
                if(part.Infrastructure.Branches.Any(b=>b.JunctionLaw?.Dynamics?.Depletion!=null)) result.Add("Reverse depletion Q(V), differential C(V) and integral energy retain their original accepted reverse-only domain. No forward injection is silently extrapolated.");
                if(part.Infrastructure.Branches.Any(b=>b.JunctionLaw?.Optics!=null)) result.Add("Spectral area/angle/QE/transmission inputs own stationary photocurrent and energy availability. Dark dissipation, optical electrical export and electrical storage remain separate receipts.");
                if(part.Infrastructure.Branches.Any(b=>b.ThermalLaw!=null)) result.Add("Retained primary-resistor temperature and TCR are solved with electrical nodes. Case appearance does not supply missing thermal mass or a damage law.");
                if(part.Infrastructure.Branches.Any(b=>b.StorageLaw!=null)) result.Add("Nonlinear passive material laws retain charge/flux integrals, differential slope and explicit state bounds. The body does not substitute nominal C or L for an actual operating state.");
                if(part.Infrastructure.PhysicalLeads.Count==0) result.Add("This is an explicitly labelled derived bench/copper multiport, not an authored main component or a physical body with fabricated terminals.");
            }
            if(part.Primitive.HasValue) result.Add("This primitive uses its independently entered exact law and finite supported construction. Body dimensions/materials are not derived from the electrical scalar.");
            result.Add("Accepted equation/state-domain limits are implementation support, not manufacturer absolute maximum ratings. This inspection does not newly verify datasheets or certify behavior between accepted endpoints.");
            return result;
        }
        public string Describe()
        {
            var text=new StringBuilder(CompleteRecord?"COMPLETE finite record — selected accepted endpoint\n":"ACCEPTED PREFIX ONLY — selected accepted endpoint\n");
            text.Append(Component).Append(" | ").Append(Family).Append(" | index ").Append(AcceptedIndex).Append(" | t=").Append(N(Seconds)).AppendLine(" s");
            if(!HasInterval) text.AppendLine("INITIAL CONDITIONS ONLY: terminal current, terminal power, operating region and work receipts are absent, never invented as zero.");
            text.Append("Prescribed drive: ").Append(N(Drive)).Append(" | prescribed environment: ").AppendLine(N(Environment));
            text.AppendLine("ACTUAL TERMINALS");
            foreach(var p in Terminals)
            {
                text.Append(p.Pin).Append(" → ").Append(p.Node).Append(" : ").Append(N(p.Volts)).Append(" V | ").Append(p.IntoComponentAmps.HasValue?N(p.IntoComponentAmps.Value)+" A into component":"current unavailable at initial endpoint").AppendLine();
                text.Append("  world endpoint [m]: ").Append(N(p.WorldEndpoint.X)).Append(", ").Append(N(p.WorldEndpoint.Y)).Append(", ").AppendLine(N(p.WorldEndpoint.Z));
            }
            if(KclResidual.HasValue) text.Append("Terminal KCL sum: ").Append(N(KclResidual.Value)).Append(" A | absorbed terminal power: ").Append(N(TerminalPower.Value)).AppendLine(" W (not automatically heat)");
            text.AppendLine("INDEPENDENT SOLVED STATES");
            foreach(var s in States)
                text.Append(s.Key).Append(" = ").Append(N(s.Value)).Append(' ').Append(s.Unit).Append(" | support [").Append(N(s.Minimum)).Append(", ").Append(N(s.Maximum)).Append("] | dimensional headroom ").AppendLine(N(s.Headroom));
            text.AppendLine("ACTUAL ACCEPTED OBSERVATIONS");
            foreach(var p in Quantities.OrderBy(p=>p.Key,StringComparer.Ordinal)) text.Append(p.Key).Append(" = ").Append(N(p.Value.Value)).Append(' ').AppendLine(p.Value.Unit);
            text.AppendLine("INTERPRETATION / MODEL LIMITATIONS");
            foreach(string note in Interpretation) text.Append("• ").AppendLine(note);
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# "+(CompleteRecord?"Complete finite record":"Accepted prefix only")+"; selected actual endpoint, not hardware qualification\n");
            text.AppendLine("component,family,time_s,inventory,key,unit,value,minimum,maximum,world_x_m,world_y_m,world_z_m,node");
            void Row(string inventory,string key,string unit,double? value,double? minimum=null,double? maximum=null,IsolatedPackagePoint? point=null,string node="")
            {
                var fields=new[] {Component,Family,N(Seconds),inventory,key,unit,Nullable(value),Nullable(minimum),Nullable(maximum),point.HasValue?N(point.Value.X):"",point.HasValue?N(point.Value.Y):"",point.HasValue?N(point.Value.Z):"",node};
                text.AppendLine(string.Join(",",fields.Select(Q)));
            }
            foreach(var p in Terminals)
            {
                Row("terminal-voltage",p.Pin,"V",p.Volts,point:p.WorldEndpoint,node:p.Node);
                Row("terminal-current",p.Pin,"A",p.IntoComponentAmps,node:p.Node);
                Row("terminal-power",p.Pin,"W",p.AbsorbedWatts,node:p.Node);
            }
            foreach(var s in States) Row("state",s.Key,s.Unit,s.Value,s.Minimum,s.Maximum);
            foreach(var p in Quantities) Row("accepted-observation",p.Key,p.Value.Unit,p.Value.Value);
            Row("terminal-kcl","sum","A",KclResidual);
            Row("terminal-power","sum","W",TerminalPower);
            return text.ToString();
        }
        private static string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
        private static string Nullable(double? value) => value.HasValue?N(value.Value):"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
