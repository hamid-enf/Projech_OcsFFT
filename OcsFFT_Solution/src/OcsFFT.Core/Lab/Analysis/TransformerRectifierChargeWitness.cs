using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerRectifierChargeWitness
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double OutputMinimumVolts { get; }
        public double OutputMaximumVolts { get; }
        public double SampledRipplePeakToPeakVolts => OutputMaximumVolts-OutputMinimumVolts;
        public double BridgePositiveChargeCoulombs { get; }
        public double LoadChargeCoulombs { get; }
        public double ReservoirIntegratedChargeCoulombs { get; }
        public double ReservoirStateChargeChangeCoulombs { get; }
        public double ReservoirChargeLawResidual { get; }
        public double PositiveNodeIntegratedKclResidual { get; }
        public double MaximumInstantaneousKclResidualAmps { get; }
        public double ReservoirEnergyChangeJoules { get; }
        public double ReservoirTerminalQuadratureJoules { get; }
        public double ReservoirNumericalDefectJoules { get; }
        public double ExpectedReservoirMethodDefectJoules { get; }
        public TransformerRectifierChargeWitness(TransformerFixtureRun run,int firstAcceptedIndex,int lastAcceptedIndex)
        {
            if(run?.Fixture.Rectifier==null||firstAcceptedIndex<0||lastAcceptedIndex<=firstAcceptedIndex||lastAcceptedIndex>=run.Samples.Count)
                throw new ArgumentException("Rectifier witness requires a nonempty range of exact accepted sample indices.");
            var samples=run.Samples;
            var first=samples[firstAcceptedIndex];
            var last=samples[lastAcceptedIndex];
            if(first.Rectifier==null||last.Rectifier==null) throw new ArgumentException("Accepted bridge/reservoir samples unavailable.");
            var method=run.Fixture.Settings.Method;
            double cap=run.Fixture.Rectifier.Settings.ReservoirFarads;
            double bridgeCharge=0,loadCharge=0,capacitorCharge=0,terminalWork=0,expectedDefect=0;
            double minimum=double.PositiveInfinity,maximum=double.NegativeInfinity,maximumKcl=0;
            for(int index=firstAcceptedIndex;index<=lastAcceptedIndex;index++)
            {
                var b=samples[index].Rectifier;
                if(b==null||!b.ReservoirAmps.HasValue) throw new ArgumentException("Charge witness cannot invent an unavailable reservoir current.");
                minimum=Math.Min(minimum,b.OutputVolts);
                maximum=Math.Max(maximum,b.OutputVolts);
                double kcl=b.DiodeAmps[0]+b.DiodeAmps[1]-b.LoadAmps-b.ReservoirAmps.Value;
                maximumKcl=Math.Max(maximumKcl,Math.Abs(kcl));
                if(index==firstAcceptedIndex) continue;
                var a=samples[index-1].Rectifier;
                if(a==null||!a.ReservoirAmps.HasValue) throw new ArgumentException("Missing exact interval-start reservoir state.");
                double dt=samples[index].Seconds-samples[index-1].Seconds;
                double bridgeA=a.DiodeAmps[0]+a.DiodeAmps[1],bridgeB=b.DiodeAmps[0]+b.DiodeAmps[1];
                bridgeCharge+=dt*Quadrature(method,bridgeA,bridgeB);
                loadCharge+=dt*Quadrature(method,a.LoadAmps,b.LoadAmps);
                capacitorCharge+=dt*Quadrature(method,a.ReservoirAmps.Value,b.ReservoirAmps.Value);
                terminalWork+=dt*Quadrature(method,a.OutputVolts*a.ReservoirAmps.Value,b.OutputVolts*b.ReservoirAmps.Value);
                double delta=b.OutputVolts-a.OutputVolts;
                expectedDefect+=method==IntegrationMethod.BackwardEuler?.5*cap*delta*delta:
                    .25*dt*delta*(b.ReservoirAmps.Value-a.ReservoirAmps.Value);
            }
            double stateCharge=cap*(last.Rectifier.OutputVolts-first.Rectifier.OutputVolts);
            double stateEnergy=last.Rectifier.ReservoirJoules-first.Rectifier.ReservoirJoules;
            StartSeconds=first.Seconds;
            EndSeconds=last.Seconds;
            OutputMinimumVolts=minimum;
            OutputMaximumVolts=maximum;
            BridgePositiveChargeCoulombs=bridgeCharge;
            LoadChargeCoulombs=loadCharge;
            ReservoirIntegratedChargeCoulombs=capacitorCharge;
            ReservoirStateChargeChangeCoulombs=stateCharge;
            ReservoirChargeLawResidual=capacitorCharge-stateCharge;
            PositiveNodeIntegratedKclResidual=bridgeCharge-loadCharge-capacitorCharge;
            MaximumInstantaneousKclResidualAmps=maximumKcl;
            ReservoirEnergyChangeJoules=stateEnergy;
            ReservoirTerminalQuadratureJoules=terminalWork;
            ReservoirNumericalDefectJoules=terminalWork-stateEnergy;
            ExpectedReservoirMethodDefectJoules=expectedDefect;
            foreach(double value in new[] {bridgeCharge,loadCharge,capacitorCharge,stateCharge,terminalWork,stateEnergy,expectedDefect})
                if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite rectifier charge/work witness.");
        }
        private static double Quadrature(IntegrationMethod method,double a,double b)
        {
            switch(method)
            {
                case IntegrationMethod.BackwardEuler: return b;
                case IntegrationMethod.Trapezoidal: return .5*a+.5*b;
                default: throw new ArgumentException("Unknown rectifier witness integration method.");
            }
        }
        public string Report()
        {
            var text=new StringBuilder("FULL-BRIDGE / RESERVOIR ACCEPTED-INTERVAL CHARGE WITNESS\n");
            text.Append("Exact accepted window [").Append(N(StartSeconds)).Append(", ").Append(N(EndSeconds)).AppendLine("] s");
            text.Append("Sampled output range [").Append(N(OutputMinimumVolts)).Append(", ").Append(N(OutputMaximumVolts)).Append("] V; sampled ripple ")
                .Append(N(SampledRipplePeakToPeakVolts)).AppendLine(" V peak-to-peak");
            text.Append("Bridge positive-terminal charge ").Append(N(BridgePositiveChargeCoulombs)).Append(" C; load charge ").Append(N(LoadChargeCoulombs))
                .Append(" C; reservoir integrated charge ").Append(N(ReservoirIntegratedChargeCoulombs)).Append(" C; C*deltaV ").Append(N(ReservoirStateChargeChangeCoulombs)).AppendLine(" C");
            text.Append("Reservoir charge-law residual ").Append(N(ReservoirChargeLawResidual)).Append(" C; integrated positive-node KCL residual ")
                .Append(N(PositiveNodeIntegratedKclResidual)).Append(" C; maximum instantaneous KCL residual ").Append(N(MaximumInstantaneousKclResidualAmps)).AppendLine(" A");
            text.Append("Reservoir terminal quadrature work ").Append(N(ReservoirTerminalQuadratureJoules)).Append(" J; state-energy change ").Append(N(ReservoirEnergyChangeJoules))
                .Append(" J; numerical storage defect ").Append(N(ReservoirNumericalDefectJoules)).Append(" J; expected method defect ").Append(N(ExpectedReservoirMethodDefectJoules)).AppendLine(" J");
            text.AppendLine("Only exact adjacent accepted intervals are used; no arbitrary many-step trapezoid or render sample is substituted for an accepted step. Numerical storage defect is not capacitor ESR heat. Sample extrema are not guaranteed continuous-time extrema or periodic steady-state ripple.");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
