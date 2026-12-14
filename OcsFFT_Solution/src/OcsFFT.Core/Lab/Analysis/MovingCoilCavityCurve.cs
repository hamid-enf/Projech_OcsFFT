using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilCavityPoint
    {
        public double Hertz { get; }
        public Complex Pressure { get; }
        public Complex PistonFlow { get; }
        public Complex VentFlow { get; }
        public Complex CompressionFlow { get; }
        public Complex MechanicalLoad { get; }
        public Complex FlowResidual => PistonFlow-VentFlow-CompressionFlow;
        public double PistonPower { get; }
        public double VentHeat { get; }
        public double MeanStoredEnergy { get; }
        public double RealPowerResidual => PistonPower-VentHeat;
        internal MovingCoilCavityPoint(MovingCoilModel m,double hz,double velocityRms)
        {
            Hertz=hz;
            Complex jw=new Complex(0,2*Math.PI*hz);
            PistonFlow=new Complex(m.V("pistonArea")*velocityRms,0);
            Pressure=PistonFlow/(1/m.V("ventOhms")+jw*m.AcousticCompliance);
            VentFlow=Pressure/m.V("ventOhms");
            CompressionFlow=jw*m.AcousticCompliance*Pressure;
            MechanicalLoad=m.V("pistonArea")*m.V("pistonArea")/(1/m.V("ventOhms")+jw*m.AcousticCompliance);
            PistonPower=(Pressure*Complex.Conjugate(PistonFlow)).Real;
            VentHeat=Pressure.Magnitude*Pressure.Magnitude/m.V("ventOhms");
            MeanStoredEnergy=.5*m.AcousticCompliance*Pressure.Magnitude*Pressure.Magnitude;
        }
    }
    public sealed class MovingCoilCavityCurve
    {
        public IReadOnlyList<MovingCoilCavityPoint> Points { get; }
        public double LeakCornerHz { get; }
        public double VelocityRms { get; }
        public MovingCoilCavityCurve(MovingCoilModel m,double firstHz,double lastHz,int count,double velocityRms)
        {
            if(m==null) throw new ArgumentNullException(nameof(m));
            if(!double.IsFinite(firstHz)||!double.IsFinite(lastHz)||firstHz<=0||firstHz>=lastHz||lastHz>1e9||count<2||count>1001) throw new ArgumentException("Bounded positive logarithmic cavity curve required.");
            if(!double.IsFinite(velocityRms)||velocityRms<=0||velocityRms>m.V("maximumVelocity")) throw new ArgumentException("Explicit positive supported conditional RMS velocity required.");
            LeakCornerHz=1/(2*Math.PI*m.AcousticCompliance*m.V("ventOhms"));
            VelocityRms=velocityRms;
            Points=Array.AsReadOnly(Enumerable.Range(0,count).Select(i=>new MovingCoilCavityPoint(m,Math.Exp(Math.Log(firstHz)+(Math.Log(lastHz)-Math.Log(firstHz))*i/(count-1)),velocityRms)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate linear back-cavity harmonic load\n");
            text.AppendLine("Conditional imposed RMS piston velocity "+N(VelocityRms)+" m/s; resistive-leak corner "+N(LeakCornerHz)+" Hz");
            text.AppendLine("Largest conditional RMS gauge pressure "+N(Points.Max(p=>p.Pressure.Magnitude))+" Pa; maximum flow residual "+N(Points.Max(p=>p.FlowResidual.Magnitude))+" m³/s");
            text.AppendLine("Maximum real piston-power minus vent-loss residual "+N(Points.Max(p=>Math.Abs(p.RealPowerResidual)))+" W");
            text.AppendLine("This is a SEPARATE frequency-domain boundary exercise with imposed velocity, not the actual transducer motion. The full transient stamps pressure and velocity simultaneously. Low-frequency leak yields a primarily resistive mechanical load; above the leak corner compressive storage approaches added stiffness. No port mass, tube resonance, pressure microphone, room SPL or nonlinear flow is included. Conditional pressure may exceed declared transient support and is not installed or clipped into the physical graph. Mean stored energy is period-average .5*Ca*|p_RMS|²; reactive exchange is not dissipated power.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Hz,pressure_real_Parms,pressure_imag_Parms,mechanical_R_Nspm,mechanical_X_Nspm,flow_residual_magnitude_m3ps,piston_W,vent_W,mean_stored_J,real_power_residual_W\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Hertz),N(p.Pressure.Real),N(p.Pressure.Imaginary),N(p.MechanicalLoad.Real),N(p.MechanicalLoad.Imaginary),N(p.FlowResidual.Magnitude),N(p.PistonPower),N(p.VentHeat),N(p.MeanStoredEnergy),N(p.RealPowerResidual)));
            return text.ToString();
        }
    }
}
