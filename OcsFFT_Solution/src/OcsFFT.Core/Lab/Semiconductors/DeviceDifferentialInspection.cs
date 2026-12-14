using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceDifferentialEntry
    {
        public string CurrentOrChargeTerminal { get; internal set; }
        public string VoltageOrStateVariable { get; internal set; }
        public double CurrentDerivative { get; internal set; }
        public double ChargeDerivative { get; internal set; }
        public string CurrentUnit { get; internal set; }
        public string ChargeUnit { get; internal set; }
    }
    public sealed class DeviceDifferentialInspection
    {
        public IReadOnlyList<DeviceDifferentialEntry> Entries { get; }
        public double MaximumCurrentGaugeResidualSiemens { get; }
        public double MaximumChargeGaugeResidualFarads { get; }
        public double MaximumChargeNonreciprocityFarads { get; }
        public string Region { get; }
        public DeviceDifferentialInspection(DeviceDefinition model,DeviceTerminalSample sample)
        {
            if(model==null||sample==null) throw new ArgumentNullException("A retained definition and accepted terminal sample required.");
            var voltage=sample.Volts.ToArray();
            var state=sample.AuxiliaryTransport.ToArray();
            var evaluation=DeviceLaws.Evaluate(model,voltage,state,state,1,true);
            DeviceLaws.RequireAcceptedValidity(model,voltage,evaluation,state);
            var entries=new List<DeviceDifferentialEntry>();
            double currentGauge=0,chargeGauge=0,nonreciprocity=0;
            for(int terminal=0;terminal<3;terminal++)
            {
                double currentSum=0,chargeSum=0;
                for(int variable=0;variable<3+model.AuxiliaryCount;variable++)
                {
                    double di=evaluation.Currents[terminal].Derivative(variable);
                    double dq=evaluation.Charges[terminal].Derivative(variable);
                    entries.Add(new DeviceDifferentialEntry {
                        CurrentOrChargeTerminal=model.TerminalNames[terminal],
                        VoltageOrStateVariable=variable<3?model.TerminalNames[variable]:"normalized-carrier-state",
                        CurrentDerivative=di,ChargeDerivative=dq,CurrentUnit=variable<3?"S":"A / normalized-state",
                        ChargeUnit=variable<3?"F":"C / normalized-state"
                    });
                    if(variable<3)
                    {
                        currentSum+=di;
                        chargeSum+=dq;
                        nonreciprocity=Math.Max(nonreciprocity,Math.Abs(dq-evaluation.Charges[variable].Derivative(terminal)));
                    }
                }
                currentGauge=Math.Max(currentGauge,Math.Abs(currentSum));
                chargeGauge=Math.Max(chargeGauge,Math.Abs(chargeSum));
                double currentScale=Enumerable.Range(0,3).Sum(i=>Math.Abs(evaluation.Currents[terminal].Derivative(i)));
                double chargeScale=Enumerable.Range(0,3).Sum(i=>Math.Abs(evaluation.Charges[terminal].Derivative(i)));
                if(Math.Abs(currentSum)>1e-20+currentScale*1e-10||Math.Abs(chargeSum)>1e-24+chargeScale*1e-10)
                    throw new InvalidOperationException("Local constitutive differential violates common-mode voltage invariance.");
            }
            Entries=entries.AsReadOnly();
            MaximumCurrentGaugeResidualSiemens=currentGauge;
            MaximumChargeGaugeResidualFarads=chargeGauge;
            MaximumChargeNonreciprocityFarads=nonreciprocity;
            Region=evaluation.Region;
        }
        public string Report()
        {
            var text=new StringBuilder("LOCAL ANALYTIC CONSTITUTIVE DIFFERENTIALS\n");
            text.Append("Region ").AppendLine(Region);
            text.Append("Maximum common-mode current derivative residual ").Append(N(MaximumCurrentGaugeResidualSiemens)).AppendLine(" S");
            text.Append("Maximum common-mode charge derivative residual ").Append(N(MaximumChargeGaugeResidualFarads)).AppendLine(" F");
            text.Append("Charge-Jacobian nonreciprocity ").Append(N(MaximumChargeNonreciprocityFarads)).AppendLine(" F");
            text.AppendLine("These are local intrinsic partial derivatives, holding other terminal voltages and auxiliary states fixed. They are not loaded gain, relaxed carrier transconductance, a frequency response or a manufacturer capacitance table.");
            text.AppendLine("One-sided piecewise derivatives are used at cutoff/region boundaries. Gauge invariance and conservation are necessary algebraic checks, not proof of physical calibration or a thermodynamic energy function.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Local analytic partials at the accepted point; auxiliary transport state held fixed.\nterminal,variable,dI,dI_unit,dQ,dQ_unit\n");
            foreach(var entry in Entries)
                text.Append(entry.CurrentOrChargeTerminal).Append(',').Append(entry.VoltageOrStateVariable).Append(',').Append(N(entry.CurrentDerivative)).Append(',')
                    .Append(entry.CurrentUnit).Append(',').Append(N(entry.ChargeDerivative)).Append(',').Append(entry.ChargeUnit).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
