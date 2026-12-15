using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceTerminalSample
    {
        public string DeviceId { get; internal set; }
        public string Region { get; internal set; }
        public IReadOnlyList<double> Volts { get; internal set; }
        public IReadOnlyList<double> ConductionAmps { get; internal set; }
        public IReadOnlyList<double> TotalAmps { get; internal set; }
        public IReadOnlyList<double> ChargeCoulombs { get; internal set; }
        public IReadOnlyList<double> AuxiliaryTransport { get; internal set; }
        public double ConductionPowerWatts { get; internal set; }
        public double TerminalPowerWatts { get; internal set; }
        public double CarrierChargeEstimateCoulombs { get; internal set; }
    }
    public sealed class DeviceAcceptedSample
    {
        public double Seconds { get; internal set; }
        public double StepSeconds { get; internal set; }
        public int NewtonIterations { get; internal set; }
        public int Backtracks { get; internal set; }
        public int RejectedStepAttempts { get; internal set; }
        public double ResidualAmps { get; internal set; }
        public double EquivalentVoltageCorrection { get; internal set; }
        public double SourceDeliveredWatts { get; internal set; }
        public double PassiveAbsorbedWatts { get; internal set; }
        public double DeviceAbsorbedWatts { get; internal set; }
        public double InstantaneousPowerResidualWatts => SourceDeliveredWatts-PassiveAbsorbedWatts-DeviceAbsorbedWatts;
        public IReadOnlyDictionary<string,double> NodeVolts { get; internal set; }
        public IReadOnlyDictionary<string,double> DrivenNodeOutgoingAmps { get; internal set; }
        public IReadOnlyList<DeviceTerminalSample> Devices { get; internal set; }
    }
    public static class DeviceTransient
    {
        public static DeviceRun Run(DeviceCircuit circuit,DeviceSolveOptions options,CancellationToken cancellation=default(CancellationToken))
        {
            if(circuit==null||options==null) throw new ArgumentNullException("Circuit and explicit run options required.");
            long nominal=(long)Math.Ceiling(options.DurationSeconds/options.MaximumStepSeconds)+circuit.Nodes.Where(n=>n.IsDriven).Sum(n=>n.Drive.Points.Count);
            if(nominal*circuit.Dimension*circuit.Dimension*circuit.Dimension>200000000)
                throw new ArgumentException("Device experiment exceeds dense-workload budget; simplify circuit or enlarge maximum step.");
            var zero=new double[circuit.Dimension];
            var initial=DeviceNewton.Solve(circuit,zero,zero,0,0,true,options,cancellation);
            RequireValidity(circuit,initial,0);
            var accepted=new List<DeviceAcceptedSample> {Publish(circuit,initial,initial.Unknowns,0,0,true,0)};
            double time=0;
            var previous=initial.Unknowns;
            int totalRejected=0;
            long attemptedUnknownCubes=0;
            while(time<options.DurationSeconds)
            {
                cancellation.ThrowIfCancellationRequested();
                if(accepted.Count>options.MaximumAcceptedSteps) throw new InvalidOperationException("Accepted-step budget exhausted; partial history is not a completed run.");
                double candidate=Math.Min(options.DurationSeconds,time+options.MaximumStepSeconds);
                double roundoff=16*2.2204460492503131e-16*Math.Max(Math.Abs(time),Math.Abs(options.DurationSeconds));
                if(options.DurationSeconds-candidate<=roundoff) candidate=options.DurationSeconds;
                double next=Math.Min(options.DurationSeconds,circuit.NextBoundary(time,candidate));
                int rejected=0;
                DeviceNewtonResult result;
                while(true)
                {
                    if(next<=time) throw new InvalidOperationException("Device integration cannot advance representable physical time.");
                    attemptedUnknownCubes+=(long)circuit.Dimension*circuit.Dimension*circuit.Dimension;
                    if(attemptedUnknownCubes>400000000||totalRejected>2048)
                        throw new InvalidOperationException("Retry/dense-workload budget exhausted; reduce circuit size or improve time settings. No partial run published.");
                    try
                    {
                        result=DeviceNewton.Solve(circuit,previous,previous,next,time,false,options,cancellation);
                        RequireValidity(circuit,result,next);
                        break;
                    }
                    catch(InvalidOperationException) when(next-time>options.MinimumStepSeconds*2&&rejected<16)
                    {
                        next=time+(next-time)*.5;
                        rejected++;
                        totalRejected++;
                    }
                }
                var publication=Publish(circuit,result,previous,next,time,false,rejected);
                accepted.Add(publication);
                previous=result.Unknowns;
                time=next;
            }
            return new DeviceRun(circuit,options,accepted,totalRejected);
        }
        private static void RequireValidity(DeviceCircuit circuit,DeviceNewtonResult result,double time)
        {
            foreach(var device in circuit.Devices)
            {
                var evaluation=result.Stamp.Evaluations[device.Id];
                DeviceLaws.RequireAcceptedValidity(device.Model,circuit.DeviceVoltage(device,result.Unknowns,time),evaluation,circuit.Auxiliary(device,result.Unknowns));
            }
        }
        private static DeviceAcceptedSample Publish(DeviceCircuit circuit,DeviceNewtonResult result,double[] previous,double time,double priorTime,bool dc,int rejected)
        {
            var unknowns=result.Unknowns;
            double step=dc?0:time-priorTime;
            var nodes=circuit.Nodes.ToDictionary(n=>n.Id,n=>circuit.Voltage(n.Id,unknowns,time),StringComparer.Ordinal);
            var outgoing=circuit.Nodes.ToDictionary(n=>n.Id,n=>0.0,StringComparer.Ordinal);
            double passivePower=0;
            foreach(var branch in circuit.Branches)
            {
                double voltage=nodes[branch.A]-nodes[branch.B];
                double prior=circuit.Voltage(branch.A,previous,priorTime)-circuit.Voltage(branch.B,previous,priorTime);
                double current=voltage/branch.ResistanceOhms+(dc?0:branch.CapacitanceFarads*(voltage-prior)/step);
                outgoing[branch.A]+=current;
                outgoing[branch.B]-=current;
                passivePower+=voltage*current;
            }
            var devices=new List<DeviceTerminalSample>();
            foreach(var device in circuit.Devices)
            {
                var evaluation=result.Stamp.Evaluations[device.Id];
                var state=circuit.Auxiliary(device,unknowns);
                var oldState=circuit.Auxiliary(device,previous);
                DeviceEvaluation old=null;
                if(!dc) old=DeviceLaws.Evaluate(device.Model,circuit.DeviceVoltage(device,previous,priorTime),oldState,oldState,step,true);
                var volts=circuit.DeviceVoltage(device,unknowns,time);
                var current=evaluation.CurrentValues();
                var total=(double[])current.Clone();
                if(!dc)
                    for(int pin=0;pin<3;pin++) total[pin]+=(evaluation.Charges[pin].Value-old.Charges[pin].Value)/step;
                if(total.Any(i=>!double.IsFinite(i)||Math.Abs(i)>device.Model.Value("maximumAbsCurrent")))
                    throw new InvalidOperationException("Accepted total terminal current, including charge flow, exceeds the declared model current validity.");
                double power=0;
                for(int pin=0;pin<3;pin++)
                {
                    outgoing[device.Nodes[pin]]+=total[pin];
                    power+=volts[pin]*total[pin];
                }
                double carrier=device.Model.Family==DeviceFamily.Igbt?state[0]*device.Model.Value("carrierCurrentScaleA")*device.Model.Value("carrierLifetimeSeconds"):0;
                devices.Add(new DeviceTerminalSample {
                    DeviceId=device.Id,Region=evaluation.Region,Volts=Array.AsReadOnly(volts),ConductionAmps=Array.AsReadOnly(current),
                    TotalAmps=Array.AsReadOnly(total),ChargeCoulombs=Array.AsReadOnly(evaluation.ChargeValues()),AuxiliaryTransport=Array.AsReadOnly(state),
                    ConductionPowerWatts=evaluation.ConductionPowerWatts,TerminalPowerWatts=power,CarrierChargeEstimateCoulombs=carrier
                });
            }
            double source=circuit.Nodes.Where(n=>n.IsDriven).Sum(n=>nodes[n.Id]*outgoing[n.Id]);
            var sample=new DeviceAcceptedSample {
                Seconds=time,StepSeconds=step,NewtonIterations=result.Iterations,Backtracks=result.Backtracks,RejectedStepAttempts=rejected,
                ResidualAmps=result.Stamp.Norm,EquivalentVoltageCorrection=result.EquivalentVoltageCorrection,SourceDeliveredWatts=source,PassiveAbsorbedWatts=passivePower,DeviceAbsorbedWatts=devices.Sum(d=>d.TerminalPowerWatts),
                NodeVolts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(nodes),
                DrivenNodeOutgoingAmps=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(outgoing.Where(p=>circuit.Nodes.Single(n=>n.Id==p.Key).IsDriven).ToDictionary(p=>p.Key,p=>p.Value)),
                Devices=devices.AsReadOnly()
            };
            if(!double.IsFinite(sample.InstantaneousPowerResidualWatts)) throw new ArithmeticException("Nonfinite terminal power balance.");
            double allowed=1e-9+result.Stamp.Norm*nodes.Values.Sum(v=>Math.Abs(v))*2;
            if(Math.Abs(sample.InstantaneousPowerResidualWatts)>allowed)
                throw new InvalidOperationException("Accepted device circuit terminal power does not close within its KCL residual budget.");
            return sample;
        }
    }
}
