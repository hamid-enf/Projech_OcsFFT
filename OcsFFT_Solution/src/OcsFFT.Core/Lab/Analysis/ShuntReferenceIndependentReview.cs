using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceIndependentRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double PinResidual { get; }
        public double PinKcl { get; }
        public double JunctionResidual { get; }
        public double ThermalResidual { get; }
        public double EnergyResidual { get; }
        public double ResidualIdentity { get; }
        public double ChargeDefect { get; }
        public double ConductivePower { get; }
        public double ActualReferenceVolts { get; }
        public double Knee { get; }
        internal ShuntReferenceIndependentRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent avalanche reference required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Seconds=p.Seconds;
            Step=p.Seconds-old.Seconds;
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            double j=p.State(run.Layout,part,ShuntReferenceModel.Junction),oj=old.State(run.Layout,part,ShuntReferenceModel.Junction);
            double t=p.State(run.Layout,part,ShuntReferenceModel.Temperature),ot=old.State(run.Layout,part,ShuntReferenceModel.Temperature);
            ActualReferenceVolts=v;
            Knee=m.V("kneeVolts")+m.V("kneeSlope")*(t-m.V("referenceKelvin"));
            double leadR=m.V("leadOhms")*(1+m.V("leadAlpha")*(t-m.V("referenceKelvin")));
            double lead=(v-j)/leadR,over=Math.Max(0,j-Knee);
            double avalanche=m.V("avalancheSiemens")*over*over/(over+m.V("kneeRounding"));
            double vt=8.617333262145e-5*m.V("ideality")*t;
            double forward=j<0?-m.V("forwardAmps")*(Math.Exp(-j/vt)-1):0;
            double conductive=avalanche+forward+j/m.V("junctionLeakOhms");
            double Q(double voltage)
            {
                if(voltage<=0) return m.V("zeroFarads")*voltage;
                double root=Math.Sqrt(1+voltage/m.V("builtInVolts"));
                return 2*m.V("zeroFarads")*voltage/(root+1);
            }
            double E(double voltage)
            {
                if(voltage<=0) return .5*m.V("zeroFarads")*voltage*voltage;
                double u=(voltage/m.V("builtInVolts"))/(Math.Sqrt(1+voltage/m.V("builtInVolts"))+1);
                return 2*m.V("zeroFarads")*m.V("builtInVolts")*m.V("builtInVolts")*u*u*(1+u/3);
            }
            double dq=Q(j)-Q(oj),junctionIncrement=E(j)-E(oj);
            double pinCap=m.V("pinFarads")*(v-ov)/Step,pinLeak=v/m.V("pinLeakOhms");
            PinResidual=p.TerminalCurrents[component+":P"]-lead-pinCap-pinLeak;
            PinKcl=p.TerminalCurrents[component+":P"]+p.TerminalCurrents[component+":N"];
            JunctionResidual=lead-conductive-dq/Step;
            ConductivePower=j*conductive;
            double heat=(v-j)*lead+j*conductive+v*pinLeak;
            double ambient=part.Environment.At((p.Seconds+old.Seconds)*.5);
            double thermal=m.V("thermalCapacity")*(t-ot),export=Step*m.V("ambientConductance")*(t-ambient);
            ThermalResidual=thermal-Step*heat+export;
            double field=junctionIncrement+.5*m.V("pinFarads")*(v*v-ov*ov);
            ChargeDefect=j*dq-junctionIncrement;
            double defect=ChargeDefect+.5*m.V("pinFarads")*(v-ov)*(v-ov);
            double work=Step*ShuntReferenceModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
            EnergyResidual=work-field-defect-thermal-export;
            ResidualIdentity=EnergyResidual-Step*j*JunctionResidual+ThermalResidual;
        }
    }
    public sealed class ShuntReferenceIndependentReview
    {
        public IReadOnlyList<ShuntReferenceIndependentRow> Rows { get; }
        public ShuntReferenceIndependentReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual noninitial shunt-reference receipts required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ShuntReferenceIndependentRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual avalanche/reference charge and energy equations\n");
            text.AppendLine("Maximum pin reconstruction / KCL "+N(Rows.Max(p=>Math.Abs(p.PinResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.PinKcl)))+" A");
            text.AppendLine("Maximum internal junction KCL "+N(Rows.Max(p=>Math.Abs(p.JunctionResidual)))+" A; maximum thermal residual "+N(Rows.Max(p=>Math.Abs(p.ThermalResidual)))+" J");
            text.AppendLine("Accumulated energy residual "+N(Rows.Sum(p=>p.EnergyResidual))+" J; maximum residual-work identity "+N(Rows.Max(p=>Math.Abs(p.ResidualIdentity)))+" J");
            text.AppendLine("Minimum junction conductive power "+N(Rows.Min(p=>p.ConductivePower))+" W; minimum nonlinear charge BE defect "+N(Rows.Min(p=>p.ChargeDefect))+" J");
            text.AppendLine("No constitutive evaluator is invoked. Charge and stored energy are independently reconstructed from declared depletion integrals. Positive differential capacitance makes energy convex in charge; small negative computed defects can expose subtraction roundoff and are not clipped into heat. Actual output need not equal thermal knee because finite overdrive, lead drop and circuit loading remain. Residual values have no automatic pass threshold and cannot establish physical calibration or numerical convergence.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,actual_reference_V,thermal_knee_V,pin_residual_A,pin_KCL_A,junction_KCL_A,thermal_residual_J,charge_BE_J,junction_conductive_W,energy_residual_J,residual_identity_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.ActualReferenceVolts),N(p.Knee),N(p.PinResidual),N(p.PinKcl),N(p.JunctionResidual),N(p.ThermalResidual),N(p.ChargeDefect),N(p.ConductivePower),N(p.EnergyResidual),N(p.ResidualIdentity)));
            return text.ToString();
        }
    }
}
