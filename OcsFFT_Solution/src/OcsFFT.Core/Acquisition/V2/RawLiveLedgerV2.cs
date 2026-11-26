using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawLedgerSnapshotV2
    {
        public readonly ulong First,Next,Data,ImplicitGap,ExplicitGap,MissingSequences;
        public readonly long PublishedSegments,EvictedSegments,PinnedRefusals;
        public RawLedgerSnapshotV2(ulong first,ulong next,ulong data,ulong implicitGap,ulong explicitGap,ulong missingSequences,long published,long evicted,long pinned)
        {First=first;Next=next;Data=data;ImplicitGap=implicitGap;ExplicitGap=explicitGap;MissingSequences=missingSequences;PublishedSegments=published;EvictedSegments=evicted;PinnedRefusals=pinned;}
        public bool GridConserved
        {
            get {
                if(Next<First || Data>ulong.MaxValue-ImplicitGap || Data+ImplicitGap>ulong.MaxValue-ExplicitGap)return false;
                return Data+ImplicitGap+ExplicitGap==Next-First;
            }
        }
    }
    /// <summary>Single ingest writer publishes coherent, allocation-free
    /// snapshots only after store publication. Readers never access the live
    /// ledger directly and retry a bounded number of times. Produced/source
    /// terminal remains unknown unless independently witnessed elsewhere.</summary>
    public sealed class RawLiveLedgerV2
    {
        private readonly ulong _first;
        private long _version,_published,_evicted,_pinned;
        private ulong _next,_data,_implicitGap,_explicitGap,_missingSequences;
        public RawLiveLedgerV2(ulong first) {_first=first;_next=first;}
        internal void Publish(FrameContinuityV2 ledger,RawSegmentStoreV2 store)
        {
            Interlocked.Increment(ref _version);
            Volatile.Write(ref _next,ledger.NextSample);Volatile.Write(ref _data,ledger.DataSamples);
            Volatile.Write(ref _implicitGap,ledger.ImplicitGapSamples);Volatile.Write(ref _explicitGap,ledger.ExplicitGapSamples);
            Volatile.Write(ref _missingSequences,ledger.MissingFrameSequences);Volatile.Write(ref _published,store.PublishedSegments);
            Volatile.Write(ref _evicted,store.EvictedSegments);Volatile.Write(ref _pinned,store.PinnedRefusals);
            Interlocked.Increment(ref _version);
        }
        public bool TryRead(out RawLedgerSnapshotV2 value)
        {
            value=default(RawLedgerSnapshotV2);
            for(int i=0;i<32;i++)
            {
                long before=Volatile.Read(ref _version);if((before&1)!=0)continue;
                var sample=new RawLedgerSnapshotV2(_first,Volatile.Read(ref _next),Volatile.Read(ref _data),Volatile.Read(ref _implicitGap),
                    Volatile.Read(ref _explicitGap),Volatile.Read(ref _missingSequences),Volatile.Read(ref _published),Volatile.Read(ref _evicted),Volatile.Read(ref _pinned));
                if(before==Volatile.Read(ref _version)){value=sample;return true;}
            }
            return false;
        }
    }
}
