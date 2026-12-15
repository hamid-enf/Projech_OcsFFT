using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceChargeRow
    {
        public double Volts { get; }
        public double Charge { get; }
        public double Energy { get; }
        public double Capacitance { get; }
        public double ChargeDerivative { get; }
        public double EnergyDerivative { get; }
        public double ChargeDerivativeError => ChargeDerivative-Capacitance;
        public double EnergyDerivativeError => EnergyDerivative-Volts*Capacitance;
        public double IntegralCharge { get; }
        public double IntegralEnergy { get; }
        public double ChargeIntegralError => IntegralCharge-Charge;
        public double EnergyIntegralError => IntegralEnergy-Energy;
        internal ShuntReferenceChargeRow(ShuntReferenceModel model,double volts,int quadraturePanels)
        {
            model.RequireJunction(volts);
            if(quadraturePanels<4||quadraturePanels>10000||quadraturePanels%2!=0) throw new ArgumentException("Bounded even Simpson panel inventory required.");
            Volts=volts;
            Charge=model.Charge(volts);
            Energy=model.Energy(volts);
            Capacitance=model.Capacitance(volts);
            double margin=Math.Min(volts+model.V("maximumForwardVolts"),model.V("maximumReverseVolts")-volts);
            if(margin<=0) throw new ArgumentException("Interior voltage required for two-sided derivative receipt.");
            double delta=Math.Min(margin*.25,Math.Max(1e-7,Math.Abs(volts)*1e-5));
            ChargeDerivative=(model.Charge(volts+delta)-model.Charge(volts-delta))/(2*delta);
            EnergyDerivative=(model.Energy(volts+delta)-model.Energy(volts-delta))/(2*delta);
            double q=0,e=0;
            for(int i=0;i<=quadraturePanels;i++)
            {
                double v=volts*i/quadraturePanels;
                double c=v<=0?model.V("zeroFarads"):model.V("zeroFarads")/Math.Sqrt(1+v/model.V("builtInVolts"));
                int weight=i==0||i==quadraturePanels?1:i%2==0?2:4;
                q+=weight*c;
                e+=weight*v*c;
            }
            IntegralCharge=q*volts/(3*quadraturePanels);
            IntegralEnergy=e*volts/(3*quadraturePanels);
        }
    }
    public sealed class ShuntReferenceChargeReview
    {
        public IReadOnlyList<ShuntReferenceChargeRow> Rows { get; }
        public ShuntReferenceChargeReview(ShuntReferenceModel model,IEnumerable<double> voltages,int panels=256)
        {
            if(model==null||voltages==null) throw new ArgumentNullException();
            var values=voltages.Take(1001).ToArray();
            if(values.Length<1||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit charge-law probe voltages required.");
            Rows=Array.AsReadOnly(values.Select(v=>new ShuntReferenceChargeRow(model,v,panels)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Reference depletion field differential/integral source review\n");
            text.AppendLine("Maximum dQ/dV-C error "+N(Rows.Max(p=>Math.Abs(p.ChargeDerivativeError)))+" F");
            text.AppendLine("Maximum dE/dV-V*C error "+N(Rows.Max(p=>Math.Abs(p.EnergyDerivativeError)))+" C");
            text.AppendLine("Maximum independent quadrature Q / E error "+N(Rows.Max(p=>Math.Abs(p.ChargeIntegralError)))+" C / "+N(Rows.Max(p=>Math.Abs(p.EnergyIntegralError)))+" J");
            text.AppendLine("Capacitance is continuous at zero; its slope changes there. Forward field uses C0, not reverse depletion extrapolation into a singularity. Energy integrates V*C(V), not 0.5*C(V)*V². Quadrature and finite difference use explicit bounded probes, not actual transient convergence. No pass threshold, measured C-V calibration, diffusion capacitance, dielectric loss tangent or temperature-dependent field energy is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("volts,charge_C,energy_J,capacitance_F,dQdV_F,dEdV_C,charge_quadrature_C,energy_quadrature_J,differential_charge_error_F,differential_energy_error_C,integral_charge_error_C,integral_energy_error_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Volts),N(p.Charge),N(p.Energy),N(p.Capacitance),N(p.ChargeDerivative),N(p.EnergyDerivative),N(p.IntegralCharge),N(p.IntegralEnergy),N(p.ChargeDerivativeError),N(p.EnergyDerivativeError),N(p.ChargeIntegralError),N(p.EnergyIntegralError)));
            return text.ToString();
        }
    }
}
