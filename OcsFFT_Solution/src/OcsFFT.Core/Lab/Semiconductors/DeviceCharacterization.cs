using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceOperatingPoint
    {
        public double RequestedInputVolts { get; }
        public double OutputRelativeVolts { get; }
        public double ControlRelativeVolts { get; }
        public double OutputConductionAmps { get; }
        public double ControlConductionAmps { get; }
        public double ConductionPowerWatts { get; }
        public double IntrinsicControlConductanceSiemens { get; }
        public double IntrinsicOutputConductanceSiemens { get; }
        public double ResidualAmps { get; }
        public string Region { get; }
        public int NewtonIterations { get; }
        internal DeviceOperatingPoint(double requested,DeviceCircuit circuit,DeviceNewtonResult result)
        {
            var placement=circuit.Devices.Single();
            var voltage=circuit.DeviceVoltage(placement,result.Unknowns,0);
            var evaluation=result.Stamp.Evaluations[placement.Id];
            RequestedInputVolts=requested;
            OutputRelativeVolts=voltage[0]-voltage[2];
            ControlRelativeVolts=voltage[1]-voltage[2];
            OutputConductionAmps=evaluation.Currents[0].Value;
            ControlConductionAmps=evaluation.Currents[1].Value;
            ConductionPowerWatts=evaluation.ConductionPowerWatts;
            IntrinsicControlConductanceSiemens=evaluation.Currents[0].Derivative(1);
            IntrinsicOutputConductanceSiemens=evaluation.Currents[0].Derivative(0);
            ResidualAmps=result.Stamp.Norm;
            Region=evaluation.Region;
            NewtonIterations=result.Iterations;
        }
    }
    public sealed class DeviceDcSweep
    {
        public DeviceDefinition Model { get; }
        public IReadOnlyList<DeviceOperatingPoint> Points { get; }
        public double SupplyVolts { get; }
        private DeviceDcSweep(DeviceDefinition model,double supply,List<DeviceOperatingPoint> points)
        {
            Model=model;
            SupplyVolts=supply;
            Points=points.AsReadOnly();
        }
        public static DeviceDcSweep Run(DeviceExperiment experiment,double startInputVolts,double endInputVolts,int pointCount,CancellationToken cancellation=default(CancellationToken))
        {
            if(experiment==null) throw new ArgumentNullException(nameof(experiment));
            if(pointCount<2||pointCount>201) throw new ArgumentException("DC sweep requires 2..201 independent equilibrium points.");
            DeviceRules.Range(startInputVolts,"sweep start",-30,30);
            DeviceRules.Range(endInputVolts,"sweep end",-30,30);
            if(startInputVolts==endInputVolts) throw new ArgumentException("DC sweep requires a nonzero input range.");
            var settings=experiment.Fixture;
            var points=new List<DeviceOperatingPoint>();
            double[] prior=null;
            for(int index=0;index<pointCount;index++)
            {
                cancellation.ThrowIfCancellationRequested();
                double input=startInputVolts+(endInputVolts-startInputVolts)*index/(pointCount-1);
                var fixture=new DeviceFixtureSettings(settings.SupplyVolts,settings.LoadResistanceOhms,settings.ControlResistanceOhms,settings.ReturnResistanceOhms,
                    settings.OutputCapacitanceFarads,settings.OutputBleederOhms,input,input,settings.TurnOnSeconds,settings.RiseSeconds,settings.TurnOffSeconds,settings.FallSeconds,settings.Solve);
                var circuit=fixture.Compile(experiment.Model);
                var zero=new double[circuit.Dimension];
                var result=DeviceNewton.Solve(circuit,prior??zero,zero,0,0,true,settings.Solve,cancellation);
                var placement=circuit.Devices.Single();
                DeviceLaws.RequireAcceptedValidity(experiment.Model,circuit.DeviceVoltage(placement,result.Unknowns,0),result.Stamp.Evaluations[placement.Id],circuit.Auxiliary(placement,result.Unknowns));
                points.Add(new DeviceOperatingPoint(input,circuit,result));
                prior=result.Unknowns;
            }
            return new DeviceDcSweep(experiment.Model,settings.SupplyVolts,points);
        }
        public string Report()
        {
            var text=new StringBuilder("CONNECTED DC TRANSFER SWEEP\n");
            text.Append(Model.Id).Append("; independent equilibrium points ").Append(Points.Count).Append("; normalized supply ").Append(N(SupplyVolts)).AppendLine(" V");
            text.AppendLine("Same explicit load/control/return resistance and bleeder as the experiment. Capacitive current is zero at each equilibrium. Prior solution is only a Newton guess, not dynamic memory. The IGBT carrier state is equilibrated at every point; this is not a turn-off tail measurement.");
            text.AppendLine("Intrinsic differential columns hold other external terminal voltages and any auxiliary transport state fixed. They are not loaded circuit gain or the full relaxed DC transconductance of a carrier-state IGBT.");
            text.Append("Output-current range [").Append(N(Points.Min(p=>p.OutputConductionAmps))).Append(", ").Append(N(Points.Max(p=>p.OutputConductionAmps))).AppendLine("] A");
            text.Append("Largest accepted residual ").Append(N(Points.Max(p=>p.ResidualAmps))).AppendLine(" A-equivalent. No device rating or parameter-extraction fit is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Independent loaded DC equilibria. Intrinsic derivatives hold auxiliary state fixed; not loaded gain.\nrequested_input_V,output_relative_V,control_relative_V,output_A,control_A,conduction_W,intrinsic_control_S,intrinsic_output_S,residual_A,newton_iterations,region\n");
            foreach(var p in Points)
                text.Append(N(p.RequestedInputVolts)).Append(',').Append(N(p.OutputRelativeVolts)).Append(',').Append(N(p.ControlRelativeVolts)).Append(',')
                    .Append(N(p.OutputConductionAmps)).Append(',').Append(N(p.ControlConductionAmps)).Append(',').Append(N(p.ConductionPowerWatts)).Append(',')
                    .Append(N(p.IntrinsicControlConductanceSiemens)).Append(',').Append(N(p.IntrinsicOutputConductanceSiemens)).Append(',').Append(N(p.ResidualAmps)).Append(',')
                    .Append(p.NewtonIterations).Append(',').Append('"').Append(p.Region.Replace("\"","\"\"")).Append('"').AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public sealed class DeviceRefinementMetric
    {
        public string DeviceId { get; internal set; }
        public int TerminalIndex { get; internal set; }
        public double EndpointVoltageDifference { get; internal set; }
        public double EndpointCurrentDifference { get; internal set; }
        public double SampledPeakCurrentDifference { get; internal set; }
        public double SampledMinimumVoltageDifference { get; internal set; }
        public double SampledMaximumVoltageDifference { get; internal set; }
    }
    public sealed class DeviceRefinementComparison
    {
        public IReadOnlyList<DeviceRefinementMetric> Metrics { get; }
        public double CoarseMaximumStep { get; }
        public double FineMaximumStep { get; }
        public DeviceRefinementComparison(DeviceRun coarse,DeviceRun fine)
        {
            if(coarse==null||fine==null) throw new ArgumentNullException("Both completed histories required.");
            if(!ReferenceEquals(coarse.Circuit,fine.Circuit)) throw new ArgumentException("Refinement requires exactly the same retained circuit, waveform and model objects.");
            if(coarse.Options.DurationSeconds!=fine.Options.DurationSeconds||fine.Options.MaximumStepSeconds>=coarse.Options.MaximumStepSeconds)
                throw new ArgumentException("Refinement requires the same horizon and a strictly smaller maximum time step.");
            if(coarse.Options.ResidualToleranceAmps!=fine.Options.ResidualToleranceAmps||coarse.Options.VoltageToleranceVolts!=fine.Options.VoltageToleranceVolts)
                throw new ArgumentException("Do not silently change Newton tolerance during a time-step-only comparison.");
            CoarseMaximumStep=coarse.Options.MaximumStepSeconds;
            FineMaximumStep=fine.Options.MaximumStepSeconds;
            var metrics=new List<DeviceRefinementMetric>();
            foreach(var placement in coarse.Circuit.Devices)
            {
                var a=coarse.Samples.Select(s=>s.Devices.Single(d=>d.DeviceId==placement.Id)).ToList();
                var b=fine.Samples.Select(s=>s.Devices.Single(d=>d.DeviceId==placement.Id)).ToList();
                for(int pin=0;pin<3;pin++)
                    metrics.Add(new DeviceRefinementMetric {
                        DeviceId=placement.Id,TerminalIndex=pin,EndpointVoltageDifference=b.Last().Volts[pin]-a.Last().Volts[pin],
                        EndpointCurrentDifference=b.Last().TotalAmps[pin]-a.Last().TotalAmps[pin],
                        SampledPeakCurrentDifference=b.Max(s=>Math.Abs(s.TotalAmps[pin]))-a.Max(s=>Math.Abs(s.TotalAmps[pin])),
                        SampledMinimumVoltageDifference=b.Min(s=>s.Volts[pin])-a.Min(s=>s.Volts[pin]),
                        SampledMaximumVoltageDifference=b.Max(s=>s.Volts[pin])-a.Max(s=>s.Volts[pin])
                    });
            }
            Metrics=metrics.AsReadOnly();
        }
        public string Report()
        {
            var text=new StringBuilder("EXPLICIT DEVICE STEP REFINEMENT (fine minus coarse)\n");
            text.Append("Maximum step ").Append(N(CoarseMaximumStep)).Append(" -> ").Append(N(FineMaximumStep)).AppendLine(" s");
            foreach(var metric in Metrics)
                text.Append(metric.DeviceId).Append(" terminal ").Append(metric.TerminalIndex).Append(": endpoint delta V ").Append(N(metric.EndpointVoltageDifference))
                    .Append(" V, delta I ").Append(N(metric.EndpointCurrentDifference)).Append(" A; sampled |I| peak delta ")
                    .Append(N(metric.SampledPeakCurrentDifference)).AppendLine(" A");
            text.AppendLine("No interpolation across dynamics and no automatic pass/fail convergence claim. Sampled extrema are not continuous-time peak guarantees; a third refinement may still be necessary.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
