using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Carrier lifetime ceiling is a sampling guard, not a claim of
    /// converged transport accuracy. Adaptive error control remains independent.</summary>
    public sealed class PinCarrierSamplingPolicy
    {
        public const int MinimumIntervalsPerLifetime=20;
        public double MaximumStepSeconds { get; }
        public ComponentInstanceId LimitingOwner { get; }
        public int CarrierStateCount { get; }
        public long EstimatedIntervals { get; }
        public double RequestedDurationSeconds { get; }
        private PinCarrierSamplingPolicy(IList<LabElement> elements,double duration)
        {
            if(elements==null||!double.IsFinite(duration)||duration<=0) throw new ArgumentException("Carrier sampling needs compiled elements and finite positive duration.");
            double maximum=double.PositiveInfinity; ComponentInstanceId limiting=default(ComponentInstanceId);
            int count=0; var owners=new HashSet<ComponentInstanceId>();
            foreach(var e in elements) if(e?.PinCarrier!=null)
            {
                var pin=e.PinCarrier;
                if(e.Kind!=ElementKind.Capacitor||!owners.Add(pin.Owner)) throw new ArgumentException("PIN sampling needs unique original numerical carrier capacitors.");
                double ceiling=pin.Law.Model.Lifetime.Min/MinimumIntervalsPerLifetime;
                if(!double.IsFinite(ceiling)||ceiling<=0) throw new ArgumentException("PIN lifetime bounds cannot produce a finite positive sample interval.");
                if(ceiling<maximum) { maximum=ceiling; limiting=pin.Owner; }
                count++;
            }
            MaximumStepSeconds=maximum; LimitingOwner=limiting; CarrierStateCount=count; RequestedDurationSeconds=duration;
            if(count>0)
            {
                double estimate=Math.Ceiling(duration/maximum);
                if(!double.IsFinite(estimate)||estimate>long.MaxValue) throw new ArgumentException("PIN requested duration exceeds representable lifetime-sampled interval count.");
                EstimatedIntervals=(long)estimate;
            }
        }
        public static PinCarrierSamplingPolicy Create(IList<LabElement> elements,double duration)
        {
            return new PinCarrierSamplingPolicy(elements,duration);
        }
        public void ValidateFixedStep(double step)
        {
            if(!double.IsFinite(step)||step<=0) throw new ArgumentException("Finite positive carrier integration interval required.");
            if(CarrierStateCount>0&&step>MaximumStepSeconds*(1+1e-10))
                throw new ArgumentException("PIN "+LimitingOwner+": interval exceeds lifetime/"+MinimumIntervalsPerLifetime+" sampling ceiling. Refine timestep; no recovery history is fast-forwarded.");
        }
        public string Describe()
        {
            if(CarrierStateCount==0) return "No independent PIN carrier sampling ceiling in this circuit.";
            var text=new StringBuilder();
            text.Append(CarrierStateCount).Append(" independent carrier state(s); limiting PIN ").Append(LimitingOwner).AppendLine();
            text.Append("Maximum integration interval ").Append(MaximumStepSeconds.ToString("G17",CultureInfo.InvariantCulture)).Append(" s = minimum attributed lifetime / ").Append(MinimumIntervalsPerLifetime).AppendLine();
            text.Append("At least ").Append(EstimatedIntervals).Append(" lifetime-sampled intervals across requested ").Append(RequestedDurationSeconds.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" s");
            text.AppendLine("This ceiling resolves the explicit recombination coefficient only. Rapid extraction, source edges and carrier-conductivity feedback may demand much smaller steps. Adaptive full-versus-half-step control inspects the actual independent Q/Qscale state and can reject/refine trial intervals. Buffer capacity and browser/render timing do not replace physical integration steps. No manufacturer timing accuracy is guaranteed.");
            return text.ToString();
        }
        internal static void CheckFrequency(PinCarrierBinding binding,double frequency)
        {
            binding.Law.Model.CheckFrequency(frequency);
            binding.Law.ElectricalModel.Extension.CheckFrequency(frequency);
            var emission=binding.Law.ElectricalModel.Emission;
            if(emission.Validity!=null&&!emission.Validity.Contains(emission.Typ))
                throw new InvalidOperationException("PIN potential coefficient is outside its declared value interval.");
            if(frequency>0&&emission.FrequencyValidity!=null&&!emission.FrequencyValidity.Contains(frequency))
                throw new InvalidOperationException("PIN potential coefficient is outside its declared frequency interval.");
        }
        public static double CarrierAbsoluteChargeTolerance(PinCarrierModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            double tolerance=Math.Min(model.ExtractionCharge.Min*1e-3,model.EquilibriumCharge.Min*1e-2);
            if(!double.IsFinite(tolerance)||tolerance<=0) throw new ArgumentException("PIN physical charge tolerance is not representable.");
            return tolerance;
        }
        internal static void ValidateTrialInterval(IList<LabElement> elements,double interval)
        {
            if(interval==0) return;
            foreach(var e in elements) if(e?.PinCarrier!=null)
            {
                double maximum=e.PinCarrier.Law.Model.Lifetime.Min/MinimumIntervalsPerLifetime;
                if(interval>maximum*(1+1e-10)) throw new ArgumentException("PIN carrier trial exceeds minimum attributed lifetime/20; decrease the integration interval.");
            }
        }
    }
}
