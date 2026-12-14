using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilAcPoint
    {
        public double Hertz { get; }
        public Complex InputOhms { get; }
        public Complex TerminalVolts { get; }
        public Complex BranchAmps { get; }
        public Complex TotalAmps { get; }
        public Complex Velocity { get; }
        public Complex Position { get; }
        public double SourceWatts { get; }
        public double SourceHeat { get; }
        public double CoilHeat { get; }
        public double InsulationHeat { get; }
        public double SuspensionHeat { get; }
        public double AcousticWatts { get; }
        public double Closure => SourceWatts-SourceHeat-CoilHeat-InsulationHeat-SuspensionHeat-AcousticWatts;
        internal MovingCoilAcPoint(MovingCoilModel m,double hertz,double kelvin,double emfRms,double sourceOhms)
        {
            Hertz=hertz;
            Complex jw=new Complex(0,2*Math.PI*hertz);
            Complex cavity=m.V("pistonArea")*m.V("pistonArea")/(jw*m.AcousticCompliance+1/m.V("ventOhms"));
            Complex mechanical=cavity+m.V("suspensionDamping")+m.V("acousticDamping")+jw*m.V("mass")+m.V("stiffness")/jw;
            double factor=m.V("forceFactor");
            Complex coil=m.Resistance(kelvin)+jw*m.V("inductance")+factor*factor/mechanical;
            Complex admittance=1/coil+1/m.V("leakOhms")+jw*m.V("pinFarads");
            InputOhms=1/admittance;
            TotalAmps=emfRms/(sourceOhms+InputOhms);
            TerminalVolts=InputOhms*TotalAmps;
            BranchAmps=TerminalVolts/coil;
            Velocity=factor*BranchAmps/mechanical;
            Position=Velocity/jw;
            double Square(Complex value) => value.Real*value.Real+value.Imaginary*value.Imaginary;
            SourceWatts=emfRms*TotalAmps.Real;
            SourceHeat=sourceOhms*Square(TotalAmps);
            CoilHeat=m.Resistance(kelvin)*Square(BranchAmps);
            InsulationHeat=Square(TerminalVolts)/m.V("leakOhms");
            SuspensionHeat=m.V("suspensionDamping")*Square(Velocity);
            Complex pressure=m.V("pistonArea")*Velocity/(jw*m.AcousticCompliance+1/m.V("ventOhms"));
            AcousticWatts=m.V("acousticDamping")*Square(Velocity)+Square(pressure)/m.V("ventOhms");
        }
    }
    public sealed class MovingCoilAcCurve
    {
        public IReadOnlyList<MovingCoilAcPoint> Points { get; }
        public double Kelvin { get; }
        public double ConditionalMechanicalResonance { get; }
        public MovingCoilAcCurve(MovingCoilModel model,double firstHz,double lastHz,int count,double kelvin,double emfRms,double sourceOhms)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            if(!double.IsFinite(firstHz)||!double.IsFinite(lastHz)||firstHz<=0||firstHz>=lastHz||lastHz>1e9||count<2||count>10001) throw new ArgumentException("Bounded positive logarithmic frequency grid required.");
            if(!double.IsFinite(emfRms)||emfRms<=0||!double.IsFinite(sourceOhms)||sourceOhms<=0||sourceOhms>1e12) throw new ArgumentException("Explicit finite positive RMS source and source resistance required.");
            model.RequireKelvin(kelvin);
            Kelvin=kelvin;
            ConditionalMechanicalResonance=Math.Sqrt(model.V("stiffness")/model.V("mass"))/(2*Math.PI);
            Points=Array.AsReadOnly(Enumerable.Range(0,count).Select(i=>new MovingCoilAcPoint(model,Math.Exp(Math.Log(firstHz)+(Math.Log(lastHz)-Math.Log(firstHz))*i/(count-1)),kelvin,emfRms,sourceOhms)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate centered small-signal moving-coil AC network\n");
            text.AppendLine("Frozen coil temperature "+N(Kelvin)+" K; uncoupled mechanical sqrt(K/M)/(2pi) "+N(ConditionalMechanicalResonance)+" Hz");
            text.AppendLine("Largest sampled RMS displacement "+N(Points.Max(p=>p.Position.Magnitude))+" m; largest sampled acoustic viscous power "+N(Points.Max(p=>p.AcousticWatts))+" W");
            text.AppendLine("Maximum absolute real-power closure "+N(Points.Max(p=>Math.Abs(p.Closure)))+" W");
            text.AppendLine("Phasors are RMS. Centered zero-current linearization uses Bl(0) and linear stiffness only, with frozen temperature. Finite compressive back-volume and resistive leak, coil inductance, mass, suspension, damping and parallel electrical field/leakage remain. Finite source resistance loads the actual AC input impedance. Cubic stiffness, excursion-dependent Bl and self-heating are not silently included in this separate linear curve. Conditional phasors can exceed nonlinear support; they are not installed as actual trajectory states or presented as safe amplitudes. Acoustic power is lumped viscous export, not pressure, SPL or a room transfer function.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Hz,input_R_ohm,input_X_ohm,terminal_real_Vrms,terminal_imag_Vrms,branch_real_Arms,branch_imag_Arms,velocity_real_mpsrms,velocity_imag_mpsrms,position_rms_m,source_W,source_heat_W,coil_heat_W,insulation_W,suspension_W,acoustic_W,closure_W\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Hertz),N(p.InputOhms.Real),N(p.InputOhms.Imaginary),N(p.TerminalVolts.Real),N(p.TerminalVolts.Imaginary),N(p.BranchAmps.Real),N(p.BranchAmps.Imaginary),N(p.Velocity.Real),N(p.Velocity.Imaginary),N(p.Position.Magnitude),N(p.SourceWatts),N(p.SourceHeat),N(p.CoilHeat),N(p.InsulationHeat),N(p.SuspensionHeat),N(p.AcousticWatts),N(p.Closure)));
            return text.ToString();
        }
    }
}
