using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorDerivativeWitness
    {
        public string Quantity { get; }
        public string Variable { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double CentralProbe { get; }
        public bool CrossesStopCorner { get; }
        public double AbsoluteDifference => Math.Abs(Analytic-CentralProbe);
        public double ScaledDifference => AbsoluteDifference/Math.Max(1e-20,Math.Max(Math.Abs(Analytic),Math.Abs(CentralProbe)));
        internal MotorDerivativeWitness(string quantity,string variable,string unit,double analytic,double central,bool corner)
        {
            Quantity=quantity;
            Variable=variable;
            Unit=unit;
            Analytic=analytic;
            CentralProbe=central;
            CrossesStopCorner=corner;
        }
    }
    public sealed class BrushMotorDifferentialReview
    {
        public IReadOnlyList<MotorDerivativeWitness> Witnesses { get; }
        public BrushMotorDifferentialReview(PhysicalAssemblyRun run,string component,int index,double currentProbe,double speedProbe,double angleProbe,double temperatureProbe)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted motor operating endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Motor?.Model??throw new ArgumentException("Actual motor required.");
            var s=run.Samples[index];
            double i=s.State(run.Layout,part,BrushMotorModel.Current),w=s.State(run.Layout,part,BrushMotorModel.Speed);
            double angle=s.State(run.Layout,part,BrushMotorModel.Angle),t=s.State(run.Layout,part,BrushMotorModel.Temperature);
            var point=new[] {i,w,angle,t};
            var probes=new[] {currentProbe,speedProbe,angleProbe,temperatureProbe};
            foreach(double probe in probes)
                if(!double.IsFinite(probe)||probe<=0) throw new ArgumentException("Explicit positive finite independent local derivative probe widths required.");
            for(int j=0;j<4;j++)
            {
                var a=(double[])point.Clone();
                var b=(double[])point.Clone();
                a[j]-=probes[j];
                b[j]+=probes[j];
                m.RequireState(a[0],a[1],a[2],a[3]);
                m.RequireState(b[0],b[1],b[2],b[3]);
            }
            bool corner=m.Load.V("stopStiffness")>0&&
                (angle-angleProbe<=m.Load.V("lowerStop")&&angle+angleProbe>=m.Load.V("lowerStop")||
                 angle-angleProbe<=m.Load.V("upperStop")&&angle+angleProbe>=m.Load.V("upperStop"));
            double r=m.Resistance(t),rT=m.ResistanceSlope;
            double drag=m.MotorDrag(w),motorSlope=m.MotorDragSlope(w),load=m.Load.Drag(w),loadSlope=m.Load.DragSlope(w);
            double brush=m.BrushVoltage(i),brushSlope=m.BrushSlope(i),spring=m.Load.Restoring(angle),stiffness=m.Load.TangentStiffness(angle);
            var analytic=new[,] {
                {r+brushSlope,m.V("constant"),0,rT*i},
                {m.V("constant"),-motorSlope-loadSlope,-stiffness,0},
                {2*r*i+brush+i*brushSlope,drag+w*motorSlope,0,rT*i*i},
                {0,load+w*loadSlope,0,0},
                {0,0,spring,0}
            };
            double[] Evaluate(double[] x)
            {
                double current=x[0],speed=x[1],position=x[2],kelvin=x[3];
                double resistance=m.V("resistance")*(1+m.V("resistanceAlpha")*(kelvin-m.V("referenceKelvin")));
                double brushV=m.V("brushDrop")*Math.Tanh(current/m.V("brushCurrent"));
                double motorFriction=m.V("viscous")*speed+m.V("coulomb")*Math.Tanh(speed/m.V("frictionSpeed"));
                double loadFriction=m.Load.V("viscous")*speed+m.Load.V("coulomb")*Math.Tanh(speed/m.Load.V("frictionSpeed"));
                double above=Math.Max(0,position-m.Load.V("upperStop")),below=Math.Min(0,position-m.Load.V("lowerStop"));
                double deflection=position-m.Load.V("restAngle");
                double restoring=m.Load.V("spring")*deflection+m.Load.V("stopStiffness")*(above+below);
                double potential=.5*m.Load.V("spring")*deflection*deflection+.5*m.Load.V("stopStiffness")*(above*above+below*below);
                return new[] {
                    resistance*current+brushV+m.V("constant")*speed,
                    m.V("constant")*current-motorFriction-loadFriction-restoring,
                    resistance*current*current+brushV*current+motorFriction*speed,
                    loadFriction*speed,
                    potential
                };
            }
            string[] names={"series-plus-emf-voltage","net-shaft-torque","motor-heat","external-load-friction-heat","spring-potential"};
            string[] units={"V","N*m","W","W","J"};
            string[] variables={"armature-current","shaft-speed","shaft-angle","motor-temperature"};
            string[] variableUnits={"A","rad/s","rad","K"};
            var rows=new List<MotorDerivativeWitness>();
            for(int variable=0;variable<4;variable++)
            {
                var a=(double[])point.Clone();
                var b=(double[])point.Clone();
                a[variable]-=probes[variable];
                b[variable]+=probes[variable];
                var minus=Evaluate(a);
                var plus=Evaluate(b);
                for(int quantity=0;quantity<5;quantity++)
                {
                    double derivative=(plus[quantity]-minus[quantity])/(2*probes[variable]);
                    rows.Add(new MotorDerivativeWitness(names[quantity],variables[variable],units[quantity]+"/("+variableUnits[variable]+")",analytic[quantity,variable],derivative,variable==2&&corner));
                }
            }
            Witnesses=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent local motor I/omega/theta/T central derivative probes\n");
            foreach(var p in Witnesses)
                text.AppendLine("d("+p.Quantity+")/d("+p.Variable+") : analytic "+N(p.Analytic)+" | central "+N(p.CentralProbe)+" "+p.Unit+" | absolute/scaled difference "+N(p.AbsoluteDifference)+" / "+N(p.ScaledDifference)+" | stop-corner secant "+p.CrossesStopCorner);
            text.AppendLine("Probe widths are explicit and remain within actual retained motor support. Central laws are reconstructed separately from model derivative helpers and do not perturb or re-solve the MAIN trajectory. Finite widths can average nonlinear curvature; a probe crossing a unilateral stop is a secant, not a unique tangent. Agreement is not a manufacturer calibration, numerical trajectory validation or compiled/tested result.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,variable,unit,analytic,central,absolute_difference,scaled_difference,crosses_stop_corner\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",p.Quantity,p.Variable,InstrumentationComplexSystem.Quote(p.Unit),N(p.Analytic),N(p.CentralProbe),N(p.AbsoluteDifference),N(p.ScaledDifference),p.CrossesStopCorner?"true":"false"));
            return text.ToString();
        }
    }
}
