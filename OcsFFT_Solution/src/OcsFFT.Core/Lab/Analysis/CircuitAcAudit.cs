using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class CircuitEffectRow
    {
        public ComponentInstanceId Component { get; internal set; }
        public PassiveEffectResult Result { get; internal set; }
    }
    public sealed class CircuitNoiseRow
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public string Model { get; internal set; }
        public double OutputPowerDensity { get; internal set; }
    }
    public sealed class CircuitCornerRow
    {
        public string Assignment { get; internal set; }
        public AcPoint? Response { get; internal set; }
        public string Failure { get; internal set; }
    }
    public sealed class CircuitAcAuditReport
    {
        public AcPoint Baseline { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public IReadOnlyList<CircuitEffectRow> Effects { get; internal set; }
        public IReadOnlyList<CircuitNoiseRow> Noise { get; internal set; }
        public IReadOnlyList<CircuitCornerRow> Corners { get; internal set; }
        public IReadOnlyList<string> Coverage { get; internal set; }
        public double OutputNoiseVoltsPerRootHz { get; internal set; }
        public string NoiseFailure { get; internal set; }
        public string CornerLimitation { get; internal set; }
        public string ToText()
        {
            var text=new StringBuilder("CIRCUIT AC AUDIT · INDICATIVE, NOT CALIBRATION OR COMPLETENESS CERTIFICATION\n");
            text.Append("Frequency ").Append(F(Baseline.FrequencyHz)).Append(" Hz · ambient ").Append(F(AmbientCelsius)).AppendLine(" C")
                .Append("Baseline ").Append(F(Baseline.Magnitude)).Append(" V · ").Append(F(Baseline.PhaseDegrees)).AppendLine(" deg\n");
            text.AppendLine("ALL CONFIGURED PASSIVE ABLATIONS (one effect on one part at a time)");
            foreach(var row in Effects)
            {
                text.Append(row.Component).Append(" / ").Append(row.Result.Effect).Append(": ");
                if(row.Result.Failure!=null) text.Append("REFUSED ").AppendLine(row.Result.Failure);
                else text.Append("|delta complex V| ").Append(F(row.Result.ComplexDeltaVolts)).Append(" V · ")
                    .Append(double.IsFinite(row.Result.RelativeComplexChangePercent)?F(row.Result.RelativeComplexChangePercent)+"%":"relative undefined").AppendLine();
            }
            text.AppendLine("\nISOTHERMAL RESISTOR JOHNSON NOISE AT THIS FREQUENCY");
            if(NoiseFailure!=null) text.Append("INCOMPLETE/REFUSED: ").AppendLine(NoiseFailure);
            else text.Append("Uncorrelated RSS output ").Append(F(OutputNoiseVoltsPerRootHz)).AppendLine(" V/sqrt(Hz)");
            foreach(var row in Noise) text.Append(row.Primitive).Append(" / ").Append(row.Model).Append(": ").Append(F(row.OutputPowerDensity)).AppendLine(" V^2/Hz");
            text.AppendLine("\nJOINT PRIMARY R/C/L ENDPOINT SAMPLES (not guaranteed extrema)");
            if(CornerLimitation!=null) text.AppendLine(CornerLimitation);
            foreach(var row in Corners)
            {
                text.Append(row.Assignment).Append(": ");
                if(!row.Response.HasValue) text.Append("REFUSED ").AppendLine(row.Failure);
                else text.Append(F(row.Response.Value.Magnitude)).Append(" V · ").Append(F(row.Response.Value.PhaseDegrees)).AppendLine(" deg");
            }
            text.AppendLine("\nCOVERAGE / OMISSIONS"); foreach(string line in Coverage) text.Append("- ").AppendLine(line);
            return text.ToString();
        }
        private static string F(double x)=>x.ToString("G8",CultureInfo.InvariantCulture);
    }
    /// <summary>Bounded whole-circuit audit, not an assertion that all physics is
    /// modelled. Each counterfactual and tolerance corner is independently biased.
    /// Noise is a separate small-signal PSD calculation, never added to the signal.</summary>
    public static class CircuitAcAudit
    {
        private const double Boltzmann=1.380649e-23;
        private static bool Passive(ElementKind kind)=>kind==ElementKind.Resistor||kind==ElementKind.Capacitor||kind==ElementKind.Inductor;
        private static ValueMap Clone(ValueMap values)
        {
            var copy=new ValueMap(); foreach(var id in values.Ids) { PartValue v; if(values.TryGet(id,out v)) copy.Set(id,new PartValue(v.Primary,v.Source,v.SeriesResistance,v.Passive)); } return copy;
        }
        private static AcPoint Solve(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,double ambient,double frequency,
            NetId measured,NetId reference,IList<DiodeElement> diodes,IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitation)
        {
            var net=PassiveNetwork.Compile(graph,primitives,values,ambient);
            var linear=BiasedAcCircuit.Create(net.Graph,net.Elements,diodes,net.StorageBindings);
            return Response(new List<LabElement>(linear.Elements),net.Graph,frequency,measured,reference,excitation);
        }
        private static AcPoint Response(IList<LabElement> linear,CircuitGraph graph,double frequency,NetId measured,NetId reference,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitation)
        {
            AssemblyFailure failure; string detail;
            var p=AcAnalysis.AtFrequency(linear,graph,frequency,measured,reference,out failure,out detail,excitation);
            if(!p.HasValue) throw new ArgumentException(detail);
            if(!double.IsFinite(p.Value.Magnitude)) throw new ArgumentException("Nonfinite AC magnitude refused.");
            return p.Value;
        }
        public static CircuitAcAuditReport Analyze(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,double frequency,double ambient,
            NetId measured,NetId reference,IList<DiodeElement> diodes=null,IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations=null,
            CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||primitives==null||values==null) throw new ArgumentNullException();
            if(!double.IsFinite(frequency)||frequency<=0||!double.IsFinite(ambient)||ambient<=-273.15) throw new ArgumentException("Audit needs positive finite frequency and absolute temperature.");
            cancellation.ThrowIfCancellationRequested();
            var network=PassiveNetwork.Compile(graph,primitives,values,ambient);
            var selected=new List<ComponentInstanceId>(); var uncertain=new List<LabElement>(); var coverage=new List<string>();
            int noiseCount=0,branches=0;
            foreach(var e in network.Elements)
            { if(e.Kind==ElementKind.Resistor&&e.Primary.Typ>0) noiseCount++; if(e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor) branches++; if(e.Kind==ElementKind.VoltageSource&&e.SeriesResistance!=null) noiseCount++; }
            var seen=new HashSet<ComponentInstanceId>();
            foreach(var e in primitives) if(e!=null&&Passive(e.Kind)&&seen.Add(e.Owner))
            {
                PartValue value; values.TryGet(e.Owner,out value);
                if(value?.Passive!=null&&!value.Passive.Ideal) selected.Add(e.Owner);
                else coverage.Add(e.Owner+": explicit ideal/unconfigured passive; no nonideal coefficient ablations available.");
                var p=value?.Primary??e.Primary;
                if(p.Typ!=e.Primary.Typ||p.Min!=e.Primary.Min||p.Max!=e.Primary.Max)
                    throw new ArgumentException("Audit primitive/declared primary mismatch: "+e.Owner);
                if(!double.IsFinite(p.Min)||!double.IsFinite(p.Max)||p.Min>p.Typ||p.Typ>p.Max||p.Min<0||(e.Kind!=ElementKind.Resistor&&p.Min==0))
                    throw new ArgumentException("Invalid primary corner interval: "+e.Owner);
                if(p.Min!=p.Max) uncertain.Add(new LabElement(e.Owner,e.Kind,e.NetA,e.NetB,p));
                if(value!=null) coverage.Add(e.Owner+": parameter quality "+(value.Tier()?.ToString()??"unattributed")+"; quality labels are provenance, not an accuracy bound.");
            }
            // Whole-run estimate, including repeated baseline/compile/bias work.
            int cornerCount=uncertain.Count<=6?1<<uncertain.Count:0;
            double order=network.Graph.Nets.Count+branches;
            double solves=2+selected.Count*11+noiseCount+cornerCount;
            if(solves*order*order*order*(diodes!=null&&diodes.Count>0?100:2)>2e8)
                throw new ArgumentException("Whole-circuit audit exceeds bounded dense-solve budget; simplify the circuit.");
            var linear=BiasedAcCircuit.Create(network.Graph,network.Elements,diodes,network.StorageBindings);
            var nominal=new List<LabElement>(linear.Elements);
            var result=new CircuitAcAuditReport {Baseline=Response(nominal,network.Graph,frequency,measured,reference,excitations),AmbientCelsius=ambient};
            var effects=new List<CircuitEffectRow>();
            foreach(var owner in selected)
            {
                cancellation.ThrowIfCancellationRequested();
                var report=PassiveEffectAnalysis.Analyze(graph,primitives,values,owner,frequency,ambient,measured,reference,diodes,excitations);
                foreach(var row in report.Effects) effects.Add(new CircuitEffectRow {Component=owner,Result=row});
            }
            effects.Sort((a,b)=> { int cmp=b.Result.ComplexDeltaVolts.CompareTo(a.Result.ComplexDeltaVolts); if(cmp!=0) return cmp; cmp=string.CompareOrdinal(a.Component.Value,b.Component.Value); return cmp!=0?cmp:string.CompareOrdinal(a.Result.Effect,b.Result.Effect); });
            result.Effects=effects.AsReadOnly();
            var noise=new List<CircuitNoiseRow>(); double psd=0;
            try
            {
                // Synthetic current source needs a unique owner but no new nets.
                var owner=new ComponentInstanceId("audit.noise"); var ids=new HashSet<ComponentInstanceId>(); foreach(var e in nominal) ids.Add(e.Owner);
                int suffix=0; while(ids.Contains(owner)) owner=new ComponentInstanceId("audit.noise."+(++suffix).ToString(CultureInfo.InvariantCulture));
                foreach(var e in network.Elements)
                {
                    cancellation.ThrowIfCancellationRequested(); double density=0; AcPoint gain; string model;
                    if(e.Kind==ElementKind.Resistor&&e.Primary.Typ>0)
                    {
                        double resistance=e.Primary.Typ;
                        var injected=new List<LabElement>(nominal) {new LabElement(owner,ElementKind.CurrentSource,e.NetA,e.NetB,null,
                            ParameterSpec.Exact("In","A",0,new Provenance(SourceKind.UserDefined,"Unit Norton test source for resistor thermal-noise transfer; original document unchanged")))};
                        gain=Response(injected,network.Graph,frequency,measured,reference,new Dictionary<ComponentInstanceId,AcExcitation>{{owner,new AcExcitation(1,0)}});
                        density=4*Boltzmann*(ambient+273.15)/resistance; model="4kT/R Norton";
                    }
                    else if(e.Kind==ElementKind.VoltageSource&&e.SeriesResistance!=null)
                    {
                        gain=Response(nominal,network.Graph,frequency,measured,reference,new Dictionary<ComponentInstanceId,AcExcitation>{{e.Owner,new AcExcitation(1,0)}});
                        density=4*Boltzmann*(ambient+273.15)*e.SeriesResistance.Typ; model="4kTR series source resistance";
                    }
                    else continue;
                    double contribution=density*gain.Magnitude*gain.Magnitude;
                    if(!double.IsFinite(contribution)||contribution<0) throw new ArgumentException("Nonfinite Johnson-noise output density: "+e.Owner);
                    noise.Add(new CircuitNoiseRow {Primitive=e.Owner,Model=model,OutputPowerDensity=contribution}); psd+=contribution;
                }
                if(!double.IsFinite(psd)) throw new ArgumentException("Total Johnson-noise density exceeds finite support.");
                result.OutputNoiseVoltsPerRootHz=Math.Sqrt(psd);
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { result.NoiseFailure=ex.Message; result.OutputNoiseVoltsPerRootHz=double.NaN; }
            noise.Sort((a,b)=>b.OutputPowerDensity.CompareTo(a.OutputPowerDensity)); result.Noise=noise.AsReadOnly();
            var corners=new List<CircuitCornerRow>();
            if(uncertain.Count>6) result.CornerLimitation="REFUSED full primary endpoint enumeration: more than six uncertain R/C/L primaries (64 corner limit). No silent subset sampling.";
            else if(uncertain.Count==0) result.CornerLimitation="No nonzero primary R/C/L interval declared. This does not mean all physical uncertainty is zero.";
            else for(int mask=0;mask<cornerCount;mask++)
            {
                cancellation.ThrowIfCancellationRequested(); var changed=Clone(values); var parts=new List<LabElement>(primitives); var label=new StringBuilder();
                for(int j=0;j<uncertain.Count;j++)
                {
                    var e=uncertain[j]; var p=e.Primary; bool upper=(mask&(1<<j))!=0; double x=upper?p.Max:p.Min;
                    var corner=ParameterSpec.Exact(p.Name,p.Unit,x,p.Provenance); corner.Validity=p.Validity; if(p.FrequencyValidity!=null) corner.ValidWithinFrequency(p.FrequencyValidity.Min??0,p.FrequencyValidity.Max??double.MaxValue);
                    PartValue old; if(changed.TryGet(e.Owner,out old)) changed.Set(e.Owner,new PartValue(corner,old.Source,old.SeriesResistance,old.Passive));
                    for(int k=0;k<parts.Count;k++) if(parts[k].Owner==e.Owner) parts[k]=new LabElement(e.Owner,e.Kind,e.NetA,e.NetB,corner,e.Source,e.SeriesResistance);
                    if(j>0) label.Append("; "); label.Append(e.Owner).Append(upper?"=max:":"=min:").Append(x.ToString("G8",CultureInfo.InvariantCulture)).Append(' ').Append(p.Unit);
                }
                var row=new CircuitCornerRow {Assignment=label.ToString()};
                try { row.Response=Solve(graph,parts,changed,ambient,frequency,measured,reference,diodes,excitations); }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { row.Failure=ex.Message; }
                corners.Add(row);
            }
            result.Corners=corners.AsReadOnly();
            foreach(var id in values.Ids)
            {
                PartValue v; if(!values.TryGet(id,out v)) continue;
                foreach(var p in v.All()) coverage.Add(id+" / "+p.Name+": "+p.Min.ToString("G8",CultureInfo.InvariantCulture)+" / "+p.Typ.ToString("G8",CultureInfo.InvariantCulture)+" / "+p.Max.ToString("G8",CultureInfo.InvariantCulture)+" "+p.Unit+" · "+p.Provenance);
            }
            coverage.Add("Ablations cover ALL configured nonideal passive owners in the supplied primitive list; rows are coupled, not additive physical errors.");
            coverage.Add("Endpoint samples jointly vary declared primary R/C/L min/max only; no distribution, probability, coefficient/source/diode tolerance or guaranteed interval extrema.");
            coverage.Add("Noise: independent, classical one-sided Johnson PSD of compiled positive resistors and voltage-source series resistances at UNIFORM AMBIENT temperature; no bandwidth integration or sampled stochastic transient.");
            coverage.Add("Diode tangent resistors are not physical Johnson-noise resistors. Diode shot/flicker/charge noise and diode parasitic capacitance/recovery are omitted.");
            coverage.Add("Wire/contact/probe resistors are included in noise when present in the supplied compiled network, but their individual topology ablations are NOT ranked.");
            coverage.Add("No transient self-heating equilibrium is solved for AC/noise; resistor temperatures are not inherited from a running session.");
            coverage.Add("Nonlinear storage is reversible illustrative Q/flux only: hysteresis, measured material fits, nonlinear losses, aging, breakdown and C/L self-heating remain unsupported.");
            coverage.Add("No dynamic PSU AC, modulated-generator phasor, full noise correlation, full uncertainty propagation, distributed RF/EM coupling or manufacturer validation. No omitted:none or overall accuracy claim.");
            result.Coverage=coverage.AsReadOnly(); cancellation.ThrowIfCancellationRequested(); return result;
        }
    }
}
