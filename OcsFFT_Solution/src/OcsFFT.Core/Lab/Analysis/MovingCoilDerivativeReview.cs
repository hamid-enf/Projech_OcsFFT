using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilDerivativeRow
    {
        public string Equation { get; }
        public string Coordinate { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double Central { get; }
        public double Residual => Central-Analytic;
        internal MovingCoilDerivativeRow(string equation,string coordinate,string unit,double analytic,double central)
        {
            Equation=equation;
            Coordinate=coordinate;
            Unit=unit;
            Analytic=analytic;
            Central=central;
        }
    }
    public sealed class MovingCoilDerivativeReview
    {
        public IReadOnlyList<MovingCoilDerivativeRow> Rows { get; }
        public MovingCoilDerivativeReview(PhysicalAssemblyRun run,string component,int endpoint,double relativeDelta)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained moving-coil endpoint required.");
            if(!double.IsFinite(relativeDelta)||relativeDelta<1e-7||relativeDelta>.01) throw new ArgumentException("Explicit relative perturbation 1e-7 through .01 required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving coil required.");
            var p=run.Samples[endpoint];
            var state=new[] {p.State(run.Layout,part,MovingCoilModel.Current),p.State(run.Layout,part,MovingCoilModel.Position),p.State(run.Layout,part,MovingCoilModel.Velocity),p.State(run.Layout,part,MovingCoilModel.Temperature),p.State(run.Layout,part,MovingCoilModel.Pressure)};
            double volts=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],ambient=part.Environment.At(p.Seconds);
            double[] scales={1,.001,1,300,100};
            double[] lower={-m.V("maximumAmps"),-m.V("maximumPosition"),-m.V("maximumVelocity"),m.V("minimumKelvin"),-m.V("maximumPressure")};
            double[] upper={m.V("maximumAmps"),m.V("maximumPosition"),m.V("maximumVelocity"),m.V("maximumKelvin"),m.V("maximumPressure")};
            double[] Drive(double[] s)
            {
                double i=s[0],x=s[1],u=s[2],t=s[3],pressure=s[4];
                double bl=m.Factor(x),r=m.Resistance(t);
                return new[] {
                    volts-r*i-bl*u,
                    bl*i-m.SpringForce(x)-(m.V("suspensionDamping")+m.V("acousticDamping"))*u-m.V("pistonArea")*pressure,
                    r*i*i+volts*volts/m.V("leakOhms")+m.V("suspensionDamping")*u*u-m.V("ambientConductance")*(t-ambient),
                    m.V("pistonArea")*u-pressure/m.V("ventOhms")
                };
            }
            var local=new MovingCoilLocalReview(run,component,endpoint);
            double[,] analytic={
                {local.ElectricalCurrent,local.ElectricalPosition,local.ElectricalVelocity,local.ElectricalKelvin,0},
                {local.ForceCurrent,local.ForcePosition,local.ForceVelocity,0,-m.V("pistonArea")},
                {local.HeatCurrent,0,local.HeatVelocity,local.HeatKelvin,0},
                {0,0,m.V("pistonArea"),0,-1/m.V("ventOhms")}
            };
            string[] equations={"electrical drive","mechanical drive","thermal drive","cavity flow drive"};
            string[] equationUnits={"V","N","W","m3/s"};
            string[] coordinates={"I","x","u","T","pressure"};
            string[] units={"A","m","m/s","K","Pa"};
            var rows=new List<MovingCoilDerivativeRow>();
            for(int coordinate=0;coordinate<5;coordinate++)
            {
                double delta=scales[coordinate]*relativeDelta;
                var plus=(double[])state.Clone();
                var minus=(double[])state.Clone();
                plus[coordinate]+=delta;
                minus[coordinate]-=delta;
                if(plus[coordinate]>upper[coordinate]||minus[coordinate]<lower[coordinate]) throw new ArgumentException("Symmetric derivative perturbation leaves support; clipping is refused.");
                var high=Drive(plus);
                var low=Drive(minus);
                for(int equation=0;equation<4;equation++) rows.Add(new MovingCoilDerivativeRow(equations[equation],coordinates[coordinate],equationUnits[equation]+" per "+units[coordinate],analytic[equation,coordinate],(high[equation]-low[equation])/(2*delta)));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate local analytic-versus-central drive derivatives\n");
            foreach(var p in Rows) text.AppendLine(p.Equation+" by "+p.Coordinate+" ["+p.Unit+"] | analytic / central / residual "+N(p.Analytic)+" / "+N(p.Central)+" / "+N(p.Residual));
            text.AppendLine("Voltage and chamber are frozen. Perturbed local drive evaluations do not invoke the stamp or launch an integrator. Analytic coefficients and finite differences share the declared physical scalar model, so this is a derivative implementation diagnostic, not independent experimental evidence. Units differ across rows and no mixed-unit aggregate pass threshold is invented. Zero entries remain explicit rather than omitted.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("equation,coordinate,unit,analytic,central,residual\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Equation,p.Coordinate,p.Unit,N(p.Analytic),N(p.Central),N(p.Residual)));
            return text.ToString();
        }
    }
}
