using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticDerivativeRow
    {
        public string Equation { get; }
        public string Coordinate { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double Centered { get; }
        public double Error => Centered-Analytic;
        public double RelativeError => Math.Abs(Error)/Math.Max(1e-30,Math.Max(Math.Abs(Analytic),Math.Abs(Centered)));
        internal ElectrostaticDerivativeRow(string equation,string coordinate,string unit,double analytic,double centered)
        {
            Equation=equation;
            Coordinate=coordinate;
            Unit=unit;
            Analytic=analytic;
            Centered=centered;
        }
    }
    public sealed class ElectrostaticDerivativeReview
    {
        public IReadOnlyList<ElectrostaticDerivativeRow> Rows { get; }
        public double Step { get; }
        public ElectrostaticDerivativeReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial electrostatic point required for derivative review.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal electrostatic model required.");
            var p=new ElectrostaticInterval(run,component,endpoint).Reconstructed;
            var old=run.Samples[endpoint-1];
            Step=p.Step;
            double v0=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            double[] point={p.Volts,p.Position,p.Velocity,p.AbsorptionVolts,p.Kelvin};
            double[] delta={Math.Max(1e-7,Math.Abs(p.Volts)*1e-5),Math.Max(1e-10,Math.Abs(p.Position)*1e-4),Math.Max(1e-7,Math.Abs(p.Velocity)*1e-5),Math.Max(1e-7,Math.Abs(p.AbsorptionVolts)*1e-5),Math.Max(1e-5,p.Kelvin*1e-6)};
            string[] names={"terminal voltage","position","velocity","absorption voltage","electrode/suspension Kelvin"};
            string[] coordinateUnits={"V","m","m/s","V","K"};
            string[] equations={"terminal current","kinematic residual","force residual","absorption residual","thermal residual"};
            string[] equationUnits={"A","m","N","C","J"};
            double[] Values(double[] a)
            {
                var q=new ElectrostaticConstitutive(m,Step,a[0],v0,a[1],old.State(run.Layout,part,ElectrostaticModel.Position),a[2],old.State(run.Layout,part,ElectrostaticModel.Velocity),a[3],old.State(run.Layout,part,ElectrostaticModel.Absorption),a[4],old.State(run.Layout,part,ElectrostaticModel.Temperature),p.Ambient,p.LoadForce);
                return new[] {q.TerminalAmps,q.KinematicResidual,q.MechanicalResidual,q.AbsorptionResidual,q.ThermalResidual};
            }
            double r=m.AbsorptionResistance(p.Kelvin),c=m.V("absorptionFarads");
            double d=p.Volts-p.AbsorptionVolts,dr=m.V("absorptionOhms")*m.V("absorptionAlpha"),dIdT=-d*dr/(r*r);
            double[,] jacobian={
                {m.Capacitance(p.Position)/Step+1/r+1/m.V("leakOhms"),m.CapacitanceSlope(p.Position)*p.Volts/Step,0,-1/r,dIdT},
                {0,1,-Step,0,0},
                {-m.ForceVoltageSlope(p.Volts,p.Position),m.EffectiveStiffness(p.Volts,p.Position),m.V("mass")/Step+m.TotalDamping,0,0},
                {-Step/r,0,0,c+Step/r,-Step*dIdT},
                {-Step*(2*d/r+2*p.Volts/m.V("leakOhms")),0,-Step*2*m.V("internalDamping")*p.Velocity,Step*2*d/r,m.V("thermalCapacity")+Step*m.V("ambientConductance")+Step*d*d*dr/(r*r)}
            };
            var rows=new List<ElectrostaticDerivativeRow>();
            for(int coordinate=0;coordinate<point.Length;coordinate++)
            {
                var plus=(double[])point.Clone();
                var minus=(double[])point.Clone();
                plus[coordinate]+=delta[coordinate];
                minus[coordinate]-=delta[coordinate];
                if(coordinate==4)
                {
                    m.RequireKelvin(plus[coordinate]);
                    m.RequireKelvin(minus[coordinate]);
                }
                if(coordinate==1)
                {
                    m.RequirePosition(plus[coordinate]);
                    m.RequirePosition(minus[coordinate]);
                }
                if(coordinate==0||coordinate==3)
                {
                    m.RequireVolts(plus[coordinate]);
                    m.RequireVolts(minus[coordinate]);
                }
                if(coordinate==2)
                {
                    m.RequireVelocity(plus[coordinate]);
                    m.RequireVelocity(minus[coordinate]);
                }
                var high=Values(plus);
                var low=Values(minus);
                for(int equation=0;equation<equations.Length;equation++)
                    rows.Add(new ElectrostaticDerivativeRow(equations[equation],names[coordinate],equationUnits[equation]+"/("+coordinateUnits[coordinate]+")",jacobian[equation,coordinate],(high[equation]-low[equation])/(2*delta[coordinate])));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual-point local electrostatic analytic versus centered equation derivatives\n");
            text.AppendLine("Accepted interval "+N(Step)+" s; declared temperature slope of absorption resistance included.");
            foreach(var group in Rows.GroupBy(p=>p.Equation))
                text.AppendLine(group.Key+": maximum relative derivative disagreement "+N(group.Max(p=>p.RelativeError)));
            text.AppendLine("Previous endpoint, chamber, load force and actual interval are held fixed. This is a local residual Jacobian receipt, not a solved network sensitivity, solver convergence proof, manufacturer verification or continuum mechanics check. Near support boundaries centered probes are refused. Relative error near a mathematical zero is ill-conditioned; inspect dimensioned analytic/centered values in CSV.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("equation,coordinate,unit,analytic,centered,error,relative_error\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Equation,p.Coordinate,p.Unit,N(p.Analytic),N(p.Centered),N(p.Error),N(p.RelativeError)));
            return text.ToString();
        }
    }
}
