// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / DecoderRoundTrip.cs
// ---------------------------------------------------------------------------
// R155 (his plan: «پروتکل‌ها رو پیاده کردیم؛ تستشون باید روی لاجیک
// آنالایزر باشه — و فعلا سخت‌افزار موتور وصل نمی‌کنم»).
//
// THE IDEA: our generators and our decoders are two independent pieces
// of code (ProtocolPatterns builds lane words; I2cDecoder / SpiDecoder /
// UartDecoder read lane words). No hardware is needed to prove they
// agree: BUILD a frame, FEED it to the decoder as a LogicCapture, and
// compare the decoded rows with the bytes we meant to send. A
// disagreement is a real bug in one of the two — and it is caught HERE,
// before a wire exists.
//
// When the bench round arrives (his ESP32/STM32 peer sending UART, SPI
// and I2C), the SAME harness runs against the captured words, so the
// only new variable is the electrical layer.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The verdict of one round trip.</summary>
    public sealed class RoundTripVerdict
    {
        public bool Ok;
        public string Detail = "";
        /// <summary>The decoded rows, "kind: text" each — the evidence.</summary>
        public readonly List<string> Rows = new List<string>();

        public override string ToString()
        {
            return (Ok ? "OK" : "MISMATCH") + " — " + Detail;
        }
    }

    /// <summary>Build → decode → compare, for the three buses.</summary>
    public static class DecoderRoundTrip
    {
        /// <summary>The rows' text, in decode order.</summary>
        private static List<string> Texts(DecoderResult result)
        {
            var texts = new List<string>();
            foreach (DecoderRow row in result.Rows)
            {
                texts.Add(row.Text);
            }
            return texts;
        }

        private static RoundTripVerdict Verdict(DecoderResult result, List<string> want, string what)
        {
            var verdict = new RoundTripVerdict();
            if (result.Error != null)
            {
                verdict.Detail = what + ": the decoder refused — " + result.Error;
                return verdict;
            }
            foreach (DecoderRow row in result.Rows) verdict.Rows.Add(row.Kind + ": " + row.Text);
            var got = Texts(result);
            bool ok = got.Count >= want.Count;
            int matched = 0;
            for (int i = 0; ok && i < want.Count; i++)
            {
                // the wanted text must appear, in order (a decoder may add
                // structural rows — START/STOP, breaks — around the data)
                int at = -1;
                for (int j = matched; j < got.Count; j++)
                {
                    if (got[j].StartsWith(want[i], StringComparison.Ordinal)) { at = j; break; }
                }
                if (at < 0) { ok = false; break; }
                matched = at + 1;
            }
            verdict.Ok = ok;
            verdict.Detail = what + ": want [" + string.Join(", ", want.ToArray())
                + "] got [" + string.Join(", ", got.ToArray()) + "]";
            return verdict;
        }

        /// <summary>UART 8N1: build the TTL words for a text and decode
        /// them back at the same baud.</summary>
        public static RoundTripVerdict Uart(string text, int baud, int samplesPerBit)
        {
            if (string.IsNullOrEmpty(text)) throw new ArgumentException("UART round trip needs a text.");
            if (samplesPerBit < 2) throw new ArgumentException("At least 2 samples per bit.");
            NumericGuard.PositiveFinite(baud, "baud");
            double[] duties = PwmPatterns.UartDuties(text, 1);
            // The table has ONE entry per BIT (carrier = baud). The capture
            // runs at baud*samplesPerBit, so every bit must occupy
            // samplesPerBit samples — the R155 mirror caught the first
            // version decoding a compressed frame (garbage rows).
            var words = new uint[duties.Length * samplesPerBit];
            for (int i = 0; i < duties.Length; i++)
            {
                uint level = duties[i] > 0.5 ? 1u : 0u;   // lane 0 = the TX line
                for (int k = 0; k < samplesPerBit; k++)
                {
                    words[i * samplesPerBit + k] = level;
                }
            }
            var capture = new LogicCapture(words, (double)baud * samplesPerBit, 1);
            var config = new DecoderConfig();
            config.MapPin("rx", 0);
            config.SetOption(UartDecoder.BaudOption, baud.ToString(CultureInfo.InvariantCulture));
            var want = new List<string>();
            foreach (char c in text)
            {
                string hex = "0x" + ((int)c).ToString("X2", CultureInfo.InvariantCulture);
                if (c >= 0x20 && c <= 0x7E) hex += " '" + c + "'";
                want.Add(hex);
            }
            return Verdict(new UartDecoder().Decode(capture, config), want,
                "UART \"" + text + "\" at " + baud + " baud");
        }

        /// <summary>I2C: build address+data and decode the bytes back.</summary>
        public static RoundTripVerdict I2c(int address7, bool read, byte[] data, int samplesPerBit)
        {
            if (samplesPerBit < 2) throw new ArgumentException("At least 2 samples per bit.");
            byte addressByte = (byte)(((address7 & 0x7F) << 1) | (read ? 1 : 0));
            uint[] words = I2cPattern.ToWords(addressByte, data, samplesPerBit);
            double bitRate = 100000.0;
            var capture = new LogicCapture(words, bitRate * samplesPerBit, 2);
            var config = new DecoderConfig();
            config.MapPin(I2cDecoder.SclPin, I2cPattern.SclBit);
            config.MapPin(I2cDecoder.SdaPin, I2cPattern.SdaBit);
            var want = new List<string>();
            want.Add("0x" + (address7 & 0x7F).ToString("X2", CultureInfo.InvariantCulture) + (read ? " R" : " W"));
            if (data != null)
            {
                foreach (byte b in data)
                {
                    string hex = "0x" + b.ToString("X2", CultureInfo.InvariantCulture);
                    if (b >= 0x20 && b <= 0x7E) hex += " '" + (char)b + "'";
                    want.Add(hex);
                }
            }
            return Verdict(new I2cDecoder().Decode(capture, config), want,
                "I2C 0x" + address7.ToString("X2", CultureInfo.InvariantCulture)
                + (read ? " R" : " W") + " · " + (data == null ? 0 : data.Length) + " byte(s)");
        }

        /// <summary>SPI: build a burst and decode the words back.</summary>
        public static RoundTripVerdict Spi(byte[] data, int samplesPerBit, int cpol, int cpha)
        {
            if (samplesPerBit < 2) throw new ArgumentException("At least 2 samples per bit.");
            uint[] words = SpiPattern.ToWords(data, samplesPerBit, cpol, cpha);
            double bitRate = 1000000.0;
            var capture = new LogicCapture(words, bitRate * samplesPerBit, 3);
            var config = new DecoderConfig();
            config.MapPin(SpiDecoder.SclkPin, SpiPattern.SclkBit);
            config.MapPin(SpiDecoder.MosiPin, SpiPattern.MosiBit);
            config.MapPin(SpiDecoder.CsPin, SpiPattern.CsBit);
            config.SetOption(SpiDecoder.CpolOption, cpol.ToString(CultureInfo.InvariantCulture));
            config.SetOption(SpiDecoder.CphaOption, cpha.ToString(CultureInfo.InvariantCulture));
            var want = new List<string>();
            foreach (byte b in data)
            {
                string hex = "0x" + b.ToString("X2", CultureInfo.InvariantCulture);
                if (b >= 0x20 && b <= 0x7E) hex += " '" + (char)b + "'";
                want.Add(hex);
            }
            return Verdict(new SpiDecoder().Decode(capture, config), want,
                "SPI mode " + cpol + "/" + cpha + " · " + data.Length + " byte(s)");
        }

        /// <summary>Run the whole matrix and return one human summary —
        /// the "Check decoders" button's body (no hardware, no wire).</summary>
        public static string RunMatrix()
        {
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<RoundTripVerdict> record = delegate(RoundTripVerdict v)
            {
                if (v.Ok) pass++; else fail++;
                sb.Append(v.Ok ? "[PASS] " : "[FAIL] ").AppendLine(v.Detail);
            };
            try { record(Uart("ENF", 115200, 4)); }
            catch (Exception ex) { fail++; sb.AppendLine("[FAIL] UART — " + ex.Message); }
            // a second baud with a longer frame: the centre law must not
            // depend on one lucky sampling rate
            try { record(Uart("OcsFFT", 9600, 6)); }
            catch (Exception ex) { fail++; sb.AppendLine("[FAIL] UART — " + ex.Message); }
            try { record(I2c(0x50, false, new byte[] { 0x41, 0x42 }, 4)); }
            catch (Exception ex) { fail++; sb.AppendLine("[FAIL] I2C — " + ex.Message); }
            // the READ direction rides the same byte engine (his bench will
            // ask for it), and the address byte's LSB must flip
            try { record(I2c(0x50, true, new byte[] { 0x01 }, 4)); }
            catch (Exception ex) { fail++; sb.AppendLine("[FAIL] I2C — " + ex.Message); }
            try { record(Spi(new byte[] { 0xA5, 0x5A }, 4, 0, 0)); }
            catch (Exception ex) { fail++; sb.AppendLine("[FAIL] SPI — " + ex.Message); }
            try { record(Spi(new byte[] { 0x3C }, 4, 1, 1)); }
            catch (Exception ex) { fail++; sb.AppendLine("[FAIL] SPI mode 1/1 — " + ex.Message); }
            sb.AppendLine();
            sb.Append(fail == 0 ? "All " + pass + " round trips agree."
                : fail + " of " + (pass + fail) + " round trips DISAGREE — the builder and the decoder are not saying the same thing.");
            return sb.ToString();
        }
    }
}
