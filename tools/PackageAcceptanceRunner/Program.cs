using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using Enf.OcsFFT.Core;

internal static class PackageAcceptanceRunner
{
    // Deliberately compose App contracts without starting the production
    // login, hardware acquisition, firewall helpers or persistent user config.
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length!=0)
        {
            Console.Error.WriteLine("No arguments accepted: this runner always exercises the whole Circuit Laboratory section plus all requested App package contracts.");
            return 2;
        }
        var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        Type evidence=null;
        object runIdentity=null;
        string evidenceDirectory=Path.Combine("package-render-evidence",
            "run-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
        try
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary {
                Source=new Uri("/Enf.OcsFFT.App;component/Themes/Dark.xaml",UriKind.Relative)});
            Assembly assembly=typeof(Enf.OcsFFT.App.Views.CircuitLabWindow).Assembly;
            runIdentity=EvidenceRunIdentity.Capture(assembly);
            System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            evidence=assembly.GetType("Enf.OcsFFT.App.Lab.PackageRenderEvidence",true);
            Invoke(evidence,"Begin",evidenceDirectory);
            Type families=assembly.GetType("Enf.OcsFFT.App.LibraryFamilyPackageTests",true);
            string[] names=(string[])families.GetField("Families",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            var registered=new List<string>();
            foreach(string family in names)
            {
                string captured=family;
                string name="Per-entry package and placement contracts / "+captured;
                SelfTestHost.RegisterExternal(name,"Circuit Laboratory",()=>Invoke(families,"Run",captured));
                registered.Add(name);
            }
            foreach(string typeName in new[] {"PackageAssetVisualTests","DiscretePackageGeometryTests","BenchInstrumentUiTests","AllRetainedExteriorHeadingTests","ActualPackageRenderHeadingTests","ActualInstrumentHeadingTests","PackageHeadingComparisonTests","PackageMaterialSignatureTests","PackageTriangleSurfaceTests","PackagePoseChecksTests","ReportedPackageRegressionTests"})
            {
                Type type=assembly.GetType("Enf.OcsFFT.App."+typeName,true);
                string captured=typeName;
                SelfTestHost.RegisterExternal(captured,"Circuit Laboratory",()=>Invoke(type,"Run"));
                registered.Add(captured);
            }
            Console.WriteLine("WINDOWS WPF/GEOMETRY CONTRACT RUN — not manual visual or hardware acceptance");
            var result=SelfTestHost.RunAll(Console.WriteLine,"Circuit Laboratory");
            Invoke(evidence,"Complete");
            var summary=new {
                verdict=result.Failed==0?"AUTOMATED_CONTRACTS_PASSED_VISUAL_ACCEPTANCE_PENDING":"AUTOMATED_CONTRACTS_FAILED",
                passed=result.Passed,failed=result.Failed,failures=result.Failures,
                appCasesRegistered=registered,
                actualMeshEvidenceDirectory=evidenceDirectory,
                evidenceIdentity=runIdentity,
                assembly=assembly.GetName().Version.ToString(),
                runtime=System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                os=System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                manualVisualAcceptance="NOT PERFORMED",
                mouseKeyboardWorkflowAcceptance="NOT PERFORMED",
                manufacturerOrHardwareQualification="NOT CLAIMED",
                note="A valid beside-board fallback is not a breadboard seating pass. This report is not a universal feature/stability certificate."
            };
            File.WriteAllText("package-contract-results.json",JsonSerializer.Serialize(summary,new JsonSerializerOptions {WriteIndented=true}));
            return result.Failed==0?0:1;
        }
        catch(Exception error)
        {
            Console.Error.WriteLine(error);
            File.WriteAllText("package-contract-results.json",JsonSerializer.Serialize(new {
                verdict="RUNNER_FAILED",error=error.ToString(),evidenceIdentity=runIdentity,
                actualMeshEvidenceDirectory=evidenceDirectory,manualVisualAcceptance="NOT PERFORMED"
            },new JsonSerializerOptions {WriteIndented=true}));
            return 1;
        }
        finally
        {
            try
            {
                if(evidence!=null) Invoke(evidence,"Complete");
            }
            catch(Exception captureError) { Console.Error.WriteLine("Evidence finalization failed: "+captureError); }
            app.Shutdown();
        }
    }
    private static void Invoke(Type type,string method,params object[] arguments)
    {
        var body=type.GetMethod(method,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)
            ??throw new InvalidOperationException("Missing real App test: "+type.FullName+"."+method);
        try { body.Invoke(null,arguments); }
        catch(TargetInvocationException error) { throw error.InnerException??error; }
    }
}
