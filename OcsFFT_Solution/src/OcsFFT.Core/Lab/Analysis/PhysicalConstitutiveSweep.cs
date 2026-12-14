using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalConstitutivePoint
    {
        public double State { get; }
        public double Storage { get; }
        public double Differential { get; }
        public double Energy { get; }
        public double Headroom { get; }
        internal PhysicalConstitutivePoint(double state,double storage,double differential,double energy,double headroom)
        {
            foreach(double value in new[] {state,storage,differential,energy,headroom})
                if(!double.IsFinite(value)) throw new ArgumentException("Finite represented constitutive sample required.");
            State=state;
            Storage=storage;
            Differential=differential;
            Energy=energy;
            Headroom=headroom;
        }
    }
    public sealed class PhysicalConstitutiveSweep
    {
        public string Title { get; }
        public string StateUnit { get; }
        public string StorageUnit { get; }
        public string DifferentialUnit { get; }
        public bool IsThermal { get; }
        public IReadOnlyList<PhysicalConstitutivePoint> Points { get; }
        public string Interpretation { get; }
        private PhysicalConstitutiveSweep(string title,string stateUnit,string storageUnit,string differentialUnit,bool thermal,IEnumerable<PhysicalConstitutivePoint> points,string interpretation)
        {
            Title=title;
            StateUnit=stateUnit;
            StorageUnit=storageUnit;
            DifferentialUnit=differentialUnit;
            IsThermal=thermal;
            Points=Array.AsReadOnly(points.ToArray());
            Interpretation=interpretation;
            if(Points.Count<2||Points.Count>2049) throw new ArgumentException("Bounded explicit constitutive curve required.");
            for(int index=1;index<Points.Count;index++)
                if(Points[index].State<=Points[index-1].State) throw new ArgumentException("Strictly increasing constitutive abscissa required.");
        }
        public static PhysicalConstitutiveSweep Storage(InfrastructureBranch branch,double minimum,double maximum,int intervals=256)
        {
            var law=branch?.StorageLaw??throw new ArgumentException("Actual retained reversible nonlinear branch required.");
            RequireRange(minimum,maximum,intervals);
            if(Math.Abs(minimum)>law.MaximumState.Selected||Math.Abs(maximum)>law.MaximumState.Selected)
                throw new ArgumentException("Requested curve extends outside accepted physical storage domain.");
            var points=new List<PhysicalConstitutivePoint>();
            for(int index=0;index<=intervals;index++)
            {
                double state=index==intervals?maximum:minimum+(maximum-minimum)*index/intervals;
                law.Validate(state);
                points.Add(new PhysicalConstitutivePoint(state,law.Storage(branch.Value,state),law.Differential(branch.Value,state),law.Energy(branch.Value,state),law.MaximumState.Selected-Math.Abs(state)));
            }
            bool capacitor=law.Kind==Enf.OcsFFT.Core.Lab.Solver.ElementKind.Capacitor;
            return new PhysicalConstitutiveSweep(branch.Origin+" | "+(capacitor?"Q(V)":"flux(I)"),capacitor?"V":"A",capacitor?"C":"Wb",capacitor?"F":"H",false,points,
                "Retained reversible monotone material law. Differential is dQ/dV or dFlux/dI; energy is the integral of state*dStorage, never one half of differential C/L times state squared. This is not hysteresis, aging, breakdown, damage or manufacturer calibration.");
        }
        public static PhysicalConstitutiveSweep Thermal(InfrastructureBranch branch,double minimumKelvin,double maximumKelvin,int intervals=256)
        {
            var law=branch?.ThermalLaw??throw new ArgumentException("Actual retained heated resistor branch required.");
            RequireRange(minimumKelvin,maximumKelvin,intervals);
            if(minimumKelvin<law.InitialKelvin||maximumKelvin>law.CeilingKelvin)
                throw new ArgumentException("Thermal curve must stay in the retained ambient-to-model-ceiling heating domain.");
            var points=new List<PhysicalConstitutivePoint>();
            for(int index=0;index<=intervals;index++)
            {
                double kelvin=index==intervals?maximumKelvin:minimumKelvin+(maximumKelvin-minimumKelvin)*index/intervals;
                law.Validate(kelvin);
                points.Add(new PhysicalConstitutivePoint(kelvin,law.Resistance(kelvin),law.AmbientWatts(kelvin),law.Stored(kelvin),law.CeilingKelvin-kelvin));
            }
            return new PhysicalConstitutiveSweep(branch.Origin+" | thermal/TCR","K","ohm","W",true,points,
                "Independent static sections of the retained thermal law: R(T), ambient heat exchange and thermal energy above initial ambient. This is not a transient run or an equilibrium-temperature prediction. The actual solve couples Joule heating to the same temperature unknown.");
        }
        private static void RequireRange(double minimum,double maximum,int intervals)
        {
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||maximum<=minimum||intervals<8||intervals>2048)
                throw new ArgumentException("Finite increasing state window and 8..2048 curve intervals required.");
        }
        public double Interpolate(double state,string ordinate)
        {
            if(!double.IsFinite(state)||state<Points[0].State||state>Points.Last().State)
                throw new ArgumentException("Constitutive cursor is outside the displayed retained domain.");
            double Value(PhysicalConstitutivePoint p) => ordinate switch {
                "storage"=>p.Storage,
                "differential"=>p.Differential,
                "energy"=>p.Energy,
                "headroom"=>p.Headroom,
                _=>throw new ArgumentException("Choose a named actual curve ordinate.")
            };
            if(state==Points[0].State) return Value(Points[0]);
            for(int index=1;index<Points.Count;index++)
                if(state<=Points[index].State)
                {
                    var a=Points[index-1];
                    var b=Points[index];
                    double fraction=(state-a.State)/(b.State-a.State);
                    return Value(a)+(Value(b)-Value(a))*fraction;
                }
            return Value(Points.Last());
        }
        public string Describe()
        {
            var text=new StringBuilder(Title+"\n"+Interpretation+"\n");
            text.Append(Points.Count).Append(" displayed material samples; state ").Append(N(Points[0].State)).Append("..").Append(N(Points.Last().State)).Append(' ').AppendLine(StateUnit);
            text.Append("Storage/R range: ").Append(N(Points.Min(p=>p.Storage))).Append("..").Append(N(Points.Max(p=>p.Storage))).Append(' ').AppendLine(StorageUnit);
            text.Append("Differential/ambient range: ").Append(N(Points.Min(p=>p.Differential))).Append("..").Append(N(Points.Max(p=>p.Differential))).Append(' ').AppendLine(DifferentialUnit);
            text.Append("Stored energy range: ").Append(N(Points.Min(p=>p.Energy))).Append("..").Append(N(Points.Max(p=>p.Energy))).AppendLine(" J");
            text.AppendLine("A display cursor interpolates only this sampled graphic. Accepted state equations evaluate the original retained analytic law, not this plot table.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("state_"+StateUnit+",storage_or_resistance_"+StorageUnit+",differential_or_ambient_"+DifferentialUnit+",stored_J,domain_headroom_"+StateUnit+"\n");
            foreach(var p in Points)
                text.Append(N(p.State)).Append(',').Append(N(p.Storage)).Append(',').Append(N(p.Differential)).Append(',').Append(N(p.Energy)).Append(',').Append(N(p.Headroom)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
