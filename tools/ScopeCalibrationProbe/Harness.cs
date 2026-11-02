// Extracted calibration sampling from the real Scope; fake controls/history/board session.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Calibration;
namespace Enf.OcsFFT.App.Services
{
    internal static class BoardSession { public static CalTable ActiveCalibration = new CalTable(); }
}
internal sealed class Choice { public int SelectedIndex = 0; }
internal sealed class TextBox { public string Text = ""; }
internal sealed class RoutedEventArgs : EventArgs { }
internal sealed class CalibrationHarness
{
    internal Choice CalChannelCombo=new Choice();
    internal ScopeChannel[] _chanCfg={new ScopeChannel()};
    internal double[] Window; internal Action OnRead; internal bool _running=true;
    internal TextBox CalMeasLowBox = new TextBox(), CalMeasHighBox = new TextBox();
    internal string Status = ""; internal int Tone;
    private void SetCalStudioStatus(string message, int tone) { Status=message; Tone=tone; }
    private void BumpMeterWindow() { }
    private double[] MeterWindowCached(int ch,out double t0,out double span)
    {t0=0;span=1;if(OnRead!=null)OnRead();return Window;}
    // INSERT_METHOD
    internal bool Sample(out double value,out string channel,out string error)
    {return TrySampleRawPinVoltsForCal(out value,out channel,out error);}
    internal void Low() { OnReadCalLowLive(null, new RoutedEventArgs()); }
    internal void High() { OnReadCalHighLive(null, new RoutedEventArgs()); }
}
internal static class Program
{
    private static int pass,fail;
    private static void Check(string name,bool ok,string detail="")
    {Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name+" "+detail);if(ok)pass++;else fail++;}
    private static void MainTests()
    {
        double value;string ch,error;var h=new CalibrationHarness();h.Window=new[]{-7.0,-7.0};
        h._chanCfg[0].Configure(10,ChannelCoupling.DC,false,true,2,3);
        Check("DC invert probe scale and bias recover synthetic raw pin",h.Sample(out value,out ch,out error)
            && Math.Abs(value-.2)<1e-12 && ch=="CH1" && error==null,"value="+value+" error="+error);
        h.Low();Check("low-point UI warns that window history is unverified",h.Tone==2 && h.Status.Contains("Window history is unverified") && h.CalMeasLowBox.Text=="0.20000");
        h.High();Check("high-point UI warns that window history is unverified",h.Tone==2 && h.Status.Contains("Window history is unverified") && h.CalMeasHighBox.Text=="0.20000");
        h._running=false;Check("stopped or retained window is not presented as live calibration",!h.Sample(out value,out ch,out error) && error.Contains("running acquisition"));h._running=true;
        var table=new CalTable();table.UpsertAdc(new AdcChannelCal{ChannelId="CH1",GainTrim=2,ProbeTrim=2,OffsetVolts=.5});
        Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration=table;h.Window=new[]{-103.0,-103.0};
        Check("prior ADC calibration is undone after front-end inversion",h.Sample(out value,out ch,out error) && Math.Abs(value-1)<1e-12,"value="+value);
        var extremeCal=new CalTable();extremeCal.UpsertAdc(new AdcChannelCal{ChannelId="CH1",GainTrim=.25,ProbeTrim=.05});
        Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration=extremeCal;h._chanCfg[0].Configure(1,ChannelCoupling.DC,false,false,1,0);
        h.Window=new[]{double.MaxValue/4};
        Check("unrepresentable ADC inverse is refused rather than displayed as a voltage",!h.Sample(out value,out ch,out error) && value==0 && error.Contains("not representable"));
        Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration=new CalTable();
        h.Window=new[]{-103.0,-103.0};
        foreach(var coupling in new[]{ChannelCoupling.AC,ChannelCoupling.GND})
        {h._chanCfg[0].Configure(10,coupling,false,true,2,3);Check(coupling+" has no claimed static raw inverse",!h.Sample(out value,out ch,out error) && error.Contains("DC coupling"));}
        h._chanCfg[0].Configure(10,ChannelCoupling.DC,true,true,2,3);
        Check("stateful bandwidth limiter is refused",!h.Sample(out value,out ch,out error) && error.Contains("BW limit off"));
        h._chanCfg[0].Configure(10,ChannelCoupling.DC,false,true,2,3);h.Window=new[]{double.NaN,1};
        Check("non-finite meter window is refused",!h.Sample(out value,out ch,out error) && error.Contains("non-finite"));
        h.Window=new[]{-7.0,-7.0};h.OnRead=()=>h._chanCfg[0].Configure(10,ChannelCoupling.DC,false,false,2,3);
        Check("configuration edit during sampling is refused",!h.Sample(out value,out ch,out error) && error.Contains("changed"));h.OnRead=null;
        h.Window=new double[0];Check("empty meter window is refused",!h.Sample(out value,out ch,out error) && error.Contains("No live samples"));
        h.Window=new[]{1.0};h._chanCfg=null;Check("missing channel configuration is refused",!h.Sample(out value,out ch,out error) && error.Contains("unavailable"));
        Console.WriteLine("SCOPE CALIBRATION: "+pass+" passed / "+fail+" failed; no physical calibration or historical epoch proof");
    }
    public static int Main(){MainTests();return fail==0?0:1;}
}
