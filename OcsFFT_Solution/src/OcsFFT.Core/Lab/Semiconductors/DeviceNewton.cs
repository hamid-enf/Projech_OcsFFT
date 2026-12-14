using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    internal sealed class DeviceStamp
    {
        public double[] Residual { get; }
        public double[,] Jacobian { get; }
        public IReadOnlyDictionary<string,DeviceEvaluation> Evaluations { get; }
        public double Norm { get; }
        internal DeviceStamp(double[] residual,double[,] jacobian,Dictionary<string,DeviceEvaluation> evaluations)
        {
            if(residual.Any(v=>!double.IsFinite(v))) throw new ArithmeticException("Nonfinite circuit residual.");
            foreach(double value in jacobian) if(!double.IsFinite(value)) throw new ArithmeticException("Nonfinite circuit Jacobian.");
            Residual=residual;
            Jacobian=jacobian;
            Evaluations=evaluations;
            Norm=residual.Max(v=>Math.Abs(v));
        }
    }
    internal sealed class DeviceNewtonResult
    {
        public double[] Unknowns { get; }
        public DeviceStamp Stamp { get; }
        public int Iterations { get; }
        public int Backtracks { get; }
        public double EquivalentVoltageCorrection { get; }
        internal DeviceNewtonResult(double[] unknowns,DeviceStamp stamp,int iterations,int backtracks,double correction)
        {
            Unknowns=(double[])unknowns.Clone();
            Stamp=stamp;
            Iterations=iterations;
            Backtracks=backtracks;
            EquivalentVoltageCorrection=correction;
        }
    }
    internal static class DeviceNewton
    {
        internal static DeviceStamp Assemble(DeviceCircuit circuit,double[] x,double[] previous,double time,double priorTime,bool dc)
        {
            int dimension=circuit.Dimension;
            var residual=new double[dimension];
            var jacobian=new double[dimension,dimension];
            double step=time-priorTime;
            foreach(var branch in circuit.Branches)
            {
                double voltage=circuit.Voltage(branch.A,x,time)-circuit.Voltage(branch.B,x,time);
                double oldVoltage=circuit.Voltage(branch.A,previous,priorTime)-circuit.Voltage(branch.B,previous,priorTime);
                double conductance=1/branch.ResistanceOhms+(dc?0:branch.CapacitanceFarads/step);
                double current=voltage/branch.ResistanceOhms+(dc?0:branch.CapacitanceFarads*(voltage-oldVoltage)/step);
                int a=circuit.NodeRows[branch.A],b=circuit.NodeRows[branch.B];
                if(a>=0)
                {
                    residual[a]+=current;
                    jacobian[a,a]+=conductance;
                    if(b>=0) jacobian[a,b]-=conductance;
                }
                if(b>=0)
                {
                    residual[b]-=current;
                    jacobian[b,b]+=conductance;
                    if(a>=0) jacobian[b,a]-=conductance;
                }
            }
            var evaluations=new Dictionary<string,DeviceEvaluation>(StringComparer.Ordinal);
            foreach(var device in circuit.Devices)
            {
                var v=circuit.DeviceVoltage(device,x,time);
                var state=circuit.Auxiliary(device,x);
                var oldState=circuit.Auxiliary(device,previous);
                var evaluation=DeviceLaws.Evaluate(device.Model,v,state,oldState,step,dc);
                DeviceEvaluation prior=null;
                if(!dc) prior=DeviceLaws.Evaluate(device.Model,circuit.DeviceVoltage(device,previous,priorTime),oldState,oldState,step,true);
                evaluations.Add(device.Id,evaluation);
                int localDimension=3+device.Model.AuxiliaryCount;
                var columns=new int[localDimension];
                for(int pin=0;pin<3;pin++) columns[pin]=circuit.NodeRows[device.Nodes[pin]];
                for(int auxiliary=0;auxiliary<device.Model.AuxiliaryCount;auxiliary++) columns[3+auxiliary]=circuit.AuxiliaryRows[device.Id]+auxiliary;
                for(int pin=0;pin<3;pin++)
                {
                    int row=columns[pin];
                    if(row<0) continue;
                    var flow=evaluation.Currents[pin];
                    if(!dc) flow=flow+(evaluation.Charges[pin]-prior.Charges[pin].Value)/step;
                    residual[row]+=flow.Value;
                    for(int local=0;local<localDimension;local++)
                        if(columns[local]>=0) jacobian[row,columns[local]]+=flow.Derivative(local);
                }
                for(int auxiliary=0;auxiliary<device.Model.AuxiliaryCount;auxiliary++)
                {
                    int row=columns[3+auxiliary];
                    var equation=evaluation.AuxiliaryResiduals[auxiliary]*device.Model.Value("carrierCurrentScaleA");
                    residual[row]+=equation.Value;
                    for(int local=0;local<localDimension;local++)
                        if(columns[local]>=0) jacobian[row,columns[local]]+=equation.Derivative(local);
                }
            }
            return new DeviceStamp(residual,jacobian,evaluations);
        }
        internal static DeviceNewtonResult Solve(DeviceCircuit circuit,double[] guess,double[] previous,double time,double priorTime,bool dc,DeviceSolveOptions options,CancellationToken cancellation)
        {
            var x=(double[])guess.Clone();
            var stamp=Assemble(circuit,x,previous,time,priorTime,dc);
            int totalBacktracks=0;
            var lu=new DenseLu(circuit.Dimension);
            for(int iteration=0;iteration<options.MaximumNewtonIterations;iteration++)
            {
                cancellation.ThrowIfCancellationRequested();
                lu.SetMatrix(stamp.Jacobian);
                lu.Factor();
                var correction=lu.Solve(stamp.Residual.Select(r=>-r).ToArray());
                double maximumVoltageCorrection=0;
                foreach(var row in circuit.NodeRows.Values.Where(r=>r>=0))
                    maximumVoltageCorrection=Math.Max(maximumVoltageCorrection,Math.Abs(correction[row]));
                double maximumAuxiliaryCorrection=0;
                foreach(var device in circuit.Devices)
                    for(int state=0;state<device.Model.AuxiliaryCount;state++)
                    {
                        int row=circuit.AuxiliaryRows[device.Id]+state;
                        maximumAuxiliaryCorrection=Math.Max(maximumAuxiliaryCorrection,Math.Abs(correction[row])/(1+Math.Abs(x[row])));
                    }
                if(stamp.Norm<=options.ResidualToleranceAmps&&maximumVoltageCorrection<=options.VoltageToleranceVolts
                    &&maximumAuxiliaryCorrection<=options.VoltageToleranceVolts)
                    return new DeviceNewtonResult(x,stamp,iteration,totalBacktracks,maximumVoltageCorrection);
                double damping=maximumVoltageCorrection>options.MaximumNewtonVoltageStep?options.MaximumNewtonVoltageStep/maximumVoltageCorrection:1;
                bool improved=false;
                for(int backtrack=0;backtrack<options.MaximumBacktracks;backtrack++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var candidate=new double[x.Length];
                    for(int row=0;row<x.Length;row++) candidate[row]=x[row]+damping*correction[row];
                    DeviceStamp next=null;
                    try { next=Assemble(circuit,candidate,previous,time,priorTime,dc); }
                    catch(ArithmeticException) { }
                    if(next!=null&&(next.Norm<stamp.Norm*(1-1e-4*damping)||next.Norm==0))
                    {
                        x=candidate;
                        stamp=next;
                        improved=true;
                        break;
                    }
                    damping*=.5;
                    totalBacktracks++;
                }
                if(!improved) throw new InvalidOperationException("Device Newton line search did not reduce physical KCL/carrier residual at t="+time.ToString("G17",System.Globalization.CultureInfo.InvariantCulture));
            }
            throw new InvalidOperationException("Device Newton iteration budget exhausted; no unconverged state accepted.");
        }
    }
    public sealed class DeviceSolveOptions
    {
        public double MaximumStepSeconds { get; }
        public double DurationSeconds { get; }
        public double MinimumStepSeconds { get; }
        public double ResidualToleranceAmps { get; }
        public double MaximumNewtonVoltageStep { get; }
        public double VoltageToleranceVolts { get; }
        public int MaximumNewtonIterations { get; }
        public int MaximumBacktracks { get; }
        public int MaximumAcceptedSteps { get; }
        public DeviceSolveOptions(double maximumStepSeconds,double durationSeconds,double minimumStepSeconds=1e-10,double residualToleranceAmps=1e-9,
            double maximumNewtonVoltageStep=.25,int maximumNewtonIterations=120,int maximumBacktracks=20,int maximumAcceptedSteps=20000,double voltageToleranceVolts=1e-7)
        {
            DeviceRules.Range(maximumStepSeconds,"maximum step",1e-10,.1);
            DeviceRules.Range(durationSeconds,"duration",maximumStepSeconds,10);
            DeviceRules.Range(minimumStepSeconds,"minimum retry step",1e-12,maximumStepSeconds);
            DeviceRules.Range(residualToleranceAmps,"residual tolerance",1e-14,1e-4);
            DeviceRules.Range(voltageToleranceVolts,"voltage correction tolerance",1e-12,1e-3);
            DeviceRules.Range(maximumNewtonVoltageStep,"Newton voltage step",.001,10);
            if(maximumNewtonIterations<4||maximumNewtonIterations>200||maximumBacktracks<2||maximumBacktracks>30||maximumAcceptedSteps<2||maximumAcceptedSteps>20000)
                throw new ArgumentException("Bounded Newton/history budgets required.");
            if(Math.Ceiling(durationSeconds/maximumStepSeconds)>maximumAcceptedSteps) throw new ArgumentException("Nominal step count exceeds accepted-history budget.");
            MaximumStepSeconds=maximumStepSeconds;
            DurationSeconds=durationSeconds;
            MinimumStepSeconds=minimumStepSeconds;
            ResidualToleranceAmps=residualToleranceAmps;
            MaximumNewtonVoltageStep=maximumNewtonVoltageStep;
            VoltageToleranceVolts=voltageToleranceVolts;
            MaximumNewtonIterations=maximumNewtonIterations;
            MaximumBacktracks=maximumBacktracks;
            MaximumAcceptedSteps=maximumAcceptedSteps;
        }
    }
}
