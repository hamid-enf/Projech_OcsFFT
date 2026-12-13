using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PinCarrierHistoryRow
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double Voltage { get; }
        public double ChargeCoulombs { get; }
        public double TransportAmps { get; }
        public double TerminalAmps { get; }
        public double RecombinationAmps { get; }
        public double DiscreteChargeRateAmps { get; }
        public double ChargeContinuityResidualCoulombs { get; }
        public double ReverseTerminalCoulombs { get; }
        public double ExtractedCarrierCoulombs { get; }
        public double RecombinedCarrierCoulombs { get; }
        public double ElectricalDissipationJoules { get; }
        public double CarrierEnergyChangeJoules { get; }
        public double TerminalWorkJoules { get; }
        public double BeConvexStorageDefectJoules { get; }
        public double WorkIdentityResidualJoules { get; }
        internal PinCarrierHistoryRow(PinCarrierBinding binding,double start,double end,double previousVoltage,double previousCharge,double voltage,double charge)
        {
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<0||end<=start) throw new ArgumentException("PIN history interval must have increasing original times.");
            var before=binding.Law.Accepted(previousVoltage,previousCharge);
            var after=binding.Law.Accepted(voltage,charge);
            double dt=end-start,dq=charge-previousCharge;
            StartSeconds=start; EndSeconds=end; Voltage=voltage; ChargeCoulombs=charge;
            TransportAmps=after.TransportAmps; TerminalAmps=after.TerminalAmps; RecombinationAmps=after.RecombinationAmps;
            DiscreteChargeRateAmps=dq/dt;
            ChargeContinuityResidualCoulombs=dq-after.ChargeRate*dt;
            ReverseTerminalCoulombs=Math.Max(0,-TerminalAmps)*dt;
            ExtractedCarrierCoulombs=Math.Max(0,-TransportAmps)*dt;
            RecombinedCarrierCoulombs=RecombinationAmps*dt;
            ElectricalDissipationJoules=after.DissipationWatts*dt;
            CarrierEnergyChangeJoules=after.ElectricalStorageJoules-before.ElectricalStorageJoules;
            TerminalWorkJoules=voltage*TerminalAmps*dt;
            BeConvexStorageDefectJoules=after.JunctionPotential*dq-CarrierEnergyChangeJoules;
            WorkIdentityResidualJoules=TerminalWorkJoules-ElectricalDissipationJoules-CarrierEnergyChangeJoules-BeConvexStorageDefectJoules;
            foreach(double value in new[]{DiscreteChargeRateAmps,ChargeContinuityResidualCoulombs,ReverseTerminalCoulombs,ExtractedCarrierCoulombs,
                RecombinedCarrierCoulombs,ElectricalDissipationJoules,CarrierEnergyChangeJoules,TerminalWorkJoules,BeConvexStorageDefectJoules,WorkIdentityResidualJoules})
                if(!double.IsFinite(value)) throw new ArgumentException("PIN original-step history arithmetic overflow.");
        }
    }
    public sealed class PinCarrierHistory
    {
        public PinCarrierReadback Endpoint { get; }
        public IReadOnlyList<PinCarrierHistoryRow> Intervals { get; }
        public double ReverseTerminalCoulombs { get; }
        public double ExtractedCarrierCoulombs { get; }
        public double RecombinedCarrierCoulombs { get; }
        public double ElectricalDissipationJoules { get; }
        public double MaximumChargeResidualCoulombs { get; }
        public double TotalWorkIdentityResidualJoules { get; }
        public double InitialCarrierCoulombs { get; }
        public double FinalCarrierCoulombs => Endpoint.ChargeCoulombs;
        public string Interpretation { get; }="Original retained consecutive accepted BE steps only. Independent carrier charge is read from the compiled numerical state, never inferred from terminal V or interpolation. Extraction, recombination and ohmic leakage are different contributions. Numerical BE convex storage defect is not physical heat. The retained window may omit earlier injection and later settling; no complete datasheet recovery interval, trr/Qrr qualification or measured carrier profile is implied.";
        private PinCarrierHistory(ComponentInstanceId owner,PartValue value,TransientResult run)
        {
            if(value?.Junction?.Pin==null||run?.Time==null||run.Time.Length<2||run.Method!=IntegrationMethod.BackwardEuler||!run.RetainsEveryAcceptedStep
                ||run.FirstRetainedStepIndex<0||run.LastRetainedStepIndex-run.FirstRetainedStepIndex+1!=run.Time.Length)
                throw new ArgumentException("PIN carrier history needs an explicit model and consecutive original accepted BE timestamps.");
            if(!run.PinCarrierByComponent.TryGetValue(owner,out var endpoint)||!value.Junction.Pin.SameCoefficients(endpoint.Binding.Law.Model)
                ||value.Source.Typ!=endpoint.Binding.Law.ElectricalModel.Emission.Typ)
                throw new ArgumentException("Selected PIN coefficients differ from the compiled accepted carrier law.");
            double[] state=run.Voltage(endpoint.Binding.Primitive),voltage=run.Voltage(owner);
            if(state.Length!=run.Time.Length||voltage.Length!=state.Length||endpoint.PhysicalSeconds!=run.Time[run.Time.Length-1])
                throw new ArgumentException("PIN independent state/physical voltage history is missing, stale or not aligned.");
            double scale=endpoint.Binding.Law.Model.ChargeScale.Typ;
            if(state[state.Length-1]*scale!=endpoint.ChargeCoulombs||voltage[voltage.Length-1]!=endpoint.Voltage)
                throw new ArgumentException("PIN original-step history does not end at its accepted readback.");
            TransientBranchState branch=null;
            foreach(var accepted in run.BranchStates) if(accepted.Owner==owner)
            { if(branch!=null) throw new ArgumentException("Duplicate physical PIN endpoint branch."); branch=accepted; }
            if(branch==null||branch.PhysicalSeconds!=endpoint.PhysicalSeconds||branch.CurrentAtoBAmps!=endpoint.TerminalAmps
                ||branch.StoredEnergyJoules!=endpoint.ElectricalCarrierEnergyJoules||!branch.IsStorage||!branch.IsDiode)
                throw new ArgumentException("PIN accepted terminal branch differs from the independent carrier readback.");
            var rows=new List<PinCarrierHistoryRow>(state.Length-1);
            double reverse=0,extracted=0,recombined=0,dissipated=0,maxResidual=0,workResidual=0;
            for(int i=1;i<state.Length;i++)
            {
                var row=new PinCarrierHistoryRow(endpoint.Binding,run.Time[i-1],run.Time[i],voltage[i-1],state[i-1]*scale,voltage[i],state[i]*scale);
                rows.Add(row); reverse+=row.ReverseTerminalCoulombs; extracted+=row.ExtractedCarrierCoulombs; recombined+=row.RecombinedCarrierCoulombs;
                dissipated+=row.ElectricalDissipationJoules; maxResidual=Math.Max(maxResidual,Math.Abs(row.ChargeContinuityResidualCoulombs));
                workResidual+=row.WorkIdentityResidualJoules;
            }
            foreach(double x in new[]{reverse,extracted,recombined,dissipated,maxResidual,workResidual})
                if(!double.IsFinite(x)) throw new ArgumentException("PIN history aggregate overflow.");
            Endpoint=endpoint; InitialCarrierCoulombs=state[0]*scale;
            ReverseTerminalCoulombs=reverse; ExtractedCarrierCoulombs=extracted; RecombinedCarrierCoulombs=recombined;
            ElectricalDissipationJoules=dissipated; MaximumChargeResidualCoulombs=maxResidual; TotalWorkIdentityResidualJoules=workResidual;
            Intervals=new ReadOnlyCollection<PinCarrierHistoryRow>(rows);
        }
        public static PinCarrierHistory Create(ComponentInstanceId owner,PartValue value,TransientResult run)
        {
            return new PinCarrierHistory(owner,value,run);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation); text.AppendLine().AppendLine(Endpoint.Describe());
            text.Append("Retained original intervals: ").Append(Intervals.Count).Append("; initial Q ").Append(N(InitialCarrierCoulombs)).Append(" C; final Q ").Append(N(FinalCarrierCoulombs)).AppendLine(" C");
            text.Append("Reverse terminal charge ").Append(N(ReverseTerminalCoulombs)).Append(" C; carrier extraction ").Append(N(ExtractedCarrierCoulombs)).Append(" C; recombination ").Append(N(RecombinedCarrierCoulombs)).AppendLine(" C");
            text.Append("Electrical dissipation quadrature ").Append(N(ElectricalDissipationJoules)).AppendLine(" J; not a solved temperature or damage rating");
            text.Append("Maximum original-step charge residual ").Append(N(MaximumChargeResidualCoulombs)).Append(" C; summed work identity residual ").Append(N(TotalWorkIdentityResidualJoules)).AppendLine(" J");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("start_s,end_s,terminal_V,independent_Q_C,transport_A,total_A,recombination_A,discrete_dQdt_A,charge_residual_C,reverse_terminal_C,extracted_carrier_C,recombined_C,dissipated_J,carrier_delta_J,terminal_work_J,BE_convex_defect_J,work_identity_J\n");
            foreach(var p in Intervals)
                csv.Append(N(p.StartSeconds)).Append(',').Append(N(p.EndSeconds)).Append(',').Append(N(p.Voltage)).Append(',').Append(N(p.ChargeCoulombs)).Append(',')
                    .Append(N(p.TransportAmps)).Append(',').Append(N(p.TerminalAmps)).Append(',').Append(N(p.RecombinationAmps)).Append(',').Append(N(p.DiscreteChargeRateAmps)).Append(',')
                    .Append(N(p.ChargeContinuityResidualCoulombs)).Append(',').Append(N(p.ReverseTerminalCoulombs)).Append(',').Append(N(p.ExtractedCarrierCoulombs)).Append(',')
                    .Append(N(p.RecombinedCarrierCoulombs)).Append(',').Append(N(p.ElectricalDissipationJoules)).Append(',').Append(N(p.CarrierEnergyChangeJoules)).Append(',')
                    .Append(N(p.TerminalWorkJoules)).Append(',').Append(N(p.BeConvexStorageDefectJoules)).Append(',').AppendLine(N(p.WorkIdentityResidualJoules));
            return csv.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
