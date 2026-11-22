namespace Enf.OcsFFT.Core.Capture {
public class CaptureGap { public readonly long Index,Missing; public CaptureGap(long i,long n){Index=i;Missing=n;} }
public class CaptureData { public double[] Samples; public double SampleRateHz; public bool Recovered,GapsTruncated; public long GapsTotalMissing; public CaptureGap[] Gaps; }
public static class CaptureFile { public const long MaxSamples=50000000; }
 public class CaptureEvent {} public class UnifiedCapture { public CaptureEvent AddEvent(double t,string k,string c,string m){return new CaptureEvent();} } }
