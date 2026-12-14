using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorCharacteristicPoint
    {
        public double Speed { get; }
        public bool WithinCurrentSupport { get; }
        public double? Amps { get; }
        public double? TerminalVolts { get; }
        public double? ElectromagneticTorque { get; }
        public double? AvailableShaftTorque { get; }
        public double? RequiredDynamometerTorque { get; }
        public double? MotorHeat { get; }
        public double? LoadHeat { get; }
        public double? SourceExportWatts { get; }
        public double? MotorTerminalWatts { get; }
        public double? SourceResistorHeat { get; }
        public double? VoltageResidual { get; }
        public double? FrozenStatePowerClosure { get; }
        internal MotorCharacteristicPoint(BrushMotorModel model,double speed,double kelvin,double angle,double sourceVolts,double sourceOhms,double externalTorque)
        {
            Speed=speed;
            double resistance=model.Resistance(kelvin),target=sourceVolts-model.V("constant")*speed;
            double limit=model.V("maximumCurrent");
            double F(double amps) => (resistance+sourceOhms)*amps+model.BrushVoltage(amps)-target;
            double low=-limit,high=limit;
            if(F(low)>0||F(high)<0) return;
            for(int iteration=0;iteration<90;iteration++)
            {
                double middle=(low+high)*.5;
                if(F(middle)>0) high=middle;
                else low=middle;
            }
            double current=(low+high)*.5,voltage=sourceVolts-sourceOhms*current;
            if(Math.Abs(voltage)>model.V("maximumVoltage")) return;
            double torque=model.V("constant")*current;
            double motorDrag=model.MotorDrag(speed),loadDrag=model.Load.Drag(speed),spring=model.Load.Restoring(angle);
            double heat=resistance*current*current+model.BrushVoltage(current)*current+motorDrag*speed;
            double loadHeat=loadDrag*speed;
            double dynamometer=torque+externalTorque-motorDrag-loadDrag-spring;
            WithinCurrentSupport=true;
            Amps=current;
            TerminalVolts=voltage;
            ElectromagneticTorque=torque;
            AvailableShaftTorque=torque-motorDrag;
            RequiredDynamometerTorque=-dynamometer;
            MotorHeat=heat;
            LoadHeat=loadHeat;
            SourceExportWatts=sourceVolts*current;
            MotorTerminalWatts=voltage*current;
            SourceResistorHeat=sourceOhms*current*current;
            VoltageResidual=F(current);
            FrozenStatePowerClosure=voltage*current+externalTorque*speed-dynamometer*speed-spring*speed-heat-loadHeat;
        }
    }
    public sealed class BrushMotorCharacteristic
    {
        public IReadOnlyList<MotorCharacteristicPoint> Points { get; }
        public double Kelvin { get; }
        public double Angle { get; }
        public double SourceVolts { get; }
        public double SourceOhms { get; }
        public double ExternalTorque { get; }
        public int UnsupportedCount { get; }
        public BrushMotorCharacteristic(BrushMotorModel model,double firstSpeed,double lastSpeed,int count,double kelvin,double angle,double sourceVolts,double sourceOhms,double externalTorque)
        {
            if(model==null||!double.IsFinite(firstSpeed)||!double.IsFinite(lastSpeed)||lastSpeed<=firstSpeed||count<2||count>256)
                throw new ArgumentException("Explicit bounded motor characteristic speed interval and 2..256 points required.");
            if(!double.IsFinite(sourceVolts)||Math.Abs(sourceVolts)>model.V("maximumVoltage")||!double.IsFinite(sourceOhms)||sourceOhms<.001||sourceOhms>1e9)
                throw new ArgumentException("Explicit finite-source characteristic termination required.");
            InstrumentedInputs.Range(externalTorque,-model.Load.V("maximumTorque"),model.Load.V("maximumTorque"),"Independent characteristic shaft source support");
            model.RequireState(0,firstSpeed,angle,kelvin);
            model.RequireState(0,lastSpeed,angle,kelvin);
            var rows=new List<MotorCharacteristicPoint>();
            for(int index=0;index<count;index++)
            {
                double speed=firstSpeed+(lastSpeed-firstSpeed)*index/(count-1);
                rows.Add(new MotorCharacteristicPoint(model,speed,kelvin,angle,sourceVolts,sourceOhms,externalTorque));
            }
            Points=rows.AsReadOnly();
            Kelvin=kelvin;
            Angle=angle;
            SourceVolts=sourceVolts;
            SourceOhms=sourceOhms;
            ExternalTorque=externalTorque;
            UnsupportedCount=rows.Count(p=>!p.WithinCurrentSupport);
        }
        public string Describe()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unavailable/outside current or voltage support";
            var text=new StringBuilder("Separate prescribed-speed / frozen-temperature motor characteristic slice\n");
            text.AppendLine("Explicit source "+N(SourceVolts)+" V / "+N(SourceOhms)+" ohm; held temperature "+N(Kelvin)+" K; angle slice "+N(Angle)+" rad; shaft source "+N(ExternalTorque)+" N*m");
            text.AppendLine("Hypothetical dynamometer points = "+Points.Count+"; outside supported current/terminal voltage = "+UnsupportedCount);
            foreach(var p in Points)
                text.AppendLine(N(p.Speed)+" rad/s | "+N(p.Amps)+" A | "+N(p.TerminalVolts)+" V | torque "+N(p.ElectromagneticTorque)+" N*m | required external dynamometer "+N(p.RequiredDynamometerTorque)+" N*m | heat "+N(p.MotorHeat)+" W | algebraic power closure "+N(p.FrozenStatePowerClosure)+" W");
            text.AppendLine("A bounded scalar monotone current equation is solved for each EXPLICIT prescribed dynamometer speed. This slice is separate from MAIN and never forces its shaft motion. Temperature and position are held for coefficient evaluation; a nonzero-speed spring slice is not a permanent mechanical equilibrium, and spring power remains explicit. Thermal balance, acceleration, inductive dynamics, commutation and controller operation are not solved by this characteristic. Unsupported points stay unavailable; no current clipping or extrapolated manufacturer curve is produced.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("speed_rad_s,supported,current_A,terminal_V,electromagnetic_Nm,available_shaft_Nm,required_dynamometer_Nm,motor_heat_W,load_heat_W,source_export_W,motor_terminal_W,source_resistor_heat_W,voltage_residual_V,frozen_power_closure_W\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Speed),p.WithinCurrentSupport?"true":"false",N(p.Amps),N(p.TerminalVolts),N(p.ElectromagneticTorque),N(p.AvailableShaftTorque),N(p.RequiredDynamometerTorque),N(p.MotorHeat),N(p.LoadHeat),N(p.SourceExportWatts),N(p.MotorTerminalWatts),N(p.SourceResistorHeat),N(p.VoltageResidual),N(p.FrozenStatePowerClosure)));
            return text.ToString();
        }
    }
}
