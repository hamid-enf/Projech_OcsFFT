// =====================================================================
// ENF OcsFFT \u2014 Core / Can / CanDecoder.cs
// ---------------------------------------------------------------------------
// R141 (E4.3): the SYMBOLIC DECODER \u2014 raw CAN frame bytes -> named
// physical values ("EngineSpeed = 2150 rpm"), per the DBC:
//   raw   = bit extraction (Intel LSB-numbered or Motorola sawtooth)
//   value = raw x scale + offset
//   label = the VAL_ table entry when one exists (else null)
// A simple M/mN mux emits common signals, the selector, and only active
// branch signals. Unmapped selector values emit common + selector only.
// A frame shorter than the message's DLC is REFUSED; bytes beyond the
// DLC are ignored (logs sometimes pad - documented, never silent).
// Unsigned raw values above Int64.MaxValue are refused because the existing
// public RawValue field is signed. VAL_ keys remain int-sized.
// An id missing from the database decodes to NULL - an honest
// "not in the database", never a guess.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Can
{
    /// <summary>One decoded signal value.</summary>
    public sealed class CanDecodedSignal
    {
        public string SignalName;
        public long RawValue;
        public double PhysicalValue;
        public string Unit;
        /// <summary>The VAL_ label for the raw value, or null.</summary>
        public string Label;
    }

    /// <summary>Frame -> symbolic values.</summary>
    public static class CanDecoder
    {
        /// <summary>Decode one frame against its message.</summary>
        public static List<CanDecodedSignal> Decode(CanMessage message,
            byte[] data)
        {
            if (message == null) throw new ArgumentNullException("message");
            if (data == null || data.Length == 0)
            {
                throw new ArgumentException("the frame data is empty");
            }
            if (data.Length < message.Length)
            {
                throw new ArgumentException("frame too short: " + data.Length
                    + " byte(s), message " + message.Name + " needs "
                    + message.Length);
            }
            CanSignal selector = message.ValidateMultiplexer(false);
            long selectorRaw = selector == null ? 0 : ExtractRaw(data, message.Length, selector);
            var rows = new List<CanDecodedSignal>(message.Signals.Count);
            foreach (CanSignal signal in message.Signals)
            {
                if (signal.MultiplexRole == CanMultiplexRole.Variant && signal.MultiplexValue != selectorRaw)
                    continue; // no inactive signal is decoded or reported
                long raw = object.ReferenceEquals(signal, selector)
                    ? selectorRaw : ExtractRaw(data, message.Length, signal);
                // VAL_ keys are int-sized. Do not truncate a wider raw
                // value and accidentally alias a different enum label.
                string label = null;
                if (raw >= int.MinValue && raw <= int.MaxValue)
                    signal.Choices.TryGetValue((int)raw, out label);
                rows.Add(new CanDecodedSignal
                {
                    SignalName = signal.Name,
                    RawValue = raw,
                    PhysicalValue = raw * signal.Scale + signal.Offset,
                    Unit = signal.Unit,
                    Label = label
                });
            }
            return rows;
        }

        /// <summary>Decode a frame by id; null when the id is not in the
        /// database (an honest 'not in the database').</summary>
        public static List<CanDecodedSignal> DecodeFrame(CanDatabase database,
            uint id, byte[] data)
        {
            if (database == null) throw new ArgumentNullException("database");
            CanMessage message;
            return database.TryGetMessage(id, out message)
                ? Decode(message, data) : null;
        }

        private static long ExtractRaw(byte[] data, int dlc, CanSignal signal)
        {
            if (signal.StartBit < 0 || signal.BitLength < 1 || signal.BitLength > 64)
                throw new ArgumentException("signal " + signal.Name
                    + " needs a non-negative start and 1..64 bits");
            if (dlc <= 0 || (long)signal.StartBit >= (long)dlc * 8)
                throw new ArgumentException("signal " + signal.Name
                    + " starts outside the " + dlc + "-byte frame");
            ulong value = 0;
            if (signal.IsIntel)
            {
                for (int i = 0; i < signal.BitLength; i++)
                {
                    long bit = (long)signal.StartBit + i;
                    if (bit / 8 >= dlc)
                    {
                        throw new ArgumentException("signal " + signal.Name
                            + " reaches byte " + bit / 8 + " - outside the "
                            + dlc + "-byte frame");
                    }
                    if (((data[(int)(bit / 8)] >> (int)(bit % 8)) & 1) != 0)
                    {
                        value |= 1UL << i;
                    }
                }
            }
            else
            {
                // Motorola sawtooth: the start bit names the MSB within
                // its byte; linearize to a big-endian MSB-first stream.
                long linear = ((long)signal.StartBit / 8) * 8
                    + (7 - signal.StartBit % 8);
                for (int i = 0; i < signal.BitLength; i++)
                {
                    long bit = linear + i;
                    if (bit / 8 >= dlc)
                    {
                        throw new ArgumentException("signal " + signal.Name
                            + " reaches byte " + bit / 8 + " - outside the "
                            + dlc + "-byte frame");
                    }
                    value <<= 1;
                    if (((data[(int)(bit / 8)] >> (7 - (int)(bit % 8))) & 1) != 0)
                    {
                        value |= 1UL;
                    }
                }
            }
            if (signal.IsSigned)
            {
                // In C# a shift by 64 is masked to a shift by zero. Handle
                // a full-width signed signal directly instead of subtracting
                // (1L << 64), and sign-extend narrower signals explicitly.
                if (signal.BitLength < 64
                    && (value & (1UL << (signal.BitLength - 1))) != 0)
                    value |= ulong.MaxValue << signal.BitLength;
                return unchecked((long)value);
            }
            // RawValue is a long in the existing public API. Refuse values
            // it cannot represent rather than returning a negative reading.
            if (value > long.MaxValue)
                throw new ArgumentException("signal " + signal.Name
                    + " has an unsigned raw value beyond Int64.MaxValue");
            return (long)value;
        }
    }
}
