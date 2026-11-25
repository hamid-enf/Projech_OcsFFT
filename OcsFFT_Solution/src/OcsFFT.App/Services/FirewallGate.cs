// =====================================================================
// ENF OcsFFT — App / Services / FirewallGate.cs
// ---------------------------------------------------------------------------
// R282i (his security verdict — «فایروال ویندوز من چند روز خاموشه این
// اصلاً قابل قبول نیست … فکر نکنم توی سی شارپ نیاز به فایروال خاموش
// داشته باشیم»): the board's UDP stream arrives INBOUND on the listen
// port, and Windows Firewall blocks inbound by default — the bench answer
// until now was "disable the firewall", which is not an answer. The app
// now owns its rule:
//   * QUERY (no elevation): enumerate the firewall policy through the
//     late-bound COM API (HNetCfg.FwPolicy2 — no assembly reference, no
//     COM registration needed by us) and say whether ANY enabled inbound
//     allow-rule covers our UDP port.
//   * ADD (one UAC confirmation): the app relaunches ITSELF elevated
//     with --add-enf-firewall-rule <port> (App.OnStartup handles it,
//     adds the rule through HNetCfg.FWRule, reports, exits). The
//     firewall stays ON — exactly his order.
// Reflection-only (System.Reflection + COM IDispatch): no `dynamic`, no
// Microsoft.CSharp dependency, no COM references in the project files.
// =====================================================================

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Enf.OcsFFT.App.Services
{
    public static class FirewallGate
    {
        /// <summary>The rule's name — one per port, idempotent by name.</summary>
        public const string RuleNamePrefix = "ENF OcsFFT UDP";

        private static object GetProp(object com, string name)
        {
            return com.GetType().InvokeMember(name,
                BindingFlags.GetProperty, null, com, null);
        }

        private static void SetProp(object com, string name, object value)
        {
            com.GetType().InvokeMember(name,
                BindingFlags.SetProperty, null, com, new object[] { value });
        }

        /// <summary>Does a comma/'*' port list cover the port? ("*", "50000",
        /// "50000-50010", "50000, 50001" — the firewall's own syntaxes.)</summary>
        private static bool CoversPort(string list, int port)
        {
            if (string.IsNullOrEmpty(list)) return false;
            list = list.Trim();
            if (list == "*") return true;
            var parts = new List<string>(list.Split(','));   // the split's own list (the BCL-usings law)
            foreach (string part in parts)
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                int dash = p.IndexOf('-');
                if (dash > 0)
                {
                    int lo, hi;
                    if (int.TryParse(p.Substring(0, dash), out lo)
                        && int.TryParse(p.Substring(dash + 1), out hi)
                        && port >= lo && port <= hi) return true;
                }
                else if (p == "*" || p == port.ToString(
                    System.Globalization.CultureInfo.InvariantCulture))
                {
                    return true;
                }
            }
            return false;
        }

        // A .NET entry assembly's Location is normally a DLL, not the
        // executable receiving packets. Do not scope a rule to dotnet.exe:
        // that would authorize unrelated managed applications on this port.
        internal static string ResolveApplicationPath(string processPath, string entryAssemblyName)
        {
            if (string.IsNullOrWhiteSpace(processPath) || string.IsNullOrWhiteSpace(entryAssemblyName)) return null;
            if (!string.Equals(Path.GetExtension(processPath), ".exe", StringComparison.OrdinalIgnoreCase)) return null;
            if (!string.Equals(Path.GetFileNameWithoutExtension(processPath), entryAssemblyName,
                StringComparison.OrdinalIgnoreCase)) return null;
            return processPath;
        }

        private static string CurrentApplicationPath()
        {
            try
            {
                Assembly entry = Assembly.GetEntryAssembly();
                if (entry == null) return null;
                using (Process process = Process.GetCurrentProcess())
                    return ResolveApplicationPath(process.MainModule.FileName, entry.GetName().Name);
            }
            catch { return null; }
        }

        /// <summary>Is our inbound UDP port allowed by an enabled rule?
        /// true = covered, false = definitely not, null = cannot query
        /// (non-Windows, the COM API missing, access denied). NEVER
        /// throws — a null answer falls back to the checklist text.</summary>
        public static bool? UdpInboundAllowed(int port)
        {
            try
            {
                string applicationPath = CurrentApplicationPath();
                if (applicationPath == null) return null;
                Type policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (policyType == null) return null;
                object policy = Activator.CreateInstance(policyType);
                object rules = GetProp(policy, "Rules");
                foreach (object rule in (IEnumerable)rules)
                {
                    try
                    {
                        if (!(bool)GetProp(rule, "Enabled")) continue;
                        // NET_FW_RULE_DIRECTION_INBOUND = 1,
                        // NET_FW_ACTION_ALLOW = 1, NET_FW_IP_PROTOCOL_UDP = 17
                        if ((int)GetProp(rule, "Direction") != 1) continue;
                        if ((int)GetProp(rule, "Action") != 1) continue;
                        if ((int)GetProp(rule, "Protocol") != 17) continue;
                        string app = GetProp(rule, "ApplicationName") as string;
                        if (!string.IsNullOrEmpty(app)
                            && !string.Equals(app, applicationPath,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            continue;   // some other app's private rule
                        }
                        if (CoversPort(GetProp(rule, "LocalPorts") as string, port))
                        {
                            return true;
                        }
                    }
                    catch (TargetInvocationException)
                    {
                        // a rule that hides a property (store apps etc.) — skip it
                    }
                    catch (COMException)
                    {
                        continue;
                    }
                }
                return false;
            }
            catch
            {
                return null;   // honest: we could not ask the firewall
            }
        }

        /// <summary>Add the inbound UDP allow-rule (ELEVATED context only —
        /// App.OnStartup's --add-enf-firewall-rule path). R86 (S17d-01):
        /// the rule is SCOPED — ApplicationName = this exe (only our
        /// binary rides it) and RemoteAddresses = the board's address
        /// (only the board's host) — the surface cut his report asked
        /// for. A missing/invalid board address REFUSES: never an
        /// any-host rule again. Idempotent by name: re-adding the same
        /// name replaces cleanly. Returns null on success, the failure
        /// reason otherwise.</summary>
        public static string TryAddInboundUdpRule(int port, string remoteAddresses)
        {
            if (string.IsNullOrWhiteSpace(remoteAddresses))
            {
                return "no board address given — an any-host firewall rule is refused (the stream pin needs the board's IP).";
            }
            string remote = remoteAddresses.Trim();
            System.Net.IPAddress parsed;
            if (!System.Net.IPAddress.TryParse(remote, out parsed))
            {
                return "'" + remoteAddresses + "' is not an IP address — the rule is refused.";
            }
            string applicationPath = CurrentApplicationPath();
            if (applicationPath == null)
                return "the application is not running as its own executable; launch the app's .exe, not dotnet.exe. No broader rule was added.";
            try
            {
                Type ruleType = Type.GetTypeFromProgID("HNetCfg.FWRule");
                Type policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (ruleType == null || policyType == null)
                {
                    return "the Windows Firewall COM API is not available on this system.";
                }
                object rule = Activator.CreateInstance(ruleType);
                SetProp(rule, "Name", RuleNamePrefix + " " + port.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
                SetProp(rule, "Description",
                    "Inbound UDP for the ENF Instrument Studio board stream (the oscilloscope's link). "
                    + "Added by the app itself — the firewall stays ON.");
                SetProp(rule, "Direction", 1);      // NET_FW_RULE_DIRECTION_INBOUND
                SetProp(rule, "Action", 1);          // NET_FW_RULE_ACTION_ALLOW
                SetProp(rule, "Protocol", 17);       // NET_FW_IP_PROTOCOL_UDP
                SetProp(rule, "LocalPorts", port.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
                SetProp(rule, "Enabled", true);
                // R86 (S17d-01): the rule names ITS TWO WALLS — only this
                // binary (ApplicationName) and only the board's host
                // (RemoteAddresses). The firewall never again opens the
                // port to every app on every host.
                SetProp(rule, "ApplicationName", applicationPath);
                SetProp(rule, "RemoteAddresses", remote);
                // NET_FW_PROFILE_ALL = 0x7FFFFFFF — every profile STAYS
                // (the bench's ICS adapter 192.168.137.x is classified
                // PUBLIC by Windows; a Private|Domain-only rule would cut
                // the real stream — the SENDER pin is the wall, not the
                // profile).
                SetProp(rule, "Profiles", 0x7FFFFFFF);
                object policy = Activator.CreateInstance(policyType);
                object rules = GetProp(policy, "Rules");
                rules.GetType().InvokeMember("Add",
                    BindingFlags.InvokeMethod, null, rules, new object[] { rule });
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>The elevation dance: relaunch THIS exe with the rule
        /// request; Windows raises the UAC prompt. R86: the args carry
        /// the BOARD'S ADDRESS too — the child scopes the rule to it.
        /// Returns true when the elevated child started (the child adds
        /// the rule, reports and exits on its own).</summary>
        public static bool LaunchElevatedRuleAdd(int port, string boardIp)
        {
            try
            {
                string exe = CurrentApplicationPath();
                if (exe == null) return false;
                var info = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "--add-enf-firewall-rule " + port.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                        + " " + (boardIp ?? "").Trim(),
                    Verb = "runas",
                    UseShellExecute = true
                };
                Process.Start(info);
                return true;
            }
            catch
            {
                return false;   // UAC declined or launch failed
            }
        }
    }
}
