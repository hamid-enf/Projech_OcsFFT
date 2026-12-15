using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellIndependentRow
    {
        public double Seconds { get; }
        public double PinResidual { get; }
        public double Kcl { get; }
        public double ChargeResidual { get; }
        public double FastResidual { get; }
        public double SlowResidual { get; }
        public double ThermalResidual { get; }
        public double Closure { get; }
        public double ResidualIdentity { get; }
        public double ChemicalDefect { get; }
        public double PhysicalHeat { get; }
        internal ElectrochemicalCellIndependentRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Seconds=p.Seconds;
            double dt=p.Seconds-old.Seconds;
            double S(PhysicalAssemblySnapshot sample,string key) => sample.State(run.Layout,part,key);
            double s=S(p,ElectrochemicalCellModel.Charge),os=S(old,ElectrochemicalCellModel.Charge);
            double f=S(p,ElectrochemicalCellModel.Fast),of=S(old,ElectrochemicalCellModel.Fast);
            double z=S(p,ElectrochemicalCellModel.Slow),oz=S(old,ElectrochemicalCellModel.Slow);
            double t=S(p,ElectrochemicalCellModel.Temperature),ot=S(old,ElectrochemicalCellModel.Temperature);
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            double ocv=m.V("baseVolts")+m.V("slopeVolts")*s+m.V("plateauVolts")*Math.Tanh((s-.5)/m.V("plateauWidth"));
            double resistance=m.V("seriesOhms")*(1+m.V("seriesAlpha")*(t-m.V("referenceKelvin")));
            double i=(ocv-f-z-v)/resistance;
            double cap=m.V("pinFarads")*(v-ov)/dt,leak=v/m.V("pinLeakOhms");
            PinResidual=p.TerminalCurrents[component+":P"]+i-cap-leak;
            Kcl=p.TerminalCurrents[component+":P"]+p.TerminalCurrents[component+":N"];
            ChargeResidual=m.V("capacityCoulombs")*(s-os)+dt*i;
            FastResidual=m.V("fastFarads")*(f-of)-dt*(i-f/m.V("fastOhms"));
            SlowResidual=m.V("slowFarads")*(z-oz)-dt*(i-z/m.V("slowOhms"));
            double E(double fraction)
            {
                double w=m.V("plateauWidth");
                double Log(double x)
                {
                    double a=Math.Abs(x);
                    return a+Math.Log(1+Math.Exp(-2*a))-Math.Log(2);
                }
                return m.V("capacityCoulombs")*(m.V("baseVolts")*fraction+.5*m.V("slopeVolts")*fraction*fraction+m.V("plateauVolts")*w*(Log((fraction-.5)/w)-Log(-.5/w)));
            }
            double chemical=E(s)-E(os);
            ChemicalDefect=m.V("capacityCoulombs")*ocv*(s-os)-chemical;
            double pol=.5*m.V("fastFarads")*(f*f-of*of)+.5*m.V("slowFarads")*(z*z-oz*oz);
            double polDefect=.5*m.V("fastFarads")*(f-of)*(f-of)+.5*m.V("slowFarads")*(z-oz)*(z-oz);
            double pin=.5*m.V("pinFarads")*(v*v-ov*ov),pinDefect=.5*m.V("pinFarads")*(v-ov)*(v-ov);
            PhysicalHeat=resistance*i*i+f*f/m.V("fastOhms")+z*z/m.V("slowOhms")+v*leak;
            double thermal=m.V("thermalCapacity")*(t-ot),ambient=dt*m.V("ambientConductance")*(t-part.Environment.At((p.Seconds+old.Seconds)*.5));
            ThermalResidual=thermal-dt*PhysicalHeat+ambient;
            double work=dt*ElectrochemicalCellModel.Pins.Sum(pinId=>p.NodeVolts[part.Node(pinId)]*p.TerminalCurrents[component+":"+pinId]);
            Closure=work-chemical-pol-pin-thermal-ambient-ChemicalDefect-polDefect-pinDefect;
            ResidualIdentity=Closure+ocv*ChargeResidual+f*FastResidual+z*SlowResidual+ThermalResidual;
        }
    }
    public sealed class ElectrochemicalCellIndependentReview
    {
        public IReadOnlyList<ElectrochemicalCellIndependentRow> Rows { get; }
        public ElectrochemicalCellIndependentReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual noninitial cell receipts required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrochemicalCellIndependentRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent finite-charge two-polarization cell equations\n");
            text.AppendLine("Maximum pin reconstruction / KCL "+N(Rows.Max(p=>Math.Abs(p.PinResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.Kcl)))+" A");
            text.AppendLine("Maximum charge / fast / slow residuals "+N(Rows.Max(p=>Math.Abs(p.ChargeResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.FastResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.SlowResidual)))+" C");
            text.AppendLine("Maximum thermal / residual-work identity "+N(Rows.Max(p=>Math.Abs(p.ThermalResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.ResidualIdentity)))+" J");
            text.AppendLine("Minimum chemical BE defect "+N(Rows.Min(p=>p.ChemicalDefect))+" J; minimum physical heat "+N(Rows.Min(p=>p.PhysicalHeat))+" W");
            text.AppendLine("No constitutive evaluator or model energy helper is invoked. Chemical potential and its integral are independently reconstructed. A monotone OCV makes chemical energy convex in remaining charge; small negative differences from subtraction roundoff are not clipped into heaters. This is an accounting review, not a validation of chemistry, BMS behavior, cycle efficiency, capacity fade, thermal safety or numerical convergence.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,pin_residual_A,KCL_A,charge_residual_C,fast_residual_C,slow_residual_C,thermal_residual_J,closure_J,residual_identity_J,chemical_BE_J,physical_heat_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.PinResidual),N(p.Kcl),N(p.ChargeResidual),N(p.FastResidual),N(p.SlowResidual),N(p.ThermalResidual),N(p.Closure),N(p.ResidualIdentity),N(p.ChemicalDefect),N(p.PhysicalHeat)));
            return text.ToString();
        }
    }
}
