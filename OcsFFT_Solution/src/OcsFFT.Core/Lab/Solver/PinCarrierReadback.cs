using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class PinCarrierReadback
    {
        public ComponentInstanceId Owner { get; }
        public PinCarrierBinding Binding { get; }
        public double PhysicalSeconds { get; }
        public double Voltage { get; }
        public double ChargeCoulombs { get; }
        public double NormalizedPopulation { get; }
        public double TransportAmps { get; }
        public double LeakageAmps { get; }
        public double TerminalAmps => TransportAmps+LeakageAmps;
        public double RecombinationAmps { get; }
        public double ConstitutiveChargeRateAmps { get; }
        public double JunctionPotentialVolts { get; }
        public double IntrinsicConductanceSiemens { get; }
        public double EffectiveIntrinsicConductanceSiemens { get; }
        public double IntrinsicResistanceOhms => 1/IntrinsicConductanceSiemens;
        public double ElectricalCarrierEnergyJoules { get; }
        public double ElectricalDissipationWatts { get; }
        public double IntrinsicFieldVoltsPerMetre { get; }
        public double ContactDissipationWatts { get; }
        public double BulkDissipationWatts { get; }
        public double RecombinationDissipationWatts { get; }
        public double LeakageDissipationWatts { get; }
        public double TerminalPowerWatts => Voltage*TerminalAmps;
        public double ConstitutiveStoragePowerWatts => JunctionPotentialVolts*ConstitutiveChargeRateAmps;
        public double ContinuousPowerIdentityResidualWatts => TerminalPowerWatts-ElectricalDissipationWatts-ConstitutiveStoragePowerWatts;
        public PinCarrierReadback(PinCarrierBinding binding,double time,double voltage,double charge)
        {
            if(binding==null||!double.IsFinite(time)||time<0) throw new ArgumentException("Accepted PIN readback needs a compiled binding and finite physical time.");
            var evaluation=binding.Law.Accepted(voltage,charge);
            Owner=binding.Owner; Binding=binding; PhysicalSeconds=time; Voltage=voltage; ChargeCoulombs=charge;
            NormalizedPopulation=charge/binding.Law.Model.ChargeScale.Typ;
            TransportAmps=evaluation.TransportAmps; LeakageAmps=evaluation.LeakageAmps; RecombinationAmps=evaluation.RecombinationAmps;
            ConstitutiveChargeRateAmps=evaluation.ChargeRate; JunctionPotentialVolts=evaluation.JunctionPotential;
            EffectiveIntrinsicConductanceSiemens=evaluation.EffectiveIntrinsicConductance;
            IntrinsicConductanceSiemens=evaluation.BulkConductance; ElectricalCarrierEnergyJoules=evaluation.ElectricalStorageJoules;
            ElectricalDissipationWatts=evaluation.DissipationWatts;
            IntrinsicFieldVoltsPerMetre=evaluation.IntrinsicFieldVoltsPerMetre;
            ContactDissipationWatts=evaluation.ContactDissipationWatts; BulkDissipationWatts=evaluation.BulkDissipationWatts;
            RecombinationDissipationWatts=evaluation.RecombinationDissipationWatts; LeakageDissipationWatts=evaluation.LeakageDissipationWatts;
            foreach(double x in new[]{NormalizedPopulation,IntrinsicResistanceOhms,TerminalPowerWatts,ConstitutiveStoragePowerWatts,ContinuousPowerIdentityResidualWatts})
                if(!double.IsFinite(x)) throw new ArgumentException("Nonfinite PIN accepted electrical readback.");
        }
        public string Describe()
        {
            var text=new StringBuilder(Owner+" · accepted independent PIN carrier state at "+N(PhysicalSeconds)+" s\n");
            text.Append("Terminal V=").Append(N(Voltage)).Append(" V; Q=").Append(N(ChargeCoulombs)).Append(" C; Q/Qscale=").AppendLine(N(NormalizedPopulation));
            text.Append("Transport=").Append(N(TransportAmps)).Append(" A; leakage=").Append(N(LeakageAmps)).Append(" A; terminal total=").Append(N(TerminalAmps)).AppendLine(" A");
            text.Append("Recombination=").Append(N(RecombinationAmps)).Append(" A; constitutive dQ/dt=").Append(N(ConstitutiveChargeRateAmps)).AppendLine(" A");
            text.Append("Carrier junction potential=").Append(N(JunctionPotentialVolts)).Append(" V; intrinsic G(Q)=").Append(N(IntrinsicConductanceSiemens)).AppendLine(" S");
            text.Append("Intrinsic conductance after reverse extraction cutoff=").Append(N(EffectiveIntrinsicConductanceSiemens)).AppendLine(" S; contact resistance remains separate");
            text.Append("Intrinsic R(Q)=").Append(N(IntrinsicResistanceOhms)).Append(" ohm; explicit contact R=").Append(N(Binding.Law.Model.ContactResistance.Typ)).AppendLine(" ohm");
            text.Append("Electrical carrier energy=").Append(N(ElectricalCarrierEnergyJoules)).Append(" J; electrical dissipation=").Append(N(ElectricalDissipationWatts)).AppendLine(" W");
            text.Append("Intrinsic low-field estimate=").Append(N(IntrinsicFieldVoltsPerMetre)).Append(" V/m; explicit ceiling=").Append(N(Binding.Law.Model.MaximumField.Typ)).AppendLine(" V/m");
            text.Append("Dissipation components: contact=").Append(N(ContactDissipationWatts)).Append(" W; intrinsic bulk=").Append(N(BulkDissipationWatts)).AppendLine(" W");
            text.Append("Recombination=").Append(N(RecombinationDissipationWatts)).Append(" W; leakage=").Append(N(LeakageDissipationWatts)).AppendLine(" W");
            text.Append("Continuous constitutive power identity residual=").Append(N(ContinuousPowerIdentityResidualWatts)).AppendLine(" W (not the BE discrete work residual)");
            text.Append("Adaptive absolute carrier-charge tolerance=").Append(N(PinCarrierSamplingPolicy.CarrierAbsoluteChargeTolerance(Binding.Law.Model))).AppendLine(" C; independent of Qscale normalization");
            text.AppendLine("The internal numerical state voltage is Q/Qscale, not a physical electrode voltage; its capacitor energy and current are excluded from electrical branch balances. Carrier energy belongs to this physical diode branch. This is a uniform-population low-field model, not a resolved density/field profile, temperature solve or calibrated reverse-recovery result.");
            return text.ToString();
        }
        public string ToCsv()
        {
            return "owner,accepted_s,terminal_V,carrier_C,transport_A,leakage_A,total_A,recombination_A,constitutive_dQdt_A,carrier_potential_V,intrinsic_G_S,carrier_energy_J,dissipation_W,power_identity_W\n"
                +Owner.Value+","+N(PhysicalSeconds)+","+N(Voltage)+","+N(ChargeCoulombs)+","+N(TransportAmps)+","+N(LeakageAmps)+","+N(TerminalAmps)+","+N(RecombinationAmps)
                +","+N(ConstitutiveChargeRateAmps)+","+N(JunctionPotentialVolts)+","+N(IntrinsicConductanceSiemens)+","+N(ElectricalCarrierEnergyJoules)+","+N(ElectricalDissipationWatts)+","+N(ContinuousPowerIdentityResidualWatts)+"\n";
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
