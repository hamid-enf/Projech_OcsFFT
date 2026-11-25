// Extracted FindPattern handler; fake text controls and navigation, not WPF.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Capture;
internal sealed class SearchHarness
{
    public sealed class Box { public string Text=""; }
    private EventDatabase _events;
    private readonly Box PatternBox=new Box(),SearchStatus=new Box();
    private List<ProtocolMatch> _patternMatches=new List<ProtocolMatch>();
    private int _patternMatchIndex=-1;
    public int JumpCount;
    private void JumpToNextPatternMatch(){JumpCount++;_patternMatchIndex=0;}
    // INSERT_HELPER
    // INSERT_METHOD
    public void Set(EventDatabase events){_events=events;}
    public void Find(string text){PatternBox.Text=text;FindPattern();}
    public int Count{get{return _patternMatches.Count;}}
    public int Index{get{return _patternMatchIndex;}}
    public string Status{get{return SearchStatus.Text;}}
}
internal static class SearchUiTest
{
    static int pass,fail;
    static void Check(string n,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)pass++;else fail++;}
    static void Add(UnifiedCapture c,double t,int value){var e=c.AddSpanEvent(t,t+.001,DecodeEvents.Kind,"spi-mosi","0x"+value.ToString("X2"));e.Lane=1;}
    static int Main()
    {
        var c=new UnifiedCapture();Add(c,.01,0x55);Add(c,.02,0x33);
        var u=new SearchHarness();u.Set(new EventDatabase(c));u.Find("55 33");
        Check("valid hex search still navigates",u.Count==1&&u.JumpCount==1);
        u.Find("55 0x");
        Check("dangling hex prefix reports bad hex and clears old matches",u.Count==0&&u.Index==-1&&u.Status.StartsWith("bad hex")&&u.JumpCount==1);
        u.Find("0x0x55");Check("nested hex prefix is not silently searched as a byte or literal",u.Count==0&&u.Status.StartsWith("bad hex"));
        int before=u.JumpCount;c=new UnifiedCapture();Add(c,.01,0x48);Add(c,.02,0x69);u.Set(new EventDatabase(c));u.Find("Hi");
        Check("ordinary printable text fallback still works",u.Count==1&&u.JumpCount==before+1);
        c=new UnifiedCapture();Add(c,.01,0x30);Add(c,.02,0x78);Add(c,.03,0x5a);u.Set(new EventDatabase(c));
        int after=u.JumpCount;u.Find("0xZ");Check("historical printable non-hex literal fallback remains searchable",u.Count==1&&u.JumpCount==after+1);
        u.Find("");Check("clearing input clears results and status",u.Count==0&&u.Index==-1&&u.Status=="");
        Console.WriteLine("PATTERN SEARCH FAKE UI: "+pass+" passed / "+fail+" failed (actual handler; no WPF)");return fail==0?0:1;
    }
}
