using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DiffusionStoragePoint
    {
        public double Voltage { get; }
        public double ConductionAmps { get; }
        public double ConductanceSiemens { get; }
        public double DifferentialFarads { get; }
        public double CapacitanceSlopeFaradsPerVolt { get; }
        public double ChargeCoulombs { get; }
        public double MobileCarrierCoulombs { get; }
        public double ConstitutiveElectricalJoules { get; }
        public double FrequencyHz { get; }
        public double SusceptanceSiemens { get; }
        public double AdmittanceMagnitudeSiemens { get; }
        public double AdmittancePhaseDegrees { get; }
        internal DiffusionStoragePoint(DiffusionChargeLaw law,double voltage,double frequency)
        {
            law.ValidateState(voltage); law.CheckFrequency(frequency);
            Voltage=voltage; FrequencyHz=frequency;
            ConductionAmps=law.Conduction.Current(voltage,out double conductance);
            ConductanceSiemens=conductance;
            double nominal=law.Model.BaseCapacitance.Typ;
            DifferentialFarads=law.Differential(nominal,voltage);
            CapacitanceSlopeFaradsPerVolt=law.DifferentialSlope(voltage);
            ChargeCoulombs=law.Charge(nominal,voltage);
            MobileCarrierCoulombs=law.StoredCarrierCharge(voltage);
            ConstitutiveElectricalJoules=law.Energy(nominal,voltage);
            SusceptanceSiemens=2*Math.PI*frequency*DifferentialFarads;
            double scale=Math.Max(Math.Abs(conductance),Math.Abs(SusceptanceSiemens));
            AdmittanceMagnitudeSiemens=scale==0?0:scale*Math.Sqrt(Math.Pow(conductance/scale,2)+Math.Pow(SusceptanceSiemens/scale,2));
            AdmittancePhaseDegrees=Math.Atan2(SusceptanceSiemens,conductance)*180/Math.PI;
            foreach(double x in new[]{ConductionAmps,conductance,DifferentialFarads,CapacitanceSlopeFaradsPerVolt,ChargeCoulombs,
                MobileCarrierCoulombs,ConstitutiveElectricalJoules,SusceptanceSiemens,AdmittanceMagnitudeSiemens,AdmittancePhaseDegrees})
                if(!double.IsFinite(x)) throw new InvalidOperationException("Nonfinite diffusion characteristic; partial curves are not published.");
            if(conductance<0||DifferentialFarads<=0||MobileCarrierCoulombs<0||ConstitutiveElectricalJoules<0)
                throw new InvalidOperationException("Diffusion characteristic violates its monotone charge contract.");
        }
    }
    public sealed class DiffusionStorageCharacteristic
    {
        public DiffusionChargeLaw Law { get; }
        public IReadOnlyList<DiffusionStoragePoint> Points { get; }
        public double MinimumVoltage { get; }
        public double MaximumVoltage { get; }
        public double FrequencyHz { get; }
        public double AmbientCelsius { get; }
        public string Interpretation { get; }="Imposed-bias constitutive preview, not a circuit solve or accepted waveform. Each row uses the same temperature-adjusted conduction model as its quasi-static charge law. Y=g+j*omega*dQ/dV is an infinitesimal electrical tangent, not a finite-amplitude PIN RF model. Electrical storage integral is not junction heat or a calibrated carrier free energy. No simulation time advances.";
        private DiffusionStorageCharacteristic(PartValue value,double ambient,double minimum,double maximum,double frequency,int count)
        {
            if(value?.Junction?.Diffusion==null||value.Primary==null||value.Source==null)
                throw new ArgumentException("Diffusion characteristic needs an explicitly configured PN charge model.");
            if(!double.IsFinite(ambient)||ambient< -100||ambient>250) throw new ArgumentException("Preview ambient must be finite within -100 .. 250 C.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum||count<3||count>1025)
                throw new ArgumentException("Choose an increasing finite voltage interval and 3 .. 1025 characteristic rows.");
            var conduction=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,ambient+273.15,extension:value.Junction);
            var law=new DiffusionChargeLaw(value.Junction.Diffusion,conduction);
            law.ValidateState(minimum); law.ValidateState(maximum); law.CheckFrequency(frequency);
            var rows=new List<DiffusionStoragePoint>(count);
            double previousCharge=double.NegativeInfinity;
            for(int i=0;i<count;i++)
            {
                double voltage=i==count-1?maximum:minimum+(maximum-minimum)*i/(count-1.0);
                var point=new DiffusionStoragePoint(law,voltage,frequency);
                if(point.ChargeCoulombs<=previousCharge) throw new InvalidOperationException("Diffusion curve charge must be strictly increasing across the requested bias rows.");
                previousCharge=point.ChargeCoulombs; rows.Add(point);
            }
            Law=law; AmbientCelsius=ambient; MinimumVoltage=minimum; MaximumVoltage=maximum; FrequencyHz=frequency;
            Points=new ReadOnlyCollection<DiffusionStoragePoint>(rows);
        }
        public static DiffusionStorageCharacteristic Create(PartValue value,double ambient,double minimum,double maximum,double frequency,int count=161)
        {
            return new DiffusionStorageCharacteristic(value,ambient,minimum,maximum,frequency,count);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation); text.AppendLine();
            text.Append("Ambient ").Append(N(AmbientCelsius)).Append(" C; fixed electrical temperature ").Append(N(Law.TemperatureKelvin)).AppendLine(" K");
            text.Append("Voltage interval ").Append(N(MinimumVoltage)).Append(" .. ").Append(N(MaximumVoltage)).Append(" V; true exponential ceiling ").Append(N(Law.AcceptedForwardCeiling)).AppendLine(" V");
            text.Append("Small-signal frequency ").Append(N(FrequencyHz)).Append(" Hz; rows ").Append(Points.Count).AppendLine();
            text.AppendLine(Law.Model.Describe());
            text.AppendLine("Temperature changes Is(T) and nVt according to the existing diode conduction law; TT and Cbase remain the explicit fixed coefficients. No thermal feedback or lifetime-temperature dependence is invented.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("imposed_V,conduction_A,g_S,Cdiff_F,dC_dV_F_per_V,zero_referenced_C,mobile_carrier_C,constitutive_electrical_J,frequency_Hz,susceptance_S,admittance_magnitude_S,admittance_phase_deg\n");
            foreach(var row in Points)
                csv.Append(N(row.Voltage)).Append(',').Append(N(row.ConductionAmps)).Append(',').Append(N(row.ConductanceSiemens)).Append(',')
                    .Append(N(row.DifferentialFarads)).Append(',').Append(N(row.CapacitanceSlopeFaradsPerVolt)).Append(',').Append(N(row.ChargeCoulombs)).Append(',')
                    .Append(N(row.MobileCarrierCoulombs)).Append(',').Append(N(row.ConstitutiveElectricalJoules)).Append(',').Append(N(row.FrequencyHz)).Append(',')
                    .Append(N(row.SusceptanceSiemens)).Append(',').Append(N(row.AdmittanceMagnitudeSiemens)).Append(',').AppendLine(N(row.AdmittancePhaseDegrees));
            return csv.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
