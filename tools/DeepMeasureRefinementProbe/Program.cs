// Independent piecewise-linear wave oracle for actual DeepMeasure; synthetic,
// not a WPF, physical input, or calibration test. New API is read by reflection
// so the exact same fixture compiles against the old baseline.
using System;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class DeepMeasureRefinementProbe
{
    static int pass,fail;
    static void Check(string name,Func<bool> test)
    {
        bool ok=false;try{ok=test();}catch(Exception ex){Console.WriteLine("  " + ex.GetType().Name+": "+ex.Message);}
        Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name);if(ok)pass++;else fail++;
    }
    static bool HasField(string name){var f=typeof(DeepCycle).GetField(name,BindingFlags.Public|BindingFlags.Instance);return f!=null && f.FieldType==typeof(double?);}
    static bool Get(DeepCycle c,string name,out double? value)
    {
        value=null;var f=typeof(DeepCycle).GetField(name,BindingFlags.Public|BindingFlags.Instance);
        if(f==null || f.FieldType!=typeof(double?))return false;
        object x=f.GetValue(c);if(x!=null)value=(double)x;return true;
    }
    static bool Approx(double a,double b,double tol=1e-9){return !double.IsNaN(a)&&!double.IsInfinity(a)&&Math.Abs(a-b)<=tol*Math.Max(1,Math.Abs(b));}
    // Linear rises and falls have width 4 samples. Analytic midpoint crossings
    // are phase+k*period and phase+k*period+duty*period, independent of the DUT.
    static double[] Wave(int n,double period,double duty,double phase)
    {
        double[] x=new double[n];double fall=period*duty;
        for(int i=0;i<n;i++)
        {
            double t=(i-phase)%period;if(t<0)t+=period;
            if(t<2)x[i]=(t+2)/4;
            else if(t>period-2)x[i]=(t-period+2)/4;
            else if(t<fall-2)x[i]=1;
            else if(t<=fall+2)x[i]=(fall+2-t)/4;
            else x[i]=0;
        }
        return x;
    }
    static bool Fields(){return HasField("RefinedPeriodSeconds")&&HasField("RefinedFrequencyHz")&&HasField("RefinedDuty");}
    static bool Analytic(double period,double duty,double phase,double fs,bool custom)
    {
        double mid=custom?.3:.5;var x=Wave(600,period,duty,phase);
        var r=custom?DeepMeasure.AnalyzeWithThresholds(x,fs,ThresholdSet.Absolute(.1,.3,.9)):DeepMeasure.Analyze(x,fs);
        if(r.Cycles.Count<3)return false;int checkedCount=0;
        foreach(var c in r.Cycles)
        {
            if(c.StartIndex==0)continue;
            double? ps,hz,d;if(!Get(c,"RefinedPeriodSeconds",out ps)||!Get(c,"RefinedFrequencyHz",out hz)||!Get(c,"RefinedDuty",out d))return false;
            double expectDuty=duty+(4-8*mid)/period;
            if(!ps.HasValue||!hz.HasValue||!d.HasValue||!Approx(ps.Value,period/fs)||!Approx(hz.Value,fs/period)||!Approx(d.Value,expectDuty))return false;
            checkedCount++;
        }
        return checkedCount>=3;
    }
    static bool RandomOracle()
    {
        var random=new Random(515);int checkedWaves=0;
        for(int i=0;i<120;i++)
        {
            // Leave >= 4 samples in high and low, and avoid exact endpoints.
            double p=14.25+random.NextDouble()*45, duty=.32+random.NextDouble()*.35, phase=3.1+random.NextDouble()*3,fs=1000+random.NextDouble()*100000;
            if(!Analytic(p,duty,phase,fs,(i%2)==1))return false;checkedWaves++;
        }
        return checkedWaves==120;
    }
    static bool LegacyGoldens()
    {
        var x=new double[]{0,0,1,1,0,0,1,1,0,0,1};var r=DeepMeasure.Analyze(x,8);
        if(r.Cycles.Count!=2)return false;
        foreach(var c in r.Cycles)if(c.PeriodSeconds!=.5 || c.FrequencyHz!=2 || !c.Duty.HasValue || c.Duty.Value!=.5)return false;
        return true;
    }
    static bool BornHigh(bool custom)
    {
        var x=new double[]{1,1,0,0,1,1,0,0,1,1,0,0,1};
        var r=custom?DeepMeasure.AnalyzeWithThresholds(x,8,ThresholdSet.Relative10_50_90()):DeepMeasure.Analyze(x,8);
        if(r.Cycles.Count<2 || r.Cycles[0].StartIndex!=0)return false;
        double? p,h,d,np,nh,nd;
        return Get(r.Cycles[0],"RefinedPeriodSeconds",out p)&&Get(r.Cycles[0],"RefinedFrequencyHz",out h)&&Get(r.Cycles[0],"RefinedDuty",out d)
            && Get(r.Cycles[1],"RefinedPeriodSeconds",out np)&&Get(r.Cycles[1],"RefinedFrequencyHz",out nh)&&Get(r.Cycles[1],"RefinedDuty",out nd)
            && !p.HasValue&&!h.HasValue&&!d.HasValue && np.HasValue&&nh.HasValue&&nd.HasValue;
    }
    static bool Seam()
    {
        var x=new double[]{1,1,0,0,1,1,0,0,1,1,0,0,1,1,0,0,1};var r=DeepMeasure.Analyze(x,8,new[]{4});
        if(r.SeamCount!=1||r.Cycles.Count<2||r.Cycles[0].StartIndex!=4)return false;
        double? p,d,np,nd;return Get(r.Cycles[0],"RefinedPeriodSeconds",out p)&&Get(r.Cycles[0],"RefinedDuty",out d)
            && Get(r.Cycles[1],"RefinedPeriodSeconds",out np)&&Get(r.Cycles[1],"RefinedDuty",out nd)
            && !p.HasValue&&!d.HasValue&&np.HasValue&&nd.HasValue;
    }
    static bool NoFall()
    {
        var x=new double[]{-1,1,-.01,1,-.01,1,-.01,1,-.01,1};var r=DeepMeasure.Analyze(x,10);
        if(r.Cycles.Count<2)return false;
        foreach(var c in r.Cycles){double? p,d;if(!Get(c,"RefinedPeriodSeconds",out p)||!Get(c,"RefinedDuty",out d)||!p.HasValue||d.HasValue)return false;}
        return true;
    }
    static bool Extreme()
    {
        var m=double.MaxValue;var x=new double[]{-m,m,-m,m,-m,m,-m,m,-m};
        var r=DeepMeasure.AnalyzeWithThresholds(x,10,ThresholdSet.Absolute(-1,0,1));if(r.Cycles.Count<2)return false;
        foreach(var c in r.Cycles){double? p,h,d;if(!Get(c,"RefinedPeriodSeconds",out p)||!Get(c,"RefinedFrequencyHz",out h)||!Get(c,"RefinedDuty",out d)||p.HasValue||h.HasValue||d.HasValue)return false;}
        return true;
    }
    static bool ExtremeRates()
    {
        var x=new double[]{0,0,1,1,0,0,1,1,0,0,1};
        var tiny=DeepMeasure.Analyze(x,double.Epsilon);if(tiny.Cycles.Count<2)return false;
        foreach(var c in tiny.Cycles){double? p,h;if(!Get(c,"RefinedPeriodSeconds",out p)||!Get(c,"RefinedFrequencyHz",out h)||p.HasValue||h.HasValue)return false;}
        var huge=DeepMeasure.Analyze(x,double.MaxValue);if(huge.Cycles.Count<2)return false;
        foreach(var c in huge.Cycles){double? p,h;if(!Get(c,"RefinedPeriodSeconds",out p)||!Get(c,"RefinedFrequencyHz",out h)||!p.HasValue||!h.HasValue||double.IsInfinity(p.Value)||double.IsInfinity(h.Value))return false;}
        return true;
    }
    static bool NonFinite()
    {
        var x=Wave(200,20.5,.35,3.25);x[50]=double.NaN;var r=DeepMeasure.Analyze(x,1000);
        return r.NonFiniteSamples==1&&r.Cycles.Count==0;
    }
    static bool Large()
    {
        var x=Wave(1000000,8.5,.4,3.25);var r=DeepMeasure.Analyze(x,10000);if(r.Cycles.Count<110000)return false;
        double? p;return Get(r.Cycles[r.Cycles.Count-1],"RefinedPeriodSeconds",out p)&&p.HasValue&&Approx(p.Value,.00085);
    }
    static int Main()
    {
        Check("nullable refined metrics are independently available",Fields);
        Check("20.5-sample period and 35% duty, relative thresholds",()=>Analytic(20.5,.35,3.25,1000,false));
        Check("10.25-sample fractional period, relative thresholds",()=>Analytic(10.25,.45,3.125,48000,false));
        Check("47.3-sample fractional period, absolute midpoint",()=>Analytic(47.3,.39,3.2,2000,true));
        Check("120 analytic phases, periods and both midpoint modes",RandomOracle);
        Check("legacy integer period, frequency and duty goldens unchanged",LegacyGoldens);
        Check("born-high anchor is not an observed refined edge",()=>BornHigh(false));
        Check("absolute/relative threshold API refuses born-high refinement",()=>BornHigh(true));
        Check("born-high epoch seam never lends an unobserved crossing",Seam);
        Check("frequency can refine when no falling crossing supports duty",NoFall);
        Check("overflowing midpoint interpolation declines refined metrics",Extreme);
        Check("rate overflow or underflow never fabricates refined numbers",ExtremeRates);
        Check("nonfinite sample refuses all cycles",NonFinite);
        Check("million-sample window completes with correct refined tail",Large);
        Console.WriteLine("DEEP MEASURE REFINEMENT: "+pass+" passed / "+fail+" failed (analytic, synthetic)");return fail==0?0:1;
    }
}
