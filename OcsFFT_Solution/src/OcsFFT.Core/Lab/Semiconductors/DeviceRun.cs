using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceRun
    {
        public DeviceCircuit Circuit { get; }
        public DeviceSolveOptions Options { get; }
        public IReadOnlyList<DeviceAcceptedSample> Samples { get; }
        public int RejectedAttempts { get; }
        public double SourceEndpointWorkJoules { get; }
        public double PassiveEndpointWorkJoules { get; }
        public double DeviceEndpointWorkJoules { get; }
        public double WorkResidualJoules => SourceEndpointWorkJoules-PassiveEndpointWorkJoules-DeviceEndpointWorkJoules;
        internal DeviceRun(DeviceCircuit circuit,DeviceSolveOptions options,IEnumerable<DeviceAcceptedSample> samples,int rejected)
        {
            var list=samples.ToList();
            if(list.Count<2||list[0].Seconds!=0||list.Last().Seconds!=options.DurationSeconds)
                throw new ArgumentException("A completed run must retain every accepted sample from DC initialization to the explicit horizon.");
            for(int i=1;i<list.Count;i++)
                if(list[i].Seconds<=list[i-1].Seconds) throw new ArgumentException("Accepted physical times must increase.");
            Circuit=circuit;
            Options=options;
            Samples=list.AsReadOnly();
            RejectedAttempts=rejected;
            SourceEndpointWorkJoules=list.Skip(1).Sum(s=>s.StepSeconds*s.SourceDeliveredWatts);
            PassiveEndpointWorkJoules=list.Skip(1).Sum(s=>s.StepSeconds*s.PassiveAbsorbedWatts);
            DeviceEndpointWorkJoules=list.Skip(1).Sum(s=>s.StepSeconds*s.DeviceAbsorbedWatts);
        }
        public DeviceAcceptedSample AtOrBefore(double seconds)
        {
            DeviceRules.Range(seconds,"accepted-time cursor",0,Options.DurationSeconds);
            int low=0,high=Samples.Count-1;
            while(low<high)
            {
                int middle=(low+high+1)/2;
                if(Samples[middle].Seconds<=seconds) low=middle; else high=middle-1;
            }
            return Samples[low];
        }
        public string Report()
        {
            var text=new StringBuilder("CONNECTED THREE-TERMINAL DEVICE EXPERIMENT\n");
            text.AppendLine("Separate bounded nonlinear nodal workbench, not project placement or catalog executable registration. Existing DenseLu is used without pivot repair or hidden gmin. Analytic local derivatives stamp terminal currents and charge into one Newton system.");
            text.AppendLine("Backward Euler uses I_terminal=I_conduction+(Q_new-Q_old)/h. All device terminal current and charge sums are checked. Initial state is the solved DC equilibrium. Failed Newton trials never mutate accepted charge or carrier history.");
            text.Append("Samples ").Append(Samples.Count).Append("; rejected step attempts ").Append(RejectedAttempts).Append("; largest accepted KCL/carrier residual ")
                .Append(N(Samples.Max(s=>s.ResidualAmps))).AppendLine(" A-equivalent");
            text.Append("Maximum instantaneous terminal power residual ").Append(N(Samples.Max(s=>Math.Abs(s.InstantaneousPowerResidualWatts)))).AppendLine(" W");
            text.Append("Endpoint-rule source work ").Append(N(SourceEndpointWorkJoules)).Append(" J; passive terminal work ").Append(N(PassiveEndpointWorkJoules))
                .Append(" J; device terminal work ").Append(N(DeviceEndpointWorkJoules)).Append(" J; algebraic residual ").Append(N(WorkResidualJoules)).AppendLine(" J");
            text.AppendLine("These are discrete endpoint terminal-work sums, not continuous-time energy accuracy, heat, field energy, safe operating area or switching-loss qualification. Diffusion charge and IGBT carrier normalization do not define an electrostatic energy function. Passive terminal work includes capacitor exchange and is not all resistor heat.");
            foreach(var device in Circuit.Devices)
            {
                text.AppendLine(device.Model.Describe());
                var samples=Samples.Select(s=>s.Devices.Single(d=>d.DeviceId==device.Id)).ToList();
                var last=samples.Last();
                text.Append(device.Id).Append(": endpoint region ").AppendLine(last.Region);
                for(int pin=0;pin<3;pin++)
                    text.Append(device.Model.TerminalNames[pin]).Append(": endpoint ").Append(N(last.Volts[pin])).Append(" V, conduction ")
                        .Append(N(last.ConductionAmps[pin])).Append(" A, total ").Append(N(last.TotalAmps[pin])).Append(" A; sampled |total I| peak ")
                        .Append(N(samples.Max(s=>Math.Abs(s.TotalAmps[pin])))).AppendLine(" A");
            }
            text.Append("Largest final Newton voltage correction ").Append(N(Samples.Max(s=>s.EquivalentVoltageCorrection))).AppendLine(" V; LU singularity and correction checks are required even when absolute KCL is small.");
            text.AppendLine("Exact waveform corner alignment and a converged residual do not establish temporal convergence. Repeat with a smaller maximum step; no runtime validation is implied by this report generator.");
            return text.ToString();
        }
        public string TerminalCsv()
        {
            var text=new StringBuilder("# Accepted terminal values; current positive entering device. No interpolation across nonlinear dynamics.\ntime_s,step_s,device,pin,volts,conduction_A,total_A,charge_C,region\n");
            foreach(var sample in Samples)
                foreach(var device in sample.Devices)
                    for(int pin=0;pin<3;pin++)
                        text.Append(N(sample.Seconds)).Append(',').Append(N(sample.StepSeconds)).Append(',').Append(device.DeviceId).Append(',').Append(pin)
                            .Append(',').Append(N(device.Volts[pin])).Append(',').Append(N(device.ConductionAmps[pin])).Append(',').Append(N(device.TotalAmps[pin]))
                            .Append(',').Append(N(device.ChargeCoulombs[pin])).Append(',').Append('"').Append(device.Region.Replace("\"","\"\"")).Append('"').AppendLine();
            return text.ToString();
        }
        public string BalanceCsv()
        {
            var text=new StringBuilder("# Endpoint terminal powers, not thermal dissipation or continuous-time energy proof.\ntime_s,source_W,passive_W,device_W,power_residual_W,KCL_A,newton_iterations,backtracks,rejected_attempts\n");
            foreach(var s in Samples)
                text.Append(N(s.Seconds)).Append(',').Append(N(s.SourceDeliveredWatts)).Append(',').Append(N(s.PassiveAbsorbedWatts)).Append(',')
                    .Append(N(s.DeviceAbsorbedWatts)).Append(',').Append(N(s.InstantaneousPowerResidualWatts)).Append(',').Append(N(s.ResidualAmps)).Append(',')
                    .Append(s.NewtonIterations).Append(',').Append(s.Backtracks).Append(',').Append(s.RejectedStepAttempts).AppendLine();
            return text.ToString();
        }
        public string NodesCsv()
        {
            var text=new StringBuilder("time_s,node,volts,driven_outgoing_A\n");
            foreach(var s in Samples)
                foreach(var node in Circuit.Nodes)
                {
                    text.Append(N(s.Seconds)).Append(',').Append(node.Id).Append(',').Append(N(s.NodeVolts[node.Id])).Append(',');
                    if(s.DrivenNodeOutgoingAmps.TryGetValue(node.Id,out double current)) text.Append(N(current));
                    text.AppendLine();
                }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
