using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticSensitivityRow
    {
        public string Coefficient { get; }
        public string CoefficientUnit { get; }
        public string Quantity { get; }
        public string QuantityUnit { get; }
        public double Nominal { get; }
        public double Delta { get; }
        public double Derivative { get; }
        public double Elasticity { get; }
        internal ElectrostaticSensitivityRow(string coefficient,string coefficientUnit,string quantity,string quantityUnit,double nominal,double delta,double derivative,double elasticity)
        {
            Coefficient=coefficient;
            CoefficientUnit=coefficientUnit;
            Quantity=quantity;
            QuantityUnit=quantityUnit;
            Nominal=nominal;
            Delta=delta;
            Derivative=derivative;
            Elasticity=elasticity;
        }
    }
    public sealed class ElectrostaticSensitivityReview
    {
        public IReadOnlyList<ElectrostaticSensitivityRow> Rows { get; }
        public ElectrostaticSensitivityReview(PhysicalAssemblyRun run,string component,int endpoint,IEnumerable<string> coefficients)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count||coefficients==null) throw new ArgumentException("Actual noninitial point and explicit coefficient inventory required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal electrostatic model required.");
            var p=new ElectrostaticInterval(run,component,endpoint).Reconstructed;
            var old=run.Samples[endpoint-1];
            var keys=coefficients.Take(65).ToArray();
            if(keys.Length<1||keys.Length>64||keys.Distinct().Count()!=keys.Length) throw new ArgumentException("Bounded distinct requested coefficient names required.");
            string[] names={"terminal current","electric force","spring force","field store","kinetic store","spring store","internal heat","force residual","dielectric residual","thermal residual"};
            string[] units={"A","N","N","J","J","J","W","N","C","J"};
            double[] Values(ElectrostaticModel model)
            {
                var q=new ElectrostaticConstitutive(model,p.Step,p.Volts,old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")],p.Position,old.State(run.Layout,part,ElectrostaticModel.Position),p.Velocity,old.State(run.Layout,part,ElectrostaticModel.Velocity),p.AbsorptionVolts,old.State(run.Layout,part,ElectrostaticModel.Absorption),p.Kelvin,old.State(run.Layout,part,ElectrostaticModel.Temperature),p.Ambient,p.LoadForce);
                return new[] {q.TerminalAmps,q.ElectricForce,q.SpringForce,q.FieldEnergy,q.KineticEnergy,q.PotentialEnergy,q.Heat,q.MechanicalResidual,q.AbsorptionResidual,q.ThermalResidual};
            }
            var nominal=Values(m);
            var evidence=new Provenance(SourceKind.UserDefined,"Local symmetric electrostatic parameter derivative probe only; never adopted into retained graph");
            var rows=new List<ElectrostaticSensitivityRow>();
            foreach(string key in keys)
            {
                var rule=ElectrostaticModel.Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Unknown electrostatic sensitivity coefficient: "+key);
                double value=m.V(key);
                double delta=Math.Max(Math.Abs(value)*1e-4,1e-14);
                var high=Values(m.With(key,value+delta,evidence));
                var low=Values(m.With(key,value-delta,evidence));
                for(int i=0;i<names.Length;i++)
                {
                    double derivative=(high[i]-low[i])/(2*delta);
                    double elasticity=Math.Abs(nominal[i])>1e-30?derivative*value/nominal[i]:double.NaN;
                    rows.Add(new ElectrostaticSensitivityRow(key,rule.Unit,names[i],units[i],nominal[i],delta,derivative,elasticity));
                }
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Fixed-endpoint electrostatic parameter partial derivatives; retained graph unchanged\n");
            foreach(var group in Rows.GroupBy(p=>p.Coefficient))
            {
                var p=group.First();
                text.AppendLine(group.Key+" symmetric perturbation "+N(p.Delta)+" "+p.CoefficientUnit+"; terminal-current partial "+N(p.Derivative)+" A/("+p.CoefficientUnit+")");
            }
            text.AppendLine("All solved fields, mechanical coordinates, previous endpoint, external force/chamber and interval are fixed. Each derivative changes only one independent declared coefficient. These are partial constitutive sensitivities, not total circuit response, tolerance statistics, uncertainty propagation or manufacturing predictions. Invalid perturbed models are refused through the same model constructor; zero-bound coefficients cannot be symmetrically probed here. Elasticity is undefined and exported as NaN when its nominal quantity is zero. No edited graph, replacement trajectory or solver call is created.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("coefficient,coefficient_unit,quantity,quantity_unit,nominal,symmetric_delta,partial_derivative,elasticity\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Coefficient,p.CoefficientUnit,p.Quantity,p.QuantityUnit,N(p.Nominal),N(p.Delta),N(p.Derivative),N(p.Elasticity)));
            return text.ToString();
        }
    }
}
