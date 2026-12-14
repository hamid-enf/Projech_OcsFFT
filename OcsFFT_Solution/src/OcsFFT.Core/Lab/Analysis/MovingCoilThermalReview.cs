using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilThermalRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double Joule { get; }
        public double Insulation { get; }
        public double Suspension { get; }
        public double Export { get; }
        public double Increment { get; }
        public double Residual { get; }
        public double EntropyGeneration { get; }
        public double EntropyIncrement { get; }
        public double EntropyExport { get; }
        public double EntropyDefect { get; }
        public double EntropyResidual => EntropyIncrement+EntropyExport-Step*EntropyGeneration-EntropyDefect;
        internal MovingCoilThermalRow(MovingCoilModel m,double seconds,double dt,double kelvin,double oldKelvin,double ambient,double volts,double amps,double velocity)
        {
            Seconds=seconds;
            Step=dt;
            Kelvin=kelvin;
            Ambient=ambient;
            double r=m.V("resistance")*(1+m.V("resistanceAlpha")*(kelvin-m.V("referenceKelvin")));
            Joule=r*amps*amps;
            Insulation=volts*volts/m.V("leakOhms");
            Suspension=m.V("suspensionDamping")*velocity*velocity;
            Export=m.V("ambientConductance")*(kelvin-ambient);
            Increment=m.V("thermalCapacity")*(kelvin-oldKelvin);
            Residual=Increment-dt*(Joule+Insulation+Suspension-Export);
            EntropyGeneration=(Joule+Insulation+Suspension)/kelvin+m.V("ambientConductance")*(kelvin-ambient)*(kelvin-ambient)/(kelvin*ambient);
            EntropyIncrement=m.V("thermalCapacity")*Math.Log(kelvin/oldKelvin);
            EntropyExport=dt*Export/ambient;
            EntropyDefect=EntropyIncrement-Increment/kelvin;
        }
    }
    public sealed class MovingCoilThermalReview
    {
        public IReadOnlyList<MovingCoilThermalRow> Rows { get; }
        public MovingCoilThermalReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual noninitial moving-coil trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving coil required.");
            var rows=new List<MovingCoilThermalRow>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var p=run.Samples[index];
                var old=run.Samples[index-1];
                rows.Add(new MovingCoilThermalRow(m,p.Seconds,p.Seconds-old.Seconds,p.State(run.Layout,part,MovingCoilModel.Temperature),old.State(run.Layout,part,MovingCoilModel.Temperature),part.Environment.At((p.Seconds+old.Seconds)*.5),
                    p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],p.State(run.Layout,part,MovingCoilModel.Current),p.State(run.Layout,part,MovingCoilModel.Velocity)));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual coil sensible heat and entropy\n");
            text.AppendLine("Joule / insulation / suspension dissipated work "+N(Rows.Sum(p=>p.Step*p.Joule))+" / "+N(Rows.Sum(p=>p.Step*p.Insulation))+" / "+N(Rows.Sum(p=>p.Step*p.Suspension))+" J");
            text.AppendLine("Sensible increment / signed chamber export "+N(Rows.Sum(p=>p.Increment))+" / "+N(Rows.Sum(p=>p.Step*p.Export))+" J; thermal residual "+N(Rows.Sum(p=>p.Residual))+" J");
            text.AppendLine("Coil/contact entropy generated "+N(Rows.Sum(p=>p.Step*p.EntropyGeneration))+" J/K; entropy increment / export / method defect "+N(Rows.Sum(p=>p.EntropyIncrement))+" / "+N(Rows.Sum(p=>p.EntropyExport))+" / "+N(Rows.Sum(p=>p.EntropyDefect))+" J/K");
            text.AppendLine("Entropy residual "+N(Rows.Sum(p=>p.EntropyResidual))+" J/K; maximum identity entropy residual - thermal residual/T "+N(Rows.Max(p=>Math.Abs(p.EntropyResidual-p.Residual/p.Kelvin)))+" J/K");
            text.AppendLine("Acoustic radiation and cavity vent are external mechanical/acoustic energy exports, not deposited in the coil. Their environmental entropy is not modelled here and is not silently zero-certified. Numerical field/suspension/inertia/pressure defects are not heat. This is one lumped coil temperature, not a spatial hot-spot, voice-coil adhesive or failure model.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,coil_K,ambient_K,joule_W,insulation_W,suspension_W,ambient_export_W,sensible_increment_J,thermal_residual_J,entropy_generation_WpK,entropy_increment_JpK,entropy_export_JpK,entropy_method_defect_JpK,entropy_residual_JpK\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.Kelvin),N(p.Ambient),N(p.Joule),N(p.Insulation),N(p.Suspension),N(p.Export),N(p.Increment),N(p.Residual),N(p.EntropyGeneration),N(p.EntropyIncrement),N(p.EntropyExport),N(p.EntropyDefect),N(p.EntropyResidual)));
            return text.ToString();
        }
    }
}
