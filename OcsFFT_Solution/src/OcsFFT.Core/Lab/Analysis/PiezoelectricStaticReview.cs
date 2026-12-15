using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PiezoelectricStaticPoint
    {
        public double Volts { get; }
        public double OpposingForce { get; }
        public double Position { get; }
        public double ForceResidual { get; }
        public double PositionPerVolt { get; }
        public double PositionPerOpposingForce { get; }
        public double RelaxedCharge { get; }
        public double RelaxedDifferentialFarads { get; }
        public double LeakageAmps { get; }
        public double LeakageHeat { get; }
        public double SpringEnergy { get; }
        public bool IsBracketed { get; }
        internal PiezoelectricStaticPoint(PiezoelectricModel m,double volts,double force)
        {
            m.RequireVolts(volts);
            m.RequireForce(force);
            Volts=volts;
            OpposingForce=force;
            double lower=-m.V("maximumPosition"),upper=m.V("maximumPosition");
            double target=m.Force(volts)-force;
            IsBracketed=target>=m.SpringForce(lower)&&target<=m.SpringForce(upper);
            if(!IsBracketed) throw new ArgumentException("Declared static piezo balance lies outside displacement support; no stop/clamp is substituted.");
            for(int i=0;i<100;i++)
            {
                double middle=(lower+upper)*.5;
                if(m.SpringForce(middle)<target) lower=middle;
                else upper=middle;
            }
            Position=(lower+upper)*.5;
            ForceResidual=m.SpringForce(Position)-target;
            double tangent=m.SpringSlope(Position);
            PositionPerVolt=m.V("coupling")/tangent;
            PositionPerOpposingForce=-1/tangent;
            RelaxedCharge=m.Charge(volts,Position)+m.V("absorptionFarads")*volts;
            RelaxedDifferentialFarads=m.V("clampedFarads")+m.V("absorptionFarads")+m.V("coupling")*PositionPerVolt;
            LeakageAmps=volts/m.V("leakOhms");
            LeakageHeat=volts*LeakageAmps;
            SpringEnergy=m.SpringEnergy(Position);
        }
    }
    public sealed class PiezoelectricStaticReview
    {
        public IReadOnlyList<PiezoelectricStaticPoint> Points { get; }
        public double Kelvin { get; }
        public PiezoelectricStaticReview(PiezoelectricModel model,double kelvin,double force,IEnumerable<double> voltages)
        {
            if(model==null||voltages==null) throw new ArgumentNullException();
            model.RequireKelvin(kelvin);
            Kelvin=kelvin;
            var values=voltages.Take(1001).ToArray();
            if(values.Length<2||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct declared static voltages required.");
            Points=Array.AsReadOnly(values.Select(v=>new PiezoelectricStaticPoint(model,v,force)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared ideal-voltage static piezo force balance; not an actual graph equilibrium\n");
            text.AppendLine("Declared temperature context "+N(Kelvin)+" K; maximum scalar bracket force residual "+N(Points.Max(p=>Math.Abs(p.ForceResidual)))+" N");
            text.AppendLine("Displacement range "+N(Points.Min(p=>p.Position))+" .. "+N(Points.Max(p=>p.Position))+" m; relaxed differential charge slope range "+N(Points.Min(p=>p.RelaxedDifferentialFarads))+" .. "+N(Points.Max(p=>p.RelaxedDifferentialFarads))+" F");
            text.AppendLine("Monotone convex spring balance is inverted only on the declared coordinate domain. At zero velocity external/internal damping vanish; dielectric absorption is relaxed to terminal voltage. RelaxedCharge includes the distinct absorption capacitor in addition to the terminal clamped-plus-motion charge contract. Leakage requires a continuously supplying ideal terminal voltage boundary. Finite source resistance, external load and thermal balance are not solved; declared Kelvin is context rather than a newly inferred thermal steady state. This is not a manufacturer stroke/blocked-force rating, nonlinear dielectric calibration, collision model or transient trajectory.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("volts,opposing_force_N,static_position_m,force_residual_N,dx_dV_m_V,dx_dForce_m_N,total_relaxed_charge_C,total_relaxed_charge_slope_F,leakage_A,leakage_heat_W,spring_energy_J,bracketed\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Volts),N(p.OpposingForce),N(p.Position),N(p.ForceResidual),N(p.PositionPerVolt),N(p.PositionPerOpposingForce),N(p.RelaxedCharge),N(p.RelaxedDifferentialFarads),N(p.LeakageAmps),N(p.LeakageHeat),N(p.SpringEnergy),p.IsBracketed));
            return text.ToString();
        }
    }
}
