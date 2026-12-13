using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PinCarrierAcPoint
    {
        public double FrequencyHz { get; }
        public double ConductanceSiemens { get; }
        public double SusceptanceSiemens { get; }
        public double MagnitudeSiemens { get; }
        public double PhaseDegrees { get; }
        public double CarrierResponseCoulombsPerVoltReal { get; }
        public double CarrierResponseCoulombsPerVoltImaginary { get; }
        internal PinCarrierAcPoint(PinCarrierLaw law,PinCarrierEvaluation dc,double frequency)
        {
            law.Model.CheckFrequency(frequency);
            if(frequency<=0||dc.RateChargeDerivative>=0) throw new ArgumentException("PIN small-signal response requires positive frequency and a locally stable carrier equilibrium.");
            var denominator=new Complex(-dc.RateChargeDerivative,2*Math.PI*frequency);
            var carrier=dc.RateVoltageDerivative/denominator;
            var admittance=dc.TerminalVoltageDerivative+dc.TerminalChargeDerivative*carrier;
            FrequencyHz=frequency; ConductanceSiemens=admittance.Real; SusceptanceSiemens=admittance.Imaginary;
            MagnitudeSiemens=admittance.Magnitude; PhaseDegrees=Math.Atan2(admittance.Imaginary,admittance.Real)*180/Math.PI;
            CarrierResponseCoulombsPerVoltReal=carrier.Real; CarrierResponseCoulombsPerVoltImaginary=carrier.Imaginary;
            foreach(double x in new[]{ConductanceSiemens,SusceptanceSiemens,MagnitudeSiemens,PhaseDegrees,carrier.Real,carrier.Imaginary})
                if(!double.IsFinite(x)) throw new InvalidOperationException("PIN coupled small-signal characteristic overflow.");
        }
    }
    public sealed class PinCarrierCharacteristic
    {
        public PinCarrierLaw Law { get; }
        public double ImposedDcVoltage { get; }
        public double EquilibriumChargeCoulombs { get; }
        public double DcTerminalAmps { get; }
        public double DcChargeRateResidualAmps { get; }
        public double IntrinsicOhms { get; }
        public double FrozenCarrierConductanceSiemens { get; }
        public double CarrierRelaxationSeconds { get; }
        public double ElectricalCarrierEnergyJoules { get; }
        public IReadOnlyList<PinCarrierAcPoint> Points { get; }
        public string Interpretation { get; }="Imposed DC terminal voltage and fixed electrical temperature; a bounded one-dimensional carrier equilibrium is solved for this constitutive preview, not a connected circuit. Small-signal Y=Iv+Iq*Fv/(j*omega-Fq), with F=Itransport-Q/tau. This retains the independent carrier pole and charge-dependent conductivity, unlike freezing Q or substituting a PN charge capacitor. No source impedance, finite-amplitude RF drive, distributed field profile, lifetime temperature law or manufacturer calibration is inferred.";
        private PinCarrierCharacteristic(PartValue value,double voltage,double kelvin,double minimum,double maximum,int count)
        {
            if(value?.Junction?.Pin==null||!double.IsFinite(kelvin)||kelvin<173.15||kelvin>523.15)
                throw new ArgumentException("PIN characteristic requires configured carrier model and temperature 173.15 .. 523.15 K.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum<=0||maximum<=minimum||count<3||count>1025)
                throw new ArgumentException("Choose increasing positive frequency bounds and 3 .. 1025 rows.");
            var electrical=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,kelvin,extension:value.Junction);
            var law=new PinCarrierLaw(value.Junction.Pin,electrical);
            law.Model.Validate(voltage,0); law.Model.CheckFrequency(minimum); law.Model.CheckFrequency(maximum);
            double charge=EquilibriumCharge(law,voltage);
            var dc=law.Accepted(voltage,charge);
            law.ValidateSmallSignalBias(voltage,charge);
            if(dc.RateChargeDerivative>=0) throw new ArgumentException("PIN imposed DC state has no stable carrier relaxation pole.");
            var rows=new List<PinCarrierAcPoint>(count);
            double logMinimum=Math.Log(minimum),span=Math.Log(maximum)-logMinimum;
            for(int i=0;i<count;i++)
            {
                double frequency=i==0?minimum:i==count-1?maximum:Math.Exp(logMinimum+span*i/(count-1));
                rows.Add(new PinCarrierAcPoint(law,dc,frequency));
            }
            Law=law; ImposedDcVoltage=voltage; EquilibriumChargeCoulombs=charge; DcTerminalAmps=dc.TerminalAmps;
            DcChargeRateResidualAmps=dc.ChargeRate; IntrinsicOhms=1/dc.BulkConductance;
            FrozenCarrierConductanceSiemens=dc.TerminalVoltageDerivative;
            CarrierRelaxationSeconds=-1/dc.RateChargeDerivative;
            ElectricalCarrierEnergyJoules=dc.ElectricalStorageJoules;
            Points=new ReadOnlyCollection<PinCarrierAcPoint>(rows);
        }
        public static double EquilibriumCharge(PinCarrierLaw law,double voltage)
        {
            if(law==null) throw new ArgumentNullException(nameof(law));
            law.Model.Validate(voltage,0);
            if(voltage<=0) return 0;
            double lo=0,hi=law.Model.MaximumCharge.Typ;
            double DcVoltage(double q)
            {
                var state=law.Evaluate(0,q);
                double resistance=law.Model.ContactResistance.Typ+1/state.BulkConductance;
                return state.JunctionPotential+q/law.Model.Lifetime.Typ*resistance;
            }
            if(DcVoltage(hi)<voltage) throw new InvalidOperationException("PIN imposed equilibrium exceeds its declared maximum charge; no clipped DC result.");
            for(int i=0;i<180;i++)
            {
                double mid=lo+(hi-lo)*.5;
                if(mid==lo||mid==hi) break;
                if(DcVoltage(mid)<voltage) lo=mid; else hi=mid;
            }
            double result=lo+(hi-lo)*.5;
            var evaluation=law.Accepted(voltage,result);
            double scale=Math.Max(Math.Abs(evaluation.TransportAmps),evaluation.RecombinationAmps);
            if(Math.Abs(evaluation.ChargeRate)>1e-9*scale+1e-18) throw new InvalidOperationException("PIN imposed equilibrium charge continuity did not close.");
            return result;
        }
        public static PinCarrierCharacteristic Create(PartValue value,double voltage,double kelvin,double minimum,double maximum,int count=121)
        {
            return new PinCarrierCharacteristic(value,voltage,kelvin,minimum,maximum,count);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation); text.AppendLine();
            text.Append("Imposed DC ").Append(N(ImposedDcVoltage)).Append(" V; electrical temperature ").Append(N(Law.ElectricalModel.TemperatureKelvin)).AppendLine(" K");
            text.Append("Independent equilibrium Q ").Append(N(EquilibriumChargeCoulombs)).Append(" C; DC total current ").Append(N(DcTerminalAmps)).AppendLine(" A");
            text.Append("Charge-continuity residual ").Append(N(DcChargeRateResidualAmps)).AppendLine(" A");
            text.Append("Intrinsic R(Q) ").Append(N(IntrinsicOhms)).Append(" ohm; frozen-Q conductance ").Append(N(FrozenCarrierConductanceSiemens)).AppendLine(" S");
            text.Append("Local carrier relaxation time ").Append(N(CarrierRelaxationSeconds)).Append(" s; explicit recombination lifetime ").Append(N(Law.Model.Lifetime.Typ)).AppendLine(" s");
            text.Append("Electrical carrier energy ").Append(N(ElectricalCarrierEnergyJoules)).AppendLine(" J");
            text.AppendLine("The local pole includes extraction/injection feedback and is not automatically tau, transit time or measured reverse recovery. Bulk resistance is a low-field uniform-population equivalent. Negative susceptance may arise from delayed conductivity modulation and must not be relabeled as a physical magnetic inductor.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("frequency_Hz,Yreal_S,Yimag_S,Ymagnitude_S,Yphase_deg,Qresponse_real_C_per_V,Qresponse_imag_C_per_V\n");
            foreach(var row in Points)
                csv.Append(N(row.FrequencyHz)).Append(',').Append(N(row.ConductanceSiemens)).Append(',').Append(N(row.SusceptanceSiemens)).Append(',')
                    .Append(N(row.MagnitudeSiemens)).Append(',').Append(N(row.PhaseDegrees)).Append(',').Append(N(row.CarrierResponseCoulombsPerVoltReal)).Append(',').AppendLine(N(row.CarrierResponseCoulombsPerVoltImaginary));
            return csv.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
