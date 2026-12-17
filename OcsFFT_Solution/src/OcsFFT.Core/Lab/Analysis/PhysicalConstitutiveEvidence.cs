using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalDomainWitness
    {
        public string Component { get; }
        public string Branch { get; }
        public string Origin { get; }
        public string State { get; }
        public string Unit { get; }
        public double MinimumAllowed { get; }
        public double MaximumAllowed { get; }
        public double MinimumObserved { get; }
        public double MaximumObserved { get; }
        public double MinimumAtSeconds { get; }
        public double MaximumAtSeconds { get; }
        public double MinimumHeadroom { get; }
        public int AcceptedPoints { get; }
        public bool InsideDomain { get; }
        public double NumericalComparisonTolerance { get; }
        public int OutsideAcceptedPoints { get; }
        internal PhysicalDomainWitness(string component,InfrastructureBranch branch,string state,string unit,double low,double high,IReadOnlyList<(double Seconds,double Value)> points)
        {
            if(points==null||points.Count==0||!double.IsFinite(low)||!double.IsFinite(high)||high<low)
                throw new ArgumentException("Explicit retained state domain and actual accepted points required.");
            Component=component;
            Branch=branch.Id;
            Origin=branch.Origin;
            State=state;
            Unit=unit;
            MinimumAllowed=low;
            MaximumAllowed=high;
            var minimum=points.OrderBy(p=>p.Value).First();
            var maximum=points.OrderByDescending(p=>p.Value).First();
            MinimumObserved=minimum.Value;
            MaximumObserved=maximum.Value;
            MinimumAtSeconds=minimum.Seconds;
            MaximumAtSeconds=maximum.Seconds;
            MinimumHeadroom=Math.Min(MinimumObserved-low,high-MaximumObserved);
            AcceptedPoints=points.Count;
            NumericalComparisonTolerance=ComparisonFloor(unit)+1e-12*Math.Max(Math.Abs(low),Math.Abs(high));
            OutsideAcceptedPoints=points.Count(p=>!double.IsFinite(p.Value)||p.Value<low-NumericalComparisonTolerance||p.Value>high+NumericalComparisonTolerance);
            InsideDomain=OutsideAcceptedPoints==0;
        }
        private static double ComparisonFloor(string unit)
        {
            switch(unit)
            {
                case "K": return 1e-7;
                case "C": return 1e-18;
                case "A": return 1e-12;
                case "V": return 1e-9;
                case "V/m": return 1e-6;
                case "J": return 1e-18;
                default: throw new ArgumentException("An explicit dimensional numerical-comparison floor is required for a new witness unit; no unitless universal tolerance.");
            }
        }
    }
    public sealed class PhysicalConstitutiveEvidence
    {
        public IReadOnlyList<PhysicalDomainWitness> Domains { get; }
        public int NonlinearStorageBranches { get; }
        public int HeatedResistorBranches { get; }
        public int JunctionBranches { get; }
        public int BareShockleyBranchesWithoutDeclaredVoltageWindow { get; }
        public int NumericalContinuationIntervals { get; }
        public int ExaminedIntervals { get; }
        public bool Complete { get; }
        public string Fingerprint { get; }
        private PhysicalConstitutiveEvidence(ProjectPhysicalRun run)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted shared-network history required; no trial/initial-only qualification.");
            Complete=run.IsComplete;
            Fingerprint=run.DocumentFingerprint;
            ExaminedIntervals=run.Samples.Count-1;
            var domains=new List<PhysicalDomainWitness>();
            int storage=0,thermal=0,junction=0,bareShockley=0,continued=0;
            foreach(var component in run.Run.Document.Components.Where(c=>c.Infrastructure!=null))
                foreach(var branch in component.Infrastructure.Branches)
                {
                    IReadOnlyList<(double Seconds,double Value)> Points(string key,bool includeInitial,double initial)
                    {
                        var rows=new List<(double Seconds,double Value)>();
                        if(includeInitial) rows.Add((run.Samples[0].Seconds,initial));
                        for(int index=1;index<run.Samples.Count;index++)
                        {
                            var sample=run.Run.Samples[index];
                            if(!sample.Observations.TryGetValue(component.Id+"."+branch.Id+"."+key,out var observation))
                                throw new ArgumentException("Missing actual constitutive witness: "+component.Id+"/"+branch.Id+"/"+key);
                            rows.Add((sample.Seconds,observation.Value));
                        }
                        return rows.AsReadOnly();
                    }
                    double InitialVoltage(string id)
                    {
                        var node=component.Infrastructure.Nodes.Single(n=>n.Id==id);
                        return node.Pin==null?node.Initial:run.Run.Samples[0].NodeVolts[component.Node(node.Pin)];
                    }
                    if(branch.StorageLaw!=null)
                    {
                        storage++;
                        bool capacitor=branch.Kind==InfrastructureBranchKind.Capacitance;
                        double initial=capacitor?InitialVoltage(branch.Positive)-InitialVoltage(branch.Negative):0;
                        double bound=branch.StorageLaw.MaximumState.Selected;
                        domains.Add(new PhysicalDomainWitness(component.Id,branch,capacitor?"dielectric-bias-voltage":"magnetization-current",capacitor?"V":"A",-bound,bound,Points(capacitor?"voltage":"current",true,initial)));
                    }
                    if(branch.ThermalLaw!=null)
                    {
                        thermal++;
                        var law=branch.ThermalLaw;
                        domains.Add(new PhysicalDomainWitness(component.Id,branch,"primary-resistor-temperature","K",law.InitialKelvin,law.CeilingKelvin,Points("temperature",true,law.InitialKelvin)));
                    }
                    if(branch.JunctionLaw!=null)
                    {
                        junction++;
                        var law=branch.JunctionLaw;
                        if(law.Model.Extension!=null)
                            domains.Add(new PhysicalDomainWitness(component.Id,branch,"junction-terminal-voltage","V",law.Model.Extension.MinimumVoltage.Typ,law.Model.Extension.MaximumVoltage.Typ,Points("voltage",false,0)));
                        else
                            // Bare Shockley has no declared avalanche/terminal
                            // validity interval. Do not invent a -5*nVt cutoff:
                            // reverse leakage remains mathematically defined and
                            // no manufacturer reverse rating is being asserted.
                            bareShockley++;
                        if(law.Dynamics?.Depletion!=null)
                            domains.Add(new PhysicalDomainWitness(component.Id,branch,"reverse-depletion-voltage","V",law.Dynamics.Depletion.MinimumVoltage.Typ,0,Points("voltage",true,InitialVoltage(branch.Positive)-InitialVoltage(branch.Negative))));
                        if(law.DiffusionLaw!=null)
                            domains.Add(new PhysicalDomainWitness(component.Id,branch,"true-exponential-diffusion-voltage","V",law.Dynamics.Diffusion.MinimumVoltage.Typ,law.DiffusionLaw.AcceptedForwardCeiling,Points("voltage",true,InitialVoltage(branch.Positive)-InitialVoltage(branch.Negative))));
                        if(law.PinLaw!=null)
                        {
                            domains.Add(new PhysicalDomainWitness(component.Id,branch,"independent-PIN-population","C",0,law.Dynamics.Pin.MaximumCharge.Typ,Points("carrier-charge",true,0)));
                            domains.Add(new PhysicalDomainWitness(component.Id,branch,"lumped-PIN-intrinsic-field","V/m",-law.Dynamics.Pin.MaximumField.Typ,law.Dynamics.Pin.MaximumField.Typ,Points("intrinsic-field",false,0)));
                        }
                        continued+=Points("numerical-continuation",false,0).Count(p=>p.Value!=0);
                    }
                }
            Domains=domains.AsReadOnly();
            NonlinearStorageBranches=storage;
            HeatedResistorBranches=thermal;
            JunctionBranches=junction;
            BareShockleyBranchesWithoutDeclaredVoltageWindow=bareShockley;
            NumericalContinuationIntervals=continued;
        }
        public static PhysicalConstitutiveEvidence Analyze(ProjectPhysicalRun run)
        {
            return new PhysicalConstitutiveEvidence(run);
        }
        public string Describe()
        {
            var text=new StringBuilder(Complete?"COMPLETE finite constitutive-domain witness\n":"ACCEPTED PREFIX ONLY; remaining trajectory not witnessed\n");
            text.Append("Actual accepted intervals: ").Append(ExaminedIntervals).AppendLine();
            text.Append("Independent charge/flux laws: ").Append(NonlinearStorageBranches).Append(" | heated primary resistors: ").Append(HeatedResistorBranches).Append(" | conduction junctions: ").Append(JunctionBranches).AppendLine();
            text.Append("Bare Shockley junctions without an explicit terminal-voltage window: ").Append(BareShockleyBranchesWithoutDeclaredVoltageWindow).AppendLine(" (no avalanche-breakdown or manufacturer reverse rating inferred)");
            text.Append("Junction branch-intervals in mathematical continuation: ").Append(NumericalContinuationIntervals).AppendLine();
            foreach(var domain in Domains)
            {
                text.Append(domain.InsideDomain?"INSIDE ":"OUTSIDE ").Append(domain.Component).Append('/').Append(domain.Branch).Append(" → ").AppendLine(domain.Origin);
                text.Append("  ").Append(domain.State).Append(" | allowed ").Append(N(domain.MinimumAllowed)).Append("..").Append(N(domain.MaximumAllowed)).Append(' ').AppendLine(domain.Unit);
                text.Append("  observed min ").Append(N(domain.MinimumObserved)).Append(" at ").Append(N(domain.MinimumAtSeconds)).Append(" s; max ").Append(N(domain.MaximumObserved)).Append(" at ").Append(N(domain.MaximumAtSeconds)).AppendLine(" s");
                text.Append("  dimensional numerical comparison tolerance ").Append(N(domain.NumericalComparisonTolerance)).Append(' ').Append(domain.Unit).Append(" | outside accepted points ").Append(domain.OutsideAcceptedPoints).AppendLine();
                text.Append("  closest represented boundary margin ").Append(N(domain.MinimumHeadroom)).Append(' ').Append(domain.Unit).Append(" | ").Append(domain.AcceptedPoints).AppendLine(" points");
            }
            text.AppendLine("Domain membership is only an accepted-sample witness for the retained mathematical laws. It is not a proof of intersample extrema, asynchronous crossing localization, accuracy/convergence, manufacturer absolute maximum, safe operating area, thermal lifetime or complete family qualification. The engine's numeric voltage bound is not a physical junction forward rating.");
            text.AppendLine("For each nonlinear capacitor/inductor, inspect its retained Q/flux energy identity and timestep refinement separately. For each heated resistor, inspect primary thermal work and ambient exchange separately; leads/ESR do not silently share that thermal mass.");
            text.Append("MAIN SHA-256: ").AppendLine(Fingerprint);
            return text.ToString();
        }
        public void WriteCsv(TextWriter writer)
        {
            if(writer==null) throw new ArgumentNullException(nameof(writer));
            writer.WriteLine(Complete?"# COMPLETE finite history":"# ACCEPTED PREFIX ONLY");
            writer.WriteLine("# "+Fingerprint);
            writer.WriteLine("component,branch,origin,state,unit,minimum_allowed,maximum_allowed,minimum_observed,minimum_time_s,maximum_observed,maximum_time_s,smallest_margin,accepted_points,inside_retained_domain,numerical_comparison_tolerance,outside_accepted_points");
            foreach(var d in Domains)
                writer.WriteLine(string.Join(",",Q(d.Component),Q(d.Branch),Q(d.Origin),Q(d.State),Q(d.Unit),N(d.MinimumAllowed),N(d.MaximumAllowed),N(d.MinimumObserved),N(d.MinimumAtSeconds),N(d.MaximumObserved),N(d.MaximumAtSeconds),N(d.MinimumHeadroom),d.AcceptedPoints.ToString(CultureInfo.InvariantCulture),d.InsideDomain.ToString(CultureInfo.InvariantCulture),N(d.NumericalComparisonTolerance),d.OutsideAcceptedPoints.ToString(CultureInfo.InvariantCulture)));
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
