using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayThermalNodeInterval
    {
        public string Node { get; }
        public double Start { get; }
        public double End { get; }
        public double Kelvin { get; }
        public double StoredIncrement { get; }
        public double JouleInput { get; }
        public double PhysicalDampingInput { get; }
        public double StopInput { get; }
        public double SignedInternalExport { get; }
        public double SignedAmbientExport { get; }
        public double Closure => JouleInput+PhysicalDampingInput+StopInput-StoredIncrement-SignedInternalExport-SignedAmbientExport;
        internal RelayThermalNodeInterval(string node,double start,double end,double kelvin,double storage,double joule,double damping,double stop,double internalExport,double ambient)
        {
            foreach(double value in new[] {start,end,kelvin,storage,joule,damping,stop,internalExport,ambient})
                if(!double.IsFinite(value)) throw new ArgumentException("Finite actual retained relay thermal-node interval required.");
            Node=node;
            Start=start;
            End=end;
            Kelvin=kelvin;
            StoredIncrement=storage;
            JouleInput=joule;
            PhysicalDampingInput=damping;
            StopInput=stop;
            SignedInternalExport=internalExport;
            SignedAmbientExport=ambient;
        }
    }
    public sealed class RelayThermalNodeLedger
    {
        public string Component { get; }
        public IReadOnlyList<RelayThermalNodeInterval> Intervals { get; }
        public double InternalExchangeCancellation { get; }
        public double TotalNodeClosure { get; }
        public RelayThermalNodeLedger(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted relay thermal history required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Coupled?.RelayContacts??throw new ArgumentException("Retained compliant relay construction required.");
            var intervals=new List<RelayThermalNodeInterval>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var receipt=new RelayContactInterval(run,component,index);
                var previous=run.Samples[index-1];
                double dt=receipt.Seconds,tc=receipt.CoilKelvin,tn=receipt.NoKelvin,tk=receipt.NcKelvin;
                double Old(string key) => previous.State(run.Layout,part,key);
                double cn=dt*model.Value("coilNoConductance")*(tc-tn),ck=dt*model.Value("coilNcConductance")*(tc-tk),nk=dt*model.Value("noNcConductance")*(tn-tk);
                intervals.Add(new RelayThermalNodeInterval("coil-frame",receipt.Start,receipt.End,tc,model.Value("coilThermalCapacity")*(tc-Old(RelayContactPhysics.CoilTemperature)),receipt.CoilJouleWork,receipt.FrameDampingWork,receipt.HardStopWork,cn+ck,dt*model.Value("coilAmbientConductance")*(tc-receipt.Ambient)));
                intervals.Add(new RelayThermalNodeInterval("NO-contact",receipt.Start,receipt.End,tn,model.Value("noThermalCapacity")*(tn-Old(RelayContactPhysics.NoTemperature)),receipt.NoJouleWork,dt*receipt.No.DampingWatts,0,-cn+nk,dt*model.Value("noAmbientConductance")*(tn-receipt.Ambient)));
                intervals.Add(new RelayThermalNodeInterval("NC-contact",receipt.Start,receipt.End,tk,model.Value("ncThermalCapacity")*(tk-Old(RelayContactPhysics.NcTemperature)),receipt.NcJouleWork,dt*receipt.Nc.DampingWatts,0,-ck-nk,dt*model.Value("ncAmbientConductance")*(tk-receipt.Ambient)));
            }
            Component=component;
            Intervals=intervals.AsReadOnly();
            InternalExchangeCancellation=intervals.Sum(p=>p.SignedInternalExport);
            TotalNodeClosure=intervals.Sum(p=>p.Closure);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independently reconstructed relay thermal-node work / "+Component+"\n");
            foreach(var group in Intervals.GroupBy(p=>p.Node,StringComparer.Ordinal))
            {
                text.AppendLine(group.Key+": actual endpoint temperature range "+N(group.Min(p=>p.Kelvin))+" .. "+N(group.Max(p=>p.Kelvin))+" K");
                text.AppendLine("  Joule / physical damping / stop heat = "+N(group.Sum(p=>p.JouleInput))+" / "+N(group.Sum(p=>p.PhysicalDampingInput))+" / "+N(group.Sum(p=>p.StopInput))+" J");
                text.AppendLine("  thermal storage increment / signed internal export / ambient export = "+N(group.Sum(p=>p.StoredIncrement))+" / "+N(group.Sum(p=>p.SignedInternalExport))+" / "+N(group.Sum(p=>p.SignedAmbientExport))+" J");
                text.AppendLine("  cumulative node closure = "+N(group.Sum(p=>p.Closure))+" J; largest absolute interval closure = "+N(group.Max(p=>Math.Abs(p.Closure)))+" J");
            }
            text.AppendLine("Reciprocal internal-link work summed over all nodes = "+N(InternalExchangeCancellation)+" J; total node closure = "+N(TotalNodeClosure)+" J");
            text.AppendLine("Positive internal/ambient work leaves the named node; negative work enters it. Reciprocal links cancel only when the actual nodes are summed, not by declaring every individual link an external loss. Numerical magnetic/kinetic/spring defects are not material heaters. Coil-frame is an explicitly retained effective reservoir, not a spatial coil or contact thermal field.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,node,start_s,end_s,kelvin,stored_increment_J,joule_input_J,physical_damping_input_J,stop_input_J,signed_internal_export_J,signed_ambient_export_J,closure_J\n");
            foreach(var p in Intervals)
                text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),p.Node,N(p.Start),N(p.End),N(p.Kelvin),N(p.StoredIncrement),N(p.JouleInput),N(p.PhysicalDampingInput),N(p.StopInput),N(p.SignedInternalExport),N(p.SignedAmbientExport),N(p.Closure)}));
            return text.ToString();
        }
    }
}
