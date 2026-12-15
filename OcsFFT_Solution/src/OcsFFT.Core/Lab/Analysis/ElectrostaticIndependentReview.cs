using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticIndependentRow
    {
        public double Seconds { get; }
        public double PinResidual { get; }
        public double PinKcl { get; }
        public double KinematicResidual { get; }
        public double MechanicalResidual { get; }
        public double AbsorptionResidual { get; }
        public double ThermalResidual { get; }
        public double WorkClosure { get; }
        public double ResidualIdentity { get; }
        public double SpringDefect { get; }
        public double MinimumHeat { get; }
        internal ElectrostaticIndependentRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal electrostatic construction required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Seconds=p.Seconds;
            double dt=p.Seconds-old.Seconds;
            double S(PhysicalAssemblySnapshot sample,string key) => sample.State(run.Layout,part,key);
            double x=S(p,ElectrostaticModel.Position),ox=S(old,ElectrostaticModel.Position),u=S(p,ElectrostaticModel.Velocity),ou=S(old,ElectrostaticModel.Velocity);
            double a=S(p,ElectrostaticModel.Absorption),oa=S(old,ElectrostaticModel.Absorption),t=S(p,ElectrostaticModel.Temperature),ot=S(old,ElectrostaticModel.Temperature);
            double v=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
            double r=m.V("absorptionOhms")*(1+m.V("absorptionAlpha")*(t-m.V("referenceKelvin")));
            double gap=m.V("restGap")-x,oldGap=m.V("restGap")-ox;
            double cap=m.V("parasiticFarads")+m.V("gapFarads")*m.V("restGap")/gap;
            double oldCap=m.V("parasiticFarads")+m.V("gapFarads")*m.V("restGap")/oldGap;
            double absorption=(v-a)/r,leak=v/m.V("leakOhms"),clamped=cap*(v-ov)/dt,motion=(cap-oldCap)*ov/dt;
            PinResidual=p.TerminalCurrents[component+":P"]-absorption-leak-clamped-motion;
            PinKcl=p.TerminalCurrents[component+":P"]+p.TerminalCurrents[component+":N"];
            double spring=m.V("spring")*x+m.V("cubicSpring")*x*x*x,force=.5*m.V("gapFarads")*m.V("restGap")*v*v/(gap*gap);
            double load=part.Drive.At((p.Seconds+old.Seconds)*.5),ambient=part.Environment.At((p.Seconds+old.Seconds)*.5);
            KinematicResidual=x-ox-dt*u;
            MechanicalResidual=m.V("mass")*(u-ou)/dt-force+spring+(m.V("internalDamping")+m.V("externalDamping"))*u+load;
            AbsorptionResidual=m.V("absorptionFarads")*(a-oa)-dt*absorption;
            double dielectric=(v-a)*absorption,insulation=v*leak,damping=m.V("internalDamping")*u*u;
            MinimumHeat=new[] {dielectric,insulation,damping}.Min();
            double thermal=m.V("thermalCapacity")*(t-ot),export=dt*m.V("ambientConductance")*(t-ambient);
            ThermalResidual=thermal-dt*(dielectric+insulation+damping)+export;
            double field=.5*(cap*v*v-oldCap*ov*ov)+.5*m.V("absorptionFarads")*(a*a-oa*oa);
            double fieldDefect=v*(cap*v-oldCap*ov)-force*(x-ox)-.5*(cap*v*v-oldCap*ov*ov)+.5*m.V("absorptionFarads")*(a-oa)*(a-oa);
            double kinetic=.5*m.V("mass")*(u*u-ou*ou),kineticDefect=.5*m.V("mass")*(u-ou)*(u-ou);
            double potential=.5*m.V("spring")*(x*x-ox*ox)+.25*m.V("cubicSpring")*(x*x*x*x-ox*ox*ox*ox);
            SpringDefect=spring*(x-ox)-potential;
            double mechanicalExport=dt*(load*u+m.V("externalDamping")*u*u);
            double input=dt*ElectrostaticModel.Pins.Sum(pin=>p.NodeVolts[part.Node(pin)]*p.TerminalCurrents[component+":"+pin]);
            WorkClosure=input-field-kinetic-potential-thermal-export-mechanicalExport-fieldDefect-kineticDefect-SpringDefect;
            ResidualIdentity=WorkClosure-(force-spring)*KinematicResidual+dt*u*MechanicalResidual+a*AbsorptionResidual+ThermalResidual-dt*(v*PinResidual+p.NodeVolts[part.Node("N")]*PinKcl);
        }
    }
    public sealed class ElectrostaticIndependentReview
    {
        public IReadOnlyList<ElectrostaticIndependentRow> Rows { get; }
        public double MaximumPinResidual => Rows.Max(p=>Math.Abs(p.PinResidual));
        public double MaximumPinKcl => Rows.Max(p=>Math.Abs(p.PinKcl));
        public double MaximumKinematicResidual => Rows.Max(p=>Math.Abs(p.KinematicResidual));
        public double MaximumForceResidual => Rows.Max(p=>Math.Abs(p.MechanicalResidual));
        public double MaximumDielectricResidual => Rows.Max(p=>Math.Abs(p.AbsorptionResidual));
        public double MaximumThermalResidual => Rows.Max(p=>Math.Abs(p.ThermalResidual));
        public double MaximumWorkClosure => Rows.Max(p=>Math.Abs(p.WorkClosure));
        public double MaximumIdentityResidual => Rows.Max(p=>Math.Abs(p.ResidualIdentity));
        public double MinimumSpringDefect => Rows.Min(p=>p.SpringDefect);
        public double MinimumPhysicalHeat => Rows.Min(p=>p.MinimumHeat);
        public string MetricsCsv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,value\n");
            void Add(string key,string unit,double value) => text.AppendLine(key+","+unit+","+N(value));
            Add("maximum_terminal_reconstruction","A",MaximumPinResidual);
            Add("maximum_pin_KCL","A",MaximumPinKcl);
            Add("maximum_kinematic_equation","m",MaximumKinematicResidual);
            Add("maximum_force_equation","N",MaximumForceResidual);
            Add("maximum_dielectric_equation","C",MaximumDielectricResidual);
            Add("maximum_thermal_equation","J",MaximumThermalResidual);
            Add("maximum_work_closure","J",MaximumWorkClosure);
            Add("maximum_residual_work_identity","J",MaximumIdentityResidual);
            Add("minimum_convex_spring_defect","J",MinimumSpringDefect);
            Add("minimum_physical_heat_path","W",MinimumPhysicalHeat);
            return text.ToString();
        }
        public ElectrostaticIndependentReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual noninitial electrostatic receipts required.");
            Rows=Array.AsReadOnly(Enumerable.Range(1,run.Samples.Count-1).Select(i=>new ElectrostaticIndependentRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual reciprocal charge / force / energy equations\n");
            text.AppendLine("Maximum pin reconstruction / KCL "+N(Rows.Max(p=>Math.Abs(p.PinResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.PinKcl)))+" A");
            text.AppendLine("Maximum kinematic / force / absorption residual "+N(Rows.Max(p=>Math.Abs(p.KinematicResidual)))+" m / "+N(Rows.Max(p=>Math.Abs(p.MechanicalResidual)))+" N / "+N(Rows.Max(p=>Math.Abs(p.AbsorptionResidual)))+" C");
            text.AppendLine("Maximum thermal / residual-work identity "+N(Rows.Max(p=>Math.Abs(p.ThermalResidual)))+" / "+N(Rows.Max(p=>Math.Abs(p.ResidualIdentity)))+" J");
            text.AppendLine("Minimum spring BE defect "+N(Rows.Min(p=>p.SpringDefect))+" J; minimum physical heat channel "+N(Rows.Min(p=>p.MinimumHeat))+" W");
            text.AppendLine("No constitutive evaluator or model energy helper is invoked. The same theta appears in motion charge and electrical force; using endpoint velocity instead of actual displacement increment would hide kinematic residual work. Mechanical source work is signed and distinct from external damping export. Small roundoff-defect signs are not clipped into heat. This reconstruction does not validate electrode/suspension constants, microscopic transport, rendering, convergence, sound, fatigue or electrical safety.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,pin_residual_A,KCL_A,kinematic_residual_m,force_residual_N,absorption_residual_C,thermal_residual_J,closure_J,residual_identity_J,spring_BE_J,minimum_heat_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.PinResidual),N(p.PinKcl),N(p.KinematicResidual),N(p.MechanicalResidual),N(p.AbsorptionResidual),N(p.ThermalResidual),N(p.WorkClosure),N(p.ResidualIdentity),N(p.SpringDefect),N(p.MinimumHeat)));
            return text.ToString();
        }
    }
}
