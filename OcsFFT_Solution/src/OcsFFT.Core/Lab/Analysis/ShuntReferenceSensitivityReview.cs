using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceSensitivityRow
    {
        public string Parameter { get; }
        public string ParameterUnit { get; }
        public string Output { get; }
        public string OutputUnit { get; }
        public double Selected { get; }
        public double Minus { get; }
        public double Plus { get; }
        public double LowerValue { get; }
        public double UpperValue { get; }
        public double Derivative => (UpperValue-LowerValue)/(Plus-Minus);
        public double? Elasticity { get; }
        internal ShuntReferenceSensitivityRow(string parameter,string parameterUnit,string output,string outputUnit,double selected,double minus,double plus,double lower,double upper,double central)
        {
            Parameter=parameter;
            ParameterUnit=parameterUnit;
            Output=output;
            OutputUnit=outputUnit;
            Selected=selected;
            Minus=minus;
            Plus=plus;
            LowerValue=lower;
            UpperValue=upper;
            Elasticity=Math.Abs(central)>1e-30?Derivative*selected/central:null;
        }
    }
    public sealed class ShuntReferenceSensitivityReview
    {
        public IReadOnlyList<ShuntReferenceSensitivityRow> Rows { get; }
        public double JunctionVolts { get; }
        public double Kelvin { get; }
        public ShuntReferenceSensitivityReview(ShuntReferenceModel model,double junction,double kelvin,IEnumerable<string> parameters,double relativeProbe=.001)
        {
            if(model==null||parameters==null) throw new ArgumentNullException();
            if(!double.IsFinite(relativeProbe)||relativeProbe<=0||relativeProbe>.1) throw new ArgumentException("Explicit positive local fractional parameter probe at most 0.1 required.");
            model.RequireJunction(junction);
            model.RequireKelvin(kelvin);
            var keys=parameters.Take(25).ToArray();
            if(keys.Length<1||keys.Length>24||keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length) throw new ArgumentException("Bounded distinct declared parameter keys required.");
            JunctionVolts=junction;
            Kelvin=kelvin;
            var rows=new List<ShuntReferenceSensitivityRow>();
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit local fixed-junction/fixed-temperature coefficient perturbation receipt; no circuit trajectory or calibration inference");
            foreach(string key in keys)
            {
                var rule=ShuntReferenceModel.Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing scalar coefficient required.");
                double selected=model.V(key);
                double delta=Math.Max(Math.Abs(selected)*relativeProbe,1e-15);
                var minus=model.With(key,selected-delta,evidence);
                var plus=model.With(key,selected+delta,evidence);
                foreach(var candidate in new[] {minus,plus})
                {
                    candidate.RequireJunction(junction);
                    candidate.RequireKelvin(kelvin);
                }
                void Add(string output,string unit,Func<ShuntReferenceModel,double> evaluate)
                    => rows.Add(new ShuntReferenceSensitivityRow(key,rule.Unit,output,unit,selected,selected-delta,selected+delta,evaluate(minus),evaluate(plus),evaluate(model)));
                Add("conductive current","A",m=>m.ConductiveCurrent(junction,kelvin));
                Add("differential conductance","S",m=>m.Conductance(junction,kelvin));
                Add("junction charge","C",m=>m.Charge(junction));
                Add("junction field energy","J",m=>m.Energy(junction));
                Add("depletion capacitance","F",m=>m.Capacitance(junction));
                Add("thermal knee","V",m=>m.Knee(kelvin));
                Add("lead resistance","ohm",m=>m.LeadResistance(kelvin));
                Add("conductive heat","W",m=>junction*m.ConductiveCurrent(junction,kelvin));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared fixed-state shunt-reference parameter sensitivities\n");
            text.AppendLine("Junction "+N(JunctionVolts)+" V; die "+N(Kelvin)+" K held fixed for every probe");
            foreach(var p in Rows) text.AppendLine(p.Output+" / "+p.Parameter+": "+N(p.Derivative)+" "+p.OutputUnit+" per "+p.ParameterUnit+"; normalized elasticity "+(p.Elasticity.HasValue?N(p.Elasticity.Value):"undefined at zero output"));
            text.AppendLine("Each perturbed complete model must satisfy all original constructor/support constraints; boundary probes are refused, not silently clipped. This local constitutive sensitivity is not total network sensitivity: terminal voltage, temperature, loading and dynamics have not been re-solved. Parameter independence is an educational assumption, not a manufacturer covariance model. No uncertainty distribution, Monte Carlo yield, ppm stability, error budget or causal intervention claim is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("parameter,parameter_unit,output,output_unit,selected,minus,plus,lower_output,upper_output,derivative,elasticity\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Parameter,p.ParameterUnit,p.Output,p.OutputUnit,N(p.Selected),N(p.Minus),N(p.Plus),N(p.LowerValue),N(p.UpperValue),N(p.Derivative),p.Elasticity.HasValue?N(p.Elasticity.Value):""));
            return text.ToString();
        }
    }
}
