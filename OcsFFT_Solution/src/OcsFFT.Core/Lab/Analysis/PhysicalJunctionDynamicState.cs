using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalJunctionDynamicState
    {
        public string Component { get; }
        public string Branch { get; }
        public string Origin { get; }
        public string Law { get; }
        public double Seconds { get; }
        public double Voltage { get; }
        public double TotalAmps { get; }
        public double ConductionAmps { get; }
        public double ChargeAmps { get; }
        public double StoredJoules { get; }
        public double PreviousStoredJoules { get; }
        public double MethodDefectJoules { get; }
        public double DissipationWatts { get; }
        public double OpticalExportWatts { get; }
        public double TransmittedOpticalWatts { get; }
        public double TerminalWork { get; }
        public double WorkResidual { get; }
        public double? Charge { get; }
        public double? ChargeFraction { get; }
        public double? FieldVoltsPerMetre { get; }
        public double? DifferentialFarads { get; }
        public double? ChargeRate { get; }
        public double? TransportAmps { get; }
        public double? RecombinationAmps { get; }
        public double? StateResidual { get; }
        public bool NumericalContinuation { get; }
        public double VoltageHeadroom { get; }
        public IReadOnlyDictionary<string,double> Observations { get; }
        public PhysicalJunctionDynamicState(AssemblyComponent component,InfrastructureBranch branch,PhysicalAssemblySnapshot before,PhysicalAssemblySnapshot after)
        {
            var law=branch?.JunctionLaw??throw new ArgumentException("Independent retained junction branch required.");
            if(component?.Infrastructure==null||!component.Infrastructure.Branches.Contains(branch)||before==null||after==null||after.Seconds<=before.Seconds||!after.HasIntervalReceipt)
                throw new ArgumentException("Matching actual construction and positive accepted interval required.");
            Component=component.Id;
            Branch=branch.Id;
            Origin=branch.Origin;
            Seconds=after.Seconds;
            Law=law.Dynamics?.Kind.ToString()??(law.Optics!=null?"Stationary spectral collection":"Independent conduction");
            string prefix=component.Id+"."+branch.Id+".";
            double Read(string key)
            {
                if(!after.Observations.TryGetValue(prefix+key,out var observation)||!double.IsFinite(observation.Value))
                    throw new ArgumentException("Missing actual accepted junction quantity: "+prefix+key);
                return observation.Value;
            }
            Voltage=Read("voltage");
            TotalAmps=Read("current");
            ConductionAmps=Read("conduction-current");
            ChargeAmps=Read("charge-current");
            StoredJoules=Read("stored");
            PreviousStoredJoules=law.Dynamics==null?0:Read("storage-before");
            MethodDefectJoules=Read("method-defect");
            DissipationWatts=Read("joule");
            OpticalExportWatts=Read("optical-source-work-rate");
            TransmittedOpticalWatts=law.Optics==null?0:Read("incident-transmitted-power");
            TerminalWork=Read("terminal-power")*(after.Seconds-before.Seconds);
            WorkResidual=TerminalWork+(OpticalExportWatts-DissipationWatts)*(after.Seconds-before.Seconds)-(StoredJoules-PreviousStoredJoules)-MethodDefectJoules;
            NumericalContinuation=Read("numerical-continuation")!=0;
            double minimum=law.Model.Extension?.MinimumVoltage.Typ??-5*law.Model.Nvt;
            double maximum=law.Model.Extension?.MaximumVoltage.Typ??1000;
            if(law.DiffusionLaw!=null) maximum=Math.Min(maximum,law.DiffusionLaw.AcceptedForwardCeiling);
            VoltageHeadroom=Math.Min(Voltage-minimum,maximum-Voltage);
            if(law.PinLaw!=null)
            {
                Charge=Read("carrier-charge");
                ChargeFraction=Charge.Value/law.Dynamics.Pin.MaximumCharge.Typ;
                FieldVoltsPerMetre=Read("intrinsic-field");
                ChargeRate=Read("carrier-rate");
                TransportAmps=Read("transport-current");
                RecombinationAmps=Read("recombination-current");
                StateResidual=Read("carrier-state-residual");
            }
            else if(law.Dynamics!=null)
            {
                Charge=Read("charge");
                DifferentialFarads=Read("differential-capacitance");
                if(law.DiffusionLaw!=null) ChargeFraction=null;
            }
            if(!double.IsFinite(WorkResidual)||!double.IsFinite(VoltageHeadroom)) throw new ArgumentException("Nonfinite junction receipt reconstruction refused.");
            var observations=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var observation in after.Observations.Where(p=>p.Key.StartsWith(prefix,StringComparison.Ordinal)))
                observations.Add(observation.Key.Substring(prefix.Length),observation.Value.Value);
            Observations=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(observations);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.Append(Component).Append('/').Append(Branch).Append(" → ").AppendLine(Origin);
            text.Append(Law).Append(" | accepted t=").Append(N(Seconds)).AppendLine(" s");
            text.Append("Terminal voltage: ").Append(N(Voltage)).AppendLine(" V");
            text.Append("Actual total terminal current: ").Append(N(TotalAmps)).AppendLine(" A");
            text.Append("Conduction branch current: ").Append(N(ConductionAmps)).AppendLine(" A");
            text.Append("Charge-difference current: ").Append(N(ChargeAmps)).AppendLine(" A");
            text.Append("Stored electrical energy: ").Append(N(StoredJoules)).AppendLine(" J");
            text.Append("Previous electrical energy: ").Append(N(PreviousStoredJoules)).AppendLine(" J");
            text.Append("BE constitutive work defect: ").Append(N(MethodDefectJoules)).AppendLine(" J");
            text.Append("Electrical dissipation: ").Append(N(DissipationWatts)).AppendLine(" W");
            text.Append("Prescribed optical electrical export: ").Append(N(OpticalExportWatts)).AppendLine(" W");
            text.Append("Transmitted prescribed optical power: ").Append(N(TransmittedOpticalWatts)).AppendLine(" W");
            text.Append("Independent interval work residual: ").Append(N(WorkResidual)).AppendLine(" J");
            text.Append("Voltage-domain headroom: ").Append(N(VoltageHeadroom)).AppendLine(" V (plain Shockley upper bound is only the numerical envelope)");
            if(Charge.HasValue) text.Append("Charge: ").Append(N(Charge.Value)).AppendLine(" C; signed Q(V) and absolute PIN population are different definitions");
            if(ChargeFraction.HasValue) text.Append("Independent population / declared maximum: ").Append(N(ChargeFraction.Value)).AppendLine();
            if(FieldVoltsPerMetre.HasValue) text.Append("Lumped intrinsic field: ").Append(N(FieldVoltsPerMetre.Value)).AppendLine(" V/m; not a spatial field solution");
            if(DifferentialFarads.HasValue) text.Append("Actual differential capacitance: ").Append(N(DifferentialFarads.Value)).AppendLine(" F");
            if(ChargeRate.HasValue) text.Append("Population rate: ").Append(N(ChargeRate.Value)).AppendLine(" A");
            if(TransportAmps.HasValue) text.Append("Transport injection/extraction: ").Append(N(TransportAmps.Value)).AppendLine(" A");
            if(RecombinationAmps.HasValue) text.Append("Recombination: ").Append(N(RecombinationAmps.Value)).AppendLine(" A");
            if(StateResidual.HasValue) text.Append("Population equation residual: ").Append(N(StateResidual.Value)).AppendLine(" A");
            text.Append("Numerical conduction continuation: ").Append(NumericalContinuation).AppendLine();
            text.AppendLine("No storage, dissipation or current here is a luminous flux, calibrated temperature, manufacturer rating or automatic recovery-time measurement.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public sealed class PhysicalJunctionDynamicHistory
    {
        public string Component { get; }
        public string Branch { get; }
        public bool Complete { get; }
        public IReadOnlyList<PhysicalJunctionDynamicState> Points { get; }
        public double TerminalWork { get; }
        public double DissipatedWork { get; }
        public double OpticalSourceWork { get; }
        public double StorageChange { get; }
        public double NumericalWorkDefect { get; }
        public double Closure { get; }
        public double WorstIntervalClosure { get; }
        public PhysicalJunctionDynamicHistory(PhysicalAssemblyRun run,string componentId,string branchId)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("At least one actual accepted interval required.");
            var component=run.Document.Components.Single(c=>c.Id==componentId);
            var branch=component.Infrastructure?.Branches.SingleOrDefault(b=>b.Id==branchId&&b.JunctionLaw!=null)??throw new ArgumentException("Actual retained junction identity required.");
            var points=new List<PhysicalJunctionDynamicState>();
            double terminal=0,dissipation=0,optical=0,defect=0,worst=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=new PhysicalJunctionDynamicState(component,branch,run.Samples[index-1],run.Samples[index]);
                double step=run.Samples[index].Seconds-run.Samples[index-1].Seconds;
                terminal+=point.TerminalWork;
                dissipation+=point.DissipationWatts*step;
                optical+=point.OpticalExportWatts*step;
                defect+=point.MethodDefectJoules;
                worst=Math.Max(worst,Math.Abs(point.WorkResidual));
                points.Add(point);
            }
            Component=componentId;
            Branch=branchId;
            Complete=run.IsComplete;
            Points=points.AsReadOnly();
            TerminalWork=terminal;
            DissipatedWork=dissipation;
            OpticalSourceWork=optical;
            StorageChange=points.Last().StoredJoules-points[0].PreviousStoredJoules;
            NumericalWorkDefect=defect;
            Closure=terminal+optical-dissipation-StorageChange-defect;
            WorstIntervalClosure=worst;
        }
        public string Describe()
        {
            var text=new StringBuilder(Complete?"COMPLETE finite accepted junction history\n":"ACCEPTED PREFIX ONLY — not the requested full trajectory\n");
            text.Append(Component).Append('/').Append(Branch).Append(" | ").Append(Points.Count).AppendLine(" actual intervals");
            text.Append("Terminal work: ").Append(N(TerminalWork)).AppendLine(" J");
            text.Append("Optical source work: ").Append(N(OpticalSourceWork)).AppendLine(" J");
            text.Append("Electrical dissipation: ").Append(N(DissipatedWork)).AppendLine(" J");
            text.Append("Stored-energy change: ").Append(N(StorageChange)).AppendLine(" J");
            text.Append("Numerical method work defect: ").Append(N(NumericalWorkDefect)).AppendLine(" J");
            text.Append("Whole-history closure: ").Append(N(Closure)).AppendLine(" J");
            text.Append("Worst independent interval closure: ").Append(N(WorstIntervalClosure)).AppendLine(" J");
            text.Append("Most negative charge current: ").Append(N(Points.Min(p=>p.ChargeAmps))).AppendLine(" A; not automatically a recovery-current peak certificate");
            text.Append("Minimum actual voltage-domain headroom: ").Append(N(Points.Min(p=>p.VoltageHeadroom))).AppendLine(" V");
            text.Append("Intervals touching numerical conduction continuation: ").Append(Points.Count(p=>p.NumericalContinuation)).AppendLine();
            text.AppendLine("Endpoint/interval-held reconstruction uses the actual accepted clock. Continuous-time peak, localized transition timing and manufacturer recovery qualification are not implied.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder(Complete?"# COMPLETE finite accepted junction trajectory\n":"# ACCEPTED PREFIX ONLY\n");
            text.AppendLine("component,branch,time_s,voltage_V,total_A,conduction_A,charge_current_A,charge_C,population_fraction,field_V_per_m,differential_F,charge_rate_A,transport_A,recombination_A,state_residual_A,stored_J,previous_stored_J,BE_defect_J,dissipation_W,optical_export_W,transmitted_optical_W,terminal_work_J,closure_J,voltage_headroom_V,continuation");
            foreach(var p in Points)
            {
                text.Append(Q(Component)).Append(',').Append(Q(Branch)).Append(',').Append(N(p.Seconds)).Append(',').Append(N(p.Voltage)).Append(',').Append(N(p.TotalAmps)).Append(',').Append(N(p.ConductionAmps)).Append(',').Append(N(p.ChargeAmps)).Append(',');
                foreach(var value in new[] {p.Charge,p.ChargeFraction,p.FieldVoltsPerMetre,p.DifferentialFarads,p.ChargeRate,p.TransportAmps,p.RecombinationAmps,p.StateResidual})
                    text.Append(value.HasValue?N(value.Value):"").Append(',');
                text.Append(N(p.StoredJoules)).Append(',').Append(N(p.PreviousStoredJoules)).Append(',').Append(N(p.MethodDefectJoules)).Append(',').Append(N(p.DissipationWatts)).Append(',').Append(N(p.OpticalExportWatts)).Append(',').Append(N(p.TransmittedOpticalWatts)).Append(',').Append(N(p.TerminalWork)).Append(',').Append(N(p.WorkResidual)).Append(',').Append(N(p.VoltageHeadroom)).Append(',').Append(p.NumericalContinuation).AppendLine();
            }
            return text.ToString();
        }
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
