using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilPortReview
    {
        public double PCharge { get; }
        public double NCharge { get; }
        public double BranchCharge { get; }
        public double LeakCharge { get; }
        public double DisplacementCharge { get; }
        public double AbsoluteWork { get; }
        public double RelativeWork { get; }
        public double MaximumPinKcl { get; }
        public double MagneticWork { get; }
        public double ForceWork { get; }
        public double BackEmfWork { get; }
        public MovingCoilPortReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Retained actual moving-coil trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent reciprocal moving coil required.");
            double pq=0,nq=0,branch=0,leak=0,displacement=0,absolute=0,relative=0,kcl=0,magnetic=0,force=0,emf=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var p=run.Samples[index];
                var old=run.Samples[index-1];
                double dt=p.Seconds-old.Seconds;
                double positive=p.NodeVolts[part.Node("P")],negative=p.NodeVolts[part.Node("N")];
                double v=positive-negative,ov=old.NodeVolts[part.Node("P")]-old.NodeVolts[part.Node("N")];
                double pi=p.TerminalCurrents[component+":P"],ni=p.TerminalCurrents[component+":N"];
                double i=p.State(run.Layout,part,MovingCoilModel.Current),oi=old.State(run.Layout,part,MovingCoilModel.Current);
                double x=p.State(run.Layout,part,MovingCoilModel.Position),u=p.State(run.Layout,part,MovingCoilModel.Velocity);
                pq+=dt*pi;
                nq+=dt*ni;
                branch+=dt*i;
                leak+=dt*v/m.V("leakOhms");
                displacement+=m.V("pinFarads")*(v-ov);
                absolute+=dt*(positive*pi+negative*ni);
                relative+=dt*v*pi;
                kcl=Math.Max(kcl,Math.Abs(pi+ni));
                magnetic+=m.V("inductance")*i*(i-oi);
                force+=dt*m.Factor(x)*i*u;
                emf+=dt*m.Factor(x)*u*i;
            }
            PCharge=pq;
            NCharge=nq;
            BranchCharge=branch;
            LeakCharge=leak;
            DisplacementCharge=displacement;
            AbsoluteWork=absolute;
            RelativeWork=relative;
            MaximumPinKcl=kcl;
            MagneticWork=magnetic;
            ForceWork=force;
            BackEmfWork=emf;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual moving-coil port charge and gauge work\n");
            text.AppendLine("P/N signed into-device charge "+N(PCharge)+" / "+N(NCharge)+" C; branch / leak / displacement "+N(BranchCharge)+" / "+N(LeakCharge)+" / "+N(DisplacementCharge)+" C");
            text.AppendLine("P charge reconstruction "+N(PCharge-BranchCharge-LeakCharge-DisplacementCharge)+" C; total pin charge "+N(PCharge+NCharge)+" C; maximum pin KCL "+N(MaximumPinKcl)+" A");
            text.AppendLine("All-pin absolute / N-relative work "+N(AbsoluteWork)+" / "+N(RelativeWork)+" J; gauge difference "+N(AbsoluteWork-RelativeWork)+" J");
            text.AppendLine("Magnetic endpoint work "+N(MagneticWork)+" J; reciprocal mechanical / back-EMF work "+N(ForceWork)+" / "+N(BackEmfWork)+" J");
            text.AppendLine("N may float; only all-pin work is gauge invariant when KCL closes. Signed force/back-EMF work can return stored mechanical energy electrically and is not dissipation. Total pin current differs from winding current through insulation and displacement. Initial plate charge is inventory, not integrated terminal current. Magnetic work includes method defect and must not be called pure stored-energy increment.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "P_charge_C,N_charge_C,branch_charge_C,leak_charge_C,displacement_charge_C,absolute_work_J,N_relative_work_J,max_pin_KCL_A,magnetic_work_J,force_work_J,back_EMF_work_J\n"+string.Join(",",N(PCharge),N(NCharge),N(BranchCharge),N(LeakCharge),N(DisplacementCharge),N(AbsoluteWork),N(RelativeWork),N(MaximumPinKcl),N(MagneticWork),N(ForceWork),N(BackEmfWork))+"\n";
        }
    }
}
