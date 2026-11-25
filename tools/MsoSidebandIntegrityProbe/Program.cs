using System;
using System.Diagnostics;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;

// Synthetic multi-tone tests. The oracle projects the original full-rate input
// directly and does not reuse the Core's FFT or its search implementation.
internal static class Program
{
    private static int pass, fail;
    private static void Check(bool ok, string name, string detail = "")
    { Console.WriteLine("[{0}] {1} {2}", ok ? "PASS" : "FAIL", name, detail); if (ok) pass++; else fail++; }
    private static double[] Signal(int n, double fs, params double[] frequencyAmplitudePairs)
    {
        var data = new double[n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < frequencyAmplitudePairs.Length; j += 2)
                data[i] += frequencyAmplitudePairs[j+1] * Math.Sin(2 * Math.PI * frequencyAmplitudePairs[j] * i / fs + .17 * j);
        return data;
    }
    private static double FullRateAmplitude(double[] x, double fs, double frequency)
    {
        double r = 0, im = 0, weight = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double w = .5 * (1 - Math.Cos(2 * Math.PI * i / (x.Length - 1)));
            double angle = 2 * Math.PI * frequency * i / fs;
            r += w*x[i]*Math.Cos(angle); im -= w*x[i]*Math.Sin(angle); weight += w;
        }
        return 2 * Math.Sqrt(r*r + im*im) / weight;
    }
    private static double Sidebands(double[] x, double fs, double fc, double lo, double hi, out double fm)
    {
        var method = typeof(MsoSignalPeeler).GetMethod("ScanSymmetricSidebandPeakHz", BindingFlags.NonPublic | BindingFlags.Static);
        if (method == null) throw new Exception("sideband scanner missing");
        object[] args = {x, fs, fc, lo, hi, 0.0};
        double result = (double)method.Invoke(null, args); fm = (double)args[5]; return result;
    }
    private static double SafeBandwidth(double[] x, double fs, double fc, double bandwidth)
    {
        var method = typeof(MsoSignalPeeler).GetMethod("DetectInterfererSafeAmBw", BindingFlags.NonPublic | BindingFlags.Static);
        if (method == null) throw new Exception("interferer scanner missing");
        return (double)method.Invoke(null, new object[] {x, fs, fc, bandwidth});
    }
    private static void Cases()
    {
        const int n = 65536; const double fs = 200000, fc = 3500;
        var cleanAm = Signal(n,fs,fc,1,fc-600,.3,fc+600,.3);
        double fm, score = Sidebands(cleanAm,fs,fc,300,1500,out fm);
        Check(score > 0 && Math.Abs(fm-600) < 5, "clean symmetric AM resolves its known modulation", "fm="+fm.ToString("F3"));
        var mixed = Signal(n,fs,fc,1,fc-600,.3,fc+600,.3,25000+fc-1200,2,25000+fc+1200,2);
        double target = Math.Min(FullRateAmplitude(mixed,fs,fc-600),FullRateAmplitude(mixed,fs,fc+600));
        double alias = Math.Max(FullRateAmplitude(mixed,fs,fc-1200),FullRateAmplitude(mixed,fs,fc+1200));
        Check(target > .29 && alias < .01, "full-rate independent projection sees real sidebands but no alias pair",
            "true="+target.ToString("F4")+" false="+alias.ToString("F4"));
        score = Sidebands(mixed,fs,fc,300,1500,out fm);
        Check(score > 0 && Math.Abs(fm-600) < 5, "out-of-band interferers do not create a fake symmetric modulation", "fm="+fm.ToString("F3"));

        var carrier = Signal(n,fs,fc,1);
        double clean = SafeBandwidth(carrier,fs,fc,1500);
        Check(Math.Abs(clean-2100) < .1, "clean carrier keeps nominal bandwidth", "bw="+clean.ToString("F3"));
        double reducedRate = fs / 15.0;
        var aliasInterferer = Signal(n,fs,fc,1,reducedRate+fc-1200,1);
        double fakeAmplitude = FullRateAmplitude(aliasInterferer,fs,fc-1200);
        Check(fakeAmplitude < .01, "full-rate oracle finds no in-band interferer at aliased offset", "amp="+fakeAmplitude.ToString("F4"));
        double safe = SafeBandwidth(aliasInterferer,fs,fc,1500);
        Check(Math.Abs(safe-2100) < 20, "out-of-band tone does not cause a fictitious single-side interferer", "bw="+safe.ToString("F3"));
        var lo = Signal(n,fs,fc,1,fc-1100,.8);
        var hi = Signal(n,fs,fc,1,fc+1100,.8);
        double loBw = SafeBandwidth(lo,fs,fc,1500), hiBw = SafeBandwidth(hi,fs,fc,1500);
        Check(loBw > 500 && loBw < 720 && hiBw > 500 && hiBw < 720,
            "observed single-sided tones on either side still reduce the guard bandwidth", "lo="+loBw.ToString("F2")+" hi="+hiBw.ToString("F2"));
        var symmetric = Signal(n,fs,fc,1,fc-1100,.5,fc+1100,.5);
        double symBw=SafeBandwidth(symmetric,fs,fc,1500);
        Check(symBw > 2000, "balanced symmetric sidebands are not treated as a single-sided interferer", "bw="+symBw.ToString("F3"));
        int sidebandBad = 0, bandwidthBad = 0; string details = "";
        foreach (int length in new[] {16384, 32768, 65536, 131072})
        {
            int stride = Math.Min(16, length / 8192);
            double foldedFs = fs / stride;
            var hostile = Signal(length,fs,fc,1,fc-600,.3,fc+600,.3,
                foldedFs-(fc-1200),2,foldedFs-(fc+1200),2);
            double actualFm; double power = Sidebands(hostile,fs,fc,300,1500,out actualFm);
            if (!(power > 0 && Math.Abs(actualFm-600) < Math.Max(5, .7*fs/Math.Min(length,65536))))
            { sidebandBad++; details += " n="+length+" fm="+actualFm; }
        }
        Check(sidebandBad==0, "four old stride factors do not manufacture symmetric sidebands", details);
        details="";
        foreach (int length in new[] {8192, 16384, 32768, 65536})
        {
            int stride = Math.Min(15, length / 4096);
            var hostile = Signal(length,fs,fc,1,fs/stride-(fc-1200),1);
            double actualBw = SafeBandwidth(hostile,fs,fc,1500);
            if (Math.Abs(actualBw-2100) > 30) { bandwidthBad++; details += " n="+length+" bw="+actualBw; }
        }
        Check(bandwidthBad==0, "four old stride factors do not invent one-sided interferers", details);
        var tail = Signal(131072,fs,fc,1);
        for (int i=100000; i<tail.Length; i++)
            tail[i] += .6*Math.Sin(2*Math.PI*(fc-600)*i/fs) + .6*Math.Sin(2*Math.PI*(fc+600)*i/fs);
        score=Sidebands(tail,fs,fc,300,1500,out fm);
        Check(score>0 && Math.Abs(fm-600)<5, "sidebands present only near the tail remain observable", "fm="+fm.ToString("F3"));
        var nearCarrier = Signal(262144,fs,fc,1,fc-3,.3,fc+3,.3,12500-(fc-5),1,12500-(fc+5),1);
        double nearTrue = Math.Min(FullRateAmplitude(nearCarrier,fs,fc-3),FullRateAmplitude(nearCarrier,fs,fc+3));
        Check(nearTrue > .25, "full-record projection resolves a near-carrier pair below Welch's segment resolution", "amp="+nearTrue.ToString("F3"));
        score=Sidebands(nearCarrier,fs,fc,1,6,out fm);
        Check(score>0 && Math.Abs(fm-3)<1, "long-window close sidebands retain full-record resolution without aliasing", "fm="+fm.ToString("F3"));
        const double fsHigh=5000000, fcHigh=100000;
        var nearInterferer=Signal(524288,fsHigh,fcHigh,1,fcHigh-100,.8);
        double oracleNear=FullRateAmplitude(nearInterferer,fsHigh,fcHigh-100);
        double nearBw=SafeBandwidth(nearInterferer,fsHigh,fcHigh,1000);
        Check(oracleNear>.75 && nearBw<80 && nearBw>35,
            "full-record close one-sided interferer is not hidden by the Welch resolution cap", "amp="+oracleNear.ToString("F3")+" bw="+nearBw.ToString("F3"));
        var balancedNear=Signal(524288,fsHigh,fcHigh,1,fcHigh-100,.8,fcHigh+100,.8,250000-(fcHigh-100),2);
        double balancedBw=SafeBandwidth(balancedNear,fsHigh,fcHigh,1000);
        Check(balancedBw>1300, "near balanced sidebands and an out-of-band alias do not invent an interferer", "bw="+balancedBw.ToString("F3"));
        var oddNear=Signal(200001,fs,fc,1,fc-4,.3,fc+4,.3);
        score=Sidebands(oddNear,fs,fc,1,6,out fm);
        Check(score>0 && Math.Abs(fm-4)<1, "non-power-of-two record preserves close sideband estimate", "fm="+fm.ToString("F3"));
        var sw = Stopwatch.StartNew();
        var longInput = Signal(524289,fs,fc,1,fc-600,.3,fc+600,.3,29700,1);
        score = Sidebands(longInput,fs,fc,300,1500,out fm); sw.Stop();
        Check(score > 0 && Math.Abs(fm-600) < 5, "long synthetic record retains its actual sidebands", "fm="+fm.ToString("F3")+" ms="+sw.ElapsedMilliseconds);
    }
    private static void LongFallback()
    {
        const int n = 4194305; // one sample above the full-FFT memory cap
        const double fs=5000000, fc=100000, offset=17.3;
        var x = Signal(n,fs,fc,1,fc-offset,.3,fc+offset,.3,500000-(fc-800),1,500000-(fc+800),1);
        var sw = Stopwatch.StartNew(); double fm;
        double score = Sidebands(x,fs,fc,1,500,out fm); sw.Stop();
        Check(score>0 && Math.Abs(fm-offset)<1.5, "bounded coherent fallback above FFT cap sees long close sidebands",
            "fm="+fm.ToString("F3")+" ms="+sw.ElapsedMilliseconds);
        x = null; GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        x = Signal(n,fs,fc,1,fc-100,.8);
        sw.Restart(); double bw = SafeBandwidth(x,fs,fc,1000); sw.Stop();
        Check(bw>35 && bw<80, "bounded coherent fallback above FFT cap sees a close one-sided interferer",
            "bw="+bw.ToString("F3")+" ms="+sw.ElapsedMilliseconds);
        Console.WriteLine("Fallback exercises one long synthetic record; 128 probes cannot resolve every possible longer-record peak.");
    }
    private static void Benchmark()
    {
        const double fs=5000000, fc=100000;
        foreach(int n in new[] { 262144, 1048576, 4194304 })
        {
            var x=Signal(n,fs,fc,1,fc-100,.3,fc+100,.3); double fm;
            var sw=Stopwatch.StartNew(); double score=Sidebands(x,fs,fc,5,500,out fm); sw.Stop();
            long symMs=sw.ElapsedMilliseconds; sw.Restart(); double bw=SafeBandwidth(x,fs,fc,1000); sw.Stop();
            Console.WriteLine("n={0} symmetric={1}ms fm={2:F3} score={3:F6}; guard={4}ms bw={5:F2}",n,symMs,fm,score,sw.ElapsedMilliseconds,bw);
        }
        Console.WriteLine("Synthetic host wall-clock only: not device throughput, deadline, or WPF responsiveness.");
    }
    public static int Main(string[] args)
    {
        try {
            if(args.Length==1 && args[0]=="--benchmark") Benchmark();
            else {
                Cases();
                if(args.Length==1 && args[0]=="--long-fallback") LongFallback();
                Console.WriteLine("MSO SIDEBAND: {0} passed / {1} failed; synthetic full-rate projection, not physical metrology", pass, fail);
            }
        } catch(Exception e) { fail++; Console.WriteLine("[ERROR] "+e); }
        return fail == 0 ? 0 : 1;
    }
}
