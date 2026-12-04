// =====================================================================
// ENF OcsFFT — Core / Automation / ScpiResource.cs
// ---------------------------------------------------------------------
// A VISA resource string, parsed without requiring VISA.
//
// The point is that a laboratory full of instruments is described by the
// same handful of strings everywhere -- PyVISA, MATLAB, LabVIEW, and now
// here -- so accepting the real syntax is worth more than inventing a
// friendlier one:
//
//   TCPIP0::192.168.1.50::INSTR            (a VXI-11 / HiSLIP session)
//   TCPIP0::192.168.1.50::5025::SOCKET     (the raw socket, port matters)
//   TCPIP0::hostname::inst0::INSTR
//   ASRL1::INSTR                           (serial; VISA-only, refused here)
//   GPIB0::12::INSTR                       (VISA-only, refused here)
//
// Two refusals are deliberate and named:
//   * SOCKET without a port is NOT defaulted. Silently trying 5025 when
//     the user wrote nothing would hide a typo behind a hang.
//   * ASRL/GPIB need a VISA runtime this program does not ship. Saying so
//     is better than a connection attempt that fails with "not found".
// =====================================================================
using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>One parsed resource name.</summary>
    public sealed class ScpiResource
    {
        public bool IsValid;
        /// <summary>Why the string was refused, in words the user can act on.</summary>
        public string Problem = "";

        /// <summary>"TCPIP" | "ASRL" | "GPIB" | "USB" ... upper-cased.</summary>
        public string InterfaceClass = "";
        /// <summary>The board/interface index before the first "::" (0 when absent).</summary>
        public int Board;
        /// <summary>Host name or address for TCPIP.</summary>
        public string Host = "";
        /// <summary>True when the resource ends in ::SOCKET (raw TCP).</summary>
        public bool IsSocket;
        /// <summary>The host port for SOCKET; 0 when not given (and then the
        /// resource is invalid -- see the header).</summary>
        public int Port;
        /// <summary>True when this program can open it itself.</summary>
        public bool CanOpenDirectly;

        public const int DefaultSocketPort = 5025;

        public static ScpiResource Parse(string text)
        {
            var r = new ScpiResource();
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                r.Problem = "the resource name is empty";
                return r;
            }

            string s = text.Trim();
            string[] parts = s.Split(new[] { "::" }, StringSplitOptions.None);

            // parts[0] = "TCPIP0", "TCPIP", "ASRL12", "GPIB0" ...
            string head = parts[0];
            int cut = head.Length;
            for (int i = 0; i < head.Length; i++)
                if (!char.IsLetter(head[i])) { cut = i; break; }
            string cls = head.Substring(0, cut).ToUpperInvariant();
            string indexText = head.Substring(cut);
            int board = 0;
            if (indexText.Length > 0 && !int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out board))
            {
                r.Problem = "'" + head + "' does not end in an interface number";
                return r;
            }
            r.InterfaceClass = cls;
            r.Board = board;

            if (cls == "TCPIP")
            {
                // TCPIP[board]::host[::port[::SOCKET]] or TCPIP[board]::host::inst0::INSTR
                if (parts.Length < 3)
                {
                    r.Problem = "a TCPIP resource needs a host: TCPIP0::<host>::<port>::SOCKET";
                    return r;
                }
                r.Host = parts[1];
                if (r.Host.Length == 0)
                {
                    r.Problem = "a TCPIP resource has an empty host";
                    return r;
                }

                bool socket = false;
                for (int i = 2; i < parts.Length; i++)
                    if (string.Equals(parts[i], "SOCKET", StringComparison.OrdinalIgnoreCase)) socket = true;

                r.IsSocket = socket;
                if (socket)
                {
                    // The port is the part BEFORE ::SOCKET.
                    int port = 0;
                    bool havePort = false;
                    for (int i = 2; i < parts.Length; i++)
                    {
                        if (string.Equals(parts[i], "SOCKET", StringComparison.OrdinalIgnoreCase)) break;
                        if (int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out port))
                        {
                            havePort = true;
                            break;
                        }
                    }
                    if (!havePort)
                    {
                        r.Problem = "a SOCKET resource must name its port (TCPIP0::"
                            + r.Host + "::" + DefaultSocketPort.ToString(CultureInfo.InvariantCulture)
                            + "::SOCKET); it is not assumed, so a typo cannot hang";
                        return r;
                    }
                    r.Port = port;
                }
                r.CanOpenDirectly = socket;
                if (!socket)
                {
                    r.Problem = "VXI-11/HiSLIP resources need a VISA runtime; this program speaks "
                              + "TCPIP raw sockets (TCPIP0::" + r.Host + "::"
                              + DefaultSocketPort.ToString(CultureInfo.InvariantCulture) + "::SOCKET)";
                }
                r.IsValid = socket;
                return r;
            }

            if (cls == "ASRL" || cls == "GPIB" || cls == "USB")
            {
                r.Problem = cls + " needs a VISA runtime, which this program does not ship; "
                          + "use the instrument's network or serial bridge if it has one";
                return r;
            }

            r.Problem = "unknown interface class '" + cls + "'";
            return r;
        }

        /// <summary>The canonical SOCKET form, for logging the session that was opened.</summary>
        public string Canonical()
        {
            if (InterfaceClass == "TCPIP" && IsSocket)
                return "TCPIP" + Board.ToString(CultureInfo.InvariantCulture) + "::" + Host + "::"
                     + Port.ToString(CultureInfo.InvariantCulture) + "::SOCKET";
            return InterfaceClass + Board.ToString(CultureInfo.InvariantCulture);
        }
    }
}
