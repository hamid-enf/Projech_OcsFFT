using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricRelaxationPoint
    {
        public double Seconds { get; }
        public double Hot { get; }
        public double Cold { get; }
        public double SensibleIncrement { get; }
        public double EntropyIncrement { get; }
        internal ThermoelectricRelaxationPoint(double seconds,double hot,double cold,ThermoelectricModel model)
        {
            Seconds=seconds;
            Hot=hot;
            Cold=cold;
            SensibleIncrement=model.V("hotCapacity")*(hot-model.V("initialHotKelvin"))+model.V("coldCapacity")*(cold-model.V("initialColdKelvin"));
            EntropyIncrement=model.V("hotCapacity")*Math.Log(hot/model.V("initialHotKelvin"))+model.V("coldCapacity")*Math.Log(cold/model.V("initialColdKelvin"));
        }
    }
    public sealed class ThermoelectricPassiveRelaxation
    {
        public IReadOnlyList<ThermoelectricRelaxationPoint> Points { get; }
        public double FastEigenvalue { get; }
        public double SlowEigenvalue { get; }
        public ThermoelectricPassiveRelaxation(ThermoelectricModel model,double reservoir,double duration,int count)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            if(model.V("seebeck")!=0||model.V("initialCurrent")!=0||model.V("hotAmbientOffset")!=0||model.V("coldAmbientOffset")!=0) throw new ArgumentException("Exact passive relaxation requires zero alpha/current and equal prescribed reservoir offsets.");
            model.RequireKelvin(reservoir);
            if(!double.IsFinite(duration)||duration<=0||duration>1e6||count<2||count>10001) throw new ArgumentException("Bounded explicit separate relaxation grid required.");
            double ch=model.V("hotCapacity"),cc=model.V("coldCapacity"),k=model.V("conductance");
            double a=-(k+model.V("hotAmbientConductance"))/ch,b=k/ch;
            double c=k/cc,d=-(k+model.V("coldAmbientConductance"))/cc;
            double center=(a+d)*.5;
            double radius=Math.Sqrt((a-d)*(a-d)*.25+b*c);
            FastEigenvalue=center-radius;
            SlowEigenvalue=center+radius;
            double h0=model.V("initialHotKelvin")-reservoir,c0=model.V("initialColdKelvin")-reservoir;
            var points=new List<ThermoelectricRelaxationPoint>();
            for(int index=0;index<count;index++)
            {
                double seconds=duration*index/(count-1);
                double fast=Math.Exp(FastEigenvalue*seconds),slow=Math.Exp(SlowEigenvalue*seconds);
                double diagonal=.5*(fast+slow);
                double divided=radius>1e-14?(slow-fast)/(2*radius):seconds*Math.Exp(center*seconds);
                double hot=reservoir+diagonal*h0+divided*((a-center)*h0+b*c0);
                double cold=reservoir+diagonal*c0+divided*(c*h0+(d-center)*c0);
                points.Add(new ThermoelectricRelaxationPoint(seconds,hot,cold,model));
            }
            Points=points.AsReadOnly();
        }
        public static PhysicalAssemblyDocument EducationalGraph()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit passive two-face analytic comparison fixture: zero Seebeck coefficient, no electrical source, zero initial fields");
            var d=ThermoelectricDesign.Educational(ThermoelectricExperiment.InitialGradient);
            var m=d.Model.With("seebeck",0,evidence).With("initialCurrent",0,evidence);
            return ThermoelectricRecipes.Create(new ThermoelectricDesign(m,d.Experiment,d.Inputs.Export()));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "Separate exact continuous passive two-face relaxation\nFast / slow eigenvalues "+N(FastEigenvalue)+" / "+N(SlowEigenvalue)+" 1/s\nFinal hot/cold "+N(Points.Last().Hot)+" / "+N(Points.Last().Cold)+" K\nThis is an analytic matrix exponential for the explicitly restricted zero-alpha, zero-current, equal constant reservoir case. It is not a runtime substitute for the actual circuit integration and is never automatically used by stamping. Electrical terminal field must be zero with no electrical sources for comparison to a physical graph. An insulated case can retain a zero eigenvalue and a non-reservoir equilibrium. No forced face temperatures, nonlinear Peltier trajectory or commercial cooling curve is inferred.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,analytic_hot_K,analytic_cold_K,sensible_increment_J,entropy_increment_JpK\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Hot),N(p.Cold),N(p.SensibleIncrement),N(p.EntropyIncrement)));
            return text.ToString();
        }
    }
    public sealed class ThermoelectricRelaxationComparison
    {
        public int Endpoints { get; }
        public double MaximumHotError { get; }
        public double MaximumColdError { get; }
        public ThermoelectricRelaxationComparison(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual passive relaxation receipts required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent two-face module required.");
            if(part.Environment.Timeline!=null||part.Environment.Before!=part.Environment.During||run.Document.Components.Any(p=>p.Primitive==AssemblyPrimitive.VoltageDriver)) throw new ArgumentException("Constant reservoir and source-free actual graph required.");
            if(run.Document.Components.Any(p=>p.Id!=component&&(p.Primitive!=AssemblyPrimitive.Resistor&&p.Primitive!=AssemblyPrimitive.Capacitor))) throw new ArgumentException("Comparison permits only this module and passive electrical resistors/capacitors; hidden energized devices are refused.");
            if(run.Document.Nodes.Any(n=>n.InitialVolts!=0)) throw new ArgumentException("Zero initial electrical fields required; no ignored electrical leakage heating.");
            double hot=0,cold=0;
            for(int index=0;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                if(point.Seconds==0) continue;
                var analytic=new ThermoelectricPassiveRelaxation(m,part.Environment.Before,point.Seconds,2).Points[1];
                hot=Math.Max(hot,Math.Abs(point.State(run.Layout,part,ThermoelectricModel.Hot)-analytic.Hot));
                cold=Math.Max(cold,Math.Abs(point.State(run.Layout,part,ThermoelectricModel.Cold)-analytic.Cold));
            }
            Endpoints=run.Samples.Count-1;
            MaximumHotError=hot;
            MaximumColdError=cold;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "Retained actual passive relaxation versus exact restricted continuous law\nNoninitial endpoints "+Endpoints+"\nMaximum hot/cold absolute difference "+N(MaximumHotError)+" / "+N(MaximumColdError)+" K\nThis review launches no integrator. Differences include actual integration truncation and residual effects; no automatic tolerance, pass status, asymptotic order or measured material validation is assigned.";
        }
    }
}
