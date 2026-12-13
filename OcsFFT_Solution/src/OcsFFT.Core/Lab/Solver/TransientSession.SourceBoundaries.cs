using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class TransientSession
    {
        public const int MaximumGeneratorBoundaryReceipts=16384;
        private long _generatorTimelineRevision;
        private readonly List<GeneratorBoundaryReceipt> _generatorBoundaryReceipts=new List<GeneratorBoundaryReceipt>();
        private readonly List<int> _pendingBoundaryAcknowledgements=new List<int>();

        private double ClipToGeneratorBoundary(double next,SignalGenerator edit)
        {
            if(_generatorOutputsOff||Volatile.Read(ref _generatorOffRequested)!=0) return next;
            var timeline=edit==null?_sourceTimeline:new GeneratorTimeline(edit);
            if(timeline==null) return next;
            double? boundary=timeline.NextFiniteBoundaryAfter(Time);
            return boundary.HasValue?Math.Min(next,boundary.Value):next;
        }

        private List<LabElement> ElementsAtIntervalEnd(List<LabElement> elements,
            IReadOnlyDictionary<ComponentInstanceId,Func<double,double>> drives,double time,GeneratorTimeline timeline,bool outputsOff)
        {
            if(outputsOff)
            {
                Dictionary<ComponentInstanceId,Func<double,double>> retained=null;
                if(_generator!=null) foreach(var channel in _generator.Channels)
                {
                    var owner=GeneratorNetwork.SourceOwner(channel.Number);
                    if(!drives.ContainsKey(owner)) continue;
                    if(retained==null) retained=new Dictionary<ComponentInstanceId,Func<double,double>>(drives);
                    retained.Remove(owner);
                }
                // OFF replaces the driven primitive with leakage later. Do not
                // evaluate a disabled waveform/noise/phase law on the way there.
                return TransientSolver.AtTime(elements,retained==null?drives:retained,time);
            }
            if(timeline==null) return TransientSolver.AtTime(elements,drives,time);
            Dictionary<ComponentInstanceId,Func<double,double>> endpointDrives=null;
            foreach(var boundary in timeline.FiniteBoundaries)
            {
                if(boundary.PhysicalSeconds!=time) continue;
                var owner=GeneratorNetwork.SourceOwner(boundary.Channel);
                if(!drives.ContainsKey(owner)) throw new ArgumentException("Finite source boundary has no compiled drive: "+owner);
                if(endpointDrives==null) endpointDrives=new Dictionary<ComponentInstanceId,Func<double,double>>(drives);
                int channel=boundary.Channel;
                endpointDrives[owner]=seconds=>timeline.OpenCircuitVoltsAtIntervalEnd(channel,seconds);
            }
            return TransientSolver.AtTime(elements,endpointDrives==null?drives:endpointDrives,time);
        }

        private bool StartsAtGeneratorBoundary(GeneratorTimeline timeline,bool sourceChanged,bool outputsOff)
        {
            if(sourceChanged||outputsOff||timeline==null) return false;
            foreach(var boundary in timeline.FiniteBoundaries) if(boundary.PhysicalSeconds==Time) return true;
            return false;
        }

        private GeneratorBoundaryCommit PrepareGeneratorBoundaryCommit(GeneratorTimeline timeline,long revision,double next,bool sourceChanged,bool outputsOff)
        {
            var commit=new GeneratorBoundaryCommit(revision);
            foreach(int index in _pendingBoundaryAcknowledgements)
            {
                var receipt=_generatorBoundaryReceipts[index];
                bool sameLaw=!sourceChanged&&!outputsOff&&receipt.TimelineRevision==revision;
                commit.Updates.Add((index,receipt.AcceptLater(next,sameLaw)));
            }
            if(timeline!=null&&!outputsOff)
                foreach(var boundary in timeline.FiniteBoundaries)
                    if(boundary.PhysicalSeconds==next) commit.Reached.Add(new GeneratorBoundaryReceipt(boundary,revision));
            if(_generatorBoundaryReceipts.Count+commit.Reached.Count>MaximumGeneratorBoundaryReceipts)
                throw new InvalidOperationException("Finite source boundary receipt budget exhausted; no unacknowledged source boundary or circuit state was committed.");
            return commit;
        }

        private void CommitGeneratorBoundaries(GeneratorBoundaryCommit commit)
        {
            foreach(var update in commit.Updates) _generatorBoundaryReceipts[update.Index]=update.Receipt;
            _pendingBoundaryAcknowledgements.Clear();
            foreach(var receipt in commit.Reached)
            {
                _pendingBoundaryAcknowledgements.Add(_generatorBoundaryReceipts.Count);
                _generatorBoundaryReceipts.Add(receipt);
            }
            _generatorTimelineRevision=commit.Revision;
        }

        /// <summary>Exclusive-owner snapshot like Snapshot(); immutable receipts
        /// can then be published/read while the session worker resumes.</summary>
        public IReadOnlyList<GeneratorBoundaryReceipt> GeneratorBoundaryReceiptsSnapshot()
        {
            RequireScheduleOwnership();
            return new List<GeneratorBoundaryReceipt>(_generatorBoundaryReceipts).AsReadOnly();
        }

        public IReadOnlyList<GeneratorFiniteBoundary> PendingGeneratorBoundariesSnapshot()
        {
            RequireScheduleOwnership();
            var result=new List<GeneratorFiniteBoundary>();
            if(_generatorOutputsOff||_sourceTimeline==null) return result.AsReadOnly();
            foreach(var boundary in _sourceTimeline.FiniteBoundaries) if(boundary.PhysicalSeconds>Time) result.Add(boundary);
            return result.AsReadOnly();
        }

        private sealed class GeneratorBoundaryCommit
        {
            internal readonly long Revision;
            internal readonly List<(int Index,GeneratorBoundaryReceipt Receipt)> Updates=new List<(int,GeneratorBoundaryReceipt)>();
            internal readonly List<GeneratorBoundaryReceipt> Reached=new List<GeneratorBoundaryReceipt>();
            internal GeneratorBoundaryCommit(long revision) { Revision=revision; }
        }
    }
}
