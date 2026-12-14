using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BrushMotorLocalResponse
    {
        public double Hertz { get; }
        public double ActualSeconds { get; }
        public Complex Current { get; }
        public Complex Speed { get; }
        public Complex Angle { get; }
        public Complex Kelvin { get; }
        public Complex TerminalVolts { get; }
        public Complex BackEmf { get; }
        public Complex MotorHeat { get; }
        public Complex? TerminalImpedance => Current.Magnitude>1e-20?TerminalVolts/Current:null;
        public double ElectricalResidual { get; }
        public double MechanicalResidual { get; }
        public double KinematicResidual { get; }
        public double ThermalResidual { get; }
        public bool IncludesThermalFeedback { get; }
        public BrushMotorLocalResponse(PhysicalAssemblyRun run,string component,int index,double hertz,double sourceOhms,Complex sourceVolts,Complex shaftTorque,Complex ambient,bool thermalFeedback)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted motor operating endpoint required for a separate local response.");
            if(!double.IsFinite(hertz)||hertz<0||hertz>1e8||!double.IsFinite(sourceOhms)||sourceOhms<.001||sourceOhms>1e9)
                throw new ArgumentException("Explicit bounded local frequency and finite differential Thevenin resistance required.");
            foreach(var phasor in new[] {sourceVolts,shaftTorque,ambient})
                if(!double.IsFinite(phasor.Real)||!double.IsFinite(phasor.Imaginary)) throw new ArgumentException("Finite explicit local source/shaft/ambient phasors required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Motor?.Model??throw new ArgumentException("Actual retained reciprocal motor required.");
            var point=new BrushMotorInterval(run,component,index);
            double angle=point.Angle;
            if(m.Load.V("stopStiffness")>0&&(Math.Abs(angle-m.Load.V("lowerStop"))<1e-9||Math.Abs(angle-m.Load.V("upperStop"))<1e-9))
                throw new ArgumentException("Local tangent at the exact unilateral spring corner is not unique.");
            double r=m.Resistance(point.Kelvin),di=m.BrushSlope(point.Amps);
            double dMotor=m.MotorDragSlope(point.Speed),dLoad=m.Load.DragSlope(point.Speed),stiffness=m.Load.TangentStiffness(angle);
            if(hertz==0&&stiffness==0) throw new ArgumentException("Free shaft absolute angle has a DC integrator; no hidden position grounding is added.");
            double heatI=2*r*point.Amps+m.BrushVoltage(point.Amps)+point.Amps*di;
            double heatW=m.MotorDrag(point.Speed)+point.Speed*dMotor;
            double heatT=m.ResistanceSlope*point.Amps*point.Amps;
            Complex s=Complex.ImaginaryOne*2*Math.PI*hertz;
            var matrix=new Complex[4,4];
            var rhs=new[] {sourceVolts,shaftTorque,Complex.Zero,m.V("ambientConductance")*ambient};
            matrix[0,0]=sourceOhms+r+di+s*m.V("inductance");
            matrix[0,1]=m.V("constant");
            matrix[0,3]=thermalFeedback?m.ResistanceSlope*point.Amps:0;
            matrix[1,0]=-m.V("constant");
            matrix[1,1]=s*m.Inertia+dMotor+dLoad;
            matrix[1,2]=stiffness;
            matrix[2,1]=-1;
            matrix[2,2]=s;
            matrix[3,0]=-heatI;
            matrix[3,1]=-heatW;
            matrix[3,3]=s*m.V("thermalCapacity")+m.V("ambientConductance")-(thermalFeedback?heatT:0);
            var solved=InstrumentationComplexSystem.Solve(matrix,rhs);
            Hertz=hertz;
            ActualSeconds=point.End;
            Current=solved[0];
            Speed=solved[1];
            Angle=solved[2];
            Kelvin=solved[3];
            TerminalVolts=sourceVolts-sourceOhms*Current;
            BackEmf=m.V("constant")*Speed;
            MotorHeat=heatI*Current+heatW*Speed+(thermalFeedback?heatT*Kelvin:Complex.Zero);
            IncludesThermalFeedback=thermalFeedback;
            ElectricalResidual=((r+di+s*m.V("inductance"))*Current+m.V("constant")*Speed+(thermalFeedback?m.ResistanceSlope*point.Amps*Kelvin:Complex.Zero)-TerminalVolts).Magnitude;
            MechanicalResidual=(-m.V("constant")*Current+(s*m.Inertia+dMotor+dLoad)*Speed+stiffness*Angle-shaftTorque).Magnitude;
            KinematicResidual=(s*Angle-Speed).Magnitude;
            ThermalResidual=((s*m.V("thermalCapacity")+m.V("ambientConductance"))*Kelvin-MotorHeat-m.V("ambientConductance")*ambient).Magnitude;
        }
        public string Describe()
        {
            string C(Complex value) => value.Real.ToString("G17",CultureInfo.InvariantCulture)+" + j("+value.Imaginary.ToString("G17",CultureInfo.InvariantCulture)+")";
            var text=new StringBuilder("Separate local reciprocal motor electromechanical/thermal response\n");
            text.AppendLine("Frozen actual endpoint "+ActualSeconds.ToString("G17",CultureInfo.InvariantCulture)+" s; frequency "+Hertz.ToString("G17",CultureInfo.InvariantCulture)+" Hz; thermal feedback = "+IncludesThermalFeedback);
            text.AppendLine("Peak phasors: terminal "+C(TerminalVolts)+" V; current "+C(Current)+" A; back-EMF "+C(BackEmf)+" V");
            text.AppendLine("Speed "+C(Speed)+" rad/s; position "+C(Angle)+" rad; temperature "+C(Kelvin)+" K; motor heat "+C(MotorHeat)+" W");
            text.AppendLine("Terminal impedance = "+(TerminalImpedance.HasValue?C(TerminalImpedance.Value)+" ohm":"Unavailable: zero incremental current"));
            text.AppendLine("Electrical/mechanical/kinematic/thermal residual magnitudes = "+ElectricalResidual.ToString("G17",CultureInfo.InvariantCulture)+" V / "+MechanicalResidual.ToString("G17",CultureInfo.InvariantCulture)+" N*m / "+KinematicResidual.ToString("G17",CultureInfo.InvariantCulture)+" rad/s / "+ThermalResidual.ToString("G17",CultureInfo.InvariantCulture)+" W");
            text.AppendLine("The selected motor is terminated by the EXPLICIT user Thevenin R/source, not automatically reduced from its bridge/bus. Operating coefficients are frozen at the actual endpoint; angle/speed/temperature perturbations are solved, not frozen. This is not a PWM-averaged whole-drive loop, Floquet model, nonlinear startup, speed stability certificate or material/noise calibration. Thermal-feedback OFF retains one-way heat/temperature response but removes R(T) feedback and heat-temperature self coupling. Nonunique stop corners and free-angle DC singularity are refused.");
            return text.ToString();
        }
    }
    public sealed class BrushMotorFrequencySweep
    {
        public IReadOnlyList<BrushMotorLocalResponse> Points { get; }
        public BrushMotorFrequencySweep(PhysicalAssemblyRun run,string component,int index,double first,double last,int count,double sourceOhms,Complex source,Complex shaft,Complex ambient,bool thermal)
        {
            if(!double.IsFinite(first)||!double.IsFinite(last)||first<=0||last<first||last>1e8||count<2||count>128)
                throw new ArgumentException("Explicit positive bounded logarithmic sweep and 2..128 retained frequencies required.");
            var rows=new List<BrushMotorLocalResponse>();
            for(int i=0;i<count;i++)
            {
                double f=Math.Exp(Math.Log(first)+(Math.Log(last)-Math.Log(first))*i/(count-1));
                rows.Add(new BrushMotorLocalResponse(run,component,index,f,sourceOhms,source,shaft,ambient,thermal));
            }
            Points=rows.AsReadOnly();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Hz,current_real_A,current_imag_A,speed_real_rad_s,speed_imag_rad_s,angle_real_rad,angle_imag_rad,kelvin_real,kelvin_imag,terminal_real_V,terminal_imag_V,electrical_residual_V,mechanical_residual_Nm,kinematic_residual_rad_s,thermal_residual_W\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Hertz),N(p.Current.Real),N(p.Current.Imaginary),N(p.Speed.Real),N(p.Speed.Imaginary),N(p.Angle.Real),N(p.Angle.Imaginary),N(p.Kelvin.Real),N(p.Kelvin.Imaginary),N(p.TerminalVolts.Real),N(p.TerminalVolts.Imaginary),N(p.ElectricalResidual),N(p.MechanicalResidual),N(p.KinematicResidual),N(p.ThermalResidual)));
            return text.ToString();
        }
    }
}
