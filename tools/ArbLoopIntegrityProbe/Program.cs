// Real Core algorithms and independent reference loops; no WPF or device.
using System;
using System.Diagnostics;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class Program
{
    static int pass, fail;
    static void Check(string name, bool ok) { Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name); if(ok)pass++;else fail++; }
    static bool Near(double a, double b)
    {
        if(double.IsNaN(a)||double.IsNaN(b))return double.IsNaN(a)&&double.IsNaN(b);
        if(double.IsInfinity(a)||double.IsInfinity(b))return a==b;
        return Math.Abs(a-b) <= 2e-12 * Math.Max(1,Math.Max(Math.Abs(a),Math.Abs(b)));
    }
    static bool Equal(double[] a,double[] b)
    { if(a==null||b==null||a.Length!=b.Length)return false; for(int i=0;i<a.Length;i++)if(!Near(a[i],b[i]))return false; return true; }
    static double[] Call(MethodInfo m,double[] a,int w)
    { return m==null?null:(double[])m.Invoke(null,new object[]{a,w}); }
    static double[] RefPeriodic(double[] a,int m)
    { var r=new double[m]; for(int j=0;j<m;j++) { long p=(long)j*a.Length;int i=(int)(p/m), k=(int)(p%m);r[j]=a[i]+(a[(i+1)%a.Length]-a[i])*((double)k/m); }return r; }
    static double[] RefAverage(double[] a,int w,bool loop)
    {
        var r=new double[a.Length];long left=w/2,right=(long)w-1-left;
        for(int i=0;i<a.Length;i++) {
            long lo=loop?i-left:Math.Max(0L,i-left), hi=loop?i+right:Math.Min(a.Length-1L,i+right);double sum=0; int count=0;
            for(long k=lo;k<=hi;k++){int x=loop?(int)((k+a.Length)%a.Length):(int)k;sum+=a[x];count++;}r[i]=sum/count;
        } return r;
    }
    static double Ms(int n,int w)
    { var a=new double[n];for(int i=0;i<n;i++)a[i]=Math.Sin(i*.023);var sw=Stopwatch.StartNew(); var x=MathEngine.MovingAverage(a,w);sw.Stop(); if(x.Length!=n)throw new Exception("bad benchmark length");return sw.Elapsed.TotalMilliseconds; }
    static void MainTests()
    {
        var resample=typeof(ArbTableOps).GetMethod("ResamplePeriodic",BindingFlags.Public|BindingFlags.Static);
        var smooth=typeof(ArbTableOps).GetMethod("SmoothPeriodic",BindingFlags.Public|BindingFlags.Static);
        Check("endpoint-inclusive legacy API remains unchanged",Equal(ArbTableOps.Resample(new double[]{0,10},5),new double[]{0,2.5,5,7.5,10}));
        Check("periodic resample flows across the seam",Equal(Call(resample,new double[]{0,10},4),new double[]{0,5,10,5}));
        Check("periodic single sample is constant",Equal(Call(resample,new double[]{3},5),new double[]{3,3,3,3,3}));
        Check("periodic downsample to one picks t=0",Equal(Call(resample,new double[]{3,4},1),new double[]{3}));
        bool refusesLengths=false, refusesWindow=false, pure=false;
        if(resample!=null) {
            bool low=false,high=false,empty=false;
            try{Call(resample,new double[]{1},0);}catch(TargetInvocationException e){low=e.InnerException is ArgumentOutOfRangeException;}
            try{Call(resample,new double[]{1},16*1024*1024+1);}catch(TargetInvocationException e){high=e.InnerException is ArgumentOutOfRangeException;}
            try{Call(resample,new double[0],4);}catch(TargetInvocationException e){empty=e.InnerException is ArgumentException;}
            var src=new double[]{0,10};var output=Call(resample,src,4);pure=src[0]==0&&src[1]==10&&!object.ReferenceEquals(src,output);
            refusesLengths=low&&high&&empty;
        }
        if(smooth!=null){try{Call(smooth,new double[]{1,2},3);}catch(TargetInvocationException e){refusesWindow=e.InnerException is ArgumentException;}}
        Check("periodic resample rejects invalid length and empty input",refusesLengths);
        Check("periodic operations leave the input untouched",pure);
        Check("periodic smoothing refuses a window longer than the loop",refusesWindow);
        var random=new Random(502);bool periodic=resample!=null, circular=smooth!=null,linear=true;
        if(periodic||circular)for(int t=0;t<1200;t++) {
            int n=random.Next(1,31),m=random.Next(1,31),w=random.Next(1,n+1);var a=new double[n];for(int i=0;i<n;i++)a[i]=random.Next(-10000,10001)/211.0;
            if(periodic)periodic=Equal(Call(resample,a,m),RefPeriodic(a,m));
            if(circular)circular=Equal(Call(smooth,a,w),RefAverage(a,w,true));
        }
        Check("periodic resample matches independent phase oracle over 1200 cases",periodic);
        Check("circular smoothing averages both sides of seam",Equal(Call(smooth,new double[]{0,10,0,10},3),new double[]{20.0/3,10.0/3,20.0/3,10.0/3}));
        Check("periodic even window has explicit left-half-sample convention",Equal(Call(smooth,new double[]{2,4,8},2),new double[]{5,3,6}));
        Check("circular smoothing matches independent oracle over 1200 cases",circular);
        for(int t=0;t<1500;t++){int n=random.Next(1,48),w=random.Next(1,80);var a=new double[n];for(int i=0;i<n;i++)a[i]=random.Next(-10000,10001)/313.0;linear &= Equal(MathEngine.MovingAverage(a,w),RefAverage(a,w,false));}
        Check("linear moving average retains partial-edge and even-window semantics over 1500 cases",linear);
        var weird=new double[]{1,double.NaN,2,double.PositiveInfinity,3,double.NegativeInfinity,4,5};
        Check("NaN and +/- infinity contaminate only the actual nonperiodic windows",Equal(MathEngine.MovingAverage(weird,3),RefAverage(weird,3,false)));
        Check("NaN and +/- infinity contaminate only the actual periodic windows",Equal(Call(smooth,weird,3),RefAverage(weird,3,true)));
        var huge=new double[]{double.MaxValue,double.MaxValue,1,1,1};
        Check("finite overflow behavior recovers once large values leave",Equal(MathEngine.MovingAverage(huge,3),RefAverage(huge,3,false)));
        var veryWide=new double[]{1,2,3};
        bool wide=false;try {wide=Equal(MathEngine.MovingAverage(veryWide,int.MaxValue),new double[]{2,2,2});} catch { }
        Check("int-max window has safe index arithmetic",wide);
        Check("compensation recovers small values after a dominant value leaves",Near(MathEngine.MovingAverage(new double[]{1e16,1,1,1,1},3)[3],1));
        // Relative growth instead of machine-specific absolute timing. Measure
        // twice after JIT; 1000x wider window must not run like O(n*w).
        Ms(1000,3);Ms(1000,1001);
        double small=Math.Min(Ms(80000,3),Ms(80000,3));double large=Math.Min(Ms(80000,1001),Ms(80000,1001));
        Console.WriteLine("BENCH n=80000: w3="+small.ToString("0.###")+"ms w1001="+large.ToString("0.###")+"ms ratio="+(large/Math.Max(.001,small)).ToString("0.##"));
        Check("moving average cost does not scale linearly with window width",large < Math.Max(0.25,small)*20.0);
    }
    public static int Main(){MainTests();Console.WriteLine("ARB LOOP INTEGRITY: "+pass+" passed / "+fail+" failed (synthetic Core, not WPF/device)");return fail==0?0:1;}
}
