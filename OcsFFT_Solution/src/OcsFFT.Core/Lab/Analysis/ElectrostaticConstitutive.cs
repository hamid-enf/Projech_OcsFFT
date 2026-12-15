using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticConstitutive
    {
        public double Step { get; }
        public double Volts { get; }
        public double Position { get; }
        public double Velocity { get; }
        public double AbsorptionVolts { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double LoadForce { get; }
        public double TerminalAmps { get; }
        public double ClampedAmps { get; }
        public double MotionAmps { get; }
        public double AbsorptionAmps { get; }
        public double LeakAmps { get; }
        public double ElectricForce { get; }
        public double SpringForce { get; }
        public double DielectricHeat { get; }
        public double LeakHeat { get; }
        public double DampingHeat { get; }
        public double Heat => DielectricHeat+LeakHeat+DampingHeat;
        public double FieldEnergy { get; }
        public double KineticEnergy { get; }
        public double PotentialEnergy { get; }
        public double FieldIncrement { get; }
        public double KineticIncrement { get; }
        public double PotentialIncrement { get; }
        public double ThermalIncrement { get; }
        public double FieldDefect { get; }
        public double KineticDefect { get; }
        public double SpringDefect { get; }
        public double MethodDefect => FieldDefect+KineticDefect+SpringDefect;
        public double AmbientWork { get; }
        public double DampingExport { get; }
        public double LoadWork { get; }
        public double KinematicResidual { get; }
        public double MechanicalResidual { get; }
        public double AbsorptionResidual { get; }
        public double ThermalResidual { get; }
        public double TerminalWork => Step*Volts*TerminalAmps;
        public double Closure => TerminalWork-FieldIncrement-KineticIncrement-PotentialIncrement-ThermalIncrement-AmbientWork-DampingExport-LoadWork-MethodDefect;
        public double ResidualWork => (ElectricForce-SpringForce)*KinematicResidual-Step*Velocity*MechanicalResidual-AbsorptionVolts*AbsorptionResidual-ThermalResidual;
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations { get; }
        public ElectrostaticConstitutive(ElectrostaticModel m,double dt,double volts,double oldVolts,double x,double oldX,double velocity,double oldVelocity,double absorption,double oldAbsorption,double kelvin,double oldKelvin,double ambient,double loadForce)
        {
            if(m==null) throw new ArgumentNullException(nameof(m));
            foreach(double value in new[] {dt,volts,oldVolts,x,oldX,velocity,oldVelocity,absorption,oldAbsorption,kelvin,oldKelvin,ambient,loadForce})
                if(!double.IsFinite(value)) throw new ArgumentException("Complete finite actual electrostatic interval required.");
            if(dt<=0||kelvin<=0||oldKelvin<=0||ambient<=0) throw new ArgumentException("Positive physical interval and absolute temperatures required.");
            Step=dt;
            Volts=volts;
            Position=x;
            Velocity=velocity;
            AbsorptionVolts=absorption;
            Kelvin=kelvin;
            Ambient=ambient;
            LoadForce=loadForce;
            ClampedAmps=m.Capacitance(x)*(volts-oldVolts)/dt;
            MotionAmps=(m.Capacitance(x)-m.Capacitance(oldX))*oldVolts/dt;
            AbsorptionAmps=(volts-absorption)/m.AbsorptionResistance(kelvin);
            LeakAmps=volts/m.V("leakOhms");
            TerminalAmps=ClampedAmps+MotionAmps+AbsorptionAmps+LeakAmps;
            ElectricForce=m.Force(volts,x);
            SpringForce=m.SpringForce(x);
            DielectricHeat=(volts-absorption)*AbsorptionAmps;
            LeakHeat=volts*LeakAmps;
            DampingHeat=m.V("internalDamping")*velocity*velocity;
            FieldEnergy=m.FieldEnergy(volts,absorption,x);
            KineticEnergy=m.KineticEnergy(velocity);
            PotentialEnergy=m.SpringEnergy(x);
            FieldIncrement=FieldEnergy-m.FieldEnergy(oldVolts,oldAbsorption,oldX);
            KineticIncrement=KineticEnergy-m.KineticEnergy(oldVelocity);
            PotentialIncrement=PotentialEnergy-m.SpringEnergy(oldX);
            ThermalIncrement=m.V("thermalCapacity")*(kelvin-oldKelvin);
            FieldDefect=volts*(m.Charge(volts,x)-m.Charge(oldVolts,oldX))-ElectricForce*(x-oldX)-.5*(m.Capacitance(x)*volts*volts-m.Capacitance(oldX)*oldVolts*oldVolts)+.5*m.V("absorptionFarads")*(absorption-oldAbsorption)*(absorption-oldAbsorption);
            KineticDefect=.5*m.V("mass")*(velocity-oldVelocity)*(velocity-oldVelocity);
            SpringDefect=SpringForce*(x-oldX)-PotentialIncrement;
            AmbientWork=dt*m.V("ambientConductance")*(kelvin-ambient);
            DampingExport=dt*m.V("externalDamping")*velocity*velocity;
            LoadWork=dt*loadForce*velocity;
            KinematicResidual=x-oldX-dt*velocity;
            MechanicalResidual=m.V("mass")*(velocity-oldVelocity)/dt-ElectricForce+SpringForce+m.TotalDamping*velocity+loadForce;
            AbsorptionResidual=m.V("absorptionFarads")*(absorption-oldAbsorption)-dt*AbsorptionAmps;
            ThermalResidual=ThermalIncrement-dt*Heat+AmbientWork;
            var observations=new Dictionary<string,AssemblyQuantity>(StringComparer.Ordinal);
            void O(string key,string unit,double value) => observations.Add(key,new AssemblyQuantity(unit,value));
            O("volts","V",volts);
            O("position","m",x);
            O("velocity","m/s",velocity);
            O("absorption-volts","V",absorption);
            O("kelvin","K",kelvin);
            O("ambient","K",ambient);
            O("load-force","N",loadForce);
            O("terminal-amps","A",TerminalAmps);
            O("clamped-amps","A",ClampedAmps);
            O("motion-amps","A",MotionAmps);
            O("absorption-amps","A",AbsorptionAmps);
            O("leak-amps","A",LeakAmps);
            O("terminal-charge","C",m.Charge(volts,x));
            O("gap","m",m.Gap(x));
            O("capacitance","F",m.Capacitance(x));
            O("force-voltage-slope","N/V",m.ForceVoltageSlope(volts,x));
            O("effective-stiffness","N/m",m.EffectiveStiffness(volts,x));
            O("electric-force","N",ElectricForce);
            O("spring-force","N",SpringForce);
            O("dielectric-heat","W",DielectricHeat);
            O("leak-heat","W",LeakHeat);
            O("damping-heat","W",DampingHeat);
            O("heat","W",Heat);
            O("field-energy","J",FieldEnergy);
            O("kinetic-energy","J",KineticEnergy);
            O("potential-energy","J",PotentialEnergy);
            O("field-increment","J",FieldIncrement);
            O("kinetic-increment","J",KineticIncrement);
            O("potential-increment","J",PotentialIncrement);
            O("thermal-increment","J",ThermalIncrement);
            O("field-defect","J",FieldDefect);
            O("kinetic-defect","J",KineticDefect);
            O("spring-defect","J",SpringDefect);
            O("method-defect","J",MethodDefect);
            O("ambient-work","J",AmbientWork);
            O("damping-export","J",DampingExport);
            O("load-work","J",LoadWork);
            O("kinematic-residual","m",KinematicResidual);
            O("mechanical-residual","N",MechanicalResidual);
            O("absorption-residual","C",AbsorptionResidual);
            O("thermal-residual","J",ThermalResidual);
            O("residual-work","J",ResidualWork);
            O("closure","J",Closure);
            Observations=new ReadOnlyDictionary<string,AssemblyQuantity>(observations);
        }
    }
}
