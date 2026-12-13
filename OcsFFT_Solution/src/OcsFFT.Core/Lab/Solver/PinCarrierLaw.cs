using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class PinCarrierEvaluation
    {
        public double Charge { get; }
        public double JunctionPotential { get; }
        public double BulkConductance { get; }
        public double EffectiveIntrinsicConductance { get; }
        public double TransportAmps { get; }
        public double LeakageAmps { get; }
        public double TerminalAmps => TransportAmps+LeakageAmps;
        public double RecombinationAmps { get; }
        public double ChargeRate => TransportAmps-RecombinationAmps;
        public double TerminalVoltageDerivative { get; }
        public double TerminalChargeDerivative { get; }
        public double RateVoltageDerivative { get; }
        public double RateChargeDerivative { get; }
        public double DissipationWatts { get; }
        public double ElectricalStorageJoules { get; }
        public double IntrinsicFieldVoltsPerMetre { get; }
        public double ContactDissipationWatts { get; }
        public double BulkDissipationWatts { get; }
        public double RecombinationDissipationWatts { get; }
        public double LeakageDissipationWatts { get; }
        internal PinCarrierEvaluation(PinCarrierModel model,double nvt,double voltage,double trialCharge)
        {
            if(!double.IsFinite(voltage)||!double.IsFinite(trialCharge)||!double.IsFinite(nvt)||nvt<=0)
                throw new ArgumentException("Finite PIN carrier trial and positive junction scale required.");
            double q=Math.Max(0,trialCharge),dq=trialCharge>=0?1:0;
            double qeq=model.EquilibriumCharge.Typ;
            double ratio=q/qeq;
            double log=LogOnePlus(ratio);
            double potential=nvt*log;
            double potentialDerivative=nvt/(q+qeq)*dq;
            double mobilityPerWidth=model.MobilitySum.Typ/(model.IntrinsicWidth.Typ*model.IntrinsicWidth.Typ);
            double bulk=model.SeedConductance.Typ+mobilityPerWidth*q;
            double overdrive=voltage-potential;
            double gate=1,gateDerivative=0;
            if(overdrive<0)
            {
                double cut=model.ExtractionCharge.Typ;
                gate=q/(q+cut);
                gateDerivative=cut/((q+cut)*(q+cut))*dq;
            }
            double gatedBulk=bulk*gate;
            EffectiveIntrinsicConductance=gatedBulk;
            double denominator=1+model.ContactResistance.Typ*gatedBulk;
            double conductance=gatedBulk/denominator;
            double conductanceDerivative=(mobilityPerWidth*dq*gate+bulk*gateDerivative)/(denominator*denominator);
            Charge=q; JunctionPotential=potential; BulkConductance=bulk;
            TransportAmps=conductance*overdrive; LeakageAmps=model.LeakageConductance.Typ*voltage;
            // Signed linear recombination continuation for negative Newton
            // trials makes the state equation restoring, not a hidden clamp of
            // accepted history. Negative accepted Q is always refused.
            RecombinationAmps=trialCharge/model.Lifetime.Typ;
            RateVoltageDerivative=conductance;
            TerminalVoltageDerivative=RateVoltageDerivative+model.LeakageConductance.Typ;
            TerminalChargeDerivative=conductanceDerivative*overdrive-conductance*potentialDerivative;
            RateChargeDerivative=TerminalChargeDerivative-1/model.Lifetime.Typ;
            double intrinsicDrop=overdrive/denominator;
            IntrinsicFieldVoltsPerMetre=intrinsicDrop/model.IntrinsicWidth.Typ;
            ContactDissipationWatts=TransportAmps*TransportAmps*model.ContactResistance.Typ;
            BulkDissipationWatts=intrinsicDrop*TransportAmps;
            RecombinationDissipationWatts=potential*q/model.Lifetime.Typ;
            LeakageDissipationWatts=voltage*LeakageAmps;
            DissipationWatts=ContactDissipationWatts+BulkDissipationWatts+RecombinationDissipationWatts+LeakageDissipationWatts;
            double integral;
            if(ratio<1e-3)
            {
                double power=ratio*ratio; integral=0;
                for(int k=2;k<=16;k++)
                {
                    integral+=(k%2==0?1:-1)*power/(k*(k-1.0)); power*=ratio;
                }
            }
            else integral=(1+ratio)*log-ratio;
            ElectricalStorageJoules=nvt*qeq*integral;
            foreach(double x in new[]{potential,bulk,TransportAmps,LeakageAmps,TerminalAmps,ChargeRate,TerminalVoltageDerivative,
                TerminalChargeDerivative,RateVoltageDerivative,RateChargeDerivative,DissipationWatts,ElectricalStorageJoules,IntrinsicFieldVoltsPerMetre,
                ContactDissipationWatts,BulkDissipationWatts,RecombinationDissipationWatts,LeakageDissipationWatts})
                if(!double.IsFinite(x)) throw new InvalidOperationException("PIN carrier law overflow; no trial committed.");
            if(DissipationWatts<0||ElectricalStorageJoules<0) throw new InvalidOperationException("PIN carrier law violated its passive electrical storage/dissipation identity.");
        }
        private static double LogOnePlus(double x)
        {
            if(x>=1e-4) return Math.Log(1+x);
            double result=0,power=x;
            for(int i=1;i<=16;i++) { result+=(i%2==1?1:-1)*power/i; power*=x; }
            return result;
        }
    }
    public sealed class PinCarrierLaw
    {
        public PinCarrierModel Model { get; }
        public DiodeModel ElectricalModel { get; }
        public PinCarrierLaw(PinCarrierModel model,DiodeModel electrical)
        {
            if(model==null||electrical?.Extension?.Pin!=model||electrical.SeriesResistance?.Min!=0||electrical.SeriesResistance?.Max!=0)
                throw new ArgumentException("PIN charge control must bind its actual zero-hidden-Rs electrical model.");
            if(electrical.TemperatureKelvin<173.15||electrical.TemperatureKelvin>523.15)
                throw new ArgumentException("PIN fixed-coefficient model numerical temperature envelope is 173.15 .. 523.15 K; no cryogenic/high-temperature extrapolation is inferred.");
            var emission=electrical.Emission;
            if(!double.IsFinite(emission.Min)||!double.IsFinite(emission.Typ)||!double.IsFinite(emission.Max)||emission.Min<=0
                ||emission.Min>emission.Typ||emission.Typ>emission.Max||emission.Validity!=null&&!emission.Validity.Contains(emission.Typ))
                throw new ArgumentException("PIN potential coefficient has invalid attributed bounds or value validity.");
            Model=model; ElectricalModel=electrical;
            if(!double.IsFinite(electrical.Nvt)||electrical.Nvt<=0) throw new ArgumentException("Invalid PIN nVt scale.");
        }
        public PinCarrierEvaluation Evaluate(double voltage,double charge)
        {
            return new PinCarrierEvaluation(Model,ElectricalModel.Nvt,voltage,charge);
        }
        public double CarrierEnergy(double charge)
        {
            Model.Validate(0,charge);
            return Evaluate(0,charge).ElectricalStorageJoules;
        }
        public void ValidateSmallSignalBias(double voltage,double charge)
        {
            var point=Accepted(voltage,charge);
            if(voltage==0&&charge==0) throw new InvalidOperationException("PIN zero-bias empty-population boundary has different one-sided injection/extraction derivatives; no unique two-sided AC tangent is asserted.");
            if(point.RateChargeDerivative>=0) throw new InvalidOperationException("PIN small-signal bias has no stable independent carrier relaxation pole.");
            if(Math.Abs(point.ChargeRate)>1e-8*Math.Max(Math.Abs(point.TransportAmps),Math.Abs(point.RecombinationAmps))+1e-12)
                throw new InvalidOperationException("PIN AC requires carrier equilibrium, not an arbitrary frozen transient population.");
        }
        public PinCarrierEvaluation Accepted(double voltage,double charge)
        {
            Model.Validate(voltage,charge); ElectricalModel.Extension.CheckVoltage(voltage);
            var result=Evaluate(voltage,charge);
            if(Math.Abs(result.IntrinsicFieldVoltsPerMetre)>Model.MaximumField.Typ)
                throw new InvalidOperationException("PIN intrinsic-region field estimate exceeds explicit low-field mobility validity; no velocity-saturation or avalanche extrapolation is accepted.");
            return result;
        }
    }
}
