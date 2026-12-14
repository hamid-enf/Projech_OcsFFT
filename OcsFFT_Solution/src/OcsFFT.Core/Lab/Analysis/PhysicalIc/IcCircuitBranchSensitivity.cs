using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitBranchDerivative
    {
        public string Element { get; }
        public string From { get; }
        public string To { get; }
        public double CurrentVoltageSlope { get; }
        public double HeatVoltageSlope { get; }
        public double HeatResistanceSlope { get; }
        public double FieldVoltageSlope { get; }
        public double FieldCapacitanceSlope { get; }
        internal IcCircuitBranchDerivative(IcCircuitElement element)
        {
            Element=element.Id;
            From=element.From;
            To=element.To;
            if(element.Kind==IcCircuitElementKind.Resistor)
            {
                CurrentVoltageSlope=1/element.Coefficient;
                HeatVoltageSlope=2*element.Volts/element.Coefficient;
                HeatResistanceSlope=-element.Volts*element.Volts/(element.Coefficient*element.Coefficient);
            }
            else if(element.Kind==IcCircuitElementKind.Capacitor)
            {
                CurrentVoltageSlope=element.Coefficient/element.Step;
                FieldVoltageSlope=element.Coefficient*element.Volts;
                FieldCapacitanceSlope=.5*element.Volts*element.Volts;
            }
            else HeatVoltageSlope=element.Amps;
        }
    }
    public sealed class IcCircuitBranchSensitivity
    {
        public IReadOnlyList<IcCircuitBranchDerivative> Rows { get; }
        public IcCircuitBranchSensitivity(IcCircuitGraph graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            Rows=Array.AsReadOnly(graph.Elements.Select(p=>new IcCircuitBranchDerivative(p)).ToArray());
        }
        public IReadOnlyDictionary<string,double> HeatGradient()
        {
            var gradient=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var row in Rows)
            {
                if(!gradient.ContainsKey(row.From)) gradient.Add(row.From,0);
                if(!gradient.ContainsKey(row.To)) gradient.Add(row.To,0);
                gradient[row.From]+=row.HeatVoltageSlope;
                gradient[row.To]-=row.HeatVoltageSlope;
            }
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(gradient);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate branch partial derivatives at actual retained coefficients\n");
            foreach(var p in Rows) text.AppendLine(p.Element+" | dI/dV "+N(p.CurrentVoltageSlope)+" S | dP/dV "+N(p.HeatVoltageSlope)+" A | dP/dR "+N(p.HeatResistanceSlope)+" W/ohm | dU/dV "+N(p.FieldVoltageSlope)+" C | dU/dC "+N(p.FieldCapacitanceSlope)+" J/F");
            foreach(var pin in HeatGradient()) text.AppendLine("Pin "+pin.Key+" frozen-coefficient heat gradient "+N(pin.Value)+" A");
            text.AppendLine("All derivatives hold the other endpoint fields, interval duration, commanded memory and equivalent coefficients fixed. Capacitor dI/dV is BE C/dt, not a frequency-domain admittance. Resistance partials do not include electrothermal/command coupling or re-solving the external network. Nonlinear rectifier equivalent R is frozen; these are not its nonlinear device Jacobian. The sum of all terminal heat-voltage gradients vanishes by gauge invariance. Geometry does not enter any inferred electrical coefficient.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("element,from,to,dI_dV_S,dP_dV_A,dP_dR_W_per_ohm,dU_dV_C,dU_dC_J_per_F\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Element,p.From,p.To,N(p.CurrentVoltageSlope),N(p.HeatVoltageSlope),N(p.HeatResistanceSlope),N(p.FieldVoltageSlope),N(p.FieldCapacitanceSlope)));
            return text.ToString();
        }
    }
}
