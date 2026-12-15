using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellSensitivityRow
    {
        public string Parameter { get; }
        public string ParameterUnit { get; }
        public string Output { get; }
        public string OutputUnit { get; }
        public double Selected { get; }
        public double Probe { get; }
        public double Minus { get; }
        public double Plus { get; }
        public double Derivative => (Plus-Minus)/(2*Probe);
        internal ElectrochemicalCellSensitivityRow(string parameter,string parameterUnit,string output,string outputUnit,double selected,double probe,double minus,double plus)
        {
            Parameter=parameter;
            ParameterUnit=parameterUnit;
            Output=output;
            OutputUnit=outputUnit;
            Selected=selected;
            Probe=probe;
            Minus=minus;
            Plus=plus;
        }
    }
    public sealed class ElectrochemicalCellSensitivityReview
    {
        public IReadOnlyList<ElectrochemicalCellSensitivityRow> Rows { get; }
        public ElectrochemicalCellSnapshotReview Point { get; }
        public ElectrochemicalCellSensitivityReview(PhysicalAssemblyRun run,string component,int endpoint,IEnumerable<string> keys,double relativeProbe=.001)
        {
            if(run==null||keys==null||!double.IsFinite(relativeProbe)||relativeProbe<=0||relativeProbe>.1) throw new ArgumentException("Actual point and explicit bounded positive parameter-probe fraction required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            Point=new ElectrochemicalCellSnapshotReview(run,component,endpoint);
            var parameters=keys.Take(29).ToArray();
            if(parameters.Length<1||parameters.Length>28||parameters.Distinct(StringComparer.Ordinal).Count()!=parameters.Length) throw new ArgumentException("Bounded distinct actual coefficient keys required.");
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit fixed-state local cell parameter perturbation; no circuit rerun, chemistry calibration or causal total sensitivity");
            var rows=new List<ElectrochemicalCellSensitivityRow>();
            foreach(string key in parameters)
            {
                var rule=ElectrochemicalCellModel.Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing cell coefficient required.");
                double selected=m.V(key),probe=Math.Max(Math.Abs(selected)*relativeProbe,1e-14);
                var minus=m.With(key,selected-probe,evidence);
                var plus=m.With(key,selected+probe,evidence);
                foreach(var candidate in new[] {minus,plus})
                {
                    candidate.RequireFraction(Point.Fraction);
                    candidate.RequireKelvin(Point.Kelvin);
                    candidate.RequirePolarization(Point.Fast);
                    candidate.RequirePolarization(Point.Slow);
                }
                void Add(string output,string unit,Func<ElectrochemicalCellModel,double> evaluate)
                    => rows.Add(new ElectrochemicalCellSensitivityRow(key,rule.Unit,output,unit,selected,probe,evaluate(minus),evaluate(plus)));
                Add("OCV","V",model=>model.OpenCircuitVolts(Point.Fraction));
                Add("chemical inventory","J",model=>model.ChemicalEnergy(Point.Fraction));
                Add("remaining charge","C",model=>model.V("capacityCoulombs")*Point.Fraction);
                Add("delivered current","A",model=>model.DeliveredAmps(Point.Volts,Point.Fraction,Point.Fast,Point.Slow,Point.Kelvin));
                Add("polarization inventory","J",model=>model.PolarizationEnergy(Point.Fast,Point.Slow));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Fixed actual-state cell parameter sensitivities\n");
            foreach(var p in Rows) text.AppendLine(p.Output+" / "+p.Parameter+" = "+N(p.Derivative)+" "+p.OutputUnit+" per "+p.ParameterUnit+"; coefficient probe "+N(p.Probe));
            text.AppendLine("Every perturbed complete model must satisfy original constructor and actual-point support; boundary probes are refused rather than clipped. Actual voltage, remaining fraction, polarization and Kelvin are held fixed, so changed inventory is a hypothetical parameter projection, not energy created in an installed running cell. No external network re-solve, uncertainty distribution, covariance, measured tolerance, chemistry identification or total trajectory sensitivity is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("parameter,parameter_unit,output,output_unit,selected,probe,minus_output,plus_output,derivative\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Parameter,p.ParameterUnit,p.Output,p.OutputUnit,N(p.Selected),N(p.Probe),N(p.Minus),N(p.Plus),N(p.Derivative)));
            return text.ToString();
        }
    }
}
