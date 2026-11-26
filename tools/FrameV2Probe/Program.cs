using System;
using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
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
        public override int Read(byte[] b, int off, int count)
        { int n = Math.Min(Math.Min(count, maximum), data.Length-offset); Array.Copy(data, offset, b, off, n); offset += n; return n; }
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
    private static int Main(string[] args)
    {
        CodecTests(); LedgerTests(); PropertyTests(); StreamTests(); IngressTests(); LoopbackTest();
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
        Console.WriteLine("RESULT " + passed + " passed / " + failed + " failed; synthetic only, no hardware or throughput claim");
        return failed == 0 ? 0 : 1;
    }
}
