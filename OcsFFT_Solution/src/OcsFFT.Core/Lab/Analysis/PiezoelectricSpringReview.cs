using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PiezoelectricSpringPoint
    {
        public double Position { get; }
        public double Force { get; }
        public double Energy { get; }
        public double Slope { get; }
        public double EnergyDerivative { get; }
        public double ForceDerivative { get; }
        public double ForceError => EnergyDerivative-Force;
        public double StiffnessError => ForceDerivative-Slope;
        public double ShortCircuitHertz { get; }
        public double OpenCircuitFrozenAbsorptionHertz { get; }
        internal PiezoelectricSpringPoint(PiezoelectricModel m,double x)
        {
            m.RequirePosition(x);
            double margin=m.V("maximumPosition")-Math.Abs(x);
            if(margin<=0) throw new ArgumentException("Interior displacement required for centered spring-law probes.");
            Position=x;
            Force=m.SpringForce(x);
            Energy=m.SpringEnergy(x);
            Slope=m.SpringSlope(x);
            double dx=Math.Min(margin*.2,Math.Max(1e-10,m.V("maximumPosition")*1e-4));
            EnergyDerivative=(m.SpringEnergy(x+dx)-m.SpringEnergy(x-dx))/(2*dx);
            ForceDerivative=(m.SpringForce(x+dx)-m.SpringForce(x-dx))/(2*dx);
            ShortCircuitHertz=Math.Sqrt(Slope/m.V("mass"))/(2*Math.PI);
            double theta=m.V("coupling");
            OpenCircuitFrozenAbsorptionHertz=Math.Sqrt((Slope+theta*theta/m.V("clampedFarads"))/m.V("mass"))/(2*Math.PI);
        }
    }
    public sealed class PiezoelectricSpringReview
    {
        public IReadOnlyList<PiezoelectricSpringPoint> Points { get; }
        public PiezoelectricSpringReview(PiezoelectricModel model,IEnumerable<double> positions)
        {
            if(model==null||positions==null) throw new ArgumentNullException();
            var values=positions.Take(1001).ToArray();
            if(values.Length<2||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit spring coordinates required.");
            Points=Array.AsReadOnly(values.Select(x=>new PiezoelectricSpringPoint(model,x)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared convex piezo suspension energy/force/tangent inventory\n");
            text.AppendLine("Maximum dU/dx-force difference "+N(Points.Max(p=>Math.Abs(p.ForceError)))+" N; maximum dForce/dx-tangent difference "+N(Points.Max(p=>Math.Abs(p.StiffnessError)))+" N/m");
            text.AppendLine("Minimum tangent stiffness "+N(Points.Min(p=>p.Slope))+" N/m");
            text.AppendLine("Positive linear stiffness and nonnegative cubic coefficient make spring energy convex, so endpoint-force work minus stored-energy change is a numerical nonnegative BE defect apart from subtraction roundoff. Reference short/open circuit frequencies are local ideal boundary approximations, not actual loaded network poles, an acoustic spectrum or a finite-element mode shape. Geometry, thickness, poling, fatigue and manufacturer constants are not derived from this declared suspension law.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("position_m,force_N,spring_energy_J,tangent_N_m,dEnergy_dx_N,dForce_dx_N_m,force_error_N,stiffness_error_N_m,short_circuit_Hz,open_frozen_absorption_Hz\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Position),N(p.Force),N(p.Energy),N(p.Slope),N(p.EnergyDerivative),N(p.ForceDerivative),N(p.ForceError),N(p.StiffnessError),N(p.ShortCircuitHertz),N(p.OpenCircuitFrozenAbsorptionHertz)));
            return text.ToString();
        }
    }
}
