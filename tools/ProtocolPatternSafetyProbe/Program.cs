// Product parser/matcher on synthetic decoder events, including invalid
// ingress bypassing UnifiedCapture.Validate. No WPF, physical LA or board.
using System;
using System.Text;
using Enf.OcsFFT.Core.Capture;
internal static class PatternSafety
{
    static int pass,fail;
    static void Check(string name,bool ok,string detail=""){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name+" "+detail);if(ok)pass++;else fail++;}
    static bool Reject(string text){try{ProtocolPattern.Parse(text);return false;}catch(ArgumentException){return true;}}
    static bool Exact(string text,params byte[] expected){try{byte[] a=ProtocolPattern.Parse(text).Bytes;if(a.Length!=expected.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=expected[i])return false;return true;}catch(ArgumentException){return false;}}
    static CaptureEvent Row(UnifiedCapture c,double t,string label,string group,string src="spi-mosi")
    {
        var e=c.AddSpanEvent(t,t+0.001,DecodeEvents.Kind,src,label);e.FrameGroup=group;e.Lane=1;return e;
    }
    static int Find(UnifiedCapture c,string bytes)
    {var p=ProtocolPattern.Parse(bytes);p.Source="spi-mosi";return ProtocolMatcher.Find(new EventDatabase(c),p).Count;}
    static bool InvalidEnd(double end,bool scoped)
    {
        string g=scoped?"frame":null;
        var c=new UnifiedCapture();Row(c,.01,"0x55",g);var e=Row(c,.02,"0x33",g);e.EndSeconds=end;
        return Find(c,"33")==0 && Find(c,"55 33")==0;
    }
    static bool InvalidBreaks(double end,bool scoped)
    {
        string g=scoped?"frame":null;
        var c=new UnifiedCapture();Row(c,.01,"0x55",g);var e=Row(c,.02,"0x66",g);e.EndSeconds=end;Row(c,.03,"0x33",g);
        return Find(c,"66")==0 && Find(c,"55 33")==0;
    }
    static int Main()
    {
        string[] bad={null,"","  ","0x","0X","0x 55","11 0x","0x,55","0x;56","0x0x55","12 0x0X44","0xZ","A-5"};
        int accepted=0;string names="";foreach(string s in bad)if(!Reject(s)){accepted++;names+="["+(s??"null")+"]";}
        Check("malformed hex patterns never silently shorten or trigger",accepted==0,"accepted="+accepted+" "+names);
        Check("old spaced, prefixed, compact and single-nibble forms stay compatible",
            Exact("55 33",0x55,0x33)&&Exact("0x55,0X33",0x55,0x33)&&Exact("5533",0x55,0x33)
            &&Exact("A 5",0x0a,0x05)&&Exact("0x1;0xa",0x01,0x0a)&&Exact("0x0055",0,0x55));
        var rng=new Random(513);int wrong=0,invalidAccepted=0;
        for(int trial=0;trial<10000;trial++)
        {
            int count=1+rng.Next(8);var expected=new byte[count];var sb=new StringBuilder();
            string[] separators={" ",",",";","\t",""};
            for(int i=0;i<count;i++)
            {
                if(i>0)sb.Append(separators[rng.Next(separators.Length)]);
                if(rng.Next(2)==0)sb.Append(rng.Next(2)==0?"0x":"0X");
                expected[i]=(byte)rng.Next(256);sb.Append(expected[i].ToString("X2"));
            }
            string valid=sb.ToString();if(!Exact(valid,expected))wrong++;
            if(!Reject(valid+";0x"))invalidAccepted++;
            if(!Reject(valid+" 0x0x55"))invalidAccepted++;
        }
        Check("10000 generated well-formed byte patterns keep exact values",wrong==0,"mismatches="+wrong);
        Check("20000 generated dangling or nested prefixes are refused",invalidAccepted==0,"bad-cases="+invalidAccepted);
        double[] ends={double.NaN,double.PositiveInfinity,double.NegativeInfinity,.019};
        string[] descriptions={"NaN","+Infinity","-Infinity","end-before-start"};
        for(int i=0;i<ends.Length;i++)foreach(bool scoped in new[]{false,true})
        {
            Check(descriptions[i]+" byte is not searchable "+(scoped?"scoped":"legacy"),InvalidEnd(ends[i],scoped));
            Check(descriptions[i]+" is a sequence wall "+(scoped?"scoped":"legacy"),InvalidBreaks(ends[i],scoped));
        }
        foreach(bool scoped in new[]{false,true})
        {
            string g=scoped?"frame":null;var c=new UnifiedCapture();var a=Row(c,.01,"0x55",g);a.EndSeconds=null;
            var b=Row(c,.02,"0x33",g);b.EndSeconds=.02;
            Check("point and finite zero-width events remain searchable "+(scoped?"scoped":"legacy"),Find(c,"55 33")==1);
        }
        var mixed=new UnifiedCapture();Row(mixed,.01,"0x55","A");var badOther=Row(mixed,.015,"0x66","B");badOther.EndSeconds=double.NaN;Row(mixed,.02,"0x33","A");
        Check("invalid row in another explicit frame does not erase healthy frame",Find(mixed,"55 33")==1 && Find(mixed,"66")==0);
        Console.WriteLine("PATTERN SAFETY: "+pass+" passed / "+fail+" failed (synthetic only; no physical SPI proof)");return fail==0?0:1;
    }
}
