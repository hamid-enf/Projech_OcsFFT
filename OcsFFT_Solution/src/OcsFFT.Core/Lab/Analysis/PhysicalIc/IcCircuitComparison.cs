using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitElementDifference
    {
        public string Element { get; }
        public double VoltageDifference { get; }
        public double CurrentDifference { get; }
        public double CoefficientDifference { get; }
        public double HeatDifference { get; }
        public double FieldDifference { get; }
        internal IcCircuitElementDifference(IcCircuitElement before,IcCircuitElement after)
        {
            if(before.Id!=after.Id||before.From!=after.From||before.To!=after.To||before.Kind!=after.Kind) throw new ArgumentException("Exact equal branch topology required for element difference.");
            Element=after.Id;
            VoltageDifference=after.Volts-before.Volts;
            CurrentDifference=after.Amps-before.Amps;
            CoefficientDifference=after.Coefficient-before.Coefficient;
            HeatDifference=after.HeatWork/after.Step-before.HeatWork/before.Step;
            FieldDifference=after.FieldEnergy-before.FieldEnergy;
        }
    }
    public sealed class IcCircuitComparison
    {
        public IReadOnlyList<IcCircuitElementDifference> Rows { get; }
        public double FirstSeconds { get; }
        public double SecondSeconds { get; }
        public int FirstWord { get; }
        public int SecondWord { get; }
        public IcCircuitComparison(IcCircuitGraph before,IcCircuitGraph after)
        {
            if(before==null||after==null||before.Component!=after.Component||before.Function!=after.Function) throw new ArgumentException("Two actual same-component/function graph snapshots required.");
            if(before.Elements.Count!=after.Elements.Count||before.Elements.Any(a=>!after.Elements.Any(b=>b.Id==a.Id))) throw new ArgumentException("Exact equal branch inventory required; missing branches are not assigned zero current.");
            Rows=Array.AsReadOnly(before.Elements.Select(a=>new IcCircuitElementDifference(a,after.Elements.Single(b=>b.Id==a.Id))).ToArray());
            FirstSeconds=before.End;
            SecondSeconds=after.End;
            FirstWord=before.IntervalWord;
            SecondWord=after.IntervalWord;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual branch endpoint differences, second minus first\n");
            text.AppendLine("Endpoint times "+N(FirstSeconds)+" / "+N(SecondSeconds)+" s; interval-used words "+FirstWord+" / "+SecondWord);
            foreach(var row in Rows) text.AppendLine(row.Element+" | delta V "+N(row.VoltageDifference)+" V | delta I "+N(row.CurrentDifference)+" A | coefficient change "+N(row.CoefficientDifference)+" | delta heat "+N(row.HeatDifference)+" W | delta field "+N(row.FieldDifference)+" J");
            text.AppendLine("This reports actual differences only. It is not a parameter derivative, same-time refinement convergence, causal attribution or a matched-equilibrium comparison. Command changes, supply loading, pin fields and temperature can all differ. A resistor coefficient difference is ohm; a capacitor coefficient difference F; bias difference A. No endpoint or missing branch is interpolated.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("element,delta_V,delta_A,delta_coefficient,delta_heat_W,delta_field_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Element,N(p.VoltageDifference),N(p.CurrentDifference),N(p.CoefficientDifference),N(p.HeatDifference),N(p.FieldDifference)));
            return text.ToString();
        }
    }
}
