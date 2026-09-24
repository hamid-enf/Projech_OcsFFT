// =====================================================================
// ENF OcsFFT — Core / Signals / PatternOut.cs
// ---------------------------------------------------------------------------
// R169 (E4.7, gap G12): THE DIGITAL PATTERN OUTPUT — the 16-lane
// PatternGenerator as a FIRST-CLASS INSTRUMENT (the scan gap: "digital
// pattern OUTPUT (16-bit bus, PWM outs, serial-stream playback) —
// SDG7000A, Kingst, AD3, ADALM2000"). This round is also THE 2.6 BRIDGE
// REHEARSAL: serial-stream playback is the digital sibling of the H7's
// DAC arbitrary-playback role — a deterministic table played out as a
// live stream through the standard play path.
//
//   PATTERNTABLE — the 16-bit bus composers (one-shot pure tables for
//   the player; DigitalBusGenerator stays the scope's streaming DEMO
//   source — different contracts, both honest):
//     * ParseHexWords(text): tokens split on space/comma/semicolon/
//       newline, each an optional 0x/0X prefix (skipped AS A UNIT —
//       the catch #22 rule) + hex digits, value <= 0xFFFF (the
//       16-lane bus width).
//     * Counter(count): [0 .. count-1].
//     * WalkingOne(lanes): the rotating single high line D0..D(n-1),
//       lanes 1..16 (the ChannelCatalog bench standard).
//
//   SERIALPATTERN — the serial-stream playback pillar: the UART wire
//   framing, FORMALIZED from the historical test fixture (the
//   'ENF' golden capture) into a CORE engine. StreamToWords(
//   [0x45,0x4E,0x46], 10, 3, 2) reproduces that fixture BIT FOR BIT —
//   the same words the UartDecoder golden decodes, now produced by the
//   output engine instead of a test helper. The full round trip is
//   pinned in the tests: FromText("ENF") -> LogicCapture -> UartDecoder
//   -> 'E','N','F' — our output engine feeds our acquisition engine,
//   the whole chain in our own house.
//     * UartFrameWords(byte, spb): start(0) + 8 data bits LSB-FIRST +
//       stop(1), every bit held spb samples -> exactly 10*spb words.
//       spb >= 2 — the two-samples-per-bit bench rule: our own decoder
//       samples at the bit CENTRE, so an output our bench cannot
//       re-acquire is not first-class.
//     * StreamToWords(bytes, spb, lead, trail): lead idle-high bits
//       (>= 1 — the decoder needs the high->low start EDGE, the
//       catch #22 lesson), frames back-to-back (stop then start: the
//       edge exists), trail idle bits (>= 1).
//     * FromText(text, ...): every char must fit a byte (< 256).
//
//   THE PLAYER IS REUSED, NOT REWRITTEN: PatternGenerator (table +
//   loop, chunk-continuous — DigitalGenerators.cs) streams whatever
//   table the composers build. The round adds NO second playback
//   engine (the one-engine house rule).
//
// Goldens in PatternOutTests were derived from mirror_r169.py (written
// and run BEFORE this file — the R96/R100b rule; the mirror caught two
// golden/fixture errors on its own first run: a hex-boundary token that
// was never 16-bit, and a fresh-instance fixture that could never
// observe the non-loop exhaustion).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    // ==================================================================
    // the 16-bit bus composers
    // ==================================================================
    /// <summary>
    /// One-shot pure word tables for the pattern player: hex parsing,
    /// the binary counter and the rotating walking one.
    /// </summary>
    public static class PatternTable
    {
        /// <summary>
        /// Parse a hex word table: tokens separated by whitespace, commas
        /// or semicolons; each token an optional 0x/0X prefix + hex digits;
        /// every value must fit the 16-lane bus (<= 0xFFFF).
        /// </summary>
        public static uint[] ParseHexWords(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("The pattern table needs at least one word.");
            }
            var words = new List<uint>();
            int i = 0;
            int n = text.Length;
            while (i < n)
            {
                // skip separators
                while (i < n && IsSeparator(text[i])) i++;
                if (i >= n) break;
                // one token
                int start = i;
                while (i < n && !IsSeparator(text[i])) i++;
                string token = text.Substring(start, i - start);
                // the 0x prefix is skipped AS A UNIT (the catch #22 rule:
                // reading its leading '0' as a byte invented a phantom 0x00)
                string body = token.Length >= 2 && (token[0] == '0') && (token[1] == 'x' || token[1] == 'X')
                    ? token.Substring(2)
                    : token;
                if (body.Length == 0)
                {
                    throw new ArgumentException("The token '" + token + "' carries no hex digits.");
                }
                uint value = 0;
                foreach (char c in body)
                {
                    int digit = HexValue(c);
                    if (digit < 0)
                    {
                        throw new ArgumentException("The token '" + token + "' is not a hex word.");
                    }
                    if (value > (0xFFFF - digit) / 16)
                    {
                        throw new ArgumentException("The word '" + token + "' does not fit the 16-lane bus (max FFFF).");
                    }
                    value = value * 16 + (uint)digit;
                }
                words.Add(value);
            }
            return words.ToArray();
        }

        /// <summary>The binary counter table [0 .. count-1].</summary>
        public static uint[] Counter(int count)
        {
            if (count < 1)
            {
                throw new ArgumentException("The counter needs at least one state.");
            }
            var words = new uint[count];
            for (int i = 0; i < count; i++)
            {
                words[i] = (uint)i;
            }
            return words;
        }

        /// <summary>
        /// The rotating single high line: D0, D1, .. D(lanes-1) — exactly
        /// one line high, rotating (the classic bring-up pattern).
        /// </summary>
        public static uint[] WalkingOne(int lanes)
        {
            if (lanes < 1 || lanes > 16)
            {
                throw new ArgumentException("The walking one needs 1..16 lanes (the bench standard).");
            }
            var words = new uint[lanes];
            for (int k = 0; k < lanes; k++)
            {
                words[k] = 1u << k;
            }
            return words;
        }

        private static bool IsSeparator(char c)
        {
            return c == ' ' || c == '\t' || c == ',' || c == ';' || c == '\n' || c == '\r';
        }

        private static int HexValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }
    }

    // ==================================================================
    // the serial-stream playback pillar
    // ==================================================================
    /// <summary>
    /// The UART wire framing as an OUTPUT engine: bytes to 16-lane bus
    /// words, ready for the pattern player. Formalized bit-for-bit from
    /// the historical decoder fixture.
    /// </summary>
    public static class SerialPattern
    {
        /// <summary>
        /// One UART frame as bus words: start(0), 8 data bits LSB-FIRST,
        /// stop(1) — every bit held samplesPerBit samples (exactly
        /// 10 * samplesPerBit words). samplesPerBit >= 2: the
        /// two-samples-per-bit bench rule (our decoder samples at the bit
        /// centre; an output our bench cannot re-acquire is not
        /// first-class).
        /// </summary>
        public static uint[] UartFrameWords(byte value, int samplesPerBit)
        {
            if (samplesPerBit < 2)
            {
                throw new ArgumentException("Serial output needs at least 2 samples per bit (the centre-of-bit acquisition rule).");
            }
            var words = new uint[10 * samplesPerBit];
            int i = 0;
            for (int bit = 0; bit < 10; bit++)
            {
                int level;
                if (bit == 0) level = 0;                        // start
                else if (bit == 9) level = 1;                   // stop
                else level = (value >> (bit - 1)) & 1;          // data, LSB first
                for (int r = 0; r < samplesPerBit; r++, i++)
                {
                    words[i] = level == 0 ? 0u : 1u;
                }
            }
            return words;
        }

        /// <summary>
        /// The full serial stream: leadIdleBits idle-high bits (>= 1 — the
        /// decoder needs the high->low start edge), the frames
        /// back-to-back, trailIdleBits idle (>= 1).
        /// </summary>
        public static uint[] StreamToWords(byte[] bytes, int samplesPerBit, int leadIdleBits, int trailIdleBits)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length == 0)
            {
                throw new ArgumentException("The serial stream needs at least one byte.");
            }
            if (samplesPerBit < 2)
            {
                throw new ArgumentException("Serial output needs at least 2 samples per bit (the centre-of-bit acquisition rule).");
            }
            if (leadIdleBits < 1 || trailIdleBits < 1)
            {
                throw new ArgumentException("The stream needs at least one lead and one trail idle bit (the start edge).");
            }
            var words = new List<uint>((leadIdleBits + 10 * bytes.Length + trailIdleBits) * samplesPerBit);
            for (int i = 0; i < leadIdleBits * samplesPerBit; i++)
            {
                words.Add(1u);
            }
            foreach (byte value in bytes)
            {
                words.AddRange(UartFrameWords(value, samplesPerBit));
            }
            for (int i = 0; i < trailIdleBits * samplesPerBit; i++)
            {
                words.Add(1u);
            }
            return words.ToArray();
        }

        /// <summary>
        /// Text to the serial stream: every character must fit a byte
        /// (&lt; 256) — the honest ASCII/Latin-1 limit, refused otherwise.
        /// </summary>
        public static uint[] FromText(string text, int samplesPerBit, int leadIdleBits, int trailIdleBits)
        {
            if (string.IsNullOrEmpty(text))
            {
                throw new ArgumentException("The serial text must not be empty.");
            }
            var bytes = new byte[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] > 255)
                {
                    throw new ArgumentException("The character '" + text[i] + "' does not fit a byte (the serial stream is 8-bit).");
                }
                bytes[i] = (byte)text[i];
            }
            return StreamToWords(bytes, samplesPerBit, leadIdleBits, trailIdleBits);
        }
    }
}
