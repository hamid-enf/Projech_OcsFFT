using System;
using System.Threading.Tasks;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
namespace Enf.OcsFFT.App
{
    internal static class LabDiagnosticLogTests
    {
        internal static void Run()
        {
            using(var log=new LabDiagnosticLog(false))
            {
                log.Write(LabLogLevel.Debug,"test.debug","debug-only");
                log.Write(LabLogLevel.Warning,"test.warning","line1\nline2");
                log.Write(LabLogLevel.Error,"test.error","fault",new InvalidOperationException("sentinel failure"));
                string all=log.Snapshot(LabLogLevel.Debug),errors=log.Snapshot(LabLogLevel.Error);
                SelfTestHost.Check(all.Contains("debug-only")&&all.Contains("line1\\nline2")&&all.Contains("sentinel failure")&&
                    !errors.Contains("debug-only")&&!errors.Contains("line1")&&errors.Contains("test.error")&&log.FilePath=="",
                    "lab diagnostics: level filter, escaped multiline errors and explicit memory-only mode");
                long version=log.Version;
                Parallel.For(0,200,i=>log.Write(LabLogLevel.Info,"parallel","entry="+i));
                SelfTestHost.Check(log.Version==version+200,"lab diagnostics: concurrent writers publish distinct entries without losing version increments");
                for(int i=0;i<1800;i++) log.Write(LabLogLevel.Info,"bounded","payload-"+i);
                string recent=log.Snapshot(LabLogLevel.Debug);
                SelfTestHost.Check(!recent.Contains("payload-0\n")&&!recent.Contains("debug-only")&&recent.Contains("payload-1799")&&recent.Length<600000,
                    "lab diagnostics: memory ring retains recent tail within bounded size");
                log.Dispose(); version=log.Version;
                log.Write(LabLogLevel.Error,"closed","must-not-appear");
                SelfTestHost.Check(log.Version==version&&!log.Snapshot(LabLogLevel.Debug).Contains("must-not-appear"),
                    "lab diagnostics: disposal is idempotent and late worker writes are ignored");
            }
        }
    }
}
