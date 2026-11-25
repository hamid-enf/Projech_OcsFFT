// =====================================================================
// ENF OcsFFT \u2014 Core / Can / CanDatabase.cs
// ---------------------------------------------------------------------------
// R141 (E4.3, the CAN pack opens): the DBC DATABASE \u2014 a deliberate,
// documented subset of the Vector DBC grammar:
//   \u00b7 BO_ <id> <name>: <length> <sender>          \u2014 a message
//   \u00b7 SG_ <name> : <start>|<len>@<e><sign>
//       (<scale>,<offset>) [<min>|<max>] "<unit>"       \u2014 a signal
//     (@1 = Intel/little-endian, @0 = Motorola/big-endian sawtooth
//     numbering; + / \u2212 = unsigned / signed two's complement)
//   \u00b7 VAL_ <id> <signal> <n> "<label>" ... ;       \u2014 value tables
// A single selector M and its mN branches are supported for integer
// selectors with scale 1 and offset 0. Extended/nested multiplexing and
// signal extended value types are refused rather than silently ignored.
// Metadata blocks (VERSION / NS_ / BS_ / BU_ / CM_ / BA_) are skipped
// by design. Every parse error carries its line number.
// Goldens mirrored in Python BEFORE this code (the J1939 EEC1 fixture).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Can
{
    /// <summary>Simple (single-selector) DBC multiplex role.</summary>
    public enum CanMultiplexRole { None, Selector, Variant }

    /// <summary>One signal definition.</summary>
    public sealed class CanSignal
    {
        public string Name;
        public CanMultiplexRole MultiplexRole;
        /// <summary>The unsigned decimal mN branch value for a Variant.</summary>
        public long MultiplexValue;
        internal int DbcLine;
        public int StartBit;
        public int BitLength;
        /// <summary>true = Intel (little-endian, LSB-numbered),
        /// false = Motorola (big-endian, sawtooth-numbered).</summary>
        public bool IsIntel;
        public bool IsSigned;
        public double Scale = 1.0;
        public double Offset;
        public double Min;
        public double Max;
        public string Unit = "";
        /// <summary>VAL_ value table: raw value -> label (enumerations).</summary>
        public Dictionary<int, string> Choices = new Dictionary<int, string>();
    }

    /// <summary>One message definition.</summary>
    public sealed class CanMessage
    {
        public uint Id;
        public string Name;
        /// <summary>The DLC, in bytes.</summary>
        public int Length;
        public string Sender;
        public List<CanSignal> Signals = new List<CanSignal>();

        // Also used at the decode boundary because the public model is mutable
        // and callers may create messages without parsing a DBC.
        internal CanSignal ValidateMultiplexer(bool reportLine)
        {
            CanSignal selector = null, firstVariant = null;
            foreach (CanSignal signal in Signals)
            {
                if (signal == null) throw new ArgumentException("message has a null signal");
                if (signal.MultiplexRole == CanMultiplexRole.Selector)
                {
                    if (selector != null) MuxError(signal, reportLine, "multiple multiplex selectors require extended multiplexing");
                    selector = signal;
                }
                else if (signal.MultiplexRole == CanMultiplexRole.Variant)
                {
                    if (signal.MultiplexValue < 0) MuxError(signal, reportLine, "multiplex branch must be non-negative");
                    if (firstVariant == null) firstVariant = signal;
                }
                else if (signal.MultiplexRole != CanMultiplexRole.None)
                {
                    MuxError(signal, reportLine, "unknown multiplex role");
                }
            }
            if (selector == null)
            {
                if (firstVariant != null) MuxError(firstVariant, reportLine, "multiplexed signal has no selector M");
                return null;
            }
            // Until non-unity selector scaling semantics are independently
            // verified, reject it rather than select a potentially wrong branch.
            if (selector.Scale != 1.0 || selector.Offset != 0.0)
                MuxError(selector, reportLine, "multiplex selector must have scale 1 and offset 0");
            if (selector.BitLength < 1 || selector.BitLength > 64)
                MuxError(selector, reportLine, "multiplex selector needs 1..64 bits");
            int usableBits = selector.BitLength - (selector.IsSigned ? 1 : 0);
            long largest = usableBits >= 63 ? long.MaxValue : ((1L << usableBits) - 1);
            foreach (CanSignal signal in Signals)
            {
                if (signal.MultiplexRole == CanMultiplexRole.Variant && signal.MultiplexValue > largest)
                    MuxError(signal, reportLine, "multiplex branch value cannot be represented by selector " + selector.Name);
            }
            return selector;
        }

        private static void MuxError(CanSignal signal, bool reportLine, string text)
        {
            throw new ArgumentException((reportLine && signal.DbcLine > 0 ? "DBC line " + signal.DbcLine + ": " : "") + text);
        }
    }

    /// <summary>A parsed DBC database.</summary>
    public sealed class CanDatabase
    {
        private readonly Dictionary<uint, CanMessage> _messages =
            new Dictionary<uint, CanMessage>();

        public int MessageCount
        {
            get { return _messages.Count; }
        }

        public bool TryGetMessage(uint id, out CanMessage message)
        {
            return _messages.TryGetValue(id, out message);
        }

        /// <summary>All messages, by insertion order.</summary>
        public IEnumerable<CanMessage> Messages
        {
            get { return _messages.Values; }
        }

        internal void Add(CanMessage message)
        {
            if (_messages.ContainsKey(message.Id))
            {
                throw new ArgumentException("duplicate message id "
                    + message.Id + " (" + message.Name + ")");
            }
            _messages[message.Id] = message;
        }

        /// <summary>Parse a DBC file's text. Errors carry the line
        /// number ("DBC line N: ...").</summary>
        public static CanDatabase Parse(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            var database = new CanDatabase();
            CanMessage current = null;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                try
                {
                    if (line.StartsWith("BO_ ", StringComparison.Ordinal)
                        || line.StartsWith("BO_\t", StringComparison.Ordinal))
                    {
                        current = ParseMessage(database, line);
                    }
                    else if (line.StartsWith("SG_ ", StringComparison.Ordinal)
                        || line.StartsWith("SG_\t", StringComparison.Ordinal))
                    {
                        ParseSignal(current, line, i + 1);
                    }
                    else if (line.StartsWith("VAL_ ", StringComparison.Ordinal)
                        || line.StartsWith("VAL_\t", StringComparison.Ordinal))
                    {
                        ParseValueTable(database, line);
                    }
                    else if (line.StartsWith("SG_MUL_VAL_ ", StringComparison.Ordinal)
                        || line.StartsWith("SG_MUL_VAL_\t", StringComparison.Ordinal))
                    {
                        // This is signal semantics, not ignorable metadata.
                        // Silently dropping it can activate the wrong branch.
                        throw new ArgumentException("extended multiplexing (SG_MUL_VAL_) is not supported yet");
                    }
                    else if (line.StartsWith("SIG_VALTYPE_ ", StringComparison.Ordinal)
                        || line.StartsWith("SIG_VALTYPE_\t", StringComparison.Ordinal))
                    {
                        // An actual value-type statement changes signal semantics;
                        // never silently decode a declared float as an integer.
                        throw new ArgumentException("extended signal value types (SIG_VALTYPE_) are not supported yet");
                    }
                    // else: metadata (VERSION/NS_/BS_/BU_/CM_/BA_) - skipped
                }
                catch (Exception ex)
                {
                    throw new ArgumentException("DBC line " + (i + 1) + ": "
                        + ex.Message, ex);
                }
            }
            foreach (CanMessage message in database.Messages) message.ValidateMultiplexer(true);
            return database;
        }

        private static CanMessage ParseMessage(CanDatabase database, string line)
        {
            string body = line.Substring(4);
            int colon = body.IndexOf(':');
            if (colon < 0) throw new ArgumentException("BO_ without a ':'");
            string head = body.Substring(0, colon);
            string[] headParts = head.Split(
                new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (headParts.Length < 2)
            {
                throw new ArgumentException("BO_ needs an id and a name");
            }
            string[] tailParts = body.Substring(colon + 1).Trim().Split(
                new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tailParts.Length < 2)
            {
                throw new ArgumentException("BO_ needs a length and a sender");
            }
            var message = new CanMessage
            {
                Id = uint.Parse(headParts[0],
                    System.Globalization.CultureInfo.InvariantCulture),
                Name = headParts[1],
                Length = int.Parse(tailParts[0],
                    System.Globalization.CultureInfo.InvariantCulture),
                Sender = tailParts[1]
            };
            if (message.Length < 0 || message.Length > 8)
            {
                throw new ArgumentException("message " + message.Name
                    + " has an impossible DLC of " + message.Length + " bytes");
            }
            database.Add(message);
            return message;
        }

        private static void ParseSignal(CanMessage current, string line, int lineNumber)
        {
            if (current == null)
            {
                throw new ArgumentException("SG_ outside any message");
            }
            string body = line.Substring(4);
            int colon = body.IndexOf(':');
            if (colon < 0) throw new ArgumentException("SG_ without a ':'");
            string namePart = body.Substring(0, colon).Trim();
            if (namePart.Length == 0)
            {
                throw new ArgumentException("SG_ without a name");
            }
            string[] nameTokens = namePart.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (nameTokens.Length < 1 || nameTokens.Length > 2 || nameTokens[0].IndexOf('[') >= 0)
                throw new ArgumentException("invalid signal name or multiplex indicator '" + namePart + "'");
            string signalName = nameTokens[0];
            foreach (CanSignal existing in current.Signals)
                if (string.Equals(existing.Name, signalName, StringComparison.Ordinal))
                    throw new ArgumentException("duplicate signal name '" + signalName + "' in " + current.Name);
            CanMultiplexRole muxRole = CanMultiplexRole.None;
            long muxValue = 0;
            if (nameTokens.Length == 2)
            {
                string marker = nameTokens[1];
                if (marker == "M") muxRole = CanMultiplexRole.Selector;
                else if (marker.Length > 1 && marker[0] == 'm')
                {
                    string digits = marker.Substring(1);
                    foreach (char c in digits)
                        if (c < '0' || c > '9')
                            throw new ArgumentException("unsupported multiplex indicator '" + marker + "'");
                    if (!long.TryParse(digits, System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out muxValue))
                        throw new ArgumentException("multiplex branch value exceeds Int64 range");
                    muxRole = CanMultiplexRole.Variant;
                }
                else throw new ArgumentException("unsupported multiplex indicator '" + marker + "'");
            }
            string rest = body.Substring(colon + 1);
            int paren = rest.IndexOf('(');
            if (paren < 0) throw new ArgumentException("SG_ without a '('");
            string bits = rest.Substring(0, paren).Trim();
            int at = bits.IndexOf('@');
            int pipe = bits.IndexOf('|');
            if (at < 0 || pipe < 0 || at < pipe)
            {
                throw new ArgumentException("SG_ needs start|length@endian");
            }
            int start = int.Parse(bits.Substring(0, pipe),
                System.Globalization.CultureInfo.InvariantCulture);
            int length = int.Parse(bits.Substring(pipe + 1, at - pipe - 1),
                System.Globalization.CultureInfo.InvariantCulture);
            string dtype = bits.Substring(at + 1).Trim();
            if (dtype.Length < 2 || (dtype[0] != '0' && dtype[0] != '1')
                || (dtype[1] != '+' && dtype[1] != '-'))
            {
                throw new ArgumentException("bad signal type '" + dtype
                    + "' (expected e.g. @1+ or @0-)");
            }
            if (start < 0 || start >= current.Length * 8 || length < 1 || length > 64)
                throw new ArgumentException("signal " + namePart + " has an invalid start or width");
            // DBC Motorola start numbers the MSB in sawtooth byte order,
            // so start+length is not a valid bounds check in that case.
            int linearStart = dtype[0] == '1' ? start
                : (start / 8) * 8 + (7 - start % 8);
            if (linearStart + length > current.Length * 8)
                throw new ArgumentException("signal " + namePart + " reaches outside the "
                    + current.Length + "-byte frame");
            int closeParen = rest.IndexOf(')');
            if (closeParen < 0)
            {
                throw new ArgumentException("SG_ without a ')'");
            }
            string[] scaleOffset = rest.Substring(paren + 1,
                closeParen - paren - 1).Split(',');
            if (scaleOffset.Length != 2)
            {
                throw new ArgumentException("SG_ needs (scale,offset)");
            }
            string rest2 = rest.Substring(closeParen + 1).TrimStart();
            if (rest2.Length == 0 || rest2[0] != '[')
            {
                throw new ArgumentException("SG_ without a [min|max] range");
            }
            int closeRange = rest2.IndexOf(']');
            string[] range = rest2.Substring(1, closeRange - 1).Split('|');

            string unit = "";
            int q1 = rest2.IndexOf('"', closeRange);
            if (q1 >= 0)
            {
                int q2 = rest2.IndexOf('"', q1 + 1);
                if (q2 > q1) unit = rest2.Substring(q1 + 1, q2 - q1 - 1);
            }

            current.Signals.Add(new CanSignal
            {
                Name = signalName,
                MultiplexRole = muxRole,
                MultiplexValue = muxValue,
                DbcLine = lineNumber,
                StartBit = start,
                BitLength = length,
                IsIntel = dtype[0] == '1',
                IsSigned = dtype[1] == '-',
                Scale = double.Parse(scaleOffset[0],
                    System.Globalization.CultureInfo.InvariantCulture),
                Offset = double.Parse(scaleOffset[1],
                    System.Globalization.CultureInfo.InvariantCulture),
                Min = double.Parse(range[0],
                    System.Globalization.CultureInfo.InvariantCulture),
                Max = double.Parse(range[range.Length - 1],
                    System.Globalization.CultureInfo.InvariantCulture),
                Unit = unit
            });
        }

        private static void ParseValueTable(CanDatabase database, string line)
        {
            string[] parts = line.Split(
                new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4)
            {
                throw new ArgumentException("VAL_ needs id, signal and pairs");
            }
            uint id = uint.Parse(parts[1],
                System.Globalization.CultureInfo.InvariantCulture);
            CanMessage message;
            if (!database.TryGetMessage(id, out message))
            {
                throw new ArgumentException("VAL_ names unknown message id "
                    + id);
            }
            CanSignal signal = null;
            foreach (CanSignal candidate in message.Signals)
            {
                if (candidate.Name == parts[2]) { signal = candidate; break; }
            }
            if (signal == null)
            {
                throw new ArgumentException("VAL_ names unknown signal "
                    + parts[2] + " in " + message.Name);
            }
            int i = 3;
            while (i + 1 < parts.Length && parts[i] != ";")
            {
                signal.Choices[int.Parse(parts[i],
                    System.Globalization.CultureInfo.InvariantCulture)] =
                    parts[i + 1].Trim('"');
                i += 2;
            }
        }
    }
}
