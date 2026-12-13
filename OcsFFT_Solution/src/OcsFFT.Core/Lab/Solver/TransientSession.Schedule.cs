using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class TransientSession
    {
        public const int MaximumPendingChanges=4096;
        public const int MaximumReservedChangeIds=16384;
        private readonly List<TransientScheduledChange> _scheduledChanges=new List<TransientScheduledChange>();
        private readonly List<TransientEventReceipt> _eventReceipts=new List<TransientEventReceipt>();
        private readonly HashSet<string> _scheduledIds=new HashSet<string>(StringComparer.Ordinal);
        public int PendingScheduledChanges { get { return _scheduledChanges.Count; } }
        public int ReservedScheduledChangeIds { get { return _scheduledIds.Count; } }

        /// <summary>Single-owner ready/paused edit, not a UI-to-worker mailbox.</summary>
        public void ScheduleChange(TransientScheduledChange change)
        {
            if(change==null) throw new ArgumentNullException(nameof(change));
            ScheduleChanges(new[]{change});
        }

        /// <summary>Validate the entire batch before changing the queue or
        /// reserving any IDs. A refused import cannot leave half a pulse train.</summary>
        public void ScheduleChanges(IEnumerable<TransientScheduledChange> changes)
        {
            RequireScheduleOwnership();
            if(changes==null) throw new ArgumentNullException(nameof(changes));
            var batch=new List<TransientScheduledChange>();
            foreach(var change in changes)
            {
                if(change==null) throw new ArgumentException("A schedule batch contains a null event.");
                if(batch.Count>=MaximumPendingChanges) throw new ArgumentException("Schedule batch exceeds its event budget.");
                batch.Add(change);
            }
            if(batch.Count==0) throw new ArgumentException("A schedule batch must contain at least one change.");
            lock(_elementLawGate)
            {
                if(batch.Count>MaximumPendingChanges-_scheduledChanges.Count||batch.Count>MaximumReservedChangeIds-_scheduledIds.Count)
                    throw new ArgumentException("Scheduled event or reserved-ID budget exhausted.");
                var ids=new HashSet<string>(_scheduledIds,StringComparer.Ordinal);
                var boundaries=new Dictionary<ComponentInstanceId,HashSet<double>>();
                foreach(var existing in _scheduledChanges) AddBoundary(boundaries,existing);
                foreach(var change in batch)
                {
                    if(!ids.Add(change.Id)) throw new ArgumentException("Duplicate or previously used event ID: "+change.Id);
                    ValidateScheduledChange(change);
                    if(!AddBoundary(boundaries,change))
                        throw new ArgumentException("Two laws for owner "+change.Owner+" at the same physical boundary are ambiguous.");
                }
                // No validation that can refuse the batch follows this point.
                _scheduledChanges.AddRange(batch);
                _scheduledChanges.Sort(CompareChanges);
                foreach(var change in batch) _scheduledIds.Add(change.Id);
            }
        }

        public IReadOnlyList<TransientScheduledChange> ScheduledChangesSnapshot()
        {
            lock(_elementLawGate) return new List<TransientScheduledChange>(_scheduledChanges).AsReadOnly();
        }

        public IReadOnlyList<TransientEventReceipt> ScheduledReceiptsSnapshot()
        {
            lock(_elementLawGate) return new List<TransientEventReceipt>(_eventReceipts).AsReadOnly();
        }

        public IReadOnlyList<TransientScheduleTarget> ScheduleTargetsSnapshot()
        {
            RequireScheduleOwnership();
            lock(_elementLawGate)
            {
                var result=new List<TransientScheduleTarget>();
                foreach(var element in _elements)
                {
                    if(element==null||element.Owner.Value.StartsWith("$",StringComparison.Ordinal)) continue;
                    if(element.Kind!=ElementKind.Resistor&&element.Kind!=ElementKind.VoltageSource&&element.Kind!=ElementKind.CurrentSource) continue;
                    bool thermal=false;
                    foreach(var binding in _thermal) if(binding.Primitive==element.Owner) { thermal=true; break; }
                    string reason=thermal?"A thermal material binding owns this resistor law.":
                        _drives.ContainsKey(element.Owner)?"A time-dependent drive owns this source. This editor cannot restore its dynamic law from a scalar baseline.":"";
                    result.Add(new TransientScheduleTarget(element,reason));
                }
                result.Sort((a,b)=>string.CompareOrdinal(a.Owner.Value,b.Owner.Value));
                return result.AsReadOnly();
            }
        }

        /// <summary>Cancel pending commands only. Accepted history and already
        /// applied laws are not rolled back; canceled IDs stay reserved.</summary>
        public int CancelScheduledChanges(IEnumerable<string> ids)
        {
            RequireScheduleOwnership();
            if(ids==null) throw new ArgumentNullException(nameof(ids));
            var requested=new HashSet<string>(StringComparer.Ordinal);
            foreach(string id in ids)
            {
                if(string.IsNullOrWhiteSpace(id)||!requested.Add(id))
                    throw new ArgumentException("Cancellation IDs must be nonempty and distinct.");
                if(requested.Count>MaximumPendingChanges) throw new ArgumentException("Cancellation budget exceeded.");
            }
            if(requested.Count==0) return 0;
            lock(_elementLawGate)
            {
                var found=new HashSet<string>(StringComparer.Ordinal);
                foreach(var change in _scheduledChanges) if(requested.Contains(change.Id)) found.Add(change.Id);
                if(found.Count!=requested.Count)
                    throw new ArgumentException("At least one cancellation ID is no longer pending. No commands were removed.");
                return _scheduledChanges.RemoveAll(change=>requested.Contains(change.Id));
            }
        }

        private void RequireScheduleOwnership()
        {
            if(State!=SimulationRunState.Ready&&State!=SimulationRunState.Paused)
                throw new InvalidOperationException("Wait for acknowledged Pause before editing the event schedule.");
        }

        private void ValidateScheduledChange(TransientScheduledChange change)
        {
            if(change.TimeSeconds<Time||(!IsContinuous&&change.TimeSeconds>=EndSeconds))
                throw new ArgumentException("Event "+change.Id+" precedes accepted time or reaches a bounded record's end.");
            int position;
            if(!_primitivePositions.TryGetValue(change.Owner,out position)||change.Owner.Value.StartsWith("$",StringComparison.Ordinal))
                throw new ArgumentException("Event target must be an ordinary compiled primitive, not an instrument/private owner.");
            var original=_elements[position];
            var replacement=change.Replacement();
            if(original.Kind!=replacement.Kind||original.NetA!=replacement.NetA||original.NetB!=replacement.NetB)
                throw new ArgumentException("Scheduled laws cannot alter terminals, element kind or matrix branch structure.");
            foreach(var binding in _thermal) if(binding.Primitive==change.Owner)
                throw new ArgumentException("A thermal binding owns this resistor law.");
            replacement.CheckRange(0);
            if(_generator!=null) foreach(var channel in _generator.Channels) if(channel.Connected&&channel.Settings.Enabled)
            {
                replacement.CheckRange(channel.Settings.MinimumFrequencyHz);
                replacement.CheckRange(BenchFrequencyPolicy.HighestRequestedHz(channel.Settings));
            }
        }

        private static bool AddBoundary(Dictionary<ComponentInstanceId,HashSet<double>> boundaries,TransientScheduledChange change)
        {
            HashSet<double> times;
            if(!boundaries.TryGetValue(change.Owner,out times))
            {
                times=new HashSet<double>();
                boundaries.Add(change.Owner,times);
            }
            return times.Add(change.TimeSeconds);
        }

        private static int CompareChanges(TransientScheduledChange a,TransientScheduledChange b)
        {
            int timeOrder=a.TimeSeconds.CompareTo(b.TimeSeconds);
            return timeOrder!=0?timeOrder:string.CompareOrdinal(a.Id,b.Id);
        }
    }
}
