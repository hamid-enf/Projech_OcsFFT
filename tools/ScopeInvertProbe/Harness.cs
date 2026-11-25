// Actual Scope trigger factories extracted into a fake UI; actual Core engines.
// The independent reference feeds displayed samples through an identity front end.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

internal sealed class ScopeFactory
{
    internal sealed class Source { public double SampleRateHz = 1000; }
    internal ScopeChannel[] _chanCfg = { new ScopeChannel(), new ScopeChannel() };
    internal Source[] _sources = { new Source(), new Source() };
    internal int _trigChannel = 0, _trigType, _shDataChannel = 1, _setupHoldDataChannel;
    internal double _trigLevel = .2, _shSetup = .003, _shHold = .003, _shDataLevel = .2;
    internal SetupHoldFeed _setupHoldFeed;
    internal TriggerEdge _trigEdge = TriggerEdge.Rising;
    internal TriggerCoupling _trigCoupling = TriggerCoupling.DC;
    internal double _trigBand = .5; internal int _trigStable = 2;
    internal PulseCondition _pulseCondition = PulseCondition.InRange;
    internal double _pulseMin = .001, _pulseMax = .010;
    internal WindowEvent _windowEvent = WindowEvent.Enter;
    internal RuntDirection _runtDirection = RuntDirection.Positive;
    internal double _trigLower = -.8, _trigUpper = 1.4;
    internal double _glitchMax = .01;
    internal WaveformPolarity _glitchPolarity = WaveformPolarity.Positive;
    internal double _timeoutSeconds = .005;
    internal int _nthEdgeCount = 2;
    internal double _rfMin = .001, _rfMax = .012;
    internal double _cmbLevelA = -.8, _cmbLevelB = .8, _cmbWindowSeconds = .05;
    internal bool _cmbRisingA = true, _cmbRisingB = true;
    internal int _cmbEvents = 1;
    internal double _holdoffSeconds = 0;
    // INSERT_METHODS
    internal IStreamTrigger Create()
    { return OrientTrigger(_trigType == 0 ? BuildEdgeStream(1000, OrientedLevel(_trigLevel), _trigEdge)
        : BuildAdvancedTrigger(1000, OrientedLevel(_trigLevel))); }
}

