using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TransientThermalMassLedger
    {
        private readonly TransientBalanceSum _input;
        private readonly TransientBalanceSum _storage;
        private readonly TransientBalanceSum _ambient;
        private readonly TransientBalanceSum _rounded;
        private readonly TransientBalanceSum _roundingDifference;
        private readonly TransientBalanceSum _electricalDifference;
        private readonly TransientBalanceSum _balanceResidual;
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public long AcceptedIntervalCount { get; }
        public double InitialCelsius { get; }
        public double LatestCelsius { get; }
        public double MinimumCelsius { get; }
        public double MaximumCelsius { get; }
        public double FirstMaximumAtSeconds { get; }
        public double LargestAcceptedIntervalSeconds { get; }
        public double MaximumHeldEndpointPowerWatts { get; }
        public double FirstMaximumPowerIntervalEndSeconds { get; }
        public long IncompleteHeatIntervalCount { get; }
        public long UnavailableInputTermCount { get; }
        public long UnavailableAnalyticStorageTermCount { get; }
        public long UnavailableAmbientTermCount { get; }
        public long UnavailableRoundedStorageTermCount { get; }
        public long UnavailableElectricalComparisonCount { get; }
        public long RoundedAwayTemperatureIncrementIntervalCount { get; }
        public bool AllHeatTermsAvailable { get { return UnavailableInputTermCount==0&&UnavailableAnalyticStorageTermCount==0&&UnavailableAmbientTermCount==0; } }
        public double? KnownHeldInputEnergyJoules { get { return Value(_input); } }
        public double? KnownAnalyticStorageChangeJoules { get { return Value(_storage); } }
        public double? KnownAmbientHeatJoules { get { return Value(_ambient); } }
        public double? KnownRoundedStorageChangeJoules { get { return Value(_rounded); } }
        public double? KnownEndpointMinusAnalyticStorageChangeJoules { get { return Value(_roundingDifference); } }
        public double? KnownHeldInputMinusElectricalQuadratureJoules { get { return Value(_electricalDifference); } }
        public double? KnownHeldInputBalanceResidualJoules { get { return Value(_balanceResidual); } }
        public bool CumulativeHeatSumsRepresentable { get { return KnownHeldInputEnergyJoules.HasValue&&KnownAnalyticStorageChangeJoules.HasValue&&KnownAmbientHeatJoules.HasValue; } }
        public string Interpretation { get; }="Contiguous accepted thermal updates only; held input and analytic ambient/storage terms are conditional model quantities. Sums skip unavailable terms with explicit per-term counters. Rounded endpoint storage increments telescope only within floating-point accuracy; their difference from analytic increments is not physical heat. Peak temperature/power witnesses are accepted endpoints/held powers, not a guaranteed continuous electrical peak or safety limit. Initial ambient preparation energy is excluded.";

        internal TransientThermalMassLedger(TransientThermalMassLedger previous,TransientThermalInterval interval)
        {
            if(interval==null) throw new ArgumentNullException(nameof(interval));
            if(previous!=null&&(previous.Owner!=interval.Owner||previous.Primitive!=interval.Primitive
                ||previous.EndSeconds!=interval.StartSeconds||previous.LatestCelsius!=interval.StartCelsius))
                throw new ArgumentException("Thermal mass ledger cannot bridge missing time, temperature, owner or primitive history.");
            Owner=interval.Owner;
            Primitive=interval.Primitive;
            StartSeconds=previous?.StartSeconds??interval.StartSeconds;
            EndSeconds=interval.EndSeconds;
            AcceptedIntervalCount=checked((previous?.AcceptedIntervalCount??0)+1);
            InitialCelsius=previous?.InitialCelsius??interval.StartCelsius;
            LatestCelsius=interval.EndCelsius;
            MinimumCelsius=Math.Min(previous?.MinimumCelsius??interval.StartCelsius,interval.EndCelsius);
            MaximumCelsius=Math.Max(previous?.MaximumCelsius??interval.StartCelsius,interval.EndCelsius);
            FirstMaximumAtSeconds=previous?.FirstMaximumAtSeconds??interval.StartSeconds;
            if(interval.EndCelsius>(previous?.MaximumCelsius??interval.StartCelsius)) FirstMaximumAtSeconds=interval.EndSeconds;
            LargestAcceptedIntervalSeconds=Math.Max(previous?.LargestAcceptedIntervalSeconds??0,interval.DurationSeconds);
            MaximumHeldEndpointPowerWatts=Math.Max(previous?.MaximumHeldEndpointPowerWatts??0,interval.HeldEndpointElectricalPowerWatts);
            FirstMaximumPowerIntervalEndSeconds=previous?.FirstMaximumPowerIntervalEndSeconds??interval.EndSeconds;
            if(interval.HeldEndpointElectricalPowerWatts>(previous?.MaximumHeldEndpointPowerWatts??-1)) FirstMaximumPowerIntervalEndSeconds=interval.EndSeconds;
            IncompleteHeatIntervalCount=checked((previous?.IncompleteHeatIntervalCount??0)+(interval.CompleteHeatTerms?0:1));
            UnavailableInputTermCount=checked((previous?.UnavailableInputTermCount??0)+(interval.HeldInputEnergyJoules.HasValue?0:1));
            UnavailableAnalyticStorageTermCount=checked((previous?.UnavailableAnalyticStorageTermCount??0)+(interval.AnalyticHeldInputStorageChangeJoules.HasValue?0:1));
            UnavailableAmbientTermCount=checked((previous?.UnavailableAmbientTermCount??0)+(interval.AnalyticAmbientHeatJoules.HasValue?0:1));
            UnavailableRoundedStorageTermCount=checked((previous?.UnavailableRoundedStorageTermCount??0)+(interval.RoundedEndpointStorageChangeJoules.HasValue?0:1));
            UnavailableElectricalComparisonCount=checked((previous?.UnavailableElectricalComparisonCount??0)+(interval.HeldInputMinusElectricalQuadratureJoules.HasValue?0:1));
            RoundedAwayTemperatureIncrementIntervalCount=checked((previous?.RoundedAwayTemperatureIncrementIntervalCount??0)+(interval.AnalyticIncrementSurvivesButTemperatureUnchanged?1:0));
            _input=Copy(previous?._input); Add(_input,interval.HeldInputEnergyJoules);
            _storage=Copy(previous?._storage); Add(_storage,interval.AnalyticHeldInputStorageChangeJoules);
            _ambient=Copy(previous?._ambient); Add(_ambient,interval.AnalyticAmbientHeatJoules);
            _rounded=Copy(previous?._rounded); Add(_rounded,interval.RoundedEndpointStorageChangeJoules);
            _roundingDifference=Copy(previous?._roundingDifference); Add(_roundingDifference,interval.EndpointMinusAnalyticStorageChangeJoules);
            _electricalDifference=Copy(previous?._electricalDifference); Add(_electricalDifference,interval.HeldInputMinusElectricalQuadratureJoules);
            _balanceResidual=Copy(previous?._balanceResidual); Add(_balanceResidual,interval.HeldInputBalanceResidualJoules);
        }
        private static void Add(TransientBalanceSum sum,double? value) { if(value.HasValue) sum.Add(value.Value); }
        private static double? Value(TransientBalanceSum sum) { return sum.Count>0?sum.Sum:null; }
        private static TransientBalanceSum Copy(TransientBalanceSum sum) { return sum==null?new TransientBalanceSum():new TransientBalanceSum(sum); }
    }

    public sealed class TransientThermalLedger
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public long AcceptedIntervalCount { get; }
        public IReadOnlyList<TransientThermalMassLedger> Masses { get; }
        public long IncompleteMassIntervalCount { get; }
        public int UnavailableCumulativeMassInputSumCount { get; }
        public int UnavailableCumulativeMassStorageSumCount { get; }
        public int UnavailableCumulativeMassAmbientSumCount { get; }
        public long RoundedAwayTemperatureIncrementMassIntervalCount { get; }
        public double? KnownHeldInputEnergyJoules { get; }
        public double? KnownAnalyticStorageChangeJoules { get; }
        public double? KnownAmbientHeatJoules { get; }
        public double? KnownRoundedStorageChangeJoules { get; }
        public bool AllHeatTermsAvailable { get { return IncompleteMassIntervalCount==0&&UnavailableCumulativeMassInputSumCount==0&&UnavailableCumulativeMassStorageSumCount==0&&UnavailableCumulativeMassAmbientSumCount==0&&KnownHeldInputEnergyJoules.HasValue&&KnownAnalyticStorageChangeJoules.HasValue&&KnownAmbientHeatJoules.HasValue; } }
        public string Interpretation { get; }="Persistent immutable ledger of accepted single-mass split updates, not a replay of discarded electrical/temperature samples. Per-mass counters qualify known-only sums. No wall-time, playback, rejected trial or canceled attempt contributes heat. Thermal storage is accounted separately from capacitor/inductor electrical storage; adding both as if they were independent electrical losses would double count energy conversion.";

        internal TransientThermalLedger(TransientThermalLedger previous,TransientThermalStep step)
        {
            if(step==null) throw new ArgumentNullException(nameof(step));
            if(previous!=null&&previous.EndSeconds!=step.StartSeconds) throw new ArgumentException("Thermal ledger cannot skip accepted physical intervals.");
            StartSeconds=previous?.StartSeconds??step.StartSeconds;
            EndSeconds=step.EndSeconds;
            AcceptedIntervalCount=checked((previous?.AcceptedIntervalCount??0)+1);
            var old=new Dictionary<ComponentInstanceId,TransientThermalMassLedger>();
            if(previous!=null) foreach(var mass in previous.Masses) old.Add(mass.Owner,mass);
            if(previous!=null&&old.Count!=step.Masses.Count) throw new ArgumentException("Thermal mass inventory changed without an explicit model transition.");
            var next=new List<TransientThermalMassLedger>(step.Masses.Count);
            var input=new TransientBalanceSum(); var storage=new TransientBalanceSum(); var ambient=new TransientBalanceSum(); var rounded=new TransientBalanceSum();
            foreach(var mass in step.Masses)
            {
                old.TryGetValue(mass.Owner,out var before);
                if(previous!=null&&before==null) throw new ArgumentException("Thermal ledger encountered an unknown replacement mass.");
                var row=new TransientThermalMassLedger(before,mass);
                next.Add(row);
                IncompleteMassIntervalCount=checked(IncompleteMassIntervalCount+row.IncompleteHeatIntervalCount);
                RoundedAwayTemperatureIncrementMassIntervalCount=checked(RoundedAwayTemperatureIncrementMassIntervalCount+row.RoundedAwayTemperatureIncrementIntervalCount);
                if(!row.KnownHeldInputEnergyJoules.HasValue) UnavailableCumulativeMassInputSumCount++;
                if(!row.KnownAnalyticStorageChangeJoules.HasValue) UnavailableCumulativeMassStorageSumCount++;
                if(!row.KnownAmbientHeatJoules.HasValue) UnavailableCumulativeMassAmbientSumCount++;
                if(row.KnownHeldInputEnergyJoules.HasValue) input.Add(row.KnownHeldInputEnergyJoules.Value);
                if(row.KnownAnalyticStorageChangeJoules.HasValue) storage.Add(row.KnownAnalyticStorageChangeJoules.Value);
                if(row.KnownAmbientHeatJoules.HasValue) ambient.Add(row.KnownAmbientHeatJoules.Value);
                if(row.KnownRoundedStorageChangeJoules.HasValue) rounded.Add(row.KnownRoundedStorageChangeJoules.Value);
            }
            Masses=next.AsReadOnly();
            KnownHeldInputEnergyJoules=input.Count>0?input.Sum:null;
            KnownAnalyticStorageChangeJoules=storage.Count>0?storage.Sum:null;
            KnownAmbientHeatJoules=ambient.Count>0?ambient.Sum:null;
            KnownRoundedStorageChangeJoules=rounded.Count>0?rounded.Sum:null;
        }
    }
}
