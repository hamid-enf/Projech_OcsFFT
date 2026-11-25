// =====================================================================
// ENF OcsFFT — Core / HostIdentity.cs
// ---------------------------------------------------------------------------
// R282at-B34 (the Claude report's D4 finding — adopted): the startup log
// never named the machine it ran on. Every crash-hunting session then had
// to ASK which GPU/driver/Windows build was under the dying process. This
// one line closes that: adapter name, driver version, VRAM, Windows
// build, GC mode — logged once at startup, cheap (one WMI sweep), and
// failure-tolerant (a WMI hiccup logs "unknown", never blocks startup).
//
// R282at-B35 (his compiler caught it — the CS1056 class): this file once
// carried a DOUBLE BOM (a real one plus the characters "\u00ef\u00bb\u00bf"
// as text), which killed the Core build on his machine and cascaded into
// every downstream project (CS0006) and every App XAML namespace (MC3074).
// The sandbox cannot compile — so the battery's BOM check now detects the
// double/garbage BOM class too, not just the missing one.
// =====================================================================

using System;
using System.Management;   // in-box on net472; on net10 this becomes the System.Management package (MIGRATION_NET10.md)

namespace Enf.OcsFFT.Core
{
    /// <summary>The one-line machine identity for the startup log — the
    /// crash-hunt's standing question ("which GPU/driver was it?") answered
    /// by the log itself.</summary>
    public static class HostIdentity
    {
        /// <summary>Adapter name, driver version, VRAM, Windows build, GC
        /// mode. Every part degrades to "unknown" on failure — this line
        /// must never crash a startup.</summary>
        public static string Describe()
        {
            string os = "OS unknown";
            string gpu = "GPU unknown";
            try
            {
                os = Environment.OSVersion.VersionString;
            }
            catch (Exception) { }
            try
            {
#pragma warning disable CA1416
                using (var searcher = new ManagementObjectSearcher(
                    "select Name, DriverVersion, AdapterRAM from Win32_VideoController"))
                {
                    var parts = new System.Collections.Generic.List<string>();
                    foreach (ManagementObject mo in searcher.Get())
                    {
                        string name = mo["Name"] as string ?? "?";
                        string drv = mo["DriverVersion"] as string ?? "?";
                        string vram = "unknown VRAM";
                        try
                        {
                            object ram = mo["AdapterRAM"];
                            if (ram != null) vram = ((uint)ram >> 20) + " MB VRAM";
                        }
                        catch (Exception) { }   // some drivers report garbage types — the rest still logs
                        parts.Add(name + " · driver " + drv + " · " + vram);
                    }
                    if (parts.Count > 0) gpu = string.Join(" | ", parts);
                }
#pragma warning restore CA1416
            }
            catch (Exception)
            {
                gpu = "GPU unknown (WMI unavailable)";
            }
            string gc = "GC workstation";
            try
            {
                gc = System.Runtime.GCSettings.IsServerGC ? "GC server" : "GC workstation";
            }
            catch (Exception) { }
            return os + " · " + (Environment.Is64BitProcess ? "x64" : "x86")
                + " · " + gpu + " · " + gc;
        }
    }
}
