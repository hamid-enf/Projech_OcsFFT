using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TransientThermalHistoryRecord
    {
        public double PhysicalSeconds { get; }
        public IReadOnlyList<TransientThermalState> States { get; }
        public TransientThermalStep PrecedingAcceptedInterval { get; }
        internal TransientThermalHistoryRecord(IReadOnlyList<TransientThermalState> states,TransientThermalStep preceding)
        {
            if(states==null||states.Count==0) throw new ArgumentException("Thermal history needs nonempty accepted mass states.");
            if(states[0]==null) throw new ArgumentException("Thermal history cannot start with a null mass state.");
            PhysicalSeconds=states[0].PhysicalSeconds;
            var copy=new List<TransientThermalState>(states.Count);
            var owners=new HashSet<ComponentInstanceId>();
            foreach(var state in states)
            {
                if(state==null||state.PhysicalSeconds!=PhysicalSeconds||!owners.Add(state.Owner))
                    throw new ArgumentException("Thermal history record must have unique masses at one accepted time.");
                copy.Add(state);
            }
            if(preceding!=null&&(preceding.EndSeconds!=PhysicalSeconds||preceding.Masses.Count!=states.Count))
                throw new ArgumentException("Preceding thermal interval does not match recorded endpoint.");
            States=copy.AsReadOnly();
            PrecedingAcceptedInterval=preceding;
        }
    }

    /// <summary>Exclusive-owner recent accepted thermal record. Old records are
    /// dropped explicitly, not compressed into synthetic temperatures. Complete
    /// cumulative heat remains a separate persistent ledger.</summary>
    internal sealed class TransientThermalHistory
    {
        internal const int MaximumMassSampleCount=65536;
        private readonly TransientThermalHistoryRecord[] _records;
        private int _first;
        private int _count;
        private long _total;
        private readonly HashSet<ComponentInstanceId> _owners;
        internal TransientThermalHistory(int requestedCapacity,TransientThermalHistoryRecord initial)
        {
            if(initial==null||requestedCapacity<2) throw new ArgumentException("Thermal record needs an initial accepted endpoint and at least two record slots.");
            int capacity=Math.Min(requestedCapacity,MaximumMassSampleCount/initial.States.Count);
            if(capacity<2) throw new ArgumentException("Thermal history exceeds its explicit mass-sample memory budget.");
            _records=new TransientThermalHistoryRecord[capacity];
            _owners=new HashSet<ComponentInstanceId>();
            foreach(var state in initial.States) _owners.Add(state.Owner);
            _records[0]=initial;
            _count=1;
            _total=1;
        }
        internal void ValidateAppend(TransientThermalHistoryRecord record)
        {
            if(record==null||record.States.Count!=_owners.Count||_total==long.MaxValue)
                throw new ArgumentException("Thermal record inventory/counter is invalid.");
            var previous=_records[(_first+_count-1)%_records.Length];
            if(record.PhysicalSeconds<=previous.PhysicalSeconds||record.PrecedingAcceptedInterval==null
                ||record.PrecedingAcceptedInterval.StartSeconds!=previous.PhysicalSeconds)
                throw new ArgumentException("Recent thermal history cannot bridge an unaccepted interval.");
            foreach(var state in record.States) if(!_owners.Contains(state.Owner))
                throw new ArgumentException("Thermal history mass inventory changed without an explicit model transition.");
        }
        // ValidateAppend and all allocations occur before circuit commit.
        internal void CommitAppend(TransientThermalHistoryRecord record)
        {
            if(_count<_records.Length) { _records[(_first+_count)%_records.Length]=record; _count++; }
            else { _records[_first]=record; _first=(_first+1)%_records.Length; }
            _total++;
        }
        internal TransientThermalHistorySnapshot Snapshot()
        {
            var records=new TransientThermalHistoryRecord[_count];
            for(int i=0;i<_count;i++) records[i]=_records[(_first+i)%_records.Length];
            return new TransientThermalHistorySnapshot(records,_total,_records.Length);
        }
    }

    public sealed class TransientThermalHistorySnapshot
    {
        public IReadOnlyList<TransientThermalHistoryRecord> Records { get; }
        public int RecordCapacity { get; }
        public int RetainedRecordCount { get { return Records.Count; } }
        public int MassCount { get; }
        public long TotalAcceptedRecordCount { get; }
        public long DroppedOldestRecordCount { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public bool IncludesInitialState { get { return DroppedOldestRecordCount==0; } }
        public string Interpretation { get; }="Bounded recent original accepted thermal endpoints, not complete session history and not a voltage waveform. Older endpoints are dropped, never reconstructed or compressed into interpolated temperatures. The first retained record may carry a preceding interval whose start was dropped; query heat includes only intervals wholly inside the query/retained endpoint span. A separate cumulative ledger retains qualified complete-session heat sums, not the lost trajectory. No temperature cursor/continuous peak is inferred from missing samples.";
        internal TransientThermalHistorySnapshot(TransientThermalHistoryRecord[] records,long total,int capacity)
        {
            if(records==null||records.Length==0||total<records.Length||capacity<records.Length)
                throw new ArgumentException("Invalid bounded thermal history snapshot.");
            Records=Array.AsReadOnly((TransientThermalHistoryRecord[])records.Clone());
            RecordCapacity=capacity;
            TotalAcceptedRecordCount=total;
            DroppedOldestRecordCount=total-records.Length;
            StartSeconds=records[0].PhysicalSeconds;
            EndSeconds=records[records.Length-1].PhysicalSeconds;
            MassCount=records[0].States.Count;
        }
    }
}
