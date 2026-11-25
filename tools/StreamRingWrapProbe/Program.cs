// Adversarial synthetic counter injection into the real tap and staging rings.
// It does not simulate real device duration, network, WPF or hardware.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
internal sealed class MultiRingDevice : IAcquisitionDevice
{
    public DeviceCapabilities Capabilities { get { return null; } }
    public DeviceState State { get { return DeviceState.Streaming; } }
    public void Open() { } public void Close() { } public void Configure(AcquisitionRequest request) { }
    public void Start() { } public void Stop() { } public void Dispose() { }
    public void ApplyCalibration(Enf.OcsFFT.Core.Calibration.CalTable table) { }
    public event EventHandler<DeviceDataEventArgs> DataAvailable;
    public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }
    public event EventHandler Completed { add { } remove { } }
    public void Push(long index, double[] first, double[] second)
    {
        var f = new DeviceFrame { FirstSampleIndex = index, SampleRateHz = 1000 };
        f.Channels.Add(new DeviceChannelData { ChannelId = "CH1", Analog = first });
        f.Channels.Add(new DeviceChannelData { ChannelId = "CH2", Analog = second });
        if (DataAvailable != null) DataAvailable(this, new DeviceDataEventArgs(f));
    }
}
internal static class StreamRingWrapProbe
{
    private static int pass, fail;
    private static void Check(string name, Func<bool> test)
    {
        bool good = false;
        try { good = test(); } catch (Exception ex) { Console.WriteLine("  " + ex.GetType().Name + ": " + ex.Message); }
        Console.WriteLine("[" + (good ? "PASS" : "FAIL") + "] " + name);
        if (good) pass++; else fail++;
    }
    private static void Set(object value, string field, object data)
    {
        value.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(value, data);
    }
    private static long Get(object value, string field)
    {
        return (long)value.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value);
    }
    private static bool Flag(object value, string name)
    {
        var p = value.GetType().GetProperty(name);
        return p != null && (bool)p.GetValue(value, null);
    }
    private static bool StageRebaseEmpty()
    {
        foreach (int cap in new[] { 1, 3, 7, 31, 33, 256 })
        {
            var device = new FakeDevice(); var tap = new DeviceStreamSource(device, "CH1", 1000, 32);
            var stage = new PumpedSampleSource(tap, cap);
            Set(stage, "_appended", long.MaxValue); Set(stage, "_drained", long.MaxValue);
            device.Push(0, 1000, 7); if (stage.PumpOnce() != 1) return false;
            var data = new double[2]; long at; int n = stage.GenerateIntoSegments(data, 1, out at);
            if (Get(stage, "_appended") < 0 || Get(stage, "_drained") < 0 || n != 1 || at != 0 || data[0] != 7) return false;
            device.Push(1, 1000, 8); stage.PumpOnce(); n = stage.GenerateIntoSegments(data, 1, out at);
            if (n != 1 || at != 1 || data[0] != 8 || stage.BufferedCount != 0) return false;
            stage.Dispose(); tap.Dispose();
        }
        return true;
    }
    private static bool StageRebaseGap(bool grow)
    {
        int capacity = grow ? 7 : 32;
        var device = new FakeDevice(); var tap = new DeviceStreamSource(device, "CH1", 1000, 64);
        var stage = new PumpedSampleSource(tap, capacity);
        // Prime and drain two samples so a non-whole-rotation rebase would
        // move occupied samples to the wrong physical slots.
        device.Push(8, 1000, -2, -1); stage.PumpOnce(); stage.Generate(2);
        device.Push(10, 1000, 1, 2); stage.PumpOnce();
        device.Push(14, 1000, 3, 4); stage.PumpOnce();
        long shift = ((long.MaxValue - 8) / capacity) * capacity;
        Set(stage, "_appended", shift + 6); Set(stage, "_drained", shift + 2); Set(stage, "_wireCursorLocal", shift + 2);
        var q = (Queue<long>)typeof(PumpedSampleSource).GetField("_segLocal", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stage);
        q.Clear(); q.Enqueue(shift + 4);
        int moreCount = grow ? 8 : 28; var more = new double[moreCount];
        for (int i = 0; i < more.Length; i++) more[i] = 100 + i;
        device.Push(16, 1000, more); stage.PumpOnce();
        if (Get(stage, "_appended") < 0 || Get(stage, "_drained") < 0) return false;
        var values = new double[64]; long index;
        int first = stage.GenerateIntoSegments(values, 1, out index);
        if (first != 1 || index != 10 || values[0] != 1 || stage.EmitWireIndex != 11) return false;
        int remainder = stage.GenerateIntoSegments(values, values.Length, out index);
        if (remainder != 1 || index != 11 || values[0] != 2 || stage.EmitWireIndex != 14) return false;
        int second = stage.GenerateIntoSegments(values, values.Length, out index);
        if (second != 2 + moreCount || index != 14 || values[0] != 3 || values[1] != 4) return false;
        for (int i = 0; i < moreCount; i++) if (values[i + 2] != more[i]) return false;
        return stage.BufferedCount == 0 && tap.GapSamples == 2;
    }
    private static bool EmissionBound(bool pumped, int mode)
    {
        var device = new FakeDevice(); var tap = new DeviceStreamSource(device, "CH1", 1000, 16);
        var stage = new PumpedSampleSource(tap, 16); object ring = pumped ? (object)stage : tap;
        device.Push(0, 1000, 10); if (pumped) stage.PumpOnce();
        Set(ring, "_emitted", long.MaxValue - 1);
        var outbuf = new double[] { -9, -9 }; long at;
        Func<int> read = delegate
        {
            if (pumped)
            {
                if (mode == 0) return stage.Generate(1).Length;
                if (mode == 1) return stage.GenerateInto(outbuf, 1);
                return stage.GenerateIntoSegments(outbuf, 1, out at);
            }
            if (mode == 0) return tap.Generate(1).Length;
            if (mode == 1) return tap.GenerateInto(outbuf, 1);
            return tap.GenerateIntoSegments(outbuf, 1, out at);
        };
        if (read() != 1 || Get(ring, "_emitted") != long.MaxValue) return false;
        device.Push(1, 1000, 11); if (pumped) stage.PumpOnce();
        outbuf[0] = -9; bool refused = false;
        try { read(); } catch (InvalidOperationException) { refused = true; }
        int buffered = pumped ? stage.BufferedCount : tap.BufferedCount;
        return refused && buffered == 1 && Get(ring, "_emitted") == long.MaxValue && outbuf[0] == -9;
    }
    private static bool TotalSaturation()
    {
        var device = new FakeDevice(); var tap = new DeviceStreamSource(device, "CH1", 1000, 16);
        var stage = new PumpedSampleSource(tap, 16); Set(stage, "_totalAppended", long.MaxValue - 1);
        device.Push(0, 1000, 3); stage.PumpOnce();
        if (stage.PumpedSamples != long.MaxValue || Flag(stage, "AccountingSaturated")) return false;
        device.Push(1, 1000, 4); stage.PumpOnce();
        var data = stage.Generate(2);
        return stage.PumpedSamples == long.MaxValue && Flag(stage, "AccountingSaturated")
            && data.Length == 2 && data[0] == 3 && data[1] == 4;
    }
    private static bool MultiChannelOracle()
    {
        var random = new Random(518); var device = new MultiRingDevice();
        var tapA = new DeviceStreamSource(device, "CH1", 1000, 64);
        var tapB = new DeviceStreamSource(device, "CH2", 1000, 64);
        var stageA = new PumpedSampleSource(tapA, 17); var stageB = new PumpedSampleSource(tapB, 13);
        var indices = new List<long>(); long next = 0;
        for (int frame = 0; frame < 200; frame++)
        {
            if (frame > 0 && random.Next(4) == 0) next += random.Next(1, 5);
            int n = random.Next(1, 9); var a = new double[n]; var b = new double[n];
            for (int i = 0; i < n; i++) { indices.Add(next + i); a[i] = next + i; b[i] = -(next + i) - 1; }
            device.Push(next, a, b); if (stageA.PumpOnce() != n || stageB.PumpOnce() != n) return false;
            next += n;
        }
        var outA = new double[16]; var outB = new double[16]; int at = 0;
        while (at < indices.Count)
        {
            int ask = random.Next(1, 17); long ia, ib;
            int na = stageA.GenerateIntoSegments(outA, ask, out ia);
            int nb = stageB.GenerateIntoSegments(outB, ask, out ib);
            if (na <= 0 || na != nb || ia != ib || ia != indices[at]) return false;
            for (int i = 0; i < na; i++)
                if (indices[at + i] != ia + i || outA[i] != indices[at + i] || outB[i] != -indices[at + i] - 1) return false;
            at += na;
        }
        return stageA.BufferedCount == 0 && stageB.BufferedCount == 0
            && stageA.OverflowDroppedSamples == 0 && stageB.OverflowDroppedSamples == 0
            && tapA.GapSamples == tapB.GapSamples && tapA.GapCount > 0;
    }

    public static int Main()
    {
        Check("staging rebase preserves empty rings of various capacities", StageRebaseEmpty);
        Check("staging rebase preserves pending samples and gap boundary", () => StageRebaseGap(false));
        Check("staging growth preserves pending samples and gap boundary", () => StageRebaseGap(true));
        for (int mode = 0; mode < 3; mode++)
        {
            int selected = mode;
            Check("tap refuses overflow before consuming for API " + mode, () => EmissionBound(false, selected));
            Check("stage refuses overflow before consuming for API " + mode, () => EmissionBound(true, selected));
        }
        Check("staging moved count saturates without losing buffered data", TotalSaturation);
        Check("two-channel randomized gap oracle preserves samples and segment indices", MultiChannelOracle);
        Console.WriteLine("STREAM RING WRAP: " + pass + " passed / " + fail + " failed (synthetic only; no board/WPF)");
        return fail == 0 ? 0 : 1;
    }
}
