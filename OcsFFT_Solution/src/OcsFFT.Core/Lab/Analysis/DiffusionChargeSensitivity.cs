using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DiffusionSensitivityRow
    {
        public string Coefficient { get; }
        public string CoefficientUnit { get; }
        public double Nominal { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double ChargeDerivative { get; }
        public double DifferentialCapacitanceDerivative { get; }
        public double CarrierChargeDerivative { get; }
        public double EnergyDerivative { get; }
        public double LowerFirstOrderChargeChange { get; }
        public double UpperFirstOrderChargeChange { get; }
        public string Qualification { get; }
        internal DiffusionSensitivityRow(ParameterSpec p,double dq,double dc,double dcarrier,double de,string qualification)
        {
            if(p==null) throw new ArgumentNullException(nameof(p));
            Coefficient=p.Name; CoefficientUnit=p.Unit; Nominal=p.Typ; Minimum=p.Min; Maximum=p.Max;
            ChargeDerivative=dq; DifferentialCapacitanceDerivative=dc; CarrierChargeDerivative=dcarrier; EnergyDerivative=de;
            LowerFirstOrderChargeChange=dq*(p.Min-p.Typ);
            UpperFirstOrderChargeChange=dq*(p.Max-p.Typ);
            Qualification=qualification;
            foreach(double x in new[]{dq,dc,dcarrier,de,LowerFirstOrderChargeChange,UpperFirstOrderChargeChange})
                if(!double.IsFinite(x)) throw new ArgumentException("PN sensitivity derivative overflow.");
        }
    }
    /// <summary>Local coefficient derivatives, not Monte Carlo or correlated
    /// manufacturing tolerance prediction. Does not silently restamp a device.</summary>
    public sealed class DiffusionChargeSensitivity
    {
        public IReadOnlyList<DiffusionSensitivityRow> Rows { get; }
        public double ImposedVoltage { get; }
        public double ElectricalTemperatureKelvin { get; }
        public double NominalChargeCoulombs { get; }
        public double NominalDifferentialFarads { get; }
        public string Interpretation { get; }="Local analytic partial derivatives at fixed imposed voltage and fixed electrical temperature. TT and background capacitance are explicit model coefficients, not measured recovery-time statistics. Saturation-current derivative is with respect to Is at the current electrical temperature, NOT the saved reference-temperature Is parameter; its saved bounds therefore are not propagated. Emission-coefficient and temperature changes alter the entire conduction law and are not replaced by an incomplete derivative here. First-order endpoint charge changes are signed local estimates only, never guaranteed corner bounds or a coupled circuit response.";
        private DiffusionChargeSensitivity(DiffusionChargeLaw law,double voltage)
        {
            if(law==null) throw new ArgumentNullException(nameof(law));
            law.ValidateState(voltage);
            double tt=law.Model.TransitTime.Typ;
            double c=law.Model.BaseCapacitance.Typ;
            double isat=law.SaturationAmps;
            double scale=law.VoltageScale;
            double exponential=Math.Exp(voltage/scale);
            double current=law.Conduction.Current(voltage,out double conductance);
            double energy=law.Energy(c,voltage);
            double carrier=law.StoredCarrierCharge(voltage);
            double injectionEnergy=energy-.5*c*voltage*voltage;
            if(injectionEnergy<0&&Math.Abs(injectionEnergy)<1e-12*Math.Max(energy,.5*c*voltage*voltage)) injectionEnergy=0;
            if(injectionEnergy<0) throw new ArgumentException("PN sensitivity injection-energy subtraction is inconsistent.");
            var rows=new List<DiffusionSensitivityRow>();
            rows.Add(new DiffusionSensitivityRow(law.Model.TransitTime,current,conductance,carrier/tt,injectionEnergy/tt,
                "At fixed conduction coefficients and temperature; derivative charge units C/s and derivative capacitance units F/s."));
            rows.Add(new DiffusionSensitivityRow(law.Model.BaseCapacitance,voltage,1,0,.5*voltage*voltage,
                "Linear background field storage only; does not alter absolute mobile-carrier charge."));
            var actual=ParameterSpec.Exact("Is_at_electrical_temperature","A",isat,law.Conduction.SaturationCurrent.Provenance);
            rows.Add(new DiffusionSensitivityRow(actual,tt*(exponential-1),tt*exponential/scale,tt*exponential,injectionEnergy/isat,
                "Derivative with respect to actual Is(T) only; exact typical placeholder bounds prevent propagation of unrelated reference-temperature bounds."));
            ImposedVoltage=voltage;
            ElectricalTemperatureKelvin=law.TemperatureKelvin;
            NominalChargeCoulombs=law.Charge(c,voltage);
            NominalDifferentialFarads=law.Differential(c,voltage);
            Rows=new ReadOnlyCollection<DiffusionSensitivityRow>(rows);
        }
        public static DiffusionChargeSensitivity Create(DiffusionChargeLaw law,double voltage)
        {
            return new DiffusionChargeSensitivity(law,voltage);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation); text.AppendLine();
            text.Append("Imposed bias ").Append(N(ImposedVoltage)).Append(" V; fixed temperature ").Append(N(ElectricalTemperatureKelvin)).AppendLine(" K");
            text.Append("Nominal signed charge ").Append(N(NominalChargeCoulombs)).Append(" C; differential capacitance ").Append(N(NominalDifferentialFarads)).AppendLine(" F");
            foreach(var row in Rows)
            {
                text.Append(row.Coefficient).Append(" [").Append(row.CoefficientUnit).Append("] nominal ").Append(N(row.Nominal)).AppendLine();
                text.Append("  dQ/dp=").Append(N(row.ChargeDerivative)).Append("; dCdiff/dp=").Append(N(row.DifferentialCapacitanceDerivative)).AppendLine();
                text.Append("  dQcarrier/dp=").Append(N(row.CarrierChargeDerivative)).Append("; dUelectrical/dp=").Append(N(row.EnergyDerivative)).AppendLine();
                text.Append("  signed first-order lower/upper charge changes ").Append(N(row.LowerFirstOrderChargeChange)).Append(" / ").Append(N(row.UpperFirstOrderChargeChange)).AppendLine(" C");
                text.AppendLine("  "+row.Qualification);
            }
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("coefficient,coefficient_unit,min,typ,max,dQ_dp,dCdiff_dp,dQcarrier_dp,dUelectrical_dp,lower_first_order_delta_C,upper_first_order_delta_C\n");
            foreach(var p in Rows)
                csv.Append(p.Coefficient).Append(',').Append(p.CoefficientUnit).Append(',').Append(N(p.Minimum)).Append(',').Append(N(p.Nominal)).Append(',').Append(N(p.Maximum)).Append(',')
                    .Append(N(p.ChargeDerivative)).Append(',').Append(N(p.DifferentialCapacitanceDerivative)).Append(',').Append(N(p.CarrierChargeDerivative)).Append(',').Append(N(p.EnergyDerivative)).Append(',')
                    .Append(N(p.LowerFirstOrderChargeChange)).Append(',').AppendLine(N(p.UpperFirstOrderChargeChange));
            return csv.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
