using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorSensitivityWitness
    {
        public string Group { get; }
        public string Coefficient { get; }
        public string CoefficientUnit { get; }
        public double SelectedValue { get; }
        public double Probe { get; }
        public bool Available { get; }
        public string Limitation { get; }
        public double? VoltageSlope { get; }
        public double? NetTorqueSlope { get; }
        public double? MotorHeatSlope { get; }
        public double? LoadHeatSlope { get; }
        public double? MagneticEnergySlope { get; }
        public double? KineticEnergySlope { get; }
        public double? SpringEnergySlope { get; }
        internal MotorSensitivityWitness(BrushMotorModel model,InstrumentedRule rule,bool load,double relative,double amps,double speed,double angle,double kelvin)
        {
            Group=load?"independent-load":"motor";
            Coefficient=rule.Key;
            CoefficientUnit=rule.Unit;
            SelectedValue=load?model.Load.V(rule.Key):model.V(rule.Key);
            Probe=Math.Max(Math.Abs(SelectedValue),Math.Abs(rule.EducationalValue))*relative;
            if(Probe==0) Probe=relative*Math.Max(1e-12,Math.Abs(rule.Maximum-rule.Minimum));
            if(!double.IsFinite(Probe)||Probe<=0)
            {
                Limitation="No finite positive explicit central coefficient probe.";
                return;
            }
            try
            {
                var evidence=new Provenance(SourceKind.UserDefined,"Explicit separate bounded coefficient sensitivity probe; no MAIN graph replacement or claimed manufacturer tolerance");
                BrushMotorModel At(double value) => load?model.WithLoad(model.Load.With(rule.Key,value,evidence)):model.With(rule.Key,value,evidence);
                var plus=At(SelectedValue+Probe);
                var minus=At(SelectedValue-Probe);
                double[] Laws(BrushMotorModel m)
                {
                    m.RequireState(amps,speed,angle,kelvin);
                    return new[] {
                        m.Resistance(kelvin)*amps+m.BrushVoltage(amps)+m.V("constant")*speed,
                        m.V("constant")*amps-m.MotorDrag(speed)-m.Load.Drag(speed)-m.Load.Restoring(angle),
                        m.Resistance(kelvin)*amps*amps+m.BrushVoltage(amps)*amps+m.MotorDrag(speed)*speed,
                        m.Load.Drag(speed)*speed,
                        .5*m.V("inductance")*amps*amps,
                        .5*m.Inertia*speed*speed,
                        m.Load.Potential(angle)
                    };
                }
                var p=Laws(plus);
                var n=Laws(minus);
                double D(int index) => (p[index]-n[index])/(2*Probe);
                VoltageSlope=D(0);
                NetTorqueSlope=D(1);
                MotorHeatSlope=D(2);
                LoadHeatSlope=D(3);
                MagneticEnergySlope=D(4);
                KineticEnergySlope=D(5);
                SpringEnergySlope=D(6);
                Available=true;
                Limitation="Bounded central frozen-state coefficient probe; no dynamic trajectory sensitivity.";
            }
            catch(ArgumentException error)
            {
                Limitation="Unavailable central coefficient probe: "+error.Message;
            }
        }
    }
    public sealed class BrushMotorSensitivity
    {
        public IReadOnlyList<MotorSensitivityWitness> Witnesses { get; }
        public double Seconds { get; }
        public double RelativeProbe { get; }
        public BrushMotorSensitivity(PhysicalAssemblyRun run,string component,int index,double relativeProbe)
        {
            if(run==null||index<0||index>=run.Samples.Count||!double.IsFinite(relativeProbe)||relativeProbe<1e-7||relativeProbe>.01)
                throw new ArgumentException("Actual retained endpoint and explicit relative probe in [1e-7,.01] required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Motor?.Model??throw new ArgumentException("Actual motor required.");
            var sample=run.Samples[index];
            double amps=sample.State(run.Layout,part,BrushMotorModel.Current),speed=sample.State(run.Layout,part,BrushMotorModel.Speed);
            double angle=sample.State(run.Layout,part,BrushMotorModel.Angle),kelvin=sample.State(run.Layout,part,BrushMotorModel.Temperature);
            Seconds=sample.Seconds;
            RelativeProbe=relativeProbe;
            var rows=new List<MotorSensitivityWitness>();
            foreach(var rule in BrushMotorModel.Rules)
                rows.Add(new MotorSensitivityWitness(m,rule,false,relativeProbe,amps,speed,angle,kelvin));
            foreach(var rule in MotorShaftLoad.Rules)
                rows.Add(new MotorSensitivityWitness(m,rule,true,relativeProbe,amps,speed,angle,kelvin));
            Witnesses=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unavailable";
            var text=new StringBuilder("Separate bounded coefficient sensitivity at frozen actual motor state\n");
            text.AppendLine("Endpoint "+N(Seconds)+" s; explicit relative coefficient probe "+N(RelativeProbe));
            foreach(var p in Witnesses)
                text.AppendLine(p.Group+"."+p.Coefficient+" | selected "+N(p.SelectedValue)+" "+p.CoefficientUnit+" +/- "+N(p.Probe)+" | dV "+N(p.VoltageSlope)+" | dTorque "+N(p.NetTorqueSlope)+" | dMotorHeat "+N(p.MotorHeatSlope)+" | dLoadHeat "+N(p.LoadHeatSlope)+" | "+p.Limitation);
            text.AppendLine("Derivative units are each output unit divided by the stated coefficient unit. Every central probe constructs two independently validated educational parameter sets, preserving reciprocal torque/back-EMF identity and physical inventories. Boundaries refuse a central probe instead of silently using a one-sided derivative or clamping. Zero frozen-state derivative of an initialization/support/thermal/time-step coefficient is NOT evidence that the coefficient has no effect on a dynamic trajectory. A finite difference is not automatic differentiation, a tolerance envelope, manufacturer uncertainty, a Monte Carlo result or a MAIN rerun. No edited value is installed by this report.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("group,coefficient,coefficient_unit,selected,probe,available,dV_per_unit,dTorque_per_unit,dMotorHeat_per_unit,dLoadHeat_per_unit,dMagneticEnergy_per_unit,dKineticEnergy_per_unit,dSpringEnergy_per_unit,limitation\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",p.Group,p.Coefficient,InstrumentationComplexSystem.Quote(p.CoefficientUnit),N(p.SelectedValue),N(p.Probe),p.Available?"true":"false",N(p.VoltageSlope),N(p.NetTorqueSlope),N(p.MotorHeatSlope),N(p.LoadHeatSlope),N(p.MagneticEnergySlope),N(p.KineticEnergySlope),N(p.SpringEnergySlope),InstrumentationComplexSystem.Quote(p.Limitation)));
            return text.ToString();
        }
    }
}
