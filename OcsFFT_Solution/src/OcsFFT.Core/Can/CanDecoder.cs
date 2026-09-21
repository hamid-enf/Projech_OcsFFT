// =====================================================================
// ENF OcsFFT \u2014 Core / Can / CanDecoder.cs
// ---------------------------------------------------------------------------
// R141 (E4.3): the SYMBOLIC DECODER \u2014 raw CAN frame bytes -> named
// physical values ("EngineSpeed = 2150 rpm"), per the DBC:
//   raw   = bit extraction (Intel LSB-numbered or Motorola sawtooth)
//   value = raw x scale + offset
//   label = the VAL_ table entry when one exists (else null)
// A frame shorter than the message's DLC is REFUSED; bytes beyond the
// DLC are ignored (logs sometimes pad - documented, never silent).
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
            var rows = new List<CanDecodedSignal>(message.Signals.Count);
            foreach (CanSignal signal in message.Signals)
            {
                long raw = ExtractRaw(data, message.Length, signal);
                string label;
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
            long value = 0;
            if (signal.IsIntel)
            {
                for (int i = 0; i < signal.BitLength; i++)
                {
                    int bit = signal.StartBit + i;
                    if (bit / 8 >= dlc)
                    {
                        throw new ArgumentException("signal " + signal.Name
                            + " reaches byte " + bit / 8 + " - outside the "
                            + dlc + "-byte frame");
                    }
                    // CS0675-clean: no sign-extended casts - set bits via
                    // the 1L constant instead of casting an int to long.
                    if (((data[bit / 8] >> (bit % 8)) & 1) != 0)
                    {
                        value |= 1L << i;
                    }
                }
            }
            else
            {
                // Motorola sawtooth: the start bit names the MSB within
                // its byte; linearize to a big-endian MSB-first stream.
                int linear = (signal.StartBit / 8) * 8
                    + (7 - signal.StartBit % 8);
                for (int i = 0; i < signal.BitLength; i++)
                {
                    int bit = linear + i;
                    if (bit / 8 >= dlc)
                    {
                        throw new ArgumentException("signal " + signal.Name
                            + " reaches byte " + bit / 8 + " - outside the "
                            + dlc + "-byte frame");
                    }
                    value <<= 1;
                    if (((data[bit / 8] >> (7 - bit % 8)) & 1) != 0)
                    {
                        value |= 1L;
                    }
                }
            }
            if (signal.IsSigned && value >= (1L << (signal.BitLength - 1)))
            {
                value -= 1L << signal.BitLength;
            }
            return value;
        }
    }
}
