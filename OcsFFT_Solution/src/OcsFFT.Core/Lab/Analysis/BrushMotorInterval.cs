using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BrushMotorInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public double Volts { get; }
        public double Amps { get; }
        public double Speed { get; }
        public double Angle { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double ExternalTorque { get; }
        public double BackEmf { get; }
        public double ElectromagneticTorque { get; }
        public double CopperHeat { get; }
        public double BrushHeat { get; }
        public double MotorFrictionHeat { get; }
        public double LoadFrictionHeat { get; }
        public double TerminalWork { get; }
        public double ShaftSourceWork { get; }
        public double MagneticIncrement { get; }
        public double KineticIncrement { get; }
        public double SpringIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double MagneticDefect { get; }
        public double KineticDefect { get; }
        public double SpringDefect { get; }
        public double MaximumPinResidual { get; }
        public double VoltageLawResidual { get; }
        public double TorqueLawResidual { get; }
        public double AngleLawResidual { get; }
        public double ThermalResidual { get; }
        public double MaximumObservationResidual { get; }
        public double MagneticEnergy { get; }
        public double KineticEnergy { get; }
        public double SpringEnergy { get; }
        public double MotorHeat => CopperHeat+BrushHeat+MotorFrictionHeat;
        public double MethodDefect => MagneticDefect+KineticDefect+SpringDefect;
        public double ElectricalClosure => TerminalWork-MagneticIncrement-MagneticDefect-Step*(CopperHeat+BrushHeat+BackEmf*Amps);
        public double MechanicalClosure => Step*(ElectromagneticTorque*Speed+ExternalTorque*Speed-MotorFrictionHeat-LoadFrictionHeat)-KineticIncrement-KineticDefect-SpringIncrement-SpringDefect;
        public double CombinedClosure => TerminalWork+ShaftSourceWork-MagneticIncrement-KineticIncrement-SpringIncrement-ThermalIncrement-AmbientWork-Step*LoadFrictionHeat-MethodDefect;
        public BrushMotorInterval(PhysicalAssemblyRun run,string id,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted motor interval required; initialization carries no current/work receipt.");
            var part=run.Document.Components.Single(p=>p.Id==id);
            var model=part.Analog?.Motor?.Model??throw new ArgumentException("Actual independently retained motor required.");
            var sample=run.Samples[index];
            var prior=run.Samples[index-1];
            if(!sample.HasIntervalReceipt) throw new ArgumentException("Actual accepted interval evidence required.");
            double A(string key) => prior.State(run.Layout,part,key);
            double B(string key) => sample.State(run.Layout,part,key);
            Start=prior.Seconds;
            End=sample.Seconds;
            Component=id;
            Volts=sample.NodeVolts[part.Node("M+")]-sample.NodeVolts[part.Node("M-")];
            Amps=B(BrushMotorModel.Current);
            Speed=B(BrushMotorModel.Speed);
            Angle=B(BrushMotorModel.Angle);
            Kelvin=B(BrushMotorModel.Temperature);
            Ambient=part.Environment.At((Start+End)*.5);
            ExternalTorque=part.Drive.At((Start+End)*.5);
            double oldI=A(BrushMotorModel.Current),oldW=A(BrushMotorModel.Speed),oldAngle=A(BrushMotorModel.Angle),oldT=A(BrushMotorModel.Temperature);
            double resistance=model.V("resistance")*(1+model.V("resistanceAlpha")*(Kelvin-model.V("referenceKelvin")));
            double brush=model.V("brushDrop")*Math.Tanh(Amps/model.V("brushCurrent"));
            BackEmf=model.V("constant")*Speed;
            ElectromagneticTorque=model.V("constant")*Amps;
            CopperHeat=resistance*Amps*Amps;
            BrushHeat=brush*Amps;
            double motorDrag=model.V("viscous")*Speed+model.V("coulomb")*Math.Tanh(Speed/model.V("frictionSpeed"));
            double loadDrag=model.Load.V("viscous")*Speed+model.Load.V("coulomb")*Math.Tanh(Speed/model.Load.V("frictionSpeed"));
            MotorFrictionHeat=motorDrag*Speed;
            LoadFrictionHeat=loadDrag*Speed;
            double spring=model.Load.V("spring")*(Angle-model.Load.V("restAngle"))+model.Load.V("stopStiffness")*(Math.Max(0,Angle-model.Load.V("upperStop"))+Math.Min(0,Angle-model.Load.V("lowerStop")));
            double Potential(double angle)
            {
                double d=angle-model.Load.V("restAngle"),upper=Math.Max(0,angle-model.Load.V("upperStop")),lower=Math.Min(0,angle-model.Load.V("lowerStop"));
                return .5*model.Load.V("spring")*d*d+.5*model.Load.V("stopStiffness")*(upper*upper+lower*lower);
            }
            MagneticEnergy=.5*model.V("inductance")*Amps*Amps;
            KineticEnergy=.5*(model.V("rotorInertia")+model.Load.V("inertia"))*Speed*Speed;
            SpringEnergy=Potential(Angle);
            MagneticIncrement=.5*model.V("inductance")*(Amps*Amps-oldI*oldI);
            KineticIncrement=.5*(model.V("rotorInertia")+model.Load.V("inertia"))*(Speed*Speed-oldW*oldW);
            SpringIncrement=SpringEnergy-Potential(oldAngle);
            MagneticDefect=.5*model.V("inductance")*(Amps-oldI)*(Amps-oldI);
            KineticDefect=.5*(model.V("rotorInertia")+model.Load.V("inertia"))*(Speed-oldW)*(Speed-oldW);
            SpringDefect=spring*(Angle-oldAngle)-SpringIncrement;
            ThermalIncrement=model.V("thermalCapacity")*(Kelvin-oldT);
            AmbientWork=Step*model.V("ambientConductance")*(Kelvin-Ambient);
            double actualPlus=sample.TerminalCurrents[id+":M+"],actualMinus=sample.TerminalCurrents[id+":M-"];
            TerminalWork=Step*(sample.NodeVolts[part.Node("M+")]*actualPlus+sample.NodeVolts[part.Node("M-")]*actualMinus);
            ShaftSourceWork=Step*ExternalTorque*Speed;
            MaximumPinResidual=Math.Max(Math.Abs(actualPlus-Amps),Math.Abs(actualMinus+Amps));
            VoltageLawResidual=model.V("inductance")*(Amps-oldI)/Step+resistance*Amps+brush+BackEmf-Volts;
            TorqueLawResidual=(model.V("rotorInertia")+model.Load.V("inertia"))*(Speed-oldW)/Step-ElectromagneticTorque-ExternalTorque+motorDrag+loadDrag+spring;
            AngleLawResidual=Angle-oldAngle-Step*Speed;
            ThermalResidual=ThermalIncrement+AmbientWork-Step*MotorHeat;
            double observation=0;
            void Compare(string key,string unit,double expected)
            {
                if(!sample.Observations.TryGetValue(id+".motor."+key,out var actual)||actual.Unit!=unit)
                    throw new ArgumentException("Missing dimensioned actual motor observation: "+key);
                observation=Math.Max(observation,Math.Abs(actual.Value-expected));
            }
            Compare("back-emf","V",BackEmf);
            Compare("electromagnetic-torque","N*m",ElectromagneticTorque);
            Compare("heat","W",MotorHeat);
            Compare("load-friction-heat","W",LoadFrictionHeat);
            Compare("spring-defect","J",SpringDefect);
            Compare("combined-closure","J",CombinedClosure);
            MaximumObservationResidual=observation;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual reciprocal motor accepted interval / "+Component+"\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s | "+N(Volts)+" V | "+N(Amps)+" A | "+N(Speed)+" rad/s | "+N(Angle)+" rad | "+N(Kelvin)+" K");
            text.AppendLine("Back-EMF "+N(BackEmf)+" V; electromagnetic torque "+N(ElectromagneticTorque)+" N*m; prescribed shaft source "+N(ExternalTorque)+" N*m");
            text.AppendLine("Motor copper/brush/bearing heat "+N(CopperHeat)+" / "+N(BrushHeat)+" / "+N(MotorFrictionHeat)+" W; independent load friction "+N(LoadFrictionHeat)+" W");
            text.AppendLine("Terminal/shaft source work "+N(TerminalWork)+" / "+N(ShaftSourceWork)+" J; magnetic/kinetic/spring increments "+N(MagneticIncrement)+" / "+N(KineticIncrement)+" / "+N(SpringIncrement)+" J");
            text.AppendLine("Thermal increment/ambient export "+N(ThermalIncrement)+" / "+N(AmbientWork)+" J; magnetic/kinetic/spring method defects "+N(MagneticDefect)+" / "+N(KineticDefect)+" / "+N(SpringDefect)+" J");
            text.AppendLine("Electrical/mechanical/combined closure "+N(ElectricalClosure)+" / "+N(MechanicalClosure)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Current reconstruction "+N(MaximumPinResidual)+" A; voltage law "+N(VoltageLawResidual)+" V; shaft torque law "+N(TorqueLawResidual)+" N*m; angle law "+N(AngleLawResidual)+" rad; thermal law "+N(ThermalResidual)+" J");
            text.AppendLine("Mixed-unit maximum observation comparison = "+N(MaximumObservationResidual)+" (diagnostic only, not a dimensional global error norm). Negative terminal work is generator/field release evidence, not a fault. Graphics angle is reduced modulo one revolution only for rendering; stored angle and spring potential remain unwrapped. Constant K reciprocity is independently exposed; source-only authoring is not a tested numerical result.");
            return text.ToString();
        }
    }
}
