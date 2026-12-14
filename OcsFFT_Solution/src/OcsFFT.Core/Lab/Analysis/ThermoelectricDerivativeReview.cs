using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricDerivativeRow
    {
        public string Equation { get; }
        public string Coordinate { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double CentralDifference { get; }
        public double Residual => CentralDifference-Analytic;
        internal ThermoelectricDerivativeRow(string equation,string coordinate,string unit,double analytic,double central)
        {
            Equation=equation;
            Coordinate=coordinate;
            Unit=unit;
            Analytic=analytic;
            CentralDifference=central;
        }
    }
    public sealed class ThermoelectricDerivativeReview
    {
        public IReadOnlyList<ThermoelectricDerivativeRow> Rows { get; }
        public double CurrentPerturbation { get; }
        public double KelvinPerturbation { get; }
        public ThermoelectricDerivativeReview(PhysicalAssemblyRun run,string component,int endpoint,double ampsDelta,double kelvinDelta)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained endpoint required.");
            if(!double.IsFinite(ampsDelta)||!double.IsFinite(kelvinDelta)||ampsDelta<1e-8||ampsDelta>.1||kelvinDelta<1e-6||kelvinDelta>1) throw new ArgumentException("Explicit bounded positive derivative perturbations required.");
            CurrentPerturbation=ampsDelta;
            KelvinPerturbation=kelvinDelta;
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent module required.");
            var point=run.Samples[endpoint];
            double hot=point.State(run.Layout,part,ThermoelectricModel.Hot),cold=point.State(run.Layout,part,ThermoelectricModel.Cold),amps=point.State(run.Layout,part,ThermoelectricModel.Current);
            double volts=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
            foreach(double temperature in new[] {hot-kelvinDelta,hot+kelvinDelta,cold-kelvinDelta,cold+kelvinDelta}) m.RequireKelvin(temperature);
            if(Math.Abs(amps)+ampsDelta>m.V("maximumAmps")) throw new ArgumentException("Current perturbation leaves support; no one-sided substitution.");
            double chamber=part.Environment.At(point.Seconds);
            double[] Drive(double i,double h,double c)
            {
                double r=m.Resistance(h,c),alpha=m.V("seebeck");
                double heat=r*i*i+volts*volts/m.V("leakOhms");
                double conduction=m.V("conductance")*(h-c);
                return new[] {
                    volts-alpha*(h-c)-r*i,
                    alpha*h*i+.5*heat-conduction-m.V("hotAmbientConductance")*(h-chamber-m.V("hotAmbientOffset")),
                    -alpha*c*i+.5*heat+conduction-m.V("coldAmbientConductance")*(c-chamber-m.V("coldAmbientOffset"))
                };
            }
            var analytic=new ThermoelectricLocalReview(run,component,endpoint);
            double[,] expected={
                {analytic.ElectricalCurrent,analytic.ElectricalHot,analytic.ElectricalCold},
                {analytic.HotCurrent,analytic.HotHot,analytic.HotCold},
                {analytic.ColdCurrent,analytic.ColdHot,analytic.ColdCold}
            };
            var rows=new List<ThermoelectricDerivativeRow>();
            string[] equations={"electrical branch drive","hot face drive","cold face drive"};
            string[] coordinates={"branch A","hot K","cold K"};
            for(int coordinate=0;coordinate<3;coordinate++)
            {
                double delta=coordinate==0?ampsDelta:kelvinDelta;
                var plus=Drive(amps+(coordinate==0?delta:0),hot+(coordinate==1?delta:0),cold+(coordinate==2?delta:0));
                var minus=Drive(amps-(coordinate==0?delta:0),hot-(coordinate==1?delta:0),cold-(coordinate==2?delta:0));
                for(int equation=0;equation<3;equation++)
                {
                    string unit=(equation==0?"V":"W")+"/"+(coordinate==0?"A":"K");
                    rows.Add(new ThermoelectricDerivativeRow(equations[equation],coordinates[coordinate],unit,expected[equation,coordinate],(plus[equation]-minus[equation])/(2*delta)));
                }
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent local drive derivative comparison\n");
            text.AppendLine("Explicit current / temperature perturbation "+N(CurrentPerturbation)+" A / "+N(KelvinPerturbation)+" K");
            foreach(var p in Rows) text.AppendLine(p.Equation+" by "+p.Coordinate+" ["+p.Unit+"] | analytic "+N(p.Analytic)+" | central "+N(p.CentralDifference)+" | residual "+N(p.Residual));
            text.AppendLine("Separate local algebraic evaluations hold terminal voltage and chamber fixed and do not invoke the constitutive stamp or solver. The analytic matrix and independently reconstructed drive functions share declared coefficients but not their derivative implementation. No automatic pass threshold, relative error near zero or dynamic stability claim is inferred. Unsupported perturbations are refused rather than silently clipped.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("equation,coordinate,unit,analytic,central_difference,residual\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Equation,p.Coordinate,p.Unit,N(p.Analytic),N(p.CentralDifference),N(p.Residual)));
            return text.ToString();
        }
    }
}
