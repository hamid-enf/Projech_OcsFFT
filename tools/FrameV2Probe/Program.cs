using System;
using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Acquisition.V2;

internal static class Program
{
    private static int passed, failed;
    private static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (ok) passed++; else failed++;
    }
    private static void Put64(byte[] a, int pos, ulong n) { BinaryPrimitives.WriteUInt64LittleEndian(a.AsSpan(pos, 8), n); }
    private static void Put32(byte[] a, int pos, uint n) { BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(pos, 4), n); }
    private static byte[] Packet(ulong seq, ulong g, uint count, uint mask = 3, byte bytes = 1,
        byte flags = 0, ulong stream = 1, ulong num = 3000000, ulong den = 1, ulong epoch = 0)
    {
        int channels = 0; for (int i = 0; i < 32; i++) if ((mask & (1u << i)) != 0) channels++;
        int len = flags == 1 ? 0 : checked((int)count * channels * bytes);
        byte[] b = new byte[FrameV2.HeaderSize + len];
        b[0]=(byte)'E'; b[1]=(byte)'N'; b[2]=(byte)'F'; b[3]=(byte)'2'; b[4]=2; b[5]=flags; b[6]=bytes; b[7]=72;
        Put64(b, 8, stream); Put64(b, 16, seq); Put64(b, 24, g); Put32(b, 32, count); Put32(b, 36, mask);
        Put64(b, 40, num); Put64(b, 48, den); Put64(b, 56, epoch); Put32(b, 64, (uint)len);
        for (int i=0;i<len;i++) b[72+i] = (byte)(i+1);
        return b;
    }
    private static bool Parse(byte[] b, out FrameV2 f)
    { ReadOnlyMemory<byte> p; return FrameV2.TryParseFrame(b, 1048576, out f, out p); }
    private sealed class FragmentStream : Stream
    {
        private readonly byte[] data; private int offset; private readonly int maximum;
        public FragmentStream(byte[] data, int maximum) { this.data=data; this.maximum=maximum; }
        public int ReadOffset { get { return offset; } }
        public override int Read(byte[] b, int off, int count)
        { int n = Math.Min(Math.Min(count, maximum), data.Length-offset); Array.Copy(data, offset, b, off, n); offset += n; return n; }
        public override int Read(Span<byte> destination)
        { int n=Math.Min(Math.Min(destination.Length,maximum),data.Length-offset); data.AsSpan(offset,n).CopyTo(destination); offset+=n; return n; }
        public override bool CanRead { get { return true; } } public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } } public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { } public override long Seek(long x, SeekOrigin o) { throw new NotSupportedException(); }
        public override void SetLength(long x) { throw new NotSupportedException(); }
        public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
    }
    private static void CodecTests()
    {
        var packet = Packet(7, 123, 4, 0x80000005u, 2);
        FrameV2 f; ReadOnlyMemory<byte> payload, plane;
        Check("valid 16-bit planar frame", FrameV2.TryParseFrame(packet, 1024, out f, out payload)
            && f.StreamId == 1 && f.Sequence == 7 && f.FirstSample == 123 && f.Count == 4 && f.PayloadBytes == 24);
        byte[] written=new byte[FrameV2.HeaderSize];
        Check("header writer reproduces validated wire bytes", f.TryWriteHeader(written) && written.AsSpan().SequenceEqual(packet.AsSpan(0,FrameV2.HeaderSize)));
        Array.Fill(written,(byte)0xA5);
        Check("header writer rejects default and short buffers without modification", !default(FrameV2).TryWriteHeader(written)
            && !f.TryWriteHeader(written.AsSpan(0,FrameV2.HeaderSize-1)) && Array.TrueForAll(written,x=>x==0xA5));
        Check("sparse channel planes ordered and zero-copy", f.TryGetPlane(payload, 0, out plane) && plane.Span[0] == 1
            && f.TryGetPlane(payload, 2, out plane) && plane.Span[0] == 9
            && f.TryGetPlane(payload, 31, out plane) && plane.Span[0] == 17 && !f.TryGetPlane(payload, 1, out plane));
        Check("reject trailing bytes", !FrameV2.TryParseFrame(new byte[packet.Length + 1], 1024, out f, out payload));
        var extra = new byte[packet.Length + 1]; Array.Copy(packet, extra, packet.Length);
        Check("reject otherwise valid frame with trailing bytes", !Parse(extra, out f));
        var shortFrame = new byte[packet.Length - 1]; Array.Copy(packet, shortFrame, shortFrame.Length);
        Check("reject short payload", !Parse(shortFrame, out f));
        Check("reject too-small frame limit", !FrameV2.TryReadHeader(packet, packet.Length - 1, out f));
        var b = (byte[])packet.Clone(); b[5]=2; Check("reject unknown flags", !Parse(b, out f));
        b = (byte[])packet.Clone(); b[6]=4; Check("reject unsupported sample encoding", !Parse(b, out f));
        b = (byte[])packet.Clone(); b[68]=1; Check("reject nonzero reserved", !Parse(b, out f));
        b = (byte[])packet.Clone(); Put32(b, 64, 1); Check("reject wrong payload length", !Parse(b, out f));
        b = (byte[])packet.Clone(); Put64(b, 24, ulong.MaxValue - 3); Check("reject G overflow", !Parse(b, out f));
        b = (byte[])packet.Clone(); Put64(b, 48, 0); Check("reject zero rate denominator", !Parse(b, out f));
        b = (byte[])packet.Clone(); Put64(b, 40, 0); Check("reject zero rate numerator", !Parse(b, out f));
        b = (byte[])packet.Clone(); Put64(b, 8, 0); Check("reject zero stream ID", !Parse(b, out f));
        b = (byte[])packet.Clone(); Put32(b, 32, 0); Check("reject zero count", !Parse(b, out f));
        b = (byte[])packet.Clone(); Put32(b, 36, 0); Check("reject empty channel mask", !Parse(b, out f));
        b = Packet(0, 0, 4, num:40000000000UL); Check("64-bit tens-of-gigasamples rate metadata", Parse(b, out f) && f.RateNumerator == 40000000000UL);
        b = (byte[])packet.Clone(); Put32(b, 32, uint.MaxValue); Put32(b,64,0);
        Check("reject overflowing sample payload", !FrameV2.TryReadHeader(b, int.MaxValue, out f));
        b = Packet(0, 0, 10, flags:1);
        Check("explicit gap has no payload", Parse(b, out f) && f.IsGap && f.Count == 10 && f.PayloadBytes == 0);
        b = Packet(0, 0, 4); b[5]=1; Check("gap cannot contain samples", !Parse(b, out f));
    }
    private static void LedgerTests()
    {
        var l = new FrameContinuityV2(1, 3, 1, 0, 0); FrameV2 f; FrameContinuityResult r;
        Parse(Packet(0,0,4), out f); Check("first frame", l.TryAccept(f, out r) && l.NextSample == 4 && l.DataSamples == 4);
        Parse(Packet(1,3,2), out f); Check("reject overlap even before any prior gaps", !l.TryAccept(f, out r) && l.NextSample == 4);
        Parse(Packet(2,7,2), out f); Check("missing sequence and exact index gap", l.TryAccept(f, out r)
            && r.ImplicitGapStart == 4 && r.ImplicitGapCount == 3 && r.MissingFrameSequences == 1 && l.NextSample == 9);
        Parse(Packet(3,9,2, flags:1), out f); Check("explicit gap", l.TryAccept(f, out r)
            && r.ExplicitGapStart == 9 && r.ExplicitGapCount == 2 && l.ExplicitGapSamples == 2);
        Check("grid conservation", l.NextSample == l.DataSamples + l.ImplicitGapSamples + l.ExplicitGapSamples);
        Parse(Packet(3,9,2), out f); Check("reject duplicate without mutation", !l.TryAccept(f, out r) && l.NextSample == 11);
        Parse(Packet(4,10,2), out f); Check("reject overlapping old grid", !l.TryAccept(f, out r) && l.NextSample == 11);
        Parse(Packet(4,11,2,stream:2), out f); Check("reject wrong stream", !l.TryAccept(f, out r));
        Parse(Packet(4,11,2,mask:1), out f); Check("reject changed channel mask", !l.TryAccept(f, out r));
        Parse(Packet(4,11,2,bytes:2), out f); Check("reject changed encoding", !l.TryAccept(f, out r));
        Parse(Packet(4,11,2,num:1), out f); Check("reject rate change without epoch", !l.TryAccept(f, out r));
        Parse(Packet(4,11,2,epoch:1), out f); Check("reject epoch without rate change", !l.TryAccept(f, out r));
        Parse(Packet(4,11,2,num:1,epoch:2), out f); Check("reject missed rate epoch", !l.TryAccept(f, out r));
        Parse(Packet(4,11,2,num:1,epoch:1), out f); Check("accept explicit rate epoch boundary", l.TryAccept(f, out r) && l.NextSample == 13);
        var tail = new FrameContinuityV2(1,3,1,ulong.MaxValue,0);
        Parse(Packet(ulong.MaxValue,0,1), out f); Check("final sequence accepted once", tail.TryAccept(f, out r) && !tail.TryAccept(f, out r));
        var negotiated = new FrameContinuityV2(1,3,1,100,1000);
        Parse(Packet(102,1005,1), out f); Check("initial losses use negotiated start", negotiated.TryAccept(f, out r) && r.MissingFrameSequences == 2 && r.ImplicitGapCount == 5);
        Check("reject terminal before observed extent", !negotiated.TryFinish(102, 1007, out r) && !negotiated.Finished);
        Check("trusted terminal closes explicit tail", negotiated.TryFinish(104, 1009, out r)
            && r.ImplicitGapStart == 1006 && r.ImplicitGapCount == 3 && r.MissingFrameSequences == 1 && negotiated.Finished);
        Check("finished ledger cannot reopen", !negotiated.TryFinish(104,1009,out r) && !negotiated.TryAccept(f,out r));
    }
    private static void StreamTests()
    {
        byte[] a = Packet(0,0,4), b = Packet(1,4,3,flags:1), both = new byte[a.Length+b.Length];
        Array.Copy(a, both, a.Length); Array.Copy(b,0,both,a.Length,b.Length);
        var reader = new FrameStreamReaderV2(new FragmentStream(both,1), new byte[1024]);
        FrameV2 f; ReadOnlyMemory<byte> p;
        Check("stream reads one-byte fragments", reader.ReadNext(out f,out p) && f.Sequence == 0 && p.Length == 8);
        Check("stream reads coalesced following frame", reader.ReadNext(out f,out p) && f.IsGap && f.Sequence == 1 && p.Length == 0);
        Check("clean EOF only at boundary", !reader.ReadNext(out f,out p));
        bool failedHeader=false, failedBody=false, failedLimit=false, poisoned=false;
        var broken = new FrameStreamReaderV2(new FragmentStream(new byte[4],2),new byte[1024]);
        try { broken.ReadNext(out f,out p); } catch (EndOfStreamException) { failedHeader=true; }
        try { broken.ReadNext(out f,out p); } catch (InvalidOperationException) { poisoned=true; }
        Check("truncation poisons reader", poisoned);
        try { var cut = new byte[a.Length-1]; Array.Copy(a,cut,cut.Length); new FrameStreamReaderV2(new FragmentStream(cut,3),new byte[1024]).ReadNext(out f,out p); } catch (EndOfStreamException) { failedBody=true; }
        try { new FrameStreamReaderV2(new FragmentStream(a,3),new byte[72]).ReadNext(out f,out p); } catch (InvalidDataException) { failedLimit=true; }
        Check("truncated header is failure", failedHeader); Check("truncated body is failure", failedBody); Check("bounded buffer rejects oversized frame", failedLimit);
    }
    private static void PropertyTests()
    {
        var rng = new Random(81273); var ledger = new FrameContinuityV2(1,3,1,0,0);
        ulong seq=0, g=0, data=0, implicitGap=0, explicitGap=0, lostSeq=0;
        bool good=true; FrameV2 f; FrameContinuityResult r;
        for (int i=0;i<10000;i++)
        {
            ulong skipG = (ulong)rng.Next(0,5), skipSeq=(ulong)rng.Next(0,3); uint count=(uint)rng.Next(1,65);
            bool gap = rng.Next(0,8)==0; g+=skipG; seq+=skipSeq;
            var packet=Packet(seq,g,count,flags:gap ? (byte)1 : (byte)0);
            if (!Parse(packet,out f) || !ledger.TryAccept(f,out r) || r.ImplicitGapCount!=skipG
                || r.MissingFrameSequences!=skipSeq || r.ExplicitGapCount!=(gap ? (ulong)count : 0)) { good=false; break; }
            implicitGap+=skipG; lostSeq+=skipSeq; if (gap) explicitGap+=count; else data+=count;
            g+=count; seq++;
        }
        Check("10000 mixed frames conserve randomized grid", good && ledger.NextSample==g && ledger.NextSequence==seq
            && ledger.DataSamples==data && ledger.ImplicitGapSamples==implicitGap && ledger.ExplicitGapSamples==explicitGap
            && ledger.MissingFrameSequences==lostSeq && data+implicitGap+explicitGap==g);
        var dataPacket = Packet(0,0,128); ReadOnlyMemory<byte> payload;
        for (int i=0;i<1000;i++) FrameV2.TryParseFrame(dataPacket,1024,out f,out payload);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<100000;i++) if (!FrameV2.TryParseFrame(dataPacket,1024,out f,out payload)) good=false;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check("100000 in-memory header parses allocate zero managed bytes on test thread", good && allocated==0);
    }
    private sealed class SegmentVisitor : IRawSegmentVisitorV2
    {
        public long Calls, Errors;
        public bool Block, Throw;
        public readonly ManualResetEvent Entered = new ManualResetEvent(false), Release = new ManualResetEvent(false);
        public void Visit(FrameV2 frame, FrameContinuityResult continuity, ReadOnlySpan<byte> payload)
        {
            Interlocked.Increment(ref Calls);
            if (payload.Length != 0 && payload[0] != unchecked((byte)frame.Sequence)) Interlocked.Increment(ref Errors);
            if (Block) { Entered.Set(); if (!Release.WaitOne(5000)) throw new TimeoutException(); }
            if (Throw) throw new InvalidOperationException("injected visitor fault");
        }
    }
    private static SegmentPublishResult Publish(RawSegmentStoreV2 store, ulong seq, uint count=4)
    {
        byte[] packet=Packet(seq,seq * 4,count); packet[72]=unchecked((byte)seq);
        FrameV2 f; ReadOnlyMemory<byte> payload;
        if (!FrameV2.TryParseFrame(packet,1048576,out f,out payload)) throw new Exception("test setup");
        return store.TryPublish(f,default(FrameContinuityResult),payload.Span);
    }
    private static void SegmentTests()
    {
        FrameV2 f; ReadOnlyMemory<byte> p;
        var v=new SegmentVisitor(); var store=new RawSegmentStoreV2(2,32);
        Check("raw segment publish", Publish(store,0)==SegmentPublishResult.Published);
        Check("raw segment visitor sees correct frame", store.TryVisit(0,v)==SegmentReadResult.Read && v.Calls==1 && v.Errors==0);
        Check("raw segment bounded miss", store.TryVisit(1,v)==SegmentReadResult.NotRetained);
        Check("raw segment rejects duplicate", Publish(store,0)==SegmentPublishResult.OutOfOrder);
        var wrong=Packet(1,4,4,stream:2); FrameV2.TryParseFrame(wrong,1024,out f,out p);
        Check("raw segment rejects a different stream", store.TryPublish(f,default(FrameContinuityResult),p.Span)==SegmentPublishResult.InvalidFrame);
        var huge=Packet(1,4,20); FrameV2.TryParseFrame(huge,1024,out f,out p);
        Check("raw segment rejects oversized frame without advancing", store.TryPublish(f,default(FrameContinuityResult),p.Span)==SegmentPublishResult.TooLarge && store.OversizedRefusals==1);
        Check("raw segment retry after refusal", Publish(store,1)==SegmentPublishResult.Published);
        Check("raw segment evicts unpinned oldest", Publish(store,2)==SegmentPublishResult.Published
            && store.EvictedSegments==1 && store.TryVisit(0,v)==SegmentReadResult.NotRetained);
        v.Throw=true; bool visitorThrew=false;
        try { store.TryVisit(2,v); } catch (InvalidOperationException) { visitorThrew=true; } v.Throw=false;
        Check("visitor exception releases pin", visitorThrew && Publish(store,4)==SegmentPublishResult.Published);
        v.Block=true; Exception workerFault=null;
        var worker = new Thread(delegate() { try { store.TryVisit(4,v); } catch(Exception e) { workerFault=e; } }); worker.Start();
        bool entered=v.Entered.WaitOne(3000);
        Check("pinned segment refuses overwrite", entered && Publish(store,6)==SegmentPublishResult.Pinned && store.PinnedRefusals==1);
        v.Release.Set(); worker.Join(); v.Block=false;
        Check("pinned segment retry preserves ordering", workerFault==null && Publish(store,6)==SegmentPublishResult.Published);
        store.Dispose(); store.Dispose();
        Check("disposed segment store fails closed", Publish(store,8)==SegmentPublishResult.Disposed && store.TryVisit(6,v)==SegmentReadResult.Disposed);
        var concurrentStore = new RawSegmentStoreV2(8,32); var concurrentVisitor=new SegmentVisitor();
        long latest=-1; int done=0; long readErrors=0, reads=0; Thread[] readers=new Thread[3];
        for(int t=0;t<readers.Length;t++)
        {
            readers[t]=new Thread(delegate() {
                while (Volatile.Read(ref done)==0)
                {
                    long seen=Interlocked.Read(ref latest); if(seen<0) continue;
                    var status=concurrentStore.TryVisit((ulong)seen,concurrentVisitor);
                    if(status==SegmentReadResult.Read) Interlocked.Increment(ref reads);
                    else if(status!=SegmentReadResult.NotRetained && status!=SegmentReadResult.Busy) Interlocked.Increment(ref readErrors);
                }
            }); readers[t].Start();
        }
        for(ulong seq=0;seq<20000;seq++)
        {
            SegmentPublishResult status;
            do { status=Publish(concurrentStore,seq); if(status==SegmentPublishResult.Pinned) Thread.Yield(); }
            while(status==SegmentPublishResult.Pinned);
            if(status!=SegmentPublishResult.Published) { Interlocked.Increment(ref readErrors); break; }
            Interlocked.Exchange(ref latest,(long)seq);
        }
        Volatile.Write(ref done,1); foreach(var thread in readers) thread.Join();
        Check("multi-reader pinned slot stress remains consistent", concurrentStore.PublishedSegments==20000 && reads>0 && readErrors==0 && concurrentVisitor.Errors==0);
        concurrentStore.Dispose();
        var disposeStore = new RawSegmentStoreV2(2,32); Publish(disposeStore,0);
        var hold = new SegmentVisitor { Block=true }; Exception disposeError=null;
        var pinnedReader=new Thread(delegate() { try { disposeStore.TryVisit(0,hold); } catch(Exception e) { disposeError=e; } });
        pinnedReader.Start(); bool pin=hold.Entered.WaitOne(3000); int disposeComplete=0;
        var disposer=new Thread(delegate() { disposeStore.Dispose(); Volatile.Write(ref disposeComplete,1); }); disposer.Start();
        bool began=SpinWait.SpinUntil(delegate { return disposeStore.TryVisit(0,v)==SegmentReadResult.Disposed; },3000);
        bool waited=Volatile.Read(ref disposeComplete)==0;
        hold.Release.Set(); pinnedReader.Join(); disposer.Join();
        Check("dispose waits for active reader before freeing native memory", pin && began && waited && disposeError==null && disposeComplete==1);
        using(var allocationStore = new RawSegmentStoreV2(4,512))
        {
            byte[] packet=Packet(0,0,128); bool ok=true;
            for(ulong i=0;i<101000;i++)
            {
                Put64(packet,16,i); Put64(packet,24,i*128);
                if (!FrameV2.TryParseFrame(packet,1024,out f,out p) ||
                    allocationStore.TryPublish(f,default(FrameContinuityResult),p.Span)!=SegmentPublishResult.Published) { ok=false; break; }
                if(i==999) break;
            }
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(ulong i=1000;i<101000;i++)
            {
                Put64(packet,16,i); Put64(packet,24,i*128);
                if(!FrameV2.TryParseFrame(packet,1024,out f,out p) ||
                    allocationStore.TryPublish(f,default(FrameContinuityResult),p.Span)!=SegmentPublishResult.Published) { ok=false; break; }
            }
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Check("warmed raw segment publish allocates no managed bytes on writer thread", ok && allocated==0);
        }
    }
    private static void ReducerTests()
    {
        var rng=new Random(123456); bool all=true; FrameV2 frame; ReadOnlyMemory<byte> payload; int written, scalarWritten;
        for(int trial=0;trial<500;trial++)
        {
            uint count=(uint)rng.Next(1,400); byte width=(byte)(trial%2+1); byte[] packet=Packet(0,123,count,mask:5,bytes:width);
            for(int i=72;i<packet.Length;i++) packet[i]=(byte)rng.Next(0,256);
            if(!FrameV2.TryParseFrame(packet,1048576,out frame,out payload)) { all=false; break; }
            int blocks=((int)count+63)/64; var fast=new RawBlockStatsV2[blocks]; var scalar=new RawBlockStatsV2[blocks];
            for(int ch=0;ch<=2;ch+=2)
            {
                if(RawBlockReducerV2.Reduce(frame,payload.Span,ch,fast,out written)!=RawReduceResultV2.Reduced || written!=blocks ||
                    RawBlockReducerV2.Reduce(frame,payload.Span,ch,scalar,out scalarWritten,true)!=RawReduceResultV2.Reduced || scalarWritten!=blocks)
                { all=false; break; }
                int plane=ch==0 ? 0 : (int)count*width;
                for(int block=0;block<blocks;block++)
                {
                    int offset=block*64, n=Math.Min(64,(int)count-offset); short min=short.MaxValue,max=short.MinValue; long sum=0; ulong sq=0;
                    for(int i=0;i<n;i++)
                    {
                        int at=72+plane+(offset+i)*width;
                        short v=width==1 ? unchecked((sbyte)packet[at]) : BinaryPrimitives.ReadInt16LittleEndian(packet.AsSpan(at,2));
                        if(v<min)min=v; if(v>max)max=v; sum+=v; sq+=(ulong)((long)v*v);
                    }
                    var x=fast[block]; var y=scalar[block];
                    if(x.FirstSample!=123UL+(uint)offset || x.Count!=n || x.Min!=min || x.Max!=max || x.Sum!=sum || x.SumSquares!=sq ||
                        x.Min!=y.Min || x.Max!=y.Max || x.Sum!=y.Sum || x.SumSquares!=y.SumSquares) all=false;
                }
            }
        }
        Check("raw block reducer matches scalar reference for 500 random signed frames, planes and tails",all);
        byte[] extreme=Packet(0,0,64,mask:1,bytes:2);
        for(int i=0;i<64;i++) BinaryPrimitives.WriteInt16LittleEndian(extreme.AsSpan(72+2*i,2),short.MinValue);
        FrameV2.TryParseFrame(extreme,1024,out frame,out payload); var result=new RawBlockStatsV2[1];
        Check("reducer handles negative full-scale squares exactly",RawBlockReducerV2.Reduce(frame,payload.Span,0,result,out written)==RawReduceResultV2.Reduced
            && result[0].Min==short.MinValue && result[0].Max==short.MinValue && result[0].Sum==-2097152 && result[0].SumSquares==68719476736UL);
        Check("reducer requires sufficient caller-owned output",RawBlockReducerV2.Reduce(frame,payload.Span,0,Span<RawBlockStatsV2>.Empty,out written)==RawReduceResultV2.InsufficientOutput && written==0);
        Check("reducer rejects missing channel",RawBlockReducerV2.Reduce(frame,payload.Span,1,result,out written)==RawReduceResultV2.InvalidInput);
        var gap=Packet(0,0,10,mask:1,flags:1); FrameV2.TryParseFrame(gap,1024,out frame,out payload);
        Check("reducer does not turn a gap into samples",RawBlockReducerV2.Reduce(frame,payload.Span,0,result,out written)==RawReduceResultV2.Gap && written==0);
    }
    private static void EnvelopeIndexTests()
    {
        var rng=new Random(76231); var index=new RawEnvelopeIndexV2(5000); bool matches=true;
        FrameV2 frame; ReadOnlyMemory<byte> payload; RawBlockStatsV2 stats;
        for(int trial=0;trial<250;trial++)
        {
            uint count=(uint)rng.Next(1,5001); byte width=(byte)(trial%2+1); int channel=trial%3==0?0:2;
            byte[] packet=Packet((ulong)trial,1000,count,mask:5,bytes:width);
            for(int i=72;i<packet.Length;i++) packet[i]=(byte)rng.Next(256);
            if(!FrameV2.TryParseFrame(packet,1048576,out frame,out payload) || index.Build(frame,payload.Span,channel)!=RawReduceResultV2.Reduced) {matches=false; break;}
            for(int query=0;query<25;query++)
            {
                int start=rng.Next((int)count), end=rng.Next(start+1,(int)count+1);
                if(!index.TryQuery(frame,payload.Span,(ulong)(1000+start),(ulong)(1000+end),out stats)) {matches=false; break;}
                short min=short.MaxValue,max=short.MinValue; long sum=0; ulong sq=0; int plane=channel==0 ? 0 : (int)count*width;
                for(int i=start;i<end;i++)
                {
                    int at=72+plane+i*width;
                    short v=width==1?unchecked((sbyte)packet[at]):BinaryPrimitives.ReadInt16LittleEndian(packet.AsSpan(at,2));
                    if(v<min)min=v; if(v>max)max=v; sum+=v; sq+=(ulong)((long)v*v);
                }
                if(stats.FirstSample!=(ulong)(1000+start) || stats.Count!=end-start || stats.Min!=min || stats.Max!=max || stats.Sum!=sum || stats.SumSquares!=sq) {matches=false; break;}
            }
            if(!matches) break;
        }
        Check("radix-16 exact windows match 6250 random raw queries",matches);
        byte[] simple=Packet(0,100,130,mask:1); FrameV2.TryParseFrame(simple,1024,out frame,out payload);
        Check("index build",index.Build(frame,payload.Span,0)==RawReduceResultV2.Reduced);
        var pixels=new PixelEnvelopeV2[10]; int written;
        bool pixelsOk=RawPixelEnvelopeV2.TryBuild(index,frame,payload.Span,100,230,-2,3,pixels,out written) && written==10;
        long totalSum=0; ulong totalSq=0;
        for(int i=0;i<written;i++)
        {
            if(pixels[i].EndSample-pixels[i].FirstSample!=13 || pixels[i].FirstSample!=(ulong)(100+13*i) || pixels[i].Min>pixels[i].Max) pixelsOk=false;
            totalSum+=pixels[i].RawSum; totalSq+=pixels[i].RawSumSquares;
        }
        RawBlockStatsV2 full; index.TryQuery(frame,payload.Span,100,230,out full);
        Check("pixel envelope covers grid once and preserves raw moments",pixelsOk && totalSum==full.Sum && totalSq==full.SumSquares);
        Check("negative scale reverses envelope extrema",pixels[0].Min==-23 && pixels[0].Max==1 && pixels[0].Mean==-11);
        Check("non-finite calibration is rejected",!RawPixelEnvelopeV2.TryBuild(index,frame,payload.Span,100,230,double.NaN,0,pixels,out written) && written==0);
        Check("index rejects outside frame",!index.TryQuery(frame,payload.Span,99,101,out stats) && !index.TryQuery(frame,payload.Span,100,231,out stats));
        var different=Packet(1,100,130,mask:1); FrameV2 other; ReadOnlyMemory<byte> otherPayload; FrameV2.TryParseFrame(different,1024,out other,out otherPayload);
        Check("index rejects stale frame sequence",!index.TryQuery(other,otherPayload.Span,100,120,out stats));
        var gap=Packet(2,100,1,mask:1,flags:1); FrameV2.TryParseFrame(gap,1024,out other,out otherPayload);
        Check("gap rebuild invalidates old index",index.Build(other,otherPayload.Span,0)==RawReduceResultV2.Gap && !index.TryQuery(frame,payload.Span,100,120,out stats));
    }
    private sealed class PixelConsumer : IRawCursorConsumerV2
    {
        private readonly RawEnvelopeIndexV2 index=new RawEnvelopeIndexV2(64);
        public readonly PixelEnvelopeV2[] Pixels=new PixelEnvelopeV2[2];
        public bool Good; public int Written;
        public void Consume(FrameV2 frame, FrameContinuityResult continuity, ulong start, ulong count, ReadOnlySpan<byte> payload)
        { Good=index.Build(frame,payload,0)==RawReduceResultV2.Reduced &&
            RawPixelEnvelopeV2.TryBuild(index,frame,payload,frame.FirstSample,frame.FirstSample+frame.Count,1,0,Pixels,out Written); }
    }
    private sealed class ReducerConsumer : IRawCursorConsumerV2
    {
        public readonly RawBlockStatsV2[] Blocks = new RawBlockStatsV2[4];
        public int Written;
        public RawReduceResultV2 Status;
        public void Consume(FrameV2 frame, FrameContinuityResult continuity, ulong start, ulong count, ReadOnlySpan<byte> payload)
        { Status=RawBlockReducerV2.Reduce(frame,payload,0,Blocks,out Written); }
    }
    private sealed class CursorConsumer : IRawCursorConsumerV2
    {
        public int Calls; public ulong Start,Count; public FrameV2 Last; public bool Throw;
        public void Consume(FrameV2 frame, FrameContinuityResult continuity, ulong start, ulong count, ReadOnlySpan<byte> payload)
        { Calls++; Last=frame; Start=start; Count=count; if(Throw) throw new InvalidOperationException("cursor test fault"); }
    }
    private static void CursorTests()
    {
        using(var store=new RawSegmentStoreV2(2,32))
        {
            var consumer=new CursorConsumer(); var cursor=new RawConsumerCursorV2(1,3,1,0,0,consumer);
            Check("cursor missing segment leaves position",cursor.TryAdvanceTo(store,0)==SegmentReadResult.NotRetained && cursor.NextSample==0 && consumer.Calls==0);
            Check("latest cursor on empty store does not advance",cursor.TryAdvanceLatest(store)==SegmentReadResult.NotRetained && cursor.NextSample==0);
            Publish(store,0); Publish(store,1); Publish(store,2);
            Check("cursor advances all planes to retained frame and counts unavailable grid",cursor.TryAdvanceLatest(store)==SegmentReadResult.Read
                && consumer.Last.ChannelMask==3 && consumer.Start==0 && consumer.Count==8 && cursor.UnavailableGridSamples==8 && cursor.NextSample==12);
            Check("latest cursor does not repeat same frame",cursor.TryAdvanceLatest(store)==SegmentReadResult.NotRetained && consumer.Calls==1);
            bool backward=false; try { cursor.TryAdvanceTo(store,1); } catch(ArgumentOutOfRangeException) { backward=true; }
            Check("cursor rejects backward sequence",backward && cursor.NextSample==12);
            Publish(store,3); consumer.Throw=true; bool threw=false;
            try { cursor.TryAdvanceTo(store,3); } catch(InvalidOperationException) { threw=true; }
            Check("cursor faults on consumer exception without advancing",threw && cursor.Faulted && cursor.NextSample==12);
            Check("cursor failure releases segment pin",Publish(store,5)==SegmentPublishResult.Published);
        }
    }
    private sealed class ContinuityVisitor : IRawSegmentVisitorV2
    {
        public FrameV2 Frame;
        public FrameContinuityResult Continuity;
        public void Visit(FrameV2 frame, FrameContinuityResult continuity, ReadOnlySpan<byte> raw)
        { Frame=frame; Continuity=continuity; }
    }
    private static void PipelineTests()
    {
        byte[] a=Packet(0,0,4), b=Packet(1,6,2), c=Packet(2,8,2,flags:1), d=Packet(3,10,1);
        byte[] all = new byte[a.Length+b.Length+c.Length+d.Length]; int pos=0;
        foreach (byte[] part in new[]{a,b,c,d}) { Array.Copy(part,0,all,pos,part.Length); pos+=part.Length; }
        using(var store=new RawSegmentStoreV2(2,32))
        {
            var ledger=new FrameContinuityV2(1,3,1,0,0);
            var source=new FrameStreamReaderV2(new FragmentStream(all,3),new byte[1024]);
            var pipeline=new RawFramePipelineV2(new OrderedFrameIngressV2(source,ledger),store);
            Check("new raw pipeline publishes independent frames", pipeline.Step()==RawPipelineStepV2.Published
                && pipeline.Step()==RawPipelineStepV2.Published && store.PublishedSegments==2);
            var reducer=new ReducerConsumer(); var reduceCursor=new RawConsumerCursorV2(1,3,1,0,0,reducer);
            Check("raw pipeline to cursor to block reducer", reduceCursor.TryAdvanceTo(store,0)==SegmentReadResult.Read
                && reducer.Status==RawReduceResultV2.Reduced && reducer.Written==1 && reducer.Blocks[0].Count==4
                && reducer.Blocks[0].Min==1 && reducer.Blocks[0].Max==4 && reducer.Blocks[0].Sum==10);
            var pixels=new PixelConsumer(); var pixelsCursor=new RawConsumerCursorV2(1,3,1,0,0,pixels);
            Check("raw pipeline to cursor to indexed pixel envelope", pixelsCursor.TryAdvanceTo(store,0)==SegmentReadResult.Read
                && pixels.Good && pixels.Written==2 && pixels.Pixels[0].Min==1 && pixels.Pixels[0].Max==2
                && pixels.Pixels[1].Min==3 && pixels.Pixels[1].Max==4);
            var cv=new ContinuityVisitor();
            Check("raw store retains exact implicit gap", store.TryVisit(1,cv)==SegmentReadResult.Read
                && cv.Continuity.ImplicitGapStart==4 && cv.Continuity.ImplicitGapCount==2);
            var hold=new SegmentVisitor { Block=true }; Exception error=null;
            var thread=new Thread(delegate() { try { store.TryVisit(0,hold); } catch(Exception e) { error=e; } }); thread.Start();
            bool entered=hold.Entered.WaitOne(3000);
            var blocked=pipeline.Step();
            Check("pipeline retains one frame on pin pressure", entered && blocked==RawPipelineStepV2.Backpressured
                && pipeline.HasPendingFrame && store.PublishedSegments==2 && ledger.NextSample==10);
            hold.Release.Set(); thread.Join();
            Check("pipeline retries without skipping source frame", error==null && pipeline.Step()==RawPipelineStepV2.Published
                && store.TryVisit(2,cv)==SegmentReadResult.Read && cv.Frame.IsGap && cv.Continuity.ExplicitGapCount==2
                && pipeline.Step()==RawPipelineStepV2.Published && store.TryVisit(3,cv)==SegmentReadResult.Read && cv.Frame.FirstSample==10);
            Check("new pipeline EOF stays unverified", pipeline.Step()==RawPipelineStepV2.SourceEnded && pipeline.SourceEnded && !ledger.Finished);
        }
        using(var small = new RawSegmentStoreV2(2,1))
        {
            var l=new FrameContinuityV2(1,3,1,0,0);
            var pipeline=new RawFramePipelineV2(new OrderedFrameIngressV2(new FrameStreamReaderV2(new FragmentStream(a,10),new byte[1024]),l),small);
            bool rejected=false, sticky=false;
            try { pipeline.Step(); } catch(InvalidDataException) { rejected=true; }
            try { pipeline.Step(); } catch(InvalidOperationException) { sticky=true; }
            Check("pipeline store failure is terminal, never silently dropped", rejected && sticky && pipeline.Faulted && small.PublishedSegments==0 && l.DataSamples==4);
        }
    }
    private sealed class CounterConsumer : IRawCursorConsumerV2
    {
        public long Samples, Errors;
        public void Consume(FrameV2 frame, FrameContinuityResult continuity, ulong start, ulong unavailable, ReadOnlySpan<byte> payload)
        {
            if(unavailable!=0 || continuity.ImplicitGapCount!=0 || continuity.ExplicitGapCount!=0) Errors++;
            int offset=0;
            for(int channel=0;channel<32;channel++) if((frame.ChannelMask&(1u<<channel))!=0)
                for(uint i=0;i<frame.Count;i++)
                {
                    short actual=frame.BytesPerSample==1 ? unchecked((sbyte)payload[offset++]) : BinaryPrimitives.ReadInt16LittleEndian(payload.Slice(offset,2));
                    if(frame.BytesPerSample==2) offset+=2;
                    if(actual!=SyntheticFrameSourceV2.ExpectedCode(frame.FirstSample+i,channel,frame.BytesPerSample)) Errors++;
                    Samples++;
                }
        }
    }
    private static void SyntheticSourceTests()
    {
        bool all=true;
        for(byte width=1;width<=2;width++)
        {
            const ulong first=1099511627776UL; const int count=10003; const uint mask=0x80000009u;
            var source=new SyntheticFrameSourceV2(57,17,first,count,137,mask,width,40000000000UL,1);
            var ledger=new FrameContinuityV2(57,mask,width,17,first); var ingress=new OrderedFrameIngressV2(source,ledger);
            using(var store=new RawSegmentStoreV2(8,137*3*width))
            {
                var pipeline=new RawFramePipelineV2(ingress,store); var consumer=new CounterConsumer();
                var cursor=new RawConsumerCursorV2(57,mask,width,17,first,consumer);
                while(true)
                {
                    var state=pipeline.Step(); if(state==RawPipelineStepV2.SourceEnded) break;
                    if(state!=RawPipelineStepV2.Published || cursor.TryAdvanceTo(store,ledger.NextSequence-1)!=SegmentReadResult.Read) { all=false; break; }
                }
                all &= consumer.Errors==0 && consumer.Samples==count*3 && ledger.DataSamples==count
                    && ledger.ImplicitGapSamples==0 && ledger.ExplicitGapSamples==0 && ledger.NextSample==first+count && !ledger.Finished;
            }
        }
        Check("synthetic counter source through raw store and synchronized cursor, sparse 8/16-bit planes",all);
        Check("counter code agrees with independent golden vectors", SyntheticFrameSourceV2.ExpectedCode(0,0,1)==-81
            && SyntheticFrameSourceV2.ExpectedCode(0,3,2)==-32276 && SyntheticFrameSourceV2.ExpectedCode(1099511627776UL,31,2)==24635
            && SyntheticFrameSourceV2.ExpectedCode(18446744073709551610UL,0,2)==3969);
    }
    private static void DirectPipelineTests()
    {
        byte[] a=Packet(0,0,4), b=Packet(1,4,4), c=Packet(2,8,4);
        byte[] combined=new byte[a.Length+b.Length+c.Length]; Array.Copy(a,combined,a.Length); Array.Copy(b,0,combined,a.Length,b.Length); Array.Copy(c,0,combined,a.Length+b.Length,c.Length);
        var stream=new FragmentStream(combined,3); var ledger=new FrameContinuityV2(1,3,1,0,0); FrameContinuityResult result;
        using(var store=new RawSegmentStoreV2(2,32))
        {
            var pipeline=new DirectFrameStreamPipelineV2(stream,store,ledger);
            Check("direct stream-to-native publishes fragmented frames",pipeline.Step(out result)==RawPipelineStepV2.Published && pipeline.Step(out result)==RawPipelineStepV2.Published && ledger.DataSamples==8);
            var visitor=new SegmentVisitor { Block=true }; Exception error=null;
            var reader=new Thread(delegate() { try { store.TryVisit(0,visitor); } catch(Exception e) { error=e; } }); reader.Start();
            bool entered=visitor.Entered.WaitOne(3000);
            bool blocked=pipeline.Step(out result)==RawPipelineStepV2.Backpressured;
            int stopped=stream.ReadOffset; bool blockedAgain=pipeline.Step(out result)==RawPipelineStepV2.Backpressured;
            Check("direct stream backpressure does not consume body or advance ledger",entered && blocked && blockedAgain
                && stopped==a.Length+b.Length+FrameV2.HeaderSize && stream.ReadOffset==stopped && ledger.NextSample==8 && store.PublishedSegments==2);
            visitor.Release.Set(); reader.Join();
            Check("direct pipeline resumes pending frame exactly once",error==null && pipeline.Step(out result)==RawPipelineStepV2.Published && ledger.NextSample==12 && store.PublishedSegments==3);
            Check("direct EOF is not verified terminal",pipeline.Step(out result)==RawPipelineStepV2.SourceEnded && !ledger.Finished);
        }
        byte[] shortBody=new byte[a.Length-1]; Array.Copy(a,shortBody,shortBody.Length);
        using(var store=new RawSegmentStoreV2(2,32))
        {
            var l=new FrameContinuityV2(1,3,1,0,0); var pipe=new DirectFrameStreamPipelineV2(new FragmentStream(shortBody,2),store,l);
            bool fault=false,sticky=false; try { pipe.Step(out result); } catch(EndOfStreamException) { fault=true; }
            try { pipe.Step(out result); } catch(InvalidOperationException) { sticky=true; }
            Check("direct truncated body never advances ledger or publishes",fault && sticky && pipe.Faulted && l.NextSample==0 && store.PublishedSegments==0);
        }
        byte[] shortThird=new byte[a.Length+b.Length+c.Length-1];
        Array.Copy(combined,shortThird,shortThird.Length);
        using(var store=new RawSegmentStoreV2(2,32))
        {
            var l=new FrameContinuityV2(1,3,1,0,0); var pipe=new DirectFrameStreamPipelineV2(new FragmentStream(shortThird,5),store,l);
            bool firstTwo=pipe.Step(out result)==RawPipelineStepV2.Published && pipe.Step(out result)==RawPipelineStepV2.Published;
            bool truncated=false; try { pipe.Step(out result); } catch(EndOfStreamException) { truncated=true; }
            var visitor=new ContinuityVisitor();
            Check("partial overwrite invalidates old segment without claiming new frame",firstTwo && truncated
                && store.EvictedSegments==1 && store.PublishedSegments==2 && l.NextSample==8
                && store.TryVisit(0,visitor)==SegmentReadResult.NotRetained && store.TryVisit(2,visitor)==SegmentReadResult.NotRetained);
        }
        using(var store=new RawSegmentStoreV2(2,2))
        {
            var l=new FrameContinuityV2(1,3,1,0,0); var src=new FragmentStream(a,4); var pipe=new DirectFrameStreamPipelineV2(src,store,l);
            bool bad=false; try { pipe.Step(out result); } catch(InvalidDataException) { bad=true; }
            Check("direct rejects oversized header before reading body",bad && src.ReadOffset==FrameV2.HeaderSize && l.NextSample==0);
        }
    }
    private static void IngressTests()
    {
        byte[] one = Packet(0,0,4), duplicate = Packet(0,0,4), both = new byte[one.Length+duplicate.Length];
        Array.Copy(one,both,one.Length); Array.Copy(duplicate,0,both,one.Length,duplicate.Length);
        var ledger = new FrameContinuityV2(1,3,1,0,0);
        var ingress = new OrderedFrameIngressV2(new FrameStreamReaderV2(new FragmentStream(both,7),new byte[1024]),ledger);
        FrameV2 f; ReadOnlyMemory<byte> p; FrameContinuityResult r; bool bad=false, sticky=false;
        Check("ingress delivers validated frame", ingress.ReadNext(out f,out p,out r) && p.Length==8 && ledger.DataSamples==4);
        try { ingress.ReadNext(out f,out p,out r); } catch (InvalidDataException) { bad=true; }
        try { ingress.ReadNext(out f,out p,out r); } catch (InvalidOperationException) { sticky=true; }
        Check("ingress faults permanently on duplicate", bad && sticky && ingress.Faulted && ledger.DataSamples==4);
        var cleanLedger = new FrameContinuityV2(1,3,1,0,0);
        var clean = new OrderedFrameIngressV2(new FrameStreamReaderV2(new FragmentStream(one,4),new byte[1024]),cleanLedger);
        Check("EOF does not assert verified completion", clean.ReadNext(out f,out p,out r) && !clean.ReadNext(out f,out p,out r)
            && clean.SourceEnded && !cleanLedger.Finished);
    }
    private static void DirectLoopbackTest()
    {
        var listener=new TcpListener(IPAddress.Loopback,0); listener.Start(); int port=((IPEndPoint)listener.LocalEndpoint).Port;
        byte[] a=Packet(0,0,4), b=Packet(1,4,2,flags:1), c=Packet(2,6,4); Exception senderError=null;
        var sender=new Thread(delegate() { try { using(var tcp=new TcpClient()) { tcp.Connect(IPAddress.Loopback,port);
            using(var stream=tcp.GetStream()) { foreach(var frame in new[]{a,b,c}) for(int i=0;i<frame.Length;i+=7) stream.Write(frame,i,Math.Min(7,frame.Length-i)); }
        } } catch(Exception ex) { senderError=ex; } }); sender.Start();
        bool ok=true; int n=0; var ledger=new FrameContinuityV2(1,3,1,0,0); FrameContinuityResult r;
        using(var client=listener.AcceptTcpClient()) using(var store=new RawSegmentStoreV2(4,32))
        {
            client.ReceiveTimeout=3000; var pipeline=new DirectFrameStreamPipelineV2(client.GetStream(),store,ledger); RawPipelineStepV2 step;
            while((step=pipeline.Step(out r))!=RawPipelineStepV2.SourceEnded) { if(step!=RawPipelineStepV2.Published) {ok=false;break;} n++; }
            var visitor=new ContinuityVisitor();
            ok &= store.TryVisit(1,visitor)==SegmentReadResult.Read && visitor.Frame.IsGap && visitor.Continuity.ExplicitGapCount==2;
        }
        sender.Join(); listener.Stop();
        Check("direct TCP loopback to native store with explicit gap",senderError==null && ok && n==3 && ledger.NextSample==10
            && ledger.DataSamples==8 && ledger.ExplicitGapSamples==2 && !ledger.Finished);
    }
    private static void LoopbackTest()
    {
        var listener = new TcpListener(IPAddress.Loopback,0); listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port; Exception senderError = null;
        byte[] first = Packet(0,0,4), gap = Packet(2,7,3,flags:1), last = Packet(3,10,2);
        var sender = new Thread(delegate() { try {
            using (var tcp = new TcpClient()) { tcp.Connect(IPAddress.Loopback,port); using (var stream=tcp.GetStream()) {
                stream.Write(first,0,5); stream.Write(first,5,first.Length-5); stream.Write(gap,0,gap.Length); stream.Write(last,0,last.Length);
            }} } catch (Exception ex) { senderError=ex; } });
        sender.Start(); var ledger = new FrameContinuityV2(1,3,1,0,0); FrameV2 f; ReadOnlyMemory<byte> p; FrameContinuityResult r;
        bool ok=true; int n=0;
        using (var client=listener.AcceptTcpClient()) { client.ReceiveTimeout=3000; var reader=new FrameStreamReaderV2(client.GetStream(),new byte[1024]);
            while (reader.ReadNext(out f,out p)) { ok &= ledger.TryAccept(f,out r); n++; }
        }
        sender.Join(); listener.Stop();
        Check("TCP loopback frames and conservation", senderError == null && ok && n==3 && ledger.NextSample==12
            && ledger.DataSamples==6 && ledger.ImplicitGapSamples==3 && ledger.ExplicitGapSamples==3 && ledger.MissingFrameSequences==1);
    }
    private static void NegotiationTests()
    {
        var request=new FrameRequestV2(3,1,1024,3000000,1); byte[] req=new byte[40], resp=new byte[72];
        FrameRequestV2 parsed; FrameSessionDescriptorV2 descriptor; FrameV2 frame; FrameContinuityResult result;
        Check("negotiation request roundtrip",FrameNegotiationV2.TryWriteRequest(req,3,1,1024,3000000,1)
            && FrameNegotiationV2.TryReadRequest(req,out parsed) && parsed.ChannelMask==3 && parsed.RateNumerator==3000000);
        byte[] expectedRequest=new byte[40] { (byte)'E',(byte)'N',(byte)'2',(byte)'N',2,1,40,1,3,0,0,0,0,4,0,0,
            0xc0,0xc6,0x2d,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0 };
        Check("host request matches independent C golden vector",req.AsSpan().SequenceEqual(expectedRequest));
        Check("negotiation rejects uninitialized and insufficient buffer",!FrameNegotiationV2.TryWriteRequest(req,0,1,1024,3000000,1)
            && !FrameNegotiationV2.TryWriteRequest(new byte[39],3,1,1024,3000000,1)
            && !FrameNegotiationV2.TryWriteRequest(req,3,1,73,3000000,1));
        Check("negotiation response roundtrip",FrameNegotiationV2.TryWriteResponse(resp,request,1,0,0,0)
            && FrameNegotiationV2.TryReadResponse(resp,request,out descriptor) && descriptor.StreamId==1);
        resp[13]=0; Check("negotiation refuses mismatched maximum frame",!FrameNegotiationV2.TryReadResponse(resp,request,out descriptor));
        FrameNegotiationV2.TryWriteResponse(resp,request,1,0,0,0); resp[68]=1;
        Check("negotiation refuses nonzero status or reserved",!FrameNegotiationV2.TryReadResponse(resp,request,out descriptor));
        FrameNegotiationV2.TryWriteResponse(resp,request,1,0,0,0); FrameNegotiationV2.TryReadResponse(resp,request,out descriptor);
        var ledger=descriptor.CreateLedger(); Parse(Packet(0,0,4,num:1,epoch:1),out frame);
        bool refused=!ledger.TryAccept(frame,out result) && ledger.NextSample==0;
        Parse(Packet(0,0,4),out frame);
        Check("negotiated first frame must match rate and epoch",refused && ledger.TryAccept(frame,out result));
        bool over=false; using(var store=new RawSegmentStoreV2(2,128))
        {
            var direct=new DirectFrameStreamPipelineV2(new FragmentStream(Packet(0,0,4),4),store,descriptor.CreateLedger(),75);
            try { direct.Step(out result); } catch(InvalidDataException) { over=true; }
            Check("negotiated maximum enforced before payload",over && direct.Faulted && store.PublishedSegments==0);
        }
        var listener=new TcpListener(IPAddress.Loopback,0); listener.Start(); int port=((IPEndPoint)listener.LocalEndpoint).Port;
        Exception serverError=null; bool serverOk=false;
        var server=new Thread(delegate() { try { using(var peer=listener.AcceptTcpClient()) using(var net=peer.GetStream()) {
            peer.ReceiveTimeout=3000; byte[] incoming=new byte[40]; int pos=0;
            while(pos<incoming.Length) { int n=net.Read(incoming,pos,incoming.Length-pos); if(n==0) throw new EndOfStreamException(); pos+=n; }
            FrameRequestV2 remote; serverOk=FrameNegotiationV2.TryReadRequest(incoming,out remote);
            byte[] response=new byte[72]; serverOk &= FrameNegotiationV2.TryWriteResponse(response,remote,1,0,0,0);
            foreach(byte b in response) net.WriteByte(b);
            byte[] one=Packet(0,0,4), two=Packet(1,4,3,flags:1); net.Write(one,0,one.Length); net.Write(two,0,two.Length);
        } } catch(Exception ex) {serverError=ex;} }); server.Start();
        bool ok=false;
        using(var store=new RawSegmentStoreV2(3,1024))
        using(var session=TcpFrameSessionV2.Connect(IPAddress.Loopback,port,request,store,3000)) {
            ok=session.Step(out result)==RawPipelineStepV2.Published && session.Step(out result)==RawPipelineStepV2.Published
                && session.Step(out result)==RawPipelineStepV2.SourceEnded && session.Ledger.DataSamples==4
                && session.Ledger.ExplicitGapSamples==3 && !session.Ledger.Finished;
        }
        server.Join(); listener.Stop();
        Check("negotiated TCP loopback into raw store",serverError==null && serverOk && ok);
        listener=new TcpListener(IPAddress.Loopback,0); listener.Start(); port=((IPEndPoint)listener.LocalEndpoint).Port;
        serverError=null;
        server=new Thread(delegate() { try { using(var peer=listener.AcceptTcpClient()) using(var net=peer.GetStream()) {
            peer.ReceiveTimeout=3000; byte[] incoming=new byte[40]; int pos=0;
            while(pos<incoming.Length) {int n=net.Read(incoming,pos,incoming.Length-pos); if(n==0) throw new EndOfStreamException(); pos+=n;}
            byte[] response=new byte[72]; FrameNegotiationV2.TryWriteResponse(response,request,1,0,0,0); response[68]=1;
            net.Write(response,0,response.Length);
        } } catch(Exception ex) { serverError=ex; } }); server.Start();
        bool rejected=false;
        using(var store=new RawSegmentStoreV2(2,1024)) {
            try { using(var bad=TcpFrameSessionV2.Connect(IPAddress.Loopback,port,request,store,3000)) { } }
            catch(InvalidDataException) {rejected=true;}
            Check("TCP client fails closed on invalid negotiation",rejected && store.PublishedSegments==0);
        }
        server.Join(); listener.Stop(); Check("invalid-negotiation peer completed",serverError==null);
    }
    private sealed class GatedWriteStream : MemoryStream
    {
        public readonly ManualResetEvent Gate=new ManualResetEvent(false);
        public override Task WriteAsync(byte[] buffer,int offset,int count,CancellationToken token)
        { Gate.WaitOne(); return base.WriteAsync(buffer,offset,count,token); }
    }
    private sealed class FailingWriteStream : MemoryStream
    {
        public override Task WriteAsync(byte[] buffer,int offset,int count,CancellationToken token)
        { throw new IOException("simulated writer fault"); }
    }
    private static void RecorderOwnedTransferTests()
    {
        bool all=true;
        for(byte width=1;width<=2;width++)
        {
            var request=new FrameRequestV2(3,width,200,3000000,1);
            var session=new FrameSessionDescriptorV2(request,1,0,0,0);
            using(var stream=new GatedWriteStream()) using(var recorder=new RawRecorderV2(stream,session,2,256))
            {
                bool owned=recorder.AcceptsBufferCapacity(256) && !recorder.AcceptsBufferCapacity(128);
                var packets=new[]{Packet(0,0,4,bytes:width),Packet(1,4,4,bytes:width),Packet(2,8,4,bytes:width),
                    Packet(3,12,3,bytes:width,flags:1),Packet(4,18,2,bytes:width),Packet(5,20,2,bytes:width,flags:1)};
                FrameContinuityResult c=default(FrameContinuityResult);byte[] buffer=new byte[256];
                for(int i=0;i<4;i++)
                {
                    FrameV2 f;ReadOnlyMemory<byte> payload;
                    if(!FrameV2.TryParseFrame(packets[i],200,out f,out payload))throw new Exception("owned fixture");
                    payload.Span.CopyTo(buffer);byte[] before=buffer;
                    recorder.ConsumeOwned(f,c,f.FirstSample,0,ref buffer,payload.Length);
                    owned &= !ReferenceEquals(before,buffer) && buffer.Length==256;
                    Array.Fill(buffer,(byte)0xee);
                }
                RawRecorderSnapshotV2 blocked=recorder.GetSnapshot();
                owned &= blocked.GridConserved && blocked.OwnedEnqueued==2 && blocked.CopiedEnqueued==0 && blocked.DroppedData==4 && blocked.DroppedGap==3;
                stream.Gate.Set();owned &= SpinWait.SpinUntil(()=>recorder.WrittenFrames==2,3000);
                for(int i=4;i<6;i++)
                {
                    FrameV2 f;ReadOnlyMemory<byte> payload;FrameV2.TryParseFrame(packets[i],200,out f,out payload);
                    payload.Span.CopyTo(buffer);byte[] before=buffer;
                    recorder.ConsumeOwned(f,c,i==4?15UL:20UL,i==4?3UL:0UL,ref buffer,payload.Length);
                    owned &= !ReferenceEquals(before,buffer);Array.Fill(buffer,(byte)0xcd);
                    owned &= SpinWait.SpinUntil(()=>recorder.WrittenFrames==(ulong)(i-1),3000);
                }
                recorder.Finish();var final=recorder.GetSnapshot();
                owned &= final.GridConserved && final.OwnedEnqueued==4 && final.CopiedEnqueued==0 && final.Unavailable==3 && final.WrittenGap==2;
                using(var input=new MemoryStream(stream.ToArray()))
                {
                    var reader=new RawRecordingReaderV2(input,200);int[] expected={0,1,4,5};int n=0;
                    FrameV2 f;ReadOnlyMemory<byte> payload;RawRecordingMissingV2 missing;
                    while(reader.ReadNext(out f,out payload,out missing))
                    {
                        if(n>=expected.Length){owned=false;break;}
                        byte[] packet=packets[expected[n]];
                        owned &= f.Sequence==(ulong)expected[n] && payload.Span.SequenceEqual(new ReadOnlySpan<byte>(packet,72,packet.Length-72));
                        if(n==2)owned &= missing.Start==8 && missing.End==18 && missing.DroppedData==4 && missing.DroppedGap==3 && missing.Unavailable==3;
                        n++;
                    }
                    owned &= n==4 && reader.Ended && reader.Tail.Start==22 && reader.Tail.End==22;
                }
                all &= owned;
            }
        }
        Check("recorder owned buffers survive blocked writer, drops, explicit gap and reuse in both widths",all);
        var request2=new FrameRequestV2(3,1,200,3000000,1);var desc=new FrameSessionDescriptorV2(request2,1,0,0,0);
        using(var store=new RawSegmentStoreV2(4,256)) using(var output=new MemoryStream()) using(var rec=new RawRecorderV2(output,desc,2,256))
        using(var worker=new RawDetachedConsumerV2(store,1,3,1,0,0,rec,RawConsumerModeV2.Sequential))
        {
            var b=Packet(0,0,4);FrameV2 f;ReadOnlyMemory<byte> p;FrameV2.TryParseFrame(b,200,out f,out p);
            bool result=worker.UsesOwnedBufferTransfer && store.TryPublish(f,default(FrameContinuityResult),p.Span)==SegmentPublishResult.Published;
            worker.NotifyPublished();result &= SpinWait.SpinUntil(()=>worker.DeliveredFrames==1 || worker.Failure!=null,3000) && worker.Failure==null;
            result &= worker.Stop(3000);rec.Finish();var snapshot=rec.GetSnapshot();
            Check("detached sequential recorder exchanges actual native-store worker buffer",result && snapshot.OwnedEnqueued==1 && snapshot.CopiedEnqueued==0 && snapshot.GridConserved);
        }
        using(var store=new RawSegmentStoreV2(4,256)) using(var output=new MemoryStream()) using(var rec=new RawRecorderV2(output,desc,2))
        using(var worker=new RawDetachedConsumerV2(store,1,3,1,0,0,rec,RawConsumerModeV2.Sequential))
        {
            var b=Packet(0,0,4);FrameV2 f;ReadOnlyMemory<byte> p;FrameV2.TryParseFrame(b,200,out f,out p);
            bool result=!worker.UsesOwnedBufferTransfer && store.TryPublish(f,default(FrameContinuityResult),p.Span)==SegmentPublishResult.Published;
            worker.NotifyPublished();result &= SpinWait.SpinUntil(()=>worker.DeliveredFrames==1 || worker.Failure!=null,3000) && worker.Failure==null;
            result &= worker.Stop(3000);rec.Finish();var snapshot=rec.GetSnapshot();
            Check("incompatible recorder buffer capacity falls back to copy",result && snapshot.OwnedEnqueued==0 && snapshot.CopiedEnqueued==1 && snapshot.GridConserved);
        }
    }
    private static void RecorderTests()
    {
        var request=new FrameRequestV2(3,1,256,3000000,1);
        var session=new FrameSessionDescriptorV2(request,1,0,0,0);
        var stream=new GatedWriteStream(); var recorder=new RawRecorderV2(stream,session,2);
        FrameV2 f; ReadOnlyMemory<byte> payload; FrameContinuityResult c=default(FrameContinuityResult);
        Action<byte[],ulong,ulong> offer=(packet,start,missing)=> {
            if(!FrameV2.TryParseFrame(packet,256,out f,out payload)) throw new Exception("bad recorder fixture");
            recorder.Consume(f,c,start,missing,payload.Span);
        };
        offer(Packet(0,0,4),0,0); offer(Packet(1,4,4),4,0);
        offer(Packet(2,8,4),8,0); offer(Packet(3,12,3,flags:1),12,0);
        Check("bounded recorder drops only recording and counts data and gaps",recorder.DroppedDataSamples==4 && recorder.DroppedGapSamples==3 && recorder.WrittenFrames==0);
        RawRecorderSnapshotV2 pending=recorder.GetSnapshot();
        Check("recorder snapshot conserves blocked queue, dropped data and dropped gaps",pending.GridConserved && pending.Next==15 && pending.WrittenData==0 && pending.QueueFrames==2 && pending.QueuedData==8 && pending.QueuedGap==0 && pending.DroppedData==4 && pending.DroppedGap==3 && !pending.Failed);
        stream.Gate.Set(); bool drained=SpinWait.SpinUntil(()=>recorder.WrittenFrames==2,3000);
        offer(Packet(4,18,2),15,3); recorder.Finish();
        byte[] archive=stream.ToArray(); int pos=80; bool ok=drained && recorder.Failure==null && recorder.WrittenFrames==3
            && recorder.WrittenDataSamples==10 && recorder.WrittenGapSamples==0 && recorder.UnavailableSamples==3
            && archive.Length>80 && archive[0]=='E' && archive[6]=='3';
        for(int i=0;i<3 && ok;i++)
        {
            if(pos+56>archive.Length || archive[pos]!='R' || archive[pos+2]!='F') {ok=false;break;}
            int len=(int)BinaryPrimitives.ReadUInt32LittleEndian(archive.AsSpan(pos+4,4));
            if(i==2) ok &= BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(pos+8,8))==8
                && BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(pos+16,8))==18
                && BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(pos+24,8))==4
                && BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(pos+32,8))==3
                && BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(pos+40,8))==3;
            pos+=56; if(pos+len>archive.Length) {ok=false;break;}
            ReadOnlyMemory<byte> p; FrameV2 parsed;
            ok &= FrameV2.TryParseFrame(new ReadOnlyMemory<byte>(archive,pos,len),256,out parsed,out p) && parsed.Sequence==(ulong)(i==2?4:i);
            pos+=len;
        }
        ok &= pos+56==archive.Length && archive[pos]=='R' && archive[pos+2]=='E'
            && BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(pos+8,8))==20
            && BinaryPrimitives.ReadUInt64LittleEndian(archive.AsSpan(pos+16,8))==20;
        Check("recording preserves raw frames and exact bounded-loss metadata",ok);
        RawRecorderSnapshotV2 final=recorder.GetSnapshot();
        Check("recorder snapshot conserves completed writes, loss and unavailable input",final.GridConserved && final.Next==20 && final.WrittenData==10 && final.WrittenGap==0 && final.QueueFrames==0 && final.QueuedData==0 && final.DroppedData==4 && final.DroppedGap==3 && final.Unavailable==3 && final.OwnedEnqueued==0 && final.CopiedEnqueued==3 && final.Closing && !final.Failed);
        using(var input=new MemoryStream(archive)) {
            var reader=new RawRecordingReaderV2(input,256); RawRecordingMissingV2 missing; int n=0; bool replay=true;
            while(reader.ReadNext(out f,out payload,out missing)) {
                if(n==2) replay &= missing.Start==8 && missing.End==18 && missing.DroppedData==4 && missing.DroppedGap==3 && missing.Unavailable==3;
                n++;
            }
            Check("recording reader replays raw frames and missing intervals",replay && n==3 && reader.Ended && reader.Tail.Start==20 && reader.Tail.End==20);
        }
        var corrupted=(byte[])archive.Clone(); corrupted[80+24]=1; bool invalid=false, poisoned=false;
        var badReader=new RawRecordingReaderV2(new MemoryStream(corrupted),256); RawRecordingMissingV2 ignored;
        try {badReader.ReadNext(out f,out payload,out ignored);} catch(InvalidDataException) {invalid=true;}
        try {badReader.ReadNext(out f,out payload,out ignored);} catch(InvalidOperationException) {poisoned=true;}
        Check("recording reader rejects corrupted loss accounting and latches fault",invalid && poisoned);
        recorder.Dispose(); stream.Dispose();
        var tail=new GatedWriteStream(); var tailRec=new RawRecorderV2(tail,session,2);
        for(int i=0;i<3;i++) { FrameV2.TryParseFrame(Packet((ulong)i,(ulong)(i*4),4),256,out f,out payload); tailRec.Consume(f,c,(ulong)(i*4),0,payload.Span); }
        tail.Gate.Set(); tailRec.Finish(); byte[] tailBytes=tail.ToArray(); int footer=tailBytes.Length-56;
        Check("recorder footer retains trailing loss without claiming terminal witness",tailRec.DroppedDataSamples==4
            && tailBytes[footer+2]=='E' && BinaryPrimitives.ReadUInt64LittleEndian(tailBytes.AsSpan(footer+8,8))==8
            && BinaryPrimitives.ReadUInt64LittleEndian(tailBytes.AsSpan(footer+16,8))==12
            && BinaryPrimitives.ReadUInt64LittleEndian(tailBytes.AsSpan(footer+24,8))==4);
        using(var input=new MemoryStream(tailBytes)) {
            var reader=new RawRecordingReaderV2(input,256); RawRecordingMissingV2 m;
            while(reader.ReadNext(out f,out payload,out m)) { }
            Check("recording reader reports trailing recorder loss",reader.Ended && reader.Tail.Start==8 && reader.Tail.End==12 && reader.Tail.DroppedData==4);
        }
        bool truncated=false;
        using(var input=new MemoryStream(tailBytes,0,tailBytes.Length-1)) {
            try { var reader=new RawRecordingReaderV2(input,256); RawRecordingMissingV2 m; while(reader.ReadNext(out f,out payload,out m)) { } }
            catch(EndOfStreamException) {truncated=true;}
        }
        Check("recording reader rejects truncated footer",truncated);
        tailRec.Dispose(); tail.Dispose();
        var broken=new FailingWriteStream(); var badRec=new RawRecorderV2(broken,session,2); bool failed=false;
        try {badRec.Finish();} catch(IOException) {failed=true;}
        try {badRec.Dispose();} catch(IOException) { }
        Check("recorder write failure is explicit and never reported as successful",failed && badRec.Failure!=null && badRec.WrittenFrames==0);
        broken.Dispose();
        using(var gapOut=new MemoryStream()) using(var gapRecorder=new RawRecorderV2(gapOut,session,2)) {
            FrameV2.TryParseFrame(Packet(0,0,4),256,out f,out payload);gapRecorder.Consume(f,c,0,0,payload.Span);
            FrameV2.TryParseFrame(Packet(1,4,3,flags:1),256,out f,out payload);gapRecorder.Consume(f,c,4,0,payload.Span);
            gapRecorder.Finish();RawRecorderSnapshotV2 g=gapRecorder.GetSnapshot();
            Check("recorder snapshot distinguishes written explicit gaps",g.GridConserved && g.WrittenData==4 && g.WrittenGap==3 && g.QueuedGap==0 && g.QueueFrames==0);
        }
        var invalidOutput=new GatedWriteStream(); var invalidRec=new RawRecorderV2(invalidOutput,session,2);
        FrameV2.TryParseFrame(Packet(0,0,4,num:2,epoch:1),256,out f,out payload); bool rejected=false;
        try {invalidRec.Consume(f,c,0,0,payload.Span);} catch(InvalidDataException) {rejected=true;}
        invalidOutput.Gate.Set(); failed=false; try {invalidRec.Finish();} catch(IOException) {failed=true;}
        Check("recorder rejects rate transitions and faults rather than finalizing misleading file",rejected && failed && invalidRec.Failure!=null && invalidOutput.Length==80);
        invalidRec.Dispose(); invalidOutput.Dispose();
        var ingest=new SyntheticFrameSourceV2(1,0,0,40,4,3,1,3000000,1);
        var ledger=new FrameContinuityV2(1,3,1,0,0); var blockedOutput=new GatedWriteStream();
        using(var store=new RawSegmentStoreV2(3,32)) using(var recording=new RawRecorderV2(blockedOutput,session,2)) {
            var pipe=new RawFramePipelineV2(new OrderedFrameIngressV2(ingest,ledger),store);
            var recordCursor=new RawConsumerCursorV2(1,3,1,0,0,recording);
            var display=new CounterConsumer(); var displayCursor=new RawConsumerCursorV2(1,3,1,0,0,display);
            bool live=true;
            for(ulong i=0;i<10;i++) live &= pipe.Step()==RawPipelineStepV2.Published
                && recordCursor.TryAdvanceTo(store,i)==SegmentReadResult.Read && displayCursor.TryAdvanceTo(store,i)==SegmentReadResult.Read;
            Check("blocked recording does not stop synthetic ingest and independent consumer",live && ledger.DataSamples==40
                && display.Errors==0 && display.Samples==80 && recording.DroppedDataSamples==32);
            blockedOutput.Gate.Set(); recording.Finish();
            using(var input=new MemoryStream(blockedOutput.ToArray())) {
                var reader=new RawRecordingReaderV2(input,256); RawRecordingMissingV2 m; int frames=0;
                while(reader.ReadNext(out f,out payload,out m)) frames++;
                Check("slow recorder persists explicit trailing data loss",frames==2 && reader.Tail.DroppedData==32 && reader.Tail.End==40);
            }
        }
        blockedOutput.Dispose();
    }
    private static void WindowQueryTests()
    {
        var random=new Random(442); const int per=131, frames=8; short[,] samples=new short[2,per*frames];
        using(var store=new RawSegmentStoreV2(frames,per*4)) {
            var ledger=new FrameContinuityV2(1,3,2,0,0); FrameContinuityResult continuity; FrameV2 frame; ReadOnlyMemory<byte> payload;
            for(int seq=0;seq<frames;seq++) {
                var packet=Packet((ulong)seq,(ulong)(seq*per),per,bytes:2);
                for(int ch=0;ch<2;ch++) for(int i=0;i<per;i++) {
                    short code=(short)random.Next(short.MinValue,short.MaxValue+1); samples[ch,seq*per+i]=code;
                    BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(72+(ch*per+i)*2,2),code);
                }
                FrameV2.TryParseFrame(packet,4096,out frame,out payload); ledger.TryAccept(frame,out continuity);
                if(store.TryPublish(frame,continuity,payload.Span)!=SegmentPublishResult.Published) throw new Exception("window fixture");
            }
            var query=new RawWindowQueryV2(store,per); bool good=true; RawBlockStatsV2 stats;
            for(int t=0;t<2500;t++) {
                int start=random.Next(per*frames),end=random.Next(start+1,per*frames+1),ch=t%2;
                bool ok=query.TryQuery((ulong)(start/per),(ulong)((end-1)/per),(ulong)start,(ulong)end,ch,out stats);
                short min=short.MaxValue,max=short.MinValue; long sum=0; ulong squares=0;
                for(int i=start;i<end;i++) {short v=samples[ch,i]; if(v<min)min=v;if(v>max)max=v;sum+=v;squares+=(ulong)((long)v*v);}
                if(!ok || stats.FirstSample!=(ulong)start || stats.Count!=end-start || stats.Min!=min || stats.Max!=max || stats.Sum!=sum || stats.SumSquares!=squares) {good=false;break;}
            }
            Check("cached cross-segment windows match 2500 raw folds",good);
            var gap=Packet(8,(ulong)(8*per),per,bytes:2,flags:1); FrameV2.TryParseFrame(gap,4096,out frame,out payload); ledger.TryAccept(frame,out continuity); store.TryPublish(frame,continuity,payload.Span);
            Check("cross-segment queries reject evicted and explicit-gap frames",!query.TryQuery(0,1,0,(ulong)(per*2),0,out stats)
                && !query.TryQuery(7,8,(ulong)(7*per),(ulong)(9*per),0,out stats));
            var replacement=Packet(9,(ulong)(9*per),per,bytes:2); FrameV2.TryParseFrame(replacement,4096,out frame,out payload); ledger.TryAccept(frame,out continuity);store.TryPublish(frame,continuity,payload.Span);
            Check("cached window never returns stale segment generation",query.TryQuery(9,9,(ulong)(9*per),(ulong)(9*per+1),0,out stats)
                && stats.Min==BinaryPrimitives.ReadInt16LittleEndian(replacement.AsSpan(72,2)) && stats.Count==1);
        }
    }
    private sealed class DetachedTestConsumer : IRawDetachedConsumerV2
    {
        public readonly ManualResetEvent Entered=new ManualResetEvent(false),Release=new ManualResetEvent(false);
        public long Calls; public ulong LastSequence, LastG, LastMissing;
        public void Consume(FrameV2 frame, FrameContinuityResult continuity, ulong start, ulong count, ReadOnlySpan<byte> payload)
        {
            Interlocked.Increment(ref Calls); LastSequence=frame.Sequence; LastG=frame.FirstSample; LastMissing=count;
            if(frame.Sequence==0) { Entered.Set(); Release.WaitOne(); }
        }
    }
    private sealed class GatedReadStream : MemoryStream
    {
        public readonly ManualResetEvent Entered=new ManualResetEvent(false),Release=new ManualResetEvent(false);
        public GatedReadStream(byte[] bytes) : base(bytes) {}
        public override int Read(Span<byte> output) {Entered.Set();Release.WaitOne();return base.Read(output);}
    }
    private sealed class SequentialRecoveryConsumer : IRawDetachedConsumerV2
    {
        public readonly ManualResetEvent Entered=new ManualResetEvent(false),Release=new ManualResetEvent(false);
        public readonly System.Collections.Generic.List<ulong> Seen=new System.Collections.Generic.List<ulong>();
        public void Consume(FrameV2 frame,FrameContinuityResult c,ulong start,ulong count,ReadOnlySpan<byte> payload)
        {
            lock(Seen) Seen.Add(frame.Sequence);
            if(frame.Sequence==0) {Entered.Set();Release.WaitOne();}
        }
    }
    private static void SequentialRecoveryTests()
    {
        using(var store=new RawSegmentStoreV2(4,32))
        {
            var sink=new SequentialRecoveryConsumer();
            using(var worker=new RawDetachedConsumerV2(store,1,3,1,0,0,sink,RawConsumerModeV2.Sequential))
            {
                FrameV2 f;ReadOnlyMemory<byte> p;FrameContinuityResult c=default(FrameContinuityResult);
                FrameV2.TryParseFrame(Packet(0,0,4),256,out f,out p);store.TryPublish(f,c,p.Span);worker.NotifyPublished();
                bool entered=sink.Entered.WaitOne(3000);RawConsumerProgressSnapshotV2 before;
                bool beforeCommit=worker.Progress.TryRead(out before) && before.Frames==0 && before.Next==0 && before.GridConserved;
                for(ulong seq=1;seq<=10;seq++) {FrameV2.TryParseFrame(Packet(seq,seq*4,4),256,out f,out p);store.TryPublish(f,c,p.Span);}
                sink.Release.Set();worker.NotifyPublished();bool reached=SpinWait.SpinUntil(()=>worker.DeliveredFrames>=5 || worker.Failure!=null,3000);
                bool expected;lock(sink.Seen)expected=sink.Seen.Count==5 && sink.Seen[0]==0 && sink.Seen[1]==7 && sink.Seen[2]==8 && sink.Seen[3]==9 && sink.Seen[4]==10;
                Check("sequential consumer resumes at oldest retained frame, not latest",entered && reached && expected && worker.UnavailableSamples==24 && worker.Failure==null);
                RawConsumerProgressSnapshotV2 after;var ranges=new RawConsumerSkipRangeV2[4];int count;ulong overwritten,total;
                bool journal=worker.Progress.TryRead(out after) && after.GridConserved && after.Frames==5 && after.Data==20 && after.Unavailable==24 && after.Next==44 && after.SkipRanges==1 && after.LastSkip.First==4 && after.LastSkip.End==28 &&
                    worker.Progress.TryCopyRanges(0,ranges,out count,out overwritten,out total) && count==1 && overwritten==0 && total==1 && ranges[0].Ordinal==1 && ranges[0].First==4 && ranges[0].End==28;
                Check("consumer progress commits only after callback and records exact retained skip",beforeCommit && journal);
            }
        }
        using(var store=new RawSegmentStoreV2(4,32))
        {
            FrameV2 f;ReadOnlyMemory<byte> p;var c=default(FrameContinuityResult);ulong seq;
            foreach(ulong n in new ulong[]{2,100,999}){FrameV2.TryParseFrame(Packet(n,n*4,4),256,out f,out p);store.TryPublish(f,c,p.Span);}
            Check("oldest retained scan handles sparse sequences",store.TryFindOldestSequence(1,out seq)==SegmentReadResult.Read && seq==2 &&
                store.TryFindOldestSequence(3,out seq)==SegmentReadResult.Read && seq==100 && store.TryFindOldestSequence(1000,out seq)==SegmentReadResult.NotRetained);
        }
    }
    private sealed class ThrowingDetachedConsumer : IRawDetachedConsumerV2
    {
        public void Consume(FrameV2 f,FrameContinuityResult c,ulong start,ulong count,ReadOnlySpan<byte> payload)
        {throw new InvalidOperationException("injected consumer failure");}
    }
    private static void ConsumerIsolationProgressTests()
    {
        var request=new FrameRequestV2(3,1,104,3000000,1);var descriptor=new FrameSessionDescriptorV2(request,1,0,0,0);
        using(var store=new RawSegmentStoreV2(8,32)) using(var stream=new MemoryStream()) using(var recorder=new RawRecorderV2(stream,descriptor,128))
        {
            var blocked=new DetachedTestConsumer();
            using(var display=new RawDetachedConsumerV2(store,1,3,1,0,0,blocked,RawConsumerModeV2.Latest))
            using(var recording=new RawDetachedConsumerV2(store,1,3,1,0,0,recorder,RawConsumerModeV2.Sequential))
            {
                bool ok=Publish(store,0)==SegmentPublishResult.Published;display.NotifyPublished();recording.NotifyPublished();
                ok=blocked.Entered.WaitOne(3000) && ok;
                for(ulong seq=1;seq<=64 && ok;seq++) {
                    ok=Publish(store,seq)==SegmentPublishResult.Published;display.NotifyPublished();recording.NotifyPublished();
                    ulong target=seq;ok=SpinWait.SpinUntil(()=>{ulong n;return (recording.TryGetLastDeliveredSequence(out n) && n>=target) || recording.Failure!=null;},3000) && recording.Failure==null && ok;
                }
                blocked.Release.Set();display.NotifyPublished();bool caught=SpinWait.SpinUntil(()=>display.DeliveredFrames>=2 || display.Failure!=null,3000);
                bool stopped=display.Stop(3000) && recording.Stop(3000);recorder.Finish();
                RawConsumerProgressSnapshotV2 d,r;RawRecorderSnapshotV2 file=recorder.GetSnapshot();
                ok=ok && caught && stopped && display.Failure==null && recording.Failure==null &&
                    display.Progress.TryRead(out d) && d.GridConserved && d.Data==8 && d.Unavailable==252 && d.LastSkip.First==4 && d.LastSkip.End==256 &&
                    recording.Progress.TryRead(out r) && r.GridConserved && r.Data==260 && r.Unavailable==0 && r.SkipRanges==0 &&
                    file.GridConserved && file.WrittenData==260 && file.DroppedData==0 && file.Unavailable==0 && file.QueueFrames==0;
                Check("blocked latest display skips explicitly while sequential memory recorder keeps up",ok);
            }
        }
        using(var store=new RawSegmentStoreV2(4,32)) using(var worker=new RawDetachedConsumerV2(store,1,3,1,0,0,new ThrowingDetachedConsumer()))
        {
            bool published=Publish(store,0)==SegmentPublishResult.Published;worker.NotifyPublished();
            bool failed=SpinWait.SpinUntil(()=>worker.Failure!=null,3000);RawConsumerProgressSnapshotV2 s;
            Check("failed consumer callback does not commit progress",published && failed && worker.Progress.TryRead(out s) && s.GridConserved && s.Frames==0 && s.Next==0);
        }
    }
    private static void ConsumerProgressTests()
    {
        const ulong origin=9007199254741123UL;
        var progress=new RawConsumerProgressV2(0,origin,4);bool ok=true;ulong next=origin,data=0,gap=0,unavailable=0;
        FrameV2 frame=default(FrameV2);ReadOnlyMemory<byte> payload;
        for(ulong seq=0;seq<10;seq++) {
            ulong miss=seq+1;bool isGap=seq%3==0;
            ok=ok && FrameV2.TryParseFrame(Packet(seq,next+miss,2,flags:(byte)(isGap?1:0)),256,out frame,out payload);
            progress.Publish(frame,next,miss);next+=miss+2;unavailable+=miss;if(isGap)gap+=2;else data+=2;
        }
        RawConsumerProgressSnapshotV2 s;var ranges=new RawConsumerSkipRangeV2[2];int written;ulong overwritten,total;
        ok=ok && progress.TryRead(out s) && s.GridConserved && s.First==origin && s.Next==next && s.Frames==10 && s.Data==data && s.ExplicitGap==gap && s.Unavailable==unavailable && s.SkipRanges==10 && s.LastSkip.Ordinal==10 && s.LastSkip.End==next-2;
        ok=ok && progress.TryCopyRanges(0,ranges,out written,out overwritten,out total) && written==2 && overwritten==6 && total==10 && ranges[0].Ordinal==7 && ranges[1].Ordinal==8;
        ok=ok && progress.TryCopyRanges(8,ranges,out written,out overwritten,out total) && written==2 && overwritten==0 && total==10 && ranges[0].Ordinal==9 && ranges[1].Ordinal==10;
        ok=ok && progress.TryCopyRanges(10,ranges,out written,out overwritten,out total) && written==0 && overwritten==0 && total==10 && !progress.TryCopyRanges(11,ranges,out written,out overwritten,out total);
        FrameV2.TryParseFrame(Packet(10,next,2),256,out frame,out payload);bool rejected=false;
        try {progress.Publish(frame,next-1,0);}catch(InvalidDataException){rejected=true;}
        ok=ok && rejected && progress.TryRead(out s) && s.Next==next && s.GridConserved;
        Check("consumer progress conserves grid and bounded journal reports overwritten ranges",ok);

        var concurrent=new RawConsumerProgressV2(0,origin,16);Exception error=null;const int iterations=20000;
        var thread=new Thread(delegate() {
            try {for(ulong seq=0;seq<iterations;seq++) {FrameV2 f;ReadOnlyMemory<byte> p;ulong start=origin+seq*3;
                if(!FrameV2.TryParseFrame(Packet(seq,start+1,2,flags:(byte)(seq%2==0?1:0)),256,out f,out p))throw new Exception("bad fixture");
                concurrent.Publish(f,start,1);
            }} catch(Exception e){error=e;}
        });thread.Start();bool consistent=true;long reads=0;var copy=new RawConsumerSkipRangeV2[16];
        do {
            if(concurrent.TryRead(out s)) {reads++;if(!s.GridConserved || s.Next!=origin+3*s.Frames || s.SkipRanges!=s.Frames ||
                (s.SkipRanges!=0 && (s.LastSkip.Ordinal!=s.SkipRanges || s.LastSkip.End>s.Next || s.LastSkip.End-s.LastSkip.First!=1)))consistent=false;}
            if(concurrent.TryCopyRanges(0,copy,out written,out overwritten,out total)) {
                ulong first=total>16?total-15:1;if(overwritten!=(total>16?total-16:0))consistent=false;
                for(int i=0;i<written;i++)if(copy[i].Ordinal!=first+(ulong)i || copy[i].First!=origin+(copy[i].Ordinal-1)*3 || copy[i].End!=copy[i].First+1)consistent=false;
            }
        } while(thread.IsAlive);
        bool joined=thread.Join(3000);bool done=concurrent.TryRead(out s) && s.Frames==iterations && s.GridConserved && s.Unavailable==iterations;
        Check("consumer progress and bounded range journal stay coherent under concurrent reads",joined && error==null && consistent && reads>0 && done);
    }
    private static void OldestScanBusyTests()
    {
        using(var store=new RawSegmentStoreV2(4,32))
        {
            var ledger=new FrameContinuityV2(1,3,1,0,0);FrameV2 f;ReadOnlyMemory<byte> p;FrameContinuityResult c;
            for(ulong i=0;i<4;i++){FrameV2.TryParseFrame(Packet(i,i*4,4),256,out f,out p);ledger.TryAccept(f,out c);store.TryPublish(f,c,p.Span);}
            FrameV2.TryParseFrame(Packet(4,16,4),256,out f,out p);byte[] body=p.ToArray();
            using(var blocked=new GatedReadStream(body))
            {
                SegmentPublishResult status=SegmentPublishResult.Disposed;FrameV2 frame=f;
                var thread=new Thread(()=>{FrameContinuityResult cc;status=store.TryReadAndPublish(frame,blocked,ledger,out cc);});thread.Start();
                bool entered=blocked.Entered.WaitOne(3000);ulong seq;
                bool busy=store.TryFindOldestSequence(1,out seq)==SegmentReadResult.Busy;
                blocked.Release.Set();bool joined=thread.Join(3000);
                bool found=store.TryFindOldestSequence(1,out seq)==SegmentReadResult.Read && seq==1;
                Check("oldest scan refuses to guess while a slot is being published",entered && busy && joined && status==SegmentPublishResult.Published && found);
            }
        }
    }
    private static void DetachedConsumerTests()
    {
        using(var store=new RawSegmentStoreV2(4,32)) {
            var consumer=new DetachedTestConsumer();
            using(var worker=new RawDetachedConsumerV2(store,1,3,1,0,0,consumer)) {
                Publish(store,0); worker.NotifyPublished(); bool entered=consumer.Entered.WaitOne(3000),published=true;
                for(ulong i=1;i<=1000;i++) { if(Publish(store,i)!=SegmentPublishResult.Published) { published=false; break; } worker.NotifyPublished(); }
                bool timedOut=!worker.Stop(10); consumer.Release.Set(); bool stopped=worker.Stop(3000);
                Check("slow detached consumer does not pin or block ingest",entered && published && store.PublishedSegments==1001 && store.PinnedRefusals==0 && timedOut && stopped && worker.Failure==null);
            }
        }
        using(var store=new RawSegmentStoreV2(4,32)) {
            var consumer=new DetachedTestConsumer(); using(var worker=new RawDetachedConsumerV2(store,1,3,1,0,0,consumer)) {
                Publish(store,0); worker.NotifyPublished(); bool entered=consumer.Entered.WaitOne(3000);
                for(ulong i=1;i<=50;i++) {Publish(store,i);worker.NotifyPublished();}
                consumer.Release.Set(); bool latest=SpinWait.SpinUntil(()=>worker.DeliveredFrames>=2,3000);
                Check("detached consumer catches up all channels on one grid with visible unavailable range",entered && latest && consumer.LastSequence==50
                    && consumer.LastG==200 && consumer.LastMissing==196 && worker.UnavailableSamples==196);
            }
        }
    }
    private sealed class CountingDetachedConsumer : IRawDetachedConsumerV2
    {
        public long Errors,Frames; public ulong LastG;
        public void Consume(FrameV2 f,FrameContinuityResult continuity,ulong start,ulong missing,ReadOnlySpan<byte> p)
        {
            int offset=0;
            for(int ch=0;ch<32;ch++) if((f.ChannelMask&(1u<<ch))!=0) for(uint i=0;i<f.Count;i++) {
                short value=f.BytesPerSample==1 ? unchecked((sbyte)p[offset++]) : BinaryPrimitives.ReadInt16LittleEndian(p.Slice(offset,2));
                if(f.BytesPerSample==2) offset+=2;
                if(value!=SyntheticFrameSourceV2.ExpectedCode(f.FirstSample+i,ch,f.BytesPerSample)) Interlocked.Increment(ref Errors);
            }
            LastG=f.FirstSample; Interlocked.Increment(ref Frames);
        }
    }
    private static void SessionRunnerTests()
    {
        const uint mask=5; const int per=64, total=4096;
        var source=new SyntheticFrameSourceV2(19,0,0,total,per,mask,1,3000000,1);
        var ledger=new FrameContinuityV2(19,mask,1,0,0);
        using(var store=new RawSegmentStoreV2(8,per*2)) {
            var pipeline=new RawFramePipelineV2(new OrderedFrameIngressV2(source,ledger),store);
            var sink=new CountingDetachedConsumer();
            using(var worker=new RawDetachedConsumerV2(store,19,mask,1,0,0,sink))
            using(var run=new RawSessionRunnerV2(pipeline.Step)) {
                run.AddConsumer(worker); run.Start(); bool ended=SpinWait.SpinUntil(()=>run.State!=RawSessionStateV2.Running,3000);
                ulong last=0; bool caught=SpinWait.SpinUntil(()=>worker.TryGetLastDeliveredSequence(out last) && last==63,3000);
                Check("independent synthetic ingest session reaches live consumer",ended && caught && run.State==RawSessionStateV2.SourceEnded
                    && ledger.DataSamples==total && sink.Errors==0 && sink.LastG==total-per && !ledger.Finished && worker.Failure==null);
            }
        }
        using(var blocked=new ManualResetEvent(false)) using(var entered=new ManualResetEvent(false)) {
            using(var run=new RawSessionRunnerV2(delegate {entered.Set(); blocked.WaitOne(); return RawPipelineStepV2.SourceEnded;},delegate {blocked.Set();})) {
                run.Start(); bool started=entered.WaitOne(3000),stopped=run.Stop(3000);
                Check("session interrupt unblocks producer and reports stop not verified EOF",started && stopped && run.State==RawSessionStateV2.Stopped && run.Failure==null);
            }
        }
        using(var run=new RawSessionRunnerV2(delegate {throw new InvalidDataException("simulated source error");})) {
            run.Start(); bool done=SpinWait.SpinUntil(()=>run.State==RawSessionStateV2.Faulted,3000);
            Check("ingest failure is visible rather than treated as clean EOF",done && run.Failure is InvalidDataException);
        }
    }
    private static void DisplayFrameTests()
    {
        var random=new Random(9876); const int n=5,per=77; short[,] samples=new short[2,n*per]; bool[] present=new bool[n*per];
        using(var store=new RawSegmentStoreV2(n,per*2)) {
            var ledger=new FrameContinuityV2(1,3,1,0,0); FrameV2 frame; ReadOnlyMemory<byte> payload; FrameContinuityResult c;
            for(int seq=0;seq<n;seq++) {
                bool gap=seq==2; byte[] packet=Packet((ulong)seq,(ulong)(seq*per),per,flags:gap?(byte)1:(byte)0);
                if(!gap) for(int ch=0;ch<2;ch++) for(int i=0;i<per;i++) { short v=(short)random.Next(-128,128); samples[ch,seq*per+i]=v;present[seq*per+i]=true;packet[72+ch*per+i]=unchecked((byte)v); }
                FrameV2.TryParseFrame(packet,1024,out frame,out payload); ledger.TryAccept(frame,out c); store.TryPublish(frame,c,payload.Span);
            }
            var display=new RawDisplayFrameV2(store,3,1,per,200); bool good=true;
            for(int trial=0;trial<500;trial++) {
                int first=random.Next(n*per),end=random.Next(first+1,n*per+1),pixels=random.Next(1,Math.Min(150,end-first)+1);
                if(!display.Build((ulong)(first/per),(ulong)((end-1)/per),(ulong)first,(ulong)end,pixels,1,3000000,1,0)) {good=false;break;}
                for(int ch=0;ch<2 && good;ch++) for(int i=0;i<pixels;i++) {
                    var b=display.Buckets[ch][i]; short min=short.MaxValue,max=short.MinValue; long sum=0; ulong sq=0; int count=0;
                    for(ulong j=b.First;j<b.End;j++) if(present[(int)j]) {short v=samples[ch,(int)j];if(v<min)min=v;if(v>max)max=v;sum+=v;sq+=(ulong)((long)v*v);count++;}
                    if(b.Count!=count || b.HasGap!=(count<(int)(b.End-b.First)) || b.HasData!=(count>0) || b.Sum!=sum || b.SumSquares!=sq || (count>0 && (b.Min!=min || b.Max!=max))) {good=false;break;}
                }
                if(!good)break;
            }
            Check("raw display pixel buckets across segments and gaps match 500 reference windows",good);
            var newer=Packet(5,(ulong)(n*per),per); FrameV2.TryParseFrame(newer,1024,out frame,out payload);ledger.TryAccept(frame,out c);store.TryPublish(frame,c,payload.Span);
            Check("raw display marks evicted frame as a gap",display.Build(0,1,0,(ulong)(per*2),2,1,3000000,1,0)
                && display.Buckets[0][0].HasGap && !display.Buckets[0][0].HasData && display.Buckets[0][1].Count==per);
        }
    }
    private sealed class FakeDatagrams : IDatagramReceiverV2
    {
        private readonly byte[][] _packets; private int _pos;
        public FakeDatagrams(params byte[][] packets){_packets=packets;}
        public DatagramReadStatusV2 Receive(byte[] buffer,out int length)
        {
            length=0;if(_pos==_packets.Length)return DatagramReadStatusV2.Ended;
            var p=_packets[_pos++];if(p==null)return DatagramReadStatusV2.Truncated;
            if(p.Length>buffer.Length)return DatagramReadStatusV2.Truncated;
            Array.Copy(p,buffer,p.Length);length=p.Length;return DatagramReadStatusV2.Received;
        }
    }
    private static void DatagramSourceTests()
    {
        var fake=new FakeDatagrams(Packet(1,4,4),Packet(0,0,4),Packet(0,0,4),new byte[]{1,2},null,Packet(2,8,4),Packet(4,20,4));
        ulong repair=99;var source=new DatagramFrameSourceV2(fake,256,4,1000,1,3,1,0,seq=>repair=seq);
        var ledger=new FrameContinuityV2(1,3,1,0,0);FrameV2 f;ReadOnlyMemory<byte> payload;FrameContinuityResult continuity;
        var ingress=new OrderedFrameIngressV2(source,ledger); bool ok=true;int count=0;
        while(ingress.ReadNext(out f,out payload,out continuity)) { if(f.Sequence!=(ulong)(count==3?4:count))ok=false;count++; }
        Check("bounded datagram reorder, duplicate, malformed and loss accounting",ok && count==4 && ledger.DataSamples==16
            && ledger.ImplicitGapSamples==8 && ledger.MissingFrameSequences==1 && !ledger.Finished
            && source.DuplicateOrLateDatagrams==1 && source.InvalidDatagrams==1 && source.TruncatedDatagrams==1 && repair==3 && source.RepairRequests==2);
        fake=new FakeDatagrams(Packet(2,8,4),Packet(1,4,4));source=new DatagramFrameSourceV2(fake,256,1,1000,1,3,1,0);
        Check("full datagram window advances explicitly and counts later repair as late",source.ReadNext(out f,out payload) && f.Sequence==2
            && !source.ReadNext(out f,out payload) && source.DuplicateOrLateDatagrams==1);
    }
    private static void UdpLoopbackTests()
    {
        using(var sender=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp))
        using(var stranger=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp)) {
            sender.Bind(new IPEndPoint(IPAddress.Loopback,0)); stranger.Bind(new IPEndPoint(IPAddress.Loopback,0));
            using(var receiver=new UdpDatagramReceiverV2(new IPEndPoint(IPAddress.Loopback,0),(IPEndPoint)sender.LocalEndPoint,100,1048576)) {
                var dest=receiver.LocalEndpoint;
                stranger.SendTo(Packet(0,0,4),dest);sender.SendTo(Packet(1,4,4),dest);sender.SendTo(Packet(0,0,4),dest);
                var source=new DatagramFrameSourceV2(receiver,256,8,1000,1,3,1,0);FrameV2 f;ReadOnlyMemory<byte> p;
                bool ok=source.ReadNext(out f,out p) && f.Sequence==0 && source.ReadNext(out f,out p) && f.Sequence==1;
                Check("UDP loopback filters foreign peer and reorders ENF2",ok && receiver.ForeignDatagrams==1);
            }
        }
    }
    private static void RawRenderTimingTests()
    {
        var timer=new RawRenderTimingV2(1000);timer.PlotCompleted(5);
        timer.Handoff(10);timer.Handoff(20);timer.PlotCompleted(50);timer.PlotCompleted(55);
        timer.Handoff(60);timer.Cancel();timer.Cancel();timer.Handoff(80);
        var a=timer.Snapshot();
        Check("render timing accounts accepted handoffs, coalescing, cancellation and pending",a.Conserved && a.Accepted==4 && a.Callbacks==1 &&
            a.Superseded==1 && a.Cancelled==1 && a.Pending && a.ClockErrors==0 && a.MeanMs==30 && a.MaxMs==30);
        timer.PlotCompleted(100);timer.Handoff(200);timer.PlotCompleted(199);
        var b=timer.Snapshot();
        Check("render timing averages valid callback delays and rejects backwards clock",b.Conserved && b.Callbacks==3 && b.ClockErrors==1 && b.MeanMs==25 && b.MaxMs==30 && !b.Pending);
        timer.Reset();var c=timer.Snapshot();
        bool invalid=false;try{new RawRenderTimingV2(0);}catch(ArgumentOutOfRangeException){invalid=true;}
        Check("render timing reset clears cumulative counts and no samples are not measured",invalid && c.Conserved && c.Accepted==0 && c.Callbacks==0 && c.MeanMs==0 && c.MaxMs==0 && !c.Pending);
        var random=new Random(144);bool conserved=true;long now=0;
        for(int i=0;i<10000;i++)
        {
            now+=random.Next(1,5);
            switch(random.Next(3)){case 0:timer.Handoff(now);break;case 1:timer.PlotCompleted(now);break;default:timer.Cancel();break;}
            conserved &= timer.Snapshot().Conserved;
        }
        Check("render timing conservation under randomized UI event ordering",conserved);
    }
    private static void CapacityTests()
    {
        var result=RawCapacityBenchmarkV2.Run(65536,20);string line=result.Describe(1000000000);
        Check("bounded capacity benchmark measures real store/reducer and refuses overall certification",result.IngestBytes>0 && result.ReducerBytes>0
            && result.IngestAndStoreGbps>0 && result.ReducerGbps>0 && line.Contains("display=unknown") && line.Contains("recorder=unknown") && line.Contains("overall=unverified"));
        bool invalid=false;try {RawCapacityBenchmarkV2.Run(0,20);} catch(ArgumentOutOfRangeException) {invalid=true;}
        Check("capacity benchmark rejects invalid resource bounds",invalid);
        var sixteen=RawCapacityBenchmarkV2.Run(65536,20,2);
        Check("capacity benchmark exercises selected 16-bit reducer",sixteen.IngestBytes>0 && sixteen.ReducerBytes>0 && sixteen.ReducerGbps>0);
        bool pyramid=true;
        foreach(int channels in new[]{1,3,32}) for(byte width=1;width<=2;width++)
        {
            var measure=RawPyramidCapacityBenchmarkV2.Run(4096,20,width,channels,3);
            string report=measure.Describe(1000000000);
            pyramid=pyramid && measure.Channels==channels && measure.Workers==Math.Min(3,channels) && measure.Frames>0 && measure.Bytes>0 &&
                measure.GigabytesPerSecond>0 && measure.ElapsedSeconds>=0.019 && measure.SamplesPerChannel>=64 && measure.SamplesPerChannel%64==0 &&
                measure.Bytes==measure.Frames*measure.SamplesPerChannel*channels*width && Math.Abs(measure.GigabytesPerSecond-measure.Bytes/measure.ElapsedSeconds/1000000000.0)<1e-12 &&
                report.Contains("PYRAMID_MICRO") && report.Contains("other_threads=unmeasured") && report.Contains("end_to_end=unverified");
        }
        bool badPyramid=false;try {RawPyramidCapacityBenchmarkV2.Run(64,20,2,3,3);}catch(ArgumentException){badPyramid=true;}
        Check("hot parallel pyramid benchmark validates both widths and refuses end-to-end certification",pyramid && badPyramid);
    }
    private sealed class FailingDetachedConsumer : IRawDetachedConsumerV2
    {
        public void Consume(FrameV2 frame,FrameContinuityResult continuity,ulong start,ulong missing,ReadOnlySpan<byte> payload)
        {throw new InvalidOperationException("consumer failed");}
    }
    private static void AcquisitionSessionTests()
    {
        const int per=64,total=1024;var request=new FrameRequestV2(3,1,200,3000000,1);
        var descriptor=new FrameSessionDescriptorV2(request,1,0,0,0);
        var source=new SyntheticFrameSourceV2(1,0,0,total,per,3,1,3000000,1);
        using(var archive=new MemoryStream()) using(var session=RawAcquisitionSessionV2.FromSource(source,descriptor,32,128))
        {
            var display=new CountingDetachedConsumer();var worker=session.AddConsumer(display);
            var recorder=session.AddRecorder(archive,32); session.Start();
            bool ended=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,3000);
            bool drained=session.StopAndDrain(3000); if(drained)session.FinishRecorders();
            bool ok=ended && drained && session.State==RawSessionStateV2.SourceEnded && session.Ledger.DataSamples==total && !session.Ledger.Finished
                && worker.Failure==null && display.Errors==0 && recorder.Failure==null && recorder.DroppedDataSamples==0
                && recorder.GetSnapshot().OwnedEnqueued>0 && recorder.GetSnapshot().CopiedEnqueued==0;
            int frames=0; using(var input=new MemoryStream(archive.ToArray())) {
                var reader=new RawRecordingReaderV2(input,200);FrameV2 f;ReadOnlyMemory<byte> p;RawRecordingMissingV2 missing;
                while(reader.ReadNext(out f,out p,out missing)) {frames++;ok &= missing.End==missing.Start;}
                ok &= reader.Ended && reader.Tail.Start==total && reader.Tail.End==total;
            }
            Check("host acquisition session synthetic to independent display and explicit recorder",ok && frames==16);
        }
        var failedSource=new SyntheticFrameSourceV2(1,0,0,64,64,3,1,3000000,1);
        using(var archive=new MemoryStream()) {
            var session=RawAcquisitionSessionV2.FromSource(failedSource,descriptor,4,128);
            var bad=session.AddConsumer(new FailingDetachedConsumer());session.AddRecorder(archive,4);session.Start();
            bool failed=SpinWait.SpinUntil(()=>bad.Failure!=null,3000);bool drain=session.StopAndDrain(3000),aborted=session.Abort(3000),disposeFailed=false;
            try {session.Dispose();} catch(IOException) {disposeFailed=true;}
            bool incomplete=false;try {var reader=new RawRecordingReaderV2(new MemoryStream(archive.ToArray()),200); FrameV2 f;ReadOnlyMemory<byte> p;RawRecordingMissingV2 m;while(reader.ReadNext(out f,out p,out m)){} }
                catch(EndOfStreamException) {incomplete=true;}
            Check("consumer failure aborts recorder without a false complete footer",failed && !drain && aborted && disposeFailed && incomplete);
        }
    }
    private static void PersistentReductionTests()
    {
        const int n=6,per=77;var rng=new Random(1907);short[,] input=new short[2,n*per];bool[] present=new bool[n*per];
        var descriptor=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,226,3000000,1),1,0,0,0);
        var reduced=new RawReducedStoreV2(descriptor,n,154,per,2);var result=new RawReducedDisplayV2(3,160);
        var ledger=descriptor.CreateLedger();FrameV2 f;ReadOnlyMemory<byte> p;FrameContinuityResult c;
        for(int seq=0;seq<n;seq++) {
            bool gap=seq==2;byte[] packet=Packet((ulong)seq,(ulong)(seq*per),per,flags:gap?(byte)1:(byte)0);
            if(!gap) for(int ch=0;ch<2;ch++)for(int i=0;i<per;i++){short v=(short)rng.Next(-128,128);input[ch,seq*per+i]=v;present[seq*per+i]=true;packet[72+ch*per+i]=unchecked((byte)v);}
            FrameV2.TryParseFrame(packet,226,out f,out p);ledger.TryAccept(f,out c);reduced.Consume(f,c,f.FirstSample,0,p.Span);
        }
        bool good=true;for(int trial=0;trial<1000;trial++) {
            int first=rng.Next(n*per),end=rng.Next(first+1,n*per+1),pixels=rng.Next(1,Math.Min(160,end-first)+1);
            if(!reduced.TryBuild(result,(ulong)(first/per),(ulong)((end-1)/per),(ulong)first,(ulong)end,pixels)){good=false;break;}
            for(int ch=0;ch<2 && good;ch++)for(int i=0;i<pixels;i++) {
                var b=result.Buckets[ch][i];short min=short.MaxValue,max=short.MinValue;long sum=0;ulong sq=0;int count=0;
                for(ulong j=b.First;j<b.End;j++)if(present[(int)j]){short v=input[ch,(int)j];if(v<min)min=v;if(v>max)max=v;sum+=v;sq+=(ulong)((long)v*v);count++;}
                if(b.Count!=count || b.HasGap!=(count<(int)(b.End-b.First)) || b.Sum!=sum || b.SumSquares!=sq || (count>0 && (b.Min!=min || b.Max!=max))){good=false;break;}
            }
            if(!good)break;
        }
        Check("persistent per-frame pyramids match 1000 exact multi-frame windows",good && reduced.ReducedFrames==n);
        ulong firstSeq,windowFirst,windowEnd;FrameV2 latest;
        bool window=reduced.TryGetLatestWindow(100,out latest,out firstSeq,out windowFirst,out windowEnd);
        Check("latest reduced window is bounded and spans retained frames",window && latest.Sequence==5 && firstSeq==0 && windowFirst==n*per-100 && windowEnd==n*per
            && reduced.TryBuild(result,firstSeq,latest.Sequence,windowFirst,windowEnd,10) && result.Count==10);
        bool built=reduced.TryBuild(result,0,5,0,(ulong)(n*per),60);RawDisplayMeasurementV2 measurement;
        bool measured=RawDisplayMeasurementsV2.TrySummarize(result,0,out measurement);long referenceSum=0;ulong referenceSq=0;int referenceCount=0;short referenceMin=short.MaxValue,referenceMax=short.MinValue;
        for(int j=0;j<n*per;j++)if(present[j]){short v=input[0,j];referenceCount++;referenceSum+=v;referenceSq+=(ulong)((long)v*v);if(v<referenceMin)referenceMin=v;if(v>referenceMax)referenceMax=v;}
        Check("visible raw measurements retain missing coverage and exact moments",built && measured && measurement.Count==(ulong)referenceCount && measurement.Missing==per && measurement.Min==referenceMin && measurement.Max==referenceMax
            && Math.Abs(measurement.Mean-(double)referenceSum/referenceCount)<1e-9 && Math.Abs(measurement.Rms-Math.Sqrt((double)referenceSq/referenceCount))<1e-9);
        byte[] newer=Packet(6,(ulong)(n*per),per);FrameV2.TryParseFrame(newer,226,out f,out p);ledger.TryAccept(f,out c);reduced.Consume(f,c,f.FirstSample,0,p.Span);
        Check("reduced pyramid eviction is visible as gap",reduced.EvictedFrames==1 && reduced.TryBuild(result,0,1,0,per*2,2) && result.Buckets[0][0].HasGap && !result.Buckets[0][0].HasData && result.Buckets[0][1].Count==per);
        Check("reduced pyramid refuses wrong channels and clears failed result",!reduced.TryBuild(new RawReducedDisplayV2(1,10),0,0,0,1,1) && !reduced.TryBuild(result,0,6,0,7,1) && result.Count==0);
        var skipped=Packet(8,8UL*per,per);FrameV2.TryParseFrame(skipped,226,out f,out p);ledger.TryAccept(f,out c);
        reduced.Consume(f,c,7UL*per,per,p.Span);
        Check("reducer skip is visible and does not use stale ring contents",reduced.UnavailableGridSamples==per && reduced.TryBuild(result,6,8,6UL*per,9UL*per,3)
            && result.Buckets[0][0].Count==per && !result.Buckets[0][1].HasData && result.Buckets[0][1].HasGap && result.Buckets[0][2].Count==per);
        var longGap=Packet(9,9UL*per,per*2,flags:1);FrameV2.TryParseFrame(longGap,226,out f,out p);ledger.TryAccept(f,out c);reduced.Consume(f,c,9UL*per,0,p.Span);
        Check("gap record may exceed data frame sample capacity",reduced.TryBuild(result,9,9,9UL*per,11UL*per,2) && result.Buckets[0][0].HasGap && result.Buckets[1][1].HasGap);
        reduced.Dispose();reduced.Dispose();bool closed=false;try {reduced.TryGetLatest(out latest);}catch(ObjectDisposedException){closed=true;}
        Check("persistent channel workers stop idempotently",closed);
    }
    private static void ParallelReductionTests()
    {
        const int per=257,channels=5,frames=80;const uint mask=0x80010007u;
        bool good=true;
        for(byte width=1;width<=2;width++)
        {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(mask,width,(uint)(72+per*channels*width),50000,1),1,0,0,0);
            using(var parallel=new RawReducedStoreV2(desc,4,per*channels*width,per,2))
            using(var serial=new RawReducedStoreV2(desc,4,per*channels*width,per,1))
            {
                var ledger=desc.CreateLedger();var a=new RawReducedDisplayV2(mask,64);var b=new RawReducedDisplayV2(mask,64);
                byte[] exchange=new byte[per*channels*width];
                for(int seq=0;seq<frames && good;seq++)
                {
                    bool gap=seq%17==4;var bytes=Packet((ulong)seq,(ulong)(seq*per),per,mask,width,gap?(byte)1:(byte)0,num:50000);
                    if(!gap)for(int ch=0;ch<channels;ch++)for(int i=0;i<per;i++)
                    {
                        short value=(short)((seq*91+ch*373+i*31)%65536-32768);
                        if(width==1)bytes[72+ch*per+i]=unchecked((byte)value);
                        else BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(72+(ch*per+i)*2,2),value);
                    }
                    FrameV2 f;ReadOnlyMemory<byte> p;FrameContinuityResult c;
                    if(!FrameV2.TryParseFrame(bytes,bytes.Length,out f,out p) || !ledger.TryAccept(f,out c)){good=false;break;}
                    p.Span.CopyTo(exchange);byte[] previous=exchange;
                    parallel.ConsumeOwned(f,c,f.FirstSample,0,ref exchange,p.Length);
                    good=good && !ReferenceEquals(previous,exchange) && exchange.Length==per*channels*width;
                    Array.Fill(exchange,(byte)0xA5);
                    serial.Consume(f,c,f.FirstSample,0,p.Span);
                    ulong first=seq>=3?(ulong)(seq-3):0,grid=first*per,end=(ulong)(seq+1)*per;
                    if(!parallel.TryBuild(a,first,(ulong)seq,grid,end,64) || !serial.TryBuild(b,first,(ulong)seq,grid,end,64)){good=false;break;}
                    for(int ch=0;ch<channels && good;ch++)for(int i=0;i<a.Count;i++)
                    {
                        var x=a.Buckets[ch][i];var y=b.Buckets[ch][i];
                        if(x.First!=y.First || x.End!=y.End || x.Count!=y.Count || x.Min!=y.Min || x.Max!=y.Max || x.Sum!=y.Sum || x.SumSquares!=y.SumSquares){good=false;break;}
                    }
                }
                good=good && parallel.ReducedFrames==frames && parallel.EvictedFrames==frames-4;
            }
        }
        Check("owned-buffer parallel reducers match copied serial across sparse masks, gaps, widths and slot reuse",good);
    }
    private static void ConcurrentReducedStoreTests()
    {ConcurrentReducedStoreCase(false);ConcurrentReducedStoreCase(true);}
    private static void ConcurrentReducedStoreCase(bool transfer)
    {
        const int per=64,n=4000,slots=8;
        var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,72+per*2,3000000,1),1,0,0,0);
        using(var reduced=new RawReducedStoreV2(desc,slots,per*2,per,2))
        {
            var done=new ManualResetEvent(false);Exception error=null;int checks=0;
            var writer=new Thread(()=>{try {
                var source=new SyntheticFrameSourceV2(1,0,0,(ulong)(n*per),per,3,1,3000000,1);var ledger=desc.CreateLedger();
                FrameV2 f;ReadOnlyMemory<byte> payload;FrameContinuityResult c;
                byte[] owned=new byte[per*2];
                while(source.ReadNext(out f,out payload)) {if(!ledger.TryAccept(f,out c))throw new Exception("ledger");
                    if(transfer) {payload.Span.CopyTo(owned);byte[] old=owned;reduced.ConsumeOwned(f,c,f.FirstSample,0,ref owned,payload.Length);if(ReferenceEquals(old,owned))throw new Exception("buffer not transferred");Array.Fill(owned,(byte)0x5A);}
                    else reduced.Consume(f,c,f.FirstSample,0,payload.Span);Thread.Yield();}
            } catch(Exception ex){Interlocked.CompareExchange(ref error,ex,null);}finally{done.Set();}});
            ThreadStart action=delegate {try {
                var output=new RawReducedDisplayV2(3,32);int tail=0;
                while(!done.WaitOne(0) || tail++<100)
                {
                    FrameV2 f;ulong seq,first,end;
                    if(!reduced.TryGetLatestWindow(per*slots,out f,out seq,out first,out end)) {Thread.Yield();continue;}
                    if(!reduced.TryBuild(output,seq,f.Sequence,first,end,32))continue;
                    for(int ch=0;ch<2;ch++)for(int p=0;p<output.Count;p++)
                    {
                        var b=output.Buckets[ch][p];if((ulong)b.Count!=b.End-b.First)continue;
                        short min=short.MaxValue,max=short.MinValue;long sum=0;ulong squares=0;
                        for(ulong g=b.First;g<b.End;g++){short x=SyntheticFrameSourceV2.ExpectedCode(g,ch,1);if(x<min)min=x;if(x>max)max=x;sum+=x;squares+=(ulong)((long)x*x);}
                        if(b.Min!=min || b.Max!=max || b.Sum!=sum || b.SumSquares!=squares)throw new Exception("mixed reduced slot generations");
                    }
                    Interlocked.Increment(ref checks);
                }
            }catch(Exception ex){Interlocked.CompareExchange(ref error,ex,null);}};
            var a=new Thread(action);var bThread=new Thread(action);writer.Start();a.Start();bThread.Start();
            bool joined=writer.Join(15000) && a.Join(15000) && bThread.Join(15000);
            Check("concurrent readers and "+(transfer?"transferred-buffer":"copied")+" reducer never mix reduced slot generations",joined && error==null && checks>=100 && reduced.ReducedFrames==n);
            done.Dispose();
        }
    }
    private sealed class InvalidBufferConsumer : IRawDetachedBufferConsumerV2
    {
        public bool AcceptsBufferCapacity(int capacity) {return true;}
        public void ConsumeOwned(FrameV2 f,FrameContinuityResult c,ulong start,ulong missing,ref byte[] buffer,int length) { }
        public void Consume(FrameV2 f,FrameContinuityResult c,ulong start,ulong missing,ReadOnlySpan<byte> payload) {throw new Exception("wrong path");}
    }
    private static void BufferTransferTests()
    {
        var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,200,3000000,1),1,0,0,0);
        using(var reduced=new RawReducedStoreV2(desc,4,256,64,2)) using(var store=new RawSegmentStoreV2(4,128))
        using(var worker=new RawDetachedConsumerV2(store,1,3,1,0,0,reduced,RawConsumerModeV2.Sequential))
        {
            bool copyFallback=!worker.UsesOwnedBufferTransfer && Publish(store,0)==SegmentPublishResult.Published;worker.NotifyPublished();
            bool done=SpinWait.SpinUntil(()=>worker.DeliveredFrames==1 || worker.Failure!=null,3000);worker.Stop(3000);
            var display=new RawReducedDisplayV2(3,4);
            Check("incompatible detached buffer capacities fall back to copied reduction",copyFallback && done && worker.Failure==null && reduced.TryBuild(display,0,0,0,4,4) && display.Count==4);
        }
        using(var reduced=new RawReducedStoreV2(desc,4,128,64,1))
        {
            byte[] wrong=new byte[127];bool rejected=false;FrameV2 f;ReadOnlyMemory<byte> p;
            FrameV2.TryParseFrame(Packet(0,0,4),200,out f,out p);
            try {reduced.ConsumeOwned(f,default(FrameContinuityResult),0,0,ref wrong,8);}catch(ArgumentException){rejected=true;}
            Check("owned reducer rejects wrong-size buffer before publication",rejected && reduced.ReducedFrames==0 && wrong.Length==127);
        }
        using(var store=new RawSegmentStoreV2(4,128)) using(var worker=new RawDetachedConsumerV2(store,1,3,1,0,0,new InvalidBufferConsumer()))
        {
            bool transfer=worker.UsesOwnedBufferTransfer && Publish(store,0)==SegmentPublishResult.Published;worker.NotifyPublished();
            bool failed=SpinWait.SpinUntil(()=>worker.Failure!=null,3000);RawConsumerProgressSnapshotV2 p;
            Check("invalid buffer ownership handoff faults without committing progress",transfer && failed && worker.Failure is InvalidOperationException && worker.Progress.TryRead(out p) && p.Frames==0);
        }
    }
    private static void OwnedBufferAllocationTests()
    {
        const int warm=200,measured=1000,per=64;
        var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,72+per*2,3000000,1),1,0,0,0);
        var frames=new FrameV2[warm+measured];ReadOnlyMemory<byte> ignored;
        for(int i=0;i<frames.Length;i++)FrameV2.TryParseFrame(Packet((ulong)i,(ulong)(i*per),per),72+per*2,out frames[i],out ignored);
        var data=new byte[per*2];for(int i=0;i<data.Length;i++)data[i]=(byte)i;
        using(var reducer=new RawReducedStoreV2(desc,4,data.Length,per,1))
        {
            byte[] owned=new byte[data.Length];FrameContinuityResult c=default(FrameContinuityResult);
            for(int i=0;i<warm;i++){data.AsSpan().CopyTo(owned);reducer.ConsumeOwned(frames[i],c,frames[i].FirstSample,0,ref owned,data.Length);}
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=warm;i<frames.Length;i++){data.AsSpan().CopyTo(owned);reducer.ConsumeOwned(frames[i],c,frames[i].FirstSample,0,ref owned,data.Length);}
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Check("warmed owned-buffer single-worker reduction allocates zero on the calling thread",allocated==0 && reducer.ReducedFrames==frames.Length);
        }
    }
    private static void ThreeChannelCounterPipelineTests()
    {
        const int per=129,frames=200,channels=3;bool ok=true;
        for(byte width=1;width<=2;width++)
        {
            int capacity=per*channels*width;
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(7,width,(uint)(72+capacity),3000000,1),1,0,0,0);
            var source=new SyntheticFrameSourceV2(1,0,0,(ulong)(frames*per),per,7,width,3000000,1);
            var ledger=desc.CreateLedger();
            using(var store=new RawSegmentStoreV2(8,capacity)) using(var reduced=new RawReducedStoreV2(desc,8,capacity,per,3))
            using(var worker=new RawDetachedConsumerV2(store,1,7,width,0,0,reduced,RawConsumerModeV2.Sequential))
            {
                var pipe=new RawFramePipelineV2(new OrderedFrameIngressV2(source,ledger),store);
                var output=new RawReducedDisplayV2(7,37);
                for(ulong seq=0;seq<frames && ok;seq++)
                {
                    if(pipe.Step()!=RawPipelineStepV2.Published) {ok=false;break;}
                    worker.NotifyPublished();ulong target=seq;
                    if(!SpinWait.SpinUntil(()=>{ulong n;return (worker.TryGetLastDeliveredSequence(out n) && n>=target) || worker.Failure!=null;},3000) || worker.Failure!=null){ok=false;break;}
                    ulong first=seq*per,end=first+per;
                    if(!reduced.TryBuild(output,seq,seq,first,end,37)){ok=false;break;}
                    for(int ch=0;ch<channels && ok;ch++)for(int pixel=0;pixel<output.Count;pixel++)
                    {
                        var bucket=output.Buckets[ch][pixel];short min=short.MaxValue,max=short.MinValue;long sum=0;ulong squares=0;
                        for(ulong g=bucket.First;g<bucket.End;g++) {short v=SyntheticFrameSourceV2.ExpectedCode(g,ch,width);if(v<min)min=v;if(v>max)max=v;sum+=v;squares+=(ulong)((long)v*v);}
                        if(bucket.HasGap || (ulong)bucket.Count!=bucket.End-bucket.First || bucket.Min!=min || bucket.Max!=max || bucket.Sum!=sum || bucket.SumSquares!=squares){ok=false;break;}
                    }
                }
                RawConsumerProgressSnapshotV2 progress;
                ok=ok && pipe.Step()==RawPipelineStepV2.SourceEnded && !ledger.Finished && ledger.DataSamples==(ulong)(frames*per) &&
                    worker.Progress.TryRead(out progress) && progress.GridConserved && progress.Data==(ulong)(frames*per) && progress.Unavailable==0 && progress.SkipRanges==0 && worker.UsesOwnedBufferTransfer;
            }
        }
        Check("worker-paced three-channel counter frames retain exact grid and bucket moments for both widths",ok);
    }
    private static void PacedSourceTests()
    {
        using(var source=new PacedSyntheticFrameSourceV2(1,0,0,200,100,3,1,100,1)) {
            FrameV2 f;ReadOnlyMemory<byte> p;bool first=source.ReadNext(out f,out p) && f.Sequence==0;
            var thread=new Thread(()=>{FrameV2 x;ReadOnlyMemory<byte> y;source.ReadNext(out x,out y);});
            var watch=System.Diagnostics.Stopwatch.StartNew();thread.Start();Thread.Sleep(30);bool blocked=thread.IsAlive;source.Stop();bool stopped=thread.Join(500);watch.Stop();
            Check("paced synthetic source is interruptible without inventing a terminal witness",first && blocked && stopped && watch.ElapsedMilliseconds<500);
        }
    }
    private static void TcpComposedSessionTests()
    {
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;
        Exception serverError=null;var peer=new Thread(delegate() {try {using(var c=listener.AcceptTcpClient())using(var net=c.GetStream()) {
            c.ReceiveTimeout=3000;byte[] bytes=new byte[FrameNegotiationV2.RequestSize];int at=0;
            while(at<bytes.Length){int n=net.Read(bytes,at,bytes.Length-at);if(n==0)throw new EndOfStreamException();at+=n;}
            FrameRequestV2 request;if(!FrameNegotiationV2.TryReadRequest(bytes,out request))throw new InvalidDataException();
            var response=new byte[FrameNegotiationV2.ResponseSize];if(!FrameNegotiationV2.TryWriteResponse(response,request,1,0,0,0))throw new InvalidDataException();
            net.Write(response,0,response.Length);
            for(int i=0;i<5;i++){byte[] packet=Packet((ulong)i,(ulong)(i*32),32,flags:i==2?(byte)1:(byte)0);net.Write(packet,0,packet.Length);}
        }}catch(Exception ex){serverError=ex;}});peer.Start();
        bool ok=false;using(var data=new MemoryStream()) {
            var request=new FrameRequestV2(3,1,200,3000000,1);
            using(var session=RawAcquisitionSessionV2.ConnectTcp(IPAddress.Loopback,port,request,16,128,3000)) {
                var reduced=new RawReducedStoreV2(session.Descriptor,16,128,64);var worker=session.AddConsumer(reduced,RawConsumerModeV2.Sequential);
                var recorder=session.AddRecorder(data,16);session.Start();
                bool ended=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,3000);bool drained=session.StopAndDrain(3000);
                if(drained)session.FinishRecorders();var display=new RawReducedDisplayV2(3,5);
                ok=ended && drained && worker.UsesOwnedBufferTransfer && worker.Failure==null && recorder.Failure==null && reduced.ReducedFrames==5 &&
                    reduced.TryBuild(display,0,4,0,160,5) && display.Buckets[0][2].HasGap && !display.Buckets[0][2].HasData &&
                    session.Ledger.DataSamples==128 && session.Ledger.ExplicitGapSamples==32 && !session.Ledger.Finished;
                if(ok) {var reader=new RawRecordingReaderV2(new MemoryStream(data.ToArray()),200);FrameV2 f;ReadOnlyMemory<byte> payload;RawRecordingMissingV2 missing;int n=0;
                    while(reader.ReadNext(out f,out payload,out missing)){n++;ok &= missing.Start==missing.End;}ok &= n==5 && reader.Ended;}
            }
        }
        peer.Join();listener.Stop();Check("negotiated TCP loopback → composed native store, persistent reducer and opt-in recorder",serverError==null && ok);
    }
    private static void LiveLedgerTests()
    {
        var req=new FrameRequestV2(3,1,200,3000000,1);var desc=new FrameSessionDescriptorV2(req,1,0,0,0);
        var source=new SyntheticFrameSourceV2(1,0,0,640000,64,3,1,3000000,1);bool consistent=true;
        using(var session=RawAcquisitionSessionV2.FromSource(source,desc,4,128)) {
            session.Start();var watch=System.Diagnostics.Stopwatch.StartNew();ulong previous=0;
            while(session.State==RawSessionStateV2.Running && watch.ElapsedMilliseconds<5000) {
                RawLedgerSnapshotV2 snapshot;if(session.LiveLedger.TryRead(out snapshot)) {
                    if(!snapshot.GridConserved || snapshot.Next<previous)consistent=false;previous=snapshot.Next;
                }
            }
            bool done=session.StopAndDrain(3000);RawLedgerSnapshotV2 last;bool has=session.LiveLedger.TryRead(out last);
            Check("live ledger coherent and conserved under concurrent synthetic publication",consistent && done && has && last.GridConserved && last.Data==640000 && last.PublishedSegments==10000 && !session.Ledger.Finished);
        }
    }
    private sealed class BlockingReplayConsumer : IRawDetachedConsumerV2, IDisposable
    {
        public readonly ManualResetEvent Entered=new ManualResetEvent(false),Gate=new ManualResetEvent(false);
        public int Frames,Errors;
        public void Consume(FrameV2 f,FrameContinuityResult c,ulong start,ulong missing,ReadOnlySpan<byte> payload)
        {
            Entered.Set();Gate.WaitOne();
            for(int i=0;i<payload.Length;i++)if(payload[i]!=(byte)(i+1))Interlocked.Increment(ref Errors);
            Interlocked.Increment(ref Frames);
        }
        public void Dispose(){Entered.Dispose();Gate.Dispose();}
    }
    private static byte[] BuildPlaybackFixture(ulong rate)
    {
        var descriptor=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,128,rate,1),1,0,0,0);
        using(var output=new MemoryStream())
        {
            using(var writer=new RawRecorderV2(output,descriptor,4))
            {
                FrameV2 f;ReadOnlyMemory<byte> payload;
                var a=Packet(0,0,4,num:rate);var b=Packet(2,8,4,num:rate);
                FrameV2.TryParseFrame(a,128,out f,out payload);writer.Consume(f,default(FrameContinuityResult),0,0,payload.Span);
                FrameV2.TryParseFrame(b,128,out f,out payload);writer.Consume(f,default(FrameContinuityResult),4,4,payload.Span);
                writer.Finish();
            }
            return output.ToArray();
        }
    }
    private static void RecordingPlaybackTests()
    {
        byte[] archive=BuildPlaybackFixture(3000000);
        using(var file=new MemoryStream(archive)) using(var playback=new RawRecordingPlaybackV2(file,128))
        using(var sink=new BlockingReplayConsumer()) using(var session=RawAcquisitionSessionV2.FromSource(playback,playback.Descriptor,2,64,playback.Stop))
        {
            var worker=session.AddConsumer(sink,RawConsumerModeV2.Sequential);playback.BindConsumer(worker);session.Start();
            bool first=sink.Entered.WaitOne(3000);Thread.Sleep(30);
            bool gated=first && session.Store.PublishedSegments==1 && session.State==RawSessionStateV2.Running;
            sink.Gate.Set();bool done=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,3000);
            var snap=playback.GetSnapshot();FrameV2 ignored;ReadOnlyMemory<byte> ignoredPayload;
            bool noDouble=!playback.ReadNext(out ignored,out ignoredPayload) && playback.GetSnapshot().Unavailable==4;
            bool drained=session.StopAndDrain(3000);
            Check("file replay waits for sequential reducer and preserves gaps, payload and footer",gated && done && drained &&
                session.State==RawSessionStateV2.SourceEnded && session.Failure==null && worker.Failure==null && sink.Frames==2 && sink.Errors==0 &&
                snap.FooterRead && snap.Unavailable==4 && snap.DroppedData==0 && snap.Tail.Start==12 && snap.Tail.End==12 && noDouble && !session.Ledger.Finished);
        }
        byte[] slow=BuildPlaybackFixture(1);
        using(var file=new MemoryStream(slow)) using(var playback=new RawRecordingPlaybackV2(file,128))
        using(var sink=new BlockingReplayConsumer()) using(var session=RawAcquisitionSessionV2.FromSource(playback,playback.Descriptor,2,64,playback.Stop))
        {
            sink.Gate.Set();var worker=session.AddConsumer(sink,RawConsumerModeV2.Sequential);playback.BindConsumer(worker);session.Start();
            bool first=SpinWait.SpinUntil(()=>sink.Frames==1,3000);Thread.Sleep(30);
            var watch=System.Diagnostics.Stopwatch.StartNew();bool stopped=session.StopAndDrain(3000);watch.Stop();
            Check("file replay stop interrupts pacing without inventing footer",first && stopped && watch.ElapsedMilliseconds<2000 && !playback.GetSnapshot().FooterRead && session.Failure==null);
        }
        using(var file=new MemoryStream(archive,0,archive.Length-1)) using(var playback=new RawRecordingPlaybackV2(file,128))
        using(var sink=new BlockingReplayConsumer()) using(var session=RawAcquisitionSessionV2.FromSource(playback,playback.Descriptor,2,64,playback.Stop))
        {
            sink.Gate.Set();var worker=session.AddConsumer(sink,RawConsumerModeV2.Sequential);playback.BindConsumer(worker);session.Start();
            bool fault=SpinWait.SpinUntil(()=>session.State==RawSessionStateV2.Faulted,3000) && session.Failure is EndOfStreamException && !playback.GetSnapshot().FooterRead;
            bool aborted=session.Abort(3000);
            Check("truncated file replay faults instead of reporting a footer",fault && aborted);
        }
    }
    private sealed class CancelDuringReadStream : MemoryStream
    {
        private readonly CancellationTokenSource _cancel;private readonly long _cancelAt;
        public CancelDuringReadStream(byte[] bytes,CancellationTokenSource cancel,long cancelAt):base(bytes){_cancel=cancel;_cancelAt=cancelAt;}
        public override int Read(byte[] b,int off,int count) {int n=base.Read(b,off,count);if(Position>=_cancelAt)_cancel.Cancel();return n;}
    }
    private sealed class BlockingScanStream : MemoryStream
    {
        public readonly ManualResetEvent Entered=new ManualResetEvent(false),Release=new ManualResetEvent(false);
        private bool _blocked;
        public BlockingScanStream(byte[] bytes):base(bytes) {}
        public override int Read(byte[] b,int off,int count)
        {
            if(Position>=80 && !_blocked) {_blocked=true;Entered.Set();Release.WaitOne();}
            return base.Read(b,off,count);
        }
        protected override void Dispose(bool disposing) {if(disposing){Entered.Dispose();Release.Dispose();}base.Dispose(disposing);}
    }
    private static byte[] SeekFixture(ulong origin,byte width)
    {
        var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,width,128,3000000,1),1,7,origin,0);
        using(var output=new MemoryStream()) {
            using(var recorder=new RawRecorderV2(output,desc,8)) {
                FrameV2 f;ReadOnlyMemory<byte> p;
                byte[][] packets={Packet(7,origin,4,bytes:width),Packet(8,origin+4,3,bytes:width,flags:1),Packet(10,origin+11,4,bytes:width)};
                for(int i=0;i<packets.Length;i++) {FrameV2.TryParseFrame(packets[i],128,out f,out p);recorder.Consume(f,default(FrameContinuityResult),i==0?origin:i==1?origin+4:origin+7,i==2?4UL:0UL,p.Span);}
                recorder.Finish();
            }
            return output.ToArray();
        }
    }
    private static void RecordingSeekTests()
    {
        const ulong origin=9007199254741123UL;bool all=true;
        for(byte width=1;width<=2;width++) {
            byte[] archive=SeekFixture(origin,width);
            foreach(ulong target in new ulong[]{origin,origin+3,origin+4,origin+6,origin+11,origin+14}) {
                using(var stream=new FragmentStream(archive,7)) {
                    var progress=new RawRecordingScanProgressV2();
                    var source=new RawRecordingFrameSourceV2(stream,128,target,CancellationToken.None,progress);var info=source.SeekInfo.Value;
                    var scanned=progress.GetSnapshot();
                    FrameV2 f;ReadOnlyMemory<byte> payload;bool read=source.ReadNext(out f,out payload);ulong first=target<origin+4?origin:target<origin+7?origin+4:origin+11;
                    ulong seq=target<origin+4?7UL:target<origin+7?8UL:10UL;
                    byte[] expected=Packet(seq,first,seq==8?3U:4U,bytes:width,flags:(byte)(seq==8?1:0));
                    all &= read && info.RequestedG==target && info.FrameFirst==first && info.Sequence==seq && info.SelectedIsGap==(seq==8) &&
                        source.Descriptor.FirstSequence==seq && source.Descriptor.FirstSample==first && f.Sequence==seq && payload.Span.SequenceEqual(expected.AsSpan(72)) &&
                        source.LastMissing.Start==first && source.LastMissing.End==first && source.LastMissing.Unavailable==0 &&
                        info.EarlierFrames==(seq==7?0UL:seq==8?1UL:2UL) && info.EarlierUnavailable==(seq==10?4UL:0UL) && scanned.HasFrame && scanned.Frames==info.EarlierFrames+1 && scanned.LastEnd==info.FrameEnd;
                }
            }
            foreach(ulong target in new ulong[]{origin+7,origin+8,origin+10}) {
                bool missing=false;try {new RawRecordingFrameSourceV2(new MemoryStream(archive),128,target,CancellationToken.None);}catch(InvalidDataException){missing=true;}all &= missing;
            }
            bool before=false,after=false;
            try {new RawRecordingFrameSourceV2(new MemoryStream(archive),128,origin-1,CancellationToken.None);}catch(ArgumentOutOfRangeException){before=true;}
            try {new RawRecordingFrameSourceV2(new MemoryStream(archive),128,origin+15,CancellationToken.None);}catch(ArgumentOutOfRangeException){after=true;}
            all &= before && after;
            byte[] broken=(byte[])archive.Clone();broken[80+48]=1;bool invalid=false;
            try {new RawRecordingFrameSourceV2(new MemoryStream(broken),128,origin+11,CancellationToken.None);}catch(InvalidDataException){invalid=true;}all &= invalid;
            bool cancelled=false;using(var token=new CancellationTokenSource()) using(var input=new CancelDuringReadStream(archive,token,80+56+72+8*width)) {
                try {new RawRecordingFrameSourceV2(input,128,origin+11,token.Token);}catch(OperationCanceledException){cancelled=true;}
            }
            bool preCancelled=false;using(var token=new CancellationTokenSource()) {token.Cancel();try {new RawRecordingFrameSourceV2(new MemoryStream(archive),128,origin,token.Token);}catch(OperationCanceledException){preCancelled=true;}}
            all &= cancelled && preCancelled;
            using(var input=new MemoryStream(archive)) using(var playback=new RawRecordingPlaybackV2(input,128,origin+5,CancellationToken.None))
            using(var sink=new BlockingReplayConsumer()) using(var session=RawAcquisitionSessionV2.FromSource(playback,playback.Descriptor,2,64,playback.Stop)) {
                sink.Gate.Set();var worker=session.AddConsumer(sink,RawConsumerModeV2.Sequential);playback.BindConsumer(worker);session.Start();
                bool ended=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,3000);bool drained=session.StopAndDrain(3000);var snap=playback.GetSnapshot();
                all &= ended && drained && session.Failure==null && worker.Failure==null && sink.Frames==2 && sink.Errors==0 &&
                    playback.SeekInfo.Value.SelectedIsGap && session.Ledger.ExplicitGapSamples==3 && session.Ledger.ImplicitGapSamples==4 && session.Ledger.DataSamples==4 && snap.Unavailable==4 && snap.FooterRead;
            }
            using(var input=new BlockingScanStream(archive)) using(var cancel=new CancellationTokenSource()) {
                var task=Task.Run(()=> {try {new RawRecordingFrameSourceV2(input,128,origin+11,cancel.Token);return false;}catch(OperationCanceledException){return true;}});
                bool entered=input.Entered.WaitOne(3000);cancel.Cancel();Thread.Sleep(20);bool stillBlocked=!task.IsCompleted;input.Release.Set();
                all &= entered && stillBlocked && task.Wait(3000) && task.Result;
            }
            using(var input=new MemoryStream(archive)) using(var playback=new RawRecordingPlaybackV2(input,128,origin+12,CancellationToken.None))
            using(var sink=new BlockingReplayConsumer()) using(var session=RawAcquisitionSessionV2.FromSource(playback,playback.Descriptor,2,64,playback.Stop)) {
                sink.Gate.Set();var worker=session.AddConsumer(sink,RawConsumerModeV2.Sequential);playback.BindConsumer(worker);session.Start();
                bool ended=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,3000);bool drained=session.StopAndDrain(3000);var snap=playback.GetSnapshot();
                all &= ended && drained && session.Failure==null && worker.Failure==null && sink.Frames==1 && sink.Errors==0 &&
                    session.Ledger.DataSamples==4 && session.Ledger.ImplicitGapSamples==0 && snap.Unavailable==0 && snap.FooterRead && playback.SeekInfo.Value.EarlierUnavailable==4;
            }
        }
        Check("linear recording start preserves frame boundary, explicit gap, missing-range rejection and cancellation (both widths)",all);
        {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,128,3000000,1),1,0,origin,0);byte[] archive;
            using(var output=new GatedWriteStream()) using(var rec=new RawRecorderV2(output,desc,2)) {
                FrameV2 f;ReadOnlyMemory<byte> p;
                for(ulong i=0;i<3;i++) {FrameV2.TryParseFrame(Packet(i,origin+i*4,4),128,out f,out p);rec.Consume(f,default(FrameContinuityResult),origin+i*4,0,p.Span);}
                output.Gate.Set();rec.Finish();archive=output.ToArray();
            }
            bool missing=false,after=false;
            try {new RawRecordingFrameSourceV2(new MemoryStream(archive),128,origin+9,CancellationToken.None);}catch(InvalidDataException){missing=true;}
            try {new RawRecordingFrameSourceV2(new MemoryStream(archive),128,origin+12,CancellationToken.None);}catch(ArgumentOutOfRangeException){after=true;}
            Check("linear start rejects target in recorded missing footer tail or beyond it",missing && after);
        }
        byte[] truncated=SeekFixture(origin,1);Array.Resize(ref truncated,truncated.Length-1);
        using(var input=new MemoryStream(truncated)) using(var playback=new RawRecordingPlaybackV2(input,128,origin+12,CancellationToken.None))
        using(var sink=new BlockingReplayConsumer()) using(var session=RawAcquisitionSessionV2.FromSource(playback,playback.Descriptor,2,64,playback.Stop)) {
            sink.Gate.Set();var worker=session.AddConsumer(sink,RawConsumerModeV2.Sequential);playback.BindConsumer(worker);session.Start();
            bool fault=SpinWait.SpinUntil(()=>session.State==RawSessionStateV2.Faulted,3000);bool aborted=session.Abort(3000);
            Check("start-at-G still faults on later truncated footer",fault && session.Failure is EndOfStreamException && !playback.GetSnapshot().FooterRead && aborted);
        }
    }
    private static byte[] RetentionWire(int count, byte width)
    {
        using(var output=new MemoryStream()) {
            for(int i=0;i<count;i++) {byte[] packet=Packet((ulong)i,(ulong)(i*4),4,bytes:width);output.Write(packet,0,packet.Length);}
            return output.ToArray();
        }
    }
    private static void ProtectedRetentionTests()
    {
        // Direct stream path must not consume the new frame body while the
        // old slot is protected. Sequence 2 aliases slot 0 in a 2-slot ring.
        var bytes=RetentionWire(3,1);var stream=new FragmentStream(bytes,5);bool allow=false;
        using(var store=new RawSegmentStoreV2(2,32)) {
            store.SetRetentionGuard(seq=>allow);var ledger=new FrameContinuityV2(1,3,1,0,0);
            var pipe=new DirectFrameStreamPipelineV2(stream,store,ledger);FrameContinuityResult c;
            bool ok=pipe.Step(out c)==RawPipelineStepV2.Published && pipe.Step(out c)==RawPipelineStepV2.Published;
            int bodyOffset=2*(72+8)+72;
            ok &= pipe.Step(out c)==RawPipelineStepV2.Backpressured && stream.ReadOffset==bodyOffset && ledger.DataSamples==8 && pipe.HasPendingHeader;
            ok &= pipe.Step(out c)==RawPipelineStepV2.Backpressured && stream.ReadOffset==bodyOffset && store.RetentionRefusals==2 && store.EvictedSegments==0;
            allow=true;ok &= pipe.Step(out c)==RawPipelineStepV2.Published && ledger.DataSamples==12 && !pipe.HasPendingHeader && pipe.Step(out c)==RawPipelineStepV2.SourceEnded;
            Check("direct pipeline preserves protected slot and pending stream body",ok);
        }
        // Two recorders, one fast and one blocked: both need to progress before
        // reuse. Verify the exact on-disk sequences and bytes after unblocking.
        bool all=true;
        for(byte width=1;width<=2;width++) {
            const int frames=20;var wire=RetentionWire(frames,width);
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,width,104,3000000,1),1,0,0,0);
            using(var slow=new GatedWriteStream()) using(var fast=new MemoryStream())
            using(var session=RawAcquisitionSessionV2.FromSource(new FrameStreamReaderV2(new FragmentStream(wire,7),new byte[104]),desc,2,32)) {
                var a=session.AddRecorder(fast,2,true);var b=session.AddRecorder(slow,2,true);session.Start();
                SpinWait.SpinUntil(()=>b.GetSnapshot().QueueWaits>0 || session.State!=RawSessionStateV2.Running,5000);
                bool blocked=b.GetSnapshot().QueueWaits>0;
                long refusals=session.Store.RetentionRefusals;
                if(blocked)blocked=SpinWait.SpinUntil(()=>session.Store.RetentionRefusals>refusals,5000);
                long before=session.Store.PublishedSegments;Thread.Sleep(30);
                bool held=blocked && session.Store.PublishedSegments==before && session.State==RawSessionStateV2.Running && b.GetSnapshot().DroppedData==0;
                slow.Gate.Set();bool ended=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,5000);
                bool drained=session.StopAndDrain(5000);if(drained)session.FinishRecorders();
                bool ok=held && ended && drained && session.Failure==null;
                foreach(var pair in new[]{Tuple.Create((Stream)fast,a),Tuple.Create((Stream)slow,b)}) {
                    var snap=pair.Item2.GetSnapshot();ok &= snap.GridConserved && snap.WrittenFrames==frames && snap.WrittenData==frames*4 && snap.Unavailable==0 && snap.DroppedData==0 && snap.DroppedGap==0;
                    pair.Item1.Position=0;var reader=new RawRecordingReaderV2(pair.Item1,104);FrameV2 f;ReadOnlyMemory<byte> payload;RawRecordingMissingV2 missing;int n=0;
                    while(reader.ReadNext(out f,out payload,out missing)) {byte[] expected=Packet((ulong)n,(ulong)(n*4),4,bytes:width);ok &= f.Sequence==(ulong)n && missing.Start==missing.End && payload.Span.SequenceEqual(expected.AsSpan(72));n++;}
                    ok &= n==frames && reader.Ended;
                }
                all &= ok;
            }
        }
        Check("protected recorders backpressure stalled writer and recover every host frame (both widths)",all);
        {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,104,3000000,1),1,0,0,0);
            var slow=new GatedWriteStream();var session=RawAcquisitionSessionV2.FromSource(new FrameStreamReaderV2(new FragmentStream(RetentionWire(20,1),8),new byte[104]),desc,2,32);
            var rec=session.AddRecorder(slow,2,true);session.Start();
            SpinWait.SpinUntil(()=>(rec.GetSnapshot().QueueWaits>0 && session.Store.RetentionRefusals>0) || session.State!=RawSessionStateV2.Running,5000);
            bool blocked=rec.GetSnapshot().QueueWaits>0 && session.Store.RetentionRefusals>0;
            bool timedOut=!session.Abort(100) && rec.Failure!=null && !session.StopAndDrain(100);
            slow.Gate.Set();bool stopped=session.Abort(5000);bool rejectFinish=false;try {session.FinishRecorders();} catch(InvalidOperationException) {rejectFinish=true;}
            try {session.Dispose();} catch(IOException) {} byte[] partial=slow.ToArray();slow.Dispose();
            bool noFooter=false;try {using(var read=new MemoryStream(partial)) {var reader=new RawRecordingReaderV2(read,104);FrameV2 f;ReadOnlyMemory<byte> p;RawRecordingMissingV2 m;while(reader.ReadNext(out f,out p,out m)){} }}catch(EndOfStreamException){noFooter=true;}
            Check("abort wakes queue waiter but waits for blocked caller-owned stream, no footer",blocked && timedOut && stopped && rejectFinish && noFooter);
        }
        {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,104,3000000,1),1,0,0,0);
            using(var broken=new FailingWriteStream()) {
                var session=RawAcquisitionSessionV2.FromSource(new FrameStreamReaderV2(new FragmentStream(RetentionWire(20,1),8),new byte[104]),desc,2,32);
                var rec=session.AddRecorder(broken,2,true);session.Start();
                bool failed=SpinWait.SpinUntil(()=>rec.Failure!=null && session.Store.RetentionRefusals>0,5000);
                bool aborted=session.Abort(5000);try {session.Dispose();}catch(IOException){}
                Check("protected retention fails closed after writer failure",failed && aborted);
            }
        }
    }
    private static void ShadowVerifierTests()
    {
        bool comparisons=true;
        const ulong origin=9007199254741123UL;
        foreach(uint mask in new uint[]{3,7,0x80000005}) for(byte width=1;width<=2;width++)
        {
            const int n=301;int channels=mask==3?2:3;int capacity=n*channels*width;
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(mask,width,(uint)(72+capacity),3000000,1),1,0,origin,0);
            byte[] packet=Packet(0,origin,n,mask:mask,bytes:width);FrameV2 frame;ReadOnlyMemory<byte> payload;
            if(!FrameV2.TryParseFrame(packet,packet.Length,out frame,out payload))throw new Exception("shadow fixture");
            using(var store=new RawSegmentStoreV2(2,capacity)) using(var reduced=new RawReducedStoreV2(desc,2,capacity,n,channels))
            {
                var continuity=default(FrameContinuityResult);
                comparisons &= store.TryPublish(frame,continuity,payload.Span)==SegmentPublishResult.Published;
                reduced.Consume(frame,continuity,origin,0,payload.Span);
                var raw=new RawSampleWindowV2(store,desc,mask,211);var display=new RawReducedDisplayV2(mask,17);
                comparisons &= raw.TryRead(0,0,origin+37,origin+248) && reduced.TryBuild(display,0,0,origin+37,origin+248,17);
                comparisons &= RawShadowFoldV2.Compare(raw,display).Result==RawShadowResultV2.Match;
                var orig=display.Buckets[channels-1][3];var bad=orig;bad.Sum++;
                display.Buckets[channels-1][3]=bad;var mismatch=RawShadowFoldV2.Compare(raw,display);
                comparisons &= mismatch.Result==RawShadowResultV2.Mismatch && mismatch.Channel==display.Channels[channels-1] && mismatch.Bucket==3;
                bad=orig;bad.Min++;display.Buckets[channels-1][3]=bad;
                comparisons &= RawShadowFoldV2.Compare(raw,display).Result==RawShadowResultV2.Mismatch;
                bad=orig;bad.Max--;display.Buckets[channels-1][3]=bad;
                comparisons &= RawShadowFoldV2.Compare(raw,display).Result==RawShadowResultV2.Mismatch;
                bad=orig;bad.SumSquares++;display.Buckets[channels-1][3]=bad;
                comparisons &= RawShadowFoldV2.Compare(raw,display).Result==RawShadowResultV2.Mismatch;
                bad=orig;bad.Count--;display.Buckets[channels-1][3]=bad;
                comparisons &= RawShadowFoldV2.Compare(raw,display).Result==RawShadowResultV2.Unavailable;
                bad=orig;bad.First++;display.Buckets[channels-1][3]=bad;
                comparisons &= RawShadowFoldV2.Compare(raw,display).Result==RawShadowResultV2.Mismatch;
                display.Buckets[channels-1][3]=orig;display.Channels[0]=31;
                comparisons &= RawShadowFoldV2.Compare(raw,display).Result==RawShadowResultV2.Mismatch;
            }
        }
        Check("independent shadow fold checks all channels and statistics, gaps and anchors",comparisons);
        {
            const int count=4096;var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,72+count*2,3000000,1),1,0,origin,0);
            using(var store=new RawSegmentStoreV2(2,count*2)) using(var reduced=new RawReducedStoreV2(desc,2,count*2,count)) {
                byte[] packet=Packet(0,origin,count);FrameV2 f;ReadOnlyMemory<byte> data;FrameV2.TryParseFrame(packet,packet.Length,out f,out data);
                store.TryPublish(f,default(FrameContinuityResult),data.Span);reduced.Consume(f,default(FrameContinuityResult),origin,0,data.Span);
                var raw=new RawSampleWindowV2(store,desc,3,count);var whole=new RawReducedDisplayV2(3,1);
                bool good=raw.TryRead(0,0,origin,origin+count) && reduced.TryBuild(whole,0,0,origin,origin+count,1) && RawShadowFoldV2.Compare(raw,whole).Result==RawShadowResultV2.Match;
                var bucket=whole.Buckets[1][0];bucket.Sum++;whole.Buckets[1][0]=bucket;
                good &= RawShadowFoldV2.Compare(raw,whole).Result==RawShadowResultV2.Mismatch;
                Check("shadow fold checks full 4096-sample pyramid aggregate",good);
            }
        }
        {
            // Deliberately corrupt only an internal parent block after build.
            // Fine 64-sample buckets still match; the whole-window query must
            // independently detect the faulty aggregation level.
            const int count=4096;var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,72+count*2,3000000,1),1,0,origin,0);
            using(var store=new RawSegmentStoreV2(2,count*2)) using(var reduced=new RawReducedStoreV2(desc,2,count*2,count)) {
                byte[] packet=Packet(0,origin,count);FrameV2 f;ReadOnlyMemory<byte> data;FrameV2.TryParseFrame(packet,packet.Length,out f,out data);
                store.TryPublish(f,default(FrameContinuityResult),data.Span);reduced.Consume(f,default(FrameContinuityResult),origin,0,data.Span);
                var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public;
                var slots=(Array)typeof(RawReducedStoreV2).GetField("_slots",flags).GetValue(reduced);object slot=slots.GetValue(0);
                var indexes=(RawEnvelopeIndexV2[])slot.GetType().GetField("Index",flags).GetValue(slot);
                var levels=(RawBlockStatsV2[][])typeof(RawEnvelopeIndexV2).GetField("_levels",flags).GetValue(indexes[0]);
                var corrupted=levels[2][0];corrupted.Sum++;levels[2][0]=corrupted;
                using(var shadow=new RawShadowVerifierV2(store,reduced,desc,count,64,10)) {
                    bool detected=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Attempts>0,3000);var result=shadow.GetSnapshot();
                    Check("shadow monitor detects corrupt pyramid parent even when fine buckets match",detected && result.Mismatched==1 && result.FirstMismatchChannel==0 && result.FirstMismatchBucket==-2 && result.MatchedSamplesPerChannel==0 && shadow.Stop(3000));
                }
            }
        }
        var descriptor=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,104,3000000,1),1,0,origin,0);
        using(var store=new RawSegmentStoreV2(4,32)) using(var reduced=new RawReducedStoreV2(descriptor,4,32,16,2))
        {
            Action<ulong,bool,bool,bool> publish=(seq,gap,rawPresent,corrupt)=> {
                byte[] b=Packet(seq,origin+seq*4,4,flags:(byte)(gap?1:0));FrameV2 f;ReadOnlyMemory<byte> data;
                if(!FrameV2.TryParseFrame(b,104,out f,out data))throw new Exception("shadow monitor fixture");
                var continuity=default(FrameContinuityResult);
                if(rawPresent) {
                    byte[] raw=(byte[])b.Clone();if(corrupt)for(int i=72;i<raw.Length;i++)raw[i]=(byte)(raw[i]+1);
                    FrameV2 rawFrame;ReadOnlyMemory<byte> rp;FrameV2.TryParseFrame(raw,104,out rawFrame,out rp);
                    if(store.TryPublish(rawFrame,continuity,rp.Span)!=SegmentPublishResult.Published)throw new Exception("shadow store publish");
                }
                reduced.Consume(f,continuity,origin+seq*4,0,data.Span);
            };
            publish(0,false,true,false);
            using(var shadow=new RawShadowVerifierV2(store,reduced,descriptor,16,4,10))
            {
                bool match=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Matched==1,3000);
                bool idle=SpinWait.SpinUntil(()=>shadow.GetSnapshot().IdlePolls>0,3000);
                publish(1,true,true,false);
                bool gap=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Unavailable==1,3000);
                publish(2,false,false,false);
                bool evicted=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Unavailable==2,3000);
                publish(3,false,true,true);
                bool bad=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Mismatched==1,3000);
                publish(4,false,true,false);
                bool recovered=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Matched==2,3000);
                bool stopped=shadow.Stop(3000);var result=shadow.GetSnapshot();
                Check("shadow monitor reports match, explicit gap, missing raw, mismatch and recovery without double count",match && idle && gap && evicted && bad && recovered && stopped && result.Failure==null &&
                    result.Attempts==5 && result.Matched==2 && result.Mismatched==1 && result.Unavailable==2 && result.FirstMismatchSequence==3 && result.FirstMismatchChannel==0 && result.FirstMismatchBucket==0 &&
                    result.LastSequence==4 && result.LastFirst==origin+16 && result.LastEnd==origin+20 && result.MatchedSamplesPerChannel==8 && result.LastResult==RawShadowResultV2.Match);
            }
        }
        {
            var store=new RawSegmentStoreV2(2,32);var reduced=new RawReducedStoreV2(descriptor,2,32,16);
            using(var shadow=new RawShadowVerifierV2(store,reduced,descriptor,16,4,10))
            {
                reduced.Dispose();bool fault=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Failure is ObjectDisposedException,3000);
                Check("shadow worker reports unexpected store faults",fault && shadow.Stop(3000));
            }
            store.Dispose();
        }
    }
    private static void RecordingSourceTests()
    {
        var request=new FrameRequestV2(3,1,256,3000000,1);var descriptor=new FrameSessionDescriptorV2(request,1,0,0,0);
        using(var output=new MemoryStream()) {
            using(var recorder=new RawRecorderV2(output,descriptor,8)) {
                FrameV2 f;ReadOnlyMemory<byte> p;byte[] one=Packet(0,0,4),two=Packet(2,8,4);
                FrameV2.TryParseFrame(one,256,out f,out p);recorder.Consume(f,default(FrameContinuityResult),0,0,p.Span);
                FrameV2.TryParseFrame(two,256,out f,out p);recorder.Consume(f,default(FrameContinuityResult),4,4,p.Span);recorder.Finish();
            }
            output.Position=0;var source=new RawRecordingFrameSourceV2(output,256);var ledger=source.Descriptor.CreateLedger();var ingress=new OrderedFrameIngressV2(source,ledger);
            FrameV2 frame;ReadOnlyMemory<byte> payload;FrameContinuityResult c;
            bool ok=ingress.ReadNext(out frame,out payload,out c) && frame.Sequence==0 && ingress.ReadNext(out frame,out payload,out c) && frame.Sequence==2
                && source.LastMissing.Unavailable==4 && c.ImplicitGapCount==4 && !ingress.ReadNext(out frame,out payload,out c) && source.Ended && !ledger.Finished;
            Check("recording adapter preserves missing-range metadata and unverified EOF",ok && ledger.DataSamples==8 && ledger.ImplicitGapSamples==4);
        }
    }
    private static void SourceMaximumTests()
    {
        var request=new FrameRequestV2(3,1,80,3000000,1);var desc=new FrameSessionDescriptorV2(request,1,0,0,0);
        var source=new SyntheticFrameSourceV2(1,0,0,8,8,3,1,3000000,1);
        using(var session=RawAcquisitionSessionV2.FromSource(source,desc,2,128)) {
            session.Start();bool done=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,3000);
            bool rejected=done && session.State==RawSessionStateV2.Faulted && session.Ledger.DataSamples==0 && session.Store.PublishedSegments==0;
            bool drained=session.StopAndDrain(1000),aborted=session.Abort(1000);
            Check("source path rejects oversized negotiated frame before ledger or publication",rejected && !drained && aborted);
        }
    }
    private static void Reduction16Tests()
    {
        var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,2,440,3000000,1),1,0,0,0);
        var source=new SyntheticFrameSourceV2(1,0,0,300,75,3,2,3000000,1);var reduced=new RawReducedStoreV2(desc,4,368,92);
        var ledger=desc.CreateLedger();FrameV2 frame;ReadOnlyMemory<byte> payload;FrameContinuityResult continuity;ulong next=0;
        while(source.ReadNext(out frame,out payload)) {ledger.TryAccept(frame,out continuity);reduced.Consume(frame,continuity,next,0,payload.Span);next=frame.FirstSample+frame.Count;}
        var display=new RawReducedDisplayV2(3,67);bool ok=reduced.TryBuild(display,0,3,13,281,67);
        for(int channel=0;channel<2 && ok;channel++)for(int i=0;i<display.Count;i++) {
            var b=display.Buckets[channel][i];short min=short.MaxValue,max=short.MinValue;long sum=0;ulong squares=0;
            for(ulong g=b.First;g<b.End;g++) {short code=SyntheticFrameSourceV2.ExpectedCode(g,channel,2);if(code<min)min=code;if(code>max)max=code;sum+=code;squares+=(ulong)((long)code*code);}
            if(b.HasGap || b.Count!=(int)(b.End-b.First) || b.Min!=min || b.Max!=max || b.Sum!=sum || b.SumSquares!=squares){ok=false;break;}
        }
        Check("retained int16 multi-frame pixels match raw counter codes",ok);
    }
    private static void TriggerFeed(RawStreamingTriggerV2 monitor,byte width,ulong seq,ulong first,ulong missingStart,short[] values,byte flags=0,ulong epoch=0)
    {
        byte[] packet=Packet(seq,first,(uint)values.Length,mask:5,bytes:width,flags:flags,num:1024,epoch:epoch);
        if(flags==0)for(int i=0;i<values.Length;i++) {
            int pos=72+(values.Length+i)*width;
            if(width==1)packet[pos]=unchecked((byte)values[i]);else BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(pos,2),values[i]);
        }
        FrameV2 f;ReadOnlyMemory<byte> payload;
        if(!FrameV2.TryParseFrame(packet,packet.Length,out f,out payload))throw new Exception("Bad trigger fixture");
        monitor.Consume(f,default(FrameContinuityResult),missingStart,first-missingStart,payload.Span);
    }
    private static void StreamingTriggerTests()
    {
        const ulong g=9007199254741123UL;bool cross=true,gaps=true,budget=true,fall=true,hold=true,invalid=true;
        for(byte width=1;width<=2;width++) {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(5,width,512,1024,1),1,0,g,0);
            var m=new RawStreamingTriggerV2(desc,2,0,2,RawTriggerDirectionV2.Rising,64,2);
            TriggerFeed(m,width,0,g,g,new short[]{-3,-1,0});
            TriggerFeed(m,width,1,g+3,g+3,new short[]{1,3,-3,0,3,-3,0,3});
            ulong[] events=new ulong[4];int n=m.CopyRecent(events);var snap=m.GetSnapshot();
            cross &= n==2 && events[0]==g+6 && events[1]==g+9 && snap.Events==3 && snap.Overwritten==1 && snap.LastEvent==g+9 && snap.Observed==11;
            var small=new ulong[1];cross &= m.CopyRecent(small)==1 && small[0]==g+9 && m.CopyRecent(new ulong[0])==0;
            var glitch=new RawStreamingTriggerV2(desc,2,0,2,RawTriggerDirectionV2.Rising,64,4);
            TriggerFeed(glitch,width,0,g,g,new short[]{-3,0,-3,-1,-3,0,3});
            cross &= glitch.CopyRecent(events)==1 && events[0]==g+5;
            var h=new RawStreamingTriggerV2(desc,2,0,0,RawTriggerDirectionV2.Rising,64,4,4);
            TriggerFeed(h,width,0,g,g,new short[]{-1,1,-1,1,-1,1,-1,1});n=h.CopyRecent(events);
            hold &= n==2 && events[0]==g+1 && events[1]==g+5 && h.GetSnapshot().Events==2;
            var f=new RawStreamingTriggerV2(desc,2,0,2,RawTriggerDirectionV2.Falling,64,4);
            TriggerFeed(f,width,0,g,g,new short[]{3,1,0});TriggerFeed(f,width,1,g+3,g+3,new short[]{-1,-3});
            fall &= f.CopyRecent(events)==1 && events[0]==g+2;
            var k=new RawStreamingTriggerV2(desc,2,0,0,RawTriggerDirectionV2.Rising,3,4);
            TriggerFeed(k,width,0,g,g,new short[]{-1,-1,-1,-1});TriggerFeed(k,width,1,g+4,g+4,new short[]{1,-1,1});
            budget &= k.CopyRecent(events)==1 && events[0]==g+6 && k.GetSnapshot().BudgetSkipped==1 && k.GetSnapshot().Observed==6;
            var x=new RawStreamingTriggerV2(desc,2,0,0,RawTriggerDirectionV2.Rising,64,4);
            TriggerFeed(x,width,0,g,g,new short[]{-1});
            TriggerFeed(x,width,1,g+1,g+1,new short[]{0,0},1);
            TriggerFeed(x,width,2,g+3,g+3,new short[]{1,-1});
            TriggerFeed(x,width,4,g+7,g+5,new short[]{1,-1});
            TriggerFeed(x,width,5,g+9,g+9,new short[]{1,-1},epoch:1);
            TriggerFeed(x,width,7,g+11,g+11,new short[]{1,-1},epoch:1);
            TriggerFeed(x,width,8,g+13,g+13,new short[]{1},epoch:0);
            var xs=x.GetSnapshot();gaps &= xs.Events==0 && xs.ExplicitGap==2 && xs.Unavailable==2 && xs.LastEnd==g+14;
            try {new RawStreamingTriggerV2(desc,1,0,0,RawTriggerDirectionV2.Rising,1,1);invalid=false;}catch(ArgumentException){}
            try {new RawStreamingTriggerV2(desc,2,0,0,RawTriggerDirectionV2.Rising,0,1);invalid=false;}catch(ArgumentException){}
            try {new RawStreamingTriggerV2(desc,2,0,0,RawTriggerDirectionV2.Rising,1,0);invalid=false;}catch(ArgumentException){}
            try {TriggerFeed(x,width,9,g+13,g+13,new short[]{1});invalid=false;}catch(InvalidDataException){}
        }
        Check("stream trigger preserves cross-frame hysteresis and bounded newest event history (int8/int16 sparse channel)",cross);
        Check("stream trigger holdoff and falling crossing use integer G",hold && fall);
        Check("stream trigger resets on source gaps, skipped sequences and epoch changes",gaps);
        Check("stream trigger marks budget-skipped suffix and cannot bridge it",budget);
        Check("stream trigger rejects invalid settings and regressing input",invalid);
        bool randomized=true;var rng=new Random(3721);
        for(byte width=1;width<=2;width++) foreach(var dir in new[]{RawTriggerDirectionV2.Rising,RawTriggerDirectionV2.Falling}) for(int trial=0;trial<80;trial++) {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(5,width,512,1024,1),1,0,g,0);
            var m=new RawStreamingTriggerV2(desc,2,0,0,dir,64,128);short[] values=new short[127];
            for(int i=0;i<values.Length;i++)values[i]=(short)rng.Next(-2,3);
            var expected=new System.Collections.Generic.List<ulong>();bool armed=false;
            for(int i=0;i<values.Length;i++) {
                if(!armed) {if(dir==RawTriggerDirectionV2.Rising?values[i]<0:values[i]>0)armed=true;}
                else if(dir==RawTriggerDirectionV2.Rising?values[i]>=0:values[i]<=0) {expected.Add(g+(ulong)i);armed=false;}
            }
            int off=0;ulong seq=0;while(off<values.Length) {int n=Math.Min(rng.Next(1,21),values.Length-off);var fragment=new short[n];Array.Copy(values,off,fragment,0,n);TriggerFeed(m,width,seq++,g+(ulong)off,g+(ulong)off,fragment);off+=n;}
            var actual=new ulong[128];int copied=m.CopyRecent(actual);randomized &= copied==expected.Count;
            for(int i=0;i<copied && i<expected.Count;i++)randomized &= actual[i]==expected[i];
        }
        Check("stream trigger randomized cross-frame events match independent zero-hysteresis oracle",randomized);
        {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(5,1,512,1024,1),1,0,g,0);
            var m=new RawStreamingTriggerV2(desc,2,0,0,RawTriggerDirectionV2.Rising,64,4);
            object gate=typeof(RawStreamingTriggerV2).GetField("_gate",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(m);
            using(var entered=new ManualResetEvent(false)) using(var release=new ManualResetEvent(false)) {
                var task=Task.Run(()=>{lock(gate){entered.Set();release.WaitOne();}});bool locked=entered.WaitOne(3000);
                RawStreamingTriggerSnapshotV2 snapshot;bool busy=!m.TryGetSnapshot(out snapshot) && !snapshot.HasFrame;
                release.Set();bool done=task.Wait(3000);bool available=m.TryGetSnapshot(out snapshot);
                Check("stream trigger UI snapshot fails fast while worker lock is held",locked && busy && done && available);
            }
        }
        bool workerOk=true;
        using(var source=new PacedPeriodicFrameSourceV2(8192,128,1,8192,2)) {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,328,8192,1),1,0,0,0);
            using(var session=RawAcquisitionSessionV2.FromSource(source,desc,8,256,source.Stop)) {
                var m=new RawStreamingTriggerV2(desc,0,0,0,RawTriggerDirectionV2.Rising,128,8);
                var worker=session.AddConsumer(m,RawConsumerModeV2.Sequential);session.Start();
                bool ended=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,5000);bool stopped=session.StopAndDrain(5000);var snap=m.GetSnapshot();
                workerOk=ended && stopped && worker.Failure==null && session.Failure==null && snap.Observed==8192 && snap.Unavailable==0 && snap.BudgetSkipped==0 && snap.Events>0 && snap.LastEnd==8192;
            }
        }
        Check("detached sequential trigger monitor receives paced source without affecting session drain",workerOk);
    }
    private static void FftFeed(RawStreamingFftV2 fft,byte width,ulong seq,ulong first,ulong missingStart,int count,byte flags=0,ulong epoch=0,ulong rate=1024)
    {
        byte[] p=Packet(seq,first,(uint)count,mask:5,bytes:width,flags:flags,num:rate,epoch:epoch);
        if(flags==0) for(int i=0;i<count;i++) {
            int value=((first+(ulong)i)%4==0?1:(first+(ulong)i)%4==2?-1:0)*(width==1?50:10000);
            int pos=72+(count+i)*width;
            if(width==1)p[pos]=unchecked((byte)value);else BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(pos,2),(short)value);
        }
        FrameV2 f;ReadOnlyMemory<byte> payload;if(!FrameV2.TryParseFrame(p,p.Length,out f,out payload))throw new Exception("Bad FFT fixture");
        fft.Consume(f,default(FrameContinuityResult),missingStart,first-missingStart,payload.Span);
    }
    private static void StreamingFftTests()
    {
        const ulong g=9007199254741124UL;bool windows=true,reset=true,skips=true,throttle=true,invalid=true;
        for(byte width=1;width<=2;width++) {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(5,width,512,1024,1),1,0,g,0);
            var fft=new RawStreamingFftV2(desc,2,16,0);var bins=new double[9];RawStreamingFftSnapshotV2 s;
            FftFeed(fft,width,0,g,g,3);FftFeed(fft,width,1,g+3,g+3,5);
            windows &= fft.TryCopy(bins,out s) && !s.Ready && s.Observed==8;
            FftFeed(fft,width,2,g+8,g+8,8);
            windows &= fft.TryCopy(bins,out s) && s.Ready && s.First==g && s.End==g+16 && s.Sequence==2 && s.PeakBin==4 &&
                Math.Abs(s.PeakHz-256)<1e-9 && Math.Abs(s.PeakCodes-(width==1?50:10000))<1e-7 && Math.Abs(bins[4]-s.PeakCodes)<1e-7 && s.RateEpoch==0 && s.GridConserved;
            FftFeed(fft,width,3,g+16,g+16,1);
            windows &= fft.TryCopy(bins,out s) && s.Ready && s.First==g+1 && s.End==g+17 && s.Transforms==2 && Math.Abs(bins[4]-(width==1?50:10000))<1e-7;
            FftFeed(fft,width,4,g+17,g+17,2,1);
            reset &= fft.TryCopy(bins,out s) && !s.Ready && s.ExplicitGap==2 && s.LastEnd==g+19;
            FftFeed(fft,width,5,g+19,g+19,8);reset &= fft.TryCopy(bins,out s) && !s.Ready;
            FftFeed(fft,width,7,g+29,g+27,8);reset &= fft.TryCopy(bins,out s) && !s.Ready && s.Unavailable==2 && s.GridConserved;
            FftFeed(fft,width,8,g+37,g+37,8);reset &= fft.TryCopy(bins,out s) && s.Ready && s.First==g+29 && s.End==g+45;
            FftFeed(fft,width,9,g+45,g+45,8,epoch:1);reset &= fft.TryCopy(bins,out s) && !s.Ready;
            FftFeed(fft,width,11,g+53,g+53,8,epoch:1);reset &= fft.TryCopy(bins,out s) && !s.Ready;
            FftFeed(fft,width,12,g+61,g+61,8,epoch:1);reset &= fft.TryCopy(bins,out s) && s.Ready && s.First==g+53 && s.RateEpoch==1;
            FftFeed(fft,width,13,g+69,g+69,8,epoch:1,rate:2048);reset &= fft.TryCopy(bins,out s) && !s.Ready;
            FftFeed(fft,width,14,g+77,g+77,8,epoch:1,rate:2048);reset &= fft.TryCopy(bins,out s) && s.Ready && s.First==g+69 && s.RateNumerator==2048 && Math.Abs(s.PeakHz-512)<1e-9;
            var suffix=new RawStreamingFftV2(desc,2,16,0);byte[] large=Packet(0,g,32,mask:5,bytes:width,num:1024);
            for(int i=0;i<32;i++) {int pos=72+(32+i)*width;short v=(short)(i<16?50:0);if(width==1)large[pos]=(byte)v;else BinaryPrimitives.WriteInt16LittleEndian(large.AsSpan(pos,2),v);}
            FrameV2 sf;ReadOnlyMemory<byte> sp;FrameV2.TryParseFrame(large,large.Length,out sf,out sp);suffix.Consume(sf,default(FrameContinuityResult),g,0,sp.Span);
            skips &= suffix.TryCopy(bins,out s) && s.Ready && s.First==g+16 && s.PeakBin==0 && double.IsNaN(s.PeakHz) && double.IsNaN(s.PeakCodes) && bins[0]==0;
            var fast=new RawStreamingFftV2(desc,2,16,60000);
            FftFeed(fast,width,0,g,g,32);skips &= fast.TryCopy(bins,out s) && s.Ready && s.First==g+16 && s.SkippedPrefix==16 && s.Observed==16 && s.GridConserved;
            FftFeed(fast,width,1,g+32,g+32,32);throttle &= fast.TryCopy(bins,out s) && s.Ready && s.End==g+32 && s.LastEnd==g+64 && s.ThrottledFrames==1 && s.SkippedPrefix==32;
            FftFeed(fast,width,2,g+64,g+64,2,1);throttle &= fast.TryCopy(bins,out s) && !s.Ready;
            FftFeed(fast,width,3,g+66,g+66,32);throttle &= fast.TryCopy(bins,out s) && !s.Ready && s.ThrottledFrames==2 && s.GridConserved;
            try {fft.TryCopy(new double[8],out s);invalid=false;}catch(ArgumentException){}
            try {new RawStreamingFftV2(desc,1,16,0);invalid=false;}catch(ArgumentException){}
            try {new RawStreamingFftV2(desc,2,15,0);invalid=false;}catch(ArgumentException){}
            try {FftFeed(fft,width,15,g+60,g+60,1);invalid=false;}catch(InvalidDataException){}
        }
        Check("independent FFT builds contiguous cross-frame windows, rolling order and signed sparse channels",windows);
        Check("independent FFT invalidates on gaps, unavailability, sequence and rate epoch boundaries",reset);
        Check("independent FFT counts intentionally skipped large-frame prefix",skips);
        Check("independent FFT throttle preserves exact historical G and clears on gap",throttle);
        Check("independent FFT rejects invalid settings, output and regressing input",invalid);
        bool oracle=true;var rng=new Random(17731);
        for(byte width=1;width<=2;width++)for(int trial=0;trial<30;trial++) {
            const int n=64;var fft=new RawFftAnalyzerV2(n);var raw=new byte[n*width];var values=new double[n];
            for(int j=0;j<n;j++){short v=(short)rng.Next(width==1?-128:-32768,width==1?128:32768);values[j]=v;if(width==1)raw[j]=unchecked((byte)v);else BinaryPrimitives.WriteInt16LittleEndian(raw.AsSpan(2*j,2),v);}
            int peak;double hz;oracle &= fft.TryAnalyzePlane(raw,width,4096,1,out peak,out hz);
            for(int k=0;k<=n/2;k++) {double re=0,im=0;for(int j=0;j<n;j++){double a=2*Math.PI*j*k/n;re+=values[j]*Math.Cos(a);im-=values[j]*Math.Sin(a);}
                double want=Math.Sqrt(re*re+im*im)*(k==0 || k==n/2?1.0/n:2.0/n);oracle &= Math.Abs(fft.Magnitudes[k]-want)<1e-7;}
            oracle &= !fft.TryAnalyzePlane(raw,0,4096,1,out peak,out hz) && !fft.TryAnalyzePlane(raw,width,0,1,out peak,out hz) && !fft.TryAnalyzePlane(raw.AsSpan(0,raw.Length-1),width,4096,1,out peak,out hz);
        }
        Check("raw planar FFT magnitudes agree with independent DFT for signed int8/int16",oracle);
        {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(5,1,512,1024,1),1,0,g,0);var fft=new RawStreamingFftV2(desc,2,16,0);
            object gate=typeof(RawStreamingFftV2).GetField("_gate",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(fft);
            using(var entered=new ManualResetEvent(false)) using(var release=new ManualResetEvent(false)) {
                var task=Task.Run(()=>{lock(gate){entered.Set();release.WaitOne();}});bool locked=entered.WaitOne(3000);RawStreamingFftSnapshotV2 snap;
                bool busy=!fft.TryCopy(new double[9],out snap) && !snap.Ready;release.Set();bool done=task.Wait(3000);
                Check("independent FFT snapshot is nonblocking when worker is busy",locked && busy && done && fft.TryCopy(new double[9],out snap));
            }
        }
        using(var source=new PacedPeriodicFrameSourceV2(8192,128,1,8192,2)) {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,328,8192,1),1,0,0,0);
            using(var session=RawAcquisitionSessionV2.FromSource(source,desc,8,256,source.Stop)) {
                var fft=new RawStreamingFftV2(desc,0,1024,50);var worker=session.AddConsumer(fft,RawConsumerModeV2.Sequential);session.Start();
                bool ended=SpinWait.SpinUntil(()=>session.State!=RawSessionStateV2.Running,5000);bool stopped=session.StopAndDrain(5000);RawStreamingFftSnapshotV2 snap;
                bool ok=fft.TryCopy(new double[513],out snap) && snap.Ready && snap.LastEnd==8192 && snap.Transforms>0 && snap.Unavailable==0 && snap.SkippedPrefix==0;
                Check("independent sequential FFT worker participates in bounded session drain",ended && stopped && ok && worker.Failure==null && session.Failure==null);
            }
        }
    }
    private static void StreamingFftIsolationTest()
    {
        using(var source=new PacedPeriodicFrameSourceV2(4096,128,1,4096,2)) using(var archive=new MemoryStream()) {
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,328,4096,1),1,0,0,0);
            using(var session=RawAcquisitionSessionV2.FromSource(source,desc,8,256,source.Stop)) {
                var fft=new RawStreamingFftV2(desc,0,1024,50);var worker=session.AddConsumer(fft,RawConsumerModeV2.Sequential);
                var recorder=session.AddRecorder(archive,16);
                object gate=typeof(RawStreamingFftV2).GetField("_gate",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(fft);
                using(var entered=new ManualResetEvent(false)) using(var release=new ManualResetEvent(false)) {
                    var blocker=Task.Run(()=>{lock(gate){entered.Set();release.WaitOne();}});bool locked=entered.WaitOne(3000);
                    bool ended=false,recorded=false,drainBlocked=false;
                    try {
                        session.Start();ended=SpinWait.SpinUntil(()=>session.State==RawSessionStateV2.SourceEnded,6000);
                        recorded=SpinWait.SpinUntil(()=>recorder.GetSnapshot().WrittenData==4096,3000);
                        drainBlocked=!session.StopAndDrain(25);
                    } finally {release.Set();}
                    bool unblocked=blocker.Wait(3000),drained=session.StopAndDrain(5000);if(drained)session.FinishRecorders();
                    RawStreamingFftSnapshotV2 snap;bool got=fft.TryCopy(new double[513],out snap);int count=0;bool file=true;
                    using(var input=new MemoryStream(archive.ToArray())) {
                        var reader=new RawRecordingReaderV2(input,328);FrameV2 f;ReadOnlyMemory<byte> payload;RawRecordingMissingV2 missing;
                        while(reader.ReadNext(out f,out payload,out missing)) {count++;file &= missing.Start==missing.End && f.FirstSample==(ulong)((count-1)*128);}
                        file &= reader.Ended && reader.Tail.Start==4096 && reader.Tail.End==4096;
                    }
                    var rs=recorder.GetSnapshot();
                    Check("stalled FFT worker does not stall paced ingest or independent recorder; its skipped grid is explicit",
                        locked && ended && recorded && drainBlocked && unblocked && drained && got && snap.GridConserved && snap.Unavailable>0 && worker.Failure==null && session.Failure==null &&
                        rs.WrittenData==4096 && rs.DroppedData==0 && rs.Unavailable==0 && file && count==32);
                }
            }
        }
    }
    private static void ConfigurableTriggerTests()
    {
        const ulong origin=9007199254741123UL;
        int[] pattern={-10,-4,1,4,-5,1,5,5,1,-1,2,-6,3,4,-5,1,2,3,4,5,-1,-5,0,0};
        bool all=true;
        for(byte width=1;width<=2;width++)
        {
            const int per=12;int capacity=per*3*width;
            var desc=new FrameSessionDescriptorV2(new FrameRequestV2(7,width,(uint)(72+capacity),1024,1),1,0,origin,0);
            using(var store=new RawSegmentStoreV2(3,capacity)) {
                for(int seq=0;seq<2;seq++) {
                    byte[] packet=Packet((ulong)seq,origin+(ulong)(seq*per),per,mask:7,bytes:width,num:1024);
                    for(int ch=0;ch<3;ch++)for(int i=0;i<per;i++) {
                        short value=(short)(ch==2?pattern[seq*per+i]:ch==0?-10:0);
                        if(width==1)packet[72+ch*per+i]=unchecked((byte)value);
                        else BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(72+(ch*per+i)*2,2),value);
                    }
                    FrameV2 f;ReadOnlyMemory<byte> payload;FrameV2.TryParseFrame(packet,packet.Length,out f,out payload);
                    all &= store.TryPublish(f,default(FrameContinuityResult),payload.Span)==SegmentPublishResult.Published;
                }
                var w=new RawSampleWindowV2(store,desc,7,24);ulong edge;
                all &= w.TryRead(0,1,origin,origin+24);
                all &= RawEdgeTriggerV2.TryFindLatest(w,2,0,5,RawTriggerDirectionV2.Rising,out edge) && edge==origin+15;
                all &= RawEdgeTriggerV2.TryFindLatest(w,2,0,5,RawTriggerDirectionV2.Falling,out edge) && edge==origin+20;
                all &= RawEdgeTriggerV2.TryFindLatest(w,2,0,0,RawTriggerDirectionV2.Rising,out edge) && edge==origin+22;
                all &= RawEdgeTriggerV2.TryFindLatest(w,2,0,0,RawTriggerDirectionV2.Falling,out edge) && edge==origin+20;
                all &= !RawEdgeTriggerV2.TryFindLatest(w,1,0,0,RawTriggerDirectionV2.Rising,out edge) && edge==0;
                all &= !RawEdgeTriggerV2.TryFindLatest(w,2,0,-1,RawTriggerDirectionV2.Rising,out edge) && edge==0;
                all &= !RawEdgeTriggerV2.TryFindLatest(w,2,int.MaxValue,int.MaxValue,RawTriggerDirectionV2.Rising,out edge) && edge==0;
                all &= !RawEdgeTriggerV2.TryFindLatest(w,2,0,0,(RawTriggerDirectionV2)9,out edge) && edge==0;
                all &= !RawEdgeTriggerV2.TryFindLatest(w,3,0,0,RawTriggerDirectionV2.Rising,out edge) && edge==0;
                int max=width==1?127:32767;
                all &= !RawEdgeTriggerV2.TryFindLatest(w,2,max,1,RawTriggerDirectionV2.Rising,out edge) && edge==0;
                // A valid threshold crossing at index 12 has not reached the
                // confirmation boundary before the shortened window ends.
                all &= w.TryRead(0,1,origin+11,origin+14) && !RawEdgeTriggerV2.TryFindLatest(w,2,0,5,RawTriggerDirectionV2.Rising,out edge) && edge==0;
            }
        }
        Check("configurable trigger handles hysteresis, glitches, plateaus, channels, both slopes and large G",all);
        bool fuzz=true;var random=new Random(139);
        for(byte width=1;width<=2;width++) {
            const int per=48;var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,width,(uint)(72+per*2*width),1024,1),1,0,origin,0);
            using(var store=new RawSegmentStoreV2(2,per*2*width)) {
                var w=new RawSampleWindowV2(store,desc,3,per);var values=new int[per];
                for(ulong seq=0;seq<128;seq++) {
                    ulong first=origin+seq*per;byte[] bytes=Packet(seq,first,per,bytes:width,num:1024);int level=random.Next(-100,101);
                    for(int i=0;i<per;i++) {
                        values[i]=random.Next(-128,128);
                        if(width==1)bytes[72+per+i]=unchecked((byte)values[i]);
                        else BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(72+(per+i)*2,2),(short)values[i]);
                    }
                    FrameV2 f;ReadOnlyMemory<byte> payload;FrameV2.TryParseFrame(bytes,bytes.Length,out f,out payload);
                    fuzz &= store.TryPublish(f,default(FrameContinuityResult),payload.Span)==SegmentPublishResult.Published && w.TryRead(seq,seq,first,first+per);
                    foreach(var direction in new[]{RawTriggerDirectionV2.Rising,RawTriggerDirectionV2.Falling}) {
                        int expected=-1;for(int i=1;i<per;i++)if(direction==RawTriggerDirectionV2.Rising ? values[i-1]<level && values[i]>=level : values[i-1]>level && values[i]<=level)expected=i;
                        ulong found;bool has=RawEdgeTriggerV2.TryFindLatest(w,1,level,0,direction,out found);
                        fuzz &= has==(expected>=0) && (!has || found==first+(ulong)expected);
                    }
                }
            }
        }
        Check("zero-hysteresis trigger agrees with adjacent-edge oracle for randomized int8/int16",fuzz);

        {
            const int per=4;var desc=new FrameSessionDescriptorV2(new FrameRequestV2(3,1,80,1024,1),1,0,origin,0);
            using(var store=new RawSegmentStoreV2(3,8)) {
                FrameV2 f;ReadOnlyMemory<byte> p;
                for(ulong i=0;i<3;i++) {var b=Packet(i,origin+i*per,per,flags:(byte)(i==1?1:0),num:1024);FrameV2.TryParseFrame(b,80,out f,out p);store.TryPublish(f,default(FrameContinuityResult),p.Span);}
                var w=new RawSampleWindowV2(store,desc,3,12);ulong edge;
                bool unavailable=!w.TryRead(0,2,origin,origin+12) && !RawEdgeTriggerV2.TryFindLatest(w,0,0,0,RawTriggerDirectionV2.Rising,out edge);
                Check("configurable trigger fails closed across explicit gaps",unavailable);
            }
        }
    }
    private static void RawCycleTests()
    {
        const int per=256,n=1024;bool good=true,xyGood=true;
        for(byte width=1;width<=2;width++)
        {
            var request=new FrameRequestV2(3,width,(uint)(72+per*2*width),1024,1);
            var descriptor=new FrameSessionDescriptorV2(request,1,0,0,0);var ledger=descriptor.CreateLedger();
            using(var store=new RawSegmentStoreV2(4,per*2*width))
            {
                FrameV2 f;ReadOnlyMemory<byte> payload;FrameContinuityResult c;
                for(int seq=0;seq<4;seq++) {
                    var b=Packet((ulong)seq,(ulong)(seq*per),per,bytes:width,num:1024);
                    for(int i=0;i<per;i++) {
                        short value=(short)(((seq*per+i)%128)<32?100:-100);
                        if(width==1){b[72+i]=unchecked((byte)value);b[72+per+i]=50;}
                        else {BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(72+i*2,2),value);BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(72+(per+i)*2,2),50);}
                    }
                    FrameV2.TryParseFrame(b,b.Length,out f,out payload);ledger.TryAccept(f,out c);store.TryPublish(f,c,payload.Span);
                }
                var w=new RawSampleWindowV2(store,descriptor,3,n);RawCycleMeasurementV2 m;
                good=good && w.TryRead(0,3,0,n) && RawSignalAnalysisV2.TryMeasure(w,0,0,out m) && m.CompleteCycles==6 && Math.Abs(m.FrequencyHz-8)<1e-10 && Math.Abs(m.DutyPercent-25)<1e-10;
                good=good && RawSignalAnalysisV2.TryMeasure(w,1,0,out m) && m.CompleteCycles==0 && double.IsNaN(m.FrequencyHz) && double.IsNaN(m.DutyPercent);
                var x=new double[n];var y=new double[n];
                xyGood=xyGood && RawXyProjectionV2.TryBuild(w,0,1,32,x,y);
                for(int i=0;i<n;i++) if(x[i]!=((i%128)<32?100.0/32:-100.0/32) || y[i]!=50.0/32){xyGood=false;break;}
                xyGood=xyGood && RawXyProjectionV2.TryBuild(w,0,1,64,1.5,16,-2,x,y);
                for(int i=0;i<n;i++) if(x[i]!=((i%128)<32?100.0/64:-100.0/64)+1.5 || y[i]!=50.0/16-2){xyGood=false;break;}
                xyGood=xyGood && !RawXyProjectionV2.TryBuild(w,0,1,64,double.NaN,16,0,x,y) && !RawXyProjectionV2.TryBuild(w,0,1,64,0,double.Epsilon,0,x,y);
                xyGood=xyGood && !RawXyProjectionV2.TryBuild(w,0,1,0,x,y) && !RawXyProjectionV2.TryBuild(w,0,1,double.Epsilon,x,y) && !RawXyProjectionV2.TryBuild(w,0,0,32,x,y) && !RawXyProjectionV2.TryBuild(w,0,1,32,x,x);
                good=good && !RawSignalAnalysisV2.TryMeasure(w,1,double.NaN,out m) && !w.TryRead(0,3,0,n+1) && !RawSignalAnalysisV2.TryMeasure(w,0,0,out m);
            }
        }
        Check("raw frequency/duty uses complete contiguous threshold cycles for int8/int16",good);
        Check("synchronized raw XY projection preserves both signed channel codes",xyGood);
    }
    private static void PhaseAndNumericCursorTests()
    {
        const int per=256,n=1024;const ulong origin=9007199254741123UL;
        bool phase=true,cursor=true,gaps=true,math=true;
        for(byte width=1;width<=2;width++)
        foreach(int delay in new[]{0,32,-32,64,1000,1001,1002})
        {
            var request=new FrameRequestV2(3,width,(uint)(72+per*2*width),1024,1);
            var descriptor=new FrameSessionDescriptorV2(request,1,0,origin,0);var ledger=descriptor.CreateLedger();
            using(var store=new RawSegmentStoreV2(4,per*2*width))
            {
                FrameV2 f;ReadOnlyMemory<byte> payload;FrameContinuityResult c;
                for(int seq=0;seq<4;seq++) {
                    var b=Packet((ulong)seq,origin+(ulong)(seq*per),per,bytes:width,num:1024);
                    for(int i=0;i<per;i++) {
                        int g=seq*per+i,amp=width==1?100:30000;short x=(short)(g%128<32?amp:-amp);
                        short y=(short)(delay==1000?0:(delay==1001 ? (g%96<32?amp:-amp) : (delay==1002 ? ((g%256<32 || (g%256>=100 && g%256<132))?amp:-amp) : ((((g-delay)%128+128)%128)<32?amp:-amp))));
                        if(width==1){b[72+i]=unchecked((byte)x);b[72+per+i]=unchecked((byte)y);}
                        else {BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(72+i*2,2),x);BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(72+(per+i)*2,2),y);}
                    }
                    phase=phase && FrameV2.TryParseFrame(b,b.Length,out f,out payload) && ledger.TryAccept(f,out c) && store.TryPublish(f,c,payload.Span)==SegmentPublishResult.Published;
                }
                var w=new RawSampleWindowV2(store,descriptor,3,n);double degrees;
                phase=phase && w.TryRead(0,3,origin,origin+n);
                bool found=RawPhaseAnalysisV2.TryMeasure(w,0,1,0,out degrees);
                double expected=delay==64?-180:delay*360.0/128;
                phase=phase && (delay>=1000 ? !found && double.IsNaN(degrees) : found && Math.Abs(degrees-expected)<1e-9);
                ulong edge;bool triggered=RawEdgeTriggerV2.TryFindLatest(w,0,0,out edge);
                phase=phase && triggered && edge==origin+896 && !RawEdgeTriggerV2.TryFindLatest(w,0,double.NaN,out edge) && edge==0;
                if(delay==1000)phase=phase && !RawEdgeTriggerV2.TryFindLatest(w,1,0,out edge);
                phase=phase && !RawPhaseAnalysisV2.TryMeasure(w,0,0,0,out degrees) && !RawPhaseAnalysisV2.TryMeasure(w,0,1,double.NaN,out degrees);
                double[] xs=new double[n],ys=new double[n];int amp2=width==1?100:30000;
                foreach(var op in new[]{RawMathOperationV2.Add,RawMathOperationV2.Subtract}) {
                    math=math && RawMathProjectionV2.TryBuild(w,origin-3,op,32,xs,ys);
                    for(int i=0;i<n;i++) {
                        int x=i%128<32?amp2:-amp2;
                        int y=delay==1000?0:(delay==1001 ? (i%96<32?amp2:-amp2) : (delay==1002 ? ((i%256<32 || (i%256>=100 && i%256<132))?amp2:-amp2) : ((((i-delay)%128+128)%128)<32?amp2:-amp2)));
                        if(xs[i]!=(i+3)/1024.0 || ys[i]!=(op==RawMathOperationV2.Add?x+y:x-y)/32.0){math=false;break;}
                    }
                }
                math=math && !RawMathProjectionV2.TryBuild(w,origin+1,RawMathOperationV2.Add,32,xs,ys) &&
                    !RawMathProjectionV2.TryBuild(w,origin,RawMathOperationV2.Add,double.Epsilon,xs,ys) &&
                    !RawMathProjectionV2.TryBuild(w,origin,RawMathOperationV2.Add,32,xs,xs);
                RawCursorResultV2 r;
                int ya=delay==1000?0:(delay==1001 || delay==1002?amp2:((((4-delay)%128+128)%128)<32?amp2:-amp2));
                int yb=delay==1000?0:(delay==1001?(259%96<32?amp2:-amp2):(delay==1002?amp2:((((259-delay)%128+128)%128)<32?amp2:-amp2)));
                cursor=cursor && RawCursorReadoutV2.TryRead(w,0,3,origin+4,origin+259,out r) && r.A==origin+4 && r.B==origin+259 && r.A0==amp2 && r.A1==ya && r.B0==amp2 && r.B1==yb && Math.Abs(r.DeltaSeconds-255.0/1024)<1e-15;
                cursor=cursor && !RawCursorReadoutV2.TryRead(w,0,3,origin+259,origin+4,out r) && !RawCursorReadoutV2.TryRead(w,0,3,origin+1,ulong.MaxValue,out r) && r.A==0;
            }
        }
        {
            var req=new FrameRequestV2(3,1,584,1024,1);var desc=new FrameSessionDescriptorV2(req,1,0,origin,0);var ledger=desc.CreateLedger();
            using(var store=new RawSegmentStoreV2(3,512)) {
                FrameV2 f;ReadOnlyMemory<byte> p;FrameContinuityResult c;
                for(int i=0;i<3;i++) {var b=Packet((ulong)i,origin+(ulong)(i*256),256,bytes:1,flags:(byte)(i==1?1:0),num:1024);
                    gaps=gaps && FrameV2.TryParseFrame(b,584,out f,out p) && ledger.TryAccept(f,out c) && store.TryPublish(f,c,p.Span)==SegmentPublishResult.Published;}
                var w=new RawSampleWindowV2(store,desc,3,768);RawCursorResultV2 r;
                ulong edge;
                gaps=gaps && RawCursorReadoutV2.TryRead(w,0,2,origin+4,origin+520,out r) && !RawCursorReadoutV2.TryRead(w,0,2,origin+4,origin+300,out r) && !w.TryRead(0,2,origin,origin+768) && !RawEdgeTriggerV2.TryFindLatest(w,0,0,out edge);
            }
        }
        Check("phase/trigger use synchronized rising edges, wrap and reject DC/mismatched/unstable cycles (int8/int16, large G)",phase);
        Check("aligned raw math projection preserves large G, arithmetic and time (int8/int16)",math);
        Check("numeric cursors preserve large integer G and endpoint codes (int8/int16)",cursor);
        Check("numeric cursors reject gapped endpoints without claiming intermediate continuity",gaps);
    }
    private static void MultichannelPeriodicSourceTests()
    {
        bool good=true;
        foreach(int channels in new[]{1,2,3,5,32}) for(byte width=1;width<=2;width++) foreach(uint frameSize in new uint[]{7,512})
        using(var source=new PacedPeriodicFrameSourceV2(1153,frameSize,width,10000000,channels))
        {
            ulong g=0;FrameV2 frame;ReadOnlyMemory<byte> payload,plane;uint mask=channels==32?uint.MaxValue:(1u<<channels)-1;
            while(source.ReadNext(out frame,out payload))
            {
                good=good && frame.FirstSample==g && frame.ChannelMask==mask && payload.Length==(int)(frame.Count*(uint)channels*width);
                for(int ch=0;ch<channels;ch++) {
                    if(!frame.TryGetPlane(payload,ch,out plane)){good=false;break;}
                    for(int i=0;i<frame.Count;i++) {
                        int phase=(int)((g+(ulong)i+(ulong)(ch*128+(ch/4)*17))%512);
                        int triangular=phase<256?phase:511-phase;short expected=(short)((triangular*240/255-120)*(width==1?1:240));
                        short actual=width==1?unchecked((sbyte)plane.Span[i]):BinaryPrimitives.ReadInt16LittleEndian(plane.Span.Slice(i*2,2));
                        if(actual!=expected){good=false;break;}
                    }
                }
                g+=frame.Count;
            }
            good=good && g==1153;
        }
        bool invalid0=false,invalid33=false;
        try {new PacedPeriodicFrameSourceV2(1,1,1,1,0);}catch(ArgumentException){invalid0=true;}
        try {new PacedPeriodicFrameSourceV2(1,1,1,1,33);}catch(ArgumentException){invalid33=true;}
        Check("periodic source preserves 1/2/3/5/32 aligned planes, short frames and compact tails for both widths",good && invalid0 && invalid33);
    }
    private static void PeriodicSourceTests()
    {
        bool ok=true;
        for(byte width=1;width<=2;width++)
        using(var source=new PacedPeriodicFrameSourceV2(2UL*512+137,512,width,10000000))
        {
            FrameV2 f;ReadOnlyMemory<byte> p,plane;ulong g=0;int frames=0;
            while(source.ReadNext(out f,out p))
            {
                ok=ok && f.Sequence==(ulong)frames && f.FirstSample==g && f.ChannelMask==3 && f.BytesPerSample==width;
                for(int ch=0;ch<2;ch++)
                {
                    if(!f.TryGetPlane(p,ch,out plane)){ok=false;break;}
                    for(int i=0;i<f.Count;i++)
                    {
                        short value=width==1?unchecked((sbyte)plane.Span[i]):BinaryPrimitives.ReadInt16LittleEndian(plane.Span.Slice(i*2,2));
                        if(value!=PacedPeriodicFrameSourceV2.ExpectedCode(g+(ulong)i,ch,width)){ok=false;break;}
                    }
                }
                g+=f.Count;frames++;
            }
            ok=ok && frames==3 && g==2UL*512+137;
        }
        for(byte width=1;width<=2;width++)
        using(var source=new PacedPeriodicFrameSourceV2(1025,7,width,10000000))
        {
            FrameV2 f;ReadOnlyMemory<byte> p,plane;ulong g=0;
            while(source.ReadNext(out f,out p))
            {
                ok=ok && f.FirstSample==g;
                for(int ch=0;ch<2;ch++)
                {
                    if(!f.TryGetPlane(p,ch,out plane)){ok=false;break;}
                    for(int i=0;i<f.Count;i++)
                    {
                        short value=width==1?unchecked((sbyte)plane.Span[i]):BinaryPrimitives.ReadInt16LittleEndian(plane.Span.Slice(i*2,2));
                        if(value!=PacedPeriodicFrameSourceV2.ExpectedCode(g+(ulong)i,ch,width)){ok=false;break;}
                    }
                }
                g+=f.Count;
            }
            ok=ok && g==1025;
        }
        using(var source=new PacedPeriodicFrameSourceV2(1024,512,1,1))
        {
            FrameV2 f;ReadOnlyMemory<byte> p;source.ReadNext(out f,out p);
            var thread=new Thread(()=>{FrameV2 x;ReadOnlyMemory<byte> y;source.ReadNext(out x,out y);});thread.Start();Thread.Sleep(20);
            bool blocked=thread.IsAlive;source.Stop();ok=ok && blocked && thread.Join(1000);
        }
        using(var source=new PacedPeriodicFrameSourceV2(100000,512,1,100000))
        {
            FrameV2 f;ReadOnlyMemory<byte> p;source.ReadNext(out f,out p);Thread.Sleep(50);
            ok=ok && source.PaceDebtSamples>500;
        }
        Check("periodic render-load source preserves grouped frames, both widths, tail and interrupt",ok);
    }
    private static void HistoryWindowTests()
    {
        ulong first,end,origin=(1UL<<60)+123;
        bool ok=RawHistoryWindowV2.TrySelect(origin,origin+1000,300,200,out first,out end) && first==origin+500 && end==origin+700;
        ok=ok && RawHistoryWindowV2.TrySelect(origin,origin+1000,900,200,out first,out end) && first==origin && end==origin+100;
        ok=ok && !RawHistoryWindowV2.TrySelect(origin,origin+1000,1000,200,out first,out end) && first==0 && end==0;
        ok=ok && !RawHistoryWindowV2.TrySelect(origin,origin+1000,0,(ulong)int.MaxValue+1,out first,out end);
        ok=ok && RawHistoryWindowV2.TrySelect(ulong.MaxValue-100,ulong.MaxValue,1,20,out first,out end) && first==ulong.MaxValue-21 && end==ulong.MaxValue-1;
        Check("history navigation remains integer-exact and rejects evicted windows",ok);
        bool frozen=RawHistoryWindowV2.TrySelectFrozen(origin,origin+1000,origin+200,origin+1500,100,300,out first,out end) && first==origin+600 && end==origin+900;
        frozen &= !RawHistoryWindowV2.TrySelectFrozen(origin,origin+1000,origin+601,origin+1500,100,300,out first,out end) && first==0 && end==0;
        frozen &= RawHistoryWindowV2.TrySelectFrozen(origin,origin+1000,origin,origin+1000,900,200,out first,out end) && first==origin && end==origin+100;
        frozen &= !RawHistoryWindowV2.TrySelectFrozen(origin,origin+1000,origin,origin+999,0,100,out first,out end);
        frozen &= !RawHistoryWindowV2.TrySelectFrozen(origin,origin+1000,origin+1001,origin+1500,0,100,out first,out end);
        frozen &= RawHistoryWindowV2.TrySelectFrozen(ulong.MaxValue-100,ulong.MaxValue,ulong.MaxValue-100,ulong.MaxValue,1,20,out first,out end) && first==ulong.MaxValue-21 && end==ulong.MaxValue-1;
        Check("frozen viewport keeps integer anchor and refuses expired or regressed history",frozen);
    }
    private static void SampleWindowFftTests()
    {
        const int n=1024,per=256,bin=17;var request=new FrameRequestV2(3,2,per*4+72,1024,1);
        var descriptor=new FrameSessionDescriptorV2(request,1,0,0,0);var ledger=descriptor.CreateLedger();
        using(var store=new RawSegmentStoreV2(4,per*4)) {
            FrameV2 f;ReadOnlyMemory<byte> p;FrameContinuityResult c;
            for(int seq=0;seq<4;seq++) {
                byte[] bytes=Packet((ulong)seq,(ulong)(seq*per),per,bytes:2,num:1024);
                for(int ch=0;ch<2;ch++)for(int i=0;i<per;i++) {
                    int g=seq*per+i;short value=(short)Math.Round((ch==0?10000:5000)*Math.Sin(2*Math.PI*bin*g/n));
                    BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(72+(ch*per+i)*2,2),value);
                }
                FrameV2.TryParseFrame(bytes,per*4+72,out f,out p);ledger.TryAccept(f,out c);store.TryPublish(f,c,p.Span);
            }
            var w=new RawSampleWindowV2(store,descriptor,2,n);bool read=w.TryRead(0,3,0,n);var fft=new RawFftAnalyzerV2(n);int peak;double hz;
            bool analyzed=fft.TryAnalyze(w,0,out peak,out hz);
            Check("raw 16-bit FFT consumes exact multi-frame selected plane",read && analyzed && w.GetChannel(0)==1 && peak==bin && Math.Abs(hz-17)<1e-9 && Math.Abs(fft.Magnitudes[bin]-5000)<1);
            var partial=new RawSampleWindowV2(store,descriptor,3,300);bool ok=partial.TryRead(0,3,100,400);
            for(int ch=0;ch<2 && ok;ch++)for(int i=0;i<300;i++) {
                int g=100+i;short value=(short)Math.Round((ch==0?10000:5000)*Math.Sin(2*Math.PI*bin*g/n));
                if(BinaryPrimitives.ReadInt16LittleEndian(partial.GetPlane(ch).Slice(i*2,2))!=value){ok=false;break;}
            }
            Check("bounded raw window copies aligned planes across frame boundaries",ok && partial.First==100 && partial.Count==300);
            Check("oversized window invalidates old result",!partial.TryRead(0,3,0,301) && partial.Count==0 && partial.GetPlane(0).IsEmpty);
            var newer=Packet(4,1024,per,bytes:2,num:1024);FrameV2.TryParseFrame(newer,per*4+72,out f,out p);ledger.TryAccept(f,out c);store.TryPublish(f,c,p.Span);
            Check("eviction rejects incomplete FFT input",!w.TryRead(0,3,0,n) && w.Count==0 && !fft.TryAnalyze(w,0,out peak,out hz));
            var latest=Packet(5,1280,per,bytes:2,num:1024);FrameV2.TryParseFrame(latest,per*4+72,out f,out p);ledger.TryAccept(f,out c);store.TryPublish(f,c,p.Span);
            var retainedWindow=new RawSampleWindowV2(store,descriptor,3,32);
            Check("raw window ignores eviction strictly before requested samples",retainedWindow.TryRead(1,4,1024,1056) && retainedWindow.First==1024 && retainedWindow.Count==32);
        }
        using(var store=new RawSegmentStoreV2(4,per*2)) {
            var req8=new FrameRequestV2(3,1,per*2+72,1024,1);var desc8=new FrameSessionDescriptorV2(req8,1,0,0,0);var ledger8=desc8.CreateLedger();
            FrameV2 f;ReadOnlyMemory<byte> p;FrameContinuityResult c;
            for(int seq=0;seq<4;seq++) {
                byte[] b=Packet((ulong)seq,(ulong)(seq*per),per,num:1024);
                for(int i=0;i<per;i++){int g=seq*per+i;b[72+i]=unchecked((byte)(sbyte)((g%2==0)?-100:100));b[72+per+i]=0;}
                FrameV2.TryParseFrame(b,per*2+72,out f,out p);ledger8.TryAccept(f,out c);store.TryPublish(f,c,p.Span);
            }
            var w8=new RawSampleWindowV2(store,desc8,3,n);var fft8=new RawFftAnalyzerV2(n);int peak;double hz;
            bool read=w8.TryRead(0,3,0,n);
            Check("int8 signed Nyquist FFT uses endpoint normalization",read && fft8.TryAnalyze(w8,0,out peak,out hz) && peak==n/2 && hz==512 && Math.Abs(fft8.Magnitudes[peak]-100)<1e-9);
            Check("constant-zero signal does not invent a peak frequency",fft8.TryAnalyze(w8,1,out peak,out hz) && peak==0 && double.IsNaN(hz));
        }
        using(var store=new RawSegmentStoreV2(4,per*4)) {
            FrameV2 f;ReadOnlyMemory<byte> p;FrameContinuityResult c;var gap=Packet(0,0,256,bytes:2,flags:1,num:1024);
            FrameV2.TryParseFrame(gap,per*4+72,out f,out p);descriptor.CreateLedger().TryAccept(f,out c);store.TryPublish(f,c,p.Span);
            var w=new RawSampleWindowV2(store,descriptor,3,512);
            Check("explicit gap never becomes zero-filled analysis input",!w.TryRead(0,0,0,256) && w.Count==0);
        }
    }
    private static int Main(string[] args)
    {
        CodecTests(); LedgerTests(); PropertyTests(); StreamTests(); SegmentTests(); ReducerTests(); EnvelopeIndexTests(); CursorTests(); PipelineTests(); SyntheticSourceTests(); DirectPipelineTests(); IngressTests(); LoopbackTest(); DirectLoopbackTest(); NegotiationTests(); RecorderTests(); RecorderOwnedTransferTests(); WindowQueryTests(); DetachedConsumerTests(); SequentialRecoveryTests(); ConsumerIsolationProgressTests(); ConsumerProgressTests(); OldestScanBusyTests(); SessionRunnerTests(); DisplayFrameTests(); DatagramSourceTests(); UdpLoopbackTests(); RawRenderTimingTests(); CapacityTests(); AcquisitionSessionTests(); PersistentReductionTests(); ParallelReductionTests(); ConcurrentReducedStoreTests(); BufferTransferTests(); OwnedBufferAllocationTests(); ThreeChannelCounterPipelineTests(); PacedSourceTests(); TcpComposedSessionTests(); LiveLedgerTests(); RecordingSourceTests(); RecordingPlaybackTests(); RecordingSeekTests(); ProtectedRetentionTests(); ShadowVerifierTests(); SourceMaximumTests(); Reduction16Tests(); SampleWindowFftTests(); HistoryWindowTests(); PeriodicSourceTests(); MultichannelPeriodicSourceTests(); ConfigurableTriggerTests(); StreamingTriggerTests(); StreamingFftTests(); StreamingFftIsolationTest(); RawCycleTests(); PhaseAndNumericCursorTests();
        if (args.Length > 0)
        {
            FrameV2 frame; ReadOnlyMemory<byte> payload, plane;
            byte[] fixture = File.ReadAllBytes(args[0]);
            Check("portable C firmware encoder interoperates with C# reader",
                FrameV2.TryParseFrame(fixture, 1024, out frame, out payload)
                && frame.StreamId == 0x1020304050607080UL && frame.Sequence == 7
                && frame.FirstSample == 1234567890123UL && frame.RateEpoch == 2
                && frame.ChannelMask == 0x80000005u && frame.BytesPerSample == 2
                && frame.TryGetPlane(payload, 31, out plane) && plane.Span[0] == 17);
        }
        if (args.Length > 1)
        {
            byte[] wire=File.ReadAllBytes(args[1]); var ledger=new FrameContinuityV2(1,3,1,0,0); FrameContinuityResult result;
            using(var store=new RawSegmentStoreV2(4,64))
            {
                var pipeline=new DirectFrameStreamPipelineV2(new FragmentStream(wire,3),store,ledger);
                bool ok=pipeline.Step(out result)==RawPipelineStepV2.Published
                    && pipeline.Step(out result)==RawPipelineStepV2.Published && result.ExplicitGapCount==2
                    && pipeline.Step(out result)==RawPipelineStepV2.Published
                    && pipeline.Step(out result)==RawPipelineStepV2.SourceEnded;
                var visitor=new ContinuityVisitor();
                Check("portable C scatter/gather transmitter interoperates with direct C# stream pipeline",ok && ledger.NextSample==8
                    && ledger.DataSamples==6 && ledger.ExplicitGapSamples==2 && store.TryVisit(1,visitor)==SegmentReadResult.Read && visitor.Frame.IsGap);
            }
        }
        if(args.Length>2)
        {
            var request=new FrameRequestV2(3,1,1024,3000000,1); FrameSessionDescriptorV2 d;
            Check("portable C negotiation response matches host codec",FrameNegotiationV2.TryReadResponse(File.ReadAllBytes(args[2]),request,out d)
                && d.StreamId==1 && d.FirstSequence==0 && d.FirstSample==0 && d.RateEpoch==0);
        }
        if(args.Length>3)
        {
            var request=new FrameRequestV2(3,1,1024,3000000,1);byte[] bytes=File.ReadAllBytes(args[3]);FrameSessionDescriptorV2 d;
            bool ok=bytes.Length>=72 && FrameNegotiationV2.TryReadResponse(new ReadOnlySpan<byte>(bytes,0,72),request,out d);
            if(ok) {
                FrameNegotiationV2.TryReadResponse(new ReadOnlySpan<byte>(bytes,0,72),request,out d);
                using(var store=new RawSegmentStoreV2(2,128)) using(var stream=new MemoryStream(bytes,72,bytes.Length-72)) {
                    var pipeline=new DirectFrameStreamPipelineV2(stream,store,d.CreateLedger(),1024);FrameContinuityResult c;
                    ok=pipeline.Step(out c)==RawPipelineStepV2.Published && pipeline.Step(out c)==RawPipelineStepV2.SourceEnded;
                    var visitor=new ContinuityVisitor();ok &= store.TryVisit(0,visitor)==SegmentReadResult.Read && visitor.Frame.Count==4;
                }
            }
            Check("C negotiated session response and raw frame interoperate with host",ok);
        }
        if(args.Length>4)
        {
            byte[] bytes=File.ReadAllBytes(args[4]);var request=new FrameRequestV2(3,1,1024,3000000,1);FrameSessionDescriptorV2 d;
            bool ok=bytes.Length==152 && FrameNegotiationV2.TryReadResponse(new ReadOnlySpan<byte>(bytes,0,72),request,out d);
            if(ok) {
                FrameV2 frame;ReadOnlyMemory<byte> payload,plane;
                ok=FrameV2.TryParseFrame(new ReadOnlyMemory<byte>(bytes,72,80),1024,out frame,out payload) && frame.Sequence==0
                    && frame.TryGetPlane(payload,0,out plane) && plane.Span[0]==1 && frame.TryGetPlane(payload,1,out plane) && plane.Span[0]==5;
            }
            Check("fake-lwIP C adapter wire matches EN2N/ENF2 host",ok);
        }
        Console.WriteLine("RESULT " + passed + " passed / " + failed + " failed; synthetic only, no hardware or throughput claim");
        return failed == 0 ? 0 : 1;
    }
}
