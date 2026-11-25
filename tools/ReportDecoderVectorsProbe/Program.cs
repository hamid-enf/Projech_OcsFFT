// The report's archived RLE fixtures, run through real Core decoders.
// Internal-roundtrip vectors are synthetic, not independent standards proof.
//
// R661: the two long-standing "disputes" here - the CAN FD CRC-17 and the
// Manchester convention name - were adjudicated against independent
// authorities rather than left recorded. See
// tools/mirrors/mirror_r661_vector_adjudication.py. One went the product's
// way and one went the vector's way; both are now settled, and the
// comments below say which and why.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class ReportVectors
{
    private static int pass, fail;
    private sealed class Fixture { public IDecoder Decoder; public DecoderConfig Config; public LogicCapture Capture; }
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static void Map(DecoderConfig cfg, string role, int lane) { cfg.MapPin(role, lane); }
    private static Fixture Build(JsonElement v)
    {
        string name = v.GetProperty("name").GetString(); double fs = v.GetProperty("sample_rate_hz").GetDouble();
        int n = v.GetProperty("total_samples").GetInt32(); var words = new uint[n]; int at = 0, lanes = 0;
        foreach (JsonProperty lane in v.GetProperty("lanes").EnumerateObject()) lanes = Math.Max(lanes, lane.Value.GetInt32() + 1);
        foreach (JsonElement run in v.GetProperty("rle").EnumerateArray())
        {
            uint value = run[0].GetUInt32(); int count = run[1].GetInt32();
            if (count <= 0 || at > n - count || (value >> lanes) != 0) throw new InvalidDataException("bad RLE");
            for (int i = 0; i < count; i++) words[at++] = value;
        }
        if (at != n) throw new InvalidDataException("bad length");
        var cfg = new DecoderConfig(); IDecoder d;
        switch (name)
        {
            case "can_classic_id123": case "can_classic_id7FF": case "can_classic_id000":
                d = new CanWireDecoder(); Map(cfg, "rx", 0); cfg.SetOption("bitrate", "500000"); break;
            case "canfd_id123_12B_brs":
                d = new CanFdWireDecoder(); Map(cfg, "rx", 0); cfg.SetOption("bitrate", "125000"); cfg.SetOption("databitrate", "500000"); break;
            case "nec_addr00_cmd16":
                d = new NecIrDecoder(); Map(cfg, "ir", 0); break;
            case "manchester_ieee8023":
                d = new ManchesterDecoder(); Map(cfg, "rx", 0); cfg.SetOption("bitrate", "10000"); cfg.SetOption("convention", "ieee8023"); break;
            case "dmx512_start0_4slots":
                d = new DmxDecoder(); Map(cfg, "dmx", 0); break;
            case "i2s_philips_16bit_stereo":
                d = new I2sDecoder(); Map(cfg, "sck", 0); Map(cfg, "ws", 1); Map(cfg, "sd", 2);
                cfg.SetOption("format", "i2s"); cfg.SetOption("word-bits", "16"); break;
            case "jtag_ir_dr":
                d = new JtagDecoder(); Map(cfg, "tck", 0); Map(cfg, "tms", 1); Map(cfg, "tdi", 2); Map(cfg, "tdo", 3); break;
            case "smbus_write_byte_pec": case "smbus_read_word_pec":
                d = new SmbusDecoder(); Map(cfg, "scl", 0); Map(cfg, "sda", 1); cfg.SetOption("pec", "on"); break;
            case "modbus_ascii_9600_7E1":
                d = new ModbusAsciiDecoder(); Map(cfg, "rx", 0); cfg.SetOption("baud", "9600");
                cfg.SetOption("data-bits", "7"); cfg.SetOption("parity", "even"); cfg.SetOption("stop-bits", "1"); break;
            default: throw new InvalidDataException("unknown vector");
        }
        return new Fixture { Decoder = d, Config = cfg, Capture = new LogicCapture(words, fs, lanes) };
    }
    private static string Hex(int n, int digits) { return n.ToString("X" + digits, CultureInfo.InvariantCulture); }
    private static bool Text(DecoderResult r, int i, string kind, params string[] tokens)
    {
        if (r.Error != null || i >= r.Rows.Count || r.Rows[i].Kind != kind) return false;
        foreach (string token in tokens) if (!r.Rows[i].Text.Contains(token)) return false;
        return true;
    }
    private static bool Bounded(DecoderResult r, LogicCapture c)
    {
        foreach (DecoderRow x in r.Rows)
            if (x.StartSeconds < 0 || x.EndSeconds < x.StartSeconds || x.EndSeconds > c.SampleCount / c.SampleRateHz + 1e-12) return false;
        return true;
    }
    private static int[] Bytes(JsonElement array)
    { var x = new List<int>(); foreach (JsonElement b in array.EnumerateArray()) x.Add(b.GetInt32()); return x.ToArray(); }
    private static bool ByteRows(DecoderResult r, int[] expected, bool complement)
    {
        if (r.Error != null || r.Rows.Count != expected.Length) return false;
        for (int i = 0; i < expected.Length; i++)
        {
            int? value = ProtocolMatcher.ParseLabelByte(r.Rows[i].Text);
            if (!value.HasValue || value.Value != (complement ? (expected[i] ^ 255) : expected[i])) return false;
        }
        return true;
    }
    public static int Main(string[] args)
    {
        if (args.Length < 1 || args.Length > 2) throw new ArgumentException("report vector path required");
        bool inspect = args.Length == 2 && args[1] == "--inspect";
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(args[0])))
        {
            foreach (JsonElement v in doc.RootElement.EnumerateArray())
            {
                string name = v.GetProperty("name").GetString(); JsonElement e = v.GetProperty("expected");
                Fixture f = Build(v); DecoderResult r = f.Decoder.Decode(f.Capture, f.Config); bool ok = Bounded(r, f.Capture);
                if (inspect)
                {
                    Console.WriteLine("==== " + name + " error=" + r.Error);
                    foreach (DecoderRow row in r.Rows) Console.WriteLine(row.Kind + " " + row.StartSeconds + ".." + row.EndSeconds + " " + row.Text);
                    foreach (string w in r.Warnings) Console.WriteLine("WARNING " + w);
                    continue;
                }
                switch (name)
                {
                    case "can_classic_id123": case "can_classic_id7FF": case "can_classic_id000":
                        int[] payload = Bytes(e.GetProperty("data")); var formatted = new List<string>();
                        foreach (int b in payload) formatted.Add(Hex(b, 2));
                        string hexPayload = string.Join(" ", formatted.ToArray());
                        ok &= r.Rows.Count == 1 && Text(r, 0, "can", "0x" + Hex(e.GetProperty("id").GetInt32(), 3), hexPayload, "CRC OK", "ACK"); break;
                    case "canfd_id123_12B_brs":
                        // R661 ADJUDICATED THIS. It is no longer an open
                        // discrepancy: tools/mirrors/mirror_r661_vector_adjudication.py
                        // implements CRC-17 from ISO 11898-1, validates that
                        // implementation against the CANalyzer-verified anchor
                        // (ID 0x5AA, 8 x 0xFF, BRS on -> 98 stuffed bits, count
                        // field 1100, CRC17 0x6BD) and only then judges.
                        //
                        // Verdict: 0xC893 is CORRECT and the product computes it.
                        // The vector's wire carries 0x18E21, which is exactly what
                        // a generator produces when it leaves the 4-bit stuff-count
                        // field out of the CRC input - a field ISO 11898-1 requires.
                        // So the VECTOR is defective and this refusal is the decoder
                        // behaving correctly. The assertion stays, with its meaning
                        // changed from "an unexplained difference" to "a known-bad
                        // fixture that must keep being rejected".
                        ok &= r.Rows.Count == 1 && Text(r, 0, "error", "CAN FD CRC17 error", "want 0xC893", "got 0x18E21");
                        break;
                    case "nec_addr00_cmd16":
                        ok &= r.Rows.Count == 1 && Text(r, 0, "nec-frame", "addr 0x" + Hex(e.GetProperty("address").GetInt32(), 2), "cmd 0x" + Hex(e.GetProperty("command").GetInt32(), 2)); break;
                    case "manchester_ieee8023":
                        // R661 ADJUDICATED THIS TOO, and the vector won.
                        // IEEE 802.3 is 0 = high-to-low at mid-bit and
                        // 1 = low-to-high; G.E. Thomas is the reverse. The
                        // product had the two names swapped in the decoder, in
                        // the firmware engine and in the self-test's own wire
                        // generator - so every round trip passed while every
                        // name was wrong, and a user who picked IEEE 802.3 to
                        // read an Ethernet-style link got every bit inverted.
                        //
                        // With the names corrected, the vector's bytes now come
                        // back AS THEMSELVES under ieee8023, and reading the
                        // same wire as Thomas gives the complement.
                        int[] bytes = Bytes(e.GetProperty("bytes"));
                        bool direct = ByteRows(r, bytes, false);
                        f.Config.SetOption("convention", "thomas"); DecoderResult asThomas = f.Decoder.Decode(f.Capture, f.Config);
                        ok &= direct && ByteRows(asThomas, bytes, true) && Bounded(asThomas, f.Capture);
                        break;
                    case "dmx512_start0_4slots":
                        int[] slots = Bytes(e.GetProperty("slots")); ok &= r.Rows.Count == slots.Length + 1 && Text(r, 0, "dmx-frame", "SC 0x" + Hex(e.GetProperty("start_code").GetInt32(), 2), slots.Length + " slots");
                        for (int i = 0; i < slots.Length; i++) ok &= Text(r, i + 1, "dmx-slot", "slot " + (i + 1) + " = " + slots[i]); break;
                    case "i2s_philips_16bit_stereo":
                        var words = new List<JsonElement>(); foreach (JsonElement pair in e.GetProperty("words").EnumerateArray()) words.Add(pair);
                        ok &= r.Rows.Count == words.Count;
                        for (int i = 0; i < words.Count; i++) ok &= Text(r, i, "i2s-word", words[i][0].GetString() + " 0x" + Hex(words[i][1].GetInt32(), 1), words[i][1].GetInt32().ToString(CultureInfo.InvariantCulture)); break;
                    case "jtag_ir_dr":
                        ok &= r.Rows.Count == 3 && Text(r, 0, "jtag-resync", "5 clock")
                            && Text(r, 1, "jtag-ir", e.GetProperty("ir_len").GetInt32() + " bits", "TDI 0x" + Hex(e.GetProperty("ir_tdi").GetInt32(), 1), "TDO 0x" + Hex(e.GetProperty("ir_tdo").GetInt32(), 1))
                            && Text(r, 2, "jtag-dr", e.GetProperty("dr_len").GetInt32() + " bits", "TDI 0x" + Hex(e.GetProperty("dr_tdi").GetInt32(), 2), "TDO 0x" + Hex(e.GetProperty("dr_tdo").GetInt32(), 2)); break;
                    case "smbus_write_byte_pec":
                        ok &= r.Rows.Count == 1 && Text(r, 0, "smbus", "Write Byte", "0x" + Hex(e.GetProperty("address7").GetInt32(), 2), "cmd 0x" + Hex(e.GetProperty("command").GetInt32(), 2), "data 0x" + Hex(e.GetProperty("data").GetInt32(), 2), "PEC ok"); break;
                    case "smbus_read_word_pec":
                        ok &= r.Rows.Count == 1 && Text(r, 0, "smbus", "Read Word", "0x" + Hex(e.GetProperty("address7").GetInt32(), 2), "cmd 0x" + Hex(e.GetProperty("command").GetInt32(), 2), "0x" + Hex(e.GetProperty("word").GetInt32(), 4), "PEC ok"); break;
                    case "modbus_ascii_9600_7E1":
                        int[] chars = Bytes(e.GetProperty("chars")); List<UartByte> uart = UartBytes.Extract(f.Capture, 0, 9600, 7, 1, "even");
                        bool charMatch = uart.Count == chars.Length;
                        if (charMatch) for (int i = 0; i < chars.Length; i++) charMatch &= uart[i].Value == chars[i] && uart[i].StopHigh && uart[i].ParityBit == uart[i].WantParity;
                        ok &= charMatch && r.Rows.Count == 1 && Text(r, 0, "ascii", "addr " + e.GetProperty("address").GetInt32(), "0x" + Hex(e.GetProperty("function").GetInt32(), 2), "LRC OK"); break;
                }
                string detail = name.StartsWith("manchester", StringComparison.Ordinal) ? "report IEEE name conflicts with product; raw direction and both explicit conventions checked"
                    : name.StartsWith("canfd", StringComparison.Ordinal) ? "provisional vector; product verdict: " + (r.Rows.Count > 0 ? r.Rows[0].Text : (r.Error ?? "no row")) : "";
                Check(name, ok, detail);
            }
        }
        if (inspect) return 0;
        Console.WriteLine("REPORT VECTORS: " + pass + " passed / " + fail + " failed assertions; Manchester/CAN-FD include documented discrepancies, not conformance; synthetic only");
        return fail == 0 ? 0 : 1;
    }
}
