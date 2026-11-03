// Actual generation helper is inserted verbatim; fake fields, not WPF.
using System;
using System.Threading;
internal sealed class HintHarness
{
    int _boardFaultGeneration; bool _running;
    // INSERT_METHOD
    public void Set(int generation,bool running){_boardFaultGeneration=generation;_running=running;}
    public bool Accept(int ticket){return CanApplyTeardownHint(ticket);}
}
internal static class UiHarness
{
    static int pass,fail;
    static void Check(string n,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)pass++;else fail++;}
    static int Main()
    {
        var x=new HintHarness();x.Set(5,false);Check("same stopped run permits its verdict",x.Accept(5));
        x.Set(5,true);Check("active run does not accept teardown verdict",!x.Accept(5));
        x.Set(6,true);Check("old run verdict cannot affect newer active run",!x.Accept(5));
        x.Set(7,false);Check("old run verdict cannot affect newer stopped run",!x.Accept(5));
        x.Set(8,false);Check("closed or retired ticket is stale",!x.Accept(7));
        Console.WriteLine("STOP VERDICT FAKE UI: "+pass+" passed / "+fail+" failed (extracted helper; not WPF)");return fail==0?0:1;
    }
}
