using System;
using Enf.OcsFFT.App.Services;

internal static class Program
{
    private static int Main()
    {
        string app = "/app/Enf.OcsFFT.App.exe";
        bool ok = FirewallGate.ResolveApplicationPath(app, "Enf.OcsFFT.App") == app
            && FirewallGate.ResolveApplicationPath(app, "enf.ocsfft.app") == app
            && FirewallGate.ResolveApplicationPath("/app/Enf.OcsFFT.App.dll", "Enf.OcsFFT.App") == null
            && FirewallGate.ResolveApplicationPath("/runtime/dotnet.exe", "Enf.OcsFFT.App") == null
            && FirewallGate.ResolveApplicationPath("/other/Other.exe", "Enf.OcsFFT.App") == null
            && FirewallGate.ResolveApplicationPath(null, "Enf.OcsFFT.App") == null
            && FirewallGate.ResolveApplicationPath(app, null) == null;
        Console.WriteLine(ok ? "PASS: apphost identity; managed DLL and shared host refused"
                             : "FAIL: executable identity");
        return ok ? 0 : 1;
    }
}
