// =====================================================================
// ENF OcsFFT — Transport / PortEnumerator.cs
// ---------------------------------------------------------------------------
// Port enumeration with friendly descriptions ("COM7 — STMicroelectronics
// STLink Virtual COM Port"). Names come from the serial driver; descriptions
// from WMI, which can take a few hundred milliseconds — callers run this on
// a background thread.
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Management;
using System.Text;

namespace Enf.OcsFFT.Transport
{
    public sealed class PortInfo
    {
        public string Name = "";
        public string Description = "";
        public string DeviceId = "";

        public string DisplayName
        {
            get
            {
                return string.IsNullOrEmpty(Description)
                    ? Name
                    : Name + " — " + Description;
            }
        }
    }

    public static class PortEnumerator
    {
        /// <summary>
        /// All serial ports, sorted by port number (COM2 before COM10) with
        /// best-effort friendly descriptions.
        /// </summary>
        public static List<PortInfo> GetPorts()
        {
            var ports = new Dictionary<string, PortInfo>(StringComparer.OrdinalIgnoreCase);

            string[] names;
            try
            {
                names = SerialPort.GetPortNames();
            }
            catch (Exception)
            {
                names = new string[0];
            }

            foreach (string rawName in names)
            {
                string name = Normalize(rawName);
                if (name.Length == 0) continue;
                if (!ports.ContainsKey(name))
                {
                    ports[name] = new PortInfo { Name = name };
                }
            }

            AttachDescriptions(ports);

            var list = new List<PortInfo>(ports.Values);
            list.Sort((a, b) => PortSortKey(a.Name).CompareTo(PortSortKey(b.Name)));
            return list;
        }

        private static string Normalize(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return "";
            // Some setups (Mono) return paths like /dev/ttyS0 or \\.\COM10.
            string name = rawName.Trim();
            int lastSlash = name.LastIndexOfAny(new[] { '/', '\\' });
            if (lastSlash >= 0 && lastSlash + 1 < name.Length)
            {
                name = name.Substring(lastSlash + 1);
            }
            name = name.TrimEnd('.', ':');
            return name.ToUpperInvariant();
        }

        private static void AttachDescriptions(Dictionary<string, PortInfo> ports)
        {
            try
            {
#pragma warning disable CA1416
                // Win32_SerialPort covers most classic ports and many USB CDC.
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, Caption, PNPDeviceID, DeviceID FROM Win32_SerialPort"))
                {
                    foreach (ManagementBaseObject item in searcher.Get())
                    {
                        string deviceId = Convert.ToString(item["DeviceID"]);
                        string name = Normalize(deviceId);
                        if (name.Length == 0 || !ports.ContainsKey(name)) continue;

                        PortInfo info = ports[name];
                        string caption = Convert.ToString(item["Caption"]);
                        string wmiName = Convert.ToString(item["Name"]);
                        string pnp = Convert.ToString(item["PNPDeviceID"]);

                        info.Description = Clean(caption);
                        if (string.IsNullOrEmpty(info.Description) ||
                            string.Equals(info.Description, name, StringComparison.OrdinalIgnoreCase))
                        {
                            info.Description = Clean(wmiName);
                        }
                        info.DeviceId = Clean(pnp);
                    }
                }
#pragma warning restore CA1416
            }
            catch (Exception)
            {
                // WMI disabled/filtered on hardened systems: names still work.
            }
        }

        private static string Clean(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            string cleaned = value.Trim();
            // "(COM7)" suffixes are redundant next to the port name.
            if (cleaned.EndsWith(")", StringComparison.Ordinal) && cleaned.IndexOf('(') >= 0)
            {
                int open = cleaned.LastIndexOf('(');
                if (open > 0)
                {
                    string candidate = cleaned.Substring(0, open).Trim();
                    if (candidate.Length > 0) cleaned = candidate;
                }
            }
            return cleaned;
        }

        private static int PortSortKey(string name)
        {
            int digits = 0;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c >= '0' && c <= '9')
                {
                    digits = digits * 10 + (c - '0');
                }
                else if (digits > 0)
                {
                    break;
                }
            }
            return digits;
        }
    }
}
