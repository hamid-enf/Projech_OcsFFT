using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TransientThermalHistoryMassSummary
    {
        private readonly TransientBalanceSum _input=new TransientBalanceSum();
        private readonly TransientBalanceSum _storage=new TransientBalanceSum();
        private readonly TransientBalanceSum _ambient=new TransientBalanceSum();
        private readonly TransientBalanceSum _rounded=new TransientBalanceSum();
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public int OriginalEndpointCount { get; private set; }
        public int CompleteIncludedIntervalCount { get; private set; }
        public int IncompleteIncludedHeatIntervalCount { get; private set; }
        public int UnavailableInputTermCount { get; private set; }
        public int UnavailableStorageTermCount { get; private set; }
        public int UnavailableAmbientTermCount { get; private set; }
        public double FirstEndpointSeconds { get; private set; }
        public double LastEndpointSeconds { get; private set; }
        public double FirstCelsius { get; private set; }
        public double LastCelsius { get; private set; }
        public double MinimumAcceptedCelsius { get; private set; }
        public double MaximumAcceptedCelsius { get; private set; }
        public double FirstMinimumWitnessSeconds { get; private set; }
        public double FirstMaximumWitnessSeconds { get; private set; }
        public double IncludedHeldInputIntervalDurationSeconds { get; private set; }
        public double? KnownHeldInputEnergyJoules { get { return _input.Count>0?_input.Sum:null; } }
        public double? KnownAnalyticStorageChangeJoules { get { return _storage.Count>0?_storage.Sum:null; } }
        public double? KnownSignedAmbientHeatJoules { get { return _ambient.Count>0?_ambient.Sum:null; } }
        public double? KnownRoundedEndpointStorageChangeJoules { get { return _rounded.Count>0?_rounded.Sum:null; } }
        internal TransientThermalHistoryMassSummary(TransientThermalState initial)
        {
            Owner=initial.Owner;
            Primitive=initial.Primitive;
            FirstEndpointSeconds=initial.PhysicalSeconds;
            FirstCelsius=initial.TemperatureCelsius;
            MinimumAcceptedCelsius=initial.TemperatureCelsius;
            MaximumAcceptedCelsius=initial.TemperatureCelsius;
            FirstMinimumWitnessSeconds=initial.PhysicalSeconds;
            FirstMaximumWitnessSeconds=initial.PhysicalSeconds;
        }
        internal void AddEndpoint(TransientThermalState state)
        {
            if(state.Owner!=Owner||state.Primitive!=Primitive) throw new ArgumentException("Thermal query mass identity mismatch.");
            OriginalEndpointCount++;
            LastEndpointSeconds=state.PhysicalSeconds;
            LastCelsius=state.TemperatureCelsius;
            if(state.TemperatureCelsius<MinimumAcceptedCelsius)
            { MinimumAcceptedCelsius=state.TemperatureCelsius; FirstMinimumWitnessSeconds=state.PhysicalSeconds; }
            if(state.TemperatureCelsius>MaximumAcceptedCelsius)
            { MaximumAcceptedCelsius=state.TemperatureCelsius; FirstMaximumWitnessSeconds=state.PhysicalSeconds; }
        }
        internal void AddCompleteInterval(TransientThermalInterval interval)
        {
            if(interval.Owner!=Owner||interval.Primitive!=Primitive) throw new ArgumentException("Thermal query interval identity mismatch.");
            CompleteIncludedIntervalCount++;
            IncludedHeldInputIntervalDurationSeconds+=interval.DurationSeconds;
            if(!interval.CompleteHeatTerms) IncompleteIncludedHeatIntervalCount++;
            if(interval.HeldInputEnergyJoules.HasValue) _input.Add(interval.HeldInputEnergyJoules.Value); else UnavailableInputTermCount++;
            if(interval.AnalyticHeldInputStorageChangeJoules.HasValue) _storage.Add(interval.AnalyticHeldInputStorageChangeJoules.Value); else UnavailableStorageTermCount++;
            if(interval.AnalyticAmbientHeatJoules.HasValue) _ambient.Add(interval.AnalyticAmbientHeatJoules.Value); else UnavailableAmbientTermCount++;
            if(interval.RoundedEndpointStorageChangeJoules.HasValue) _rounded.Add(interval.RoundedEndpointStorageChangeJoules.Value);
        }
    }

    public sealed class TransientThermalHistoryQuery
    {
        public TransientThermalHistorySnapshot Snapshot { get; }
        public double RequestedStartSeconds { get; }
        public double RequestedEndSeconds { get; }
        public double? FirstSelectedEndpointSeconds { get; }
        public double? LastSelectedEndpointSeconds { get; }
        public int SelectedOriginalRecordCount { get; }
        public int CompleteIncludedIntervalCount { get; }
        public int OverlappingButNotWhollyIncludedIntervalCount { get; }
        public double CompleteIncludedIntervalDurationSeconds { get; }
        public bool WholeRequestedTimeRetained { get; }
        public double? LeadingGapToFirstOriginalEndpointSeconds { get; }
        public double? TrailingGapFromLastOriginalEndpointSeconds { get; }
        public IReadOnlyList<TransientThermalHistoryMassSummary> Masses { get; }
        public string Interpretation { get; }="Query uses original retained thermal endpoints inside the closed requested absolute-time window. Heat sums include only complete held-input intervals with both endpoints retained and inside the request. Partially intersecting boundary intervals are counted but not scaled or reconstructed. Thus heat coverage can be narrower than requested/retained time. Min/max are actual selected temperature witnesses, not a recovered peak outside retained history. No endpoint-temperature interpolation, partial heat integration or complete circuit energy certificate is supplied.";

        public TransientThermalHistoryQuery(TransientThermalHistorySnapshot snapshot,double start,double end)
        {
            Snapshot=snapshot??throw new ArgumentNullException(nameof(snapshot));
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<0||end<=start||!double.IsFinite(end-start))
                throw new ArgumentException("Thermal history query needs finite increasing nonnegative absolute physical times.");
            RequestedStartSeconds=start;
            RequestedEndSeconds=end;
            WholeRequestedTimeRetained=start>=snapshot.StartSeconds&&end<=snapshot.EndSeconds;
            var summaries=new Dictionary<ComponentInstanceId,TransientThermalHistoryMassSummary>();
            foreach(var record in snapshot.Records)
            {
                bool selected=record.PhysicalSeconds>=start&&record.PhysicalSeconds<=end;
                if(selected)
                {
                    SelectedOriginalRecordCount++;
                    if(!FirstSelectedEndpointSeconds.HasValue) FirstSelectedEndpointSeconds=record.PhysicalSeconds;
                    LastSelectedEndpointSeconds=record.PhysicalSeconds;
                    foreach(var state in record.States)
                    {
                        if(!summaries.TryGetValue(state.Owner,out var summary))
                        { summary=new TransientThermalHistoryMassSummary(state); summaries.Add(state.Owner,summary); }
                        summary.AddEndpoint(state);
                    }
                }
                var interval=record.PrecedingAcceptedInterval;
                if(interval==null||interval.EndSeconds<=start||interval.StartSeconds>=end) continue;
                bool complete=interval.StartSeconds>=start&&interval.EndSeconds<=end&&interval.StartSeconds>=snapshot.StartSeconds;
                if(!complete) { OverlappingButNotWhollyIncludedIntervalCount++; continue; }
                CompleteIncludedIntervalCount++;
                CompleteIncludedIntervalDurationSeconds+=interval.EndSeconds-interval.StartSeconds;
                foreach(var mass in interval.Masses)
                {
                    if(!summaries.TryGetValue(mass.Owner,out var summary))
                        throw new ArgumentException("Complete query interval lacks a selected endpoint mass.");
                    summary.AddCompleteInterval(mass);
                }
            }
            if(FirstSelectedEndpointSeconds.HasValue)
            {
                LeadingGapToFirstOriginalEndpointSeconds=FirstSelectedEndpointSeconds.Value-start;
                TrailingGapFromLastOriginalEndpointSeconds=end-LastSelectedEndpointSeconds.Value;
            }
            var rows=new List<TransientThermalHistoryMassSummary>(summaries.Values);
            rows.Sort((a,b)=>string.CompareOrdinal(a.Owner.Value,b.Owner.Value));
            Masses=rows.AsReadOnly();
        }
    }
}