internal static class Program
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name+" "+detail); if(ok)pass++;else fail++; }
    private static readonly double[] Cycle = {
        -3,-3,-3,-1.0,1.0,-.8,.2,.8,1.4,-.5,.5,-.5,-3,-3, -.5,.5,2,3,3, .5,-.5,-2,-3,-3,
        3,3,3,.5,-.5,.5,3,3, .5,-.5,-2,-3,-3,-.5,.5,2,3,3,
        3,3,3,3,3,3,3,3,3,3,3,3,-3,-3,-3,-3,-3,-3,-3,-3,-3,-3
    };
    private static double Pin(double displayed, bool invert, double offset)
    { return ((invert ? -displayed : displayed) - offset) / 2.0; }
    private static bool Compare(int type, bool invertedClock, bool invertedData, int variant, out int referenceHits, out string detail, TriggerCoupling coupling = TriggerCoupling.DC)
    {
        var raw = new ScopeFactory(); var display = new ScopeFactory();
        raw._chanCfg[0].Configure(10, ChannelCoupling.DC, false, invertedClock, .2, 1);
        raw._chanCfg[1].Configure(100, ChannelCoupling.DC, false, invertedData, .02, -1);
        raw._trigType = display._trigType = type;
        raw._trigCoupling = display._trigCoupling = coupling;
        raw._trigEdge = display._trigEdge = variant==0?TriggerEdge.Rising:variant==1?TriggerEdge.Falling:TriggerEdge.Both;
        raw._windowEvent = display._windowEvent = variant%2==0?WindowEvent.Enter:WindowEvent.Exit;
        raw._runtDirection = display._runtDirection = variant%2==0?RuntDirection.Positive:RuntDirection.Negative;
        raw._glitchPolarity = display._glitchPolarity = variant==0?WaveformPolarity.Positive:variant==1?WaveformPolarity.Negative:WaveformPolarity.Either;
        raw._cmbRisingA = display._cmbRisingA = variant%2==0;
        raw._cmbRisingB = display._cmbRisingB = variant%2==0;
        referenceHits = 0; detail = "";
        try
        {
            IStreamTrigger underTest=raw.Create(), reference=display.Create();
            if(underTest==null || reference==null) {detail="no trigger";return false;}
            bool same=true;
            for(int i=0;i<Cycle.Length*4;i++)
            {
                double clock=Cycle[i%Cycle.Length], data=Cycle[(i+1)%Cycle.Length];
                var pair=underTest as IPairedStreamTrigger; var refPair=reference as IPairedStreamTrigger;
                if(pair!=null) pair.SetData(Pin(data,invertedData,-1));
                if(refPair!=null) refPair.SetData(data);
                long a=underTest.Feed(i,Pin(clock,invertedClock,1)); long b=reference.Feed(i,clock);
                if(b>=0) referenceHits++;
                if(a!=b) {same=false;if(detail.Length==0)detail="first mismatch sample="+i+" raw="+a+" display="+b;}
            }
            return same;
        }
        catch(Exception e) { detail="exception="+e.GetType().Name+": "+e.Message; return false; }
    }
    public static int Main()
    {
        var channel=new ScopeChannel(); channel.Configure(10,ChannelCoupling.DC,false,true,2,3);
        double raw=.2, displayed=channel.Process(new[]{raw})[0];
        Check("inverted DC front-end recovers its raw pin level",Math.Abs(channel.RawFromVolts(displayed)-raw)<1e-12,
            "display="+displayed+" inverse="+channel.RawFromVolts(displayed));
        var extreme = new ScopeChannel(); extreme.Configure(1000, ChannelCoupling.DC, false, false, 1e306, 0);
        double tinyPin = 1e-307, extremeDisplay = extreme.Process(new[]{tinyPin})[0];
        double extremeInverse = extreme.RawFromVolts(extremeDisplay);
        Check("extreme scale recovers a finite displayed value without product overflow", Math.Abs(extremeDisplay / 100 - 1) < 1e-12
            && Math.Abs(extremeInverse / tinyPin - 1) < 1e-12, "display=" + extremeDisplay + " inverse=" + extremeInverse);
        Check("extreme band is scaled without product overflow", Math.Abs(extreme.RawDeltaFromVolts(100) / tinyPin - 1) < 1e-12);
        var edgeAtExtreme = new EdgeStreamTrigger(extreme.TriggerLevelFromVolts(100), TriggerEdge.Rising);
        edgeAtExtreme.Feed(0, 0); long beforeExtreme = edgeAtExtreme.Feed(1, .5e-307), hitExtreme = edgeAtExtreme.Feed(2, 1.5e-307);
        Check("extreme trigger level fires at the displayed threshold, not zero", beforeExtreme < 0 && hitExtreme == 2);
        extreme.Configure(1000, ChannelCoupling.DC, false, true, 1e306, 0);
        double invertedExtreme = extreme.Process(new[]{tinyPin})[0];
        Check("extreme inverted channel recovers its finite pin value", Math.Abs(invertedExtreme / -100 - 1) < 1e-12
            && Math.Abs(extreme.RawFromVolts(invertedExtreme) / tinyPin - 1) < 1e-12);
        extreme.Configure(1, ChannelCoupling.DC, false, false, 1e308, -1e308);
        bool finiteProduct = Math.Abs(extreme.RawFromVolts(1e308) - 2) < 1e-12;
        extreme.Configure(1000, ChannelCoupling.DC, false, false, 1e306, -1e308);
        bool infiniteProduct = Math.Abs(extreme.RawFromVolts(1e308) - .2) < 1e-12;
        Check("opposite finite offset and level avoid overflow before division", finiteProduct && infiniteProduct);
        string[] names={"edge","pulse","window","runt","glitch","timeout","Nth","rise time","fall time","sequence","event count","setup/hold"};
        for(int type=0;type<=11;type++)
        {
            bool ok=true; int total=0; string detail="";
            for(int variant=0;variant<3;variant++) for(int data=0;data<2;data++)
            {
                int hits;string error;bool equal=Compare(type,true,data!=0,variant,out hits,out error);total+=hits;
                if(!equal && detail.Length==0)detail="variant="+variant+" dataInvert="+data+" "+error;
                ok &= equal;
            }
            Check("inverted "+names[type]+" trigger equals independent displayed-domain reference",ok && total>0,"reference hits="+total+" "+detail);
        }
        bool unchanged=true;int nh=0;string why="";
        for(int type=0;type<=11;type++) for(int variant=0;variant<3;variant++)
        {int hits;string e;bool equal=Compare(type,false,false,variant,out hits,out e);nh+=hits;if(!equal&&why.Length==0)why="type="+type+" "+e;unchanged &= equal;}
        Check("non-inverted scaled/offset trigger families still equal displayed-domain reference",unchanged && nh>0,"reference hits="+nh+" "+why);
        foreach (TriggerCoupling coupling in new[] { TriggerCoupling.NoiseReject, TriggerCoupling.HfReject })
        {
            bool ok=true; int hits=0; string detail="";
            for(int variant=0;variant<3;variant++) for(int inv=0;inv<2;inv++)
            { int n; string e; bool equal=Compare(0,inv!=0,false,variant,out n,out e,coupling); hits+=n;
              if(!equal&&detail.Length==0) detail="variant="+variant+" invert="+inv+" "+e; ok &= equal; }
            Check("edge "+coupling+" scales its band and respects display polarity",ok && hits>0,"reference hits="+hits+" "+detail);
        }
        Console.WriteLine("SCOPE INVERT: "+pass+" passed / "+fail+" failed; synthetic only"); return fail==0?0:1;
    }
}
