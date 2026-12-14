using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyBrushMotorStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add)
        {
            var m=part.Analog?.Motor?.Model;
            if(m==null) return;
            m.RequireState(m.V("initialCurrent"),m.V("initialSpeed"),m.V("initialAngle"),m.V("initialKelvin"));
            add(BrushMotorModel.Current,"A",m.V("initialCurrent"),-m.V("maximumCurrent"),m.V("maximumCurrent"),1,1e-9);
            add(BrushMotorModel.Speed,"rad/s",m.V("initialSpeed"),-m.V("maximumSpeed"),m.V("maximumSpeed"),100,1e-8);
            add(BrushMotorModel.Angle,"rad",m.V("initialAngle"),-10000,10000,1,1e-9);
            add(BrushMotorModel.Temperature,"K",m.V("initialKelvin"),m.V("minimumKelvin"),m.V("maximumKelvin"),300,1e-8);
        }
        public static void Apply(AssemblyEvaluation e,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval t)
        {
            var m=part.Analog.Motor.Model;
            double i=e.State(part,BrushMotorModel.Current),w=e.State(part,BrushMotorModel.Speed);
            double angle=e.State(part,BrushMotorModel.Angle),kelvin=e.State(part,BrushMotorModel.Temperature);
            double oldI=layout.State(t.Previous,part,BrushMotorModel.Current),oldW=layout.State(t.Previous,part,BrushMotorModel.Speed);
            double oldAngle=layout.State(t.Previous,part,BrushMotorModel.Angle),oldT=layout.State(t.Previous,part,BrushMotorModel.Temperature);
            double voltage=e.Voltage(part,"M+","M-");
            double external=part.Drive.At(t.Midpoint),ambient=part.Environment.At(t.Midpoint);
            double resistance=m.Resistance(kelvin),brush=m.BrushVoltage(i),emf=m.V("constant")*w;
            double torque=m.V("constant")*i,motorDrag=m.MotorDrag(w),loadDrag=m.Load.Drag(w),spring=m.Load.Restoring(angle);
            double copper=resistance*i*i,brushHeat=brush*i,bearing=motorDrag*w,loadHeat=loadDrag*w;
            double heat=copper+brushHeat+bearing;
            double thermal=m.V("thermalCapacity")*(kelvin-oldT);
            double ambientWork=t.Step*m.V("ambientConductance")*(kelvin-ambient);
            double magnetic=.5*m.V("inductance")*(i*i-oldI*oldI);
            double kinetic=.5*m.Inertia*(w*w-oldW*oldW);
            double potential=m.Load.Potential(angle)-m.Load.Potential(oldAngle);
            double magneticDefect=.5*m.V("inductance")*(i-oldI)*(i-oldI);
            double kineticDefect=.5*m.Inertia*(w-oldW)*(w-oldW);
            double springDefect=spring*(angle-oldAngle)-potential;
            e.Pair(part,"M+","M-",i);
            e.Equation(part,BrushMotorModel.Current,m.V("inductance")*(i-oldI)/t.Step+resistance*i+brush+emf-voltage);
            e.Equation(part,BrushMotorModel.Speed,m.Inertia*(w-oldW)/t.Step-torque-external+motorDrag+loadDrag+spring);
            e.Equation(part,BrushMotorModel.Angle,angle-oldAngle-t.Step*w);
            e.Equation(part,BrushMotorModel.Temperature,thermal+ambientWork-t.Step*heat);
            void O(string key,string unit,double value) => e.Observe(part,"motor."+key,unit,value);
            O("voltage","V",voltage);
            O("current","A",i);
            O("speed","rad/s",w);
            O("angle","rad",angle);
            O("temperature","K",kelvin);
            O("resistance","ohm",resistance);
            O("back-emf","V",emf);
            O("brush-voltage","V",brush);
            O("electromagnetic-torque","N*m",torque);
            O("external-torque","N*m",external);
            O("motor-drag","N*m",motorDrag);
            O("load-drag","N*m",loadDrag);
            O("spring-torque","N*m",spring);
            O("electrical-power","W",voltage*i);
            O("conversion-power","W",emf*i);
            O("external-shaft-power","W",external*w);
            O("copper-heat","W",copper);
            O("brush-heat","W",brushHeat);
            O("bearing-heat","W",bearing);
            O("load-friction-heat","W",loadHeat);
            O("heat","W",heat);
            O("ambient","K",ambient);
            O("thermal-increment","J",thermal);
            O("ambient-work","J",ambientWork);
            O("magnetic-increment","J",magnetic);
            O("kinetic-increment","J",kinetic);
            O("spring-increment","J",potential);
            O("magnetic-defect","J",magneticDefect);
            O("kinetic-defect","J",kineticDefect);
            O("spring-defect","J",springDefect);
            O("combined-closure","J",t.Step*(voltage*i+external*w-loadHeat)-magnetic-kinetic-potential-thermal-ambientWork-magneticDefect-kineticDefect-springDefect);
            if(e.Strict)
            {
                m.RequireState(i,w,angle,kelvin);
                InstrumentedInputs.Range(voltage,-m.V("maximumVoltage"),m.V("maximumVoltage"),"Actual armature differential voltage support");
                InstrumentedInputs.Range(external,-m.Load.V("maximumTorque"),m.Load.V("maximumTorque"),"Prescribed shaft torque support");
                InstrumentedInputs.Range(ambient,m.V("minimumKelvin"),m.V("maximumKelvin"),"Actual prescribed motor environment support");
                if(t.Step>m.V("maximumStep")*(1+1e-10)) throw new InvalidOperationException("Actual motor electromechanical interval exceeds declared support.");
                if(springDefect< -1e-9) throw new InvalidOperationException("Convex compliant-load potential produced unsupported negative method defect.");
            }
        }
    }
}
