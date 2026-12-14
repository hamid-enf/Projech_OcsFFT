using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilForcePoint
    {
        public double Position { get; }
        public double ForceFactor { get; }
        public double SpringForce { get; }
        public double Potential { get; }
        public double DifferentialStiffness { get; }
        public double BalanceCurrent { get; }
        public double BalanceVolts { get; }
        public bool InsideElectricalSupport { get; }
        internal MovingCoilForcePoint(MovingCoilModel m,double x,double kelvin)
        {
            Position=x;
            ForceFactor=m.Factor(x);
            SpringForce=m.SpringForce(x);
            Potential=m.SpringEnergy(x);
            DifferentialStiffness=m.V("stiffness")+3*m.V("cubicStiffness")*x*x;
            BalanceCurrent=SpringForce/ForceFactor;
            BalanceVolts=m.Resistance(kelvin)*BalanceCurrent;
            double total=BalanceCurrent+BalanceVolts/m.V("leakOhms");
            InsideElectricalSupport=Math.Abs(BalanceCurrent)<=m.V("maximumAmps")&&Math.Abs(total)<=m.V("maximumAmps")&&Math.Abs(BalanceVolts)<=m.V("maximumVolts");
        }
    }
    public sealed class MovingCoilForceCurve
    {
        public IReadOnlyList<MovingCoilForcePoint> Points { get; }
        public MovingCoilForceCurve(MovingCoilModel model,double kelvin,int count)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            model.RequireKelvin(kelvin);
            if(count<3||count>1001) throw new ArgumentException("Bounded separate force-law grid required.");
            double limit=model.V("maximumPosition");
            Points=Array.AsReadOnly(Enumerable.Range(0,count).Select(i=>new MovingCoilForcePoint(model,-limit+2*limit*i/(count-1),kelvin)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate declared convex suspension / reciprocal factor law\n");
            text.AppendLine("Minimum / maximum differential stiffness "+N(Points.Min(p=>p.DifferentialStiffness))+" / "+N(Points.Max(p=>p.DifferentialStiffness))+" N/m");
            text.AppendLine("Conditional static force-balance cases within electrical support "+Points.Count(p=>p.InsideElectricalSupport)+" of "+Points.Count);
            text.AppendLine("Balance current is spring force/Bl(x) at zero velocity and fixed coil temperature. It is not forced into actual graph states, does not solve finite-source loading or thermal equilibrium, and may exceed declared electrical support; those cases are explicitly flagged rather than clipped. Potential is the exact integral of the restoring-force law, not a guessed mechanical energy. Positive differential stiffness gives a convex static suspension, not a proof of coupled circuit stability. Symmetry is a declared educational assumption, not measured excursion data or hard-stop behavior.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("position_m,Bl_NpA,spring_N,potential_J,differential_stiffness_Npm,conditional_balance_A,conditional_balance_V,inside_electrical_support\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Position),N(p.ForceFactor),N(p.SpringForce),N(p.Potential),N(p.DifferentialStiffness),N(p.BalanceCurrent),N(p.BalanceVolts),p.InsideElectricalSupport?1:0));
            return text.ToString();
        }
    }
}
