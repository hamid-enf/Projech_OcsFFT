using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilSnapshot
    {
        public double Seconds { get; }
        public bool Initialization { get; }
        public double PVolts { get; }
        public double NVolts { get; }
        public double? PAmps { get; }
        public double? NAmps { get; }
        public double BranchAmps { get; }
        public double Position { get; }
        public double Velocity { get; }
        public double Kelvin { get; }
        public double Pressure { get; }
        public double BackEmf { get; }
        public double VolumeVelocity { get; }
        public MovingCoilSnapshot(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained speaker endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent reciprocal speaker required.");
            var p=run.Samples[endpoint];
            Seconds=p.Seconds;
            Initialization=endpoint==0;
            PVolts=p.NodeVolts[part.Node("P")];
            NVolts=p.NodeVolts[part.Node("N")];
            PAmps=Initialization?(double?)null:p.TerminalCurrents[component+":P"];
            NAmps=Initialization?(double?)null:p.TerminalCurrents[component+":N"];
            BranchAmps=p.State(run.Layout,part,MovingCoilModel.Current);
            Position=p.State(run.Layout,part,MovingCoilModel.Position);
            Velocity=p.State(run.Layout,part,MovingCoilModel.Velocity);
            Kelvin=p.State(run.Layout,part,MovingCoilModel.Temperature);
            Pressure=p.State(run.Layout,part,MovingCoilModel.Pressure);
            BackEmf=m.Factor(Position)*Velocity;
            VolumeVelocity=m.V("pistonArea")*Velocity;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? v) => v.HasValue?N(v.Value):"NoInitialReceipt";
            var text=new StringBuilder("Actual speaker electrical / mechanical / acoustic endpoint\n");
            text.AppendLine("Time "+N(Seconds)+" s; explicit initialization "+Initialization);
            text.AppendLine("Absolute P/N voltages "+N(PVolts)+" / "+N(NVolts)+" V; into-device terminal P/N current "+Maybe(PAmps)+" / "+Maybe(NAmps)+" A");
            text.AppendLine("Actual branch current "+N(BranchAmps)+" A; displacement "+N(Position)+" m; velocity "+N(Velocity)+" m/s; coil temperature "+N(Kelvin)+" K");
            text.AppendLine("Back cavity gauge pressure "+N(Pressure)+" Pa; reciprocal back EMF "+N(BackEmf)+" V; piston volume velocity "+N(VolumeVelocity)+" m³/s");
            text.AppendLine("Cavity pressure is an internal lumped acoustic coordinate, not an electrical node or microphone reading. Position is signed relative to the fixed basket and is rendered in metres without waveform normalization. Electrical pins remain fixed. Initial branch current is declared stored energy but total terminal current is unavailable until an accepted interval. Neither pressure nor volume velocity is relabelled as room SPL or calibrated loudness.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? v) => v.HasValue?N(v.Value):"";
            return "seconds,P_V,N_V,P_A,N_A,branch_A,position_m,velocity_mps,coil_K,cavity_Pa,back_EMF_V,volume_velocity_m3ps\n"+string.Join(",",N(Seconds),N(PVolts),N(NVolts),Maybe(PAmps),Maybe(NAmps),N(BranchAmps),N(Position),N(Velocity),N(Kelvin),N(Pressure),N(BackEmf),N(VolumeVelocity))+"\n";
        }
    }
}
