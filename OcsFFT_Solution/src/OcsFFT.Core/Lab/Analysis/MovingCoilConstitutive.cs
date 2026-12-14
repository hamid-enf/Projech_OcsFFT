using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilConstitutive
    {
        public double Step { get; }
        public double Volts { get; }
        public double Amps { get; }
        public double TerminalAmps { get; }
        public double Position { get; }
        public double Velocity { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double Factor { get; }
        public double BackEmf { get; }
        public double Force { get; }
        public double SpringForce { get; }
        public double JouleHeat { get; }
        public double LeakHeat { get; }
        public double SuspensionHeat { get; }
        public double Pressure { get; }
        public double PressureResidual { get; }
        public double CavityEnergy { get; }
        public double CavityVentWatts { get; }
        public double CavityForce { get; }
        public double AcousticWatts { get; }
        public double Heat => JouleHeat+LeakHeat+SuspensionHeat;
        public double FieldEnergy { get; }
        public double KineticEnergy { get; }
        public double PotentialEnergy { get; }
        public double FieldIncrement { get; }
        public double KineticIncrement { get; }
        public double PotentialIncrement { get; }
        public double ThermalIncrement { get; }
        public double FieldDefect { get; }
        public double InertialDefect { get; }
        public double SuspensionDefect { get; }
        public double AmbientWork { get; }
        public double AcousticWork => Step*AcousticWatts;
        public double ElectricalResidual { get; }
        public double MechanicalResidual { get; }
        public double KinematicResidual { get; }
        public double ThermalResidual { get; }
        public double TerminalWork => Step*Volts*TerminalAmps;
        public double Closure => TerminalWork-FieldIncrement-KineticIncrement-PotentialIncrement-ThermalIncrement-FieldDefect-InertialDefect-SuspensionDefect-AmbientWork-AcousticWork;
        public double ResidualWork => Step*(Amps*ElectricalResidual-Velocity*MechanicalResidual)-ThermalResidual-SpringForce*KinematicResidual-Step*Pressure*PressureResidual;
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations { get; }
        public MovingCoilConstitutive(MovingCoilModel m,double dt,double volts,double oldVolts,double amps,double oldAmps,double x,double oldX,double velocity,double oldVelocity,double kelvin,double oldKelvin,double pressure,double oldPressure,double ambient)
        {
            if(m==null) throw new ArgumentNullException(nameof(m));
            foreach(double value in new[] {dt,volts,oldVolts,amps,oldAmps,x,oldX,velocity,oldVelocity,kelvin,oldKelvin,pressure,oldPressure,ambient})
                if(!double.IsFinite(value)) throw new ArgumentException("Complete finite actual moving-coil interval required.");
            if(dt<=0) throw new ArgumentException("Positive actual integration interval required.");
            Step=dt;
            Volts=volts;
            Amps=amps;
            Position=x;
            Velocity=velocity;
            Kelvin=kelvin;
            Ambient=ambient;
            Pressure=pressure;
            CavityEnergy=.5*m.AcousticCompliance*pressure*pressure;
            CavityVentWatts=pressure*pressure/m.V("ventOhms");
            CavityForce=m.V("pistonArea")*pressure;
            PressureResidual=m.AcousticCompliance*(pressure-oldPressure)/dt-m.V("pistonArea")*velocity+pressure/m.V("ventOhms");
            double resistance=m.Resistance(kelvin);
            Factor=m.Factor(x);
            BackEmf=Factor*velocity;
            Force=Factor*amps;
            SpringForce=m.SpringForce(x);
            double leak=volts/m.V("leakOhms"),displacement=m.V("pinFarads")*(volts-oldVolts)/dt;
            TerminalAmps=amps+leak+displacement;
            JouleHeat=resistance*amps*amps;
            LeakHeat=volts*leak;
            SuspensionHeat=m.V("suspensionDamping")*velocity*velocity;
            AcousticWatts=m.V("acousticDamping")*velocity*velocity+CavityVentWatts;
            FieldEnergy=CavityEnergy+.5*m.V("inductance")*amps*amps+.5*m.V("pinFarads")*volts*volts;
            FieldIncrement=FieldEnergy-.5*m.AcousticCompliance*oldPressure*oldPressure-.5*m.V("inductance")*oldAmps*oldAmps-.5*m.V("pinFarads")*oldVolts*oldVolts;
            KineticEnergy=.5*m.V("mass")*velocity*velocity;
            KineticIncrement=KineticEnergy-.5*m.V("mass")*oldVelocity*oldVelocity;
            PotentialEnergy=m.SpringEnergy(x);
            PotentialIncrement=PotentialEnergy-m.SpringEnergy(oldX);
            ThermalIncrement=m.V("thermalCapacity")*(kelvin-oldKelvin);
            FieldDefect=.5*m.AcousticCompliance*(pressure-oldPressure)*(pressure-oldPressure)+.5*m.V("inductance")*(amps-oldAmps)*(amps-oldAmps)+.5*m.V("pinFarads")*(volts-oldVolts)*(volts-oldVolts);
            InertialDefect=.5*m.V("mass")*(velocity-oldVelocity)*(velocity-oldVelocity);
            SuspensionDefect=SpringForce*(x-oldX)-PotentialIncrement;
            AmbientWork=dt*m.V("ambientConductance")*(kelvin-ambient);
            ElectricalResidual=volts-resistance*amps-BackEmf-m.V("inductance")*(amps-oldAmps)/dt;
            MechanicalResidual=m.V("mass")*(velocity-oldVelocity)/dt-Force+SpringForce+CavityForce+(m.V("suspensionDamping")+m.V("acousticDamping"))*velocity;
            KinematicResidual=x-oldX-dt*velocity;
            ThermalResidual=ThermalIncrement-dt*Heat+AmbientWork;
            var observations=new Dictionary<string,AssemblyQuantity>(StringComparer.Ordinal);
            void O(string key,string unit,double value) => observations.Add(key,new AssemblyQuantity(unit,value));
            O("pressure","Pa",pressure);
            O("pressure-residual","m3/s",PressureResidual);
            O("cavity-force","N",CavityForce);
            O("cavity-energy","J",CavityEnergy);
            O("cavity-vent-power","W",CavityVentWatts);
            O("volts","V",volts);
            O("branch-amps","A",amps);
            O("terminal-amps","A",TerminalAmps);
            O("leak-amps","A",leak);
            O("displacement-amps","A",displacement);
            O("position","m",x);
            O("velocity","m/s",velocity);
            O("volume-velocity","m3/s",m.V("pistonArea")*velocity);
            O("kelvin","K",kelvin);
            O("ambient","K",ambient);
            O("resistance","ohm",resistance);
            O("force-factor","N/A",Factor);
            O("back-emf","V",BackEmf);
            O("force","N",Force);
            O("spring-force","N",SpringForce);
            O("joule-heat","W",JouleHeat);
            O("leak-heat","W",LeakHeat);
            O("suspension-heat","W",SuspensionHeat);
            O("acoustic-power","W",AcousticWatts);
            O("heat","W",Heat);
            O("field-energy","J",FieldEnergy);
            O("kinetic-energy","J",KineticEnergy);
            O("potential-energy","J",PotentialEnergy);
            O("field-increment","J",FieldIncrement);
            O("kinetic-increment","J",KineticIncrement);
            O("potential-increment","J",PotentialIncrement);
            O("thermal-increment","J",ThermalIncrement);
            O("field-defect","J",FieldDefect);
            O("inertial-defect","J",InertialDefect);
            O("suspension-defect","J",SuspensionDefect);
            O("ambient-work","J",AmbientWork);
            O("electrical-residual","V",ElectricalResidual);
            O("mechanical-residual","N",MechanicalResidual);
            O("kinematic-residual","m",KinematicResidual);
            O("thermal-residual","J",ThermalResidual);
            O("residual-work","J",ResidualWork);
            O("closure","J",Closure);
            Observations=new ReadOnlyDictionary<string,AssemblyQuantity>(observations);
        }
    }
}
