using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DiffusionPeriodicPoint
    {
        public double PhaseRadians { get; }
        public double PhaseDegrees => PhaseRadians*180/Math.PI;
        public double RelativeSeconds { get; }
        public double Voltage { get; }
        public double VoltageRateVoltsPerSecond { get; }
        public double ConductionAmps { get; }
        public double DisplacementAmps { get; }
        public double TotalAmps => ConductionAmps+DisplacementAmps;
        public double TotalAbsorbedWatts => Voltage*TotalAmps;
        public double ConductionWatts => Voltage*ConductionAmps;
        public double StorageWatts => Voltage*DisplacementAmps;
        public double ChargeCoulombs { get; }
        public double CarrierCoulombs { get; }
        public double ElectricalJoules { get; }
        internal DiffusionPeriodicPoint(DiffusionChargeLaw law,double bias,double amplitude,double frequency,double phase)
        {
            PhaseRadians=phase;
            RelativeSeconds=phase/(2*Math.PI*frequency);
            double sine=phase==2*Math.PI?0:Math.Sin(phase);
            Voltage=bias+amplitude*sine;
            VoltageRateVoltsPerSecond=2*Math.PI*frequency*amplitude*Math.Cos(phase);
            // Clamp only floating-point trig roundoff at requested extrema.
            // Physical interval validation is performed before sampling.
            Voltage=Math.Max(bias-amplitude,Math.Min(bias+amplitude,Voltage));
            law.ValidateState(Voltage);
            double nominal=law.Model.BaseCapacitance.Typ;
            ConductionAmps=law.Conduction.Current(Voltage,out _);
            DisplacementAmps=law.Differential(nominal,Voltage)*VoltageRateVoltsPerSecond;
            ChargeCoulombs=law.Charge(nominal,Voltage);
            CarrierCoulombs=law.StoredCarrierCharge(Voltage);
            ElectricalJoules=law.Energy(nominal,Voltage);
            foreach(double x in new[]{RelativeSeconds,Voltage,VoltageRateVoltsPerSecond,ConductionAmps,DisplacementAmps,TotalAmps,
                TotalAbsorbedWatts,ConductionWatts,StorageWatts,ChargeCoulombs,CarrierCoulombs,ElectricalJoules})
                if(!double.IsFinite(x)) throw new ArgumentException("Periodic PN imposed-drive evaluation overflow.");
        }
    }
    /// <summary>Exact constitutive evaluation along an imposed periodic voltage.
    /// No solved source impedance, recovery fixture or accepted circuit history.</summary>
    public sealed class DiffusionPeriodicDrive
    {
        public IReadOnlyList<DiffusionPeriodicPoint> Points { get; }
        public DiffusionChargeLaw Law { get; }
        public double BiasVolts { get; }
        public double AmplitudeVolts { get; }
        public double FrequencyHz { get; }
        public double PeriodSeconds => 1/FrequencyHz;
        public double MinimumVoltage => BiasVolts-AmplitudeVolts;
        public double MaximumVoltage => BiasVolts+AmplitudeVolts;
        public double PeakPositiveCurrentAmps { get; }
        public double PeakReverseCurrentAmps { get; }
        public double AverageTerminalPowerWatts { get; }
        public double AverageConductionPowerWatts { get; }
        public double AverageStoragePowerWatts { get; }
        public double ReverseTerminalChargePerCycleCoulombs { get; }
        public double ForwardTerminalChargePerCycleCoulombs { get; }
        public double TerminalChargePerCycleCoulombs { get; }
        public double ConductionChargePerCycleCoulombs { get; }
        public double StorageChargeClosureCoulombs { get; }
        public double ClosedCycleStorageWorkJoules { get; }
        public double EndpointChargeClosureCoulombs { get; }
        public double FundamentalCurrentRealAmps { get; }
        public double FundamentalCurrentQuadratureAmps { get; }
        public double? LargeSignalConductanceSiemens { get; }
        public double? LargeSignalSusceptanceSiemens { get; }
        public string Interpretation { get; }="Prescribed V=bias+amplitude*sin(phase), exact analytic dV/dt and constitutive i=I(V)+Cdiff(V)*dV/dt. This is not a connected-circuit transient or a manufacturer recovery test. Numerical cycle summaries use uniform periodic trapezoid quadrature; peaks are sampled, not guaranteed extrema. Charge/work closure errors describe this table's quadrature, not solver acceptance. Large-signal fundamental is referenced to imposed sine voltage and includes nonlinear distortion; it is not the infinitesimal AC tangent.";
        private DiffusionPeriodicDrive(PartValue value,double ambient,double bias,double amplitude,double frequency,int intervals)
        {
            if(value?.Junction?.Diffusion==null) throw new ArgumentException("Periodic PN drive requires an explicit charge law.");
            if(!double.IsFinite(ambient)||ambient< -100||ambient>250||!double.IsFinite(bias)||!double.IsFinite(amplitude)||amplitude<0
                ||!double.IsFinite(frequency)||frequency<=0||intervals<32||intervals>8192||intervals%4!=0)
                throw new ArgumentException("Finite bias, nonnegative peak amplitude, positive frequency, ambient -100 .. 250 C and a multiple of four from 32 .. 8192 intervals required.");
            var model=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,ambient+273.15,extension:value.Junction);
            var law=new DiffusionChargeLaw(value.Junction.Diffusion,model);
            law.ValidateState(bias-amplitude); law.ValidateState(bias+amplitude); law.CheckFrequency(frequency);
            var rows=new List<DiffusionPeriodicPoint>(intervals+1);
            double peak=0,reversePeak=0;
            for(int i=0;i<=intervals;i++)
            {
                var row=new DiffusionPeriodicPoint(law,bias,amplitude,frequency,2*Math.PI*i/intervals);
                rows.Add(row);
                peak=Math.Max(peak,row.TotalAmps); reversePeak=Math.Max(reversePeak,-row.TotalAmps);
            }
            double dt=1/(frequency*intervals);
            if(!double.IsFinite(dt)||dt<=0) throw new ArgumentException("Periodic imposed-drive spacing is not representable.");
            double totalPower=0,conductionPower=0,storagePower=0,reverse=0,forward=0,totalCharge=0,conductionCharge=0,storageCharge=0,real=0,quadrature=0;
            for(int i=0;i<=intervals;i++)
            {
                var p=rows[i]; double weight=i==0||i==intervals?.5:1;
                totalPower+=weight*p.TotalAbsorbedWatts;
                conductionPower+=weight*p.ConductionWatts;
                storagePower+=weight*p.StorageWatts;
                reverse+=weight*Math.Max(0,-p.TotalAmps)*dt;
                forward+=weight*Math.Max(0,p.TotalAmps)*dt;
                totalCharge+=weight*p.TotalAmps*dt;
                conductionCharge+=weight*p.ConductionAmps*dt;
                storageCharge+=weight*p.DisplacementAmps*dt;
                real+=weight*p.TotalAmps*Math.Sin(p.PhaseRadians)*2/intervals;
                quadrature+=weight*p.TotalAmps*Math.Cos(p.PhaseRadians)*2/intervals;
            }
            Law=law; BiasVolts=bias; AmplitudeVolts=amplitude; FrequencyHz=frequency;
            PeakPositiveCurrentAmps=peak; PeakReverseCurrentAmps=reversePeak;
            AverageTerminalPowerWatts=totalPower/intervals;
            AverageConductionPowerWatts=conductionPower/intervals;
            AverageStoragePowerWatts=storagePower/intervals;
            ReverseTerminalChargePerCycleCoulombs=reverse; ForwardTerminalChargePerCycleCoulombs=forward;
            TerminalChargePerCycleCoulombs=totalCharge; ConductionChargePerCycleCoulombs=conductionCharge;
            StorageChargeClosureCoulombs=storageCharge;
            ClosedCycleStorageWorkJoules=AverageStoragePowerWatts/frequency;
            EndpointChargeClosureCoulombs=rows[intervals].ChargeCoulombs-rows[0].ChargeCoulombs;
            FundamentalCurrentRealAmps=real; FundamentalCurrentQuadratureAmps=quadrature;
            if(amplitude>0)
            {
                LargeSignalConductanceSiemens=real/amplitude;
                LargeSignalSusceptanceSiemens=quadrature/amplitude;
                if(!double.IsFinite(LargeSignalConductanceSiemens.Value)||!double.IsFinite(LargeSignalSusceptanceSiemens.Value))
                    throw new ArgumentException("Periodic fundamental admittance overflow.");
            }
            foreach(double x in new[]{peak,reversePeak,totalPower,conductionPower,storagePower,reverse,forward,totalCharge,conductionCharge,storageCharge,real,quadrature,EndpointChargeClosureCoulombs,ClosedCycleStorageWorkJoules})
                if(!double.IsFinite(x)) throw new ArgumentException("Periodic PN cycle summary overflow.");
            Points=new ReadOnlyCollection<DiffusionPeriodicPoint>(rows);
        }
        public static DiffusionPeriodicDrive Create(PartValue value,double ambient,double bias,double amplitude,double frequency,int intervals=512)
        {
            return new DiffusionPeriodicDrive(value,ambient,bias,amplitude,frequency,intervals);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation); text.AppendLine();
            text.Append("Bias ").Append(N(BiasVolts)).Append(" V; peak amplitude ").Append(N(AmplitudeVolts)).Append(" V; frequency ").Append(N(FrequencyHz)).AppendLine(" Hz");
            text.Append("Sampled positive peak ").Append(N(PeakPositiveCurrentAmps)).Append(" A; reverse peak ").Append(N(PeakReverseCurrentAmps)).AppendLine(" A");
            text.Append("Average terminal power ").Append(N(AverageTerminalPowerWatts)).Append(" W; conduction ").Append(N(AverageConductionPowerWatts)).Append(" W; storage ").Append(N(AverageStoragePowerWatts)).AppendLine(" W");
            text.Append("Reverse terminal charge/cycle ").Append(N(ReverseTerminalChargePerCycleCoulombs)).Append(" C; forward ").Append(N(ForwardTerminalChargePerCycleCoulombs)).AppendLine(" C");
            text.Append("Signed terminal charge/cycle ").Append(N(TerminalChargePerCycleCoulombs)).Append(" C; conduction ").Append(N(ConductionChargePerCycleCoulombs)).AppendLine(" C");
            text.Append("Cycle displacement charge residual ").Append(N(StorageChargeClosureCoulombs)).Append(" C; endpoint Q mismatch ").Append(N(EndpointChargeClosureCoulombs)).AppendLine(" C");
            text.Append("Cycle storage work quadrature residual ").Append(N(ClosedCycleStorageWorkJoules)).AppendLine(" J; reversible charge has zero exact closed-cycle work.");
            text.Append("Fundamental current: sine ").Append(N(FundamentalCurrentRealAmps)).Append(" A; cosine ").Append(N(FundamentalCurrentQuadratureAmps)).AppendLine(" A");
            if(LargeSignalConductanceSiemens.HasValue)
                text.Append("Fundamental equivalent G ").Append(N(LargeSignalConductanceSiemens.Value)).Append(" S; B ").Append(N(LargeSignalSusceptanceSiemens.Value)).AppendLine(" S");
            else text.AppendLine("Zero amplitude: no large-signal admittance division is performed.");
            text.AppendLine("A sign-changing imposed current can be displacement current even without forward mobile charge. This table does not identify a recovered PIN intrinsic layer or a measured reverse-current tail.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("imposed_phase_deg,relative_s,voltage_V,voltage_rate_V_per_s,conduction_A,displacement_A,total_A,terminal_W,conduction_W,storage_W,signed_C,carrier_C,electrical_J\n");
            foreach(var p in Points)
                csv.Append(N(p.PhaseDegrees)).Append(',').Append(N(p.RelativeSeconds)).Append(',').Append(N(p.Voltage)).Append(',').Append(N(p.VoltageRateVoltsPerSecond)).Append(',')
                    .Append(N(p.ConductionAmps)).Append(',').Append(N(p.DisplacementAmps)).Append(',').Append(N(p.TotalAmps)).Append(',').Append(N(p.TotalAbsorbedWatts)).Append(',')
                    .Append(N(p.ConductionWatts)).Append(',').Append(N(p.StorageWatts)).Append(',').Append(N(p.ChargeCoulombs)).Append(',').Append(N(p.CarrierCoulombs)).Append(',').AppendLine(N(p.ElectricalJoules));
            return csv.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
