// =====================================================================
// ENF OcsFFT — Core / SelfTest / SelfTestCases.cs
// ---------------------------------------------------------------------------
// The core test cases (pure Core coverage: codec, enums, history,
// aggregator, terminal buffer/renderer, buttons, profiles, config store,
// stats, performance, signals, capture, channels + recipes). Kept inside
// the Core library so the app's Test button runs the exact same suite as
// the console runner. Licensing/transport integration tests stay in the
// console exe (they reference those assemblies).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.StaticIo;
using Enf.OcsFFT.Core.Can;
using Enf.OcsFFT.Core.Education;
using Enf.OcsFFT.Core.Motor;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Core.Automation;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Core.Streams;
using Enf.OcsFFT.Core.Ui;

namespace Enf.OcsFFT.Core
{
    // ====================================================================
    // CodecTests
    // ====================================================================
    internal static class CodecTests
    {
        public static void Run()
        {
            SelfTest.Section("Codec");

            byte[] hello = Codec.ParseHex("48 65 6C 6C 6F");
            SelfTest.CheckEqual("Hello", Encoding.UTF8.GetString(hello), "parse hex spaced");

            byte[] prefixed = Codec.ParseHex("0x48,0x65;0x6C-0x6C:0x6F");
            SelfTest.CheckEqual(hello.Length, prefixed.Length, "parse hex mixed separators");

            byte[] compact = Codec.ParseHex("48656C6C6F");
            SelfTest.CheckEqual("Hello", Encoding.UTF8.GetString(compact), "parse hex compact");

            SelfTest.CheckThrows<ValidationError>(delegate { Codec.ParseHex("48 65G"); }, "invalid hex rejected");
            SelfTest.CheckThrows<ValidationError>(delegate { Codec.ParseHex("48 655"); }, "odd digits rejected");

            SelfTest.CheckEqual("48 65 6C", Codec.FormatHex(new byte[] { 0x48, 0x65, 0x6C }), "format hex upper");
            SelfTest.CheckEqual("48:65:6c", Codec.FormatHex(new byte[] { 0x48, 0x65, 0x6C }, false, ":"), "format hex lower+colon");

            string dump = Codec.FormatHexDump(new byte[] { 0x00, 0x41, 0x0A }, 3);
            string[] lines = dump.TrimEnd('\n').Split('\n');
            SelfTest.CheckEqual(1, lines.Length, "hexdump line count");
            SelfTest.Check(lines[0].StartsWith("00000000"), "hexdump offset column");
            SelfTest.Check(lines[0].EndsWith(".A."), "hexdump ascii column");

            SelfTest.CheckEqual(".A.", Codec.ToPrintableAscii(new byte[] { 0x00, 0x41, 0x0A }), "printable ascii");

            SelfTest.CheckEqual("Hé", Codec.DecodeText(new byte[] { 0x48, 0xC3, 0xA9 }, "utf-8"), "utf8 decode");

            byte[] payload = Codec.BuildPayload("AT", false, LineEnding.CrLf, "utf-8");
            SelfTest.CheckEqual(4, payload.Length, "payload length with CRLF");
            SelfTest.CheckEqual((byte)0x0D, payload[2], "payload CR");
            SelfTest.CheckEqual((byte)0x0A, payload[3], "payload LF");

            byte[] hexPayload = Codec.BuildPayload("41 42", true, LineEnding.None, "utf-8");
            SelfTest.CheckEqual("AB", Encoding.UTF8.GetString(hexPayload), "hex payload build");

            var lines2 = Codec.SplitLinesKeepEnds("a\nb\r\nc\rd");
            SelfTest.CheckEqual(4, lines2.Count, "split lines count");
            SelfTest.CheckEqual("b\r\n", lines2[1], "split lines keeps CRLF");
        }
    }

    // ====================================================================
    // EnumTests
    // ====================================================================
    internal static class EnumTests
    {
        public static void Run()
        {
            SelfTest.Section("Enums");

            SelfTest.CheckEqual(LineEnding.CrLf, LineEndingExtensions.Coerce("crlf", LineEnding.None), "coerce by value");
            SelfTest.CheckEqual(LineEnding.Lf, LineEndingExtensions.Coerce("LF (\\n)", LineEnding.None), "coerce by label");
            SelfTest.CheckEqual(LineEnding.None, LineEndingExtensions.Coerce("bogus", LineEnding.None), "coerce fallback");
            SelfTest.CheckEqual(ParityMode.Mark, ParityModeExtensions.Coerce("Mark", ParityMode.None), "parity coerce");
            SelfTest.CheckEqual(DataBitsMode.Seven, DataBitsModeExtensions.Coerce(7, DataBitsMode.Eight), "databits numeric coerce");
            SelfTest.CheckEqual(DataBitsMode.Seven, DataBitsModeExtensions.Coerce("7", DataBitsMode.Eight), "databits text coerce");
            SelfTest.CheckEqual(7, DataBitsMode.Seven.Numeric(), "databits numeric");
            SelfTest.CheckEqual(1.5, StopBitsMode.OnePointFive.Numeric(), "stopbits numeric");
            SelfTest.CheckEqual(0, (int)FlowControlMode.None, "flow none");
        }
    }

    // ====================================================================
    // HistoryTests
    // ====================================================================
    internal static class HistoryTests
    {
        public static void Run()
        {
            SelfTest.Section("Send history");

            var history = new SendHistory(3);
            history.Add("AT");
            history.Add("AT+RST");
            history.Add("AT");
            SelfTest.CheckEqual(2, history.Count, "duplicate top entry ignored");

            history.Add("AT+GMR");
            SelfTest.CheckEqual(3, history.Count, "limit enforced");
            SelfTest.CheckEqual("AT+GMR", history.Entries[0], "newest first");

            history.Add("AT");
            SelfTest.CheckEqual("AT", history.Entries[0], "existing entry moved to top");

            history.ResetCursor();
            SelfTest.CheckEqual("AT", history.NavigateUp(), "nav up 1");
            SelfTest.CheckEqual("AT+GMR", history.NavigateUp(), "nav up 2");
            SelfTest.CheckEqual("AT+RST", history.NavigateUp(), "nav up clamped at oldest");
            SelfTest.CheckEqual("AT+RST", history.NavigateUp(), "nav up stays at oldest");
            SelfTest.CheckEqual("AT+GMR", history.NavigateDown(), "nav down");
            SelfTest.CheckEqual("AT", history.NavigateDown(), "nav down 2");
            SelfTest.CheckEqual("", history.NavigateDown(), "nav down to draft");
            SelfTest.CheckEqual("", history.NavigateDown(), "nav down below draft");
        }
    }

    // ====================================================================
    // AggregatorTests
    // ====================================================================
    internal static class AggregatorTests
    {
        public static void Run()
        {
            SelfTest.Section("RxAggregator");

            // The ceiling has a documented floor (MinimumCeilingBytes): a
            // sub-floor request is clamped UP, never honoured as-is.
            SelfTest.Check(new RxAggregator(1).CeilingBytes == RxAggregator.MinimumCeilingBytes,
                "ceiling below floor clamped up");

            // Overflow at the real floor: 68,000 bytes into a 65,536-byte
            // ceiling must drop the 2,464 OLDEST bytes and keep the newest.
            var agg = new RxAggregator(RxAggregator.MinimumCeilingBytes);
            agg.Push(new byte[60000], 60000);
            agg.Push(new byte[8000], 8000);
            SelfTest.Check(agg.Pending <= RxAggregator.MinimumCeilingBytes, "ceiling enforced", "pending=" + agg.Pending);
            SelfTest.Check(agg.TotalDropped == 68000 - RxAggregator.MinimumCeilingBytes,
                "drops counted", "dropped=" + agg.TotalDropped);

            int pendingBeforeDrain = agg.Pending;
            RxBatch batch = agg.Drain(0);
            SelfTest.Check(batch.Data.Length == pendingBeforeDrain, "drain all returns pending");
            SelfTest.Check(agg.Pending == 0, "drain empties");
            SelfTest.Check(batch.Dropped == 68000 - RxAggregator.MinimumCeilingBytes,
                "batch reports drops since previous drain");

            agg.Push(new byte[5000], 5000);
            RxBatch partial = agg.Drain(1000);
            SelfTest.CheckEqual(1000, partial.Data.Length, "bounded drain");
            SelfTest.CheckEqual(4000, agg.Pending, "remainder stays queued");

            agg.ResetCounters();
            SelfTest.CheckEqual(0L, agg.TotalReceived, "counters reset");
        }
    }

    // ====================================================================
    // BufferTests
    // ====================================================================
    internal static class BufferTests
    {
        public static void Run()
        {
            SelfTest.Section("TerminalBuffer");

            var buffer = new TerminalBuffer();
            buffer.Append(Direction.Rx, Encoding.UTF8.GetBytes("hello"), 5);
            buffer.Append(Direction.Tx, Encoding.UTF8.GetBytes("ping"), 4);
            buffer.AppendText(Direction.Info, "connected");

            SelfTest.CheckEqual(3, buffer.ChunkCount, "chunk count");
            SelfTest.CheckEqual(9L, buffer.TotalBytes, "byte count excludes text chunks");
            SelfTest.Check(buffer.Snapshot()[2].Text == "connected", "text chunk round-trips");

            // The byte budget has a documented floor (MinimumByteBudget):
            // sub-floor requests are clamped up, never honoured as-is.
            buffer.ByteBudget = 6;
            SelfTest.Check(buffer.ByteBudget == TerminalBuffer.MinimumByteBudget,
                "byte budget below floor clamped up", "budget=" + buffer.ByteBudget);

            // Trimming at the real floor: ~80 KB of chunks into a 64 KB
            // budget must drop the oldest whole chunks.
            buffer.Append(Direction.Rx, new byte[40000], 40000);
            buffer.Append(Direction.Tx, new byte[40000], 40000);
            SelfTest.Check(buffer.TotalBytes <= TerminalBuffer.MinimumByteBudget,
                "byte budget trimming", "bytes=" + buffer.TotalBytes);
            SelfTest.Check(buffer.DroppedChunks >= 1, "dropped chunks counted", "dropped=" + buffer.DroppedChunks);

            buffer.ByteBudget = 5L * 1024 * 1024;
            buffer.Append(Direction.Rx, new byte[64], 64);
            byte[] raw = buffer.ToRawBytes();
            SelfTest.Check(raw.Length >= 64, "raw export includes rx bytes");

            long skipped;
            List<TerminalChunk> tail = buffer.Tail(8, out skipped);
            SelfTest.Check(tail.Count >= 1, "tail returns chunks");
            SelfTest.Check(skipped >= 0, "tail reports skipped");
        }
    }

    // ====================================================================
    // RendererTests
    // ====================================================================
    internal static class RendererTests
    {
        public static void Run()
        {
            SelfTest.Section("TerminalRenderer");

            var options = new RenderOptions { DisplayMode = DisplayMode.Ascii, ShowTimestamp = true };
            var renderer = new TerminalRenderer(options);

            var chunks = new List<TerminalChunk>();
            chunks.Add(new TerminalChunk { Direction = Direction.Rx, Data = Encoding.UTF8.GetBytes("Hel"), TimestampUtc = DateTime.UtcNow });
            chunks.Add(new TerminalChunk { Direction = Direction.Rx, Data = Encoding.UTF8.GetBytes("lo\n"), TimestampUtc = DateTime.UtcNow });
            chunks.Add(new TerminalChunk { Direction = Direction.Tx, Data = Encoding.UTF8.GetBytes("ping\n"), TimestampUtc = DateTime.UtcNow });

            List<RenderSegment> segments = renderer.RenderChunks(chunks);
            string text = TerminalRenderer.ToPlainText(segments);

            SelfTest.Check(text.Contains("Hello"), "partial lines joined across chunks: " + text.Replace("\n", "\\n"));
            SelfTest.Check(text.Contains("ping"), "tx rendered");
            int stamps = segments.Count(s => s.IsTimestamp);
            SelfTest.CheckEqual(2, stamps, "timestamp at line starts only");

            // Direction change mid-line forces a break before TX.
            renderer.Reset();
            var midLine = new List<TerminalChunk>();
            midLine.Add(new TerminalChunk { Direction = Direction.Rx, Data = Encoding.UTF8.GetBytes("abc"), TimestampUtc = DateTime.UtcNow });
            midLine.Add(new TerminalChunk { Direction = Direction.Tx, Data = Encoding.UTF8.GetBytes("def\n"), TimestampUtc = DateTime.UtcNow });
            string mixed = TerminalRenderer.ToPlainText(renderer.RenderChunks(midLine));
            // A direction switch must start a new line. With timestamps on,
            // the new line begins with a fresh timestamp, so assert a line
            // break BETWEEN "abc" and "def" rather than the raw substring.
            int abcAt = mixed.IndexOf("abc", StringComparison.Ordinal);
            int defAt = mixed.IndexOf("def", StringComparison.Ordinal);
            SelfTest.Check(abcAt >= 0 && defAt > abcAt && mixed.IndexOf('\n', abcAt) < defAt,
                "direction switch breaks the line: " + mixed.Replace("\n", "\\n"));

            // Hex mode.
            renderer.Reset();
            var hexRenderer = new TerminalRenderer(new RenderOptions { DisplayMode = DisplayMode.Hex });
            string hex = TerminalRenderer.ToPlainText(hexRenderer.RenderChunks(
                new List<TerminalChunk> { new TerminalChunk { Direction = Direction.Rx, Data = new byte[] { 0x41, 0x42 } } }));
            SelfTest.Check(hex.Contains("41 42"), "hex mode renders hex: " + hex);

            // Hex+ASCII mode.
            renderer.Reset();
            var both = new TerminalRenderer(new RenderOptions { DisplayMode = DisplayMode.Both, HexBytesPerLine = 16 });
            string dump = TerminalRenderer.ToPlainText(both.RenderChunks(
                new List<TerminalChunk> { new TerminalChunk { Direction = Direction.Rx, Data = Encoding.UTF8.GetBytes("Hi!") } }));
            SelfTest.Check(dump.Contains("48 69 21"), "hexdump hex column");
            SelfTest.Check(dump.Contains("Hi!"), "hexdump ascii column");

            // UTF-8 character split across chunks.
            renderer.Reset();
            var split = new List<TerminalChunk>();
            split.Add(new TerminalChunk { Direction = Direction.Rx, Data = new byte[] { 0x48, 0xC3 }, TimestampUtc = DateTime.UtcNow });
            split.Add(new TerminalChunk { Direction = Direction.Rx, Data = new byte[] { 0xA9 }, TimestampUtc = DateTime.UtcNow });
            string joined = TerminalRenderer.ToPlainText(renderer.RenderChunks(split));
            SelfTest.Check(joined.Contains("Hé"), "split UTF-8 reassembled: " + joined);
        }
    }

    // ====================================================================
    // CommandButtonTests
    // ====================================================================
    internal static class CommandButtonTests
    {
        public static void Run()
        {
            SelfTest.Section("CommandButton");

            var button = new CommandButton { Name = "Reset", Command = "AT+RST", HexMode = false };
            button.AutoSend.Enabled = true;
            button.AutoSend.IntervalMs = 10;
            SelfTest.CheckThrows<ValidationError>(button.Validate, "auto-send below minimum rejected");
            button.AutoSend.IntervalMs = 20;
            button.Validate();
            SelfTest.Check(true, "minimum auto-send accepted");

            button.HexMode = true;
            button.Command = "GG";
            SelfTest.CheckThrows<ValidationError>(button.Validate, "hex command validated");

            button.Command = "41 42";
            button.Validate();

            var copy = button.Duplicate();
            SelfTest.Check(copy.Id != button.Id, "duplicate gets fresh identity");
            SelfTest.CheckEqual(button.Command, copy.Command, "duplicate copies command");
            SelfTest.Check(copy.AutoSend.Enabled, "duplicate copies auto-send");

            // Round-trip through JSON.
            string json = Json.Write(button.ToDict());
            var readBack = CommandButton.FromDict(Json.Read(json));
            SelfTest.CheckEqual(button.Command, readBack.Command, "json round-trip command");
            SelfTest.CheckEqual(button.AutoSend.IntervalMs, readBack.AutoSend.IntervalMs, "json round-trip auto-send");
            SelfTest.CheckEqual(button.Id, readBack.Id, "json round-trip id");

            // Repair of hostile data.
            var hostile = new Dictionary<string, object>
            {
                { "name", "" },
                { "command", new string('x', 10000) },
                { "hex_mode", "yes" },
                { "auto_send", new Dictionary<string, object> { { "interval_ms", -5 } } }
            };
            var repaired = CommandButton.FromDict(hostile);
            SelfTest.CheckEqual("Command", repaired.Name, "empty name repaired");
            SelfTest.Check(repaired.Command.Length <= CommandButton.MaxCommandLength, "command length clamped");
            SelfTest.Check(repaired.HexMode, "bool-ish string coerced");
            SelfTest.CheckEqual(AutoSendLimits.MinIntervalMs, repaired.AutoSend.IntervalMs, "interval clamped up");
        }
    }

    // ====================================================================
    // ProfileTests
    // ====================================================================
    internal static class ProfileTests
    {
        public static void Run()
        {
            SelfTest.Section("Profiles");

            Profile starter = Profile.CreateStarter("Test", 3);
            SelfTest.CheckEqual(3, starter.Buttons.Count, "starter button count");
            SelfTest.CheckEqual("Command 2", starter.Buttons[1].Name, "starter names");

            var manager = new ProfileManager();
            manager.SetProfiles(new List<Profile> { starter }, starter.Id);
            SelfTest.CheckEqual(starter.Id, manager.ActiveProfile.Id, "active profile resolved");

            Profile added = manager.Add("Second");
            SelfTest.Check(added != null, "profile added");
            SelfTest.CheckEqual(2, manager.Profiles.Count, "manager count");

            Profile clone = starter.Duplicate();
            SelfTest.Check(clone.Id != starter.Id, "duplicate new identity");
            SelfTest.CheckEqual(starter.Buttons.Count, clone.Buttons.Count, "duplicate copies buttons");
            foreach (CommandButton b in clone.Buttons)
            {
                SelfTest.Check(b.Id != starter.Buttons[clone.Buttons.IndexOf(b)].Id, "cloned button new identity");
            }

            manager.Remove(starter.Id);
            SelfTest.Check(manager.Find(starter.Id) == null, "profile removed");
            SelfTest.Check(manager.ActiveProfile != null, "active falls back");

            // JSON round-trip with a button carrying hostile data.
            var profile = Profile.CreateStarter("RT", 1);
            profile.History.Add("hello");
            string json = Json.Write(profile.ToDict());
            var back = Profile.FromDict(Json.Read(json));
            SelfTest.CheckEqual(profile.Name, back.Name, "profile json round-trip");
            SelfTest.CheckEqual(1, back.Buttons.Count, "profile buttons round-trip");
            SelfTest.CheckEqual("hello", back.History[0], "profile history round-trip");

            var corrupt = new Dictionary<string, object>
            {
                { "name", "corrupt" },
                { "buttons", new List<object> { "not-a-dict", new Dictionary<string, object> { { "name", "ok" } } } }
            };
            var repaired = Profile.FromDict(corrupt);
            SelfTest.CheckEqual(1, repaired.Buttons.Count, "corrupt button entries skipped");
        }
    }

    // ====================================================================
    // ConfigTests
    // ====================================================================
    internal static class ConfigTests
    {
        public static void Run()
        {
            SelfTest.Section("ConfigStore");

            string dir = Path.Combine(Path.GetTempPath(), "ocsfft-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "config.json");
                var store = new ConfigStore(path);

                ConfigLoadResult first = store.Load();
                SelfTest.Check(first.UsedDefaults, "missing file yields defaults");
                SelfTest.Check(first.Config.Profiles.Count >= 1, "defaults include a starter profile");

                first.Config.Serial.Port = "COM9";
                first.Config.Serial.BaudRate = 921600;
                first.Config.Profiles[0].Buttons[0].Name = "Ping";
                store.Save(first.Config);

                var second = new ConfigStore(path);
                ConfigLoadResult reloaded = second.Load();
                SelfTest.CheckEqual("COM9", reloaded.Config.Serial.Port, "port round-trips");
                SelfTest.CheckEqual(921600, reloaded.Config.Serial.BaudRate, "baud round-trips");
                SelfTest.CheckEqual("Ping", reloaded.Config.Profiles[0].Buttons[0].Name, "button name round-trips");

                // A second save must leave the previous version in .bak.
                reloaded.Config.Serial.Port = "COM10";
                second.Save(reloaded.Config);
                SelfTest.Check(File.Exists(path + ".bak"), "backup exists after second save");
                string bakText = File.ReadAllText(path + ".bak");
                SelfTest.Check(bakText.Contains("COM9") && !bakText.Contains("COM10"), "bak holds previous version");
                var third = new ConfigStore(path);
                ConfigLoadResult current = third.Load();
                SelfTest.CheckEqual("COM10", current.Config.Serial.Port, "current version loads");

                // Corrupt file → quarantine + defaults (the good .bak case below
                // overwrites this scenario deliberately).
                File.WriteAllText(path, "{ this is not json !!!");
                var fourth = new ConfigStore(path);
                ConfigLoadResult quarantined = fourth.Load();
                SelfTest.Check(quarantined.QuarantinedAs != null || quarantined.UsedDefaults,
                    "corrupt config quarantined or defaulted");

                // Corrupt file with a good backup → restore from backup.
                var good = AppConfig.Defaults();
                good.Serial.Port = "COM7";
                File.WriteAllText(path, "{ broken again");
                File.WriteAllText(path + ".bak", Json.Write(good.ToDict()));
                var fifth = new ConfigStore(path);
                ConfigLoadResult restored = fifth.Load();
                SelfTest.Check(restored.FromBackup, "backup restored when primary corrupt");
                SelfTest.CheckEqual("COM7", restored.Config.Serial.Port, "backup values survive");

                // Hostile values repaired instead of rejected.
                var hostile = new Dictionary<string, object>
                {
                    { "serial", new Dictionary<string, object> { { "baud_rate", "not-a-number" }, { "data_bits", 7 } } },
                    { "terminal", new Dictionary<string, object> { { "max_buffer_bytes", 1 }, { "display_mode", "SUCH" } } },
                    { "appearance", new Dictionary<string, object> { { "command_button_columns", 99 } } },
                    { "schema_version", 999 }
                };
                var repaired = AppConfig.FromDict(hostile);
                SelfTest.CheckEqual(115200, repaired.Serial.BaudRate, "bad baud repaired to default");
                SelfTest.CheckEqual(DataBitsMode.Seven, repaired.Serial.DataBits, "numeric data bits coerced");
                SelfTest.Check(repaired.Terminal.MaxBufferBytes >= 64 * 1024, "buffer clamped up");
                SelfTest.CheckEqual(DisplayMode.Ascii, repaired.Terminal.DisplayMode, "bad display mode falls back");
                SelfTest.Check(repaired.Appearance.CommandButtonColumns <= 8, "columns clamped");
                SelfTest.Check(repaired.Profiles.Count >= 1, "profiles defaulted when missing");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }

    // ====================================================================
    // StatsTests
    // ====================================================================
    internal static class StatsTests
    {
        public static void Run()
        {
            SelfTest.Section("Stats / Format");

            var rate = new RateCounter();
            rate.Add(100);
            rate.Add(50);
            SelfTest.CheckEqual(150L, rate.Total, "rate total accumulates");
            SelfTest.Check(rate.RatePerSecond() > 0 && rate.RatePerSecond() <= 150, "rate within window: " + rate.RatePerSecond().ToString("F1"));

            SelfTest.CheckEqual("512 B", Format.Bytes(512), "format bytes");
            SelfTest.Check(Format.Bytes(2048).StartsWith("2.00 kB") || Format.Bytes(2048).StartsWith("2 kB"), "format kB: " + Format.Bytes(2048));
            SelfTest.Check(Format.Rate(1024).EndsWith("/s"), "format rate suffix");
        }
    }

    // ====================================================================
    // PerformanceTests
    // ====================================================================
    internal static class PerformanceTests
    {
        public static void Run()
        {
            SelfTest.Section("Performance");

            // Hardware detection: honest values, never zero CPUs.
            HardwareCapabilities hw = HardwareCapabilities.Detect();
            SelfTest.Check(hw.ProcessorCount >= 1, "cpu count detected: " + hw.ProcessorCount);
            SelfTest.Check(hw.TotalMemoryBytes > 0, "memory detected: " + hw.Describe());

            // Tier presets: every budget bounded and monotonic Low -> Maximum.
            PerformanceProfile low = PerformanceProfile.For(PerformanceTier.Low, hw);
            PerformanceProfile balanced = PerformanceProfile.For(PerformanceTier.Balanced, hw);
            PerformanceProfile high = PerformanceProfile.For(PerformanceTier.High, hw);
            PerformanceProfile maximum = PerformanceProfile.For(PerformanceTier.Maximum, hw);

            SelfTest.Check(low.FrameIntervalMs == 50 && low.SerialMaxBytesPerFrame == 128 * 1024, "low preset");
            SelfTest.Check(balanced.FrameIntervalMs == 33, "balanced preset");
            SelfTest.Check(high.FrameIntervalMs == 16 && high.ScopeTargetFps == 60, "high preset");
            SelfTest.Check(maximum.FrameIntervalMs == 8 && maximum.ScopeMaxPointsPerRender == 1000 * 1000, "maximum preset");

            SelfTest.Check(low.SerialMaxBytesPerFrame < balanced.SerialMaxBytesPerFrame &&
                          balanced.SerialMaxBytesPerFrame < high.SerialMaxBytesPerFrame &&
                          high.SerialMaxBytesPerFrame <= maximum.SerialMaxBytesPerFrame, "drain budget monotonic");
            SelfTest.Check(low.FrameIntervalMs > balanced.FrameIntervalMs &&
                          balanced.FrameIntervalMs > high.FrameIntervalMs &&
                          high.FrameIntervalMs > maximum.FrameIntervalMs, "frame interval monotonic");
            SelfTest.Check(low.WorkerPriority <= balanced.WorkerPriority &&
                          balanced.WorkerPriority <= high.WorkerPriority, "priority never above AboveNormal");

            // Auto resolution rules (hardware-shaped, conservative).
            SelfTest.CheckEqual(PerformanceTier.Low,
                PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 2, TotalMemoryBytes = 8L * 1024 * 1024 * 1024 }),
                "auto: weak cpu -> low");
            SelfTest.CheckEqual(PerformanceTier.Low,
                PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 8, TotalMemoryBytes = 2L * 1024 * 1024 * 1024 }),
                "auto: weak ram -> low");
            SelfTest.CheckEqual(PerformanceTier.Balanced,
                PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 4, TotalMemoryBytes = 8L * 1024 * 1024 * 1024 }),
                "auto: mid cpu -> balanced");
            SelfTest.CheckEqual(PerformanceTier.High,
                PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 12, TotalMemoryBytes = 16L * 1024 * 1024 * 1024 }),
                "auto: strong -> high");
            // Auto NEVER escalates to Maximum.
            SelfTest.Check(PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 64, TotalMemoryBytes = 128L * 1024 * 1024 * 1024 })
                != PerformanceTier.Maximum, "auto never picks maximum");

            // Auto tier goes through the resolver.
            SelfTest.Check(PerformanceProfile.For(PerformanceTier.Auto, new HardwareCapabilities { ProcessorCount = 2, TotalMemoryBytes = 2L * 1024 * 1024 * 1024 }).Tier
                == PerformanceTier.Low, "For(Auto) resolves through hardware");

            // Config round-trip + coercion.
            var settings = new PerformanceSettings { Tier = PerformanceTier.High };
            string json = Json.Write(settings.ToDict());
            var readBack = PerformanceSettings.FromDict(Json.Read(json));
            SelfTest.CheckEqual(PerformanceTier.High, readBack.Tier, "performance json round-trip");
            var hostile = PerformanceSettings.FromDict(new Dictionary<string, object> { { "tier", "turbo" } });
            SelfTest.CheckEqual(PerformanceTier.Auto, hostile.Tier, "bad tier falls back to auto");
            SelfTest.Check(PerformanceTierExtensions.Coerce("MAXIMUM", PerformanceTier.Auto) == PerformanceTier.Maximum, "tier coerce case-insensitive");

            // Describe() renders without throwing and mentions the frame tick.
            SelfTest.Check(low.Describe().Contains("50 ms"), "profile describe: " + low.Describe());
        }
    }

    // ====================================================================
    // SignalGeneratorTests
    // ====================================================================
    internal static class SignalGeneratorTests
    {
        public static void Run()
        {
            SelfTest.Section("Signals / SignalGenerator");

            // --- DC-only signal: exact values, no noise drift possible.
            var dc = new SignalGenerator(1000, null, 0, 2.5, 1);
            double[] dcChunk = dc.Generate(64);
            bool allDc = true;
            foreach (double v in dcChunk) { if (v != 2.5) { allDc = false; break; } }
            SelfTest.Check(allDc, "dc-only signal is exactly the offset");

            // --- Pure sine at fs/4: analytically known sequence 0, A, 0, -A.
            var sine = SignalGenerator.Sine(1000, 250, 1.0, 0, 1);
            double[] s = sine.Generate(8);
            SelfTest.Check(Math.Abs(s[0]) < 1e-12, "sine fs/4 starts at 0");
            SelfTest.Check(Math.Abs(s[1] - 1.0) < 1e-12, "sine fs/4 second sample is +A");
            SelfTest.Check(Math.Abs(s[3] + 1.0) < 1e-12, "sine fs/4 fourth sample is -A");

            // --- Nyquist guard: out-of-band tone must throw.
            bool threw = false;
            try { new SignalGenerator(1000, new[] { new Tone(600, 1, 0) }, 0, 0, 1); }
            catch (ArgumentOutOfRangeException) { threw = true; }
            SelfTest.Check(threw, "tone above Nyquist rejected");

            // --- Determinism: same seed => identical noise.
            var g1 = new SignalGenerator(48000, null, 1.0, 0, 42);
            var g2 = new SignalGenerator(48000, null, 1.0, 0, 42);
            double[] n1 = g1.Generate(1000);
            double[] n2 = g2.Generate(1000);
            bool identical = true;
            for (int i = 0; i < n1.Length; i++) { if (n1[i] != n2[i]) { identical = false; break; } }
            SelfTest.Check(identical, "same seed => bit-identical output");

            var g3 = new SignalGenerator(48000, null, 1.0, 0, 43);
            double[] n3 = g3.Generate(1000);
            SelfTest.Check(n3[0] != n1[0] || n3[1] != n1[1], "different seed => different noise");

            // --- Chunk continuity: 10x100 chunks == one 1000-sample call.
            var whole = new SignalGenerator(1_000_000, new[] { new Tone(1000, 0.8, 30) }, 0.05, 0.1, 7);
            double[] oneShot = whole.Generate(1000);
            var piecewise = new SignalGenerator(1_000_000, new[] { new Tone(1000, 0.8, 30) }, 0.05, 0.1, 7);
            double[] joined = new double[1000];
            for (int c = 0; c < 10; c++)
            {
                double[] part = piecewise.Generate(100);
                Array.Copy(part, 0, joined, c * 100, 100);
            }
            bool continuous = true;
            for (int i = 0; i < 1000; i++) { if (oneShot[i] != joined[i]) { continuous = false; break; } }
            SelfTest.Check(continuous, "chunked generation identical to one-shot");

            // --- RMS sanity: sine RMS = A / sqrt(2) within tolerance (noise off).
            var pure = SignalGenerator.Sine(1_000_000, 12345, 1.0, 0, 1);
            double[] p = pure.Generate(100000);
            double acc = 0;
            foreach (double v in p) { acc += v * v; }
            double rms = Math.Sqrt(acc / p.Length);
            SelfTest.Check(Math.Abs(rms - 1.0 / Math.Sqrt(2)) < 0.01,
                "sine RMS ~ A/sqrt(2): " + rms.ToString("F4"));

            // --- SamplesEmitted bookkeeping.
            SelfTest.CheckEqual(100000L, pure.SamplesEmitted, "sample counter tracks");

            // --- Reset returns to the initial state.
            pure.Reset();
            double[] again = pure.Generate(4);
            bool resetWorked = again[0] == p[0] && again[1] == p[1] && again[2] == p[2] && again[3] == p[3];
            SelfTest.Check(resetWorked, "reset restores initial state");
        }
    }

    // ====================================================================
    // SignalSourceTests
    // ====================================================================
    internal static class SignalSourceTests
    {
        public static void Run()
        {
            SelfTest.Section("Signals / shapes + sweep + arb + modulation");

            // --- Square wave: exact +/-1, duty honoured.
            var square = new SignalGenerator(1000, new[] { new Tone(250, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1);
            double[] q = square.Generate(8);
            SelfTest.CheckEqual(1.0, q[0], "square starts +1");
            SelfTest.CheckEqual(-1.0, q[2], "square flips at half cycle");

            var quarter = new SignalGenerator(1000, new[] { new Tone(100, 1, 0, WaveShape.Square, 0.25) }, 0, 0, 1);
            double[] d = quarter.Generate(8);
            SelfTest.CheckEqual(1.0, d[1], "25% duty: sample 1 still high");
            SelfTest.CheckEqual(-1.0, d[3], "25% duty: sample 3 low");

            // --- Triangle: -1 -> 0 -> +1 over half cycle.
            var tri = new SignalGenerator(1000, new[] { new Tone(125, 1, 0, WaveShape.Triangle, 0.5) }, 0, 0, 1);
            double[] tr = tri.Generate(8);
            SelfTest.CheckEqual(-1.0, tr[0], "triangle starts -1");
            SelfTest.CheckEqual(0.0, tr[2], "triangle midpoint 0");
            SelfTest.CheckEqual(1.0, tr[4], "triangle peak +1");

            // --- Sawtooth.
            var saw = new SignalGenerator(1000, new[] { new Tone(125, 1, 0, WaveShape.Sawtooth, 0.5) }, 0, 0, 1);
            double[] sw = saw.Generate(8);
            SelfTest.CheckEqual(-1.0, sw[0], "sawtooth starts -1");
            SelfTest.CheckEqual(0.0, sw[4], "sawtooth midpoint 0");

            // --- Sweep: determinism + chunk continuity.
            var sweep1 = new SweepGenerator(10000, 100, 300, 0.1, 1, 0, SweepMode.Linear);
            var sweep2 = new SweepGenerator(10000, 100, 300, 0.1, 1, 0, SweepMode.Linear);
            double[] a = sweep1.Generate(1000);
            double[] b = sweep2.Generate(400);
            double[] c = sweep2.Generate(600);
            bool sweepDeterministic = true;
            for (int i = 0; i < 400; i++) { if (a[i] != b[i]) { sweepDeterministic = false; break; } }
            for (int i = 0; i < 600; i++) { if (a[400 + i] != c[i]) { sweepDeterministic = false; break; } }
            SelfTest.Check(sweepDeterministic, "sweep deterministic + chunk-continuous");

            // --- Sweep: average frequency of a 100->300 Hz linear sweep is 200 Hz
            //     -> one 0.1 s period contains ~20 cycles.
            double[] period = new SweepGenerator(10000, 100, 300, 0.1, 1, 0, SweepMode.Linear).Generate(1000);
            int sweepCycles = CountRisingEdges(period);
            SelfTest.Check(sweepCycles >= 18 && sweepCycles <= 21,
                "linear sweep ~20 cycles over one period (avg 200 Hz): " + sweepCycles);

            // --- Arbitrary: looping table playback.
            var arb = new ArbitrarySignal(new double[] { 0, 1, 2, 3 }, 100, true);
            double[] looped = arb.Generate(10);
            int[] expectedLoop = { 0, 1, 2, 3, 0, 1, 2, 3, 0, 1 };
            bool loopOk = true;
            for (int i = 0; i < 10; i++) { if (looped[i] != expectedLoop[i]) { loopOk = false; break; } }
            SelfTest.Check(loopOk, "arbitrary looping playback");

            // --- Arbitrary: exhaustion returns SHORTER arrays, never padding.
            var once = new ArbitrarySignal(new double[] { 7, 8, 9 }, 100, false);
            SelfTest.CheckEqual(3, once.Generate(3).Length, "non-loop full read");
            SelfTest.CheckEqual(0, once.Generate(5).Length, "non-loop exhausted -> empty");

            // --- Arbitrary: table defensively copied.
            double[] table = { 1, 2, 3 };
            var protect = new ArbitrarySignal(table, 100, true);
            table[0] = 99;
            SelfTest.CheckEqual(1.0, protect.Generate(1)[0], "table mutation cannot reach the source");

            // --- AM depth 0 == pure carrier.
            var carrierPure = ModulatedSignal.Am(10000, 1000, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0) }, 0, 0, 1), 0);
            SelfTest.Check(Math.Abs(Rms(carrierPure.Generate(10000)) - 1.0 / Math.Sqrt(2)) < 0.01,
                "AM depth 0 == pure carrier RMS");

            // --- AM with constant +1 modulator, depth 0.5 -> 1.5x carrier.
            var am = ModulatedSignal.Am(10000, 100, 1, new ArbitrarySignal(new double[] { 1 }, 10000, true), 0.5);
            double[] amOut = am.Generate(10000);
            double amMax = 0;
            foreach (double v in amOut) { if (Math.Abs(v) > amMax) amMax = Math.Abs(v); }
            SelfTest.Check(Math.Abs(amMax - 1.5) < 0.01, "AM constant envelope = 1.5A: " + amMax.ToString("F3"));

            // --- FM deviation 0 == pure carrier.
            var fmPure = ModulatedSignal.Fm(10000, 100, 1,
                new SignalGenerator(10000, new[] { new Tone(5, 1, 0) }, 0, 0, 1), 0);
            SelfTest.Check(Math.Abs(Rms(fmPure.Generate(10000)) - 1.0 / Math.Sqrt(2)) < 0.01,
                "FM deviation 0 == pure carrier RMS");

            // --- FM with constant +1: carrier 100 Hz + 50 Hz deviation -> 150 Hz.
            var fm = ModulatedSignal.Fm(10000, 100, 1, new ArbitrarySignal(new double[] { 1 }, 10000, true), 50);
            double[] fmOut = fm.Generate(10000);
            int edges = CountRisingEdges(fmOut);
            SelfTest.Check(edges >= 148 && edges <= 152, "FM shifted frequency ~150 Hz: " + edges + " cycles");

            // --- Everything speaks ISampleSource.
            ISampleSource[] sources =
            {
                SignalGenerator.Sine(1000, 100, 1, 0, 1),
                new SweepGenerator(1000, 10, 100, 1, 1, 0, SweepMode.Exponential),
                new ArbitrarySignal(new double[] { 0.5 }, 1000, true),
                ModulatedSignal.Am(1000, 100, 1, SignalGenerator.Sine(1000, 10, 1, 0, 1), 0.5)
            };
            bool allProduce = true;
            foreach (ISampleSource s in sources)
            {
                double[] chunk = s.Generate(32);
                if (chunk.Length != 32) { allProduce = false; break; }
            }
            SelfTest.Check(allProduce, "ISampleSource polymorphic generation");
        }

        private static double Rms(double[] x)
        {
            double acc = 0;
            foreach (double v in x) { acc += v * v; }
            return Math.Sqrt(acc / x.Length);
        }

        private static int CountRisingEdges(double[] x)
        {
            int count = 0;
            for (int i = 1; i < x.Length; i++)
            {
                if (x[i - 1] < 0 && x[i] >= 0) count++;
            }
            return count;
        }
    }

    // ====================================================================
    // CaptureTests
    // ====================================================================
    internal static class CaptureTests
    {
        public static void Run()
        {
            SelfTest.Section("Capture / buffer + .enfcap file");

            // --- DropOldest ring: last capacity samples win, losses counted.
            var ring = new CaptureBuffer(4, CaptureOverflowPolicy.DropOldest, 1000, "test", null);
            ring.Append(new double[] { 0, 1, 2 });
            ring.Append(new double[] { 3, 4, 5, 6, 7, 8, 9 });
            CaptureSnapshot snap = ring.Snapshot();
            SelfTest.CheckEqual(4, snap.Samples.Length, "ring keeps capacity");
            SelfTest.Check(snap.Samples[0] == 6 && snap.Samples[1] == 7 && snap.Samples[2] == 8 && snap.Samples[3] == 9,
                "ring retains newest in order");
            SelfTest.CheckEqual(10L, snap.TotalAppended, "ring total appended");
            SelfTest.CheckEqual(6L, snap.DroppedCount, "ring drop count");
            SelfTest.Check(!snap.IsFull, "DropOldest never reports full");

            // --- StopWhenFull: first samples win, IsFull set.
            var stop = new CaptureBuffer(4, CaptureOverflowPolicy.StopWhenFull, 1000, "test", null);
            stop.Append(new double[] { 0, 1, 2 });
            stop.Append(new double[] { 3, 4, 5, 6, 7 });
            CaptureSnapshot stopSnap = stop.Snapshot();
            SelfTest.Check(stopSnap.Samples[0] == 0 && stopSnap.Samples[1] == 1 &&
                          stopSnap.Samples[2] == 2 && stopSnap.Samples[3] == 3,
                "StopWhenFull keeps the FIRST samples");
            SelfTest.CheckEqual(4L, stopSnap.DroppedCount, "StopWhenFull drop count");
            SelfTest.Check(stopSnap.IsFull, "StopWhenFull reports IsFull");

            // --- Thread-safety smoke: two threads appending 50k each.
            var shared = new CaptureBuffer(1000, CaptureOverflowPolicy.DropOldest, 48000, "concurrent", null);
            var t1 = new Thread(delegate() { AppendDeterministic(shared, 11, 50000); });
            var t2 = new Thread(delegate() { AppendDeterministic(shared, 29, 50000); });
            t1.Start(); t2.Start(); t1.Join(); t2.Join();
            CaptureSnapshot concurrent = shared.Snapshot();
            SelfTest.CheckEqual(100000L, concurrent.TotalAppended, "concurrent appends all counted");
            SelfTest.CheckEqual(1000, concurrent.Samples.Length, "concurrent snapshot bounded");
            SelfTest.CheckEqual(99000L, concurrent.DroppedCount, "concurrent drops counted");

            // --- .enfcap round-trip (bit-exact samples + metadata).
            string dir = Path.Combine(Path.GetTempPath(), "OcsFFT-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                var noise = new SignalGenerator(48000, null, 1.0, 0, 7);
                double[] original = noise.Generate(10000);
                var data = new CaptureData
                {
                    SampleRateHz = 48000,
                    Samples = original,
                    CreatedUtc = new DateTime(2026, 9, 16, 12, 0, 0, DateTimeKind.Utc),
                    SourceType = "synthetic/noise",
                    SourceParams = new Dictionary<string, object> { { "seed", 7 }, { "rms", 1.0 } }
                };
                string path = Path.Combine(dir, "capture.enfcap");
                CaptureFile.Save(path, data);
                CaptureData loaded = CaptureFile.Load(path);

                bool identical = loaded.Samples.Length == original.Length;
                if (identical)
                {
                    for (int i = 0; i < original.Length; i++)
                    {
                        if (loaded.Samples[i] != original[i]) { identical = false; break; }
                    }
                }
                SelfTest.Check(identical, "enfcap round-trip bit-exact");
                SelfTest.CheckEqual(48000.0, loaded.SampleRateHz, "enfcap sample rate preserved");
                SelfTest.Check(loaded.SourceType == "synthetic/noise", "enfcap source type preserved");
                SelfTest.Check(Dicts.AsInt(ReadParams(loaded), "seed", -1) == 7, "enfcap source params preserved");
                SelfTest.Check(Math.Abs((loaded.CreatedUtc - data.CreatedUtc).TotalSeconds) < 0.001,
                    "enfcap timestamp preserved");
                SelfTest.Check(!File.Exists(path + ".tmp"), "enfcap leaves no temp file");

                // --- Atomic overwrite: second save replaces the first cleanly.
                data.SourceType = "synthetic/noise-v2";
                CaptureFile.Save(path, data);
                CaptureData reloaded = CaptureFile.Load(path);
                SelfTest.Check(reloaded.SourceType == "synthetic/noise-v2", "enfcap overwrite works");

                // --- Corruption detection: flip one payload byte.
                string corruptPath = Path.Combine(dir, "corrupt.enfcap");
                CaptureFile.Save(corruptPath, data);
                byte[] bytes = File.ReadAllBytes(corruptPath);
                bytes[bytes.Length - 1] ^= 0xFF;
                File.WriteAllBytes(corruptPath, bytes);
                SelfTest.Check(ThrowsInvalidData(corruptPath), "flipped payload byte rejected (checksum)");

                // --- Truncation detection.
                string truncPath = Path.Combine(dir, "trunc.enfcap");
                CaptureFile.Save(truncPath, data);
                byte[] trunc = File.ReadAllBytes(truncPath);
                File.WriteAllBytes(truncPath, SubArray(trunc, trunc.Length - 3));
                SelfTest.Check(ThrowsInvalidData(truncPath), "truncated file rejected");

                // --- Bad magic.
                string magicPath = Path.Combine(dir, "magic.enfcap");
                CaptureFile.Save(magicPath, data);
                byte[] magic = File.ReadAllBytes(magicPath);
                magic[0] = (byte)'X';
                File.WriteAllBytes(magicPath, magic);
                SelfTest.Check(ThrowsInvalidData(magicPath), "bad magic rejected");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }

        private static void AppendDeterministic(CaptureBuffer buffer, int seed, int total)
        {
            // Deterministic chunk sizes and values; thread interleaving is the
            // only non-deterministic part, and the assertions are about totals.
            var rng = new Random(seed);
            int written = 0;
            while (written < total)
            {
                int n = Math.Min(rng.Next(1, 500), total - written);
                double[] chunk = new double[n];
                for (int i = 0; i < n; i++) { chunk[i] = written + i; }
                buffer.Append(chunk);
                written += n;
            }
        }

        private static Dictionary<string, object> ReadParams(CaptureData data)
        {
            return data.SourceParams ?? new Dictionary<string, object>();
        }

        private static bool ThrowsInvalidData(string path)
        {
            try { CaptureFile.Load(path); return false; }
            catch (InvalidDataException) { return true; }
            catch (Exception) { return false; }
        }

        private static byte[] SubArray(byte[] source, int length)
        {
            byte[] result = new byte[length];
            Buffer.BlockCopy(source, 0, result, 0, length);
            return result;
        }
    }

    // ====================================================================
    // Channels, digital sources, standardized recipes (Phase 3/4)
    // ====================================================================
    internal static class DigitalAndRecipeTests
    {
        public static void Run()
        {
            SelfTest.Section("Channels + digital sources + recipes");

            // --- Channel catalog: the ENF instrument architecture.
            SelfTest.CheckEqual(4, ChannelCatalog.AnalogInputCount, "4 analog inputs");
            SelfTest.CheckEqual(16, ChannelCatalog.DigitalInputCount, "16 digital inputs");
            SelfTest.CheckEqual(16, ChannelCatalog.DigitalOutputCount, "16 digital outputs");
            SelfTest.Check(ChannelCatalog.AnalogInputName(0) == "CH1" && ChannelCatalog.AnalogInputName(3) == "CH4",
                "analog names CH1..CH4");
            SelfTest.Check(ChannelCatalog.DigitalInputName(15) == "D15" && ChannelCatalog.DigitalOutputName(0) == "OUT0",
                "digital names D0..D15 / OUT0..OUT15");
            SelfTest.Check(!ChannelCatalog.IsValidAnalogInput(4) && ChannelCatalog.IsValidDigitalInput(9),
                "channel index validation");
            SelfTest.Check(ChannelCatalog.DigitalInputMask == 0xFFFF, "digital mask covers 16 lines");

            // --- PWM: fs/4 with duty 0.25 -> the exact 1,0,0,0 train.
            var pwm = new PwmGenerator(1000, 250, 0.25);
            double[] train = pwm.Generate(8);
            SelfTest.CheckEqual(1.0, train[0], "pwm sample 0 high");
            SelfTest.CheckEqual(0.0, train[1], "pwm sample 1 low");
            SelfTest.CheckEqual(0.0, train[2], "pwm sample 2 low");
            SelfTest.CheckEqual(0.0, train[3], "pwm sample 3 low");
            SelfTest.CheckEqual(1.0, train[4], "pwm wraps next cycle");

            // --- PWM: 100 Hz @ 10 kHz, 50% duty -> exactly 5000 high samples.
            var half = new PwmGenerator(10000, 100, 0.5);
            double[] longTrain = half.Generate(10000);
            int high = 0;
            foreach (double v in longTrain) { if (v == 1.0) high++; }
            SelfTest.CheckEqual(5000, high, "pwm 50% duty exact high count");

            // --- PWM: chunk continuity (level is a pure function of index).
            var pwmA = new PwmGenerator(48000, 1234, 0.37);
            double[] whole = pwmA.Generate(1000);
            var pwmB = new PwmGenerator(48000, 1234, 0.37);
            bool same = true;
            for (int c = 0; c < 10; c++)
            {
                double[] part = pwmB.Generate(100);
                for (int i = 0; i < 100; i++)
                {
                    if (part[i] != whole[c * 100 + i]) { same = false; break; }
                }
            }
            SelfTest.Check(same, "pwm chunk-continuous");

            // --- PWM guards.
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new PwmGenerator(1000, 600, 0.5); }, "pwm above nyquist rejected");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new PwmGenerator(1000, 100, 0); }, "pwm zero duty rejected");

            // --- Pattern: looping bus playback.
            var pattern = new PatternGenerator(new uint[] { 0x001, 0x002, 0x004 }, 1000, true);
            uint[] looped = pattern.Generate(7);
            SelfTest.Check(looped.Length == 7 && looped[3] == 0x001 && looped[6] == 0x001,
                "pattern loops bus states");

            // --- Pattern: honest exhaustion + defensive copy.
            var once = new PatternGenerator(new uint[] { 5, 6 }, 1000, false);
            SelfTest.CheckEqual(2, once.Generate(5).Length, "pattern non-loop full read");
            SelfTest.CheckEqual(0, once.Generate(4).Length, "pattern exhausted -> empty");
            uint[] states = { 9, 8 };
            var guarded = new PatternGenerator(states, 1000, true);
            states[0] = 77;
            SelfTest.CheckEqual(9u, guarded.Generate(1)[0], "pattern table mutation blocked");

            // --- Recipes: every kind round-trips through JSON and builds.
            var recipes = new List<SignalRecipe>();

            var tones = new SignalRecipe();
            tones.SampleRateHz = 48000; tones.Seed = 5; tones.DcOffset = 0.1; tones.NoiseRms = 0.01;
            tones.Tones.Add(new ToneRecipe { FrequencyHz = 1000, Amplitude = 0.8, PhaseDeg = 30, Shape = WaveShape.Square, Duty = 0.25 });
            tones.Tones.Add(new ToneRecipe { FrequencyHz = 2000, Amplitude = 0.2 });
            recipes.Add(tones);

            var sweep = new SignalRecipe { Kind = SignalRecipeKind.Sweep, SampleRateHz = 10000 };
            sweep.SweepStartHz = 100; sweep.SweepEndHz = 900; sweep.SweepPeriodSec = 0.2; sweep.SweepMode = SweepMode.Exponential;
            recipes.Add(sweep);

            var arb = new SignalRecipe { Kind = SignalRecipeKind.Arbitrary, SampleRateHz = 8000 };
            arb.Table = new double[] { 0, 0.5, 1, 0.5 };
            recipes.Add(arb);

            var am = new SignalRecipe { Kind = SignalRecipeKind.Am, SampleRateHz = 10000 };
            am.CarrierHz = 1000; am.CarrierAmplitude = 1; am.Depth = 0.5;
            am.Modulator = new SignalRecipe { SampleRateHz = 10000 };
            am.Modulator.Tones.Add(new ToneRecipe { FrequencyHz = 10, Amplitude = 1 });
            recipes.Add(am);

            var fm = new SignalRecipe { Kind = SignalRecipeKind.Fm, SampleRateHz = 10000 };
            fm.CarrierHz = 100; fm.CarrierAmplitude = 1; fm.DeviationHz = 50;
            fm.Modulator = new SignalRecipe { SampleRateHz = 10000 };
            fm.Modulator.Tones.Add(new ToneRecipe { FrequencyHz = 5, Amplitude = 1 });
            recipes.Add(fm);

            var pwmRecipe = new SignalRecipe { Kind = SignalRecipeKind.Pwm, SampleRateHz = 10000 };
            pwmRecipe.PwmFrequencyHz = 100; pwmRecipe.PwmDuty = 0.3;
            recipes.Add(pwmRecipe);

            bool allRoundTrip = true;
            foreach (SignalRecipe r in recipes)
            {
                string json = Json.Write(r.ToDict());
                SignalRecipe back = SignalRecipe.FromDict(Json.Read(json));
                if (json != Json.Write(back.ToDict())) allRoundTrip = false;
                if (back.Validate() != null) allRoundTrip = false;
                ISampleSource source = SignalFactory.Create(back);
                if (source.Generate(64).Length != 64) allRoundTrip = false;
            }
            SelfTest.Check(allRoundTrip, "recipe JSON round-trip + factory build (all 6 kinds)");

            // --- JSON number fidelity: fractional values must survive a
            //     round-trip exactly (round-18 regression: JavaScriptSerializer
            //     returns decimals and fractional numbers silently became the
            //     fallback -- sweep period 0.2 read back as 0).
            var numbers = new Dictionary<string, object>
            {
                { "a", 0.2 }, { "b", -1.75 }, { "c", 0.001 }, { "d", 1024.5 }, { "e", 48000 }
            };
            var numbersBack = (IDictionary<string, object>)Json.Read(Json.Write(numbers));
            SelfTest.CheckEqual(0.2, Dicts.AsDouble(numbersBack, "a", -1), "json fractional 0.2 round-trips");
            SelfTest.CheckEqual(-1.75, Dicts.AsDouble(numbersBack, "b", -1), "json negative fractional round-trips");
            SelfTest.CheckEqual(0.001, Dicts.AsDouble(numbersBack, "c", -1), "json small fractional round-trips");
            SelfTest.CheckEqual(1024.5, Dicts.AsDouble(numbersBack, "d", -1), "json large fractional round-trips");
            SelfTest.CheckEqual(48000.0, Dicts.AsDouble(numbersBack, "e", -1), "json integral round-trips");

            // --- Arbitrary tables keep fractional samples through JSON.
            var fracArb = new SignalRecipe { Kind = SignalRecipeKind.Arbitrary, SampleRateHz = 8000 };
            fracArb.Table = new double[] { 0.1, 0.25, -0.5, 0.999 };
            SignalRecipe fracBack = SignalRecipe.FromDict(Json.Read(Json.Write(fracArb.ToDict())));
            bool tableExact = fracBack.Table.Length == 4
                && fracBack.Table[0] == 0.1 && fracBack.Table[1] == 0.25
                && fracBack.Table[2] == -0.5 && fracBack.Table[3] == 0.999;
            SelfTest.Check(tableExact, "arbitrary table fractional samples survive JSON round-trip");

            // --- Recipe validation catches nonsense.
            var badNyquist = new SignalRecipe { SampleRateHz = 1000 };
            badNyquist.Tones.Add(new ToneRecipe { FrequencyHz = 900, Amplitude = 1 });
            SelfTest.Check(badNyquist.Validate() != null, "recipe rejects above-Nyquist tone");
            var badDuty = new SignalRecipe { Kind = SignalRecipeKind.Pwm, SampleRateHz = 1000, PwmFrequencyHz = 100, PwmDuty = 1.5 };
            SelfTest.Check(badDuty.Validate() != null, "recipe rejects invalid duty");
            SelfTest.CheckThrows<InvalidOperationException>(
                delegate { SignalFactory.Create(badDuty); }, "factory refuses invalid recipe");

            // --- Recipe determinism: same recipe -> identical stream.
            var r1 = SignalFactory.Create(tones);
            var r2 = SignalFactory.Create(tones);
            double[] s1 = r1.Generate(500);
            double[] s2 = r2.Generate(500);
            bool identical = true;
            for (int i = 0; i < 500; i++) { if (s1[i] != s2[i]) { identical = false; break; } }
            SelfTest.Check(identical, "recipe-built sources are deterministic");

            // --- FFTA capability catalogue sanity.
            SelfTest.Check(FftaCapabilities.All.Length >= 20, "ffta catalogue surveyed");
            bool described = true;
            foreach (FftaFeature f in FftaCapabilities.All)
            {
                if (string.IsNullOrEmpty(FftaCapabilities.Describe(f)) || !FftaCapabilities.Supports(f))
                {
                    described = false; break;
                }
            }
            SelfTest.Check(described, "every ffta capability described + supported");
        }
    }

    // ====================================================================
    // CaptureRecorder (Phase 3)
    // ====================================================================
    internal static class CaptureRecorderTests
    {
        public static void Run()
        {
            SelfTest.Section("Capture / recorder");

            // --- Exact count into StopWhenFull, no losses.
            var buffer = new CaptureBuffer(1000, CaptureOverflowPolicy.StopWhenFull, 48000, "test", null);
            var source = SignalGenerator.Sine(48000, 1000, 1, 0, 1);
            long recorded = CaptureRecorder.Record(source, 1000, buffer, null, null);
            CaptureSnapshot snap = buffer.Snapshot();
            SelfTest.CheckEqual(1000L, recorded, "recorder exact count");
            SelfTest.CheckEqual(0L, snap.DroppedCount, "recorder no drops");
            SelfTest.Check(snap.IsFull, "recorder fills the buffer");

            // --- Larger than capacity: StopWhenFull keeps the first samples.
            var big = new CaptureBuffer(500, CaptureOverflowPolicy.StopWhenFull, 48000, "test", null);
            long bigRecorded = CaptureRecorder.Record(SignalGenerator.Sine(48000, 1000, 1, 0, 2), 5000, big, null, null);
            CaptureSnapshot bigSnap = big.Snapshot();
            SelfTest.CheckEqual(5000L, bigRecorded, "recorder reports source total");
            SelfTest.CheckEqual(4500L, bigSnap.DroppedCount, "recorder counts over-capacity loss");
            SelfTest.Check(bigSnap.Samples.Length == 500, "recorder keeps capacity samples");

            // --- Exhausted non-looping source: honest early stop.
            var tiny = new CaptureBuffer(1000, CaptureOverflowPolicy.StopWhenFull, 100, "test", null);
            var finite = new ArbitrarySignal(new double[] { 1, 2, 3 }, 100, false);
            long finiteRecorded = CaptureRecorder.Record(finite, 100, tiny, null, null);
            SelfTest.CheckEqual(3L, finiteRecorded, "recorder stops at exhaustion");

            // --- Progress + cancellation.
            long lastProgress = -1;
            int calls = 0;
            var cancelled = new CaptureBuffer(100000, CaptureOverflowPolicy.StopWhenFull, 48000, "test", null);
            long cancelledRecorded = CaptureRecorder.Record(
                SignalGenerator.Sine(48000, 1000, 1, 0, 3),
                300000,
                cancelled,
                delegate (long done) { lastProgress = done; calls++; },
                delegate () { return calls >= 2; });
            SelfTest.Check(cancelledRecorded < 300000, "recorder honours cancellation");
            SelfTest.Check(lastProgress == cancelledRecorded, "recorder progress matches final count");
            SelfTest.Check(calls == 2, "recorder progress call count");
        }
    }

    // ====================================================================
    // ScopeViewTests (Phase 4 stage 1: running measurements + digital bus)
    // ====================================================================
    internal static class ScopeViewTests
    {
        public static void Run()
        {
            SelfTest.Section("Scope / running measurements + digital bus");

            // --------------------------------------------------------------
            // RunningMeasurements — pure sine, exactly 1000 periods.
            // --------------------------------------------------------------
            var sine = new SignalGenerator(100000, new[] { new Tone(1000, 1.0, 0) }, 0, 0, 1);
            var sineStats = new RunningMeasurements();
            sineStats.Add(sine.Generate(100000));
            SelfTest.Check(Math.Abs(sineStats.Vpp - 2.0) < 1e-6, "sine Vpp = 2.0", sineStats.Vpp.ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(sineStats.Mean) < 1e-6, "sine mean = 0", sineStats.Mean.ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(sineStats.Rms - Math.Sqrt(0.5)) < 1e-4, "sine RMS = 0.7071", sineStats.Rms.ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(sineStats.FrequencyHz(100000) - 1000.0) <= 2.0, "sine frequency = 1 kHz", sineStats.FrequencyHz(100000).ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(sineStats.Duty - 0.5) <= 0.02, "sine duty = 0.5", sineStats.Duty.ToString(CultureInfo.InvariantCulture));

            // --------------------------------------------------------------
            // RunningMeasurements — square wave duty/frequency (PwmGenerator).
            // --------------------------------------------------------------
            var square = new PwmGenerator(100000, 1000, 0.25);
            var squareStats = new RunningMeasurements();
            squareStats.Add(square.Generate(100000));
            SelfTest.Check(Math.Abs(squareStats.Vpp - 1.0) < 1e-9, "square Vpp = 1.0", squareStats.Vpp.ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(squareStats.Mean - 0.25) < 1e-4, "square mean = 0.25", squareStats.Mean.ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(squareStats.Rms - 0.5) < 1e-4, "square RMS = 0.5", squareStats.Rms.ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(squareStats.Duty - 0.25) < 1e-4, "square duty = 0.25", squareStats.Duty.ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(squareStats.FrequencyHz(100000) - 1000.0) <= 2.0, "square frequency = 1 kHz", squareStats.FrequencyHz(100000).ToString(CultureInfo.InvariantCulture));

            // --------------------------------------------------------------
            // RunningMeasurements — DC: no crossings, duty 1, Vpp 0.
            // --------------------------------------------------------------
            var dc = new SignalGenerator(1000, null, 0, 2.5, 1);
            var dcStats = new RunningMeasurements();
            dcStats.Add(dc.Generate(1000));
            SelfTest.Check(dcStats.Vpp == 0.0, "DC Vpp = 0");
            SelfTest.Check(dcStats.Mean == 2.5, "DC mean = 2.5");
            SelfTest.Check(dcStats.Rms == 2.5, "DC RMS = 2.5");
            SelfTest.Check(dcStats.FrequencyHz(1000) == 0.0, "DC frequency = 0");
            SelfTest.Check(dcStats.Duty == 1.0, "DC duty = 1");

            // --------------------------------------------------------------
            // RunningMeasurements — chunk independence (exact equality).
            // --------------------------------------------------------------
            var multi = new SignalGenerator(
                48000,
                new[]
                {
                    new Tone(1000, 0.7, 0),
                    new Tone(2500, 0.3, 30, WaveShape.Square, 0.3)
                },
                0.01, 0.1, 7);
            double[] stream = multi.Generate(50000);
            var whole = new RunningMeasurements();
            whole.Add(stream);

            var pieced = new RunningMeasurements();
            int[] chunkSizes = { 1, 7, 113, 2048, 3, 999, 46829 };
            int offset = 0;
            foreach (int size in chunkSizes)
            {
                var piece = new double[size];
                Array.Copy(stream, offset, piece, 0, size);
                pieced.Add(piece);
                offset += size;
            }
            SelfTest.CheckEqual(whole.Count, pieced.Count, "chunked count identical");
            SelfTest.CheckEqual(whole.Vpp, pieced.Vpp, "chunked Vpp identical");
            SelfTest.CheckEqual(whole.Mean, pieced.Mean, "chunked mean identical");
            SelfTest.CheckEqual(whole.Rms, pieced.Rms, "chunked RMS identical");
            SelfTest.CheckEqual(whole.Duty, pieced.Duty, "chunked duty identical");
            SelfTest.CheckEqual(whole.FrequencyHz(48000), pieced.FrequencyHz(48000), "chunked frequency identical");

            // --------------------------------------------------------------
            // DigitalBusGenerator — PerLinePwm is bit-identical to PwmGenerator.
            // --------------------------------------------------------------
            var bus = new DigitalBusGenerator(100000, DigitalBusPattern.PerLinePwm);
            bus.SetLine(0, true, 1000, 0.25);
            bus.SetLine(1, true, 4000, 0.1);
            for (int line = 2; line < ChannelCatalog.DigitalInputCount; line++)
            {
                bus.SetLine(line, false, 1000, 0.5);
            }
            var reference0 = new PwmGenerator(100000, 1000, 0.25);
            var reference1 = new PwmGenerator(100000, 4000, 0.1);
            uint[] words = bus.Generate(100000);
            double[] ref0 = reference0.Generate(100000);
            double[] ref1 = reference1.Generate(100000);
            int mismatches = 0;
            for (int i = 0; i < words.Length; i++)
            {
                if ((words[i] & 1u) != (uint)ref0[i]) mismatches++;
                if (((words[i] >> 1) & 1u) != (uint)ref1[i]) mismatches++;
                if ((words[i] & ~3u) != 0) mismatches++;
            }
            SelfTest.Check(mismatches == 0, "bus PWM lines bit-identical to PwmGenerator", mismatches + " mismatches");

            // --------------------------------------------------------------
            // DigitalBusGenerator — counter and walking-one patterns.
            // --------------------------------------------------------------
            var counter = new DigitalBusGenerator(1000, DigitalBusPattern.Counter);
            uint[] counterWords = counter.Generate(65540);
            bool counterOk = true;
            for (int i = 0; i < counterWords.Length; i++)
            {
                if (counterWords[i] != (uint)(i % 65536)) { counterOk = false; break; }
            }
            SelfTest.Check(counterOk, "counter pattern counts 0..65535 with wrap (16-bit bus)");

            var walker = new DigitalBusGenerator(1000, DigitalBusPattern.WalkingOne);
            uint[] walkWords = walker.Generate(25);
            bool walkOk = walkWords.Length == 25;
            for (int i = 0; walkOk && i < walkWords.Length; i++)
            {
                if (walkWords[i] != 1u << (i % 16)) walkOk = false;
            }
            SelfTest.Check(walkOk, "walking-one pattern rotates D0..D15");

            // --------------------------------------------------------------
            // DigitalBusGenerator — random is deterministic + chunk-continuous.
            // --------------------------------------------------------------
            var randomA = new DigitalBusGenerator(1000, DigitalBusPattern.Random);
            var randomB = new DigitalBusGenerator(1000, DigitalBusPattern.Random);
            uint[] randomStraight = randomA.Generate(1000);
            uint[] randomAgain = randomB.Generate(1000);
            bool sameSeed = true;
            for (int i = 0; i < randomStraight.Length; i++)
            {
                if (randomStraight[i] != randomAgain[i]) { sameSeed = false; break; }
            }
            SelfTest.Check(sameSeed, "random pattern deterministic per seed");

            var randomC = new DigitalBusGenerator(1000, DigitalBusPattern.Random);
            uint[] part1 = randomC.Generate(300);
            uint[] part2 = randomC.Generate(700);
            bool chunkedRandom = part1.Length == 300 && part2.Length == 700;
            for (int i = 0; chunkedRandom && i < 300; i++)
            {
                if (part1[i] != randomStraight[i]) chunkedRandom = false;
            }
            for (int i = 0; chunkedRandom && i < 700; i++)
            {
                if (part2[i] != randomStraight[300 + i]) chunkedRandom = false;
            }
            SelfTest.Check(chunkedRandom, "random pattern chunk-continuous");

            bool masked = true;
            foreach (uint word in randomStraight)
            {
                if ((word & ~ChannelCatalog.DigitalInputMask) != 0) { masked = false; break; }
            }
            SelfTest.Check(masked, "bus words respect the 10-line mask");

            // --------------------------------------------------------------
            // DigitalBusGenerator — validation.
            // --------------------------------------------------------------
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { bus.SetLine(0, true, 60000, 0.5); }, "line frequency >= SampleRate/2 rejected");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { bus.SetLine(0, true, 1000, 0); }, "duty 0 rejected");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { bus.SetLine(16, true, 1000, 0.5); }, "invalid line index rejected");
        }
    }

    // ====================================================================
    // TriggerTests (Phase 4 stage 2: edge trigger + triggered acquisition)
    // ====================================================================
    internal static class TriggerTests
    {
        public static void Run()
        {
            SelfTest.Section("Scope / edge trigger + triggered acquisition");

            // --------------------------------------------------------------
            // EdgeTrigger on hand-made arrays (exact indices).
            // --------------------------------------------------------------
            double[] ramp = { 0, 0.1, 0.2, 0.3, 0.2, 0.1, 0, 0.1, 0.2 };
            SelfTest.CheckEqual(3, EdgeTrigger.Find(ramp, 1, 0.25, TriggerEdge.Rising), "rising crossing found");
            SelfTest.CheckEqual(4, EdgeTrigger.Find(ramp, 1, 0.25, TriggerEdge.Falling), "falling crossing found");
            SelfTest.CheckEqual(3, EdgeTrigger.Find(ramp, 1, 0.25, TriggerEdge.Both), "both finds the rising first");
            SelfTest.CheckEqual(-1, EdgeTrigger.Find(ramp, 1, 0.9, TriggerEdge.Rising), "no crossing returns -1");
            SelfTest.Check(EdgeTrigger.IsCrossing(0.24, 0.25, 0.25, TriggerEdge.Rising), "level sample belongs to high side");
            SelfTest.Check(!EdgeTrigger.IsCrossing(0.25, 0.24, 0.25, TriggerEdge.Rising), "equal-to-below is not a rising edge");

            // --------------------------------------------------------------
            // Basic acquisition: sine 1 kHz @ 48 kS/s, level 0.25, rising.
            // 48 samples/period; sample[1]=0.1305 < 0.25, sample[2]=0.2588
            // >= 0.25 -> the trigger is at absolute index 2 (only 2 pre
            // samples exist, so the window starts at stream position 0).
            // --------------------------------------------------------------
            var trig = TriggeredAcquisition.CaptureMulti(
                new ISampleSource[] { SignalGenerator.Sine(48000, 1000, 1, 0, 42) },
                0, 0.25, TriggerEdge.Rising, 100, 200, 4096, null);
            SelfTest.Check(trig.Triggered, "acquisition triggers on rising edge");
            SelfTest.CheckEqual(2, trig.TriggerIndexInWindow, "trigger index = first rising crossing");
            SelfTest.CheckEqual(202, trig.Windows[0].Length, "window = available pre + post");

            double[] direct = SignalGenerator.Sine(48000, 1000, 1, 0, 42).Generate(1000);
            bool windowMatch = true;
            for (int i = 0; i < 202; i++)
            {
                if (trig.Windows[0][i] != direct[i]) { windowMatch = false; break; }
            }
            SelfTest.Check(windowMatch, "window samples match the source stream");

            // Chunk independence at the extreme: chunk = 1 makes every
            // stream position a chunk boundary.
            var trigTiny = TriggeredAcquisition.CaptureMulti(
                new ISampleSource[] { SignalGenerator.Sine(48000, 1000, 1, 0, 42) },
                0, 0.25, TriggerEdge.Rising, 100, 200, 1, null);
            bool identical = trigTiny.Triggered
                && trigTiny.TriggerIndexInWindow == trig.TriggerIndexInWindow
                && trigTiny.Windows[0].Length == trig.Windows[0].Length;
            for (int i = 0; identical && i < trig.Windows[0].Length; i++)
            {
                if (trigTiny.Windows[0][i] != trig.Windows[0][i]) identical = false;
            }
            SelfTest.Check(identical, "trigger result independent of chunk size (chunk=1)");

            // --------------------------------------------------------------
            // Mid-stream trigger (phase 180: -sin first rises through 0.25
            // at sample 26) with FULL pre-history available.
            // --------------------------------------------------------------
            var trigLate = TriggeredAcquisition.CaptureMulti(
                new ISampleSource[] { new SignalGenerator(48000, new[] { new Tone(1000, 1, 180) }, 0, 0, 42) },
                0, 0.25, TriggerEdge.Rising, 10, 10, 4096, null);
            SelfTest.Check(trigLate.Triggered && trigLate.TriggerIndexInWindow == 10,
                "late trigger keeps full pre-history");
            SelfTest.CheckEqual(20, trigLate.Windows[0].Length, "late window = pre + post");
            double[] lateDirect = new SignalGenerator(48000, new[] { new Tone(1000, 1, 180) }, 0, 0, 42).Generate(200);
            SelfTest.Check(trigLate.Windows[0][10] == lateDirect[26] && trigLate.Windows[0][0] == lateDirect[16],
                "late window is the exact stream slice [T-pre, T+post)");

            // --------------------------------------------------------------
            // Multi-channel alignment: channel 2's window must be the SAME
            // absolute slice of its own stream.
            // --------------------------------------------------------------
            var multi = TriggeredAcquisition.CaptureMulti(
                new ISampleSource[]
                {
                    new SignalGenerator(48000, new[] { new Tone(1000, 1, 180) }, 0, 0, 42),
                    new SignalGenerator(48000, new[] { new Tone(700, 0.5, 30) }, 0, 0, 43)
                },
                0, 0.25, TriggerEdge.Rising, 10, 10, 777, null);
            double[] directB = new SignalGenerator(48000, new[] { new Tone(700, 0.5, 30) }, 0, 0, 43).Generate(200);
            bool aligned = multi.Triggered && multi.Windows[1].Length == 20;
            for (int i = 0; aligned && i < 20; i++)
            {
                if (multi.Windows[1][i] != directB[16 + i]) aligned = false;
            }
            SelfTest.Check(aligned, "multi-channel windows aligned on absolute indices");

            // --------------------------------------------------------------
            // Zero pre-trigger: the window begins AT the trigger sample.
            // --------------------------------------------------------------
            var preZero = TriggeredAcquisition.CaptureMulti(
                new ISampleSource[] { SignalGenerator.Sine(48000, 1000, 1, 0, 42) },
                0, 0.25, TriggerEdge.Rising, 0, 50, 4096, null);
            SelfTest.Check(preZero.Triggered && preZero.TriggerIndexInWindow == 0 && preZero.Windows[0].Length == 50,
                "zero pre-trigger window starts at the trigger sample");
            SelfTest.Check(preZero.Windows[0][0] == direct[2], "zero-pre window begins with the trigger sample");

            // --------------------------------------------------------------
            // No trigger on a finite source: honest tail, nothing fabricated.
            // --------------------------------------------------------------
            double[] dcTable = new double[50];
            for (int i = 0; i < dcTable.Length; i++) dcTable[i] = 1.0;
            var dc = TriggeredAcquisition.CaptureMulti(
                new ISampleSource[] { new ArbitrarySignal(dcTable, 1000, false) },
                0, 2.5, TriggerEdge.Rising, 10, 10, 64, null);
            SelfTest.Check(!dc.Triggered && dc.TriggerIndexInWindow == -1, "finite DC source never triggers");
            SelfTest.Check(dc.Windows[0].Length == 20, "no-trigger returns honest tail window");
            bool allOne = true;
            foreach (double v in dc.Windows[0])
            {
                if (v != 1.0) { allOne = false; break; }
            }
            SelfTest.Check(allOne, "no-trigger tail contains real samples");

            // --------------------------------------------------------------
            // Cancellation is polled between chunks.
            // --------------------------------------------------------------
            int polls = 0;
            var cancelled = TriggeredAcquisition.CaptureMulti(
                new ISampleSource[] { SignalGenerator.Sine(48000, 1000, 1, 0, 42) },
                0, 2.5, TriggerEdge.Rising, 10, 10, 128,
                delegate { polls++; return polls > 2; });
            SelfTest.Check(!cancelled.Triggered && cancelled.Windows[0].Length == 20,
                "cancellation honoured (honest tail)");

            // --------------------------------------------------------------
            // Validation.
            // --------------------------------------------------------------
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { TriggeredAcquisition.CaptureMulti(
                    new ISampleSource[] { SignalGenerator.Sine(48000, 1000, 1, 0, 42) },
                    1, 0, TriggerEdge.Rising, 1, 1, 64, null); },
                "invalid trigger channel rejected");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { TriggeredAcquisition.CaptureMulti(
                    new ISampleSource[] { SignalGenerator.Sine(48000, 1000, 1, 0, 42) },
                    0, 0, TriggerEdge.Rising, 1, 0, 64, null); },
                "zero post-trigger rejected");
        }
    }

    // ====================================================================
    // FftTests (Phase 5 stage 5.1: engine + windows + spectrum analyzer)
    // All numeric expectations verified by an independent Python mirror
    // before this file was written (see SESSION_LOG 3.15).
    // ====================================================================
    internal static class FftTests
    {
        public static void Run()
        {
            SelfTest.Section("FFT / engine + windows + spectrum");

            // --------------------------------------------------------------
            // Power-of-two helpers + validation.
            // --------------------------------------------------------------
            SelfTest.Check(FftEngine.IsPowerOfTwo(1024), "1024 is a power of two");
            SelfTest.Check(!FftEngine.IsPowerOfTwo(1000), "1000 is not a power of two");
            SelfTest.Check(!FftEngine.IsPowerOfTwo(0), "0 is not a power of two");
            SelfTest.CheckEqual(1024, FftEngine.NextPowerOfTwo(1000), "next power of two rounds up");
            SelfTest.CheckEqual(4096, FftEngine.NextPowerOfTwo(4096), "next power of two exact");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { FftEngine.Forward(new double[1000], new double[1000]); },
                "non-power-of-two FFT rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { SpectrumAnalyzer.Analyze(new double[1000], 48000, WindowKind.Hann, 8); },
                "analyzer rejects non-power-of-two block");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { SpectrumAnalyzer.Analyze(new double[1024], 0, WindowKind.Hann, 8); },
                "analyzer rejects non-positive sample rate");

            // --------------------------------------------------------------
            // Round-trip: Inverse(Forward(x)) == x.
            // --------------------------------------------------------------
            var rng = new Random(7);
            var signal = new double[1024];
            for (int i = 0; i < signal.Length; i++) signal[i] = rng.NextDouble() * 2.0 - 1.0;
            var re = (double[])signal.Clone();
            var im = new double[1024];
            FftEngine.Forward(re, im);
            FftEngine.Inverse(re, im);
            double maxErr = 0;
            for (int i = 0; i < 1024; i++)
            {
                double e = Math.Abs(re[i] - signal[i]);
                if (e > maxErr) maxErr = e;
            }
            SelfTest.Check(maxErr < 1e-9, "FFT/IFFT round-trip is identity", "maxErr=" + maxErr.ToString("E2", CultureInfo.InvariantCulture));

            // --------------------------------------------------------------
            // Coherent sine: exact single-bin spectrum (rect).
            // --------------------------------------------------------------
            const int N1 = 1024;
            const double Fs1 = 48000;
            var sine = new double[N1];
            for (int i = 0; i < N1; i++) sine[i] = Math.Sin(2.0 * Math.PI * 100 * i / N1);
            SpectrumResult r = SpectrumAnalyzer.Analyze(sine, Fs1, WindowKind.Rect, 8);
            SelfTest.CheckEqual(N1 / 2 + 1, r.Amplitudes.Length, "spectrum has N/2+1 bins");
            SelfTest.Check(Math.Abs(r.FundamentalHz - 100.0 * Fs1 / N1) < 1e-9, "fundamental at the exact bin");
            SelfTest.Check(Math.Abs(r.FundamentalAmplitude - 1.0) < 1e-9, "coherent amplitude reads 1.0",
                r.FundamentalAmplitude.ToString("F12", CultureInfo.InvariantCulture));
            double other = 0;
            for (int k = 1; k < N1 / 2; k++)
            {
                if (k == 100) continue;
                if (r.Amplitudes[k] > other) other = r.Amplitudes[k];
            }
            SelfTest.Check(other < 1e-9, "all other bins are zero", "max=" + other.ToString("E2", CultureInfo.InvariantCulture));
            SelfTest.Check(r.ThdPercent < 1e-6, "pure sine THD ~ 0", r.ThdPercent.ToString("E2", CultureInfo.InvariantCulture));
            SelfTest.Check(r.NoiseFloorDb < -180, "numerical noise floor below -180 dB",
                r.NoiseFloorDb.ToString("F1", CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(r.DcOffset) < 1e-9, "sine DC ~ 0");
            SelfTest.Check(Math.Abs(r.TotalRms - Math.Sqrt(0.5)) < 1e-9, "sine RMS = 0.7071");

            // --------------------------------------------------------------
            // Two tones read independently.
            // --------------------------------------------------------------
            var two = new double[N1];
            for (int i = 0; i < N1; i++)
            {
                two[i] = 0.7 * Math.Sin(2.0 * Math.PI * 50 * i / N1)
                       + 0.3 * Math.Sin(2.0 * Math.PI * 300 * i / N1 + 0.5);
            }
            SpectrumResult r2 = SpectrumAnalyzer.Analyze(two, Fs1, WindowKind.Rect, 8);
            SelfTest.Check(Math.Abs(r2.Amplitudes[50] - 0.7) < 1e-9, "tone A amplitude exact");
            SelfTest.Check(Math.Abs(r2.Amplitudes[300] - 0.3) < 1e-9, "tone B amplitude exact");

            // --------------------------------------------------------------
            // Windows: coherent gains.
            // --------------------------------------------------------------
            const int Nw = 4096;
            SelfTest.Check(Math.Abs(WindowFunctions.CoherentGain(WindowKind.Hann) - 0.5) < 1e-12, "Hann CG = 0.5");
            SelfTest.Check(Math.Abs(WindowFunctions.CoherentGain(WindowKind.Hamming) - 0.54) < 1e-12, "Hamming CG = 0.54");
            SelfTest.Check(Math.Abs(WindowFunctions.CoherentGain(WindowKind.BlackmanHarris) - 0.35875) < 1e-12, "BH CG = 0.35875 (the published 4-term table; the R95 audit corrected 0.35871)");
            SelfTest.Check(Math.Abs(WindowFunctions.CoherentGain(WindowKind.FlatTop) - 0.21557895) < 1e-12, "FlatTop CG = 0.21557895");
            double meanHann = 0;
            for (int i = 0; i < Nw; i++) meanHann += WindowFunctions.Value(WindowKind.Hann, i, Nw);
            SelfTest.Check(Math.Abs(meanHann / Nw - 0.5) < 1e-12, "window mean equals coherent gain");

            // --------------------------------------------------------------
            // Windowed amplitude stays calibrated; scalloping behaviour.
            // --------------------------------------------------------------
            SpectrumResult rh = SpectrumAnalyzer.Analyze(sine, Fs1, WindowKind.Hann, 8);
            SelfTest.Check(Math.Abs(rh.FundamentalAmplitude - 1.0) < 1e-9, "Hann-windowed coherent amplitude still 1.0",
                rh.FundamentalAmplitude.ToString("F12", CultureInfo.InvariantCulture));

            const int N2 = 4096;
            var offBin = new double[N2];
            for (int i = 0; i < N2; i++) offBin[i] = Math.Sin(2.0 * Math.PI * 100.5 * i / N2);
            SpectrumResult rft = SpectrumAnalyzer.Analyze(offBin, Fs1, WindowKind.FlatTop, 8);
            double ftPeak = 0;
            for (int k = 95; k <= 107; k++)
            {
                if (rft.Amplitudes[k] > ftPeak) ftPeak = rft.Amplitudes[k];
            }
            SelfTest.Check(ftPeak > 0.99 && ftPeak < 1.01, "flat-top reads off-bin amplitude within 1%",
                ftPeak.ToString("F4", CultureInfo.InvariantCulture));
            SpectrumResult rrect = SpectrumAnalyzer.Analyze(offBin, Fs1, WindowKind.Rect, 8);
            double rectPeak = 0;
            for (int k = 95; k <= 107; k++)
            {
                if (rrect.Amplitudes[k] > rectPeak) rectPeak = rrect.Amplitudes[k];
            }
            SelfTest.Check(rectPeak < 0.7, "rect window scallops an off-bin tone (-4 dB)",
                rectPeak.ToString("F4", CultureInfo.InvariantCulture));

            // --------------------------------------------------------------
            // Harmonics / THD: band-limited square (odd 1/n tones).
            // --------------------------------------------------------------
            var squareish = new double[N2];
            for (int i = 0; i < N2; i++)
            {
                double v = 0;
                for (int h = 1; h <= 39; h += 2)
                {
                    v += (1.0 / h) * Math.Sin(2.0 * Math.PI * 20 * h * i / N2);
                }
                squareish[i] = v;
            }
            SpectrumResult rs = SpectrumAnalyzer.Analyze(squareish, Fs1, WindowKind.Rect, 8);
            double expectedThd = 100.0 * Math.Sqrt(1.0 / 9 + 1.0 / 25 + 1.0 / 49);
            SelfTest.Check(Math.Abs(rs.ThdPercent - expectedThd) < 0.1, "square THD = sum of odd harmonics",
                rs.ThdPercent.ToString("F3", CultureInfo.InvariantCulture) + " vs " + expectedThd.ToString("F3", CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(rs.FundamentalAmplitude - 1.0) < 1e-6, "square fundamental reads 1.0");

            // --------------------------------------------------------------
            // DC + Nyquist handling.
            // --------------------------------------------------------------
            var withDc = new double[N1];
            for (int i = 0; i < N1; i++) withDc[i] = 0.25 + Math.Sin(2.0 * Math.PI * 100 * i / N1);
            SpectrumResult rd = SpectrumAnalyzer.Analyze(withDc, Fs1, WindowKind.Rect, 8);
            SelfTest.Check(Math.Abs(rd.DcOffset - 0.25) < 1e-9, "DC offset measured on raw samples");
            SelfTest.Check(Math.Abs(rd.TotalRms - 0.75) < 1e-9, "RMS includes DC");

            var nyquist = new double[N1];
            for (int i = 0; i < N1; i++) nyquist[i] = (i % 2 == 0) ? 1.0 : -1.0;
            SpectrumResult rn = SpectrumAnalyzer.Analyze(nyquist, Fs1, WindowKind.Rect, 8);
            SelfTest.Check(Math.Abs(rn.Amplitudes[N1 / 2] - 1.0) < 1e-9, "Nyquist bin amplitude exact (not doubled)");
        }
    }


    // =====================================================================
    // FFT editor (stage 5.2): FFTA-aligned masks, bin editing, the
    // one-sided-real IFFT round-trip, bounded undo/redo. Every numeric
    // expectation was verified against the independent Python mirror
    // (mirror52) BEFORE these tests were written.
    // =====================================================================
    internal static class FftEditorTests
    {
        public static void Run()
        {
            SelfTest.Section("FFT / editor: masks, bins, IFFT round-trip");

            // --------------------------------------------------------------
            // Shared demo signal — the analyzer view's declared source.
            // --------------------------------------------------------------
            const int Nd = 65536;
            const double FsD = 48000;
            var gen = new SignalGenerator(FsD, new[]
            {
                new Tone(1000, 1.0, 0),
                new Tone(2000, 0.02, 0),
                new Tone(3000, 0.05, 0)
            }, 0.001, 0, 0x454E46);
            double[] demo = gen.Generate(Nd);
            SpectrumResult rd = SpectrumAnalyzer.Analyze(demo, FsD, WindowKind.Hann, 8);

            // --------------------------------------------------------------
            // A. Unedited round-trip + unity mask.
            // --------------------------------------------------------------
            var ed = new SpectrumEditor(rd.Re, rd.Im, Nd, FsD);
            double[] frame0 = ed.OriginalWaveform();
            double[] w = ed.ToWaveform();
            double maxErr = 0;
            for (int i = 0; i < Nd; i++)
            {
                double e = Math.Abs(w[i] - frame0[i]);
                if (e > maxErr) maxErr = e;
            }
            SelfTest.Check(maxErr < 1e-12, "unedited IFFT round-trip is identity",
                "maxErr=" + maxErr.ToString("E2", CultureInfo.InvariantCulture));
            SelfTest.Check(ed.LastInverseImaginaryResidue < 1e-10, "inverse imaginary residue ~ 0",
                ed.LastInverseImaginaryResidue.ToString("E2", CultureInfo.InvariantCulture));
            SelfTest.Check(!ed.IsModified, "fresh editor reports unmodified");

            ed.ApplyMask(SpectrumMask.Unity(Nd / 2 + 1));
            double[] reU = ed.CopySpectrumRe();
            double[] reO = ed.CopyOriginalSpectrumRe();
            bool unitySame = true;
            for (int k = 0; k < reU.Length; k++)
            {
                if (reU[k] != reO[k]) { unitySame = false; break; }
            }
            SelfTest.Check(unitySame, "unity mask leaves the spectrum bit-identical");
            SelfTest.Check(ed.CanUndo && !ed.IsModified, "unity mask is undoable but is no modification");
            ed.Undo();

            // --------------------------------------------------------------
            // B. Hard low-pass: inclusive cutoff, harmonics removed.
            // --------------------------------------------------------------
            double[] lp = SpectrumMask.LowPass(Nd, FsD, 1500, 0, MaskShape.Rectangular);
            SelfTest.Check(lp[2048] == 1.0, "low-pass keeps the exact cutoff bin (inclusive)");
            SelfTest.Check(lp[2049] == 0.0, "low-pass zeroes the bin just above cutoff");
            SelfTest.Check(lp[0] == 1.0, "low-pass keeps DC");
            ed.ApplyMask(lp);
            SpectrumResult ml = SpectrumAnalyzer.MeasureFromSpectrum(
                ed.CopySpectrumRe(), ed.CopySpectrumIm(), null, FsD, WindowKind.Hann, 8);
            SelfTest.Check(Math.Abs(ml.FundamentalHz - 999.76) < 0.01 && Math.Abs(ml.FundamentalAmplitude - 0.9304) < 0.0005,
                "after low-pass: fundamental survives untouched",
                "f0=" + ml.FundamentalHz.ToString("F2", CultureInfo.InvariantCulture) +
                " A1=" + ml.FundamentalAmplitude.ToString("F4", CultureInfo.InvariantCulture));
            SelfTest.Check(ml.HarmonicAmplitudes[0] == 0 && ml.HarmonicAmplitudes[1] == 0 && ml.ThdPercent < 1e-9,
                "after low-pass: H2/H3 gone, THD ~ 0");
            ed.Undo();

            // --------------------------------------------------------------
            // C. Notch removes exactly its tone (shaped transition).
            // --------------------------------------------------------------
            double[] nt = SpectrumMask.Notch(Nd, FsD, 2000, 30, 10, MaskShape.Hann);
            SelfTest.Check(nt[2730] == 0.0, "notch gain at the H2 bin is 0");
            ed.ApplyMask(nt);
            SpectrumResult mn = SpectrumAnalyzer.MeasureFromSpectrum(
                ed.CopySpectrumRe(), ed.CopySpectrumIm(), null, FsD, WindowKind.Hann, 8);
            SelfTest.Check(Math.Abs(mn.FundamentalAmplitude - 0.9304) < 0.0005
                && Math.Abs(mn.HarmonicAmplitudes[1] - 0.0250) < 0.0002,
                "notch leaves the fundamental and the 3 kHz tone",
                "A1=" + mn.FundamentalAmplitude.ToString("F4", CultureInfo.InvariantCulture) +
                " H3=" + mn.HarmonicAmplitudes[1].ToString("F4", CultureInfo.InvariantCulture));
            SelfTest.Check(mn.HarmonicAmplitudes[0] < 1e-12, "notch removes the 2 kHz tone",
                mn.HarmonicAmplitudes[0].ToString("E2", CultureInfo.InvariantCulture));
            double[] wN = ed.ToWaveform();
            SpectrumEditDiff df = ed.Diff(frame0, wN);
            SelfTest.Check(df.BinsChanged > 27 && df.MaxDeltaDb > 200,
                "diff sees the notch (stop band + transition skirt)",
                "bins=" + df.BinsChanged + " maxDelta=" + df.MaxDeltaDb.ToString("F1", CultureInfo.InvariantCulture) + " dB");
            SelfTest.Check(Math.Abs(df.ErrorRms - 0.008660) < 1e-4,
                "error RMS = RMS of the windowed 2 kHz tone",
                df.ErrorRms.ToString("F6", CultureInfo.InvariantCulture));
            ed.Undo();

            // --------------------------------------------------------------
            // D. High-pass vs DC (FFTA semantics).
            // --------------------------------------------------------------
            double[] hp = SpectrumMask.HighPass(Nd, FsD, 100, 0, MaskShape.Rectangular);
            SelfTest.Check(hp[0] == 0.0, "high-pass with cutoff > 0 kills the DC bin");
            double[] hp0 = SpectrumMask.HighPass(Nd, FsD, 0, 0, MaskShape.Rectangular);
            SelfTest.Check(hp0[0] == 1.0, "high-pass with cutoff = 0 keeps DC (FFTA rule)");
            ed.ApplyMask(hp);
            double[] wH = ed.ToWaveform();
            double mean = 0;
            for (int i = 0; i < Nd; i++) mean += wH[i];
            mean /= Nd;
            SelfTest.Check(Math.Abs(mean) < 1e-12, "high-passed frame has zero mean",
                mean.ToString("E2", CultureInfo.InvariantCulture));
            ed.Undo();

            // --------------------------------------------------------------
            // E. Mask algebra.
            // --------------------------------------------------------------
            double[] bp = SpectrumMask.BandPass(Nd, FsD, 1000, 3000, 0, MaskShape.Rectangular);
            double[] bs = SpectrumMask.BandStop(Nd, FsD, 1000, 3000, 0, MaskShape.Rectangular);
            double maxSum = 0;
            for (int k = 0; k < bp.Length; k++)
            {
                double d2 = Math.Abs(bp[k] + bs[k] - 1.0);
                if (d2 > maxSum) maxSum = d2;
            }
            SelfTest.Check(maxSum < 1e-15, "band-stop is the exact complement of band-pass");
            double[] nt2 = SpectrumMask.Notch(Nd, FsD, 2000, 30, 0, MaskShape.Rectangular);
            double[] bs2 = SpectrumMask.BandStop(Nd, FsD, 1985, 2015, 0, MaskShape.Rectangular);
            bool notchEqual = true;
            for (int k = 0; k < nt2.Length; k++)
            {
                if (nt2[k] != bs2[k]) { notchEqual = false; break; }
            }
            SelfTest.Check(notchEqual, "notch(center, bw) == band-stop(center - bw/2, center + bw/2)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { SpectrumMask.BandPass(Nd, FsD, 3000, 1000, 0, MaskShape.Rectangular); },
                "band-pass rejects an inverted band");

            // --------------------------------------------------------------
            // F. Delete/extract bin windows (clamped at both ends).
            // --------------------------------------------------------------
            int halfD = Nd / 2;
            double[] dl = SpectrumMask.DeleteBins(halfD + 1, new[] { 0, 5, halfD }, 2);
            SelfTest.Check(dl[0] == 0 && dl[2] == 0 && dl[3] == 0 && dl[4] == 0 && dl[7] == 0 && dl[8] == 1,
                "delete mask windows clamp at bin 0 and span +/-width (bin 5 +/- 2 covers bins 3..7)");
            SelfTest.Check(dl[halfD - 3] == 1 && dl[halfD - 2] == 0 && dl[halfD] == 0,
                "delete mask windows clamp at Nyquist");
            double[] xl = SpectrumMask.ExtractBins(halfD + 1, new[] { 0, 5, halfD }, 2);
            bool complement = true;
            for (int k = 0; k < xl.Length; k++)
            {
                if (Math.Abs(1.0 - dl[k] - xl[k]) > 1e-15) { complement = false; break; }
            }
            SelfTest.Check(complement, "extract mask is the complement of the delete mask");

            // --------------------------------------------------------------
            // G. Transition shapes (LP cutoff 1000, transition 500; bin 1707
            //    = 1250.24 Hz, t = 0.5005; bin 2185 = 1600 Hz, beyond).
            // --------------------------------------------------------------
            double gHann = SpectrumMask.LowPass(Nd, FsD, 1000, 500, MaskShape.Hann)[1707];
            double gHamming = SpectrumMask.LowPass(Nd, FsD, 1000, 500, MaskShape.Hamming)[1707];
            double gBlackman = SpectrumMask.LowPass(Nd, FsD, 1000, 500, MaskShape.Blackman)[1707];
            double gFlatTop = SpectrumMask.LowPass(Nd, FsD, 1000, 500, MaskShape.FlatTop)[1707];
            double gKaiser = SpectrumMask.LowPass(Nd, FsD, 1000, 500, MaskShape.Kaiser)[1707];
            double gGaussian = SpectrumMask.LowPass(Nd, FsD, 1000, 500, MaskShape.Gaussian)[1707];
            SelfTest.Check(Math.Abs(gHann - 0.4992) < 0.002 && Math.Abs(gHamming - 0.4992) < 0.002
                && Math.Abs(gFlatTop - 0.4991) < 0.002 && Math.Abs(gKaiser - 0.4993) < 0.002,
                "Hann/Hamming/FlatTop/Kaiser transitions pass ~0.5 at the midpoint",
                gHann.ToString("F4", CultureInfo.InvariantCulture) + "/" + gHamming.ToString("F4", CultureInfo.InvariantCulture)
                + "/" + gFlatTop.ToString("F4", CultureInfo.InvariantCulture) + "/" + gKaiser.ToString("F4", CultureInfo.InvariantCulture));
            SelfTest.Check(Math.Abs(gBlackman - 0.6592) < 0.002 && Math.Abs(gGaussian - 0.6498) < 0.002,
                "Blackman/Gaussian transitions sit higher at the midpoint",
                gBlackman.ToString("F4", CultureInfo.InvariantCulture) + "/" + gGaussian.ToString("F4", CultureInfo.InvariantCulture));
            double[] gRect = SpectrumMask.LowPass(Nd, FsD, 1000, 500, MaskShape.Rectangular);
            SelfTest.Check(gRect[1707] == 1.0 && gRect[2185] == 0.0,
                "rectangular shape = delayed step inside the transition (FFTA smooth01)");

            // --------------------------------------------------------------
            // H. Bin editing primitives (coherent two-tone, N = 1024, Rect).
            // --------------------------------------------------------------
            const int N2 = 1024;
            const double Fs2 = 1024;
            var two = new double[N2];
            for (int i = 0; i < N2; i++)
            {
                two[i] = 0.7 * Math.Sin(2.0 * Math.PI * 100 * i / N2)
                       + 0.3 * Math.Sin(2.0 * Math.PI * 300 * i / N2);
            }
            SpectrumResult r2 = SpectrumAnalyzer.Analyze(two, Fs2, WindowKind.Rect, 8);
            var e2 = new SpectrumEditor(r2.Re, r2.Im, N2, Fs2);
            SelfTest.Check(Math.Abs(BinAmplitude(e2, 100) - 0.7) < 1e-9
                && Math.Abs(BinAmplitude(e2, 300) - 0.3) < 1e-9,
                "two-tone reference amplitudes at the exact bins");

            e2.ScaleBin(100, 0.5);
            SelfTest.Check(Math.Abs(BinAmplitude(e2, 100) - 0.35) < 1e-12,
                "bin gain scales the amplitude exactly",
                BinAmplitude(e2, 100).ToString("F6", CultureInfo.InvariantCulture));
            double phi0 = Math.Atan2(e2.CopySpectrumIm()[300], e2.CopySpectrumRe()[300]);
            e2.RotateBin(300, Math.PI / 2);
            double phi1 = Math.Atan2(e2.CopySpectrumIm()[300], e2.CopySpectrumRe()[300]);
            SelfTest.Check(Math.Abs(phi1) < 1e-9 && Math.Abs(phi0 + Math.PI / 2) < 1e-9,
                "bin rotation shifts the phase by the given angle",
                Math.Abs(phi1 - phi0 - Math.PI / 2).ToString("E2", CultureInfo.InvariantCulture) + " rad");

            double[] w2 = e2.ToWaveform();
            double rms2 = 0;
            for (int i = 0; i < N2; i++) rms2 += w2[i] * w2[i];
            rms2 = Math.Sqrt(rms2 / N2);
            SelfTest.Check(Math.Abs(rms2 - Math.Sqrt((0.35 * 0.35 + 0.3 * 0.3) / 2)) < 1e-9,
                "edited frame RMS is exact", rms2.ToString("F9", CultureInfo.InvariantCulture));

            SpectrumResult m2 = SpectrumAnalyzer.MeasureFromSpectrum(
                e2.CopySpectrumRe(), e2.CopySpectrumIm(), w2, Fs2, WindowKind.Rect, 8);
            SelfTest.Check(Math.Abs(m2.FundamentalAmplitude - 0.35) < 1e-9
                && Math.Abs(m2.ThdPercent - 100.0 * 0.3 / 0.35) < 0.001,
                "re-measuring the edited spectrum (H3 lands on the 300-bin)",
                "A1=" + m2.FundamentalAmplitude.ToString("F4", CultureInfo.InvariantCulture) +
                " THD=" + m2.ThdPercent.ToString("F3", CultureInfo.InvariantCulture) + " %");

            // Undo x2 restores bit-exactly, redo re-applies, reset returns home.
            e2.Undo();
            e2.Undo();
            SelfTest.Check(e2.CopySpectrumRe()[100] == r2.Re[100]
                && Math.Abs(Math.Atan2(e2.CopySpectrumIm()[300], e2.CopySpectrumRe()[300]) + Math.PI / 2) < 1e-9,
                "undo restores the pre-edit spectrum bit-exactly");
            e2.Redo();
            SelfTest.Check(Math.Abs(BinAmplitude(e2, 100) - 0.35) < 1e-12, "redo re-applies the edit");
            e2.Reset();
            SelfTest.Check(!e2.IsModified && e2.CopySpectrumRe()[100] == r2.Re[100],
                "reset returns to the analysis-time spectrum");

            // Undo depth is bounded.
            var e4 = new SpectrumEditor(r2.Re, r2.Im, N2, Fs2);
            for (int i = 0; i < 20; i++) e4.ScaleBin(5, 1.0);
            int undone = 0;
            while (e4.Undo()) undone++;
            SelfTest.CheckEqual(SpectrumEditor.UndoLimit, undone, "undo depth is bounded at the limit");

            // --------------------------------------------------------------
            // I. Rotating DC then inverting drops it (FFTA enforcement).
            // --------------------------------------------------------------
            var dcSig = new double[N2];
            for (int i = 0; i < N2; i++) dcSig[i] = 0.25 + 0.5 * Math.Sin(2.0 * Math.PI * 50 * i / N2);
            SpectrumResult r3 = SpectrumAnalyzer.Analyze(dcSig, Fs2, WindowKind.Rect, 8);
            var e3 = new SpectrumEditor(r3.Re, r3.Im, N2, Fs2);
            double[] w3orig = e3.OriginalWaveform();
            double mean0 = 0;
            for (int i = 0; i < N2; i++) mean0 += w3orig[i];
            mean0 /= N2;
            e3.RotateBin(0, Math.PI / 2);
            double[] w3 = e3.ToWaveform();
            double mean3 = 0;
            for (int i = 0; i < N2; i++) mean3 += w3[i];
            mean3 /= N2;
            SelfTest.Check(Math.Abs(mean0 - 0.25) < 1e-9 && Math.Abs(mean3) < 1e-12,
                "rotated DC is dropped by the real-output enforcement (FFTA behaviour)",
                mean0.ToString("F4", CultureInfo.InvariantCulture) + " -> " + mean3.ToString("E2", CultureInfo.InvariantCulture));

            // --------------------------------------------------------------
            // J. Validation + path consistency.
            // --------------------------------------------------------------
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { e2.ScaleBin(-1, 1.0); }, "editor rejects a negative bin");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { e2.ScaleBin(N2 / 2 + 1, 1.0); }, "editor rejects a bin above N/2");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { e2.ApplyMask(new double[10]); }, "editor rejects a wrong-length mask");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { SpectrumAnalyzer.MeasureFromSpectrum(new double[6], new double[6], null, 1000, WindowKind.Rect, 8); },
                "measure rejects a malformed spectrum length");

            SpectrumResult rmFull = SpectrumAnalyzer.MeasureFromSpectrum(r2.Re, r2.Im, two, Fs2, WindowKind.Rect, 8);
            SelfTest.Check(rmFull.FundamentalAmplitude == r2.FundamentalAmplitude
                && rmFull.ThdPercent == r2.ThdPercent && rmFull.NoiseFloorDb == r2.NoiseFloorDb,
                "measure-from-spectrum reproduces Analyze exactly (full arrays)");
            SpectrumResult rmHalf = SpectrumAnalyzer.MeasureFromSpectrum(
                e2.CopySpectrumRe(), e2.CopySpectrumIm(), null, Fs2, WindowKind.Rect, 8);
            SelfTest.Check(rmHalf.FundamentalAmplitude == r2.FundamentalAmplitude,
                "one-sided buffer path equals the full-spectrum path");

            // --------------------------------------------------------------
            // K. Window compensation (display reconstruction of the frame).
            // --------------------------------------------------------------
            double[] compRect = WindowFunctions.Compensate(WindowKind.Rect, two, 0.25);
            bool rectIdentity = true;
            for (int i = 0; i < N2; i++)
            {
                if (compRect[i] != two[i]) { rectIdentity = false; break; }
            }
            SelfTest.Check(rectIdentity, "rect compensation is the identity (window = 1)");

            var hannFrame = new double[N2];
            for (int i = 0; i < N2; i++) hannFrame[i] = WindowFunctions.Value(WindowKind.Hann, i, N2);
            double[] compHann = WindowFunctions.Compensate(WindowKind.Hann, hannFrame, 0.25);
            int ones = 0;
            for (int i = 0; i < N2; i++)
            {
                if (compHann[i] == 1.0) ones++;
                else if (compHann[i] != 0.0) ones = -1000;
            }
            SelfTest.Check(ones == 683, "Hann compensation reconstructs exactly inside the guard (683 of 1024 at guard 0.25)",
                "ones=" + ones.ToString(CultureInfo.InvariantCulture));
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { WindowFunctions.Compensate(WindowKind.Hann, hannFrame, 0.0); },
                "compensation rejects a non-positive guard");
        }

        private static double BinAmplitude(SpectrumEditor editor, int bin)
        {
            double[] re = editor.CopySpectrumRe();
            double[] im = editor.CopySpectrumIm();
            return 2.0 * Math.Sqrt(re[bin] * re[bin] + im[bin] * im[bin]) / editor.Length;
        }
    }


    // =====================================================================
    // FFTA native bridge (stage 5.3): P/Invoke vs the C# mirror engine.
    // Tolerances are MEASURED against the FFTA portable-reference backend
    // (golden vectors, sandbox gcc build): spectrum agreement sits at the
    // float32 rounding level (~1e-5 relative to the peak bin); the bounds
    // below carry ~100x headroom for compiler/libm variation (MSVC vs gcc).
    // When Enf.Ffta.dll is absent the whole section is SKIPPED — never
    // faked (build it: libs/FFT_lib/build-ffta-dll.bat).
    // =====================================================================
    internal static class FftaNativeTests
    {
        public static void Run()
        {
            SelfTest.Section("FFTA native bridge (dll)");

            if (!FftaNative.IsAvailable)
            {
                SelfTest.Check(true, "Enf.Ffta.dll not loadable — section SKIPPED. Reason: "
                    + (FftaNative.UnavailableReason.Length > 0 ? FftaNative.UnavailableReason : "unknown")
                    + " (build: libs/FFT_lib/build-ffta-dll-cmsis.bat)");
                return;
            }

            const int N = 1024;
            const double Fs = 1024;

            // Shared two-tone block, float32-cast like the native input.
            var samples = new double[N];
            for (int i = 0; i < N; i++)
            {
                samples[i] = 0.7 * Math.Sin(2.0 * Math.PI * 100 * i / N)
                           + 0.3 * Math.Sin(2.0 * Math.PI * 300 * i / N);
            }
            float[] input = new float[N];
            var f64 = new double[N];
            for (int i = 0; i < N; i++)
            {
                input[i] = (float)samples[i];
                f64[i] = input[i];
            }

            using (var session = new FftaSession(N, Fs, WindowKind.Hann))
            {
                session.Process(input);
                SpectrumResult expected = SpectrumAnalyzer.Analyze(f64, Fs, WindowKind.Hann, 8);

                SelfTest.Check(Math.Abs(session.FundamentalHz - expected.FundamentalHz) < 1e-6,
                    "native F0 equals the C# bin (two-tone)",
                    session.FundamentalHz.ToString("F3", CultureInfo.InvariantCulture) + " vs " +
                    expected.FundamentalHz.ToString("F3", CultureInfo.InvariantCulture));
                SelfTest.Check(Math.Abs(session.FundamentalAmplitude - expected.FundamentalAmplitude) < 1e-4,
                    "native A1 agrees (two-tone, measured max err 1e-6)",
                    session.FundamentalAmplitude.ToString("F6", CultureInfo.InvariantCulture) + " vs " +
                    expected.FundamentalAmplitude.ToString("F6", CultureInfo.InvariantCulture));
                SelfTest.Check(Math.Abs(session.ThdPercent - expected.ThdPercent) < 5e-3,
                    "native THD agrees (two-tone 42.857 %)",
                    session.ThdPercent.ToString("F4", CultureInfo.InvariantCulture) + " vs " +
                    expected.ThdPercent.ToString("F4", CultureInfo.InvariantCulture));

                float[] fRe = session.GetSpectrumRe();
                float[] fIm = session.GetSpectrumIm();
                float[] fMag = session.GetMagnitude();

                // Spectrum vs the C# double engine on the same f32 samples.
                double[] wRe = WindowFunctions.Apply(WindowKind.Hann, f64);
                var wIm = new double[N];
                var eRe = (double[])wRe.Clone();
                var eIm = new double[N];
                FftEngine.Forward(eRe, eIm);
                double peak = 0;
                for (int k = 0; k <= N / 2; k++)
                {
                    double m = Math.Sqrt(eRe[k] * eRe[k] + eIm[k] * eIm[k]);
                    if (m > peak) peak = m;
                }
                double maxSpec = 0;
                for (int k = 0; k <= N / 2; k++)
                {
                    double dre = Math.Abs(fRe[k] - eRe[k]);
                    double dim = Math.Abs(fIm[k] - eIm[k]);
                    if (dre > maxSpec) maxSpec = dre;
                    if (dim > maxSpec) maxSpec = dim;
                }
                SelfTest.Check(maxSpec / peak < 1e-3,
                    "native spectrum matches the double engine (measured 1.1e-5 of peak)",
                    (maxSpec / peak).ToString("E2", CultureInfo.InvariantCulture));

                double cg = WindowFunctions.CoherentGain(WindowKind.Hann);
                double maxAmp = 0;
                for (int k = 0; k <= N / 2; k++)
                {
                    double scale = (k == 0 || k == N / 2) ? 1.0 / N : 2.0 / N;
                    double amp = Math.Sqrt(eRe[k] * eRe[k] + eIm[k] * eIm[k]) * scale / cg;
                    double d = Math.Abs(fMag[k] - amp);
                    if (d > maxAmp) maxAmp = d;
                }
                SelfTest.Check(maxAmp < 1e-4,
                    "native amplitudes match the double engine (measured 2.5e-6)",
                    maxAmp.ToString("E2", CultureInfo.InvariantCulture));

                // Round-trip: same one-sided spectrum through the native and
                // C# inverses (conjugate rebuild + 1/N).
                var cRe = new float[N / 2 + 1];
                var cIm = new float[N / 2 + 1];
                for (int k = 0; k <= N / 2; k++)
                {
                    cRe[k] = (float)eRe[k];
                    cIm[k] = (float)eIm[k];
                }
                float[] nativeBack = session.Inverse(cRe, cIm);
                var fullRe = new double[N];
                var fullIm = new double[N];
                for (int k = 0; k <= N / 2; k++)
                {
                    fullRe[k] = eRe[k];
                    fullIm[k] = eIm[k];
                }
                fullIm[0] = 0;
                fullIm[N / 2] = 0;
                for (int k = 1; k < N / 2; k++)
                {
                    fullRe[N - k] = fullRe[k];
                    fullIm[N - k] = -fullIm[k];
                }
                FftEngine.Inverse(fullRe, fullIm);
                double maxIrt = 0;
                for (int i = 0; i < N; i++)
                {
                    double d = Math.Abs(nativeBack[i] - fullRe[i]);
                    if (d > maxIrt) maxIrt = d;
                }
                SelfTest.Check(maxIrt < 1e-3,
                    "native IFFT round-trip matches the C# inverse (measured 1.4e-7)",
                    maxIrt.ToString("E2", CultureInfo.InvariantCulture));

                // Mask agreement: smooth notch gains through both engines.
                double[] gain = SpectrumMask.Notch(N, Fs, 300, 10, 5, MaskShape.Hann);
                var maskF = new float[N / 2 + 1];
                for (int k = 0; k <= N / 2; k++) maskF[k] = (float)gain[k];
                var mRe = (float[])cRe.Clone();
                var mIm = (float[])cIm.Clone();
                FftaNative.ApplyMask(mRe, mIm, maskF);
                double maxMask = 0;
                for (int k = 0; k <= N / 2; k++)
                {
                    double dre = Math.Abs(mRe[k] - cRe[k] * gain[k]);
                    double dim = Math.Abs(mIm[k] - cIm[k] * gain[k]);
                    if (dre > maxMask) maxMask = dre;
                    if (dim > maxMask) maxMask = dim;
                }
                SelfTest.Check(maxMask < 1e-3,
                    "native mask application matches the double multiply",
                    maxMask.ToString("E2", CultureInfo.InvariantCulture));
            }

            // Demo signal, N = 4096: the analyzer's declared source.
            const int Nd = 4096;
            const double Fsd = 48000;
            var gen = new SignalGenerator(Fsd, new[]
            {
                new Tone(1000, 1.0, 0),
                new Tone(2000, 0.02, 0),
                new Tone(3000, 0.05, 0)
            }, 0.001, 0, 0x454E46);
            double[] demoD = gen.Generate(Nd);
            var demoF = new float[Nd];
            var demo64 = new double[Nd];
            for (int i = 0; i < Nd; i++)
            {
                demoF[i] = (float)demoD[i];
                demo64[i] = demoF[i];
            }

            using (var session = new FftaSession(Nd, Fsd, WindowKind.Hann))
            {
                session.Process(demoF);
                SpectrumResult expected = SpectrumAnalyzer.Analyze(demo64, Fsd, WindowKind.Hann, 8);
                SelfTest.Check(Math.Abs(session.FundamentalAmplitude - expected.FundamentalAmplitude) < 1e-4
                    && Math.Abs(session.FundamentalAmplitude - 0.9304) < 1e-3,
                    "native demo A1 ~ 0.9304 (Hann, N = 4096)",
                    session.FundamentalAmplitude.ToString("F5", CultureInfo.InvariantCulture));
                SelfTest.Check(Math.Abs(session.ThdPercent - expected.ThdPercent) < 5e-3,
                    "native demo THD agrees",
                    session.ThdPercent.ToString("F4", CultureInfo.InvariantCulture) + " vs " +
                    expected.ThdPercent.ToString("F4", CultureInfo.InvariantCulture));
            }

            // FlatTop with FFTA's own classic coefficients (1, -1.93, 1.29,
            // -0.388, 0.0322 — peak-normalized, CG = 1): the C# engine's
            // mean-normalized coefficients describe the same window shape in
            // a different scale; this test compares against FFTA's definition.
            using (var session = new FftaSession(Nd, Fsd, WindowKind.FlatTop))
            {
                session.Process(demoF);
                float[] mag = session.GetMagnitude();
                var ftWin = new double[Nd];
                for (int n = 0; n < Nd; n++)
                {
                    double t = 2.0 * Math.PI * n / Nd;
                    ftWin[n] = 1.0 - 1.93 * Math.Cos(t) + 1.29 * Math.Cos(2 * t)
                             - 0.388 * Math.Cos(3 * t) + 0.0322 * Math.Cos(4 * t);
                }
                double ftCg = 0;
                for (int n = 0; n < Nd; n++) ftCg += ftWin[n];
                ftCg /= Nd;
                var re = new double[Nd];
                for (int i = 0; i < Nd; i++) re[i] = demo64[i] * ftWin[i];
                var im = new double[Nd];
                FftEngine.Forward(re, im);
                double maxAmp = 0;
                for (int k = 0; k <= Nd / 2; k++)
                {
                    double scale = (k == 0 || k == Nd / 2) ? 1.0 / Nd : 2.0 / Nd;
                    double amp = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) * scale / ftCg;
                    double d = Math.Abs(mag[k] - amp);
                    if (d > maxAmp) maxAmp = d;
                }
                SelfTest.Check(maxAmp < 1e-4,
                    "native FlatTop amplitudes match FFTA's coefficient definition (measured 1.1e-6)",
                    maxAmp.ToString("E2", CultureInfo.InvariantCulture));
                SelfTest.Check(Math.Abs(session.FundamentalAmplitude - 1.0) < 5e-3,
                    "native FlatTop demo A1 ~ 1.0",
                    session.FundamentalAmplitude.ToString("F5", CultureInfo.InvariantCulture));
            }

            // Validation: unsupported window + bad sizes.
            SelfTest.CheckThrows<NotSupportedException>(
                delegate { new FftaSession(N, Fs, WindowKind.BlackmanHarris); },
                "native path rejects the 4-term BH (no FFTA counterpart)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new FftaSession(1000, Fs, WindowKind.Hann); },
                "native session rejects a non-power-of-two size");

            // --------------------------------------------------------------
            // Stage 5.6: build identity, Q15/Q31 fixed-point verification,
            // CMSIS backend switch, stage profiler. Every tolerance below
            // was MEASURED against the gcc-built reference in the
            // development sandbox (numbers in the check texts) with a
            // 2-3x margin; every check degrades honestly on the plain
            // reference DLL (CMSIS:OFF, PROFILING:OFF).
            // --------------------------------------------------------------
            SelfTest.Check(FftaNative.BuildInfo.StartsWith("FFTA", StringComparison.Ordinal)
                && FftaNative.BuildInfo.Contains("CMSIS:") && FftaNative.BuildInfo.Contains("PROFILING:"),
                "BuildInfo identifies the DLL contents (stale-build trap)",
                FftaNative.BuildInfo);

            const int Nf = 4096;
            var fixedIn = new float[Nf];
            for (int i = 0; i < Nf; i++)
            {
                fixedIn[i] = (float)(0.9 * Math.Sin(2.0 * Math.PI * 100 * i / Nf)
                                   + 0.05 * Math.Sin(2.0 * Math.PI * 300 * i / Nf + 0.7));
            }
            var q15re = new float[Nf / 2 + 1];
            var q15im = new float[Nf / 2 + 1];
            var q31re = new float[Nf / 2 + 1];
            var q31im = new float[Nf / 2 + 1];

            // F32 reference: a Rect-window session on the same samples
            // (the fixed kernels are FFT-only, no window).
            using (var rect = new FftaSession(Nf, 48000, WindowKind.Rect))
            {
                rect.Process(fixedIn);
                float[] fRe = rect.GetSpectrumRe();
                float[] fIm = rect.GetSpectrumIm();

                FftaNative.Q15Spectrum(fixedIn, q15re, q15im);
                double q15Max = 0; int q15Worst = -1;
                for (int k = 0; k < fRe.Length; k++)
                {
                    double d = Math.Sqrt((q15re[k] - fRe[k]) * (q15re[k] - fRe[k])
                                       + (q15im[k] - fIm[k]) * (q15im[k] - fIm[k]));
                    if (d > q15Max) { q15Max = d; q15Worst = k; }
                }
                double a100 = Math.Sqrt((double)q15re[100] * q15re[100] + (double)q15im[100] * q15im[100]);
                double a300 = Math.Sqrt((double)q15re[300] * q15re[300] + (double)q15im[300] * q15im[300]);
                double a100f = Math.Sqrt((double)fRe[100] * fRe[100] + (double)fIm[100] * fIm[100]);
                double a300f = Math.Sqrt((double)fRe[300] * fRe[300] + (double)fIm[300] * fIm[300]);
                SelfTest.Check(q15Max < 2.5
                    && Math.Abs(a100 - a100f) / a100f < 0.005
                    && Math.Abs(a300 - a300f) / a300f < 0.01,
                    "Q15 fixed-point FFT vs F32 (two-tone N=4096): max bin dev < 2.5 (measured 0.79), A(100) < 0.5% (measured 0.004%), A(300) < 1% (measured 0.096%)",
                    "max " + q15Max.ToString("F3", CultureInfo.InvariantCulture) + " @ bin " + q15Worst
                    + ", A100 err " + (100 * (a100 - a100f) / a100f).ToString("F4", CultureInfo.InvariantCulture) + "%");

                FftaNative.Q31Spectrum(fixedIn, q31re, q31im);
                double q31Max = 0; int q31Worst = -1;
                for (int k = 0; k < fRe.Length; k++)
                {
                    double d = Math.Sqrt((q31re[k] - fRe[k]) * (q31re[k] - fRe[k])
                                       + (q31im[k] - fIm[k]) * (q31im[k] - fIm[k]));
                    if (d > q31Max) { q31Max = d; q31Worst = k; }
                }
                double a100q31 = Math.Sqrt((double)q31re[100] * q31re[100] + (double)q31im[100] * q31im[100]);
                SelfTest.Check(q31Max < 0.1 && Math.Abs(a100q31 - a100f) / a100f < 0.0001,
                    "Q31 fixed-point FFT vs F32: max bin dev < 0.1 (measured 0.016), A(100) < 0.01% (measured 0.000003%)",
                    "max " + q31Max.ToString("F4", CultureInfo.InvariantCulture) + " @ bin " + q31Worst);

                // Full-scale negative DC: the saturation proof (block-scaled
                // FFT must return bin0 = -N exactly, no wraparound). Keep a
                // pristine copy — the CMSIS agreement check below must compare
                // BOTH backends over the SAME two-tone block (the R58d fix:
                // comparing CMSIS(all -1) vs reference(two-tone) produced a
                // phantom "max 4096 @ bin 0" failure).
                float[] twoTone = (float[])fixedIn.Clone();
                for (int i = 0; i < Nf; i++) fixedIn[i] = -1f;
                FftaNative.Q15Spectrum(fixedIn, q15re, q15im);
                double q15Leak = 0;
                for (int k = 1; k < q15re.Length; k++)
                {
                    double m = Math.Sqrt((double)q15re[k] * q15re[k] + (double)q15im[k] * q15im[k]);
                    if (m > q15Leak) q15Leak = m;
                }
                FftaNative.Q31Spectrum(fixedIn, q31re, q31im);
                double q31Leak = 0;
                for (int k = 1; k < q31re.Length; k++)
                {
                    double m = Math.Sqrt((double)q31re[k] * q31re[k] + (double)q31im[k] * q31im[k]);
                    if (m > q31Leak) q31Leak = m;
                }
                SelfTest.Check(Math.Abs(q15re[0] + Nf) < 0.5 && q15Leak < 1.0
                    && Math.Abs(q31re[0] + Nf) < 0.5 && q31Leak < 0.01,
                    "full-scale -1.0 DC: bin0 = -N exactly, no wraparound (Q15 leak measured 0.18, Q31 0.000002)",
                    "Q15 bin0 " + q15re[0].ToString("F1", CultureInfo.InvariantCulture)
                    + " leak " + q15Leak.ToString("F3", CultureInfo.InvariantCulture)
                    + " | Q31 leak " + q31Leak.ToString("F6", CultureInfo.InvariantCulture));
                Array.Copy(twoTone, fixedIn, Nf);   // restore the two-tone block

                // CMSIS backend: switch, agreement, switch back, session
                // still usable. Honest false when the DLL has no CMSIS.
                bool cmsisSwitched = rect.SetBackend(FftaBackendKind.NativeFast);
                if (cmsisSwitched != FftaNative.HasCmsisBackend)
                {
                    SelfTest.Check(false, "SetBackend(NativeFast) matches HasCmsisBackend (refusal is honest)",
                        "switched=" + cmsisSwitched + " has=" + FftaNative.HasCmsisBackend);
                }
                else if (cmsisSwitched)
                {
                    rect.Process(fixedIn);
                    float[] cRe = rect.GetSpectrumRe();
                    float[] cIm = rect.GetSpectrumIm();
                    double cmsisMax = 0; int cmsisWorst = -1;
                    for (int k = 0; k < fRe.Length; k++)
                    {
                        double d = Math.Sqrt((cRe[k] - fRe[k]) * (cRe[k] - fRe[k])
                                           + (cIm[k] - fIm[k]) * (cIm[k] - fIm[k]));
                        if (d > cmsisMax) { cmsisMax = d; cmsisWorst = k; }
                    }
                    SelfTest.Check(cmsisMax < 0.1,
                        "CMSIS backend vs reference backend: float32-rounding agreement (measured max 0.0162 = 0.0009% of peak)",
                        "max " + cmsisMax.ToString("F4", CultureInfo.InvariantCulture) + " @ bin " + cmsisWorst);
                    SelfTest.Check(rect.SetBackend(FftaBackendKind.Reference),
                        "switch back to the reference backend succeeds");

                    // arm_rfft_fast_f32 supports 32..4096 (CMSIS-DSP docs):
                    // a bigger size must refuse honestly, never silently run
                    // the O(N^2) portable reference (the R58d analyzer freeze).
                    using (var big = new FftaSession(65536, 48000, WindowKind.Hann))
                    {
                        SelfTest.Check(!big.SetBackend(FftaBackendKind.NativeFast),
                            "CMSIS refuses N=65536 honestly (arm_rfft_fast supports 32..4096)");
                    }
                }
                else
                {
                    SelfTest.Check(true,
                        "CMSIS not compiled in this DLL - SetBackend refused honestly (build: build-ffta-dll-cmsis.bat)");
                }

                // Stage profiler: real numbers when compiled in, null when off.
                rect.Process(fixedIn);
                double[] profile = rect.GetStageProfileMicros();
                if (FftaNative.HasProfiling)
                {
                    SelfTest.Check(profile != null && profile.Length == 14
                        && profile[4] > 0 && profile[13] >= profile[4],
                        "stage profiler: 14 slots, fft stage > 0, total >= fft (sandbox N=4096: fft 24.8 us, total 64.5 us CMSIS / 154.8 ms reference)",
                        profile == null ? "null" : "fft " + profile[4].ToString("F1", CultureInfo.InvariantCulture)
                            + " us, total " + profile[13].ToString("F1", CultureInfo.InvariantCulture) + " us");
                }
                else
                {
                    SelfTest.Check(profile == null,
                        "profiling off in this DLL - honest null (build: build-ffta-dll-cmsis.bat)");
                }
            }

            // Fixed-point validation: length and capacity contracts.
            SelfTest.CheckThrows<ArgumentException>(
                delegate { FftaNative.Q15Spectrum(new float[1000], q15re, q15im); },
                "Q15 rejects a non-power-of-two length");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { FftaNative.Q31Spectrum(new float[64], new float[3], new float[3]); },
                "Q31 rejects an undersized output array");
        }
    }


    // =====================================================================
    // STFT spectrogram (stage 5.4): FFTA-aligned framing + the app-wide
    // amplitude convention. Expectations verified by the independent
    // Python mirror (mirror54) BEFORE these tests were written.
    // =====================================================================
    internal static class FftStftTests
    {
        public static void Run()
        {
            SelfTest.Section("FFT / STFT spectrogram");

            // --------------------------------------------------------------
            // Frame-count formula (FFTA scheduler: 1 + (L-N)/hop).
            // --------------------------------------------------------------
            var zeros = new double[1000];
            SelfTest.CheckEqual(12, StftAnalyzer.Analyze(zeros, 1000, WindowKind.Hann, 256, 64).FrameCount,
                "frame count: N=256 hop=64 L=1000 -> 12");
            SelfTest.CheckEqual(3, StftAnalyzer.Analyze(zeros, 1000, WindowKind.Hann, 256, 256).FrameCount,
                "frame count: hop = N -> 3");
            SelfTest.CheckEqual(1, StftAnalyzer.Analyze(new double[256], 1000, WindowKind.Hann, 256, 64).FrameCount,
                "frame count: L = N -> 1");
            SelfTest.CheckEqual(184, StftAnalyzer.Analyze(new double[48000], 48000, WindowKind.Hann, 1024, 256).FrameCount,
                "frame count: N=1024 hop=256 L=48000 -> 184");

            // --------------------------------------------------------------
            // Validation.
            // --------------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { StftAnalyzer.Analyze(zeros, 1000, WindowKind.Hann, 256, 0); },
                "STFT rejects hop = 0");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { StftAnalyzer.Analyze(zeros, 1000, WindowKind.Hann, 256, 512); },
                "STFT rejects hop > N");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { StftAnalyzer.Analyze(new double[100], 1000, WindowKind.Hann, 256, 64); },
                "STFT rejects a block shorter than the window");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { StftAnalyzer.Analyze(zeros, 1000, WindowKind.Hann, 1000, 64); },
                "STFT rejects a non-power-of-two window");

            // --------------------------------------------------------------
            // Coherent two-tone: every frame reads the tones exactly
            // (on-bin + periodic Hann + CG compensation).
            // --------------------------------------------------------------
            const int N = 256;
            const double Fs = 256;
            var two = new double[1000];
            for (int i = 0; i < two.Length; i++)
            {
                two[i] = 0.7 * Math.Sin(2.0 * Math.PI * 32 * i / N)
                       + 0.3 * Math.Sin(2.0 * Math.PI * 96 * i / N);
            }
            StftResult r = StftAnalyzer.Analyze(two, Fs, WindowKind.Hann, N, 64);
            SelfTest.CheckEqual(129, r.Bins, "two-tone bins = N/2 + 1");
            SelfTest.Check(Math.Abs(r.HopSeconds - 64.0 / 256.0) < 1e-12
                && Math.Abs(r.BinWidthHz - 1.0) < 1e-12
                && Math.Abs(r.FrameStartSeconds[11] - 2.75) < 1e-12,
                "hop/bin/time metadata exact");
            double worst32 = 0, worst96 = 0, worstOff = 0;
            for (int f = 0; f < r.FrameCount; f++)
            {
                worst32 = Math.Max(worst32, Math.Abs(Math.Pow(10, r.Db[f][32] / 20) - 0.7));
                worst96 = Math.Max(worst96, Math.Abs(Math.Pow(10, r.Db[f][96] / 20) - 0.3));
                for (int k = 1; k < r.Bins - 1; k++)
                {
                    if (k == 32 || k == 96) continue;
                    worstOff = Math.Max(worstOff, Math.Pow(10, r.Db[f][k] / 20));
                }
            }
            SelfTest.Check(worst32 < 1e-9, "every frame reads tone A exactly",
                worst32.ToString("E2", CultureInfo.InvariantCulture));
            SelfTest.Check(worst96 < 1e-9, "every frame reads tone B exactly",
                worst96.ToString("E2", CultureInfo.InvariantCulture));
            SelfTest.Check(worstOff < 0.36, "off-bin content stays at the Hann shoulder (~0.35)",
                worstOff.ToString("F4", CultureInfo.InvariantCulture));

            // --------------------------------------------------------------
            // Chirp: the peak bin walks up with time (mirror-verified).
            // --------------------------------------------------------------
            const int Nc = 1024;
            const double Fsc = 48000;
            var chirp = new double[48000];
            double phase = 0;
            for (int i = 0; i < chirp.Length; i++)
            {
                double t = (double)i / Fsc;
                double freq = 200.0 + (15000.0 - 200.0) * t;
                phase += 2.0 * Math.PI * freq / Fsc;
                chirp[i] = Math.Sin(phase);
            }
            StftResult c = StftAnalyzer.Analyze(chirp, Fsc, WindowKind.Hann, Nc, 256);
            SelfTest.CheckEqual(184, c.FrameCount, "chirp frame count = 184");
            int[] peaks = new int[c.FrameCount];
            for (int f = 0; f < c.FrameCount; f++)
            {
                int best = 1;
                for (int k = 2; k < c.Bins - 1; k++)
                {
                    if (c.Db[f][k] > c.Db[f][best]) best = k;
                }
                peaks[f] = best;
            }
            bool increasing = true;
            for (int f = 1; f < peaks.Length; f++)
            {
                if (peaks[f] <= peaks[f - 1]) { increasing = false; break; }
            }
            SelfTest.Check(increasing, "chirp peak bin strictly increases over time",
                "first=" + peaks[0] + " last=" + peaks[peaks.Length - 1]);
            SelfTest.Check(peaks[peaks.Length - 1] - peaks[0] > 300
                && Math.Abs(peaks[100] * c.BinWidthHz - 8250.0) <= c.BinWidthHz,
                "chirp peak tracks the sweep (frame 100 ~ 8.25 kHz)",
                "f100=" + (peaks[100] * c.BinWidthHz).ToString("F1", CultureInfo.InvariantCulture) + " Hz");
        }
    }


    // =====================================================================
    // Export (stage 5.5): CSV/JSON spectrum + spectrogram exports.
    // Round-trip proof: "R"-formatted values parse back to the EXACT
    // doubles; JSON is re-read with the app's own Json stack.
    // =====================================================================
    internal static class FftExportTests
    {
        public static void Run()
        {
            SelfTest.Section("FFT / export CSV + JSON");

            // JavaScriptSerializer returns int for integer-looking JSON numbers
            // ("1", "48000") and double for fractional ones -- Convert handles
            // every boxed numeric without unboxing exceptions.

            const int N = 1024;
            const double Fs = 48000;
            var sine = new double[N];
            for (int i = 0; i < N; i++) sine[i] = Math.Sin(2.0 * Math.PI * 100 * i / N);
            SpectrumResult r = SpectrumAnalyzer.Analyze(sine, Fs, WindowKind.Rect, 8);

            // --------------------------------------------------------------
            // Spectrum CSV.
            // --------------------------------------------------------------
            string csv = SpectrumExport.ToCsv(r);
            string[] lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            SelfTest.CheckEqual(N / 2 + 2, lines.Length, "CSV has a header + one row per bin");
            SelfTest.Check(lines[0] == "bin,frequency_hz,amplitude,db", "CSV header exact",
                lines[0]);
            string[] row100 = lines[101].Split(',');
            // "R" round-trips exactly, but the FFT itself carries ~1e-13
            // twiddle error — tolerances match the FftTests conventions.
            SelfTest.Check(row100[0] == "100"
                && double.Parse(row100[1], CultureInfo.InvariantCulture) == 100.0 * Fs / N
                && Math.Abs(double.Parse(row100[2], CultureInfo.InvariantCulture) - 1.0) < 1e-9
                && Math.Abs(double.Parse(row100[3], CultureInfo.InvariantCulture)) < 1e-8,
                "CSV row for the coherent bin round-trips exactly (f, A=1.0, dB=0)",
                lines[101]);
            SelfTest.Check(row100[1].Contains(".") && !row100[1].Contains(","),
                "CSV uses invariant dot decimals");

            // --------------------------------------------------------------
            // Spectrum JSON — re-read with the app's own Json stack.
            // --------------------------------------------------------------
            string json = SpectrumExport.ToJson(r, "demo", "coherent 1 kHz sine \"quoted\" \\ test", "stage 5.5 check");
            var root = (Dictionary<string, object>)Json.Read(json);
            SelfTest.Check((string)root["format"] == "enf-fft-spectrum"
                && Convert.ToInt32(root["version"]) == 1,
                "JSON format/version fields");
            var analysis = (Dictionary<string, object>)root["analysis"];
            SelfTest.Check(Convert.ToDouble(analysis["fftSize"]) == N
                && (string)analysis["window"] == "Rect"
                && Convert.ToDouble(analysis["sampleRateHz"]) == Fs,
                "JSON analysis metadata round-trips");
            var measurements = (Dictionary<string, object>)root["measurements"];
            SelfTest.Check(Convert.ToDouble(measurements["a1"]) == r.FundamentalAmplitude
                && Convert.ToDouble(measurements["thdPercent"]) == r.ThdPercent,
                "JSON measurements round-trip exactly");
            var source = (Dictionary<string, object>)root["source"];
            SelfTest.Check((string)source["name"] == "coherent 1 kHz sine \"quoted\" \\ test",
                "JSON source name survives escaping (quotes + backslash)");
            var freqs = (object[])root["frequencyHz"];
            var amps = (object[])root["amplitude"];
            var dbs = (object[])root["db"];
            SelfTest.Check(freqs.Length == N / 2 + 1 && amps.Length == N / 2 + 1 && dbs.Length == N / 2 + 1
                && Convert.ToInt32(root["bins"]) == N / 2 + 1,
                "JSON data arrays have N/2+1 entries");
            SelfTest.Check(Convert.ToDouble(freqs[100]) == 100.0 * Fs / N
                && Math.Abs(Convert.ToDouble(amps[100]) - 1.0) < 1e-9,
                "JSON bin 100 round-trips exactly");
            var harmonics = (object[])root["harmonics"];
            SelfTest.Check(harmonics.Length == 7
                && Convert.ToInt32(((Dictionary<string, object>)harmonics[0])["h"]) == 2,
                "JSON harmonics list covers H2..H8");

            // --------------------------------------------------------------
            // Export works on an EDITED spectrum (the current-state object).
            // --------------------------------------------------------------
            var editor = new SpectrumEditor(r.Re, r.Im, N, Fs);
            editor.ApplyMask(SpectrumMask.Notch(N, Fs, 100.0 * Fs / N, 10, 0, MaskShape.Rectangular));
            SpectrumResult edited = SpectrumAnalyzer.MeasureFromSpectrum(
                editor.CopySpectrumRe(), editor.CopySpectrumIm(), null, Fs, WindowKind.Rect, 8);
            string editedJson = SpectrumExport.ToJson(edited, "editor", "notched", "");
            var editedRoot = (Dictionary<string, object>)Json.Read(editedJson);
            var editedMeas = (Dictionary<string, object>)editedRoot["measurements"];
            SelfTest.Check(Convert.ToDouble(editedMeas["a1"]) == edited.FundamentalAmplitude
                && edited.FundamentalAmplitude < 0.1,
                "edited-spectrum export carries the edited values (notch removed the tone)",
                (Convert.ToDouble(editedMeas["a1"])).ToString("E2", CultureInfo.InvariantCulture));

            // --------------------------------------------------------------
            // Spectrogram CSV (matrix) + JSON (metadata).
            // --------------------------------------------------------------
            const int Ns = 256;
            var two = new double[1000];
            for (int i = 0; i < two.Length; i++)
            {
                two[i] = 0.7 * Math.Sin(2.0 * Math.PI * 32 * i / Ns)
                       + 0.3 * Math.Sin(2.0 * Math.PI * 96 * i / Ns);
            }
            StftResult st = StftAnalyzer.Analyze(two, Ns, WindowKind.Hann, Ns, 64);
            string stftCsv = SpectrumExport.StftToCsv(st);
            string[] stftLines = stftCsv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            SelfTest.CheckEqual(st.FrameCount + 1, stftLines.Length, "STFT CSV rows = frames + header");
            string[] header = stftLines[0].Split(',');
            SelfTest.CheckEqual(st.Bins + 1, header.Length, "STFT CSV columns = bins + time");
            SelfTest.Check(header[0] == "time_s"
                && double.Parse(header[33], CultureInfo.InvariantCulture) == 32.0,
                "STFT CSV header maps columns to bin frequencies");
            string[] frame0 = stftLines[1].Split(',');
            SelfTest.Check(double.Parse(frame0[0], CultureInfo.InvariantCulture) == 0.0
                && double.Parse(frame0[33], CultureInfo.InvariantCulture) == st.Db[0][32],
                "STFT CSV frame 0: time 0 and the tone cell round-trips exactly");

            string stftJson = SpectrumExport.StftToJson(st, "demo", "two-tone", null);
            var stftRoot = (Dictionary<string, object>)Json.Read(stftJson);
            var shape = (Dictionary<string, object>)stftRoot["shape"];
            var stftAnalysis = (Dictionary<string, object>)stftRoot["analysis"];
            SelfTest.Check((string)stftRoot["format"] == "enf-fft-stft"
                && Convert.ToInt32(shape["frames"]) == st.FrameCount
                && Convert.ToInt32(shape["bins"]) == st.Bins
                && Convert.ToInt32(stftAnalysis["hop"]) == 64,
                "STFT JSON metadata round-trips (frames/bins/hop)");
            SelfTest.Check(Convert.ToDouble(((Dictionary<string, object>)stftRoot["measurements"])["maxDb"]) == st.MaxDb,
                "STFT JSON strongest cell round-trips");
        }
    }

    // ====================================================================
    // Arbitrary-waveform editor (stage 3.7): safe expression evaluator,
    // point/segment composition, WAV + CSV import. Every numeric
    // expectation was verified by the independent Python mirror BEFORE
    // these tests were written (operator precedence, banker's rounding,
    // interpolation values, normalization scales).
    // ====================================================================
    internal static class ArbWaveTests
    {
        public static void Run()
        {
            SelfTest.Section("Arb waveform editor (expression · points · import)");

            // --------------------------------------------------------------
            // Expression evaluator — semantics.
            // --------------------------------------------------------------
            SelfTest.Check(
                ExpressionEvaluator.Evaluate("2+3*4^2", 0, 0, 1) == 50.0
                && ExpressionEvaluator.Evaluate("10-4-3", 0, 0, 1) == 3.0
                && ExpressionEvaluator.Evaluate("-3^2", 0, 0, 1) == -9.0
                && ExpressionEvaluator.Evaluate("2^3^2", 0, 0, 1) == 512.0
                && ExpressionEvaluator.Evaluate("2^-3", 0, 0, 1) == 0.125,
                "precedence: ^ over unary-minus, right-assoc, left-assoc + -",
                ExpressionEvaluator.Evaluate("2+3*4^2", 0, 0, 1).ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(
                ExpressionEvaluator.Evaluate("-(2+3)", 0, 0, 1) == -5.0
                && ExpressionEvaluator.Evaluate("  sin( pi /2 ) ", 0, 0, 1) == 1.0
                && ExpressionEvaluator.Evaluate("((3))", 0, 0, 1) == 3.0,
                "parentheses + whitespace tolerance");
            SelfTest.Check(
                ExpressionEvaluator.Evaluate("1e3 + 2.5E-1", 0, 0, 1) == 1000.25,
                "scientific number literals");
            SelfTest.Check(
                ExpressionEvaluator.Evaluate("ln(e)", 0, 0, 1) == 1.0
                && ExpressionEvaluator.Evaluate("log10(1000)", 0, 0, 1) == 3.0
                && Math.Abs(ExpressionEvaluator.Evaluate("atan2(1,1)", 0, 0, 1) - Math.PI / 4) < 1e-15
                && Math.Abs(ExpressionEvaluator.Evaluate("asin(1)", 0, 0, 1) - Math.PI / 2) < 1e-15,
                "constants pi/e + ln/log10/atan2/asin");
            SelfTest.Check(
                ExpressionEvaluator.Evaluate("abs(-2.5)", 0, 0, 1) == 2.5
                && ExpressionEvaluator.Evaluate("sign(-3)", 0, 0, 1) == -1
                && ExpressionEvaluator.Evaluate("sqrt(16)", 0, 0, 1) == 4
                && ExpressionEvaluator.Evaluate("exp(0)", 0, 0, 1) == 1
                && ExpressionEvaluator.Evaluate("floor(2.7)", 0, 0, 1) == 2
                && ExpressionEvaluator.Evaluate("ceil(2.1)", 0, 0, 1) == 3
                && ExpressionEvaluator.Evaluate("square(3)", 0, 0, 1) == 9
                && ExpressionEvaluator.Evaluate("clamp(2,0,1)", 0, 0, 1) == 1
                && ExpressionEvaluator.Evaluate("min(3,-2)", 0, 0, 1) == -2
                && ExpressionEvaluator.Evaluate("max(3,-2)", 0, 0, 1) == 3
                && ExpressionEvaluator.Evaluate("pow(2,10)", 0, 0, 1) == 1024,
                "function zoo matches the mirror");
            SelfTest.Check(
                ExpressionEvaluator.Evaluate("round(2.5)", 0, 0, 1) == 2.0
                && ExpressionEvaluator.Evaluate("round(3.5)", 0, 0, 1) == 4.0,
                "round is banker's rounding (2.5 -> 2, 3.5 -> 4)");
            SelfTest.Check(
                ExpressionEvaluator.Evaluate("sinc(0)", 0, 0, 1) == 1.0
                && Math.Abs(ExpressionEvaluator.Evaluate("sinc(pi)", 0, 0, 1)) < 1e-12,
                "sinc = sin(x)/x with sinc(0) = 1 (unnormalized)");
            SelfTest.Check(
                double.IsPositiveInfinity(ExpressionEvaluator.Evaluate("1/0", 0, 0, 1))
                && double.IsNegativeInfinity(ExpressionEvaluator.Evaluate("-1/0", 0, 0, 1))
                && double.IsNaN(ExpressionEvaluator.Evaluate("0/0", 0, 0, 1))
                && ExpressionEvaluator.Evaluate("7%3", 0, 0, 1) == 1.0
                && ExpressionEvaluator.Evaluate("-7%3", 0, 0, 1) == -1.0,
                "IEEE division (1/0 = +Inf) + C# remainder (-7%3 = -1)");

            // --------------------------------------------------------------
            // Expression evaluator — sampling + variables.
            // --------------------------------------------------------------
            double[] grid = ExpressionEvaluator.Sample("n/fs", 100, 5);
            SelfTest.Check(
                grid.Length == 5
                && grid[0] == 0.0 && grid[1] == 1.0 / 100.0 && grid[4] == 4.0 / 100.0,
                "variables n/fs: Sample builds the t grid");
            double[] pulse = ExpressionEvaluator.Sample("sin(2*pi*1000*t)*exp(-3*t)", 8000, 8);
            double[] mirror = new[]
            {
                0.0,
                0.706841665855834,
                0.999250281179701,
                0.706311733355970,
                0.0,                    // sin(pi)*exp(..) ~ 1.2e-16, checked below
                -0.705782198156475,
                -0.997752529352630,
                -0.705253059959485
            };
            double worst = 0;
            for (int i = 0; i < 8; i++)
            {
                if (i == 4) continue;
                double d = Math.Abs(pulse[i] - mirror[i]);
                if (d > worst) worst = d;
            }
            SelfTest.Check(worst < 1e-12 && Math.Abs(pulse[4]) < 1e-15,
                "sampled formula matches the Python mirror (8 samples, fs 8000)",
                worst.ToString("E2", CultureInfo.InvariantCulture));

            // --------------------------------------------------------------
            // Expression evaluator — errors (safe: no exceptions escape).
            // --------------------------------------------------------------
            double dummy;
            string err;
            SelfTest.Check(
                !ExpressionEvaluator.TryEvaluate("q*2", 0, 0, 1, out dummy, out err) && err != null
                && !ExpressionEvaluator.TryEvaluate("foo(1)", 0, 0, 1, out dummy, out err) && err != null
                && !ExpressionEvaluator.TryEvaluate("(1+2", 0, 0, 1, out dummy, out err) && err != null
                && !ExpressionEvaluator.TryEvaluate("1+2)", 0, 0, 1, out dummy, out err) && err != null
                && !ExpressionEvaluator.TryEvaluate("sin(1,2)", 0, 0, 1, out dummy, out err) && err != null
                && !ExpressionEvaluator.TryEvaluate("clamp(1,2)", 0, 0, 1, out dummy, out err) && err != null
                && !ExpressionEvaluator.TryEvaluate("", 0, 0, 1, out dummy, out err) && err != null,
                "errors are reported, never thrown: names, parens, arity, empty");
            bool badPosition = !ExpressionEvaluator.TryEvaluate("1 + @", 0, 0, 1, out dummy, out err);
            SelfTest.Check(badPosition && err != null && err.Contains("position 5"),
                "error messages carry the 1-based character position",
                err);

            // --------------------------------------------------------------
            // Point/segment composition.
            // --------------------------------------------------------------
            List<WavePoint> pts = PointWave.Parse("0, 0\r\n10, 1\r\n# comment\r\n\r\n20, 0.5");
            SelfTest.Check(pts.Count == 3 && pts[0].Index == 0 && pts[0].Value == 0
                && pts[1].Index == 10 && pts[1].Value == 1
                && pts[2].Index == 20 && pts[2].Value == 0.5
                && PointWave.Format(pts) == "0, 0\r\n10, 1\r\n20, 0.5\r\n",
                "point parse (comments/blanks) + format round-trip");
            SelfTest.CheckThrows<ArgumentException>(delegate { PointWave.Parse("0"); },
                "point parse rejects a single column");
            SelfTest.CheckThrows<ArgumentException>(delegate { PointWave.Parse("x, 1"); },
                "point parse rejects a non-integer index");
            SelfTest.CheckThrows<ArgumentException>(delegate { PointWave.Parse("0, abc"); },
                "point parse rejects a bad value");

            List<WavePoint> two = new List<WavePoint> { new WavePoint(0, 0), new WavePoint(10, 1) };
            double[] lin = PointWave.Build(two, PointInterpolation.Linear, 16);
            List<WavePoint> three = new List<WavePoint>
            {
                new WavePoint(0, 0), new WavePoint(4, 2), new WavePoint(8, 0)
            };
            double[] lin2 = PointWave.Build(three, PointInterpolation.Linear, 12);
            SelfTest.Check(lin.Length == 16 && lin[0] == 0.0 && lin[5] == 0.5 && lin[15] == 1.0
                && lin2[2] == 1.0 && lin2[6] == 1.0,
                "linear interpolation exact (mirror: 0.5 mid, multi-anchor 1.0)");
            double[] step = PointWave.Build(two, PointInterpolation.Step, 16);
            SelfTest.Check(step[9] == 0.0 && step[10] == 1.0 && step[15] == 1.0,
                "step holds the last anchor (i9 = 0, i10 = 1)");
            double[] sm = PointWave.Build(two, PointInterpolation.Smooth, 16);
            double[] sm2 = PointWave.Build(three, PointInterpolation.Smooth, 12);
            SelfTest.Check(
                Math.Abs(sm[2] - 0.095491502812526) < 1e-12
                && Math.Abs(sm[5] - 0.5) < 1e-15
                && Math.Abs(sm2[1] - 0.292893218813452) < 1e-12
                && Math.Abs(sm2[2] - 1.0) < 1e-15,
                "smooth (raised-cosine) interpolation matches the mirror",
                "midpoints are 0.5-3e-17 / 1-6e-17 (cos(pi/2) residue), not exact");
            List<WavePoint> shifted = new List<WavePoint>
            {
                new WavePoint(3, -0.25), new WavePoint(10, 0.75)
            };
            double[] fill = PointWave.Build(shifted, PointInterpolation.Linear, 12);
            double[] single = PointWave.Build(new List<WavePoint> { new WavePoint(0, 0.5) },
                PointInterpolation.Linear, 4);
            SelfTest.Check(fill[0] == -0.25 && fill[2] == -0.25 && fill[11] == 0.75
                && single[0] == 0.5 && single[3] == 0.5,
                "boundary fill: before-first/after-last hold, single point constant");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { PointWave.Build(new List<WavePoint>(), PointInterpolation.Linear, 16); },
                "build rejects an empty point list");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { PointWave.Build(new List<WavePoint> { new WavePoint(20, 0) },
                    PointInterpolation.Linear, 16); },
                "build rejects an index outside the table");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { PointWave.Build(new List<WavePoint> { new WavePoint(5, 0), new WavePoint(3, 0) },
                    PointInterpolation.Linear, 16); },
                "build rejects non-increasing points");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { PointWave.Build(two, PointInterpolation.Linear, 0); },
                "build rejects a zero length");

            // --------------------------------------------------------------
            // WAV import (synthesized in-test; every scale mirror-verified).
            // --------------------------------------------------------------
            WaveFile w16 = WaveImport.FromWav(BuildWav(1, 1, 48000, 16,
                ShortsToBytes(new short[] { -16384, 0, 16384 }), -1));
            SelfTest.Check(w16.SampleRateHz == 48000 && w16.Channels == 1 && w16.BitsPerSample == 16
                && !w16.IsFloat
                && w16.Samples.Length == 3
                && w16.Samples[0] == -0.5 && w16.Samples[1] == 0.0 && w16.Samples[2] == 0.5,
                "PCM16 mono: full-scale -16384/16384 -> -0.5/+0.5");
            WaveFile w8 = WaveImport.FromWav(BuildWav(1, 1, 8000, 8,
                new byte[] { 128, 0, 255 }, -1));
            SelfTest.Check(w8.Samples[0] == 0.0 && w8.Samples[1] == -1.0
                && Math.Abs(w8.Samples[2] - 127.0 / 128.0) < 1e-15,
                "PCM8 unsigned: 128 -> 0, 0 -> -1, 255 -> 0.9921875");
            WaveFile w24 = WaveImport.FromWav(BuildWav(1, 1, 48000, 24,
                new byte[] { 0x00, 0x00, 0x40 }, -1));
            SelfTest.Check(w24.Samples[0] == 0.5,
                "PCM24: 0x400000 -> +0.5 (sign extension correct)");
            WaveFile wf32 = WaveImport.FromWav(BuildWav(3, 1, 48000, 32,
                BitConverter.GetBytes(0.25f), -1));
            WaveFile wf64 = WaveImport.FromWav(BuildWav(3, 1, 48000, 64,
                BitConverter.GetBytes(0.25), -1));
            SelfTest.Check(wf32.IsFloat && wf32.Samples[0] == 0.25
                && wf64.IsFloat && wf64.BitsPerSample == 64 && wf64.Samples[0] == 0.25,
                "IEEE float32/float64 pass through unnormalized");
            WaveFile stereo = WaveImport.FromWav(BuildWav(1, 2, 48000, 16,
                ShortsToBytes(new short[] { -16384, 32767, 16384, 32767 }), -1));
            SelfTest.Check(stereo.Channels == 2 && stereo.Samples.Length == 2
                && stereo.Samples[0] == -0.5 && stereo.Samples[1] == 0.5,
                "stereo: the FIRST channel is taken, channel count reported");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveImport.FromWav(XorFirstByte(BuildWav(1, 1, 48000, 16, ShortsToBytes(new short[] { 0 }), -1))); },
                "bad RIFF magic rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    byte[] trunc = BuildWav(1, 1, 48000, 16, ShortsToBytes(new short[] { 1, 2, 3 }), -1);
                    Array.Resize(ref trunc, trunc.Length - 4);
                    WaveImport.FromWav(trunc);
                },
                "truncated data chunk rejected (declared size > actual bytes)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveImport.FromWav(BuildWav(6, 1, 8000, 8, new byte[] { 0 }, -1)); },
                "non-PCM/non-float audio format rejected (a-law = 6)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveImport.FromWav(BuildWav(1, 1, 48000, 16, ShortsToBytes(new short[] { 1 }), 3)); },
                "block-align mismatch rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveImport.FromWav(BuildWav(1, 1, 48000, 16, new byte[] { 1, 2, 3 }, -1)); },
                "data size not a multiple of the frame size rejected");

            // --------------------------------------------------------------
            // CSV import.
            // --------------------------------------------------------------
            double[] vals = WaveImport.FromCsv("0.5\n-0.25\n# comment\n\n1");
            double[] headed = WaveImport.FromCsv("value\n0.5\n0.25");
            SelfTest.Check(vals.Length == 3 && vals[0] == 0.5 && vals[1] == -0.25 && vals[2] == 1.0
                && headed.Length == 2 && headed[0] == 0.5 && headed[1] == 0.25,
                "value-per-line CSV: comments/blanks skipped, one header tolerated");
            double[] indexed = WaveImport.FromCsv("index,value\n0, 0\n1, 0.5\n2, 1");
            SelfTest.Check(indexed.Length == 3 && indexed[0] == 0.0 && indexed[1] == 0.5 && indexed[2] == 1.0,
                "index,value pairs parse with a header");
            SelfTest.Check(WaveImport.FromCsv("0,5").Length == 1 && WaveImport.FromCsv("0,5")[0] == 5.0,
                "comma is a COLUMN separator: '0,5' = index 0, value 5 (never 0.5)");
            SelfTest.CheckThrows<ArgumentException>(delegate { WaveImport.FromCsv("2, 1"); },
                "CSV index must start at 0");
            SelfTest.CheckThrows<ArgumentException>(delegate { WaveImport.FromCsv("0, 1\n0, 2"); },
                "CSV duplicate index rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate { WaveImport.FromCsv("0, 1\n2, 3"); },
                "CSV index gap rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate { WaveImport.FromCsv("0, 1, 2"); },
                "CSV rejects three columns");
            SelfTest.CheckThrows<ArgumentException>(delegate { WaveImport.FromCsv("0.5\n1, 2"); },
                "CSV rejects mixed column counts");
            double[] roundTrip = WaveImport.FromCsv(WaveImport.ToCsv(new[] { 0.5, -0.25, 1.0 / 3.0 }));
            SelfTest.Check(roundTrip.Length == 3 && roundTrip[0] == 0.5 && roundTrip[1] == -0.25
                && roundTrip[2] == 1.0 / 3.0,
                "ToCsv -> FromCsv round-trips exactly ('R' formatting)");
        }

        // ------------------------------------------------------------------
        // Helpers: build a minimal-but-valid WAV in memory.
        // ------------------------------------------------------------------
        private static byte[] BuildWav(int format, int channels, int rate, int bits,
            byte[] data, int alignOverride)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                int align = alignOverride >= 0 ? alignOverride : channels * (bits / 8);
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + data.Length);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)format);
                bw.Write((short)channels);
                bw.Write(rate);
                bw.Write(rate * align);
                bw.Write((short)align);
                bw.Write((short)bits);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(data.Length);
                bw.Write(data);
                return ms.ToArray();
            }
        }

        private static byte[] ShortsToBytes(short[] values)
        {
            var bytes = new byte[values.Length * 2];
            for (int i = 0; i < values.Length; i++)
            {
                byte[] pair = BitConverter.GetBytes(values[i]);
                bytes[i * 2] = pair[0];
                bytes[i * 2 + 1] = pair[1];
            }
            return bytes;
        }

        private static byte[] XorFirstByte(byte[] bytes)
        {
            var copy = (byte[])bytes.Clone();
            copy[0] ^= 0x20;
            return copy;
        }
    }

    // ====================================================================
    // Signal Lab v2 (stage 3.8): preset library + capture annotations.
    // Preset table values verified by the Python mirror; annotation
    // round-trips go through the app's own Json stack.
    // ====================================================================
    internal static class SignalLabV2Tests
    {
        public static void Run()
        {
            SelfTest.Section("Signal Lab v2 (presets + annotations)");

            // --------------------------------------------------------------
            // Preset library.
            // --------------------------------------------------------------
            SelfTest.CheckEqual(14, SignalPresets.All.Length, "preset library has 14 entries");
            var names = new HashSet<string>();
            bool unique = true;
            foreach (SignalPreset preset in SignalPresets.All)
            {
                if (!names.Add(preset.Name)) unique = false;
            }
            SelfTest.Check(unique, "preset names are unique");
            SelfTest.Check(SignalPresets.Find("Two-tone 1k + 3k") != null
                && SignalPresets.Find("no such preset") == null,
                "Find resolves exact names, null on unknown");

            bool allValid = true, allBuild = true, allDeterministic = true;
            string firstProblem = null;
            foreach (SignalPreset preset in SignalPresets.All)
            {
                if (preset.Recipe.Validate() != null)
                {
                    allValid = false;
                    firstProblem = preset.Name + ": " + preset.Recipe.Validate();
                    break;
                }
                ISampleSource source = SignalFactory.Create(preset.Recipe);
                double[] a = source.Generate(256);
                double[] b = SignalFactory.Create(preset.Recipe).Generate(256);
                if (a.Length != 256) { allBuild = false; firstProblem = preset.Name + ": short Generate"; break; }
                for (int i = 0; i < 256; i++)
                {
                    if (a[i] != b[i]) { allDeterministic = false; firstProblem = preset.Name; break; }
                }
                if (!allBuild || !allDeterministic) break;
            }
            SelfTest.Check(allValid, "every preset passes recipe validation", firstProblem);
            SelfTest.Check(allBuild, "every preset factory-builds and generates 256 samples", firstProblem);
            SelfTest.Check(allDeterministic, "every preset is deterministic across rebuilds", firstProblem);

            SignalPreset dtmf = SignalPresets.Find("DTMF digit 1");
            SelfTest.Check(dtmf.Recipe.Tones.Count == 2
                && dtmf.Recipe.Tones[0].FrequencyHz == 697
                && dtmf.Recipe.Tones[1].FrequencyHz == 1209,
                "DTMF preset carries the 697 + 1209 Hz pair");
            SignalPreset demo = SignalPresets.Find("FFT demo twin");
            SelfTest.Check(demo.Recipe.Tones.Count == 3
                && demo.Recipe.NoiseRms == 0.001 && demo.Recipe.Seed == 0x454E46,
                "FFT demo twin reproduces the analyzer demo (1k + 2% H2 + 5% H3 + noise seed)");
            SignalPreset damped = SignalPresets.Find("Damped 1 kHz (arb)");
            SelfTest.Check(damped.Recipe.Kind == SignalRecipeKind.Arbitrary
                && damped.Recipe.Table.Length == 48000
                && damped.Recipe.Table[0] == 0.0
                && Math.Abs(damped.Recipe.Table[16] - 0.865159811249055) < 1e-12
                && Math.Abs(damped.Recipe.Table[47999] - (-0.006498922625864)) < 1e-12,
                "damped preset table matches the expression mirror (n=0/16/47999)");

            // --------------------------------------------------------------
            // Capture annotations: model + validation.
            // --------------------------------------------------------------
            var ann = new CaptureAnnotations();
            ann.AddPoint(0.5, "click");
            ann.AddRegion(0.1, 0.2, "burst");
            SelfTest.Check(ann.Count == 2 && ann.Points.Count == 1 && ann.Regions.Count == 1,
                "annotation set counts points + regions");
            SelfTest.Check(ann.Validate(1.0) == null, "valid annotation set passes (duration 1 s)");
            SelfTest.Check(new CaptureAnnotations().Validate(0) != null,
                "validation rejects a non-positive duration");

            var outOfRange = new CaptureAnnotations();
            outOfRange.AddPoint(1.5, "late");
            SelfTest.Check(outOfRange.Validate(1.0) != null, "point outside the capture rejected");
            var reversed = new CaptureAnnotations();
            reversed.AddRegion(0.8, 0.2, "backwards");
            SelfTest.Check(reversed.Validate(1.0) != null, "region with start > end rejected");
            var blank = new CaptureAnnotations();
            blank.AddPoint(0.5, "   ");
            SelfTest.Check(blank.Validate(1.0) != null, "blank label rejected");

            // --------------------------------------------------------------
            // JSON round-trip through the app's own stack.
            // --------------------------------------------------------------
            string json = Json.Write(ann.ToDict());
            CaptureAnnotations back = CaptureAnnotations.FromDict(Json.Read(json));
            SelfTest.Check(back != null && back.Count == 2
                && back.Points[0].TimeSeconds == 0.5 && back.Points[0].Label == "click"
                && back.Regions[0].StartSeconds == 0.1 && back.Regions[0].EndSeconds == 0.2
                && back.Regions[0].Label == "burst",
                "annotations round-trip through Json (boxed-number safe)");
            SelfTest.Check(CaptureAnnotations.FromDict(null) == null
                && CaptureAnnotations.FromDict("not a dict") == null,
                "FromDict is null-safe on non-dict input");

            var corrupt = new Dictionary<string, object>
            {
                { "points", new List<object>
                    {
                        new Dictionary<string, object> { { "t", 0.25 }, { "label", "ok" } },
                        "not-a-dict",
                        new Dictionary<string, object> { { "t", -5 }, { "label", "bad time" } },
                        new Dictionary<string, object> { { "t", 0.5 }, { "label", "" } }
                    }
                },
                { "regions", new List<object>()
                    }
            };
            CaptureAnnotations repaired = CaptureAnnotations.FromDict(corrupt);
            SelfTest.Check(repaired != null && repaired.Count == 1
                && repaired.Points[0].Label == "ok",
                "corrupt annotation entries are skipped, valid ones survive");
            CaptureAnnotations direct = CaptureAnnotations.FromDict(ann.ToDict());
            SelfTest.Check(direct != null && direct.Count == 2
                && direct.Points[0].Label == "click"
                && direct.Regions[0].EndSeconds == 0.2,
                "ToDict -> FromDict round-trips directly (no Json in between; R37 asymmetry)");
            var badRegion = new Dictionary<string, object>
            {
                { "regions", new List<object>
                    {
                        new Dictionary<string, object> { { "start", 0.9 }, { "end", 0.1 }, { "label", "reversed" } }
                    }
                }
            };
            SelfTest.Check(CaptureAnnotations.FromDict(badRegion).Count == 0,
                "reversed region entry skipped on load");

            // --------------------------------------------------------------
            // .enfcap persistence: with, without, and round-trip.
            // --------------------------------------------------------------
            string path = Path.Combine(Path.GetTempPath(), "enf-ann-" + Guid.NewGuid().ToString("N") + ".enfcap");
            try
            {
                // 8 samples @ 1 kHz -> a 0.008 s capture; annotations INSIDE.
                var fileAnn = new CaptureAnnotations();
                fileAnn.AddPoint(0.005, "click");
                fileAnn.AddRegion(0.001, 0.003, "burst");
                var data = new CaptureData
                {
                    SampleRateHz = 1000,
                    Samples = new double[] { 0, 0.5, 1, 0.5, 0, -0.5, -1, -0.5 },
                    CreatedUtc = DateTime.UtcNow,
                    SourceType = "synthetic/test",
                    Annotations = fileAnn
                };
                CaptureFile.Save(path, data);
                CaptureData loaded = CaptureFile.Load(path);
                SelfTest.Check(loaded.Annotations != null && loaded.Annotations.Count == 2
                    && loaded.Annotations.Points[0].Label == "click"
                    && loaded.Annotations.Points[0].TimeSeconds == 0.005
                    && loaded.Annotations.Regions[0].StartSeconds == 0.001,
                    ".enfcap round-trips annotations in the header");

                // Marks pointing outside the real span are refused at save.
                var beyond = new CaptureAnnotations();
                beyond.AddPoint(5.0, "nowhere");
                data.Annotations = beyond;
                SelfTest.CheckThrows<ArgumentException>(
                    delegate { CaptureFile.Save(path, data); },
                    "save refuses annotations outside the capture span");

                // Pre-3.8 file (no annotations) loads with null — compat.
                data.Annotations = null;
                CaptureFile.Save(path, data);
                CaptureData plain = CaptureFile.Load(path);
                SelfTest.Check(plain.Annotations == null && plain.Samples.Length == 8,
                    "annotation-less .enfcap loads with null annotations (v1 compat)");

                // Empty annotation set is NOT written (header stays lean).
                data.Annotations = new CaptureAnnotations();
                CaptureFile.Save(path, data);
                CaptureData empty = CaptureFile.Load(path);
                SelfTest.Check(empty.Annotations == null,
                    "empty annotation set is not written to the header");
            }
            finally
            {
                try { File.Delete(path); } catch (IOException) { }
            }
        }
    }

    // ====================================================================
    // Workbench shell (stage 3.9): instrument registry, busy states with
    // change-only events, exclusive resource claims (owner-tracked).
    // ====================================================================
    internal static class WorkbenchTests
    {
        public static void Run()
        {
            SelfTest.Section("Workbench shell (rail · busy · arbitration)");

            // --------------------------------------------------------------
            // Instrument catalogue.
            // --------------------------------------------------------------
            // R122b/R128/R131/R136/R138/R142/R145/R149/R150/R164: the
            // catalogue grew 9 -> 10 (Power Profiler) -> 11 (AC Power
            // Analyzer) -> 12 (3-Phase & Efficiency) -> 13 (Motor Analyzer)
            // -> 14 (CAN Analyzer) -> 15 (Lab Player) -> 16 (Audio Analyzer)
            // -> 17 (Static I/O) -> 18 (Serial Dashboard, C2) — the rail,
            // the menu and the soak tests all iterate dynamically; this
            // count is the only pinned expectation (grep it whenever a
            // registry grows — catch #25).
            SelfTest.CheckEqual(18, WorkbenchInstruments.All.Length, "instrument catalogue has 18 entries");
            var ids = new HashSet<string>();
            bool unique = true, labeled = true, consoleFirst = WorkbenchInstruments.All[0].Id == WorkbenchInstruments.Console;
            foreach (WorkbenchInstruments.Instrument instrument in WorkbenchInstruments.All)
            {
                if (!ids.Add(instrument.Id)) unique = false;
                if (string.IsNullOrWhiteSpace(instrument.Label)) labeled = false;
            }
            SelfTest.Check(unique && labeled && consoleFirst,
                "instrument ids unique, labels non-blank, console first");
            SelfTest.Check(WorkbenchInstruments.IsKnown(WorkbenchInstruments.SignalLab)
                && !WorkbenchInstruments.IsKnown("nonexistent"),
                "IsKnown accepts registered ids only");
            SelfTest.Check(WorkbenchInstruments.LabelOf(WorkbenchInstruments.Oscilloscope) == "Oscilloscope CH1..CH4"
                && WorkbenchInstruments.LabelOf("nonexistent") == null,
                "LabelOf resolves labels, null on unknown");

            // --------------------------------------------------------------
            // Busy states: change-only events, reason updates, validation.
            // --------------------------------------------------------------
            var hub = new WorkbenchHub();
            var events = new List<BusyChangedEventArgs>();
            hub.BusyChanged += delegate(object sender, BusyChangedEventArgs args) { events.Add(args); };

            SelfTest.Check(!hub.IsBusy(WorkbenchInstruments.SignalLab)
                && hub.BusyReason(WorkbenchInstruments.SignalLab) == null,
                "instruments start idle with no reason");
            SelfTest.Check(!hub.SetBusy(WorkbenchInstruments.SignalLab, false, null) && events.Count == 0,
                "idle -> idle reports no change, fires no event");

            SelfTest.Check(hub.SetBusy(WorkbenchInstruments.SignalLab, true, "recording"),
                "busy report returns changed=true");
            SelfTest.Check(events.Count == 1 && events[0].InstrumentId == WorkbenchInstruments.SignalLab
                && events[0].Busy && events[0].Reason == "recording",
                "busy event carries instrument, state and reason");

            SelfTest.Check(!hub.SetBusy(WorkbenchInstruments.SignalLab, true, "recording") && events.Count == 1,
                "identical re-report changes nothing (no event)");
            SelfTest.Check(hub.SetBusy(WorkbenchInstruments.SignalLab, true, "recording 45 %") && events.Count == 2
                && events[1].Reason == "recording 45 %",
                "live reason update while busy fires with the new reason");

            SelfTest.Check(hub.SetBusy(WorkbenchInstruments.SignalLab, false, null) && events.Count == 3
                && !events[2].Busy && events[2].Reason == null
                && hub.BusyReason(WorkbenchInstruments.SignalLab) == null,
                "idle report clears the reason and fires once");

            SelfTest.CheckThrows<ArgumentException>(
                delegate { hub.SetBusy("nonexistent", true, "x"); },
                "unknown instrument id rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { hub.SetBusy(WorkbenchInstruments.SignalLab, true, "   "); },
                "busy without a reason rejected");

            // --------------------------------------------------------------
            // Resource claims: exclusive, owner-tracked, idempotent re-claim.
            // --------------------------------------------------------------
            string owner;
            SelfTest.Check(hub.ClaimOwner(WorkbenchResources.CaptureRecording) == null,
                "a resource starts unclaimed");
            SelfTest.Check(hub.TryClaim(WorkbenchResources.CaptureRecording, WorkbenchInstruments.SignalLab, out owner)
                && owner == null,
                "first claim succeeds");
            string ownerFromRefusal = null;
            bool refused = !hub.TryClaim(WorkbenchResources.CaptureRecording, WorkbenchInstruments.Oscilloscope, out owner);
            ownerFromRefusal = owner;
            SelfTest.Check(refused && ownerFromRefusal == WorkbenchInstruments.SignalLab,
                "second claim by another instrument refused with the owner",
                "currentOwner=" + ownerFromRefusal);
            SelfTest.Check(hub.TryClaim(WorkbenchResources.CaptureRecording, WorkbenchInstruments.SignalLab, out owner),
                "same owner re-claims (idempotent start)");
            SelfTest.Check(hub.ClaimOwner(WorkbenchResources.CaptureRecording) == WorkbenchInstruments.SignalLab,
                "ClaimOwner reports the holder");

            SelfTest.Check(!hub.Release(WorkbenchResources.CaptureRecording, WorkbenchInstruments.Oscilloscope),
                "wrong owner cannot release");
            SelfTest.Check(hub.Release(WorkbenchResources.CaptureRecording, WorkbenchInstruments.SignalLab),
                "owner releases");
            SelfTest.Check(hub.ClaimOwner(WorkbenchResources.CaptureRecording) == null
                && !hub.Release(WorkbenchResources.CaptureRecording, WorkbenchInstruments.SignalLab),
                "released resource is free; double release is a no-op");
            SelfTest.Check(hub.TryClaim(WorkbenchResources.CaptureRecording, WorkbenchInstruments.Oscilloscope, out owner),
                "after release another instrument may claim");

            SelfTest.CheckThrows<ArgumentException>(
                delegate { string o; hub.TryClaim(WorkbenchResources.CaptureRecording, "nonexistent", out o); },
                "unknown owner instrument rejected");

            // Scenario: the full record lifecycle as the Signal Lab drives it.
            events.Clear();
            hub.TryClaim(WorkbenchResources.CaptureRecording, WorkbenchInstruments.SignalLab, out owner);
            hub.SetBusy(WorkbenchInstruments.SignalLab, true, "recording");
            hub.SetBusy(WorkbenchInstruments.SignalLab, true, "recording");
            hub.SetBusy(WorkbenchInstruments.SignalLab, true, "recording 90 %");
            hub.Release(WorkbenchResources.CaptureRecording, WorkbenchInstruments.SignalLab);
            hub.SetBusy(WorkbenchInstruments.SignalLab, false, null);
            SelfTest.Check(events.Count == 3
                && events[0].Reason == "recording"
                && events[1].Reason == "recording 90 %"
                && !events[2].Busy,
                "record lifecycle emits exactly three events (start, live update, stop)");
        }
    }

    // ====================================================================
    // Advanced triggers (stage 4.3): pulse-width, window, runt — stateful
    // stream triggers. Every expectation verified by the Python mirror
    // BEFORE these tests were written (including the ambiguous-start runt
    // case, where the mirror corrected the author's expectation).
    // ====================================================================
    internal static class AdvancedTriggerTests
    {
        public static void Run()
        {
            SelfTest.Section("Advanced triggers (pulse-width · window · runt)");

            // --------------------------------------------------------------
            // Shared vectors (identical to the mirror's).
            // --------------------------------------------------------------
            var square = new List<double>();
            square.Add(0.0);
            for (int k = 0; k < 10; k++)
            {
                for (int i = 0; i < 100; i++) square.Add(1.0);
                for (int i = 0; i < 100; i++) square.Add(-1.0);
            }
            double[] sq = square.ToArray();   // rising edges at 201, 401, ... low time 0.1 s @ 1 kHz

            // --------------------------------------------------------------
            // Pulse-width trigger.
            // --------------------------------------------------------------
            var lt = new PulseWidthTrigger(0.0, TriggerEdge.Rising, PulseCondition.LessThan,
                0.15, 0, 0, 1000.0);
            var ltFires = new List<long>();
            for (long i = 0; i < sq.Length; i++)
            {
                long fire = lt.Feed(i, sq[(int)i]);
                if (fire >= 0) ltFires.Add(fire);
            }
            SelfTest.Check(ltFires.Count == 9
                && ltFires[0] == 201 && ltFires[1] == 401 && ltFires[8] == 1801,
                "pulse < 0.15 s fires on every rising edge (width = 0.1 s)",
                ltFires.Count + " fires, first " + ltFires[0]);

            var gt = new PulseWidthTrigger(0.0, TriggerEdge.Rising, PulseCondition.GreaterThan,
                0.15, 0, 0, 1000.0);
            int gtFires = 0;
            for (long i = 0; i < sq.Length; i++)
            {
                if (gt.Feed(i, sq[(int)i]) >= 0) gtFires++;
            }
            SelfTest.Check(gtFires == 0, "pulse > 0.15 s never fires on the clean square");

            var longLow = new List<double>();
            for (int i = 0; i < 100; i++) longLow.Add(1.0);
            for (int i = 0; i < 300; i++) longLow.Add(-1.0);   // 0.3 s low
            for (int i = 0; i < 100; i++) longLow.Add(1.0);
            for (int i = 0; i < 100; i++) longLow.Add(-1.0);
            for (int i = 0; i < 100; i++) longLow.Add(1.0);
            double[] sq2 = longLow.ToArray();                  // rising edges at 400 (w 0.3) and 600 (w 0.1)

            var gt2 = new PulseWidthTrigger(0.0, TriggerEdge.Rising, PulseCondition.GreaterThan,
                0.15, 0, 0, 1000.0);
            var inRange = new PulseWidthTrigger(0.0, TriggerEdge.Rising, PulseCondition.InRange,
                0, 0.05, 0.15, 1000.0);
            long gt2Fire = -1, inRangeFire = -1;
            for (long i = 0; i < sq2.Length; i++)
            {
                if (gt2Fire < 0) gt2Fire = gt2.Feed(i, sq2[(int)i]);
                if (inRangeFire < 0) inRangeFire = inRange.Feed(i, sq2[(int)i]);
            }
            SelfTest.Check(gt2Fire == 400, "pulse > threshold fires only after the long low (index 400)",
                "fire=" + gt2Fire);
            SelfTest.Check(inRangeFire == 600, "pulse in [0.05, 0.15] s skips the 0.3 s pulse, fires at 600",
                "fire=" + inRangeFire);

            var first = new PulseWidthTrigger(0.0, TriggerEdge.Rising, PulseCondition.LessThan,
                0.15, 0, 0, 1000.0);
            SelfTest.Check(first.Feed(0, -1.0) < 0 && first.Feed(1, 1.0) < 0,
                "an edge with no previous edge (unknown width) never fires");

            // --------------------------------------------------------------
            // Window trigger.
            // --------------------------------------------------------------
            double[] w = { 0.0, 0.2, 0.8, 1.0, 0.9, 0.3, -0.5, 0.0, 0.65, 0.7, 0.71, 0.1 };
            var enter = new WindowTrigger(0.1, 0.7, WindowEvent.Enter);
            var exit = new WindowTrigger(0.1, 0.7, WindowEvent.Exit);
            var enters = new List<long>();
            var exits = new List<long>();
            for (long i = 0; i < w.Length; i++)
            {
                if (enter.Feed(i, w[(int)i]) >= 0) enters.Add(i);
                if (exit.Feed(i, w[(int)i]) >= 0) exits.Add(i);
            }
            SelfTest.Check(enters.Count == 4
                && enters[0] == 1 && enters[1] == 5 && enters[2] == 8 && enters[3] == 11,
                "window Enter fires at 1, 5, 8, 11 (mirror)",
                string.Join(",", enters));
            SelfTest.Check(exits.Count == 3 && exits[0] == 2 && exits[1] == 6 && exits[2] == 10,
                "window Exit fires at 2, 6, 10 (mirror)",
                string.Join(",", exits));
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new WindowTrigger(0.7, 0.1, WindowEvent.Enter); },
                "window rejects lower > upper");

            // --------------------------------------------------------------
            // Runt trigger (positive + negative).
            // --------------------------------------------------------------
            double[] r1 = { 0.0, 0.0, 0.3, 0.5, 0.4, 0.0, 0.0, 1.2, 0.4, 0.0, 0.0 };
            var runt = new RuntTrigger(0.1, 0.7, RuntDirection.Positive);
            var runtFires = new List<long>();
            for (long i = 0; i < r1.Length; i++)
            {
                if (runt.Feed(i, r1[(int)i]) >= 0) runtFires.Add(i);
            }
            SelfTest.Check(runtFires.Count == 1 && runtFires[0] == 5,
                "positive runt fires at the fall back below lower (index 5); the full pulse at 7..9 does not",
                string.Join(",", runtFires));

            double[] r2 = { 0.0, 0.3, 1.2, 0.4, 0.0 };
            var runt2 = new RuntTrigger(0.1, 0.7, RuntDirection.Positive);
            int r2Fires = 0;
            for (long i = 0; i < r2.Length; i++)
            {
                if (runt2.Feed(i, r2[(int)i]) >= 0) r2Fires++;
            }
            SelfTest.Check(r2Fires == 0, "a pulse that crossed upper is never a runt");

            double[] rFast = { 0.0, 1.2, 0.0 };
            var runtFast = new RuntTrigger(0.1, 0.7, RuntDirection.Positive);
            int fastFires = 0;
            for (long i = 0; i < rFast.Length; i++)
            {
                if (runtFast.Feed(i, rFast[(int)i]) >= 0) fastFires++;
            }
            SelfTest.Check(fastFires == 0, "a fast full edge (below -> above in one sample) is not a runt");

            double[] rAmbig = { 0.4, 0.0, 0.4, 0.0 };
            var runtAmbig = new RuntTrigger(0.1, 0.7, RuntDirection.Positive);
            var ambigFires = new List<long>();
            for (long i = 0; i < rAmbig.Length; i++)
            {
                if (runtAmbig.Feed(i, rAmbig[(int)i]) >= 0) ambigFires.Add(i);
            }
            SelfTest.Check(ambigFires.Count == 1 && ambigFires[0] == 3,
                "unobserved first dip never fires; the SECOND dip (seen from below) does (index 3)",
                string.Join(",", ambigFires));

            double[] r3 = { 1.0, 1.0, 0.5, 0.3, 0.4, 1.0, 1.0, -0.2, 0.4, 1.0, 1.0 };
            var runtNeg = new RuntTrigger(0.1, 0.7, RuntDirection.Negative);
            var negFires = new List<long>();
            for (long i = 0; i < r3.Length; i++)
            {
                if (runtNeg.Feed(i, r3[(int)i]) >= 0) negFires.Add(i);
            }
            SelfTest.Check(negFires.Count == 1 && negFires[0] == 5,
                "negative runt: the shallow dip (below upper, never below lower) fires at the rise back (index 5); the full dip (below lower) does not",
                string.Join(",", negFires));

            // Two shallow dips around one full dip: fires at BOTH rise-backs.
            double[] r5 = { 1.0, 0.4, 1.0, -0.2, 1.0, 0.4, 1.0 };
            var runtMix = new RuntTrigger(0.1, 0.7, RuntDirection.Negative);
            var mixFires = new List<long>();
            for (long i = 0; i < r5.Length; i++)
            {
                if (runtMix.Feed(i, r5[(int)i]) >= 0) mixFires.Add(i);
            }
            SelfTest.Check(mixFires.Count == 2 && mixFires[0] == 2 && mixFires[1] == 6,
                "negative runt re-arms: two shallow dips -> two fires (2 and 6), the full dip between them never fires",
                string.Join(",", mixFires));

            // --------------------------------------------------------------
            // Edge trigger as a stream trigger: positions match EdgeTrigger.
            // --------------------------------------------------------------
            var streamEdge = new EdgeStreamTrigger(0.0, TriggerEdge.Rising);
            long streamFirst = -1;
            for (long i = 0; i < sq.Length; i++)
            {
                if (streamEdge.Feed(i, sq[(int)i]) >= 0) { streamFirst = i; break; }
            }
            SelfTest.Check(streamFirst == EdgeTrigger.Find(sq, 1, 0.0, TriggerEdge.Rising),
                "EdgeStreamTrigger fires where EdgeTrigger.Find does");

            // --------------------------------------------------------------
            // Advanced acquisition: window cut + chunk invariance.
            // --------------------------------------------------------------
            // Trigger channel: padding, then the runt at absolute 25..31.
            var table = new List<double>();
            for (int i = 0; i < 25; i++) table.Add(0.0);
            table.AddRange(new[] { 0.0, 0.3, 0.5, 0.4, 0.0, 0.0, 1.2, 0.4, 0.0 });  // runt falls at 30
            for (int i = 0; i < 40; i++) table.Add(0.0);
            double[] trigTable = table.ToArray();
            var refTable = new double[trigTable.Length];
            for (int i = 0; i < refTable.Length; i++) refTable[i] = trigTable[i] + 100.0;

            TriggeredCaptureResult fast = TriggeredAcquisition.CaptureMultiAdvanced(
                new ISampleSource[] { new ArbitrarySignal(trigTable, 1000.0, false), new ArbitrarySignal(refTable, 1000.0, false) },
                0, new RuntTrigger(0.1, 0.7, RuntDirection.Positive), 10, 20, 8192, null);
            TriggeredCaptureResult slow = TriggeredAcquisition.CaptureMultiAdvanced(
                new ISampleSource[] { new ArbitrarySignal(trigTable, 1000.0, false), new ArbitrarySignal(refTable, 1000.0, false) },
                0, new RuntTrigger(0.1, 0.7, RuntDirection.Positive), 10, 20, 1, null);

            SelfTest.Check(fast.Triggered && fast.TriggerIndexInWindow == 10
                && fast.Windows[0].Length == 30
                && fast.Windows[0][10] == 0.0 && fast.Windows[0][9] == 0.4,
                "advanced acquisition centres the window on the runt fall (pre 10 / post 20)");
            bool identical = fast.Windows[0].Length == slow.Windows[0].Length
                && fast.Windows[1].Length == slow.Windows[1].Length;
            for (int i = 0; identical && i < fast.Windows[0].Length; i++)
            {
                if (fast.Windows[0][i] != slow.Windows[0][i]) identical = false;
            }
            SelfTest.Check(identical,
                "advanced acquisition is chunk-invariant (chunk 1 vs 8192 bit-identical)");
            SelfTest.Check(fast.Windows[1][10] == fast.Windows[0][10] + 100.0,
                "second channel stays in lockstep with the trigger channel");

            TriggeredCaptureResult none = TriggeredAcquisition.CaptureMultiAdvanced(
                new ISampleSource[] { new ArbitrarySignal(trigTable, 1000.0, false) },
                0, new WindowTrigger(50.0, 60.0, WindowEvent.Enter), 10, 20, 4096, null);
            SelfTest.Check(!none.Triggered && none.TriggerIndexInWindow == -1
                && none.Windows[0].Length == 30,
                "no-trigger returns the honest tail (last pre+post samples), Triggered = false");
        }
    }

    // ====================================================================
    // Digital triggers (stage 4.3b): lane edges + bus-pattern matches over
    // the 10-bit word stream. Expectations verified by the Python mirror
    // BEFORE these tests were written (every vector ran to completion).
    // ====================================================================
    internal static class DigitalTriggerTests
    {
        public static void Run()
        {
            SelfTest.Section("Digital triggers (lane edge · bus pattern)");

            var counter = new DigitalBusGenerator(1000, DigitalBusPattern.Counter);
            uint[] words = counter.Generate(600);

            // --------------------------------------------------------------
            // Lane edges.
            // --------------------------------------------------------------
            var rising1 = new DigitalEdgeTrigger(1, TriggerEdge.Rising);
            var fires = new List<long>();
            for (long i = 0; i < words.Length; i++)
            {
                if (rising1.Feed(i, words[(int)i]) >= 0) fires.Add(i);
            }
            SelfTest.Check(fires.Count >= 4
                && fires[0] == 2 && fires[1] == 6 && fires[2] == 10 && fires[3] == 14,
                "counter: lane D1 rising fires at 2, 6, 10, 14 (mirror)",
                string.Join(",", fires.GetRange(0, 4)));

            var falling1 = new DigitalEdgeTrigger(1, TriggerEdge.Falling);
            var fFires = new List<long>();
            for (long i = 0; i < words.Length; i++)
            {
                if (falling1.Feed(i, words[(int)i]) >= 0) fFires.Add(i);
            }
            SelfTest.Check(fFires[0] == 4 && fFires[1] == 8 && fFires[2] == 12,
                "counter: lane D1 falling fires at 4, 8, 12 (mirror)");

            var rising2 = new DigitalEdgeTrigger(2, TriggerEdge.Rising);
            var r2Fires = new List<long>();
            for (long i = 0; i < words.Length; i++)
            {
                if (rising2.Feed(i, words[(int)i]) >= 0) r2Fires.Add(i);
            }
            SelfTest.Check(r2Fires[0] == 4 && r2Fires[1] == 12 && r2Fires[2] == 20,
                "counter: lane D2 rising fires at 4, 12, 20 (mirror)");

            var rising9 = new DigitalEdgeTrigger(9, TriggerEdge.Rising);
            long lane9 = -1;
            for (long i = 0; i < words.Length && lane9 < 0; i++)
            {
                if (rising9.Feed(i, words[(int)i]) >= 0) lane9 = i;
            }
            SelfTest.Check(lane9 == 512, "counter: lane D9 first rises at word 512 (bit 9)",
                "fire=" + lane9);

            var walking = new DigitalBusGenerator(1000, DigitalBusPattern.WalkingOne);
            uint[] walk = walking.Generate(30);
            var rising3 = new DigitalEdgeTrigger(3, TriggerEdge.Rising);
            var wFires = new List<long>();
            for (long i = 0; i < walk.Length; i++)
            {
                if (rising3.Feed(i, walk[(int)i]) >= 0) wFires.Add(i);
            }
            SelfTest.Check(wFires.Count == 2 && wFires[0] == 3 && wFires[1] == 19,
                "walking-one: lane D3 rising fires at 3, 19 (mirror, period 16)");

            // --------------------------------------------------------------
            // Bus pattern (masked compare, becomes-true).
            // --------------------------------------------------------------
            var eq = new BusPatternTrigger(0b10, 0b11, BusPatternMode.Equal);
            var eqFires = new List<long>();
            for (long i = 0; i < 40; i++)
            {
                if (eq.Feed(i, words[(int)i]) >= 0) eqFires.Add(i);
            }
            SelfTest.Check(eqFires.Count == 10
                && eqFires[0] == 2 && eqFires[1] == 6 && eqFires[5] == 22 && eqFires[9] == 38,
                "pattern == 0b10/0b11 fires at every word == 2 (mod 4): 2, 6, .. 38 = 10 fires over 40 words (mirror count)",
                "count=" + eqFires.Count + " fires=" + string.Join(",", eqFires));

            var neq = new BusPatternTrigger(0, 0b11, BusPatternMode.NotEqual);
            var neqFires = new List<long>();
            for (long i = 0; i < 40; i++)
            {
                if (neq.Feed(i, words[(int)i]) >= 0) neqFires.Add(i);
            }
            SelfTest.Check(neqFires.Count >= 4
                && neqFires[0] == 1 && neqFires[1] == 5 && neqFires[2] == 9 && neqFires[3] == 13,
                "pattern != 0b00/0b11 fires at 1, 5, 9, 13 (mirror)",
                string.Join(",", neqFires.GetRange(0, 4)));

            var firstMatch = new BusPatternTrigger(0b10, 0b11, BusPatternMode.Equal);
            var fmFires = new List<long>();
            for (long i = 0; i + 2 < 40; i++)
            {
                if (firstMatch.Feed(i, words[(int)i + 2]) >= 0) fmFires.Add(i);
            }
            SelfTest.Check(fmFires.Count == 9 && fmFires[0] == 4 && fmFires[1] == 8 && fmFires[8] == 36,
                "a match already true on the FIRST sample never fires; the next entries do (4, 8, .. 36 = 9 fires over 38 words)",
                "count=" + fmFires.Count + " fires=" + string.Join(",", fmFires));

            // Consecutive matching words fire ONCE (becomes-true), explicit
            // hand-fed vector: matches at 1, 3, 4 (consecutive!), 6 -> fires 1, 3, 6.
            uint[] consec = { 0, 2, 3, 2, 2, 1, 2 };
            var consecTrig = new BusPatternTrigger(0b10, 0b11, BusPatternMode.Equal);
            var consecFires = new List<long>();
            for (long i = 0; i < consec.Length; i++)
            {
                if (consecTrig.Feed(i, consec[(int)i]) >= 0) consecFires.Add(i);
            }
            SelfTest.Check(consecFires.Count == 3
                && consecFires[0] == 1 && consecFires[1] == 3 && consecFires[2] == 6,
                "consecutive matching words fire once: {0,2,3,2,2,1,2} == 0b10/0b11 fires at 1, 3, 6 (index 4 does not re-fire)",
                string.Join(",", consecFires));

            var walkMatch = new BusPatternTrigger(4, 0x3FF, BusPatternMode.Equal);
            var wmFires = new List<long>();
            for (long i = 0; i < walk.Length; i++)
            {
                if (walkMatch.Feed(i, walk[(int)i]) >= 0) wmFires.Add(i);
            }
            SelfTest.Check(wmFires.Count == 2 && wmFires[0] == 2 && wmFires[1] == 18,
                "walking-one: full-bus == 0x004 fires at 2, 18 (mirror, period 16)");

            SelfTest.CheckThrows<ArgumentException>(
                delegate { new DigitalEdgeTrigger(-1, TriggerEdge.Rising); },
                "lane -1 rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new DigitalEdgeTrigger(16, TriggerEdge.Rising); },
                "lane 16 rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new BusPatternTrigger(0x10000, 0xFFFF, BusPatternMode.Equal); },
                "pattern value above the 16-bit bus rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new BusPatternTrigger(0, 0x10000, BusPatternMode.Equal); },
                "pattern mask above the 16-bit bus rejected");

            // --------------------------------------------------------------
            // Triggered word acquisition.
            // --------------------------------------------------------------
            TriggeredWordResult fast = TriggeredWordAcquisition.Capture(
                new DigitalBusGenerator(1000, DigitalBusPattern.Counter),
                new DigitalEdgeTrigger(2, TriggerEdge.Rising), 4, 8, 8192, null);
            TriggeredWordResult slow = TriggeredWordAcquisition.Capture(
                new DigitalBusGenerator(1000, DigitalBusPattern.Counter),
                new DigitalEdgeTrigger(2, TriggerEdge.Rising), 4, 8, 1, null);

            SelfTest.Check(fast.Triggered && fast.TriggerIndexInWindow == 4
                && fast.Window.Length == 12
                && fast.Window[3] == 3 && fast.Window[4] == 4 && fast.Window[11] == 11,
                "word acquisition centres the window on the D2 rising edge (word 4, pre 4 / post 8)");
            bool identical = fast.Window.Length == slow.Window.Length;
            for (int i = 0; identical && i < fast.Window.Length; i++)
            {
                if (fast.Window[i] != slow.Window[i]) identical = false;
            }
            SelfTest.Check(identical, "word acquisition is chunk-invariant (chunk 1 vs 8192)");

            TriggeredWordResult pattern = TriggeredWordAcquisition.Capture(
                new DigitalBusGenerator(1000, DigitalBusPattern.WalkingOne),
                new BusPatternTrigger(4, 0x3FF, BusPatternMode.Equal), 3, 8, 4096, null);
            SelfTest.Check(pattern.Triggered && pattern.TriggerIndexInWindow == 2
                && pattern.Window.Length == 11 && pattern.Window[2] == 4,
                "pattern acquisition: honest short pre (only 2 words exist before the fire)",
                "trigIdx=" + pattern.TriggerIndexInWindow + " len=" + pattern.Window.Length);

            // No-trigger on an INFINITE source: the quiet bus (all lines
            // disabled -> every word 0) never fires and never exhausts, so a
            // capture WITHOUT cancellation would spin forever (the R44
            // hands-on self-test hang). The analog no-trigger twin used a
            // FINITE source; the correct digital twin is CANCELLATION —
            // stop after 8 chunks and demand the honest tail: the LAST
            // pre+post words really generated (real zeros), Triggered=false.
            var quiet = new DigitalBusGenerator(1000, DigitalBusPattern.PerLinePwm);
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++) quiet.SetLine(lane, false, 1000, 0.5);
            int cancelCalls = 0;
            TriggeredWordResult none = TriggeredWordAcquisition.Capture(
                quiet, new DigitalEdgeTrigger(0, TriggerEdge.Rising), 4, 8, 4096,
                delegate { return ++cancelCalls > 8; });
            bool tailAllZero = none.Window.Length == 12;
            for (int i = 0; tailAllZero && i < none.Window.Length; i++)
            {
                if (none.Window[i] != 0u) tailAllZero = false;
            }
            SelfTest.Check(!none.Triggered && none.TriggerIndexInWindow == -1
                && tailAllZero && cancelCalls == 9,
                "no-trigger on an infinite quiet bus: cancellation honoured -> honest tail (12 real zero words), Triggered = false",
                "len=" + none.Window.Length + " triggered=" + none.Triggered
                + " cancelCalls=" + cancelCalls);
        }
    }

    // ====================================================================
    // Cursor math (stage 4.4): A/B time cursors, C/D voltage cursors,
    // DSO-style tracking readout on uniform grids. Expectations verified
    // by the Python mirror BEFORE these tests were written (every vector
    // ran to completion, output quoted in full).
    // ====================================================================
    internal static class CursorMathTests
    {
        public static void Run()
        {
            SelfTest.Section("Cursor math (A/B time · C/D voltage)");

            // Grid: x0 = 0, dx = 0.001 (1 kHz sample grid), ys = 0,1,2,4,8.
            double[] ys = { 0.0, 1.0, 2.0, 4.0, 8.0 };

            SelfTest.Check(CursorMath.ValueAt(0.0, 0.001, ys, 0.0).Value == 0.0
                && CursorMath.ValueAt(0.0, 0.001, ys, 0.001).Value == 1.0
                && CursorMath.ValueAt(0.0, 0.001, ys, 0.002).Value == 2.0
                && CursorMath.ValueAt(0.0, 0.001, ys, 0.003).Value == 4.0,
                "exact grid points return their samples (0, 1, 2, 4 at t = 0..3 ms)");

            SelfTest.Check(CursorMath.ValueAt(0.0, 0.001, ys, 0.0025).Value == 3.0,
                "midpoint between samples 2 and 4 interpolates to 3.0 (exact, mirror)");

            SelfTest.Check(CursorMath.ValueAt(0.0, 0.001, ys, 0.00025).Value == 0.25,
                "quarter point between 0 and 1 interpolates to 0.25 (exact, mirror)");

            SelfTest.Check(Math.Abs(CursorMath.ValueAt(0.0, 0.001, ys, 0.003999).Value - 7.996) < 1e-9,
                "near-last interpolation: t = 3.999 ms -> 7.996 (mirror 7.995999999999999)",
                CursorMath.ValueAt(0.0, 0.001, ys, 0.003999).Value.ToString("R"));

            SelfTest.Check(CursorMath.ValueAt(0.0, 0.001, ys, 0.004).Value == 8.0,
                "AT the last grid point the exact last sample is returned (no out-of-range lerp)");

            SelfTest.Check(!CursorMath.ValueAt(0.0, 0.001, ys, -0.0001).HasValue,
                "before the first sample -> null (honest no-data readout)");
            SelfTest.Check(!CursorMath.ValueAt(0.0, 0.001, ys, 0.0041).HasValue,
                "after the last sample -> null (honest no-data readout)");
            SelfTest.Check(!CursorMath.ValueAt(0.0, 0.001, new double[0], 0.0).HasValue,
                "empty window -> null");

            SelfTest.Check(CursorMath.ValueAt(0.25, 0.001, new[] { 3.5 }, 0.25).Value == 3.5
                && !CursorMath.ValueAt(0.25, 0.001, new[] { 3.5 }, 0.251).HasValue,
                "single-sample window: exact position reads, anything else is null");

            SelfTest.CheckThrows<ArgumentException>(
                delegate { CursorMath.ValueAt(0.0, 0.0, new[] { 1.0, 2.0 }, 0.0); },
                "non-positive grid spacing rejected (2+ samples)");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { CursorMath.ValueAt(0.0, 0.001, null, 0.0); },
                "null samples rejected");

            SelfTest.Check(Math.Abs(CursorMath.DeltaSeconds(0.001, 0.004) - 0.003) < 1e-12
                && Math.Abs(CursorMath.DeltaSeconds(0.004, 0.001) - 0.003) < 1e-12,
                "Δt = |B - A|, order-independent (0.003 both ways, mirror)");

            double expectedFreq = 1.0 / Math.Abs(0.004 - 0.001);
            SelfTest.Check(Math.Abs(CursorMath.DeltaFrequencyHz(0.001, 0.004).Value - expectedFreq) < 1e-9,
                "1/Δt computed on the same expression as the mirror (333.333... Hz)",
                CursorMath.DeltaFrequencyHz(0.001, 0.004).Value.ToString("R"));

            SelfTest.Check(!CursorMath.DeltaFrequencyHz(0.002, 0.002).HasValue,
                "coincident cursors (Δt = 0) -> null frequency");

            SelfTest.Check(Math.Abs(CursorMath.DeltaVolts(0.5, -0.25) - 0.75) < 1e-12
                && Math.Abs(CursorMath.DeltaVolts(-0.25, 0.5) - 0.75) < 1e-12,
                "ΔV = |D - C|, order-independent (0.75 both ways, mirror)");
        }
    }

    // ====================================================================
    // Display modes (stage 4.5): persistence histogram + X-Y lockstep
    // decimation. Expectations verified by the Python mirror BEFORE these
    // tests were written — the mirror's ACTUAL output is quoted (it caught
    // two author mapping errors: the inclusive-top-edge shared bin, and
    // dropped samples hitting nothing).
    // ====================================================================
    internal static class DisplayModeTests
    {
        public static void Run()
        {
            SelfTest.Section("Display modes (persistence · X-Y)");

            // --------------------------------------------------------------
            // PersistenceMap.
            // --------------------------------------------------------------
            var map = new PersistenceMap(2, 4, -1.0, 1.0);
            map.AddWindow(new double[] { 0.0, -0.5, 0.5, 1.0 });
            SelfTest.Check(map.Grid[2, 0] == 1.0 && map.Grid[1, 0] == 1.0
                && map.Grid[3, 1] == 2.0 && map.TotalHits == 4 && map.DroppedSamples == 0,
                "window {0,-0.5,0.5,1.0} on 2x4 map: xbins 0,0,1,1; 0.5 AND the top edge 1.0 share the last y-bin (inclusive)",
                "g[3,1]=" + map.Grid[3, 1]);

            var map2 = new PersistenceMap(4, 4, -1.0, 1.0);
            map2.AddWindow(new double[] { 2.0, -2.0, 0.0, 0.0, 0.1 });
            SelfTest.Check(map2.TotalHits == 3 && map2.DroppedSamples == 2
                && map2.Grid[2, 0] == 0.0 && map2.Grid[2, 1] == 1.0
                && map2.Grid[2, 2] == 1.0 && map2.Grid[2, 3] == 1.0,
                "out-of-range samples hit NOTHING (dropped=2); the kept samples land in xbins 1,2,3 (mirror actual)",
                "g[2]=" + map2.Grid[2, 0] + "," + map2.Grid[2, 1] + "," + map2.Grid[2, 2] + "," + map2.Grid[2, 3]);

            map2.Decay(0.5);
            map2.AddWindow(new double[] { 0.0, 0.0 });
            SelfTest.Check(map2.Grid[2, 0] == 1.0 && map2.Grid[2, 1] == 0.5
                && map2.Grid[2, 2] == 1.5 && map2.Grid[2, 3] == 0.5
                && Math.Abs(map2.Max() - 1.5) < 1e-12,
                "decay x0.5 then a fresh 2-sample window (xbins 0 and 2): {1.0, 0.5, 1.5, 0.5}, max tracks",
                "g[2]=" + map2.Grid[2, 0] + "," + map2.Grid[2, 1] + "," + map2.Grid[2, 2] + "," + map2.Grid[2, 3]);

            var map3 = new PersistenceMap(8, 4, -1.0, 1.0);
            map3.AddWindow(new double[] { 0.5 });
            map3.AddWindow(new double[0]);
            SelfTest.Check(map3.Grid[3, 0] == 1.0 && map3.TotalHits == 1,
                "single-sample window -> xbin 0; an empty window is a no-op");
            map3.Decay(1.0);
            SelfTest.Check(map3.Grid[3, 0] == 1.0, "decay(1.0) = infinite persistence (no change)");
            map3.Clear();
            SelfTest.Check(map3.Max() == 0.0 && map3.TotalHits == 0 && map3.DroppedSamples == 0,
                "Clear resets grid and both counters");

            SelfTest.CheckThrows<ArgumentException>(
                delegate { new PersistenceMap(1, 4, -1.0, 1.0); }, "xBins < 2 rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new PersistenceMap(4, 1, -1.0, 1.0); }, "yBins < 2 rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new PersistenceMap(4, 4, 1.0, -1.0); }, "yMax <= yMin rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new PersistenceMap(4, 4, -1.0, 1.0).Decay(1.5); }, "decay factor > 1 rejected");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { new PersistenceMap(4, 4, -1.0, 1.0).AddWindow(null); }, "null window rejected");

            // --------------------------------------------------------------
            // XyFrame: lockstep decimation.
            // --------------------------------------------------------------
            double[] xs = new double[10];
            double[] ys = new double[10];
            for (int i = 0; i < 10; i++) { xs[i] = i; ys[i] = (double)i * i; }

            double[] ox, oy;
            XyFrame.Build(xs, ys, 100, out ox, out oy);
            SelfTest.Check(ox.Length == 10 && oy.Length == 10 && ox[9] == 9.0 && oy[9] == 81.0,
                "X-Y pair within maxPoints passes through identically");

            XyFrame.Build(xs, ys, 4, out ox, out oy);
            SelfTest.Check(ox.Length == 4 && oy.Length == 4
                && ox[0] == 0.0 && ox[1] == 3.0 && ox[2] == 6.0 && ox[3] == 9.0
                && oy[0] == 0.0 && oy[1] == 9.0 && oy[2] == 36.0 && oy[3] == 81.0,
                "stride decimation keeps LOCKSTEP pairs: (0,0) (3,9) (6,36) (9,81) — never resampled independently");

            XyFrame.Build(new double[] { 1.5 }, new double[] { 2.5 }, 4, out ox, out oy);
            SelfTest.Check(ox.Length == 1 && ox[0] == 1.5 && oy[0] == 2.5,
                "single-point pair passes through");
            XyFrame.Build(new double[0], new double[0], 4, out ox, out oy);
            SelfTest.Check(ox.Length == 0 && oy.Length == 0, "empty pair -> empty output");

            SelfTest.CheckThrows<ArgumentException>(
                delegate { double[] a, b; XyFrame.Build(new double[] { 1.0 }, new double[] { 1.0, 2.0 }, 4, out a, out b); },
                "mismatched X-Y lengths rejected");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { double[] a, b; XyFrame.Build(xs, ys, 0, out a, out b); },
                "maxPoints < 1 rejected");
        }
    }

    // ====================================================================
    // DeepMeasure (stage 4.6): per-cycle statistics over a whole block —
    // frequency/period/duty/Vpp/mean/RMS per cycle + interpolated 10%-90%
    // rise/fall times. Expectations verified by the Python mirror BEFORE
    // these tests were written; every value below quotes the mirror's
    // ACTUAL output (the mirror caught three author errors: the ULP-fragile
    // sine zero-crossings [replaced by exact-rational triangle], the
    // level-sample-is-high duty asymmetry [triangle duty = 0.51], and the
    // mixed-cycle Vpp [6.0, not 10.0]).
    // ====================================================================
    internal static class DeepMeasureTests
    {
        public static void Run()
        {
            SelfTest.Section("DeepMeasure (per-cycle statistics)");

            // --------------------------------------------------------------
            // Ideal square 0/1, period 10, 100 samples, fs 1 kHz.
            // --------------------------------------------------------------
            var square = new double[100];
            for (int i = 0; i < 100; i++) square[i] = (i % 10) < 5 ? 0.0 : 1.0;
            DeepMeasureResult r = DeepMeasure.Analyze(square, 1000.0);

            SelfTest.Check(r.CycleCount == 9 && r.Cycles.Count == 9,
                "square: 10 rising crossings -> 9 COMPLETE cycles (the last has no next)", "count=" + r.CycleCount);
            DeepCycle c0 = r.Cycles[0];
            SelfTest.Check(c0.StartIndex == 5 && Math.Abs(c0.FrequencyHz - 100.0) < 1e-9
                && Math.Abs(c0.Duty.Value - 0.5) < 1e-12,
                "square cycle 0: rises at 5, 100 Hz exactly, duty 0.5 (jump crossings, no mid sample)");
            SelfTest.Check(Math.Abs(c0.RiseSeconds.Value - 0.0008) < 1e-12
                && Math.Abs(c0.FallSeconds.Value - 0.0008) < 1e-12,
                "square: 1-sample edge -> interpolated rise = fall = 0.8 ms (mirror)",
                "rise=" + c0.RiseSeconds.Value.ToString("R"));
            SelfTest.Check(Math.Abs(c0.Vpp - 1.0) < 1e-12 && Math.Abs(c0.Mean - 0.5) < 1e-12
                && Math.Abs(c0.Rms - Math.Sqrt(0.5)) < 1e-12,
                "square cycle stats: Vpp 1.0, mean 0.5, RMS sqrt(0.5)");
            SelfTest.Check(Math.Abs(r.Mean - 0.5) < 1e-12 && Math.Abs(r.Rms - Math.Sqrt(0.5)) < 1e-12
                && Math.Abs(r.Vpp - 1.0) < 1e-12,
                "square global stats: mean 0.5, RMS sqrt(0.5), Vpp 1.0");
            bool all100 = true;
            for (int i = 0; i < r.Cycles.Count; i++)
            {
                if (Math.Abs(r.Cycles[i].FrequencyHz - 100.0) > 1e-9) all100 = false;
            }
            SelfTest.Check(all100, "square: every cycle reads exactly 100 Hz");

            // --------------------------------------------------------------
            // Triangle, period 100 (exact rational values), 400 samples,
            // fs 100 kHz.
            // --------------------------------------------------------------
            var tri = new double[400];
            for (int i = 0; i < 400; i++)
            {
                int m = i % 100;
                tri[i] = m <= 50 ? -1.0 + 4.0 * m / 100.0 : 3.0 - 4.0 * m / 100.0;
            }
            DeepMeasureResult t = DeepMeasure.Analyze(tri, 100000.0);
            SelfTest.Check(t.CycleCount == 3 && t.Cycles[0].StartIndex == 25
                && t.Cycles[1].StartIndex == 125 && t.Cycles[2].StartIndex == 225,
                "triangle: rising crossings at 25, 125, 225 -> 3 cycles");
            SelfTest.Check(Math.Abs(t.Cycles[0].FrequencyHz - 1000.0) < 1e-9
                && Math.Abs(t.Cycles[0].PeriodSeconds - 0.001) < 1e-12,
                "triangle: 1000 Hz exactly, period 1 ms");
            SelfTest.Check(Math.Abs(t.Cycles[0].Duty.Value - 0.51) < 1e-12,
                "triangle duty = 0.51 — the sample exactly AT mid belongs to the HIGH side (EdgeTrigger rule), an honest half-sample asymmetry",
                "duty=" + t.Cycles[0].Duty.Value.ToString("R"));
            SelfTest.Check(Math.Abs(t.Cycles[0].RiseSeconds.Value - 0.0004) < 1e-12
                && Math.Abs(t.Cycles[0].FallSeconds.Value - 0.0004) < 1e-12,
                "triangle: linear ramps -> rise = fall = 0.4 ms exactly (10%-90% of a 2 Vpp ramp over half a period)",
                "rise=" + t.Cycles[0].RiseSeconds.Value.ToString("R"));

            // --------------------------------------------------------------
            // 30% duty square: duty exactly 0.3 on all 8 complete cycles.
            // --------------------------------------------------------------
            var duty3 = new double[100];
            for (int i = 0; i < 100; i++) duty3[i] = (i % 10) < 3 ? 1.0 : 0.0;
            DeepMeasureResult d = DeepMeasure.Analyze(duty3, 1000.0);
            bool allDuty3 = d.CycleCount == 8;
            for (int i = 0; i < d.Cycles.Count; i++)
            {
                if (Math.Abs(d.Cycles[i].Duty.Value - 0.3) > 1e-12) allDuty3 = false;
            }
            SelfTest.Check(allDuty3, "30%-duty square: 8 complete cycles, duty exactly 0.3 on every one",
                "count=" + d.CycleCount);

            // --------------------------------------------------------------
            // Big square (0..10) then small square (4..6): small cycles
            // never reach the GLOBAL 10%/90% -> rise/fall null.
            // --------------------------------------------------------------
            var mixed = new double[40];
            for (int i = 0; i < 20; i++) mixed[i] = (i % 10) < 5 ? 0.0 : 10.0;
            for (int i = 20; i < 40; i++) mixed[i] = (i % 10) < 5 ? 4.0 : 6.0;
            DeepMeasureResult mx = DeepMeasure.Analyze(mixed, 1000.0);
            SelfTest.Check(mx.CycleCount == 3,
                "mixed block: 3 complete cycles (big, transition, small)");
            SelfTest.Check(Math.Abs(mx.Cycles[0].Vpp - 10.0) < 1e-12
                && Math.Abs(mx.Cycles[0].RiseSeconds.Value - 0.0008) < 1e-12
                && Math.Abs(mx.Cycles[0].FallSeconds.Value - 0.0008) < 1e-12,
                "mixed cycle 0 (big): Vpp 10, rise/fall 0.8 ms");
            SelfTest.Check(Math.Abs(mx.Cycles[1].Vpp - 6.0) < 1e-12
                && Math.Abs(mx.Cycles[1].RiseSeconds.Value - 0.0008) < 1e-12
                && !mx.Cycles[1].FallSeconds.HasValue,
                "mixed cycle 1 (transition): Vpp 6.0, rise OK, fall NULL (the small low plateau at 4 never reaches the global low10 = 1)");
            SelfTest.Check(Math.Abs(mx.Cycles[2].Vpp - 2.0) < 1e-12
                && !mx.Cycles[2].RiseSeconds.HasValue && !mx.Cycles[2].FallSeconds.HasValue
                && Math.Abs(mx.Cycles[2].Duty.Value - 0.5) < 1e-12,
                "mixed cycle 2 (small): Vpp 2, rise AND fall NULL (never reach global 10%/90%), duty still measured");

            // --------------------------------------------------------------
            // No complete cycles: DC, monotonic ramp, single cycle block.
            // --------------------------------------------------------------
            SelfTest.Check(DeepMeasure.Analyze(new double[100], 1000.0).CycleCount == 0
                && DeepMeasure.Analyze(new double[100], 1000.0).Cycles.Count == 0,
                "DC block -> 0 cycles, empty cycle list");
            var ramp = new double[100];
            for (int i = 0; i < 100; i++) ramp[i] = i;
            SelfTest.Check(DeepMeasure.Analyze(ramp, 1000.0).CycleCount == 0,
                "monotonic ramp -> 0 cycles (1 rising crossing, no next)");
            var one = new double[25];
            for (int i = 0; i < 25; i++) one[i] = (i % 10) < 5 ? 0.0 : 1.0;
            SelfTest.Check(DeepMeasure.Analyze(one, 1000.0).CycleCount == 1,
                "exactly two rising crossings -> exactly 1 complete cycle");

            // --------------------------------------------------------------
            // Sine sanity (zero crossings are ULP-fragile -> range checks).
            // --------------------------------------------------------------
            var sine = new double[400];
            for (int i = 0; i < 400; i++) sine[i] = Math.Sin(2.0 * Math.PI * i / 100.0);
            DeepMeasureResult sn = DeepMeasure.Analyze(sine, 100000.0);
            bool freqOk = sn.CycleCount >= 2, dutyOk = true, riseOk = true;
            for (int i = 0; i < sn.Cycles.Count; i++)
            {
                if (sn.Cycles[i].FrequencyHz < 990.0 || sn.Cycles[i].FrequencyHz > 1010.0) freqOk = false;
                if (Math.Abs(sn.Cycles[i].Duty.Value - 0.5) > 0.02) dutyOk = false;
                if (!sn.Cycles[i].RiseSeconds.HasValue
                    || sn.Cycles[i].RiseSeconds.Value < 0.00028 || sn.Cycles[i].RiseSeconds.Value > 0.00031) riseOk = false;
            }
            SelfTest.Check(freqOk && dutyOk && riseOk,
                "sine 1 kHz @ 100 kS/s: cycles >= 2, every cycle 1000 Hz +/- 1%, duty 0.5 +/- 0.02, rise ~0.2954*T (0.29-0.31 ms)",
                "cycles=" + sn.CycleCount);

            // --------------------------------------------------------------
            // Validation.
            // --------------------------------------------------------------
            SelfTest.Check(DeepMeasure.Analyze(new double[0], 1000.0).CycleCount == 0,
                "empty block -> 0 cycles (no throw)");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { DeepMeasure.Analyze(null, 1000.0); }, "null samples rejected");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { DeepMeasure.Analyze(new double[10], 0.0); }, "fs <= 0 rejected");
        }
    }

    // ====================================================================
    // Deep memory (stage 4.7): streaming disk recorder + range/decimated
    // loading. Expectations verified by the Python mirror (slice/stride
    // semantics + chunk flatten) BEFORE these tests were written.
    // ====================================================================
    internal static class DeepMemoryTests
    {
        public static void Run()
        {
            SelfTest.Section("Deep memory (disk recorder · range loading)");

            string dir = Path.Combine(Path.GetTempPath(), "ocsfft-deep-"
                + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                // ----------------------------------------------------------
                // Streaming recorder: chunked appends -> valid .enfcap.
                // ----------------------------------------------------------
                string path = Path.Combine(dir, "rec.enfcap");
                var recorder = new DeepRecorder(path, 2500.0, "scope-record");
                recorder.Append(new double[] { 1.0, 2.0, 3.0 });
                recorder.Append(new double[0]);              // empty = no-op
                recorder.Append(new double[] { 4.0, 5.0, 6.0, 7.0 });
                recorder.Append(new double[] { 8.0, 9.0, 10.0 });
                SelfTest.Check(recorder.SamplesWritten == 10 && recorder.BytesWritten == 80
                    && recorder.Path == path,
                    "recorder counters: 10 samples / 80 payload bytes across 3 chunks + one empty",
                    "samples=" + recorder.SamplesWritten + " bytes=" + recorder.BytesWritten);
                recorder.Close();

                CaptureData loaded = CaptureFile.Load(path);
                bool exact = loaded.Samples.Length == 10
                    && loaded.SampleRateHz == 2500.0
                    && loaded.SourceType == "scope-record";
                for (int i = 0; exact && i < 10; i++)
                {
                    if (loaded.Samples[i] != i + 1.0) exact = false;
                }
                SelfTest.Check(exact,
                    "finalized recording is a VALID .enfcap: Load verifies the checksum and returns the samples bit-exact (1..10)",
                    "len=" + loaded.Samples.Length + " fs=" + loaded.SampleRateHz);

                SelfTest.CheckThrows<ObjectDisposedException>(
                    delegate { recorder.Append(new double[] { 11.0 }); },
                    "append after Close rejected");

                // ----------------------------------------------------------
                // Scale: 1 M samples in 10 chunks (8 MB on disk).
                // ----------------------------------------------------------
                string big = Path.Combine(dir, "big.enfcap");
                var bigRec = new DeepRecorder(big, 1000000.0, "scope-record");
                var chunk = new double[100000];
                for (int c = 0; c < 10; c++)
                {
                    for (int i = 0; i < chunk.Length; i++) chunk[i] = c * 100000 + i;
                    bigRec.Append(chunk);
                }
                bigRec.Close();
                CaptureData bigLoaded = CaptureFile.Load(big);
                SelfTest.Check(bigLoaded.Samples.Length == 1000000
                    && bigLoaded.Samples[0] == 0.0
                    && bigLoaded.Samples[500000] == 500000.0
                    && bigLoaded.Samples[999999] == 999999.0,
                    "1 M-sample recording round-trips: count + first/middle/last bit-exact",
                    "len=" + bigLoaded.Samples.Length);

                // ----------------------------------------------------------
                // Header-only open (no payload read).
                // ----------------------------------------------------------
                CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(big);
                SelfTest.Check(header.SampleCount == 1000000 && header.SampleRateHz == 1000000.0
                    && header.SourceType == "scope-record" && header.PayloadOffset >= 11,
                    "ReadHeader: count/fs/source type without reading the payload",
                    "count=" + header.SampleCount + " offset=" + header.PayloadOffset);

                // ----------------------------------------------------------
                // Range loading (values 1..10 in path).
                // ----------------------------------------------------------
                double[] mid = CaptureFile.LoadRange(path, 5, 3);
                SelfTest.Check(mid.Length == 3 && mid[0] == 6.0 && mid[1] == 7.0 && mid[2] == 8.0,
                    "LoadRange middle slice [5..8) reads 6, 7, 8");
                double[] tail = CaptureFile.LoadRange(path, 8, 5);
                SelfTest.Check(tail.Length == 2 && tail[0] == 9.0 && tail[1] == 10.0,
                    "LoadRange clamps the count to what is available (8,5 -> 2 samples)");
                double[] beyond = CaptureFile.LoadRange(path, 10, 4);
                SelfTest.Check(beyond.Length == 0, "LoadRange start beyond the capture -> empty (honest)");
                double[] full = CaptureFile.LoadRange(path, 0, 10);
                SelfTest.Check(full.Length == 10 && full[9] == 10.0, "LoadRange full read");
                SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                    delegate { CaptureFile.LoadRange(path, -1, 4); },
                    "negative start rejected");

                // ----------------------------------------------------------
                // Decimated whole-file view (same stride math as the chart).
                // ----------------------------------------------------------
                int stride;
                double[] d4 = CaptureFile.LoadDecimated(path, 4, out stride);
                SelfTest.Check(stride == 3 && d4.Length == 4
                    && d4[0] == 1.0 && d4[1] == 4.0 && d4[2] == 7.0 && d4[3] == 10.0,
                    "LoadDecimated(10 samples, max 4): stride 3 -> indices 0,3,6,9 = values 1,4,7,10 (mirror)",
                    "stride=" + stride + " len=" + d4.Length);
                double[] dAll = CaptureFile.LoadDecimated(path, 10, out stride);
                SelfTest.Check(stride == 1 && dAll.Length == 10,
                    "LoadDecimated within maxPoints: stride 1, everything returned");

                // ----------------------------------------------------------
                // Cancel + validation.
                // ----------------------------------------------------------
                string cancelled = Path.Combine(dir, "cancelled.enfcap");
                var cancelRec = new DeepRecorder(cancelled, 1000.0, "scope-record");
                cancelRec.Append(new double[] { 1.0, 2.0, 3.0 });
                cancelRec.Cancel();
                SelfTest.Check(!File.Exists(cancelled), "Cancel deletes the partial file");

                SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                    delegate { new DeepRecorder(Path.Combine(dir, "bad.enfcap"), 0.0, "x"); },
                    "non-positive sample rate rejected");

                string junk = Path.Combine(dir, "junk.enfcap");
                File.WriteAllBytes(junk, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 });
                SelfTest.CheckThrows<InvalidDataException>(
                    delegate { CaptureFile.ReadHeader(junk); },
                    "ReadHeader rejects a non-enfcap file");
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (IOException) { }   // best-effort temp cleanup
            }
        }
    }

    // ====================================================================
    // Serial tap (stage 4.8): the console RX stream as a live numeric
    // source. Expectations verified by the Python mirror BEFORE these
    // tests were written (full battery to completion; the port caught one
    // Python-vs-C# divergence — int(x,16) accepts signs while
    // ulong.TryParse(HexNumber) does not — the C# rule is the reference:
    // hex is UNSIGNED digits only).
    // ====================================================================
    internal static class SerialTapTests
    {
        public static void Run()
        {
            SelfTest.Section("Serial tap (live RX -> channel)");

            // --------------------------------------------------------------
            // Text mode: chunked CRLF/LF, scientific notation, negatives.
            // --------------------------------------------------------------
            var text = new SerialLineTap(SerialTapMode.TextLine, 100);
            text.Feed(new byte[] { 49, 50, 46, 53, 13 });          // "12.5\r"
            text.Feed(new byte[] { 10, 45, 51, 10, 49, 101, 45, 51 }); // "\n-3\n1e-3"
            text.Feed(new byte[] { 10 });                            // "\n"
            double[] t1 = text.Drain(100);
            SelfTest.Check(t1.Length == 3 && t1[0] == 12.5 && t1[1] == -3.0 && t1[2] == 0.001
                && text.LinesParsed == 3 && text.LinesSkipped == 0,
                "text: chunked '12.5\\r' + '\\n-3\\n1e-3' + '\\n' -> [12.5, -3, 0.001], the \\r\\n pair is ONE terminator",
                "len=" + t1.Length + " parsed=" + text.LinesParsed);

            var partial = new SerialLineTap(SerialTapMode.TextLine, 100);
            partial.Feed(new byte[] { 49 });                        // "1"
            partial.Feed(new byte[] { 50, 46, 53, 10 });            // "2.5\n"
            double[] t2 = partial.Drain(10);
            SelfTest.Check(t2.Length == 1 && t2[0] == 12.5 && partial.LinesParsed == 1,
                "partial line held across chunks ('1' then '2.5\\n' -> 12.5)",
                "len=" + t2.Length + " value=" + (t2.Length > 0 ? t2[0].ToString("R") : "none"));

            var junk = new SerialLineTap(SerialTapMode.TextLine, 100);
            junk.Feed(System.Text.Encoding.ASCII.GetBytes("abc\n\n  \n7\n"));
            double[] t3 = junk.Drain(100);
            SelfTest.Check(t3.Length == 1 && t3[0] == 7.0 && junk.LinesSkipped == 3,
                "invalid ('abc'), empty and whitespace-only lines are SKIPPED and counted; the valid one survives",
                "skipped=" + junk.LinesSkipped);

            var mixed = new SerialLineTap(SerialTapMode.TextLine, 100);
            mixed.Feed(System.Text.Encoding.ASCII.GetBytes("7\r8\r"));
            mixed.Feed(System.Text.Encoding.ASCII.GetBytes("9\r\n10\n"));
            double[] t4 = mixed.Drain(100);
            SelfTest.Check(t4.Length == 4 && t4[0] == 7.0 && t4[1] == 8.0 && t4[2] == 9.0 && t4[3] == 10.0,
                "terminators: lone CR, lone LF and CR-LF all end lines (7, 8, 9, 10)");

            var split = new SerialLineTap(SerialTapMode.TextLine, 100);
            split.Feed(System.Text.Encoding.ASCII.GetBytes("9\r"));
            split.Feed(System.Text.Encoding.ASCII.GetBytes("\n11\n"));
            double[] t5 = split.Drain(100);
            SelfTest.Check(t5.Length == 2 && t5[0] == 9.0 && t5[1] == 11.0,
                "a \\r\\n pair split ACROSS chunks is still one terminator (9, 11 — no phantom empty line)");

            var nonAscii = new SerialLineTap(SerialTapMode.TextLine, 100);
            nonAscii.Feed(new byte[] { 49, 255, 50, 10 });          // "1<FF>2\n"
            nonAscii.Feed(System.Text.Encoding.ASCII.GetBytes("5\n"));
            double[] t6 = nonAscii.Drain(100);
            SelfTest.Check(t6.Length == 1 && t6[0] == 5.0 && nonAscii.LinesSkipped == 1,
                "a line containing a non-ASCII byte is invalid (skipped, counted)");

            var specials = new SerialLineTap(SerialTapMode.TextLine, 100);
            specials.Feed(System.Text.Encoding.ASCII.GetBytes("NaN\nInfinity\n4\n"));
            double[] t7 = specials.Drain(100);
            SelfTest.Check(t7.Length == 1 && t7[0] == 4.0 && specials.LinesSkipped == 2,
                "NaN/Infinity lines are REJECTED — a scope channel of NaN would only hide a parse failure",
                "skipped=" + specials.LinesSkipped);

            // --------------------------------------------------------------
            // Hex mode.
            // --------------------------------------------------------------
            var hex = new SerialLineTap(SerialTapMode.HexLine, 100);
            hex.Feed(System.Text.Encoding.ASCII.GetBytes("0x1A\nFF\n1a\nGG\n0x\n"));
            double[] h1 = hex.Drain(100);
            SelfTest.Check(h1.Length == 3 && h1[0] == 26.0 && h1[1] == 255.0 && h1[2] == 26.0
                && hex.LinesSkipped == 2,
                "hex: 0x1A/FF/1a parse (26, 255, 26); 'GG' and a bare '0x' are skipped",
                "len=" + h1.Length + " skipped=" + hex.LinesSkipped);

            var hexSign = new SerialLineTap(SerialTapMode.HexLine, 100);
            hexSign.Feed(System.Text.Encoding.ASCII.GetBytes("-1A\n"));
            SelfTest.Check(hexSign.Drain(100).Length == 0 && hexSign.LinesSkipped == 1,
                "hex is UNSIGNED digits only (ulong.TryParse HexNumber semantics — '-1A' rejected)");

            // --------------------------------------------------------------
            // Bounded buffer: drop-oldest, drain order.
            // --------------------------------------------------------------
            var small = new SerialLineTap(SerialTapMode.TextLine, 4);
            small.Feed(System.Text.Encoding.ASCII.GetBytes("1\n2\n3\n4\n5\n6\n"));
            double[] newest = small.Drain(100);
            SelfTest.Check(newest.Length == 4 && newest[0] == 3.0 && newest[3] == 6.0
                && small.ValuesDropped == 2,
                "bounded buffer keeps the NEWEST 4 of 6 (drop-oldest, dropped=2)",
                "dropped=" + small.ValuesDropped);

            var order = new SerialLineTap(SerialTapMode.TextLine, 100);
            order.Feed(System.Text.Encoding.ASCII.GetBytes("42\n43\n44\n"));
            double[] first = order.Drain(2);
            double[] rest = order.Drain(10);
            double[] none = order.Drain(5);
            SelfTest.Check(first.Length == 2 && first[0] == 42.0 && first[1] == 43.0
                && rest.Length == 1 && rest[0] == 44.0 && none.Length == 0 && order.Pending == 0,
                "drain removes oldest-first and is honest when empty (shorter/empty results)");

            small.Clear();
            SelfTest.Check(small.Pending == 0 && small.LinesParsed == 0 && small.LinesSkipped == 0
                && small.ValuesDropped == 0 && small.BytesFed == 0,
                "Clear resets the buffer, line state and every counter");

            // --------------------------------------------------------------
            // Source adapter.
            // --------------------------------------------------------------
            var tap = new SerialLineTap(SerialTapMode.TextLine, 100);
            ISampleSource source = new SerialTapSource(tap, 2500.0);
            SelfTest.Check(source.SampleRateHz == 2500.0 && source.Generate(10).Length == 0,
                "idle tap generates an EMPTY chunk (the trace pauses — nothing is fabricated)");
            tap.Feed(System.Text.Encoding.ASCII.GetBytes("42\n43\n"));
            double[] a = source.Generate(1);
            double[] b = source.Generate(5);
            SelfTest.Check(a.Length == 1 && a[0] == 42.0 && b.Length == 1 && b[0] == 43.0
                && source.SamplesEmitted == 2,
                "SerialTapSource drains up to count and counts SamplesEmitted (polymorphic via ISampleSource)");
            source.Reset();
            SelfTest.Check(tap.Pending == 0,
                "Reset() is a documented no-op on the live stream (it must not eat queued data)");

            SelfTest.CheckThrows<ArgumentException>(
                delegate { new SerialLineTap(SerialTapMode.TextLine, 0); },
                "capacity < 1 rejected");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { new SerialLineTap(SerialTapMode.TextLine, 10).Feed(null); },
                "null chunk rejected");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { new SerialTapSource(null, 1000.0); },
                "null tap rejected");
        }
    }

    // ====================================================================
    // Scope export (stage 4.9): CSV + JSON of the scope's channel data
    // (rolling buffers / triggered window / opened capture). Expectations
    // verified by the Python mirror BEFORE these tests were written
    // (formats quoted in full from the mirror's actual output).
    // ====================================================================
    internal static class ScopeExportTests
    {
        public static void Run()
        {
            SelfTest.Section("Scope export (CSV · JSON)");

            // --------------------------------------------------------------
            // CSV.
            // --------------------------------------------------------------
            string csv = ScopeExport.ToCsv(
                new double[][] { new double[] { 0.5, -1.0, 0.25 } },
                new[] { "CH1" }, 1000.0, 0.0);
            SelfTest.Check(csv ==
                "time_s,CH1_V\r\n" +
                "0,0.5\r\n" +
                "0.001,-1\r\n" +
                "0.002,0.25\r\n",
                "CSV single channel: header + one row per sample, R-formatted, CRLF (mirror exact)",
                csv.Replace("\r", "\\r").Replace("\n", "\\n"));

            string multi = ScopeExport.ToCsv(
                new double[][] { new double[] { 1.0, 2.0, 3.0, 4.0 }, new double[] { 10.0, 20.0 } },
                new[] { "CH1", "CH2" }, 1000.0, 0.0);
            SelfTest.Check(multi ==
                "time_s,CH1_V,CH2_V\r\n" +
                "0,3,10\r\n" +
                "0.001,4,20\r\n",
                "CSV multi-channel with different lengths: END-aligned (newest last), row count = MINIMUM — nothing padded",
                multi.Replace("\r", "\\r").Replace("\n", "\\n"));

            string centred = ScopeExport.ToCsv(
                new double[][] { new double[] { 1.0, 2.0 } },
                new[] { "CH1" }, 1000.0, -0.001);
            SelfTest.Check(centred ==
                "time_s,CH1_V\r\n" +
                "-0.001,1\r\n" +
                "0,2\r\n",
                "CSV trigger-centred window: t0 = -pre/fs (rows -0.001, 0)");

            // --------------------------------------------------------------
            // JSON (round-trip through the app's own Json).
            // --------------------------------------------------------------
            string json = ScopeExport.ToJson(
                new double[][] { new double[] { 1.0, 2.0, 3.0, 4.0 }, new double[] { 10.0, 20.0 } },
                new[] { "CH1", "CH2" }, 2500.0, -0.0004, "rolling buffer (since Run)");
            object parsed = Json.Read(json);
            var doc = parsed as IDictionary<string, object>;
            bool ok = doc != null
                && Dicts.AsString(doc, "schema", "") == "enf-scope-export"
                && Dicts.AsInt(doc, "version", 0) == 1
                && Dicts.AsDouble(doc, "sample_rate", 0) == 2500.0
                && Dicts.AsDouble(doc, "t0_s", 0) == -0.0004
                && Dicts.AsString(doc, "source", "") == "rolling buffer (since Run)";
            var channelList = doc != null ? Dicts.Get(doc, "channels") as IList<object> : null;
            if (ok && channelList != null && channelList.Count == 2)
            {
                var c1 = channelList[0] as IDictionary<string, object>;
                var c2 = channelList[1] as IDictionary<string, object>;
                var s1 = c1 != null ? Dicts.Get(c1, "samples") as IList<object> : null;
                var s2 = c2 != null ? Dicts.Get(c2, "samples") as IList<object> : null;
                ok = c1 != null && c2 != null
                    && Dicts.AsString(c1, "name", "") == "CH1"
                    && Dicts.AsLong(c1, "full_count", 0) == 4
                    && Dicts.AsLong(c2, "full_count", 0) == 2
                    && s1 != null && s1.Count == 2
                    && Convert.ToDouble(s1[0]) == 3.0 && Convert.ToDouble(s1[1]) == 4.0
                    && s2 != null && s2.Count == 2
                    && Convert.ToDouble(s2[0]) == 10.0 && Convert.ToDouble(s2[1]) == 20.0;
            }
            else
            {
                ok = false;
            }
            SelfTest.Check(ok,
                "JSON round-trip: schema/version/fs/t0/source + per-channel name, full_count (alignment honesty), END-aligned samples",
                "channels=" + (channelList == null ? "none" : channelList.Count.ToString()));

            SelfTest.Check(ScopeExport.RowCount(
                new double[][] { new double[7], new double[3], new double[9] }) == 3,
                "RowCount = the minimum channel length");

            // --------------------------------------------------------------
            // Validation.
            // --------------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { ScopeExport.ToCsv(new double[0][], new string[0], 1000.0, 0.0); },
                "no channels rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { ScopeExport.ToCsv(new double[][] { new double[] { 1.0 } }, new[] { "CH1", "CH2" }, 1000.0, 0.0); },
                "names/channels mismatch rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { ScopeExport.ToCsv(new double[][] { new double[0] }, new[] { "CH1" }, 1000.0, 0.0); },
                "empty channel rejected");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { ScopeExport.ToCsv(new double[][] { new double[] { 1.0 } }, new[] { "CH1" }, 0.0, 0.0); },
                "fs <= 0 rejected");
        }
    }

    // ====================================================================
    // STFT streaming (stage 5.7): the live waterfall core — bit-identical
    // to the batch analyzer, whatever the chunking. Scheduling and readout
    // expectations verified by the independent Python mirror (mirror57)
    // BEFORE these tests were written (two of the mirror's own initial
    // expectations were corrected by it — the uniform-cell span and the
    // N+hop emission boundary).
    // ====================================================================
    internal static class StftStreamerTests
    {
        public static void Run()
        {
            SelfTest.Section("FFT / STFT streaming + readout");

            // Deterministic two-tone block (exact bins).
            const int N = 256;
            const int Hop = 64;
            const double Fs = 1000;
            var block = new double[1200];
            for (int i = 0; i < block.Length; i++)
            {
                block[i] = 0.6 * Math.Sin(2.0 * Math.PI * 20 * i / N)
                         + 0.25 * Math.Sin(2.0 * Math.PI * 60 * i / N + 0.3);
            }
            StftResult batch = StftAnalyzer.Analyze(block, Fs, WindowKind.Hann, N, Hop);

            // --------------------------------------------------------------
            // Bit-exact equivalence, several chunkings (incl. 1-sample and
            // larger-than-N chunks).
            // --------------------------------------------------------------
            int[] chunkSizes = { 1200, 1, 7, 64, 256, 400 };
            foreach (int chunk in chunkSizes)
            {
                var streamer = new StftStreamer(N, Hop, WindowKind.Hann, Fs);
                var allRows = new System.Collections.Generic.List<double[]>();
                for (int off = 0; off < block.Length; off += chunk)
                {
                    int count = Math.Min(chunk, block.Length - off);
                    allRows.AddRange(streamer.Feed(block, off, count));
                }
                bool identical = allRows.Count == batch.FrameCount;
                if (identical)
                {
                    for (int f = 0; f < batch.FrameCount && identical; f++)
                    {
                        for (int k = 0; k < batch.Bins; k++)
                        {
                            if (allRows[f][k] != batch.Db[f][k]) { identical = false; break; }
                        }
                    }
                }
                SelfTest.Check(identical,
                    "streamed spectrogram is BIT-IDENTICAL to the batch one (chunk=" + chunk + ", " + batch.FrameCount + " frames)",
                    identical ? "" : ("rows " + allRows.Count + " vs " + batch.FrameCount));
            }

            // --------------------------------------------------------------
            // Emission timing + global frame indices (mirror-verified).
            // --------------------------------------------------------------
            var s1 = new StftStreamer(8, 4, WindowKind.Rect, 100);
            SelfTest.Check(s1.Feed(new double[7], 0, 7).Count == 0
                && s1.FramesEmitted == 0 && s1.SamplesConsumed == 7,
                "emission: < N samples staged -> no frame (honest pause), samples still consumed");
            SelfTest.Check(s1.Feed(new double[1], 0, 1).Count == 1
                && s1.FramesEmitted == 1,
                "emission: the 8th sample completes the frame (N reached)");
            SelfTest.Check(s1.Feed(new double[3], 0, 3).Count == 0
                && s1.Feed(new double[1], 0, 1).Count == 1,
                "emission: N + hop - 1 -> 1 frame, the hop-th sample releases the second");
            var s2 = new StftStreamer(8, 4, WindowKind.Rect, 100);
            SelfTest.Check(s2.Feed(new double[12], 0, 12).Count == 2,
                "emission: N + hop samples at once -> 2 frames (mirror-corrected expectation)");

            // Global frame index of each returned row: FramesEmitted - Count + i.
            var s3 = new StftStreamer(N, Hop, WindowKind.Hann, Fs);
            System.Collections.Generic.List<double[]> first = s3.Feed(block, 0, 800);
            SelfTest.Check(first.Count == 9 && s3.FramesEmitted == 9,
                "800 samples at N=256 hop=64 -> 9 frames (1 + floor(544/64) = 9; ENF's run caught this test's own arithmetic)",
                "count " + first.Count);
            System.Collections.Generic.List<double[]> second = s3.Feed(block, 800, 400);
            bool firstRowMatches = second.Count > 0 && second[0].Length == batch.Db[9].Length;
            for (int k = 0; k < second[0].Length && firstRowMatches; k++)
            {
                if (second[0][k] != batch.Db[9][k]) firstRowMatches = false;
            }
            SelfTest.Check(second.Count == 6 && s3.FramesEmitted == 15 && firstRowMatches,
                "400 more -> 6 more frames (15 total); the first new row equals batch frame 9 ELEMENT-WISE (== on double[] compares references — the R59c fix)",
                "count " + second.Count + ", emitted " + s3.FramesEmitted + ", first row matches: " + firstRowMatches);

            // Reset.
            s3.Reset();
            SelfTest.Check(s3.FramesEmitted == 0 && s3.SamplesConsumed == 0
                && s3.Feed(new double[8], 0, 8).Count == 0,
                "Reset clears counters and staged samples (8 < N=256 -> no frame)");

            // Validation mirrors the batch analyzer.
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new StftStreamer(1000, 64, WindowKind.Hann, Fs); },
                "streamer rejects a non-power-of-two window");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new StftStreamer(256, 0, WindowKind.Hann, Fs); },
                "streamer rejects hop = 0");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new StftStreamer(256, 64, WindowKind.Hann, 0); },
                "streamer rejects fs <= 0");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { new StftStreamer(256, 64, WindowKind.Hann, Fs).Feed(null, 0, 1); },
                "streamer rejects a null chunk");

            // --------------------------------------------------------------
            // CellDb — the marker readout mapping (mirror-verified semantics:
            // uniform cells [k*hop, (k+1)*hop) x [j*bw, (j+1)*bw); the
            // Nyquist bin is the last cell and stays readable).
            // --------------------------------------------------------------
            SelfTest.Check(StftAnalyzer.CellDb(batch, 0.0, 0.0) == batch.Db[0][0]
                && StftAnalyzer.CellDb(batch, 0.064, 0.0) == batch.Db[1][0],
                "CellDb: origin -> frame 0; t exactly at k*hop/fs -> frame k (cell boundary)");
            SelfTest.Check(StftAnalyzer.CellDb(batch, 0.0, 3.90625) == batch.Db[0][1],
                "CellDb: f exactly at a bin edge -> the NEXT bin (uniform-cell span)");
            SelfTest.Check(StftAnalyzer.CellDb(batch, 0.0, Fs / 2) == batch.Db[0][batch.Bins - 1]
                && StftAnalyzer.CellDb(batch, 0.0, batch.Bins * (Fs / N)) == null,
                "CellDb: the Nyquist bin stays readable; above the grid -> null");
            SelfTest.Check(StftAnalyzer.CellDb(batch, -0.001, 0.0) == null
                && StftAnalyzer.CellDb(batch, 0.0, -1.0) == null
                && StftAnalyzer.CellDb(batch, batch.FrameCount * batch.HopSeconds, 0.0) == null
                && StftAnalyzer.CellDb(batch, 0.0, double.NaN) == null,
                "CellDb: negative time/frequency, past the grid and NaN -> honest null");
            double? tone = StftAnalyzer.CellDb(batch, 0.5, 20 * (Fs / N));
            SelfTest.Check(tone != null && tone.Value > -4.6 && tone.Value < -4.3,
                "CellDb: the 20-bin tone reads 20*log10(0.6) = -4.44 dB at its cell (Hann, exact bin, A=0.6 — ENF's run confirmed the engine; the old expectation forgot the 0.6 amplitude)",
                tone == null ? "null" : tone.Value.ToString("F3", CultureInfo.InvariantCulture));
        }
    }

    // ====================================================================
    // Logic analyzer core (stage 6.1): captures, edge lists, per-lane
    // timing statistics, snap-to-edge and the decoder extension point.
    // Expectations verified by the independent Python mirror (mirror61)
    // BEFORE these tests were written.
    // ====================================================================
    internal static class LogicAnalyzerTests
    {
        public static void Run()
        {
            SelfTest.Section("Logic analyzer core (6.1)");

            // Crafted 16-sample stream, lane 0: 0×4, 1×2, 0×6, 1×3, 0×1.
            var words = new uint[16];
            for (int i = 4; i < 6; i++) words[i] = 1;
            for (int i = 12; i < 15; i++) words[i] = 1;
            const double Fs = 1000000.0;
            var capture = new LogicCapture(words, Fs, 10);

            // --------------------------------------------------------------
            // Edge list (mirror V1/V2).
            // --------------------------------------------------------------
            EdgeList edges = LogicAnalyzer.Edges(capture, 0);
            bool edgeOk = edges.Count == 4
                && edges.Indices[0] == 4 && edges.Rising[0]
                && edges.Indices[1] == 6 && !edges.Rising[1]
                && edges.Indices[2] == 12 && edges.Rising[2]
                && edges.Indices[3] == 15 && !edges.Rising[3];
            SelfTest.Check(edgeOk,
                "edge list: transitions at the FIRST sample of the new level, directions correct (mirror-exact 4/6/12/15)",
                "count " + edges.Count);

            EdgeList quiet = LogicAnalyzer.Edges(new LogicCapture(new uint[] { 1, 1, 1, 1 }, Fs, 10), 0);
            SelfTest.Check(quiet.Count == 0,
                "a constant lane never toggles; the capture's first sample is never an edge");
            EdgeList tiny = LogicAnalyzer.Edges(new LogicCapture(new uint[] { 0, 1, 1, 0, 0 }, Fs, 10), 0);
            SelfTest.Check(tiny.Count == 2 && tiny.Indices[0] == 1 && tiny.Rising[0]
                && tiny.Indices[1] == 3 && !tiny.Rising[1],
                "first sample excluded, later transitions exact (rising@1, falling@3)");

            // --------------------------------------------------------------
            // Per-lane statistics (mirror V3, all fields exact).
            // --------------------------------------------------------------
            LaneStats stats = LogicAnalyzer.Statistics(capture, 0);
            SelfTest.Check(stats.EdgeCount == 4 && stats.RisingCount == 2 && stats.FallingCount == 2
                && stats.HighFraction == 5.0 / 16.0
                && stats.MinHighSamples == 2 && stats.MaxHighSamples == 3
                && stats.MinLowSamples == 6 && stats.MaxLowSamples == 6
                && stats.MinPeriodSamples == 8 && stats.MaxPeriodSamples == 8
                && stats.FrequencyHz == 125000.0
                && stats.FirstEdgeSample == 4 && stats.LastEdgeSample == 15,
                "lane statistics: counts, high fraction 5/16, complete-pulse widths 2..3 high / 6 low, period 8, f = 125 kHz exactly (mirror-exact)",
                "f " + stats.FrequencyHz.ToString("F0", CultureInfo.InvariantCulture) + " Hz");

            LaneStats dc = LogicAnalyzer.Statistics(new LogicCapture(new uint[16], Fs, 10), 0);
            SelfTest.Check(dc.EdgeCount == 0 && dc.FrequencyHz == 0.0 && dc.MinHighSamples == null
                && dc.FirstEdgeSample == -1 && dc.HighFraction == 0.0,
                "a lane that never toggles: zero edges, zero frequency, null widths — nothing invented");
            var one = new uint[16];
            for (int i = 8; i < 16; i++) one[i] = 1;
            LaneStats single = LogicAnalyzer.Statistics(new LogicCapture(one, Fs, 10), 0);
            SelfTest.Check(single.RisingCount == 1 && single.FrequencyHz == 0.0
                && single.MinPeriodSamples == null && single.MinHighSamples == null,
                "a single rising edge: frequency 0 (needs a rising PAIR), widths null");

            // --------------------------------------------------------------
            // Snap-to-edge (mirror V6: nearest, ties -> the EARLIER edge).
            // --------------------------------------------------------------
            SelfTest.Check(LogicAnalyzer.SnapToEdge(edges, 0) == 4
                && LogicAnalyzer.SnapToEdge(edges, 5) == 4
                && LogicAnalyzer.SnapToEdge(edges, 7) == 6
                && LogicAnalyzer.SnapToEdge(edges, 13) == 12,
                "snap-to-edge: nearest edge wins");
            SelfTest.Check(LogicAnalyzer.SnapToEdge(new EdgeList(new long[] { 10, 20 }, new bool[] { true, false }), 15) == 10,
                "snap-to-edge tie resolves to the EARLIER edge (deterministic)");
            SelfTest.Check(LogicAnalyzer.SnapToEdge(quiet, 5) == -1,
                "snap-to-edge on an edgeless lane -> -1 (honest)");
            SelfTest.Check(LogicAnalyzer.SecondsBetween(capture, 6, 4) == 2e-6,
                "seconds between samples: |b-a|/fs exact");

            // --------------------------------------------------------------
            // Capture validation + Level accessor.
            // --------------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new LogicCapture(new uint[0], Fs, 10); },
                "capture rejects empty words");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new LogicCapture(words, 0.0, 10); },
                "capture rejects fs <= 0");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new LogicCapture(words, Fs, 17); },
                "capture rejects lane counts above the 16-line catalogue");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { LogicAnalyzer.Edges(capture, 10); },
                "edges rejects a lane outside the capture");
            SelfTest.Check(capture.SampleCount == 16 && capture.Level(0, 4) == 1 && capture.Level(0, 3) == 0
                && capture.Level(1, 4) == 0,
                "Level accessor: bit k = lane k");

            // --------------------------------------------------------------
            // Decoder extension point + the Activity decoder.
            // --------------------------------------------------------------
            var activity = new Enf.OcsFFT.Core.Signals.Decoders.ActivityDecoder();
            SelfTest.Check(activity.Name == "Activity" && activity.Pins.Length == 1
                && activity.Pins[0].Role == "focus" && !activity.Pins[0].Required,
                "ActivityDecoder: one OPTIONAL focus pin (role-based mapping)");

            Enf.OcsFFT.Core.Signals.Decoders.DecoderResult result = activity.Decode(capture, null);
            SelfTest.Check(result.Error == null && result.Rows.Count == 10,
                "decode with no config: one activity row per lane (10), no error",
                "rows " + result.Rows.Count);
            bool lane0Ok = result.Rows[0].Kind == "activity"
                && result.Rows[0].Text.Contains("4 edges")
                && result.Rows[0].Text.Contains("125000 Hz")
                && result.Annotations.Count > 0
                && result.Annotations[0].Lane == 0
                && result.Annotations[0].StartSeconds == 4e-6
                && result.Annotations[0].EndSeconds == 15e-6;
            SelfTest.Check(lane0Ok,
                "activity row D0: 4 edges + f = 125000 Hz; annotation spans first..last edge (mirror-exact 4..15 us)",
                result.Rows[0].Text);

            var focused = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            focused.MapPin("focus", 0);
            SelfTest.Check(activity.Decode(capture, focused).Rows.Count == 1,
                "focus pin mapped -> a single lane decoded");

            // The config accepts any CATALOGUE lane (0..9) — but a capture can
            // be NARROWER. Lane 9 on this 2-lane capture is outside it. (R60b:
            // the first version of this check mapped 9 against the full
            // 10-lane capture — inside — so lane 9 decoded normally and no
            // error came back: the engine was right, the scenario was not.)
            var narrow = new LogicCapture(words, Fs, 2);
            var badFocus = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            badFocus.MapPin("focus", 9);
            Enf.OcsFFT.Core.Signals.Decoders.DecoderResult bad = activity.Decode(narrow, badFocus);
            SelfTest.Check(bad.Error != null,
                "focus lane outside the capture -> DecoderResult.Error (decoders never throw for data)",
                bad.Error == null ? "no error — rows " + bad.Rows.Count : bad.Error);

            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { config.MapPin("x", 16); },
                "config rejects lane 16");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { config.SetOption(" ", "v"); },
                "config rejects a blank option key");
            SelfTest.Check(config.LaneOf("unmapped") == null && config.Option("baud", "9600") == "9600",
                "unmapped pin -> null; unset option -> the default");
        }
    }

    // =====================================================================
    // UART decoder (stage 6.2) — every expectation below was verified by
    // the Python mirror (mirror62) BEFORE the C# decoder existed. The
    // stream builder is the mirror's builder: bits -> samples via
    // floor(s / samplesPerBit); frame = idle-high, LOW start bit, LSB-first
    // data bits, optional parity, HIGH stop bit(s).
    // =====================================================================
    internal static class UartTests
    {
        public static void Run()
        {
            SelfTest.Section("UART decoder (6.2)");

            const double Fs = 1000000.0;
            var uart = new Enf.OcsFFT.Core.Signals.Decoders.UartDecoder();

            SelfTest.Check(uart.Name == "UART" && uart.Pins.Length == 2
                && uart.Pins[0].Role == "rx" && uart.Pins[0].Required
                && uart.Pins[1].Role == "tx" && !uart.Pins[1].Required,
                "UART pins: rx required, tx optional (role-based)");

            // ---- "Hi" at 100 kbaud (samples-per-bit = 10, integer) --------
            uint[] hi = BuildStream(StreamBits(new[] { 0x48, 0x69 }, 8, "none", 1, 3, 2), 100000.0, Fs);
            var capture = new LogicCapture(hi, Fs, 10);
            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            config.MapPin("rx", 0);
            config.SetOption("baud", "100000");
            Enf.OcsFFT.Core.Signals.Decoders.DecoderResult r = uart.Decode(capture, config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].Text == "0x48 'H'" && r.Rows[1].Text == "0x69 'i'",
                "UART 100 kbaud: 'Hi' -> two clean frames (LSB-first)",
                r.Error ?? ("rows " + r.Rows.Count));
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].StartSeconds == 30e-6 && r.Rows[0].EndSeconds == 130e-6
                && r.Rows[1].StartSeconds == 130e-6 && r.Rows[1].EndSeconds == 230e-6
                && r.Rows[0].Kind == "uart-rx",
                "frame timing mirror-exact: 30..130 us and 130..230 us (back-to-back)",
                r.Rows.Count > 0
                    ? "start " + r.Rows[0].StartSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "no rows");
            SelfTest.Check(r.Error == null && r.Annotations.Count == 2
                && r.Annotations[0].Lane == 0 && r.Annotations[0].Label == "0x48 'H'"
                && r.Annotations[0].StartSeconds == r.Rows[0].StartSeconds
                && r.Annotations[1].EndSeconds == r.Rows[1].EndSeconds,
                "annotations: one per frame on the rx lane, spans equal (inline view data)");

            // ---- default baud 9600: fractional samples-per-bit -------------
            uint[] slow = BuildStream(StreamBits(new[] { 0x55 }, 8, "none", 1, 3, 2), 9600.0, Fs);
            var slowConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            slowConfig.MapPin("rx", 0);   // NO baud option: the default must be 9600
            r = uart.Decode(new LogicCapture(slow, Fs, 10), slowConfig);
            SelfTest.Check(r.Error == null && r.Rows.Count == 1 && r.Rows[0].Text == "0x55 'U'",
                "default baud 9600: fractional samples-per-bit (104.17) centres correctly",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- 7 data bits ------------------------------------------------
            uint[] seven = BuildStream(StreamBits(new[] { 0x55 }, 7, "none", 1, 3, 2), 100000.0, Fs);
            var sevenConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            sevenConfig.MapPin("rx", 0);
            sevenConfig.SetOption("baud", "100000");
            sevenConfig.SetOption("data-bits", "7");
            r = uart.Decode(new LogicCapture(seven, Fs, 10), sevenConfig);
            SelfTest.Check(r.Error == null && r.Rows.Count == 1 && r.Rows[0].Text == "0x55 'U'"
                && r.Rows[0].EndSeconds == 120e-6,
                "7 data bits: value masked to 7 bits, 9-bit frame (30..120 us)",
                r.Error ?? (r.Rows.Count == 1
                    ? "end " + r.Rows[0].EndSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "rows " + r.Rows.Count));

            // ---- two stop bits -----------------------------------------------
            uint[] twoStop = BuildStream(StreamBits(new[] { 0x48 }, 8, "none", 2, 3, 2), 100000.0, Fs);
            var stopConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            stopConfig.MapPin("rx", 0);
            stopConfig.SetOption("baud", "100000");
            stopConfig.SetOption("stop-bits", "2");
            r = uart.Decode(new LogicCapture(twoStop, Fs, 10), stopConfig);
            SelfTest.Check(r.Error == null && r.Rows.Count == 1 && r.Rows[0].Text == "0x48 'H'"
                && r.Rows[0].EndSeconds == 140e-6,
                "two stop bits: 11-bit frame (30..140 us)",
                r.Error ?? (r.Rows.Count == 1
                    ? "end " + r.Rows[0].EndSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "rows " + r.Rows.Count));

            // ---- even parity, clean --------------------------------------------
            uint[] even = BuildStream(StreamBits(new[] { 0x41 }, 8, "even", 1, 3, 2), 100000.0, Fs);
            var evenConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            evenConfig.MapPin("rx", 0);
            evenConfig.SetOption("baud", "100000");
            evenConfig.SetOption("parity", "even");
            r = uart.Decode(new LogicCapture(even, Fs, 10), evenConfig);
            SelfTest.Check(r.Error == null && r.Rows.Count == 1
                && r.Rows[0].Text == "0x41 'A'" && r.Rows[0].EndSeconds == 140e-6,
                "even parity: 'A' (two ones) -> parity bit 0, clean 11-bit frame",
                r.Error ?? (r.Rows.Count == 1 ? r.Rows[0].Text : "rows " + r.Rows.Count));

            // ---- parity mismatch (built even, decoded odd) ----------------------
            var oddConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            oddConfig.MapPin("rx", 0);
            oddConfig.SetOption("baud", "100000");
            oddConfig.SetOption("parity", "odd");
            r = uart.Decode(new LogicCapture(even, Fs, 10), oddConfig);
            SelfTest.Check(r.Error == null && r.Rows.Count == 1
                && r.Rows[0].Text.Contains("parity error (want 1, got 0)"),
                "parity mismatch: flagged in the row text, decode continues",
                r.Error ?? (r.Rows.Count == 1 ? r.Rows[0].Text : "rows " + r.Rows.Count));

            // ---- framing error + resync ------------------------------------------
            var framing = new List<int>();
            for (int i = 0; i < 3; i++) framing.Add(1);
            framing.Add(0);                                   // start
            for (int k = 0; k < 8; k++) framing.Add((0x0B >> k) & 1);
            framing.Add(0);                                   // stop bit FORCED LOW
            framing.Add(1);                                   // one idle bit
            framing.Add(0);                                   // next frame's start
            for (int k = 0; k < 8; k++) framing.Add((0x48 >> k) & 1);
            framing.Add(1);                                   // stop
            framing.Add(1);
            framing.Add(1);                                   // idle tail
            uint[] fr = BuildStream(framing.ToArray(), 100000.0, Fs);
            r = uart.Decode(new LogicCapture(fr, Fs, 10), config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].Text.StartsWith("0x0B", StringComparison.Ordinal)
                && r.Rows[0].Text.Contains("framing error")
                && r.Rows[0].StartSeconds == 30e-6 && r.Rows[0].EndSeconds == 130e-6
                && r.Rows[1].Text == "0x48 'H'"
                && r.Rows[1].StartSeconds == 140e-6 && r.Rows[1].EndSeconds == 240e-6,
                "framing error (stop bit low): row flagged, next frame resyncs at 140 us",
                r.Error ?? (r.Rows.Count + " rows"));

            // ---- incomplete tail frame ---------------------------------------------
            uint[] full = BuildStream(StreamBits(new[] { 0x48, 0x69 }, 8, "none", 1, 3, 2), 100000.0, Fs);
            var chopped = new uint[170];                       // cuts mid second frame's data
            Array.Copy(full, chopped, 170);
            r = uart.Decode(new LogicCapture(chopped, Fs, 10), config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 1 && r.Rows[0].Text == "0x48 'H'",
                "a frame running off the capture end is never invented",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- baud above half the capture rate -------------------------------------
            var fastConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            fastConfig.MapPin("rx", 0);
            fastConfig.SetOption("baud", "600000");
            r = uart.Decode(capture, fastConfig);
            SelfTest.Check(r.Error != null && r.Error.Contains("at least 2 samples per bit")
                && r.Rows.Count == 0,
                "baud 600 k at 1 MS/s (spb 1.67) rejected: needs >= 2 samples per bit",
                r.Error ?? "no error");

            // ---- option errors never throw ----------------------------------------------
            var badBaud = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            badBaud.MapPin("rx", 0);
            badBaud.SetOption("baud", "abc");
            bool threw = false;
            r = null;
            try { r = uart.Decode(capture, badBaud); }
            catch (Exception) { threw = true; }
            SelfTest.Check(!threw && r != null && r.Error != null,
                "option errors are DecoderResult.Error, never a throw (baud 'abc')",
                threw ? "threw" : (r == null ? "null" : r.Error));

            var badBits = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            badBits.MapPin("rx", 0);
            badBits.SetOption("data-bits", "9");
            r = uart.Decode(capture, badBits);
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "data-bits outside 5..8 rejected",
                r.Error ?? "no error");

            // ---- rx unmapped ----------------------------------------------------------------
            r = uart.Decode(capture, new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig());
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "no rx pin mapped -> Error (config problem, not a throw)",
                r.Error ?? "no error");

            // ---- rx + tx on two lanes ---------------------------------------------------------
            var dual = new uint[hi.Length];
            for (int i = 0; i < hi.Length; i++) dual[i] = hi[i] | (hi[i] << 3);   // lane 3 mirrors lane 0
            var dualConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            dualConfig.MapPin("rx", 0);
            dualConfig.MapPin("tx", 3);
            dualConfig.SetOption("baud", "100000");
            r = uart.Decode(new LogicCapture(dual, Fs, 10), dualConfig);
            SelfTest.Check(r.Error == null && r.Rows.Count == 4
                && r.Rows[0].Kind == "uart-rx" && r.Rows[2].Kind == "uart-tx"
                && r.Annotations.Count == 4
                && r.Annotations[0].Lane == 0 && r.Annotations[2].Lane == 3,
                "rx + tx lanes decode independently (kinds + annotation lanes)",
                r.Error ?? ("rows " + r.Rows.Count));
        }

        /// <summary>Parity bit for a value: even -> ones%2, odd -> 1-ones%2.</summary>
        private static int ParityBitFor(int value, int dataBits, string parity)
        {
            int ones = 0;
            for (int k = 0; k < dataBits; k++)
            {
                if ((value & (1 << k)) != 0) ones++;
            }
            return parity == "even" ? ones % 2 : 1 - ones % 2;
        }

        /// <summary>Idle-high bit stream: idle prefix, frames, idle suffix.</summary>
        internal static int[] StreamBits(int[] frames, int dataBits, string parity, int stopBits,
            int idleBefore, int idleAfter)
        {
            var bits = new List<int>();
            for (int i = 0; i < idleBefore; i++) bits.Add(1);
            foreach (int frame in frames)
            {
                bits.Add(0);
                for (int k = 0; k < dataBits; k++) bits.Add((frame >> k) & 1);
                if (parity != "none") bits.Add(ParityBitFor(frame, dataBits, parity));
                for (int j = 0; j < stopBits; j++) bits.Add(1);
            }
            for (int i = 0; i < idleAfter; i++) bits.Add(1);
            return bits.ToArray();
        }

        /// <summary>Bits -> bus words: sample s carries bit floor(s / samplesPerBit).</summary>
        internal static uint[] BuildStream(int[] bits, double baud, double fs)
        {
            double spb = fs / baud;
            int total = (int)Math.Floor(bits.Length * spb);
            if (total < 1) total = 1;
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                int bit = (int)Math.Floor(s / spb);
                words[s] = (uint)(bit >= bits.Length ? 1 : bits[bit]);
            }
            return words;
        }
    }

    // =====================================================================
    // I2C decoder (stage 6.3) — every expectation below was verified by
    // the Python mirror (mirror63) BEFORE the C# decoder existed. The
    // vector builder is the mirror's builder: 100 kHz at 1 MS/s -> 10
    // samples per clock (5 low + 5 high), SCL/SDA pair per sample.
    // =====================================================================
    internal static class I2cTests
    {
        public static void Run()
        {
            SelfTest.Section("I2C decoder (6.3)");

            const double Fs = 1000000.0;
            var i2c = new Enf.OcsFFT.Core.Signals.Decoders.I2cDecoder();

            SelfTest.Check(i2c.Name == "I2C" && i2c.Pins.Length == 2
                && i2c.Pins[0].Role == "scl" && i2c.Pins[0].Required
                && i2c.Pins[1].Role == "sda" && i2c.Pins[1].Required,
                "I2C pins: scl + sda, both required (role-based)");

            // ---- two transactions: write to 0x50, then read back ----------
            uint[] bus = TwoTransactions(0, 1, true);
            var capture = new LogicCapture(bus, Fs, 10);
            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            config.MapPin("scl", 0);
            config.MapPin("sda", 1);
            Enf.OcsFFT.Core.Signals.Decoders.DecoderResult r = i2c.Decode(capture, config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 5,
                "write + read transactions -> 5 rows (addr + 2 data + addr + data)",
                r.Error ?? ("rows " + r.Rows.Count));
            SelfTest.Check(r.Error == null && r.Rows[0].Text == "0x50 W · ACK"
                && r.Rows[0].Kind == "i2c-addr" && r.Rows[3].Text == "0x50 R · ACK"
                && r.Rows[3].Kind == "i2c-addr",
                "address rows: 7-bit address + R/W (0x50 W / 0x50 R)",
                r.Error ?? r.Rows[0].Text);
            SelfTest.Check(r.Error == null && r.Rows[1].Text == "0x01 · ACK"
                && r.Rows[2].Text == "0x42 'B' · ACK" && r.Rows[4].Text == "0x7F · NACK"
                && r.Rows[1].Kind == "i2c-data",
                "data rows: hex (+printable char) with ACK/NACK, MSB-first",
                r.Error ?? r.Rows[2].Text);
            SelfTest.Check(r.Error == null && r.Rows[0].StartSeconds == 16e-6
                && r.Rows[0].EndSeconds == 97e-6,
                "address row timing mirror-exact: first clock rise .. ack rise + 1 (16..97 us)",
                r.Error ?? (r.Rows.Count > 0
                    ? r.Rows[0].StartSeconds.ToString("F6", CultureInfo.InvariantCulture)
                        + ".." + r.Rows[0].EndSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "no rows"));
            SelfTest.Check(r.Error == null && r.Annotations.Count == 5
                && r.Annotations[0].Lane == 1 && r.Annotations[0].Label == "0x50 W"
                && r.Annotations[2].Label == "0x42 'B'" && r.Annotations[4].Label == "0x7F"
                && r.Annotations[0].StartSeconds == r.Rows[0].StartSeconds
                && r.Annotations[4].EndSeconds == r.Rows[4].EndSeconds,
                "annotations: one per byte on the SDA lane, labels without the ack suffix",
                r.Error ?? ("count " + r.Annotations.Count));

            // ---- RESTART: W addr -> R addr without a stop -------------------
            uint[] restarted = RestartTransaction(0, 1);
            r = i2c.Decode(new LogicCapture(restarted, Fs, 10), config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 3
                && r.Rows[0].Text == "0x50 W · ACK"
                && r.Rows[1].Text == "0x50 R · ACK" && r.Rows[1].Kind == "i2c-addr"
                && r.Rows[2].Text == "0x7F · NACK",
                "RESTART mid-transaction: a second address phase without a stop",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- incomplete tail byte ---------------------------------------
            var chopped = new uint[231];   // 40 samples into the 0x42 byte's bits
            Array.Copy(bus, chopped, 231);
            r = i2c.Decode(new LogicCapture(chopped, Fs, 10), config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2 && r.Rows[1].Text == "0x01 · ACK",
                "a byte with fewer than 9 clocks at the capture end is never invented",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- missing final STOP -------------------------------------------
            uint[] noStop = TwoTransactions(0, 1, false);
            r = i2c.Decode(new LogicCapture(noStop, Fs, 10), config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 5 && r.Rows[4].Text == "0x7F · NACK",
                "no final STOP: the genuinely clocked bytes still decode",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- quiet bus ------------------------------------------------------
            r = i2c.Decode(new LogicCapture(ThreeHigh(), Fs, 10), config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 0,
                "a quiet idle bus -> zero rows, no error",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- pin problems (Error, never a throw) -----------------------------
            var sameLane = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            sameLane.MapPin("scl", 0);
            sameLane.MapPin("sda", 0);
            r = i2c.Decode(capture, sameLane);
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "SCL and SDA on the same lane -> Error",
                r.Error ?? "no error");

            r = i2c.Decode(capture, new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig());
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "no pins mapped -> Error (config problem, not a throw)",
                r.Error ?? "no error");

            var narrow = new LogicCapture(bus, Fs, 2);   // lanes 0..1 only
            var sdaOutside = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            sdaOutside.MapPin("scl", 0);
            sdaOutside.MapPin("sda", 5);                 // catalogue-legal, outside THIS capture
            r = i2c.Decode(narrow, sdaOutside);
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "a pin outside the capture's lanes -> Error (narrow capture, lane 5)",
                r.Error ?? "no error");

            // ---- non-adjacent lanes -------------------------------------------------
            uint[] spread = TwoTransactions(0, 5, true);
            var spreadConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            spreadConfig.MapPin("scl", 0);
            spreadConfig.MapPin("sda", 5);
            r = i2c.Decode(new LogicCapture(spread, Fs, 10), spreadConfig);
            SelfTest.Check(r.Error == null && r.Rows.Count == 5
                && r.Rows[0].Text == "0x50 W · ACK" && r.Annotations[0].Lane == 5,
                "SCL on D0 + SDA on D5 (non-adjacent lanes) decodes identically",
                r.Error ?? ("rows " + r.Rows.Count));
        }

        private static uint[] ThreeHigh()
        {
            var words = new uint[40];
            for (int i = 0; i < words.Length; i++) words[i] = 3u;   // both lines high
            return words;
        }

        /// <summary>Write 0x01 + 'B' to 0x50, then read 0x7F back (NACK on the last byte).</summary>
        internal static uint[] TwoTransactions(int sclLane, int sdaLane, bool finalStop)
        {
            var seq = new List<uint>();
            AppendIdle(seq, sclLane, sdaLane, 10);
            seq.Add(Word(sclLane, 1, sdaLane, 0));                   // START
            AppendByte(seq, sclLane, sdaLane, 0xA0);
            AppendBit(seq, sclLane, sdaLane, 0);                     // ACK
            AppendByte(seq, sclLane, sdaLane, 0x01);
            AppendBit(seq, sclLane, sdaLane, 0);                     // ACK
            AppendByte(seq, sclLane, sdaLane, 0x42);                 // 'B'
            AppendBit(seq, sclLane, sdaLane, 0);                     // ACK
            seq.Add(Word(sclLane, 1, sdaLane, 1));                   // STOP
            AppendIdle(seq, sclLane, sdaLane, 10);
            seq.Add(Word(sclLane, 1, sdaLane, 0));                   // START
            AppendByte(seq, sclLane, sdaLane, 0xA1);
            AppendBit(seq, sclLane, sdaLane, 0);                     // ACK
            AppendByte(seq, sclLane, sdaLane, 0x7F);
            AppendBit(seq, sclLane, sdaLane, 1);                     // NACK
            if (finalStop) seq.Add(Word(sclLane, 1, sdaLane, 1));    // STOP
            AppendIdle(seq, sclLane, sdaLane, 10);
            return seq.ToArray();
        }

        /// <summary>START, 0xA0 W ACK, RESTART, 0xA1 R ACK, 0x7F NACK, STOP.</summary>
        private static uint[] RestartTransaction(int sclLane, int sdaLane)
        {
            var seq = new List<uint>();
            AppendIdle(seq, sclLane, sdaLane, 10);
            seq.Add(Word(sclLane, 1, sdaLane, 0));                   // START
            AppendByte(seq, sclLane, sdaLane, 0xA0);
            AppendBit(seq, sclLane, sdaLane, 0);                     // ACK
            for (int i = 0; i < 5; i++) seq.Add(Word(sclLane, 0, sdaLane, 0));  // SCL low
            for (int i = 0; i < 2; i++) seq.Add(Word(sclLane, 1, sdaLane, 1));  // SDA released
            seq.Add(Word(sclLane, 1, sdaLane, 0));                   // RESTART (SDA falls)
            AppendByte(seq, sclLane, sdaLane, 0xA1);
            AppendBit(seq, sclLane, sdaLane, 0);                     // ACK
            AppendByte(seq, sclLane, sdaLane, 0x7F);
            AppendBit(seq, sclLane, sdaLane, 1);                     // NACK
            seq.Add(Word(sclLane, 1, sdaLane, 1));                   // STOP
            AppendIdle(seq, sclLane, sdaLane, 10);
            return seq.ToArray();
        }

        private static void AppendIdle(List<uint> seq, int sclLane, int sdaLane, int samples)
        {
            for (int i = 0; i < samples; i++) seq.Add(Word(sclLane, 1, sdaLane, 1));
        }

        private static void AppendBit(List<uint> seq, int sclLane, int sdaLane, int bit)
        {
            for (int i = 0; i < 5; i++) seq.Add(Word(sclLane, 0, sdaLane, bit));
            for (int i = 0; i < 5; i++) seq.Add(Word(sclLane, 1, sdaLane, bit));
        }

        private static void AppendByte(List<uint> seq, int sclLane, int sdaLane, int value)
        {
            for (int k = 7; k >= 0; k--) AppendBit(seq, sclLane, sdaLane, (value >> k) & 1);
        }

        private static uint Word(int sclLane, int scl, int sdaLane, int sda)
        {
            return (scl == 1 ? 1u << sclLane : 0u) | (sda == 1 ? 1u << sdaLane : 0u);
        }
    }

    // =====================================================================
    // SPI decoder (stage 6.4) — every expectation below was verified by
    // the Python mirror (mirror64) BEFORE the C# decoder existed. The
    // vector builder follows the physically correct drive rules: CPHA=0
    // data changes on TRAILING edges, CPHA=1 data on LEADING edges (the
    // clock then starts with the classic half-period offset).
    // =====================================================================
    internal static class SpiTests
    {
        public static void Run()
        {
            SelfTest.Section("SPI decoder (6.4)");

            const double Fs = 1000000.0;
            var spi = new Enf.OcsFFT.Core.Signals.Decoders.SpiDecoder();

            SelfTest.Check(spi.Name == "SPI" && spi.Pins.Length == 4
                && spi.Pins[0].Role == "sclk" && spi.Pins[0].Required
                && !spi.Pins[1].Required && !spi.Pins[2].Required && !spi.Pins[3].Required,
                "SPI pins: sclk required, mosi/miso/cs optional (role-based)");

            // ---- mode 0: 'E' 'N' out, 0x2A 0x2B in (full duplex) ----------
            uint[] wire = BuildSpiStream(new[] { 0x45, 0x4E }, new[] { 0x2A, 0x2B }, 0, 0);
            var capture = new LogicCapture(wire, Fs, 10);
            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            config.MapPin("sclk", 0);
            config.MapPin("mosi", 1);
            config.MapPin("miso", 2);
            config.MapPin("cs", 3);
            Enf.OcsFFT.Core.Signals.Decoders.DecoderResult r = spi.Decode(capture, config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 4,
                "mode 0: full-duplex frame -> 4 rows (2 mosi + 2 miso)",
                r.Error ?? ("rows " + r.Rows.Count));
            SelfTest.Check(r.Error == null && r.Rows[0].Text == "0x45 'E'"
                && r.Rows[0].Kind == "spi-mosi" && r.Rows[1].Text == "0x4E 'N'",
                "mosi rows: 'E' 'N', kind spi-mosi",
                r.Error ?? r.Rows[0].Text);
            SelfTest.Check(r.Error == null && r.Rows[2].Text == "0x2A '*'"
                && r.Rows[2].Kind == "spi-miso" && r.Rows[3].Text == "0x2B '+'",
                "miso rows: 0x2A '*' / 0x2B '+', kind spi-miso",
                r.Error ?? r.Rows[2].Text);
            SelfTest.Check(r.Error == null && r.Rows[0].StartSeconds == 15e-6
                && r.Rows[0].EndSeconds == 85e-6
                && r.Rows[1].StartSeconds == 95e-6 && r.Rows[1].EndSeconds == 165e-6,
                "byte timing mirror-exact: first..8th sampling edge (15..85 us, 95..165 us)",
                r.Error ?? (r.Rows.Count > 0
                    ? r.Rows[0].StartSeconds.ToString("F6", CultureInfo.InvariantCulture)
                        + ".." + r.Rows[0].EndSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "no rows"));
            SelfTest.Check(r.Error == null && r.Annotations.Count == 4
                && r.Annotations[0].Lane == 1 && r.Annotations[0].Label == "0x45"
                && r.Annotations[2].Lane == 2 && r.Annotations[2].Label == "0x2A"
                && r.Annotations[0].StartSeconds == r.Rows[0].StartSeconds
                && r.Annotations[3].EndSeconds == r.Rows[3].EndSeconds,
                "annotations: one per byte on the data lanes, hex labels",
                r.Error ?? ("count " + r.Annotations.Count));

            // ---- the other three modes --------------------------------------
            uint[] w1 = BuildSpiStream(new[] { 0x45, 0x4E }, null, 0, 1);
            var mode1 = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            mode1.MapPin("sclk", 0);
            mode1.MapPin("mosi", 1);
            mode1.MapPin("cs", 3);
            mode1.SetOption("cpha", "1");
            r = spi.Decode(new LogicCapture(w1, Fs, 10), mode1);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].Text == "0x45 'E'" && r.Rows[1].Text == "0x4E 'N'",
                "mode 1 (cpol 0/cpha 1): data driven on leading edges decodes",
                r.Error ?? ("rows " + r.Rows.Count));

            uint[] w2 = BuildSpiStream(new[] { 0x45, 0x4E }, null, 1, 0);
            var mode2 = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            mode2.MapPin("sclk", 0);
            mode2.MapPin("mosi", 1);
            mode2.MapPin("cs", 3);
            mode2.SetOption("cpol", "1");
            r = spi.Decode(new LogicCapture(w2, Fs, 10), mode2);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].Text == "0x45 'E'" && r.Rows[1].Text == "0x4E 'N'",
                "mode 2 (cpol 1/cpha 0): leading = falling edges decodes",
                r.Error ?? ("rows " + r.Rows.Count));

            uint[] w3 = BuildSpiStream(new[] { 0x45, 0x4E }, null, 1, 1);
            var mode3 = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            mode3.MapPin("sclk", 0);
            mode3.MapPin("mosi", 1);
            mode3.MapPin("cs", 3);
            mode3.SetOption("cpol", "1");
            mode3.SetOption("cpha", "1");
            r = spi.Decode(new LogicCapture(w3, Fs, 10), mode3);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].Text == "0x45 'E'" && r.Rows[1].Text == "0x4E 'N'",
                "mode 3 (cpol 1/cpha 1): decodes",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- phase matters: mode-0 wire decoded with cpha=1 -------------
            var wrongPhase = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            wrongPhase.MapPin("sclk", 0);
            wrongPhase.MapPin("mosi", 1);
            wrongPhase.MapPin("cs", 3);
            wrongPhase.SetOption("cpha", "1");
            r = spi.Decode(capture, wrongPhase);
            SelfTest.Check(r.Error == null && r.Rows.Count > 0 && r.Rows[0].Text != "0x45 'E'",
                "phase matters: mode-0 wire decoded with cpha=1 -> different data",
                r.Error ?? (r.Rows.Count > 0 ? r.Rows[0].Text : "no rows"));

            // ---- lsb-first ----------------------------------------------------
            var lsb = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            lsb.MapPin("sclk", 0);
            lsb.MapPin("mosi", 1);
            lsb.MapPin("cs", 3);
            lsb.SetOption("bit-order", "lsb");
            r = spi.Decode(capture, lsb);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].Text.StartsWith("0xA2", StringComparison.Ordinal),
                "lsb-first: bit-reversed value (0x45 -> 0xA2)",
                r.Error ?? (r.Rows.Count > 0 ? r.Rows[0].Text : "no rows"));

            // ---- CS gating ------------------------------------------------------
            uint[] gated = BuildSpiStream(new[] { 0x45 }, null, 0, 0);
            for (int i = 60; i < gated.Length; i++) gated[i] |= 1u << 3;   // CS high mid-byte
            r = spi.Decode(new LogicCapture(gated, Fs, 10), config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 0,
                "CS high mid-byte: the partial byte is never invented",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- no CS pin: continuous grouping ----------------------------------
            var noCs = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            noCs.MapPin("sclk", 0);
            noCs.MapPin("mosi", 1);
            r = spi.Decode(capture, noCs);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].Text == "0x45 'E'",
                "no cs mapped: bytes group continuously",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- incomplete tail ---------------------------------------------------
            // Full-duplex config (the same 4 pins as above): BOTH lanes'
            // first bytes are complete at the chop, so two rows is the
            // honest result. (R63a: the first version expected 1 row — it
            // had drifted from the mirror's mosi-only scenario while using
            // the full config; the engine was right all along.)
            uint[] tail = new uint[130];
            Array.Copy(wire, tail, 130);   // chop mid second byte
            r = spi.Decode(new LogicCapture(tail, Fs, 10), config);
            SelfTest.Check(r.Error == null && r.Rows.Count == 2
                && r.Rows[0].Text == "0x45 'E'" && r.Rows[0].Kind == "spi-mosi"
                && r.Rows[1].Text == "0x2A '*'" && r.Rows[1].Kind == "spi-miso",
                "capture ends mid-byte: only complete bytes decode (per lane)",
                r.Error ?? ("rows " + r.Rows.Count));

            // ---- pin problems (Error, never a throw) ---------------------------------
            r = spi.Decode(capture, new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig());
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "sclk unmapped -> Error",
                r.Error ?? "no error");

            var noData = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            noData.MapPin("sclk", 0);
            noData.MapPin("cs", 3);
            r = spi.Decode(capture, noData);
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "neither mosi nor miso mapped -> Error",
                r.Error ?? "no error");

            var sameLane = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            sameLane.MapPin("sclk", 0);
            sameLane.MapPin("mosi", 0);
            r = spi.Decode(capture, sameLane);
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "two pins on the same lane -> Error",
                r.Error ?? "no error");

            var narrow = new LogicCapture(wire, Fs, 2);   // lanes 0..1 only
            var csOutside = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            csOutside.MapPin("sclk", 0);
            csOutside.MapPin("mosi", 1);
            csOutside.MapPin("cs", 5);                    // catalogue-legal, outside THIS capture
            r = spi.Decode(narrow, csOutside);
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "a pin outside the capture's lanes -> Error (narrow capture, lane 5)",
                r.Error ?? "no error");

            // ---- option problems --------------------------------------------------------
            var badCpol = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            badCpol.MapPin("sclk", 0);
            badCpol.MapPin("mosi", 1);
            badCpol.SetOption("cpol", "2");
            r = spi.Decode(capture, badCpol);
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "cpol must be 0 or 1 -> Error",
                r.Error ?? "no error");

            var badOrder = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            badOrder.MapPin("sclk", 0);
            badOrder.MapPin("mosi", 1);
            badOrder.SetOption("bit-order", "xyz");
            r = spi.Decode(capture, badOrder);
            SelfTest.Check(r.Error != null && r.Rows.Count == 0,
                "bit-order must be msb or lsb -> Error",
                r.Error ?? "no error");
        }

        /// <summary>
        /// One CS-low SPI frame (100 kHz at 1 MS/s = 10 samples per clock).
        /// Clock: CPHA=0 toggles right after CS assert; CPHA=1 starts with
        /// the classic half period at the idle level. Data: CPHA=0 changes
        /// on trailing edges, CPHA=1 on leading edges (the drive rules).
        /// </summary>
        private static uint[] BuildSpiStream(int[] mosiBytes, int[] misoBytes, int cpol, int cpha)
        {
            int nb = Math.Max(mosiBytes == null ? 0 : mosiBytes.Length,
                misoBytes == null ? 0 : misoBytes.Length);
            var clock = new List<int>();
            if (cpha == 1)
            {
                for (int i = 0; i < 5; i++) clock.Add(cpol);
            }
            int active = 1 - cpol;
            for (int m = 0; m < 8 * nb; m++)
            {
                for (int i = 0; i < 5; i++) clock.Add(active);
                for (int i = 0; i < 5; i++) clock.Add(1 - active);
            }

            const int idle = 10, gap = 5, tail = 10;
            int lo0 = idle + gap;
            int lo1 = lo0 + clock.Count;
            int total = lo1 + gap + tail;
            var words = new uint[total];
            for (int i = 0; i < total; i++)
            {
                words[i] = (1u << 1) | (1u << 2) | (1u << 3);   // mosi/miso high, cs high
                if (cpol == 1) words[i] |= 1u;                  // sclk idle level
            }
            for (int i = lo0; i < lo1; i++)
            {
                words[i] = (1u << 1) | (1u << 2);               // cs LOW, data idle high
                if (clock[i - lo0] == 1) words[i] |= 1u;        // sclk
            }

            // Edges inside the window (the boundary sample lo0 counts: the
            // gap sat at the idle level).
            var leading = new List<int>();
            var trailing = new List<int>();
            for (int i = lo0; i < lo1; i++)
            {
                int prev = i == lo0 ? cpol : Bit(words[i - 1]);
                int cur = Bit(words[i]);
                if (prev == cur) continue;
                if (cur == 1 - cpol) leading.Add(i); else trailing.Add(i);
            }

            for (int lane = 0; lane < 2; lane++)
            {
                int[] bytes_ = lane == 0 ? mosiBytes : misoBytes;
                if (bytes_ == null) continue;
                int laneBit = lane == 0 ? 1 : 2;
                for (int b = 0; b < bytes_.Length; b++)
                {
                    for (int k = 0; k < 8; k++)
                    {
                        int m = 8 * b + k;
                        int bit = (bytes_[b] >> (7 - k)) & 1;
                        int a = cpha == 0
                            ? (m == 0 ? lo0 : trailing[m - 1])
                            : leading[m];
                        int z = cpha == 0
                            ? (m < 8 * nb - 1 ? trailing[m] : lo1)
                            : (m < 8 * nb - 1 ? leading[m + 1] : lo1);
                        for (int i = a; i < z; i++)
                        {
                            if (bit == 1) words[i] |= 1u << laneBit;
                            else words[i] &= ~(1u << laneBit);
                        }
                    }
                }
            }
            return words;
        }

        private static int Bit(uint word)
        {
            return (int)(word & 1u);
        }
    }

    // =====================================================================
    // Pattern trigger (stage 6.5) — every expectation below was verified by
    // the Python mirror (mirror65) BEFORE the C# existed. Qualifiers:
    // X (ignore), 0, 1, ↑ (rising), ↓ (falling); a match needs EVERY
    // qualified lane to hold at the SAME sample; edge qualifiers never
    // match at the capture's first sample (the 6.1 edge rule).
    // =====================================================================
    internal static class LogicTriggerTests
    {
        public static void Run()
        {
            SelfTest.Section("Pattern trigger (6.5)");

            const double Fs = 1000000.0;

            // Streams (mirror65's A..E):
            // A: D0 high from 5, D1 always low.   B: D0 high from 0 forever.
            // C: D0 high 0..5, low from 6.        D: D1 rises at 7, D2 high 6..9.
            // E: D0 high 3..6, D1 high 8..12 (disjoint).
            var a = new uint[16];
            for (int i = 5; i < 16; i++) a[i] |= 1u;
            var b = new uint[16];
            for (int i = 0; i < 16; i++) b[i] |= 1u;
            var c = new uint[16];
            for (int i = 0; i < 6; i++) c[i] |= 1u;
            var d = new uint[16];
            for (int i = 7; i < 16; i++) d[i] |= 2u;
            for (int i = 6; i < 10; i++) d[i] |= 4u;
            var e = new uint[16];
            for (int i = 3; i < 7; i++) e[i] |= 1u;
            for (int i = 8; i < 13; i++) e[i] |= 2u;

            var captureA = new LogicCapture(a, Fs, 10);

            // ---- pattern object ------------------------------------------
            var pattern = new LogicPattern();
            SelfTest.Check(pattern.IsEmpty && pattern.QualifierOf(3) == LogicQualifier.Ignore,
                "pattern defaults: all X, empty");
            pattern.SetLane(3, LogicQualifier.High);
            pattern.SetLane(5, LogicQualifier.Rising);
            SelfTest.Check(!pattern.IsEmpty && pattern.QualifierOf(3) == LogicQualifier.High
                && pattern.QualifierOf(5) == LogicQualifier.Rising
                && pattern.QualifierOf(0) == LogicQualifier.Ignore,
                "SetLane + QualifierOf read back, other lanes still X");
            pattern.SetLane(3, LogicQualifier.Low);
            SelfTest.Check(pattern.QualifierOf(3) == LogicQualifier.Low,
                "SetLane overwrites");

            // ---- validation ------------------------------------------------
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new LogicPattern().SetLane(-1, LogicQualifier.High); },
                "SetLane rejects lane -1");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new LogicPattern().SetLane(16, LogicQualifier.High); },
                "SetLane rejects lane 16");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { LogicTrigger.Find(captureA, new LogicPattern(), 0); },
                "an all-X pattern is not a condition -> ArgumentException");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate
                {
                    var p = new LogicPattern();
                    p.SetLane(0, LogicQualifier.High);
                    LogicTrigger.Find(captureA, p, -1);
                },
                "Find rejects from < 0");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { LogicTrigger.Find(null, new LogicPattern(), 0); },
                "Find rejects a null capture");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate
                {
                    var p = new LogicPattern();
                    p.SetLane(0, LogicQualifier.High);
                    LogicTrigger.Find(captureA, null, 0);
                },
                "Find rejects a null pattern");

            // ---- level patterns ---------------------------------------------
            var level = new LogicPattern();
            level.SetLane(0, LogicQualifier.High);
            level.SetLane(1, LogicQualifier.Low);
            SelfTest.Check(LogicTrigger.Find(captureA, level, 0) == 5,
                "level pattern D0=1 & D1=0 -> first match at 5");
            var onlyD0 = new LogicPattern();
            onlyD0.SetLane(0, LogicQualifier.High);
            SelfTest.Check(LogicTrigger.Find(captureA, onlyD0, 0) == 5,
                "don't-care lanes are ignored (D0=1 only -> 5)");
            SelfTest.Check(LogicTrigger.Find(new LogicCapture(b, Fs, 10), onlyD0, 0) == 0,
                "a level pattern may match at sample 0");

            // ---- edge patterns ------------------------------------------------
            var rising = new LogicPattern();
            rising.SetLane(0, LogicQualifier.Rising);
            SelfTest.Check(LogicTrigger.Find(captureA, rising, 0) == 5,
                "D0 rising -> 5");
            SelfTest.Check(LogicTrigger.Find(new LogicCapture(b, Fs, 10), rising, 0) == -1,
                "the capture's first sample is never an edge (stream starting high -> -1)");
            var falling = new LogicPattern();
            falling.SetLane(0, LogicQualifier.Falling);
            SelfTest.Check(LogicTrigger.Find(new LogicCapture(c, Fs, 10), falling, 0) == 6,
                "D0 falling -> 6");

            // ---- combined edge + level -------------------------------------------
            var combo = new LogicPattern();
            combo.SetLane(1, LogicQualifier.Rising);
            combo.SetLane(2, LogicQualifier.High);
            SelfTest.Check(LogicTrigger.Find(new LogicCapture(d, Fs, 10), combo, 0) == 7,
                "D1 rising & D2 high -> 7 (all qualifiers at the SAME sample)");

            // ---- search control ------------------------------------------------------
            SelfTest.Check(LogicTrigger.Find(captureA, onlyD0, 6) == 6,
                "from skips earlier matches (from=6 -> 6)");
            var d9 = new LogicPattern();
            d9.SetLane(9, LogicQualifier.High);
            SelfTest.Check(LogicTrigger.Find(captureA, d9, 0) == -1,
                "pattern that never holds -> -1 (nothing invented)");
            var and = new LogicPattern();
            and.SetLane(0, LogicQualifier.High);
            and.SetLane(1, LogicQualifier.High);
            SelfTest.Check(LogicTrigger.Find(new LogicCapture(e, Fs, 10), and, 0) == -1,
                "disjoint high ranges: the AND never holds -> -1");
            SelfTest.Check(LogicTrigger.Find(captureA, onlyD0, 16) == -1,
                "from beyond the capture -> -1 (honest)");

            // ---- qualifier outside the capture ----------------------------------------
            var outside = new LogicPattern();
            outside.SetLane(5, LogicQualifier.High);
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { LogicTrigger.Find(new LogicCapture(a, Fs, 2), outside, 0); },
                "a qualifier on a lane the capture does not carry -> config error, never silently ignored");
        }
    }

    // =====================================================================
    // UX foundation (stage 7.0) — every expectation below was verified by
    // the Python mirror (mirror70) BEFORE the C# existed. KnobLadder walks
    // the scope's 1-2-5 decades; KnobValue adds coarse/fine stepping with
    // clamped extremes; KnobFormat renders engineering readouts; ZoomMath
    // is the toolbar's centre-preserving zoom; DetachModel is the
    // docked/floating state machine.
    // =====================================================================
    internal static class UxFoundationTests
    {
        public static void Run()
        {
            SelfTest.Section("UX foundation (7.0)");

            // ---- ladder construction --------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new KnobLadder(new[] { 1.0 }); },
                "a ladder with fewer than two rungs is rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new KnobLadder(new[] { 1.0, 5.0, 2.0 }); },
                "a non-ascending ladder is rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new KnobLadder(new[] { 0.0, 1.0 }); },
                "a non-positive rung is rejected");

            // ---- the 1-2-5 sequence factory ---------------------------------
            KnobLadder timebase = KnobLadder.FromSequence125(1e-6, 1.0);
            SelfTest.Check(timebase.Count == 19 && timebase.ValueAt(0) == 1e-6
                && timebase.ValueAt(1) == 2e-6 && timebase.ValueAt(2) == 5e-6
                && timebase.ValueAt(18) == 1.0,
                "1-2-5 ladder from 1 us to 1 s: 19 rungs, exact ends (the scope timebase)");
            SelfTest.Check(KnobLadder.FromSequence125(1e-3, 5e-3).Count == 3,
                "1-2-5 ladder from 1 ms to 5 ms: exactly 3 rungs");

            // ---- nearest rung lookups ----------------------------------------
            SelfTest.Check(timebase.NearestIndex(2e-6) == 1 && timebase.NearestIndex(3e-6) == 1
                && timebase.NearestIndex(3.5e-6) == 1 && timebase.NearestIndex(3.6e-6) == 2,
                "nearest index: rung, midpoint, TRUE tie keeps the earlier rung");
            SelfTest.Check(timebase.NearestAbove(2e-6) == 5e-6 && timebase.NearestAbove(1.0) == 1.0
                && timebase.NearestAbove(1.5) == 1.0,
                "nearest above is strictly greater; the top rung at the maximum");
            SelfTest.Check(timebase.NearestBelow(2e-6) == 1e-6 && timebase.NearestBelow(1e-6) == 1e-6,
                "nearest below is strictly less; the bottom rung at the minimum");

            // ---- knob value: coarse / fine / clamps ----------------------------
            var knob = new KnobValue(timebase, 2e-6);
            SelfTest.Check(knob.Value == 2e-6
                && new KnobValue(timebase, 99.0).Value == 1.0
                && new KnobValue(timebase, 0.0).Value == 1e-6,
                "initial value kept; out-of-range initials clamp into the ladder");
            knob.CoarseUp();
            SelfTest.Check(knob.Value == 5e-6, "coarse up: 2 us -> 5 us");
            knob.CoarseDown();
            knob.CoarseDown();
            SelfTest.Check(knob.Value == 1e-6, "coarse down: 5 us -> 2 us -> 1 us");
            knob.CoarseDown();
            SelfTest.Check(knob.Value == 1e-6 && knob.AtMinimum,
                "at the minimum the coarse down is a no-op (a bench knob never wraps)");
            knob.SetValue(1.0);
            knob.CoarseUp();
            SelfTest.Check(knob.Value == 1.0 && knob.AtMaximum,
                "at the maximum the coarse up is a no-op");

            var fine = new KnobValue(timebase, 1e-6);
            fine.FineUp();
            SelfTest.Check(Math.Abs(fine.Value - 1.1e-6) < 1e-15,
                "fine up from a rung: a tenth of the local span (1 -> 1.1 us)");
            for (int i = 0; i < 9; i++) fine.FineUp();
            SelfTest.Check(fine.Value > 1.99e-6 && fine.Value <= 2e-6,
                "ten fine ups land on the next rung (float-exact within epsilon)");
            var fineDown = new KnobValue(timebase, 2e-6);
            fineDown.FineDown();
            SelfTest.Check(Math.Abs(fineDown.Value - 1.6e-6) < 1e-15,
                "fine down from a rung: a tenth of the span below (2 -> 1.6 us)");
            fineDown.SetValue(double.NaN);
            SelfTest.Check(fineDown.Value == 1.6e-6,
                "non-finite input to SetValue is ignored");

            // ---- engineering formatting ------------------------------------------
            SelfTest.Check(KnobFormat.Engineering(2e-4, "s") == "200 µs",
                "readout format: 200 µs");
            SelfTest.Check(KnobFormat.Engineering(1e-6, "s") == "1 µs",
                "readout format: 1 µs");
            SelfTest.Check(KnobFormat.Engineering(0.05, "V") == "50 mV",
                "readout format: 50 mV");
            SelfTest.Check(KnobFormat.Engineering(2.5e6, "Hz") == "2.5 MHz",
                "readout format: 2.5 MHz");
            SelfTest.Check(KnobFormat.Engineering(0.0, "V") == "0 V",
                "readout format: zero");
            SelfTest.Check(KnobFormat.Engineering(1.234e3, "Hz") == "1.234 kHz",
                "readout format: 1.234 kHz");

            // ---- zoom math ----------------------------------------------------------
            double nMin, nMax;
            ZoomMath.ZoomRange(0.0, 10.0, 0.8, out nMin, out nMax);
            SelfTest.Check(nMin == 1.0 && nMax == 9.0,
                "zoom in: centre kept, span x 0.8 (0..10 -> 1..9)");
            ZoomMath.ZoomRange(-4.0, 4.0, 1.25, out nMin, out nMax);
            SelfTest.Check(nMin == -5.0 && nMax == 5.0,
                "zoom out: span x 1.25 (-4..4 -> -5..5)");
            ZoomMath.ZoomRange(5.0, 5.0, 0.8, out nMin, out nMax);
            bool degenerate = nMin == 5.0 && nMax == 5.0;
            ZoomMath.ZoomRange(5.0, 1.0, 0.8, out nMin, out nMax);
            bool inverted = nMin == 5.0 && nMax == 1.0;
            ZoomMath.ZoomRange(0.0, 10.0, 0.0, out nMin, out nMax);
            bool badFactor = nMin == 0.0 && nMax == 10.0;
            SelfTest.Check(degenerate && inverted && badFactor,
                "degenerate, inverted and non-positive factors are honest no-ops");

            // ---- detach state machine -------------------------------------------------
            var detach = new DetachModel();
            detach.Detach();
            detach.Detach();
            SelfTest.Check(detach.IsFloating && detach.DetachCount == 1,
                "detach once; a second request while floating is ignored");
            detach.Dock();
            detach.Dock();
            SelfTest.Check(detach.IsDocked && detach.DockCount == 1,
                "dock once; a second request while docked is ignored");
        }
    }

    // =====================================================================
    // R66: the navigation model — every zoom/pan gesture on the scope
    // charts (analog + digital) goes through this. A navigable REGION
    // [base, base+span] (the captured/retained data) and a WINDOW
    // [offset, offset+width]. FOLLOWING = live tracking; zoom/pan/jump
    // break it; Follow() restores it. All expectations were verified by
    // the Python mirror (mirror71) BEFORE the C# existed.
    // =====================================================================
    internal static class NavigationModelTests
    {
        public static void Run()
        {
            SelfTest.Section("Navigation model (R66)");

            // ---- follow / region ---------------------------------------
            var m = new NavigationModel();
            SelfTest.Check(m.Following && m.Base == 0 && m.Span == 0 && m.Width == 0,
                "initial: following, empty region/window");
            m.SetRegion(0.0, 10.0);
            SelfTest.Check(m.Following && m.Offset == 0 && m.WindowMax == 10,
                "set_region while following -> window = region (0..10)");
            m.SetRegion(0.0, 20.0);
            SelfTest.Check(m.Offset == 0 && m.WindowMax == 20,
                "region grows while following -> window 0..20");

            // ---- zoom --------------------------------------------------
            var m2 = new NavigationModel();
            m2.SetRegion(0.0, 20.0);
            m2.Zoom(0.25);
            SelfTest.Check(!m2.Following && m2.Offset == 7.5 && m2.WindowMax == 12.5,
                "zoom(0.25) centre: 0..20 -> 7.5..12.5, following broken");
            var m3 = new NavigationModel();
            m3.SetRegion(0.0, 20.0);
            m3.Zoom(0.25, 15.0);
            SelfTest.Check(m3.Offset == 12.5 && m3.WindowMax == 17.5,
                "zoom(0.25, focus=15): window 12.5..17.5 (focus kept centred)");
            var m4 = new NavigationModel();
            m4.SetRegion(0.0, 20.0);
            m4.Zoom(0.25, 1.0);
            SelfTest.Check(m4.Offset == 0 && m4.WindowMax == 5,
                "zoom focus=1 (would cross base): window clamped to 0..5");
            var m5 = new NavigationModel(1e-3);
            m5.SetRegion(0.0, 1.0);
            for (int i = 0; i < 60; i++) m5.Zoom(0.1);
            SelfTest.Check(Math.Abs(m5.Width - 1e-3) <= 1e-12,
                "deep zoom stops at min_width (1e-3)");
            var m6 = new NavigationModel();
            m6.SetRegion(0.0, 20.0);
            m6.Zoom(0.25);
            m6.Zoom(8.0);
            SelfTest.Check(!m6.Following && m6.Offset == 0 && m6.WindowMax == 20,
                "zoom out past the region: window 0..20, following stays broken");
            var m7 = new NavigationModel();
            m7.SetRegion(0.0, 20.0);
            m7.Zoom(0.25);
            double beforeMin = m7.Offset, beforeMax = m7.WindowMax;
            m7.Zoom(0.0);
            m7.Zoom(-2.0);
            m7.Zoom(double.NaN);
            SelfTest.Check(m7.Offset == beforeMin && m7.WindowMax == beforeMax,
                "factor <= 0 / NaN: no-op");

            // ---- pan / jump ---------------------------------------------
            var m8 = new NavigationModel();
            m8.SetRegion(0.0, 20.0);
            m8.Zoom(0.25);
            m8.Pan(0.5);
            SelfTest.Check(m8.Offset == 10 && m8.WindowMax == 15,
                "pan(+0.5 widths): 7.5..12.5 -> 10..15");
            m8.Pan(10.0);
            SelfTest.Check(m8.Offset == 15 && m8.WindowMax == 20,
                "pan past the end clamps at 15..20");
            m8.Pan(-100.0);
            SelfTest.Check(m8.Offset == 0 && m8.WindowMax == 5,
                "pan past the start clamps at 0..5");
            var m9 = new NavigationModel();
            m9.SetRegion(0.0, 20.0);
            m9.Zoom(0.25);
            m9.PanTo(17.0);
            SelfTest.Check(m9.Offset == 15 && m9.WindowMax == 20,
                "pan_to(17) clamps to 15..20");

            // ---- region zoom ---------------------------------------------
            var m10 = new NavigationModel();
            m10.SetRegion(0.0, 20.0);
            m10.ZoomTo(3.0, 8.0);
            SelfTest.Check(m10.Offset == 3 && m10.WindowMax == 8,
                "zoom_to(3,8) -> 3..8");
            var m11 = new NavigationModel();
            m11.SetRegion(0.0, 20.0);
            m11.ZoomTo(-2.0, 4.0);
            SelfTest.Check(m11.Offset == 0 && m11.WindowMax == 4,
                "zoom_to(-2,4) clamps to 0..4");
            var m12 = new NavigationModel(1e-3);
            m12.SetRegion(0.0, 20.0);
            m12.ZoomTo(3.0, 3.000001);
            SelfTest.Check(Math.Abs(m12.Offset - 3.0) <= 1e-6 && Math.Abs(m12.Width - 1e-3) <= 1e-6,
                "zoom_to tiny enforces min_width 1e-3 at the focus");
            var m13 = new NavigationModel();
            m13.SetRegion(0.0, 20.0);
            m13.ZoomTo(8.0, 3.0);
            SelfTest.Check(m13.Offset == 0 && m13.WindowMax == 20,
                "zoom_to(8,3) inverted: no-op (still 0..20)");
            var m14 = new NavigationModel();
            m14.SetRegion(0.0, 20.0);
            m14.Zoom(0.25);
            m14.JumpStart();
            SelfTest.Check(m14.Offset == 0 && m14.WindowMax == 5,
                "jump_start -> 0..5");
            m14.JumpEnd();
            SelfTest.Check(m14.Offset == 15 && m14.WindowMax == 20,
                "jump_end -> 15..20");

            // ---- follow restore / region changes ---------------------------
            var m15 = new NavigationModel();
            m15.SetRegion(0.0, 20.0);
            m15.Zoom(0.25);
            m15.SetRegion(0.0, 30.0);
            m15.Follow();
            SelfTest.Check(m15.Following && m15.Offset == 0 && m15.WindowMax == 30,
                "follow() -> window 0..30, following again");
            var m16 = new NavigationModel();
            m16.SetRegion(0.0, 20.0);
            m16.Zoom(0.25);
            m16.SetRegion(0.0, 30.0);
            SelfTest.Check(m16.Offset == 7.5 && m16.WindowMax == 12.5,
                "region grows while zoomed: window stays 7.5..12.5");
            var m17 = new NavigationModel();
            m17.SetRegion(0.0, 20.0);
            m17.Zoom(0.25);
            m17.SetRegion(0.0, 8.0);
            SelfTest.Check(m17.Offset == 3 && m17.WindowMax == 8,
                "region shrinks to 0..8: window shifts to 3..8");
            var m18 = new NavigationModel();
            m18.SetRegion(0.0, 20.0);
            m18.Zoom(0.5);
            m18.SetRegion(0.0, 4.0);
            SelfTest.Check(m18.Offset == 0 && m18.WindowMax == 4,
                "region shrinks below the window: window 0..4");

            // ---- non-zero base ---------------------------------------------
            var m19 = new NavigationModel();
            m19.SetRegion(5.0, 10.0);
            SelfTest.Check(m19.Offset == 5 && m19.WindowMax == 15,
                "base=5 span=10 while following: window 5..15");
            m19.JumpStart();
            m19.Zoom(0.5);
            SelfTest.Check(m19.Offset >= 5 && Math.Abs(m19.Width - 5.0) <= 1e-12,
                "zoom on base-5 region clamps to >= 5");
            m19.JumpEnd();
            SelfTest.Check(m19.Offset == 10 && m19.WindowMax == 15,
                "jump_end on base-5 region: 10..15");

            // ---- external axis view -----------------------------------------
            var m20 = new NavigationModel();
            m20.SetRegion(0.0, 20.0);
            m20.ViewFromAxis(12.0, 17.0);
            SelfTest.Check(!m20.Following && m20.Offset == 12 && m20.WindowMax == 17,
                "view_from_axis(12,17): window 12..17, following broken");
            var m21 = new NavigationModel();
            m21.SetRegion(0.0, 20.0);
            m21.ViewFromAxis(-30.0, 50.0);
            SelfTest.Check(m21.Offset == 0 && m21.WindowMax == 20,
                "view_from_axis(-30,50) clamps to 0..20");
            var m22 = new NavigationModel();
            m22.SetRegion(0.0, 20.0);
            m22.ViewFromAxis(18.0, 25.0);
            SelfTest.Check(m22.Offset == 13 && m22.WindowMax == 20,
                "view_from_axis(18,25) shifts back to 13..20");

            // ---- minimap edge resize ------------------------------------------
            var m23 = new NavigationModel();
            m23.SetRegion(0.0, 20.0);
            m23.Zoom(0.25);
            m23.ResizeLeft(10.0);
            SelfTest.Check(m23.Offset == 10 && m23.WindowMax == 12.5,
                "resize_left(10): window 10..12.5");
            m23.ResizeLeft(20.0);
            SelfTest.Check(Math.Abs(m23.Width - m23.MinWidth) <= 1e-15
                && Math.Abs(m23.WindowMax - 12.5) <= 1e-6,
                "resize_left past the right edge -> min-width window at the right");
            var m24 = new NavigationModel();
            m24.SetRegion(0.0, 20.0);
            m24.Zoom(0.25);
            m24.ResizeRight(11.0);
            SelfTest.Check(m24.Offset == 7.5 && m24.WindowMax == 11,
                "resize_right(11): window 7.5..11");
            var m25 = new NavigationModel();
            m25.SetRegion(0.0, 20.0);
            m25.Zoom(0.25);
            m25.Drag(1.25);
            SelfTest.Check(m25.Offset == 8.75 && m25.WindowMax == 13.75,
                "drag(+1.25): window 8.75..13.75");

            // ---- degenerate -----------------------------------------------
            var m26 = new NavigationModel();
            m26.Zoom(0.5);
            m26.Pan(1.0);
            m26.JumpEnd();
            m26.ZoomTo(1, 2);
            m26.Drag(5);
            SelfTest.Check(m26.Following && m26.Width == 0,
                "empty region: all ops no-op, still following");
            var m27 = new NavigationModel();
            m27.SetRegion(0.0, -5.0);
            SelfTest.Check(m27.Span == 0 && m27.Width == 0,
                "set_region(-5): empty region");
        }
    }

    // ====================================================================
    // Stage 8.1: FrameCodec — the Phase 9 framing skeleton
    // ====================================================================
    internal static class FrameCodecTests
    {
        public static void Run()
        {
            SelfTest.Section("Streams/FrameCodec");

            byte[] golden = FrameCodec.Encode(0x0A, 7, new byte[] { 0x01, 0x02 });
            SelfTest.CheckEqual("454E0A0207000102A0", Hex(golden), "golden vector (locks the wire format)");

            var decoder = new FrameDecoder();
            List<DecodedFrame> frames = decoder.Push(golden, 0, golden.Length);
            SelfTest.CheckEqual(1, frames.Count, "round-trip: one frame");
            SelfTest.Check(frames[0].Type == 0x0A && frames[0].Sequence == 7
                && frames[0].Payload.Length == 2 && frames[0].Payload[0] == 0x01 && frames[0].Payload[1] == 0x02,
                "round-trip: type, sequence and payload");
            SelfTest.Check(decoder.CorruptFrames == 0 && decoder.DroppedBytes == 0, "clean stream accounting");

            // Split feed: one byte at a time must decode identically.
            var split = new FrameDecoder();
            int splitDecoded = 0;
            for (int i = 0; i < golden.Length; i++)
            {
                splitDecoded += split.PushByte(golden[i]).Count;
            }
            SelfTest.Check(splitDecoded == 1 && split.CorruptFrames == 0, "byte-by-byte feed decodes");

            // Two frames in one chunk.
            var pair = new byte[golden.Length * 2];
            Array.Copy(golden, 0, pair, 0, golden.Length);
            Array.Copy(golden, 0, pair, golden.Length, golden.Length);
            SelfTest.CheckEqual(2, decoder.Push(pair, 0, pair.Length).Count, "two frames in one chunk");

            // Corrupt payload bit: counted corrupt, next frame survives.
            var corrupt = (byte[])golden.Clone();
            corrupt[6] ^= 0x01;
            var survivor = new FrameDecoder();
            byte[] both = new byte[corrupt.Length + golden.Length];
            Array.Copy(corrupt, 0, both, 0, corrupt.Length);
            Array.Copy(golden, 0, both, corrupt.Length, golden.Length);
            survivor.Push(both, 0, both.Length);
            SelfTest.Check(survivor.CorruptFrames == 1 && survivor.FramesDecoded == 1,
                "corrupt payload counted; the next frame decodes");

            // Broken magic: the whole frame is dropped byte-by-byte, the next decodes.
            var brokenMagic = (byte[])golden.Clone();
            brokenMagic[0] ^= 0xFF;
            var hunter = new FrameDecoder();
            byte[] mix = new byte[brokenMagic.Length + golden.Length];
            Array.Copy(brokenMagic, 0, mix, 0, brokenMagic.Length);
            Array.Copy(golden, 0, mix, brokenMagic.Length, golden.Length);
            hunter.Push(mix, 0, mix.Length);
            SelfTest.Check(hunter.DroppedBytes == brokenMagic.Length && hunter.FramesDecoded == 1,
                "broken magic: exact drop accounting, resync finds the next frame");

            // Garbage flood then a valid frame: never throws, never loses sync.
            var floodRandom = new Random(99);
            var flood = new byte[1000];
            floodRandom.NextBytes(flood);
            var floodDecoder = new FrameDecoder();
            floodDecoder.Push(flood, 0, flood.Length);
            List<DecodedFrame> afterFlood = floodDecoder.Push(golden, 0, golden.Length);
            SelfTest.Check(afterFlood.Count == 1, "1000 random bytes then a frame: decodes, no throw");

            // Empty payload round-trip.
            byte[] empty = FrameCodec.Encode(0, 0, new byte[0]);
            SelfTest.CheckEqual("454E0000000000", Hex(empty), "empty-payload golden vector");
            SelfTest.Check(new FrameDecoder().Push(empty, 0, empty.Length)[0].Payload.Length == 0,
                "empty payload decodes");

            // Argument boundaries.
            SelfTest.CheckThrows<ValidationError>(delegate
            {
                FrameCodec.Encode(0, 0, new byte[256]);
            }, "payload 256 rejected");
            SelfTest.CheckThrows<ValidationError>(delegate
            {
                FrameCodec.Encode(0, 0, null);
            }, "null payload rejected");
            SelfTest.CheckThrows<ValidationError>(delegate
            {
                FrameCodec.Encode(0, 65536, new byte[1]);
            }, "sequence 65536 rejected");
            SelfTest.CheckThrows<ValidationError>(delegate
            {
                FrameCodec.Encode(0, -1, new byte[1]);
            }, "negative sequence rejected");
            SelfTest.CheckThrows<ValidationError>(delegate
            {
                FrameCodec.Encode(256, 0, new byte[1]);
            }, "type 256 rejected");

            // Reset clears everything.
            hunter.Reset();
            SelfTest.Check(hunter.FramesDecoded == 0 && hunter.CorruptFrames == 0
                && hunter.DroppedBytes == 0, "reset clears stats and pending bytes");
        }

        private static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder();
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }

    // ====================================================================
    // Stage 8.1: StreamSimulator — the synthetic real-time transport
    // ====================================================================
    internal static class StreamSimulatorTests
    {
        public static void Run()
        {
            SelfTest.Section("Streams/StreamSimulator");

            // ---- determinism: same config, same events — and polling does not matter
            var faulted = new StreamSimulatorConfig
            {
                Seed = 7, FramesPerSecond = 33.0, PayloadMin = 4, PayloadMax = 20,
                GapEverySeconds = 1.5, GapSeconds = 0.2,
                DisconnectEverySeconds = 2.5, DisconnectForSeconds = 0.3,
                CorruptRate = 0.15, DuplicateRate = 0.1, DropRate = 0.1, ReorderRate = 0.1
            };
            List<SimulatedEvent> a = new StreamSimulator(faulted).AdvanceTo(5.0);
            List<SimulatedEvent> b = new StreamSimulator(faulted).AdvanceTo(5.0);
            SelfTest.Check(EventsEqual(a, b), "determinism: same seed, byte-identical events");

            var uneven = new StreamSimulator(faulted);
            var collected = new List<SimulatedEvent>();
            for (double t = 0.001; t <= 5.0; t += 0.0137)
            {
                collected.AddRange(uneven.AdvanceTo(t));
            }
            collected.AddRange(uneven.AdvanceTo(5.0));
            SelfTest.Check(EventsEqual(a, collected), "schedule independence: polling pattern is irrelevant");

            // ---- clean stream: exact rate
            var clean = new StreamSimulatorConfig { Seed = 1, FramesPerSecond = 50.0 };
            List<SimulatedEvent> events = new StreamSimulator(clean).AdvanceTo(10.0);
            SelfTest.CheckEqual(501, events.Count, "clean 10 s @ 50 fps = 501 frames (t = 0..10.0 inclusive)");
            bool ordered = true;
            bool noFaults = true;
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i].Sequence != i) ordered = false;
                if (events[i].IsCorrupted || events[i].IsDuplicate || events[i].IsReordered
                    || events[i].IsDisconnect || events[i].IsReconnect) noFaults = false;
            }
            SelfTest.Check(ordered && noFaults, "clean stream: sequences 0..500 in order, zero faults");

            // ---- gaps: exact arithmetic (windows [2,2.5) [4.5,5) [7,7.5) [9.5,10) = 100 frames)
            var gapped = new StreamSimulatorConfig
            {
                Seed = 1, FramesPerSecond = 50.0, GapEverySeconds = 2.0, GapSeconds = 0.5
            };
            SelfTest.CheckEqual(401, new StreamSimulator(gapped).AdvanceTo(10.0).Count,
                "gaps: 501 - 4 x 25 skipped = 401 frames");

            // ---- disconnect schedule: exact events and skipped frames
            var choppy = new StreamSimulatorConfig
            {
                Seed = 1, FramesPerSecond = 10.0,
                DisconnectEverySeconds = 2.0, DisconnectForSeconds = 0.4
            };
            List<SimulatedEvent> choppyEvents = new StreamSimulator(choppy).AdvanceTo(6.5);
            int frames = 0, disconnects = 0, reconnects = 0;
            foreach (SimulatedEvent ev in choppyEvents)
            {
                if (ev.FrameBytes != null) frames++;
                else if (ev.IsDisconnect) disconnects++;
                else reconnects++;
            }
            SelfTest.CheckEqual(54, frames, "disconnects: 66 frames - 3 x 4 silenced = 54");
            SelfTest.CheckEqual(3, disconnects, "disconnect events at 2.0 / 4.0 / 6.0 s");
            SelfTest.CheckEqual(3, reconnects, "reconnect events at 2.4 / 4.4 / 6.4 s");

            // ---- duplicate = 1.0: every frame exactly twice
            var dup = new StreamSimulatorConfig { Seed = 2, FramesPerSecond = 10.0, DuplicateRate = 1.0 };
            List<SimulatedEvent> dupEvents = new StreamSimulator(dup).AdvanceTo(2.0);
            bool dupPattern = dupEvents.Count == 42;   // 21 frames (t = 2.0 inclusive), each twice
            for (int i = 0; i + 1 < dupEvents.Count; i += 2)
            {
                if (dupEvents[i].Sequence != dupEvents[i + 1].Sequence
                    || dupEvents[i + 1].Sequence != i / 2 || !dupEvents[i + 1].IsDuplicate)
                {
                    dupPattern = false;
                }
            }
            SelfTest.Check(dupPattern, "duplicate=1.0: seqs 0,0,1,1,...,20,20 flagged");

            // ---- reorder = 1.0: adjacent swaps
            var reorder = new StreamSimulatorConfig { Seed = 2, FramesPerSecond = 10.0, ReorderRate = 1.0 };
            List<SimulatedEvent> reorderEvents = new StreamSimulator(reorder).AdvanceTo(2.0);
            bool swapPattern = reorderEvents.Count == 20;
            for (int i = 0; i + 1 < reorderEvents.Count; i += 2)
            {
                if (reorderEvents[i].Sequence != i + 1
                    || reorderEvents[i + 1].Sequence != i || !reorderEvents[i + 1].IsReordered)
                {
                    swapPattern = false;
                }
            }
            SelfTest.Check(swapPattern, "reorder=1.0: seqs 1,0,3,2,...,19,18 flagged (the 21st frame stays held)");

            // ---- drop = 1.0: total silence
            var drop = new StreamSimulatorConfig { Seed = 3, FramesPerSecond = 10.0, DropRate = 1.0 };
            SelfTest.CheckEqual(0, new StreamSimulator(drop).AdvanceTo(2.0).Count, "drop=1.0: nothing arrives");

            // ---- different seeds produce different bytes
            List<SimulatedEvent> seedA = new StreamSimulator(
                new StreamSimulatorConfig { Seed = 1 }).AdvanceTo(0.02);
            List<SimulatedEvent> seedB = new StreamSimulator(
                new StreamSimulatorConfig { Seed = 2 }).AdvanceTo(0.02);
            bool sameBytes = seedA.Count == seedB.Count
                && BytesEqual(seedA[0].FrameBytes, seedB[0].FrameBytes);
            SelfTest.Check(!sameBytes, "different seeds: different payloads");

            // ---- config validation
            SelfTest.CheckThrows<ValidationError>(delegate
            {
                new StreamSimulator(new StreamSimulatorConfig { FramesPerSecond = 0 });
            }, "fps 0 rejected");
            SelfTest.CheckThrows<ValidationError>(delegate
            {
                new StreamSimulator(new StreamSimulatorConfig { PayloadMin = 10, PayloadMax = 5 });
            }, "payload range inverted rejected");

            // ---- mixed faults through the decoder: invariants hold
            var mixed = new StreamSimulatorConfig
            {
                Seed = 5, FramesPerSecond = 25.0, PayloadMax = 32,
                CorruptRate = 0.2, DuplicateRate = 0.2, DropRate = 0.2, ReorderRate = 0.2
            };
            StreamSimulator mixedSim = new StreamSimulator(mixed);
            List<SimulatedEvent> mixedEvents = mixedSim.AdvanceTo(5.0);
            var sink = new FrameDecoder();
            var decoded = new List<DecodedFrame>();
            int pushed = 0;
            foreach (SimulatedEvent ev in mixedEvents)
            {
                if (ev.FrameBytes == null) continue;
                decoded.AddRange(sink.Push(ev.FrameBytes, 0, ev.FrameBytes.Length));
                pushed++;
            }
            SelfTest.Check(sink.FramesDecoded + sink.CorruptFrames <= pushed,
                "mixed faults: decoded + corrupt never exceeds what was pushed");
            bool bounded = true;
            for (int i = 0; i < decoded.Count; i++)
            {
                if (decoded[i].Payload.Length > 32 || decoded[i].Sequence < 0
                    || decoded[i].Sequence > 65535)
                {
                    bounded = false;
                }
            }
            SelfTest.Check(bounded, "every decoded frame is format-bounded (payload <= 32, seq in range)");

            // ---- decode-through: a clean simulator run decodes 100/100
            var through = new StreamSimulatorConfig { Seed = 3, FramesPerSecond = 50.0 };
            List<SimulatedEvent> throughEvents = new StreamSimulator(through).AdvanceTo(2.0);
            var throughDecoder = new FrameDecoder();
            foreach (SimulatedEvent ev in throughEvents)
            {
                throughDecoder.Push(ev.FrameBytes, 0, ev.FrameBytes.Length);
            }
            SelfTest.CheckEqual(101, throughDecoder.FramesDecoded, "clean run: 101 frames decode end-to-end (t = 0..2.0 inclusive)");
        }

        private static bool EventsEqual(List<SimulatedEvent> a, List<SimulatedEvent> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].AtSeconds != b[i].AtSeconds || a[i].Sequence != b[i].Sequence
                    || a[i].IsDisconnect != b[i].IsDisconnect || a[i].IsReconnect != b[i].IsReconnect
                    || a[i].IsCorrupted != b[i].IsCorrupted || a[i].IsDuplicate != b[i].IsDuplicate
                    || a[i].IsReordered != b[i].IsReordered
                    || !BytesEqual(a[i].FrameBytes, b[i].FrameBytes))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool BytesEqual(byte[] x, byte[] y)
        {
            if (x == null || y == null) return x == y;
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++)
            {
                if (x[i] != y[i]) return false;
            }
            return true;
        }
    }

    // ====================================================================
    // Stage 8.2: decoder + pattern-trigger AUDIT — golden vectors, random
    // fuzz, adversarial captures, config sweeps, boundary timing.
    // Invariants under test (the IDecoder contract): NEVER throw for data
    // reasons; bad config -> Error set (no throw); rows/annotations
    // consistent (spans inside the capture, lanes in range); output
    // bounded by the capture length. Deterministic seeds throughout.
    // ====================================================================
    internal static class DecoderFuzzTests
    {
        private const double Fs = 1000000.0;
        private const int FuzzDepth = 12000;
        private const int FuzzSeeds = 24;

        public static void Run()
        {
            SelfTest.Section("Hardening/decoder+trigger fuzz (8.2)");

            var uart = new UartDecoder();
            var i2c = new I2cDecoder();
            var spi = new SpiDecoder();
            var activity = new ActivityDecoder();
            var decoders = new IDecoder[] { uart, i2c, spi, activity };

            // ---- golden vector: 'ENF' at 100 kbaud 8N1 -------------------
            uint[] enf = UartWords(new int[] { 0x45, 0x4E, 0x46 });
            var goldenCapture = new LogicCapture(enf, Fs, ChannelCatalog.DigitalInputCount);
            DecoderResult golden = uart.Decode(goldenCapture, UartConfig(0, 100000));
            SelfTest.Check(golden.Error == null && golden.Rows.Count == 3
                && golden.Rows[0].Text == "0x45 'E'" && golden.Rows[1].Text == "0x4E 'N'"
                && golden.Rows[2].Text == "0x46 'F'",
                "golden: 'ENF' 100 kbaud 8N1 -> three exact rows",
                golden.Error ?? ("rows " + golden.Rows.Count));
            SelfTest.Check(golden.Annotations.Count == golden.Rows.Count
                && golden.Annotations[0].StartSeconds == golden.Rows[0].StartSeconds
                && golden.Annotations[2].EndSeconds == golden.Rows[2].EndSeconds
                && golden.Annotations[0].Lane == 0,
                "golden: rows <-> annotations consistent (count, spans, lane)");
            SelfTest.Check(golden.Rows[0].StartSeconds == 30e-6
                && golden.Rows[2].EndSeconds == 330e-6,
                "golden: frame timing 30..330 us (locks the bit schedule)",
                golden.Rows.Count == 3
                    ? golden.Rows[0].StartSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "rows " + golden.Rows.Count);

            // ---- random fuzz: FuzzSeeds captures x 4 decoders ------------
            int exceptionsOrErrors = 0;
            int boundOrSpanProblems = 0;
            string firstProblem = null;   // R88: the detail must NAME the failure
            long totalSamples = 0;
            var fuzzRandom = new Random(20260919);
            int firstRunRows = -1, secondRunRows = -1;
            string firstRunText = null, secondRunText = null;
            for (int seed = 0; seed < FuzzSeeds; seed++)
            {
                var words = new uint[FuzzDepth];
                for (int i = 0; i < words.Length; i++)
                {
                    words[i] = (uint)fuzzRandom.Next();
                }
                var capture = new LogicCapture(words, Fs, ChannelCatalog.DigitalInputCount);
                totalSamples += words.Length;
                DecoderConfig[] configs =
                {
                    UartConfig(0, 100000), I2cConfig(), SpiConfig(0, 0, false), new DecoderConfig()
                };
                for (int d = 0; d < decoders.Length; d++)
                {
                    string problem = AuditDecode(decoders[d], capture, configs[d]);
                    if (problem == null) continue;
                    if (firstProblem == null)
                    {
                        firstProblem = "seed " + seed + " " + decoders[d].Name + ": " + problem;
                    }
                    if (problem.StartsWith("exception") || problem.StartsWith("error")
                        || problem.StartsWith("null"))
                    {
                        exceptionsOrErrors++;
                    }
                    else
                    {
                        boundOrSpanProblems++;
                    }
                }
                if (seed == 11)
                {
                    DecoderResult first = uart.Decode(capture, UartConfig(0, 100000));
                    firstRunRows = first.Rows.Count;
                    firstRunText = first.Rows.Count > 0 ? first.Rows[0].Text : "";
                    DecoderResult second = uart.Decode(capture, UartConfig(0, 100000));
                    secondRunRows = second.Rows.Count;
                    secondRunText = second.Rows.Count > 0 ? second.Rows[0].Text : "";
                }
            }
            SelfTest.Check(exceptionsOrErrors == 0,
                "random fuzz: " + (FuzzSeeds * decoders.Length).ToString(CultureInfo.InvariantCulture)
                + " decodes over " + totalSamples.ToString("N0", CultureInfo.InvariantCulture)
                + " samples — zero exceptions, zero errors",
                exceptionsOrErrors.ToString(CultureInfo.InvariantCulture) + " problems"
                + (firstProblem == null ? "" : " — " + firstProblem));
            SelfTest.Check(boundOrSpanProblems == 0,
                "random fuzz: outputs bounded, spans inside the capture, lanes in range",
                boundOrSpanProblems.ToString(CultureInfo.InvariantCulture) + " problems"
                + (firstProblem == null ? "" : " — " + firstProblem));
            SelfTest.Check(firstRunRows == secondRunRows && firstRunText == secondRunText,
                "determinism: the seed-11 capture decodes identically twice");

            // ---- adversarial captures -------------------------------------
            uint[][] adversarial = BuildAdversarial();
            int adversarialProblems = 0;
            for (int a = 0; a < adversarial.Length; a++)
            {
                var capture = new LogicCapture(adversarial[a], Fs, ChannelCatalog.DigitalInputCount);
                DecoderConfig[] configs =
                {
                    UartConfig(0, 100000), I2cConfig(), SpiConfig(0, 0, false), new DecoderConfig()
                };
                for (int d = 0; d < decoders.Length; d++)
                {
                    if (AuditDecode(decoders[d], capture, configs[d]) != null) adversarialProblems++;
                }
            }
            SelfTest.Check(adversarialProblems == 0,
                "adversarial (all-zero, all-one, 0x5555, 0xAAAA, glitch storm) x 4 decoders: invariants hold",
                adversarialProblems.ToString(CultureInfo.InvariantCulture) + " problems");

            // ---- UART boundary timing -------------------------------------
            var lastStart = new uint[2000];
            for (int i = 0; i < lastStart.Length; i++) lastStart[i] = 1u;   // idle high
            lastStart[lastStart.Length - 1] = 0u;                            // start bit at the FINAL sample
            DecoderResult tail = uart.Decode(
                new LogicCapture(lastStart, Fs, ChannelCatalog.DigitalInputCount), UartConfig(0, 100000));
            SelfTest.Check(tail.Error == null && tail.Rows.Count == 0,
                "boundary: a start bit on the last sample decodes to zero rows (no phantom frame)",
                tail.Error ?? ("rows " + tail.Rows.Count));

            var truncated = new List<uint>();
            for (int i = 0; i < 100; i++) truncated.Add(1u);                // idle
            truncated.Add(0u);                                              // start
            for (int bit = 0; bit < 4; bit++)
            {
                for (int r = 0; r < 10; r++) truncated.Add((uint)(bit % 2));
            }
            DecoderResult cut = uart.Decode(
                new LogicCapture(truncated.ToArray(), Fs, ChannelCatalog.DigitalInputCount),
                UartConfig(0, 100000));
            SelfTest.Check(cut.Error == null && cut.Rows.Count <= 1,
                "boundary: a frame truncated mid-data decodes without a phantom row",
                cut.Error ?? ("rows " + cut.Rows.Count));

            // ---- R89 regression: the seed-13 fuzz catch -------------------
            // A start bit at n-96 puts the stop-bit CENTRE on the final
            // sample (every guard passes) while the nominal frame end lands
            // at n+4 — the declared row end must clamp to the capture.
            var lateStart = new uint[1000];
            for (int i = 0; i < lateStart.Length; i++) lateStart[i] = 1u;   // idle high
            for (int i = 904; i < 914; i++) lateStart[i] = 0u;               // start bit at n-96
            DecoderResult late = uart.Decode(
                new LogicCapture(lateStart, Fs, ChannelCatalog.DigitalInputCount),
                UartConfig(0, 100000));
            SelfTest.Check(late.Error == null && late.Rows.Count == 1
                && late.Rows[0].Text == "0xFF"
                && late.Rows[0].StartSeconds == 904e-6
                && late.Rows[0].EndSeconds == 1000e-6,
                "R89 regression: stop centre on the last sample -> row end clamps to the capture (was n+4)",
                late.Error ?? (late.Rows.Count == 1
                    ? "start " + late.Rows[0].StartSeconds.ToString("F6", CultureInfo.InvariantCulture)
                        + " end " + late.Rows[0].EndSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "rows " + late.Rows.Count));

            // ---- UART baud extremes (valid numbers, extreme physics) -----
            var smallWords = new uint[4000];
            var smallRandom = new Random(4242);
            for (int i = 0; i < smallWords.Length; i++) smallWords[i] = (uint)smallRandom.Next();
            var smallCapture = new LogicCapture(smallWords, Fs, ChannelCatalog.DigitalInputCount);
            bool baudExtremeClean = true;
            try
            {
                uart.Decode(smallCapture, UartConfig(0, 1));            // one bit per 1e6 samples
                uart.Decode(smallCapture, UartConfig(0, 1000000000));   // sub-sample bit period
            }
            catch (Exception)
            {
                baudExtremeClean = false;
            }
            SelfTest.Check(baudExtremeClean, "boundary: baud 1 and baud 1e9 decode without throwing");

            // ---- UART config sweep: 5..8 bits x 3 parities x 2 stops -----
            int sweepProblems = 0;
            for (int bits = 5; bits <= 8; bits++)
            {
                for (int parity = 0; parity < 3; parity++)
                {
                    for (int stop = 1; stop <= 2; stop++)
                    {
                        var config = new DecoderConfig();
                        config.MapPin(UartDecoder.RxPin, 0);
                        config.SetOption(UartDecoder.BaudOption, "100000");
                        config.SetOption(UartDecoder.DataBitsOption,
                            bits.ToString(CultureInfo.InvariantCulture));
                        config.SetOption(UartDecoder.StopBitsOption,
                            stop.ToString(CultureInfo.InvariantCulture));
                        config.SetOption(UartDecoder.ParityOption,
                            parity == 0 ? "none" : parity == 1 ? "even" : "odd");
                        if (AuditDecode(uart, smallCapture, config) != null) sweepProblems++;
                    }
                }
            }
            SelfTest.Check(sweepProblems == 0,
                "UART sweep: 24 configs (5..8 bits, none/even/odd, 1..2 stops) all clean",
                sweepProblems.ToString(CultureInfo.InvariantCulture) + " problems");

            // ---- SPI sweep: CPOL x CPHA x bit order ----------------------
            int spiProblems = 0;
            for (int cpol = 0; cpol <= 1; cpol++)
            {
                for (int cpha = 0; cpha <= 1; cpha++)
                {
                    for (int order = 0; order <= 1; order++)
                    {
                        if (AuditDecode(spi, smallCapture,
                                SpiConfig(cpol, cpha, order == 1)) != null) spiProblems++;
                    }
                }
            }
            SelfTest.Check(spiProblems == 0,
                "SPI sweep: 8 configs (CPOL/CPHA x msb/lsb) all clean",
                spiProblems.ToString(CultureInfo.InvariantCulture) + " problems");

            // ---- bad configs -> honest Error, never a throw ---------------
            DecoderResult badBaud = uart.Decode(smallCapture, UartConfigText(0, "abc"));
            SelfTest.Check(badBaud.Error != null,
                "bad config: baud 'abc' -> Error set (no throw)",
                badBaud.Error ?? "no error?");
            var noPin = new DecoderConfig();
            DecoderResult noRx = uart.Decode(smallCapture, noPin);
            SelfTest.Check(noRx.Error != null,
                "bad config: unmapped rx pin -> Error set (no throw)",
                noRx.Error ?? "no error?");

            // ---- pattern-trigger fuzz: Find + manual match verification --
            var triggerRandom = new Random(20260920);
            int triggerProblems = 0;
            int verifiedMatches = 0;
            for (int round = 0; round < 12; round++)
            {
                var words = new uint[4096];
                for (int i = 0; i < words.Length; i++) words[i] = (uint)triggerRandom.Next();
                var capture = new LogicCapture(words, Fs, ChannelCatalog.DigitalInputCount);
                // R88: qualify 1..4 random lanes (the rest X) — a 16-lane
                // random pattern almost never matches, and ENF's run verified
                // 0 matches (the bit-by-bit check never executed). 1..4 lanes
                // makes real matches occur so the verifier does its job.
                var pattern = new LogicPattern();
                int qualified = 1 + triggerRandom.Next(4);
                for (int q = 0; q < qualified; q++)
                {
                    pattern.SetLane(triggerRandom.Next(ChannelCatalog.DigitalInputCount),
                        (LogicQualifier)triggerRandom.Next(5));
                }
                if (pattern.IsEmpty) pattern.SetLane(0, LogicQualifier.High);
                try
                {
                    int at = LogicTrigger.Find(capture, pattern, 0);
                    if (at >= 0)
                    {
                        if (!PatternHoldsAt(words, pattern, at)) triggerProblems++;
                        else verifiedMatches++;
                    }
                }
                catch (Exception)
                {
                    triggerProblems++;
                }
            }
            SelfTest.Check(triggerProblems == 0,
                "trigger fuzz: 12 random pattern x capture pairs — Find never throws; every match verified bit-by-bit ("
                + verifiedMatches.ToString(CultureInfo.InvariantCulture) + " matches)",
                triggerProblems.ToString(CultureInfo.InvariantCulture) + " problems");

            var allIgnore = new LogicPattern();
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                LogicTrigger.Find(smallCapture, allIgnore, 0);
            }, "all-X pattern is a config error (throws ArgumentException)");

            var highPattern = new LogicPattern();
            highPattern.SetLane(0, LogicQualifier.High);
            SelfTest.Check(LogicTrigger.Find(smallCapture, highPattern, smallWords.Length) == -1,
                "from >= sample count -> -1 (no throw)");

            var narrowCapture = new LogicCapture(new uint[100], Fs, 10);
            var widePattern = new LogicPattern();
            widePattern.SetLane(15, LogicQualifier.Low);
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            {
                LogicTrigger.Find(narrowCapture, widePattern, 0);
            }, "pattern qualifying a lane the capture lacks -> ArgumentOutOfRangeException");

            var edgeWords = new uint[2000];
            for (int i = 1000; i < edgeWords.Length; i++) edgeWords[i] = 1u;
            var edgeCapture = new LogicCapture(edgeWords, Fs, 16);
            var rising = new LogicPattern();
            rising.SetLane(0, LogicQualifier.Rising);
            SelfTest.Check(LogicTrigger.Find(edgeCapture, rising, 0) == 1000
                && LogicTrigger.Find(edgeCapture, rising, 1500) == -1,
                "rising edge: found at the exact sample (1000); none after 1500");

            var highFromStart = new uint[500];
            for (int i = 0; i < highFromStart.Length; i++) highFromStart[i] = 1u;
            var highCapture = new LogicCapture(highFromStart, Fs, 16);
            SelfTest.Check(LogicTrigger.Find(highCapture, rising, 0) == -1
                && LogicTrigger.Find(highCapture, highPattern, 0) == 0,
                "no predecessor: sample 0 is never a rising edge, but a level matches at 0");
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        /// <summary>Audit one decode against every 8.2 invariant; null = clean.</summary>
        private static string AuditDecode(IDecoder decoder, LogicCapture capture, DecoderConfig config)
        {
            DecoderResult result;
            try
            {
                result = decoder.Decode(capture, config);
            }
            catch (Exception ex)
            {
                return "exception: " + ex.GetType().Name + ": " + ex.Message;
            }
            if (result == null) return "null result";
            if (result.Error != null) return "error: " + result.Error;
            // R88: the honest span bound is SampleCount / fs — the capture
            // covers [0, n/fs) of signal time, and a row whose last bit ends
            // EXACTLY on the final boundary legitimately carries
            // EndSeconds = n/fs. The R87 audit used (n-1)/fs (the last
            // SAMPLE's time) and false-flagged such a frame: ENF's run saw
            // exactly one "1 problems" across both counters.
            double span = capture.SampleCount / capture.SampleRateHz;
            if (result.Rows.Count > capture.SampleCount) return "rows unbounded";
            if (result.Annotations.Count > capture.SampleCount) return "annotations unbounded";
            for (int i = 0; i < result.Rows.Count; i++)
            {
                DecoderRow row = result.Rows[i];
                if (row.StartSeconds < -1e-9 || row.EndSeconds < row.StartSeconds - 1e-9
                    || row.EndSeconds > span + 1e-9)
                {
                    return "row " + i + " span (start "
                        + row.StartSeconds.ToString("F6", CultureInfo.InvariantCulture)
                        + " end " + row.EndSeconds.ToString("F6", CultureInfo.InvariantCulture)
                        + " capture " + span.ToString("F6", CultureInfo.InvariantCulture) + ")";
                }
            }
            for (int i = 0; i < result.Annotations.Count; i++)
            {
                DecoderAnnotation annotation = result.Annotations[i];
                if (annotation.Lane < 0 || annotation.Lane >= capture.LaneCount
                    || annotation.StartSeconds < -1e-9
                    || annotation.EndSeconds < annotation.StartSeconds - 1e-9
                    || annotation.EndSeconds > span + 1e-9)
                {
                    return "annotation " + i + " lane/span (lane " + annotation.Lane
                        + " start " + annotation.StartSeconds.ToString("F6", CultureInfo.InvariantCulture)
                        + " end " + annotation.EndSeconds.ToString("F6", CultureInfo.InvariantCulture)
                        + " capture " + span.ToString("F6", CultureInfo.InvariantCulture) + ")";
                }
            }
            return null;
        }

        /// <summary>Verify a pattern match at sample s directly from the words.</summary>
        private static bool PatternHoldsAt(uint[] words, LogicPattern pattern, int s)
        {
            if (s < 0) return false;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                LogicQualifier q = pattern.QualifierOf(lane);
                if (q == LogicQualifier.Ignore) continue;
                int level = (int)((words[s] >> lane) & 1u);
                // R88: sample 0 has no predecessor — a LEVEL qualifier may
                // match there (Find's documented contract: level patterns can
                // match at the search start) but an EDGE never can.
                int previous = s > 0 ? (int)((words[s - 1] >> lane) & 1u) : -1;
                if (q == LogicQualifier.Low && level != 0) return false;
                if (q == LogicQualifier.High && level != 1) return false;
                if (q == LogicQualifier.Rising && !(s > 0 && previous == 0 && level == 1)) return false;
                if (q == LogicQualifier.Falling && !(s > 0 && previous == 1 && level == 0)) return false;
            }
            return true;
        }

        /// <summary>'bytes' as 8N1 UART on lane 0 at 10 samples/bit (100 kbaud @ 1 MS/s).</summary>
        private static uint[] UartWords(int[] bytes)
        {
            var bits = new List<int> { 1, 1, 1 };
            foreach (int value in bytes)
            {
                bits.Add(0);
                for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                bits.Add(1);
            }
            bits.Add(1);
            bits.Add(1);
            var words = new uint[bits.Count * 10];
            int i = 0;
            foreach (int bit in bits)
            {
                for (int r = 0; r < 10; r++, i++)
                {
                    words[i] = bit == 0 ? 0u : 1u;
                }
            }
            return words;
        }

        private static uint[][] BuildAdversarial()
        {
            var sets = new List<uint[]>();
            var zeros = new uint[FuzzDepth];
            sets.Add(zeros);
            var ones = new uint[FuzzDepth];
            for (int i = 0; i < ones.Length; i++) ones[i] = 0xFFFFu;
            sets.Add(ones);
            var walk55 = new uint[FuzzDepth];
            for (int i = 0; i < walk55.Length; i++) walk55[i] = (i % 2 == 0) ? 0x5555u : 0xAAAAu;
            sets.Add(walk55);
            var walkAA = new uint[FuzzDepth];
            for (int i = 0; i < walkAA.Length; i++) walkAA[i] = (i % 2 == 0) ? 0xAAAAu : 0x5555u;
            sets.Add(walkAA);
            // Glitch storm: a clean 'ENF' transmission with 2% random bit flips
            // across ALL 16 lanes (idle line + framing + data all corrupted).
            var glitchRandom = new Random(777);
            var clean = new List<uint>(UartWords(new int[] { 0x45, 0x4E, 0x46 }));
            while (clean.Count < FuzzDepth) clean.Add(1u);
            var storm = clean.ToArray();
            for (int i = 0; i < storm.Length; i++)
            {
                if (glitchRandom.NextDouble() < 0.02)
                {
                    storm[i] ^= 1u << glitchRandom.Next(16);
                }
            }
            sets.Add(storm);
            return sets.ToArray();
        }

        private static DecoderConfig UartConfig(int lane, long baud)
        {
            return UartConfigText(lane, baud.ToString(CultureInfo.InvariantCulture));
        }

        private static DecoderConfig UartConfigText(int lane, string baud)
        {
            var config = new DecoderConfig();
            config.MapPin(UartDecoder.RxPin, lane);
            config.SetOption(UartDecoder.BaudOption, baud);
            return config;
        }

        private static DecoderConfig I2cConfig()
        {
            var config = new DecoderConfig();
            config.MapPin(I2cDecoder.SclPin, 0);
            config.MapPin(I2cDecoder.SdaPin, 1);
            return config;
        }

        private static DecoderConfig SpiConfig(int cpol, int cpha, bool lsb)
        {
            var config = new DecoderConfig();
            config.MapPin(SpiDecoder.SclkPin, 0);
            config.MapPin(SpiDecoder.MosiPin, 1);
            config.MapPin(SpiDecoder.MisoPin, 2);
            config.MapPin(SpiDecoder.CsPin, 3);
            config.SetOption(SpiDecoder.CpolOption, cpol.ToString(CultureInfo.InvariantCulture));
            config.SetOption(SpiDecoder.CphaOption, cpha.ToString(CultureInfo.InvariantCulture));
            config.SetOption(SpiDecoder.BitOrderOption, lsb ? "lsb" : "msb");
            return config;
        }
    }

    // ====================================================================
    // Stage 8.3: switch/overlap soak — long-run stability of the stateful
    // Core components under rapid switching and interleaved (overlapping)
    // use. Leak detection here is DETERMINISTIC: every component's whole
    // memory is its state, so bounded state + exact accounting + identical
    // counters across repeated runs IS the leak test (wall-clock FPS and
    // absolute-memory thresholds are 8.5's UI business, not this suite's).
    // ====================================================================
    internal static class SoakTests
    {
        // R162c (ENF's runtime request): the DAILY soak scale. The
        // million-frame proof was delivered in its round (R92-era); the
        // suite's time sink was this scale (8M RNG calls + a 15 MB stream
        // through ~30k sliced pushes), so the daily run soaks at
        // 131,072 frames = EXACTLY TWO full 16-bit sequence wraps (the
        // wrap coverage stands) and 20k fault frames. Every check and
        // its semantics are unchanged - the checks are scale-relative
        // (== CleanFrames, <= FaultFrames + dupSlack).
        private const int CleanFrames = 131072;    // 2 x 65,536: two full seq wraps
        private const int FaultFrames = 20000;

        public static void Run()
        {
            SelfTest.Section("Hardening/switch+overlap soak (8.3)");

            // ==============================================================
            // 1. Codec soak: CleanFrames clean frames through randomly
            //    sliced pushes (the slicing is the transport-switch stress).
            //    The wire sequence is a 16-bit field: encode and verify
            //    MODULO 65,536 (two full wraps at the R162c daily scale).
            // ==============================================================
            var payloadRandom = new Random(20260921);
            var payload = new byte[8];
            var stream = new byte[16 * CleanFrames];
            var originals = new byte[8 * CleanFrames];
            int streamOffset = 0;
            for (int seq = 0; seq < CleanFrames; seq++)
            {
                for (int b = 0; b < 8; b++) payload[b] = (byte)payloadRandom.Next(256);
                Buffer.BlockCopy(payload, 0, originals, seq * 8, 8);
                byte[] frame = FrameCodec.Encode(0x0A, seq % 65536, payload);
                Buffer.BlockCopy(frame, 0, stream, streamOffset, frame.Length);
                streamOffset += frame.Length;
            }
            // R92: the array carries per-frame slack (16 B for a 15 B frame) —
            // the STREAM ends at streamOffset. ENF's run pushed the whole
            // array, feeding 1,000,000 uninitialized tail bytes, and the
            // decoder honestly counted them as dropped ("dropped 1000000").
            int streamLength = streamOffset;

            var decoder = new FrameDecoder();
            var sliceRandom = new Random(20260922);
            long payloadBytes = 0;
            int expectedSeq = 0;
            bool orderOk = true;
            bool payloadOk = true;
            int pos = 0;
            while (pos < streamLength)
            {
                int take = Math.Min(sliceRandom.Next(1, 998), streamLength - pos);
                List<DecodedFrame> frames = decoder.Push(stream, pos, take);
                pos += take;
                foreach (DecodedFrame frame in frames)
                {
                    if (frame.Sequence != expectedSeq % 65536 || frame.Payload.Length != 8)
                    {
                        orderOk = false;
                    }
                    else
                    {
                        for (int b = 0; b < 8; b++)
                        {
                            if (frame.Payload[b] != originals[expectedSeq * 8 + b])
                            {
                                payloadOk = false;
                                break;
                            }
                        }
                    }
                    expectedSeq++;
                    payloadBytes += frame.Payload.Length;
                }
            }
            SelfTest.Check(decoder.FramesDecoded == CleanFrames && decoder.CorruptFrames == 0
                && decoder.DroppedBytes == 0,
                "codec soak: " + CleanFrames.ToString("N0", CultureInfo.InvariantCulture)
                + " clean frames through random slicing — all decoded, zero corrupt, zero dropped",
                "decoded " + decoder.FramesDecoded.ToString("N0", CultureInfo.InvariantCulture)
                + ", corrupt " + decoder.CorruptFrames
                + ", dropped " + decoder.DroppedBytes);
            SelfTest.Check(orderOk && payloadOk && expectedSeq == CleanFrames && payloadBytes == 8L * CleanFrames,
                "codec soak: sequences in order modulo the 16-bit field (two full wraps at the daily scale), payloads byte-identical to the originals");

            // ---- R92 regression: trailing garbage is COUNTED --------------
            // The decoder's behaviour in ENF's run was CORRECT and is the
            // product contract: bytes that are not part of any frame are
            // never silently swallowed — they are counted as dropped.
            var tailBytes = new List<byte>();
            for (int seq = 0; seq < 3; seq++)
            {
                tailBytes.AddRange(FrameCodec.Encode(0x0A, seq, new byte[] { 1, 2, 3, 4 }));
            }
            for (int i = 0; i < 5; i++) tailBytes.Add(0);   // trailing garbage
            var tailDecoder = new FrameDecoder();
            tailDecoder.Push(tailBytes.ToArray(), 0, tailBytes.Count);
            SelfTest.Check(tailDecoder.FramesDecoded == 3 && tailDecoder.CorruptFrames == 0
                && tailDecoder.DroppedBytes == 5,
                "codec honesty: trailing non-frame bytes are COUNTED as dropped (3 frames + 5 zeros -> 5 dropped)",
                "decoded " + tailDecoder.FramesDecoded + ", corrupt " + tailDecoder.CorruptFrames
                    + ", dropped " + tailDecoder.DroppedBytes);

            // ---- R91 regression: the 16-bit sequence WRAPS ----------------
            // ENF's run died at frame 65,536: the simulator passed its raw
            // counter to the codec. The stream policy is wrap (like TCP);
            // 70,001 frames must flow without a throw.
            var wrapConfig = new StreamSimulatorConfig();
            wrapConfig.Seed = 99;
            wrapConfig.FramesPerSecond = 50000.0;
            var wrapSimulator = new StreamSimulator(wrapConfig);
            List<SimulatedEvent> wrapEvents = wrapSimulator.AdvanceTo(1.4);
            bool wrapOk = wrapSimulator.FramesEmitted == 70001 && wrapEvents.Count == 70001;
            int seqAtWrap = wrapOk ? wrapEvents[65536].Sequence : -1;
            int lastWireSeq = wrapOk ? wrapEvents[70000].Sequence : -1;
            SelfTest.Check(wrapOk && seqAtWrap == 0 && lastWireSeq == 4464,
                "seq wrap: 70,001 simulated frames — the 16-bit sequence wraps cleanly at 65,536 (frame 65536 -> 0, last -> 4464)",
                "frames " + wrapSimulator.FramesEmitted + ", events " + wrapEvents.Count
                    + ", seq@65536 " + seqAtWrap + ", last " + lastWireSeq);

            // ==============================================================
            // 2. Fault soak: 100k frames, byte-level flips/drops/dups, then
            //    decode TWICE — invariants + identical counters (drift is
            //    the leak symptom) + a memory band between the runs.
            // ==============================================================
            var faultBuildRandom = new Random(20260923);
            var faultStream = new byte[16 * FaultFrames];
            streamOffset = 0;
            for (int seq = 0; seq < FaultFrames; seq++)
            {
                for (int b = 0; b < 8; b++) payload[b] = (byte)faultBuildRandom.Next(256);
                byte[] frame = FrameCodec.Encode(0x0A, seq % 65536, payload);
                Buffer.BlockCopy(frame, 0, faultStream, streamOffset, frame.Length);
                streamOffset += frame.Length;
            }
            // Byte-level faults: ~0.1% bit flips, ~0.05% drops, ~0.05% dups.
            // R92: fault exactly the WRITTEN bytes — the array's slack tail is
            // not part of the stream (same lesson as the clean soak).
            int faultLength = streamOffset;
            var drop = new bool[faultLength];
            var dup = new bool[faultLength];
            for (int i = 0; i < 1600; i++)
            {
                faultStream[faultBuildRandom.Next(faultLength)] ^= (byte)(1 << faultBuildRandom.Next(8));
            }
            for (int i = 0; i < 800; i++) drop[faultBuildRandom.Next(faultLength)] = true;
            for (int i = 0; i < 800; i++) dup[faultBuildRandom.Next(faultLength)] = true;
            int faultedLength = 0;
            for (int i = 0; i < faultLength; i++)
            {
                if (drop[i]) continue;
                faultedLength++;
                if (dup[i]) faultedLength++;
            }
            var faulted = new byte[faultedLength];
            int w = 0;
            for (int i = 0; i < faultLength; i++)
            {
                if (drop[i]) continue;
                faulted[w++] = faultStream[i];
                if (dup[i]) faulted[w++] = faultStream[i];
            }

            string faultProblem = null;
            int aDecoded = -1, aCorrupt = -1, bDecoded = -1, bCorrupt = -1;
            long aDropped = -1, bDropped = -1;
            bool aFormat = false, bFormat = false;
            try
            {
                DecodeFaulted(faulted, 20260924, out aDecoded, out aCorrupt, out aDropped, out aFormat);
                DecodeFaulted(faulted, 20260924, out bDecoded, out bCorrupt, out bDropped, out bFormat);
            }
            catch (Exception ex)
            {
                faultProblem = ex.GetType().Name + ": " + ex.Message;
            }
            int dupSlack = 2000;   // byte-level dups can complete extra frames
            SelfTest.Check(faultProblem == null && aFormat
                && aDecoded + aCorrupt <= FaultFrames + dupSlack
                && aDropped <= faulted.Length,
                "fault soak: " + FaultFrames.ToString("N0", CultureInfo.InvariantCulture)
                + " frames with 1600 bit flips + 800 drops + 800 dups — never throws, outputs bounded, format always valid",
                faultProblem ?? ("decoded " + aDecoded + ", corrupt " + aCorrupt
                    + ", dropped " + aDropped + "B" + (aFormat ? "" : " (FORMAT VIOLATION)")));
            SelfTest.Check(bFormat && aDecoded == bDecoded && aCorrupt == bCorrupt && aDropped == bDropped,
                "fault soak: a second decode of the identical stream gives identical counters (no drift)",
                "A " + aDecoded + "/" + aCorrupt + "/" + aDropped
                    + " vs B " + bDecoded + "/" + bCorrupt + "/" + bDropped);

            // Memory telemetry: two warmed identical runs must not retain
            // megabytes between them (a generous band — absolute-memory
            // thresholds are deliberately NOT asserted here).
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long memoryBefore = GC.GetTotalMemory(true);
            int cDecoded, cCorrupt;
            long cDropped;
            bool cFormat;
            DecodeFaulted(faulted, 20260924, out cDecoded, out cCorrupt, out cDropped, out cFormat);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long memoryAfter = GC.GetTotalMemory(true);
            SelfTest.Check(Math.Abs(memoryAfter - memoryBefore) < 8L * 1024 * 1024
                && cFormat && cDecoded == aDecoded,
                "memory telemetry: a third identical run retains < 8 MB between GCs (leak detector)",
                "delta " + (memoryAfter - memoryBefore).ToString("N0", CultureInfo.InvariantCulture) + " bytes");

            // ==============================================================
            // 3. CaptureBuffer: 370k samples into a 1000-sample ring.
            // ==============================================================
            var ring = new CaptureBuffer(1000, CaptureOverflowPolicy.DropOldest, 1000.0, "soak", null);
            int appendedTotal = 0;
            var chunk37 = new double[37];
            for (int c = 0; c < 10000; c++)
            {
                for (int i = 0; i < chunk37.Length; i++) chunk37[i] = appendedTotal + i;
                appendedTotal += chunk37.Length;
                ring.Append(chunk37);
            }
            CaptureSnapshot newest = ring.Snapshot();
            bool ringContent = newest.Samples.Length == 1000;
            if (ringContent)
            {
                for (int i = 0; i < 1000; i++)
                {
                    if (newest.Samples[i] != appendedTotal - 1000 + i) { ringContent = false; break; }
                }
            }
            SelfTest.Check(newest.TotalAppended == 370000 && newest.DroppedCount == 369000 && ringContent,
                "ring soak: 370,000 samples into a 1000-sample ring — exact accounting, newest 1000 retained",
                "appended " + newest.TotalAppended + ", dropped " + newest.DroppedCount
                    + ", len " + newest.Samples.Length);

            var capped = new CaptureBuffer(500, CaptureOverflowPolicy.StopWhenFull, 1000.0, "soak", null);
            var chunk700 = new double[700];
            for (int i = 0; i < chunk700.Length; i++) chunk700[i] = i;
            capped.Append(chunk700);
            CaptureSnapshot kept = capped.Snapshot();
            bool keptContent = kept.Samples.Length == 500;
            if (keptContent)
            {
                for (int i = 0; i < 500; i++)
                {
                    if (kept.Samples[i] != i) { keptContent = false; break; }
                }
            }
            SelfTest.Check(kept.TotalAppended == 700 && kept.DroppedCount == 200 && keptContent
                && kept.IsFull,
                "ring soak: StopWhenFull keeps the FIRST 500 of 700, drops 200, honest flags",
                "appended " + kept.TotalAppended + ", dropped " + kept.DroppedCount);

            // ==============================================================
            // 4. TerminalBuffer: 1000 x 100 B chunks against a 64 KB budget.
            // ==============================================================
            var terminal = new TerminalBuffer();
            terminal.ByteBudget = TerminalBuffer.MinimumByteBudget;   // 65536
            var chunk100 = new byte[100];
            for (int i = 0; i < 1000; i++) terminal.Append(Direction.Rx, chunk100, chunk100.Length);
            long retained = 0;
            List<TerminalChunk> chunks = terminal.Snapshot();
            foreach (TerminalChunk c in chunks) retained += c.ByteLength;
            SelfTest.Check(retained == 65500 && chunks.Count == 655
                && terminal.DroppedBytes == 34500 && terminal.DroppedChunks == 345
                && terminal.TotalBytes == retained,
                "terminal soak: 1000 x 100 B chunks vs a 64 KB budget — 655 chunks retained, 345 dropped, bytes balance",
                "retained " + retained + "B in " + chunks.Count + " chunks, dropped "
                    + terminal.DroppedBytes + "B in " + terminal.DroppedChunks + " chunks");

            // ==============================================================
            // 5. RxAggregator: interleaved push/drain (the live UI pattern)
            //    and a hard overflow with exact accounting.
            // ==============================================================
            var aggregator = new RxAggregator(64 * 1024);
            var batch10k = new byte[10000];
            long drainedTotal = 0;
            for (int i = 0; i < 100; i++)
            {
                aggregator.Push(batch10k, batch10k.Length);
                drainedTotal += aggregator.Drain(32000).Data.Length;
            }
            SelfTest.Check(aggregator.TotalReceived == 1000000 && aggregator.TotalDropped == 0
                && aggregator.Pending == 0 && drainedTotal == 1000000,
                "rx soak: 100 interleaved push/drain rounds — 1,000,000 bytes received, zero dropped, zero pending",
                "received " + aggregator.TotalReceived + ", dropped " + aggregator.TotalDropped
                    + ", pending " + aggregator.Pending + ", drained " + drainedTotal);

            var flooding = new RxAggregator(64 * 1024);
            var batch100k = new byte[100000];
            flooding.Push(batch100k, batch100k.Length);
            RxBatch overflowBatch = flooding.Drain(int.MaxValue);
            SelfTest.Check(flooding.TotalDropped == 34464 && overflowBatch.Data.Length == 65536
                && flooding.Pending == 0,
                "rx soak: a 100 KB flood into a 64 KB ceiling drops the OLDEST 34,464 B — newest 65,536 B arrive",
                "dropped " + flooding.TotalDropped + ", drained " + overflowBatch.Data.Length);

            // ==============================================================
            // 6. SendHistory: 1000 entries into a 200-cap history.
            // ==============================================================
            var history = new SendHistory(200);
            for (int i = 0; i < 1000; i++) history.Add("cmd" + i.ToString(CultureInfo.InvariantCulture));
            SelfTest.Check(history.Count == 200 && history.Entries[0] == "cmd999"
                && history.Entries[199] == "cmd800" && history.NavigateUp() == "cmd999",
                "history soak: 1000 entries into a 200 cap — newest kept (cmd999..cmd800), navigation alive",
                "count " + history.Count + ", first " + history.Entries[0] + ", last " + history.Entries[199]);

            // ==============================================================
            // 7. StftStreamer: chunk-size independence + OVERLAP isolation
            //    (two streamers fed interleaved vs references fed whole).
            // ==============================================================
            var signal = new double[10000];
            for (int i = 0; i < signal.Length; i++) signal[i] = Math.Sin(i * 0.01) * 0.8;
            var whole = new StftStreamer(1024, 512, WindowKind.Hann, 48000.0);
            List<double[]> wholeRows = whole.Feed(signal, 0, signal.Length);
            SelfTest.Check(whole.FramesEmitted == 18 && wholeRows.Count == 18,
                "stft soak: 10,000 samples @ fft 1024 / hop 512 -> exactly 18 frames",
                "frames " + whole.FramesEmitted);

            var splitRandom = new Random(20260925);
            var evenChunks = new List<double[]>();
            var oddChunks = new List<double[]>();
            int cursor = 0;
            while (cursor < signal.Length)
            {
                int len = Math.Min(splitRandom.Next(1, 1500), signal.Length - cursor);
                var piece = new double[len];
                Array.Copy(signal, cursor, piece, 0, len);
                if (evenChunks.Count == oddChunks.Count) evenChunks.Add(piece);
                else oddChunks.Add(piece);
                cursor += len;
            }
            var streamerA = new StftStreamer(1024, 512, WindowKind.Hann, 48000.0);
            var streamerB = new StftStreamer(1024, 512, WindowKind.Hann, 48000.0);
            var rowsA = new List<double[]>();
            var rowsB = new List<double[]>();
            for (int i = 0; i < evenChunks.Count; i++)
            {
                rowsA.AddRange(streamerA.Feed(evenChunks[i], 0, evenChunks[i].Length));
                if (i < oddChunks.Count)
                {
                    rowsB.AddRange(streamerB.Feed(oddChunks[i], 0, oddChunks[i].Length));
                }
            }
            int evenTotal = 0;
            for (int i = 0; i < evenChunks.Count; i++) evenTotal += evenChunks[i].Length;
            var evenConcat = new double[evenTotal];
            int fill = 0;
            foreach (double[] c in evenChunks)
            {
                Array.Copy(c, 0, evenConcat, fill, c.Length);
                fill += c.Length;
            }
            var referenceA = new StftStreamer(1024, 512, WindowKind.Hann, 48000.0);
            List<double[]> refRowsA = referenceA.Feed(evenConcat, 0, evenConcat.Length);
            bool isolation = rowsA.Count == refRowsA.Count && rowsB.Count >= 0
                && streamerA.FramesEmitted == referenceA.FramesEmitted;
            if (isolation && rowsA.Count > 0)
            {
                double[] firstA = rowsA[0];
                double[] firstRef = refRowsA[0];
                double[] lastA = rowsA[rowsA.Count - 1];
                double[] lastRef = refRowsA[refRowsA.Count - 1];
                for (int k = 0; k < firstA.Length; k++)
                {
                    if (firstA[k] != firstRef[k] || lastA[k] != lastRef[k]) { isolation = false; break; }
                }
            }
            SelfTest.Check(isolation,
                "stft overlap: two streamers fed INTERLEAVED are bit-identical to references fed whole (isolation)",
                "A " + rowsA.Count + " frames vs ref " + refRowsA.Count);

            // ==============================================================
            // 8. PersistenceMap: 2000 windows, then an exact decay.
            // ==============================================================
            var map = new PersistenceMap(32, 64, -2.0, 2.0);
            var window64 = new double[64];
            for (int win = 0; win < 2000; win++)
            {
                for (int i = 0; i < window64.Length; i++)
                {
                    window64[i] = Math.Sin((win * 64 + i) * 0.001);
                }
                map.AddWindow(window64);
            }
            double mapMax = map.Max();
            map.Decay(0.5);
            SelfTest.Check(map.TotalHits == 128000 && map.DroppedSamples == 0
                && map.Grid.GetLength(0) == 64 && map.Grid.GetLength(1) == 32
                && mapMax > 0.0 && map.Max() == mapMax * 0.5,
                "persistence soak: 2000 x 64 samples — 128,000 hits, grid bounded, decay halves exactly",
                "hits " + map.TotalHits + ", dropped " + map.DroppedSamples + ", max " + mapMax
                    + " -> " + map.Max());

            // ==============================================================
            // 9. WorkbenchHub: 20,000 busy switches + event idempotence +
            //    exclusive resource claims.
            // ==============================================================
            var hub = new WorkbenchHub();
            for (int cycle = 0; cycle < 2500; cycle++)
            {
                foreach (WorkbenchInstruments.Instrument instrument in WorkbenchInstruments.All)
                {
                    hub.SetBusy(instrument.Id, true, "soak");
                    hub.SetBusy(instrument.Id, true, "soak");      // idempotent repeat
                    hub.SetBusy(instrument.Id, false, null);
                }
            }
            bool allIdle = true;
            foreach (WorkbenchInstruments.Instrument instrument in WorkbenchInstruments.All)
            {
                if (hub.IsBusy(instrument.Id) || hub.BusyReason(instrument.Id) != null) allIdle = false;
            }
            int events = 0;
            hub.BusyChanged += delegate(object sender, BusyChangedEventArgs e)
            {
                if (e.InstrumentId == WorkbenchInstruments.Oscilloscope) events++;
            };
            for (int cycle = 0; cycle < 100; cycle++)
            {
                hub.SetBusy(WorkbenchInstruments.Oscilloscope, true, "window");
                hub.SetBusy(WorkbenchInstruments.Oscilloscope, true, "window");
                hub.SetBusy(WorkbenchInstruments.Oscilloscope, false, null);
            }
            SelfTest.Check(allIdle && events == 200,
                "workbench soak: 20,000 busy switches leave all 8 instruments idle; idempotent repeats fire no events (200/200)",
                "events " + events);

            string currentOwner;
            bool claim1 = hub.TryClaim("soak-resource", WorkbenchInstruments.Oscilloscope, out currentOwner);
            bool claim2 = hub.TryClaim("soak-resource", WorkbenchInstruments.SignalLab, out currentOwner);
            string ownerAfterRefusal = currentOwner;   // claim3 would overwrite this
            bool wrongRelease = hub.Release("soak-resource", WorkbenchInstruments.SignalLab);
            bool rightRelease = hub.Release("soak-resource", WorkbenchInstruments.Oscilloscope);
            bool claim3 = hub.TryClaim("soak-resource", WorkbenchInstruments.SignalLab, out currentOwner);
            bool release3 = hub.Release("soak-resource", WorkbenchInstruments.SignalLab);
            SelfTest.Check(claim1 && !claim2 && ownerAfterRefusal == WorkbenchInstruments.Oscilloscope
                && !wrongRelease && rightRelease && claim3 && release3
                && hub.ClaimOwner("soak-resource") == null,
                "workbench claims: exclusive, owner-tracked, wrong-owner release refused, re-claim after release works",
                "owner after refusal '" + ownerAfterRefusal + "'");

            // ==============================================================
            // 10. Decoder switch soak: ONE shared instance, 2000 rapid
            //     source switches — every result equals a fresh decode.
            // ==============================================================
            var uart = new UartDecoder();
            var captureA = SoakUartWords(new int[] { 0x45 });
            var captureBWords = new uint[4000];
            var captureBRandom = new Random(20260926);
            for (int i = 0; i < captureBWords.Length; i++) captureBWords[i] = (uint)captureBRandom.Next();
            var captureB = new LogicCapture(captureBWords, 1000000.0, ChannelCatalog.DigitalInputCount);
            DecoderResult refA = new UartDecoder().Decode(captureA, SoakUartConfig());
            DecoderResult refB = new UartDecoder().Decode(captureB, SoakUartConfig());
            bool switchStable = true;
            for (int i = 0; i < 2000; i++)
            {
                DecoderResult a = uart.Decode(i % 2 == 0 ? captureA : captureB, SoakUartConfig());
                DecoderResult reference = i % 2 == 0 ? refA : refB;
                if (a.Error != null || a.Rows.Count != reference.Rows.Count
                    || (a.Rows.Count > 0
                        && (a.Rows[0].Text != reference.Rows[0].Text
                            || a.Rows[a.Rows.Count - 1].Text != reference.Rows[a.Rows.Count - 1].Text)))
                {
                    switchStable = false;
                    break;
                }
            }
            SelfTest.Check(switchStable,
                "decoder switch soak: 2000 rapid source switches on ONE instance — every decode equals a fresh decode",
                "refA rows " + refA.Rows.Count + ", refB rows " + refB.Rows.Count);
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static void DecodeFaulted(byte[] faulted, int sliceSeed,
            out int decoded, out int corrupt, out long droppedBytes, out bool formatOk)
        {
            formatOk = true;
            var decoder = new FrameDecoder();
            var random = new Random(sliceSeed);
            int pos = 0;
            while (pos < faulted.Length)
            {
                int take = Math.Min(random.Next(1, 998), faulted.Length - pos);
                List<DecodedFrame> frames = decoder.Push(faulted, pos, take);
                pos += take;
                foreach (DecodedFrame frame in frames)
                {
                    if (frame.Payload.Length > FrameCodec.MaxPayload
                        || frame.Sequence < 0 || frame.Sequence > 65535)   // R91: wraps
                    {
                        formatOk = false;
                    }
                }
            }
            decoded = decoder.FramesDecoded;
            corrupt = decoder.CorruptFrames;
            droppedBytes = decoder.DroppedBytes;
        }

        /// <summary>One idle-padded UART byte frame on lane 0 (100 kbaud @ 1 MS/s).</summary>
        private static LogicCapture SoakUartWords(int[] bytes)
        {
            var bits = new List<int>();
            for (int i = 0; i < 50; i++) bits.Add(1);
            foreach (int value in bytes)
            {
                bits.Add(0);
                for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                bits.Add(1);
            }
            for (int i = 0; i < 50; i++) bits.Add(1);
            var words = new uint[bits.Count * 10];
            int index = 0;
            foreach (int bit in bits)
            {
                for (int r = 0; r < 10; r++, index++) words[index] = bit == 0 ? 0u : 1u;
            }
            return new LogicCapture(words, 1000000.0, ChannelCatalog.DigitalInputCount);
        }

        private static DecoderConfig SoakUartConfig()
        {
            var config = new DecoderConfig();
            config.MapPin(UartDecoder.RxPin, 0);
            config.SetOption(UartDecoder.BaudOption, "100000");
            return config;
        }
    }

    // ====================================================================
    // Stage 8.4: error-proofing — every PARSE boundary and every EXTERNAL
    // edge answers malformed input with an honest, documented outcome
    // (null / false / ArgumentException with a plain-language message),
    // never a silent garbage value and never an unexpected exception type.
    // Companions: App.xaml.cs now wires all three global exception
    // handlers (UI thread / non-UI threads / unobserved tasks), guarded
    // by static check #24.
    // ====================================================================
    internal static class ErrorProofingTests
    {
        public static void Run()
        {
            SelfTest.Section("Hardening/error-proofing (8.4)");

            // ---- JSON file edge: null on every bad state, never a throw --
            string dir = Path.Combine(Path.GetTempPath(),
                "OcsFFT-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                string missing = Path.Combine(dir, "missing.json");
                string empty = Path.Combine(dir, "empty.json");
                File.WriteAllText(empty, "", Encoding.UTF8);
                string invalid = Path.Combine(dir, "invalid.json");
                File.WriteAllText(invalid, "{not json", Encoding.UTF8);
                string arrayRoot = Path.Combine(dir, "array.json");
                File.WriteAllText(arrayRoot, "[1, 2, 3]", Encoding.UTF8);
                string valid = Path.Combine(dir, "valid.json");
                File.WriteAllText(valid, "{\"baud\": 115200}", Encoding.UTF8);

                SelfTest.Check(JsonDict.ReadFile(missing) == null
                    && JsonDict.ReadFile(empty) == null
                    && JsonDict.ReadFile(invalid) == null
                    && JsonDict.ReadFile(arrayRoot) == null,
                    "json file edge: missing/empty/invalid/non-object root -> null (never a throw)");
                Dictionary<string, object> readBack = JsonDict.ReadFile(valid);
                SelfTest.Check(readBack != null
                    && Dicts.AsInt(readBack, "baud", 0) == 115200,
                    "json file edge: a valid file reads back its values");
            }
            finally
            {
                Directory.Delete(dir, true);
            }

            // ---- JSON primitive: empty -> null; Write/Read symmetric ------
            SelfTest.Check(Json.Read("") == null && Json.Read(null) == null,
                "json primitive: empty and null text -> null (documented)");
            var scalars = new Dictionary<string, object>();
            scalars["a"] = 0.5;
            scalars["b"] = 7;
            scalars["c"] = "text";
            scalars["d"] = true;
            var scalarsBack = (Dictionary<string, object>)Json.Read(Json.Write(scalars));
            SelfTest.Check(scalarsBack != null && scalarsBack.Count == 4
                && scalarsBack["a"] is double && (double)scalarsBack["a"] == 0.5
                && scalarsBack["b"] is int && (int)scalarsBack["b"] == 7
                && Equals(scalarsBack["c"], "text") && Equals(scalarsBack["d"], true),
                "json round-trip: double/int/string/bool survive Write -> Read unchanged");

            // ---- WAV import: a valid file parses exactly -------------------
            var wav = new List<byte>();
            wav.AddRange(Encoding.ASCII.GetBytes("RIFF"));
            wav.AddRange(BitConverter.GetBytes(4 + 24 + 8 + 8));   // fileSize - 8
            wav.AddRange(Encoding.ASCII.GetBytes("WAVE"));
            wav.AddRange(Encoding.ASCII.GetBytes("fmt "));
            wav.AddRange(BitConverter.GetBytes(16));
            wav.AddRange(BitConverter.GetBytes((short)1));          // PCM
            wav.AddRange(BitConverter.GetBytes((short)1));          // mono
            wav.AddRange(BitConverter.GetBytes(48000));
            wav.AddRange(BitConverter.GetBytes(96000));             // byte rate
            wav.AddRange(BitConverter.GetBytes((short)2));          // block align
            wav.AddRange(BitConverter.GetBytes((short)16));         // bits
            wav.AddRange(Encoding.ASCII.GetBytes("data"));
            wav.AddRange(BitConverter.GetBytes(8));
            foreach (int sample in new int[] { 16384, -32768, 0, 32767 })
            {
                wav.AddRange(BitConverter.GetBytes((short)sample));
            }
            WaveFile wave = WaveImport.FromWav(wav.ToArray());
            SelfTest.Check(wave != null && wave.SampleRateHz == 48000 && wave.Channels == 1
                && wave.BitsPerSample == 16 && !wave.IsFloat && wave.Samples.Length == 4
                && wave.Samples[0] == 0.5 && wave.Samples[1] == -1.0 && wave.Samples[2] == 0.0
                && wave.Samples[3] == 32767 / 32768.0,
                "wav import: valid PCM16 mono 48 kHz parses exactly (int16 -> /32768 normalization)");

            // ---- WAV import: every malformed input -> ArgumentException ---
            var riffBadTag = new List<byte>();
            riffBadTag.AddRange(Encoding.ASCII.GetBytes("RIFF"));
            riffBadTag.AddRange(BitConverter.GetBytes(4));
            riffBadTag.AddRange(Encoding.ASCII.GetBytes("WAVX"));
            var truncatedFmt = new List<byte>();
            truncatedFmt.AddRange(Encoding.ASCII.GetBytes("RIFF"));
            truncatedFmt.AddRange(BitConverter.GetBytes(4 + 24));
            truncatedFmt.AddRange(Encoding.ASCII.GetBytes("WAVEfmt "));
            truncatedFmt.AddRange(BitConverter.GetBytes(100));     // declares 100, holds 0
            string[] wavNames = { "null", "4 bytes", "bad tag", "truncated chunk",
                "format 99", "12-bit PCM", "no data chunk" };
            byte[][] wavCases =
            {
                null,
                new byte[4],
                riffBadTag.ToArray(),
                truncatedFmt.ToArray(),
                BuildWav(99, 1, 48000, 16, 2, new int[] { 0 }),
                BuildWav(1, 1, 48000, 12, 2, new int[] { 0 }),
                BuildWav(1, 1, 48000, 16, 2, null),   // fmt only, no data
            };
            string wavProblem = null;
            for (int i = 0; i < wavCases.Length; i++)
            {
                string problem = WavProblem(wavCases[i]);
                if (problem != null && wavProblem == null)
                {
                    wavProblem = wavNames[i] + ": " + problem;
                }
            }
            SelfTest.Check(wavProblem == null,
                "wav import: 7 malformed inputs all rejected with ArgumentException (plain language, no other type)",
                wavProblem ?? "");

            // ---- CSV import: round-trip + malformed battery ----------------
            double[] table = { 0.5, -1.25, 0.0, 123.456 };
            double[] tableBack = WaveImport.FromCsv(WaveImport.ToCsv(table));
            bool csvRoundTrip = tableBack.Length == table.Length;
            if (csvRoundTrip)
            {
                for (int i = 0; i < table.Length; i++)
                {
                    if (table[i] != tableBack[i]) { csvRoundTrip = false; break; }
                }
            }
            SelfTest.Check(csvRoundTrip,
                "csv import: ToCsv -> FromCsv round-trip bit-exact (invariant R)");

            string[] csvNames = { "3 columns", "index break", "single after two-column",
                "invalid number", "header-only tolerated" };
            string[] csvCases =
            {
                "1, 2, 3",
                "0, 1\n2, 3",
                "0, 1\n5",
                "0, abc",
                "abc, def",
            };
            string csvProblem = null;
            for (int i = 0; i < csvCases.Length; i++)
            {
                string problem = CsvProblem(csvCases[i], i == 4);
                if (problem != null && csvProblem == null)
                {
                    csvProblem = csvNames[i] + ": " + problem;
                }
            }
            SelfTest.Check(csvProblem == null,
                "csv import: 4 malformed inputs -> ArgumentException with line numbers; a header-only file -> empty (tolerated)",
                csvProblem ?? "");

            // ---- expression evaluator: the Try boundary never throws ------
            string[] badExpressions = { "2*(3+t", "1+", "", "foo(t)" };
            bool allRefused = true;
            string firstError = null;
            foreach (string expression in badExpressions)
            {
                double result;
                string error;
                if (ExpressionEvaluator.TryEvaluate(expression, 0.0, 0.0, 1.0, out result, out error)
                    || error == null)
                {
                    allRefused = false;
                    if (firstError == null) firstError = "'" + expression + "' was not refused";
                }
                else if (firstError == null)
                {
                    firstError = error;
                }
            }
            SelfTest.Check(allRefused,
                "expression TryEvaluate: malformed expressions -> false + a plain-language error",
                firstError ?? "");
            double good;
            string goodError;
            SelfTest.Check(
                ExpressionEvaluator.TryEvaluate("sin(t)", 0.0, 0.0, 1.0, out good, out goodError)
                    && good == 0.0
                    && ExpressionEvaluator.TryEvaluate("2+3*4^2", 0.0, 0.0, 1.0, out good, out goodError)
                    && good == 50.0,
                "expression TryEvaluate: valid expressions evaluate exactly");
            var mathRandom = new Random(20260927);
            var fuzzChars = "()+-*/^, .0123456789abginorst".ToCharArray();
            var fuzzText = new StringBuilder();
            int fuzzFailures = 0;
            string fuzzFirst = null;
            for (int i = 0; i < 300; i++)
            {
                fuzzText.Length = 0;
                int length = 1 + mathRandom.Next(24);
                for (int c = 0; c < length; c++)
                {
                    fuzzText.Append(fuzzChars[mathRandom.Next(fuzzChars.Length)]);
                }
                double result;
                string error;
                try
                {
                    ExpressionEvaluator.TryEvaluate(fuzzText.ToString(), 0.0, 0.0, 1.0,
                        out result, out error);
                }
                catch (Exception ex)
                {
                    fuzzFailures++;
                    if (fuzzFirst == null) fuzzFirst = "'" + fuzzText + "' -> " + ex.GetType().Name;
                }
            }
            SelfTest.Check(fuzzFailures == 0,
                "expression fuzz: 300 random strings through TryEvaluate — zero exceptions escape the boundary",
                fuzzFirst ?? "");

            // ---- capture file: a missing file is the documented exception --
            string absent = Path.Combine(Path.GetTempPath(),
                "ocsfft-absent-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".enfcap");
            bool threwMissing = false;
            try { CaptureFile.Load(absent); }
            catch (FileNotFoundException) { threwMissing = true; }
            catch (Exception) { }
            SelfTest.Check(threwMissing,
                "capture file: a missing path -> FileNotFoundException (the documented contract)");

            // ---- defensive edges: null/empty inputs are no-ops -------------
            var aggregator = new RxAggregator();
            var terminal = new TerminalBuffer();
            var frameDecoder = new FrameDecoder();
            var ring = new CaptureBuffer(10, CaptureOverflowPolicy.DropOldest, 1000.0, "edge", null);
            bool defensiveOk = true;
            string defensiveProblem = null;
            try
            {
                aggregator.Push(null, 0);
                aggregator.Push(new byte[0], 0);
                if (terminal.Append(Direction.Rx, null, 0) != null || terminal.ChunkCount != 0)
                {
                    defensiveOk = false; defensiveProblem = "terminal";
                }
                if (frameDecoder.Push(new byte[0], 0, 0).Count != 0)
                {
                    defensiveOk = false; defensiveProblem = "decoder";
                }
                ring.Append(null);
                ring.Append(new double[0]);
            }
            catch (Exception ex)
            {
                defensiveOk = false;
                defensiveProblem = ex.GetType().Name;
            }
            SelfTest.Check(defensiveOk && aggregator.TotalReceived == 0
                && ring.Snapshot().TotalAppended == 0,
                "defensive edges: null/empty pushes are no-ops on every flood guard (Rx/Terminal/Decoder/Ring)",
                defensiveProblem ?? "");

            // ---- config boundaries: programmer errors throw, loudly --------
            bool configBoundary = false;
            var config = new DecoderConfig();
            try { config.SetOption(" ", "x"); }
            catch (ArgumentException) { configBoundary = true; }
            try { config.MapPin("rx", 16); configBoundary = false; }
            catch (ArgumentOutOfRangeException) { }
            try { config.MapPin("rx", -1); configBoundary = false; }
            catch (ArgumentOutOfRangeException) { }
            SelfTest.Check(configBoundary,
                "config boundaries: blank option key -> ArgumentException; lane -1/16 -> ArgumentOutOfRangeException");
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        /// <summary>Build a minimal WAV; dataNull = fmt only (no data chunk).</summary>
        private static byte[] BuildWav(int format, int channels, int rate, int bits,
            int blockAlign, int[] data)
        {
            var wav = new List<byte>();
            wav.AddRange(Encoding.ASCII.GetBytes("RIFF"));
            wav.AddRange(BitConverter.GetBytes(4 + 24 + (data == null ? 0 : 8 + 2 * data.Length)));
            wav.AddRange(Encoding.ASCII.GetBytes("WAVE"));
            wav.AddRange(Encoding.ASCII.GetBytes("fmt "));
            wav.AddRange(BitConverter.GetBytes(16));
            wav.AddRange(BitConverter.GetBytes((short)format));
            wav.AddRange(BitConverter.GetBytes((short)channels));
            wav.AddRange(BitConverter.GetBytes(rate));
            wav.AddRange(BitConverter.GetBytes(rate * channels * bits / 8));
            wav.AddRange(BitConverter.GetBytes((short)blockAlign));
            wav.AddRange(BitConverter.GetBytes((short)bits));
            if (data != null)
            {
                wav.AddRange(Encoding.ASCII.GetBytes("data"));
                wav.AddRange(BitConverter.GetBytes(2 * data.Length));
                foreach (int sample in data)
                {
                    wav.AddRange(BitConverter.GetBytes((short)sample));
                }
            }
            return wav.ToArray();
        }

        /// <summary>Null = rejected with ArgumentException (as documented).</summary>
        private static string WavProblem(byte[] bytes)
        {
            try
            {
                WaveImport.FromWav(bytes);
                return "no exception";
            }
            catch (ArgumentException) { return null; }
            catch (Exception ex) { return ex.GetType().Name; }
        }

        /// <summary>Null = the documented outcome (reject OR tolerate, per expectEmpty).</summary>
        private static string CsvProblem(string text, bool expectEmpty)
        {
            try
            {
                double[] values = WaveImport.FromCsv(text);
                if (expectEmpty) return values.Length == 0 ? null : "returned " + values.Length + " values";
                return "no exception";
            }
            catch (ArgumentException) { return expectEmpty ? "ArgumentException" : null; }
            catch (Exception ex) { return ex.GetType().Name; }
        }
    }

    // ====================================================================
    // Stage 8.5: responsiveness — the UI-freeze watchdog (deterministic,
    // virtual-clock), the per-frame budgets, and a benchmark smoke suite
    // with GENEROUS floors (20-100x below typical) whose detail lines are
    // measured telemetry. Wall-clock FPS of the rendered UI belongs to
    // the App; everything assertable deterministically lives here.
    // ====================================================================
    internal static class ResponsivenessTests
    {
        public static void Run()
        {
            SelfTest.Section("Hardening/responsiveness (8.5)");

            // ---- UI-freeze watchdog: deterministic virtual-clock tests ----
            long now = 0;
            var watchdog = new UiFreezeWatchdog(500.0, delegate { return now; });
            int started = 0, ended = 0;
            double lastEndedDuration = -1.0;
            watchdog.FrozenStarted += delegate(object sender, UiFreezeEventArgs e) { started++; };
            watchdog.FrozenEnded += delegate(object sender, UiFreezeEventArgs e)
            {
                ended++;
                lastEndedDuration = e.DurationMs;
            };
            watchdog.Check();                    // gap 0
            now = 400; watchdog.Check();         // gap 400 <= 500
            SelfTest.Check(started == 0 && ended == 0 && !watchdog.IsFrozen,
                "watchdog: gaps below the threshold fire nothing");

            now = 600; watchdog.Check();         // gap 600 > 500 -> freeze
            now = 650; watchdog.Check();         // still frozen — no duplicate
            SelfTest.Check(started == 1 && watchdog.IsFrozen,
                "watchdog: a gap past the threshold freezes ONCE (no duplicate events)",
                "started " + started);

            now = 700; watchdog.Heartbeat();     // the recovery beat at t=700
            watchdog.Check();
            SelfTest.Check(ended == 1 && !watchdog.IsFrozen && lastEndedDuration == 700.0,
                "watchdog: recovery ends the freeze with the exact unresponsive interval (700 ms)",
                "ended " + ended + ", duration " + lastEndedDuration);

            now = 1300; watchdog.Check();        // refreeze (gap 600)
            now = 1400; watchdog.Heartbeat(); watchdog.Check();
            SelfTest.Check(started == 2 && ended == 2 && lastEndedDuration == 700.0,
                "watchdog: a second freeze/recover cycle reports independently (700 ms again)",
                "started " + started + ", ended " + ended + ", duration " + lastEndedDuration);

            bool rejectedZero = false, rejectedNegative = false, rejectedNan = false;
            try { new UiFreezeWatchdog(0.0, null); }
            catch (ArgumentOutOfRangeException) { rejectedZero = true; }
            try { new UiFreezeWatchdog(-5.0, null); }
            catch (ArgumentOutOfRangeException) { rejectedNegative = true; }
            try { new UiFreezeWatchdog(double.NaN, null); }
            catch (ArgumentOutOfRangeException) { rejectedNan = true; }
            SelfTest.Check(rejectedZero && rejectedNegative && rejectedNan,
                "watchdog: threshold 0 / negative / NaN rejected at the constructor");

            long fixedNow = 123456;
            var sharedWatchdog = new UiFreezeWatchdog(1000.0, delegate { return fixedNow; });
            bool threadProblem = false;
            var threads = new Thread[4];
            for (int t = 0; t < threads.Length; t++)
            {
                threads[t] = new Thread(delegate()
                {
                    try
                    {
                        for (int beat = 0; beat < 2000; beat++) sharedWatchdog.Heartbeat();
                    }
                    catch (Exception) { threadProblem = true; }
                });
            }
            for (int t = 0; t < threads.Length; t++) threads[t].Start();
            for (int t = 0; t < threads.Length; t++) threads[t].Join();
            sharedWatchdog.Check();
            SelfTest.Check(!threadProblem && !sharedWatchdog.IsFrozen,
                "watchdog: 8,000 concurrent heartbeats across 4 threads — thread-safe, no freeze flagged");

            // ---- frame budgets: the per-frame caps bind ------------------
            var aggregator = new RxAggregator(1024 * 1024);
            var flood = new byte[100000];
            aggregator.Push(flood, flood.Length);
            RxBatch capped = aggregator.Drain(1000);
            long pendingAfter = aggregator.Pending;
            SelfTest.Check(capped.Data.Length == 1000 && pendingAfter == 99000,
                "frame budget: Drain(1000) returns at most 1000 bytes — the rest stays queued (99,000)",
                "drained " + capped.Data.Length + ", pending " + pendingAfter);

            var terminal = new TerminalBuffer();
            var chunk100 = new byte[100];
            for (int i = 0; i < 100; i++) terminal.Append(Direction.Rx, chunk100, chunk100.Length);
            long skippedBytes;
            List<TerminalChunk> tail = terminal.Tail(1000, out skippedBytes);
            long tailBytes = 0;
            foreach (TerminalChunk c in tail) tailBytes += c.ByteLength;
            SelfTest.Check(tailBytes <= 1100 && skippedBytes == 10000 - tailBytes && skippedBytes > 0,
                "frame budget: Tail(1000) spends at most the budget plus one chunk — the rest skipped and accounted",
                "tail " + tailBytes + "B, skipped " + skippedBytes + "B");

            // ---- benchmark smoke: generous floors, measured telemetry ------
            var re = new double[4096];
            var im = new double[4096];
            var benchRandom = new Random(20260928);
            for (int i = 0; i < re.Length; i++) re[i] = benchRandom.NextDouble() * 2.0 - 1.0;
            for (int warm = 0; warm < 10; warm++) FftEngine.Forward(re, im);
            var fftClock = Stopwatch.StartNew();
            const int FftRuns = 100;
            for (int run = 0; run < FftRuns; run++) FftEngine.Forward(re, im);
            fftClock.Stop();
            double fftRate = FftRuns / fftClock.Elapsed.TotalSeconds;
            SelfTest.Check(fftRate > 25.0,
                "bench: FFT 4096 > 25 transforms/sec (floor; typical is hundreds+)",
                fftRate.ToString("F0", CultureInfo.InvariantCulture) + " transforms/sec");

            var benchWords = new uint[12000];
            var uartRandom = new Random(20260929);
            for (int i = 0; i < benchWords.Length; i++) benchWords[i] = (uint)uartRandom.Next();
            var benchCapture = new LogicCapture(benchWords, 1000000.0, ChannelCatalog.DigitalInputCount);
            var uartBench = new UartDecoder();
            var uartBenchConfig = new DecoderConfig();
            uartBenchConfig.MapPin(UartDecoder.RxPin, 0);
            uartBenchConfig.SetOption(UartDecoder.BaudOption, "100000");
            uartBench.Decode(benchCapture, uartBenchConfig);   // warmup
            var uartClock = Stopwatch.StartNew();
            const int UartRuns = 10;
            for (int run = 0; run < UartRuns; run++) uartBench.Decode(benchCapture, uartBenchConfig);
            uartClock.Stop();
            double uartRate = UartRuns / uartClock.Elapsed.TotalSeconds;
            SelfTest.Check(uartRate > 5.0,
                "bench: UART decode of 12k samples > 5 decodes/sec (floor)",
                uartRate.ToString("F0", CultureInfo.InvariantCulture) + " decodes/sec");

            const int CodecFrames = 20000;
            var codecPayload = new byte[8];
            var codecBuffer = new byte[15 * (CodecFrames + 2000)];
            int codecWarmOffset = 0;
            for (int seq = 0; seq < 2000; seq++)
            {
                byte[] warmFrame = FrameCodec.Encode(0x0A, seq, codecPayload);
                Buffer.BlockCopy(warmFrame, 0, codecBuffer, codecWarmOffset, warmFrame.Length);
                codecWarmOffset += warmFrame.Length;
            }
            var codecDecoder = new FrameDecoder();
            codecDecoder.Push(codecBuffer, 0, codecWarmOffset);
            var codecClock = Stopwatch.StartNew();
            int codecOffset = 0;
            for (int seq = 0; seq < CodecFrames; seq++)
            {
                byte[] frame = FrameCodec.Encode(0x0A, seq % 65536, codecPayload);
                Buffer.BlockCopy(frame, 0, codecBuffer, codecOffset, frame.Length);
                codecOffset += frame.Length;
            }
            int codecDecoded = codecDecoder.Push(codecBuffer, 0, codecOffset).Count;
            codecClock.Stop();
            double codecRate = CodecFrames / codecClock.Elapsed.TotalSeconds;
            SelfTest.Check(codecDecoded == CodecFrames && codecRate > 20000.0,
                "bench: codec encode+decode > 20,000 frames/sec (floor)",
                codecRate.ToString("N0", CultureInfo.InvariantCulture) + " frames/sec");

            var stftSignal = new double[102912];   // exactly 200 frames @ 1024/512
            for (int i = 0; i < stftSignal.Length; i++) stftSignal[i] = Math.Sin(i * 0.01);
            var stftWarm = new StftStreamer(1024, 512, WindowKind.Hann, 48000.0);
            stftWarm.Feed(stftSignal, 0, stftSignal.Length);
            var stftBench = new StftStreamer(1024, 512, WindowKind.Hann, 48000.0);
            var stftClock = Stopwatch.StartNew();
            stftBench.Feed(stftSignal, 0, stftSignal.Length);
            stftClock.Stop();
            double stftRate = stftSignal.Length / stftClock.Elapsed.TotalSeconds;
            SelfTest.Check(stftBench.FramesEmitted == 200 && stftRate > 500000.0,
                "bench: STFT 102,912 samples (200 frames) > 500,000 samples/sec (floor)",
                stftRate.ToString("N0", CultureInfo.InvariantCulture) + " samples/sec");
        }
    }

    // ====================================================================
    // Stage 8.6: the accuracy audit — golden vectors with INDEPENDENTLY
    // derived expectations (published tables, closed-form transforms,
    // exact-IEEE models computed before the test was written) across the
    // DSP chain: windows, FFT, STFT, the measurement chain, per-cycle
    // statistics, the trigger, and the SPI/I2C decoders (spec-built
    // signals, not replayed implementation output).
    // ====================================================================
    internal static class AccuracyTests
    {
        public static void Run()
        {
            SelfTest.Section("Hardening/accuracy audit (8.6)");

            // ---- windows: coefficients vs the PUBLISHED tables -----------
            bool tablesOk = CoeffsMatch(WindowKind.Hann, new double[] { 0.5, -0.5 })
                && CoeffsMatch(WindowKind.Hamming, new double[] { 0.54, -0.46 })
                && CoeffsMatch(WindowKind.BlackmanHarris,
                    new double[] { 0.35875, -0.48829, 0.14128, -0.01168 })
                && CoeffsMatch(WindowKind.FlatTop,
                    new double[] { 0.21557895, -0.41663158, 0.277263158, -0.083578947, -0.006947368 })
                && CoeffsMatch(WindowKind.Rect, new double[] { 1.0 });
            SelfTest.Check(tablesOk,
                "windows: Hann/Hamming/BH/FlatTop/Rect coefficients match the published tables exactly (BH c0 corrected to 0.35875 by this audit)");

            bool meanIsCg = true;
            for (int kind = 0; kind <= 4; kind++)
            {
                double mean = 0;
                for (int i = 0; i < 4096; i++)
                {
                    mean += WindowFunctions.Value((WindowKind)kind, i, 4096);
                }
                mean /= 4096.0;
                if (Math.Abs(mean - WindowFunctions.CoherentGain((WindowKind)kind)) > 1e-12)
                {
                    meanIsCg = false;
                }
            }
            SelfTest.Check(meanIsCg,
                "windows: the mean of every periodic window equals its coherent gain exactly (the amplitude calibration invariant)");

            // ---- flat-top flatness: the designed property, measured ------
            var flatWindow = new double[4096];
            for (int i = 0; i < flatWindow.Length; i++)
            {
                flatWindow[i] = WindowFunctions.Value(WindowKind.FlatTop, i, flatWindow.Length);
            }
            double worstFlatness = 0.0;
            for (int step = 0; step <= 4; step++)
            {
                double db = WindowResponseDb(flatWindow, step * 0.125);
                if (Math.Abs(db) > worstFlatness) worstFlatness = Math.Abs(db);
            }
            SelfTest.Check(worstFlatness < 0.02,
                "flat-top: response within ±0.02 dB across a half bin (the R95 audit measured ±0.005)",
                worstFlatness.ToString("F4", CultureInfo.InvariantCulture) + " dB");

            // ---- FFT: closed-form golden (tone + DC, exact bins) ----------
            const int Nf = 1024;
            var re = new double[Nf];
            var im = new double[Nf];
            for (int n = 0; n < Nf; n++)
            {
                re[n] = 0.25 + 0.7 * Math.Cos(2.0 * Math.PI * 100 * n / Nf);
            }
            FftEngine.Forward(re, im);
            double noise = 0.0;
            for (int k = 0; k < Nf; k++)
            {
                if (k == 0 || k == 100 || k == Nf - 100) continue;
                double magnitude = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                if (magnitude > noise) noise = magnitude;
            }
            SelfTest.Check(Math.Abs(re[0] - 256.0) < 1e-6 && Math.Abs(im[0]) < 1e-6
                && Math.Abs(re[100] - 358.4) < 1e-6 && Math.Abs(im[100]) < 1e-6
                && Math.Abs(re[Nf - 100] - 358.4) < 1e-6
                && noise < 1e-6,
                "fft golden: DC bin = 0.25N, tone bins = ±0.7N/2 exactly, every other bin < 1e-6 (closed form)",
                "noise bin " + noise.ToString("E2", CultureInfo.InvariantCulture));

            double parsevalSpectrum = 0.0, parsevalTime = 0.0;
            for (int k = 0; k < Nf; k++)
            {
                parsevalSpectrum += re[k] * re[k] + im[k] * im[k];
            }
            for (int n = 0; n < Nf; n++)
            {
                parsevalTime += (0.25 + 0.7 * Math.Cos(2.0 * Math.PI * 100 * n / Nf))
                    * (0.25 + 0.7 * Math.Cos(2.0 * Math.PI * 100 * n / Nf));
            }
            SelfTest.Check(Math.Abs(parsevalSpectrum - Nf * parsevalTime)
                < 1e-9 * Nf * parsevalTime,
                "fft golden: Parseval holds (sum|X|^2 = N·sum|x|^2, relative < 1e-9)");

            // ---- STFT: an exact-bin tone reads its true amplitude ---------
            var tone = new double[1024];
            for (int n = 0; n < tone.Length; n++) tone[n] = 0.5 * Math.Cos(2.0 * Math.PI * 100 * n / 1024);
            var streamer = new StftStreamer(1024, 512, WindowKind.Hann, 48000.0);
            List<double[]> rows = streamer.Feed(tone, 0, tone.Length);
            double expectedDb = 20.0 * Math.Log10(0.5);
            int peakBin = 0;
            for (int k = 1; k < rows[0].Length; k++)
            {
                if (rows[0][k] > rows[0][peakBin]) peakBin = k;
            }
            SelfTest.Check(rows.Count == 1 && peakBin == 100
                && Math.Abs(rows[0][100] - expectedDb) < 1e-6,
                "stft golden: a 0.5-amplitude tone at bin 100 reads "
                + expectedDb.ToString("F6", CultureInfo.InvariantCulture) + " dB at bin 100 (±1e-6)",
                "peak bin " + peakBin + ", "
                    + rows[0][peakBin].ToString("F6", CultureInfo.InvariantCulture) + " dB");

            // ---- measurement chain: displayed vs closed-form math --------
            var harmonicSignal = new double[4096];
            for (int n = 0; n < harmonicSignal.Length; n++)
            {
                harmonicSignal[n] = 0.7 * Math.Sin(2.0 * Math.PI * 100 * n / 4096)
                    + 0.21 * Math.Sin(2.0 * Math.PI * 200 * n / 4096)
                    + 0.07 * Math.Sin(2.0 * Math.PI * 300 * n / 4096);
            }
            SpectrumResult measured = SpectrumAnalyzer.Analyze(
                harmonicSignal, 4096.0, WindowKind.Rect, 8);
            SelfTest.Check(Math.Abs(measured.FundamentalHz - 100.0) < 1e-9
                && Math.Abs(measured.FundamentalAmplitude - 0.7) < 1e-9,
                "measurements: fundamental = 100.0 Hz @ 0.7 V exactly (displayed == computed)",
                measured.FundamentalHz.ToString("F6", CultureInfo.InvariantCulture) + " Hz, "
                    + measured.FundamentalAmplitude.ToString("F9", CultureInfo.InvariantCulture) + " V");
            SelfTest.Check(Math.Abs(measured.ThdPercent - 31.622776601683793) < 1e-9
                && Math.Abs(measured.TotalRms - 0.5191338940966964) < 1e-9
                && Math.Abs(measured.DcOffset) < 1e-12,
                "measurements: THD = sqrt(0.21^2+0.07^2)/0.7 = 31.6228 %, RMS = 0.519134 (closed form)",
                "thd " + measured.ThdPercent.ToString("F9", CultureInfo.InvariantCulture)
                    + "%, rms " + measured.TotalRms.ToString("F9", CultureInfo.InvariantCulture));

            // ---- DeepMeasure: per-cycle statistics on a perfect square ---
            var square = new double[1001];   // 1 low + 10 x (30 high, 70 low)
            for (int cycle = 0; cycle < 10; cycle++)
            {
                for (int i = 0; i < 30; i++) square[1 + cycle * 100 + i] = 1.0;
            }
            DeepMeasureResult deep = DeepMeasure.Analyze(square, 10000.0);
            bool globalOk = deep.CycleCount == 9
                && Math.Abs(deep.Vpp - 1.0) < 1e-12
                && Math.Abs(deep.Mean - 300.0 / 1001.0) < 1e-12
                && Math.Abs(deep.Rms - Math.Sqrt(300.0 / 1001.0)) < 1e-12;
            SelfTest.Check(globalOk,
                "deepmeasure: global stats on a 10-period square — 9 cycles, Vpp 1, mean 300/1001, rms sqrt(300/1001) (closed form)",
                "cycles " + deep.CycleCount + ", mean "
                    + deep.Mean.ToString("F9", CultureInfo.InvariantCulture));

            bool cyclesOk = deep.Cycles.Count == 9;
            if (cyclesOk)
            {
                foreach (DeepCycle cycle in deep.Cycles)
                {
                    if (cycle.StartIndex % 100 != 1
                        || Math.Abs(cycle.PeriodSeconds - 0.01) > 1e-12
                        || Math.Abs(cycle.FrequencyHz - 100.0) > 1e-9
                        || cycle.Duty == null || Math.Abs(cycle.Duty.Value - 0.3) > 1e-12
                        || Math.Abs(cycle.Mean - 0.3) > 1e-12
                        || Math.Abs(cycle.Rms - Math.Sqrt(0.3)) > 1e-12
                        || cycle.RiseSeconds == null || Math.Abs(cycle.RiseSeconds.Value - 8e-5) > 1e-12
                        || cycle.FallSeconds == null || Math.Abs(cycle.FallSeconds.Value - 8e-5) > 1e-12)
                    {
                        cyclesOk = false;
                        break;
                    }
                }
            }
            SelfTest.Check(cyclesOk,
                "deepmeasure: every cycle reports period 10 ms, 100 Hz, duty 30%, rise = fall = 80 us (interpolated edges)",
                deep.Cycles.Count + " cycles");

            // ---- trigger: closed-form crossings on a quantized sine ------
            var quantized = new double[4800];
            for (int i = 0; i < quantized.Length; i++)
            {
                quantized[i] = Math.Round(Math.Sin(2.0 * Math.PI * 1000 * i / 48000.0));
            }
            // R96: ENF's run caught a transcription slip — "falling level 0"
            // is the 0 -> -1 crossing at 29, not 21 (21 is the FALLING
            // LEVEL-1 crossing, 1 -> 0). All four crossings now locked, with
            // a self-naming detail line.
            int rising0 = EdgeTrigger.Find(quantized, 1, 0.0, TriggerEdge.Rising);
            int rising1 = EdgeTrigger.Find(quantized, 1, 1.0, TriggerEdge.Rising);
            int falling0 = EdgeTrigger.Find(quantized, 1, 0.0, TriggerEdge.Falling);
            int falling1 = EdgeTrigger.Find(quantized, 1, 1.0, TriggerEdge.Falling);
            SelfTest.Check(rising0 == 45 && rising1 == 5 && falling0 == 29 && falling1 == 21,
                "trigger golden: quantized 1 kHz sine — rising: 0 @ 45, 1 @ 5; falling: 0 @ 29, 1 @ 21 (all four crossings)",
                "rising " + rising0 + "/" + rising1 + ", falling " + falling0 + "/" + falling1);

            // ---- SPI: a spec-built mode-0 exchange decodes to the bytes --
            var mosiWords = BuildSpiWords(new int[] { 0xA5, 0x3C });
            var spiCapture = new LogicCapture(mosiWords, 1000000.0, ChannelCatalog.DigitalInputCount);
            DecoderResult spi = new SpiDecoder().Decode(spiCapture, SpiGoldenConfig(false));
            SelfTest.Check(spi.Error == null && spi.Rows.Count == 2
                && spi.Rows[0].Text == "0xA5" && spi.Rows[1].Text == "0x3C '<'",
                "spi golden: spec-built mode-0 MSB-first exchange -> 0xA5 then 0x3C '<'",
                spi.Error ?? ("rows " + spi.Rows.Count
                    + (spi.Rows.Count > 0 ? " first '" + spi.Rows[0].Text + "'" : "")));

            var lsbWords = BuildSpiWords(new int[] { 0x0F });
            var lsbCapture = new LogicCapture(lsbWords, 1000000.0, ChannelCatalog.DigitalInputCount);
            DecoderResult spiLsb = new SpiDecoder().Decode(lsbCapture, SpiGoldenConfig(true));
            SelfTest.Check(spiLsb.Error == null && spiLsb.Rows.Count == 1
                && spiLsb.Rows[0].Text == "0xF0",
                "spi golden: the same bits read LSB-first reverse into 0xF0 (bit-order independence)",
                spiLsb.Error ?? ("rows " + spiLsb.Rows.Count));

            // ---- I2C: a spec-built write transaction ----------------------
            var i2cWords = BuildI2cWords();
            var i2cCapture = new LogicCapture(i2cWords, 1000000.0, ChannelCatalog.DigitalInputCount);
            var i2cConfig = new DecoderConfig();
            i2cConfig.MapPin(I2cDecoder.SclPin, 0);
            i2cConfig.MapPin(I2cDecoder.SdaPin, 1);
            DecoderResult i2c = new I2cDecoder().Decode(i2cCapture, i2cConfig);
            SelfTest.Check(i2c.Error == null && i2c.Rows.Count == 2
                && i2c.Rows[0].Text == "0x50 W · ACK" && i2c.Rows[1].Text == "0x2A '*' · ACK",
                "i2c golden: spec-built transaction -> addr 0x50 W, data 0x2A '*', both ACKed",
                i2c.Error ?? ("rows " + i2c.Rows.Count
                    + (i2c.Rows.Count > 0 ? " first '" + i2c.Rows[0].Text + "'" : "")));
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static bool CoeffsMatch(WindowKind kind, double[] expected)
        {
            double[] actual = WindowFunctions.Coefficients(kind);
            if (actual.Length != expected.Length) return false;
            for (int i = 0; i < expected.Length; i++)
            {
                if (actual[i] != expected[i]) return false;
            }
            return true;
        }

        /// <summary>Window DTFT response at a fractional-bin offset, in dB vs coherent gain.</summary>
        private static double WindowResponseDb(double[] window, double deltaBins)
        {
            double re = 0.0, im = 0.0;
            for (int n = 0; n < window.Length; n++)
            {
                double angle = -2.0 * Math.PI * deltaBins * n / window.Length;
                re += window[n] * Math.Cos(angle);
                im += window[n] * Math.Sin(angle);
            }
            double cg = WindowFunctions.CoherentGain(WindowKind.FlatTop);
            double amp = Math.Sqrt(re * re + im * im) / (window.Length * cg);
            return 20.0 * Math.Log10(amp);
        }

        /// <summary>SPI mode-0 words: sclk lane 0, mosi lane 1, cs lane 3.</summary>
        private static uint[] BuildSpiWords(int[] bytes)
        {
            var words = new List<uint>();
            for (int i = 0; i < 8; i++) words.Add((1u << 3) | 1u);   // idle: cs high, data high
            foreach (int value in bytes)
            {
                for (int bit = 7; bit >= 0; bit--)
                {
                    int data = (value >> bit) & 1;
                    words.Add((uint)data << 1);                        // clk low,  cs low
                    words.Add((uint)data << 1);
                    words.Add(((uint)data << 1) | 1u);                 // rising edge here
                    words.Add(((uint)data << 1) | 1u);
                }
            }
            for (int i = 0; i < 8; i++) words.Add((1u << 3) | 1u);   // idle again
            return words.ToArray();
        }

        private static DecoderConfig SpiGoldenConfig(bool lsb)
        {
            var config = new DecoderConfig();
            config.MapPin(SpiDecoder.SclkPin, 0);
            config.MapPin(SpiDecoder.MosiPin, 1);
            config.MapPin(SpiDecoder.CsPin, 3);
            config.SetOption(SpiDecoder.CpolOption, "0");
            config.SetOption(SpiDecoder.CphaOption, "0");
            config.SetOption(SpiDecoder.BitOrderOption, lsb ? "lsb" : "msb");
            return config;
        }

        /// <summary>I2C words: scl lane 0, sda lane 1 — START, 0xA0+ACK, 0x2A+ACK, STOP.</summary>
        private static uint[] BuildI2cWords()
        {
            const uint scl = 1u, sda = 2u;
            var words = new List<uint>();
            for (int i = 0; i < 4; i++) words.Add(scl | sda);         // bus idle
            words.Add(scl | sda);                                     // START: sda falls
            words.Add(scl);                                           // ...while scl high
            foreach (int bit in new int[] { 1, 0, 1, 0, 0, 0, 0, 0, 0 })   // 0xA0 + ACK(0)
            {
                words.Add(bit == 1 ? sda : 0u);                        // clk low
                words.Add(bit == 1 ? sda : 0u);
                words.Add((bit == 1 ? sda : 0u) | scl);                // rising edge
                words.Add((bit == 1 ? sda : 0u) | scl);
            }
            foreach (int bit in new int[] { 0, 0, 1, 0, 1, 0, 1, 0, 0 })   // 0x2A + ACK(0)
            {
                words.Add(bit == 1 ? sda : 0u);
                words.Add(bit == 1 ? sda : 0u);
                words.Add((bit == 1 ? sda : 0u) | scl);
                words.Add((bit == 1 ? sda : 0u) | scl);
            }
            words.Add(scl);                                           // STOP: sda rises
            words.Add(scl | sda);                                     // ...while scl high
            for (int i = 0; i < 4; i++) words.Add(scl | sda);         // idle
            return words.ToArray();
        }
    }

    // ====================================================================
    // Epoch 1.1: the UNIFIED CAPTURE MODEL — one object carrying analog
    // channels AND digital groups (mixed-signal, per-block sample rates),
    // with metadata, annotations and the typed EVENT HOOK. .enfcap schema
    // v2: same container as v1 (magic + header JSON + payload + FNV-1a-64),
    // N analog blocks then M digital blocks; v1 files load transparently.
    // ====================================================================
    internal static class UnifiedCaptureTests
    {
        public static void Run()
        {
            SelfTest.Section("Data/unified capture v2 (E1.1)");

            string dir = Path.Combine(Path.GetTempPath(),
                "OcsFFT-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                // ---- the mixed-signal regression capture -----------------
                var capture = new UnifiedCapture();
                capture.CreatedUtc = new DateTime(2026, 9, 19, 12, 0, 0, DateTimeKind.Utc);
                capture.SourceType = "test/mixed";
                capture.SourceParams["seed"] = 42;
                capture.SourceParams["board"] = "rev-c";
                capture.TriggerDescription = "CH1 edge rising @ 0.0 V";
                capture.Notes = "mixed-signal regression capture";

                var ch1 = new AnalogChannel { Name = "CH1", SampleRateHz = 48000.0, Samples = new double[1000] };
                for (int i = 0; i < ch1.Samples.Length; i++) ch1.Samples[i] = Math.Sin(i * 0.01) * 2.5;
                var current = new AnalogChannel
                {
                    Name = "Current",
                    SampleRateHz = 12000.0,
                    Samples = new double[400],
                    ProbeScale = 10.0,
                    Unit = "A"
                };
                for (int i = 0; i < current.Samples.Length; i++) current.Samples[i] = i * 0.001;
                var la = new DigitalGroup
                {
                    Name = "LA",
                    SampleRateHz = 1000000.0,
                    Words = new uint[500],
                    LaneCount = 16
                };
                for (int i = 0; i < la.Words.Length; i++) la.Words[i] = (uint)(i * 3);
                capture.Analog.Add(ch1);
                capture.Analog.Add(current);
                capture.Digital.Add(la);

                capture.Annotations = new CaptureAnnotations();
                capture.Annotations.Points.Add(new CaptureAnnotation(0.01, "mark"));
                capture.Annotations.Regions.Add(new CaptureRegion(0.005, 0.02, "burst"));

                capture.AddEvent(0.001, "decode", "uart", "0x55 'U'");
                capture.Events[0].Lane = 1;
                capture.AddEvent(0.002, "measurement", "user", "Vpp 3.2");
                capture.Events[1].Channel = 0;
                capture.AddEvent(0.0035, "error", "i2c", "NACK");

                string path = Path.Combine(dir, "mixed.enfcap");
                CaptureFile.SaveUnified(path, capture);
                UnifiedCapture loaded = CaptureFile.LoadUnified(path);

                bool dataOk = loaded.Analog.Count == 2 && loaded.Digital.Count == 1
                    && loaded.Analog[0].Samples.Length == 1000
                    && loaded.Analog[1].Samples.Length == 400
                    && loaded.Digital[0].Words.Length == 500;
                if (dataOk)
                {
                    for (int i = 0; i < 1000; i++)
                    {
                        if (loaded.Analog[0].Samples[i] != ch1.Samples[i]) { dataOk = false; break; }
                    }
                    for (int i = 0; i < 400; i++)
                    {
                        if (loaded.Analog[1].Samples[i] != current.Samples[i]) { dataOk = false; break; }
                    }
                    for (int i = 0; i < 500; i++)
                    {
                        if (loaded.Digital[0].Words[i] != la.Words[i]) { dataOk = false; break; }
                    }
                }
                SelfTest.Check(dataOk
                    && loaded.Analog[0].Name == "CH1" && loaded.Analog[0].SampleRateHz == 48000.0
                    && loaded.Analog[1].Name == "Current" && loaded.Analog[1].SampleRateHz == 12000.0
                    && loaded.Analog[1].ProbeScale == 10.0 && loaded.Analog[1].Unit == "A"
                    && loaded.Digital[0].Name == "LA" && loaded.Digital[0].LaneCount == 16
                    && loaded.Digital[0].SampleRateHz == 1000000.0,
                    "v2 round-trip: 2 analog (different rates/lengths, x10 probe, unit A) + 1 digital group — bit-exact",
                    "analog " + loaded.Analog.Count + ", digital " + loaded.Digital.Count);

                SelfTest.Check(loaded.SourceType == "test/mixed"
                    && Dicts.AsInt(loaded.SourceParams, "seed", -1) == 42
                    && Dicts.AsString(loaded.SourceParams, "board", "") == "rev-c"
                    && loaded.TriggerDescription == "CH1 edge rising @ 0.0 V"
                    && loaded.Notes == "mixed-signal regression capture"
                    && Math.Abs((loaded.CreatedUtc - capture.CreatedUtc).TotalSeconds) < 0.001
                    && loaded.Annotations != null && loaded.Annotations.Count == 2,
                    "v2 round-trip: metadata — source type/params, trigger, notes, timestamp, annotations survive",
                    loaded.SourceType + " / notes '" + loaded.Notes + "'");

                SelfTest.Check(loaded.Events.Count == 3
                    && loaded.Events[0].TimeSeconds == 0.001 && loaded.Events[0].Kind == "decode"
                    && loaded.Events[0].Lane == 1
                    && loaded.Events[1].Kind == "measurement" && loaded.Events[1].Channel == 0
                    && loaded.Events[2].TimeSeconds == 0.0035 && loaded.Events[2].Label == "NACK",
                    "v2 round-trip: typed events survive with lane/channel associations");

                SelfTest.Check(loaded.PrimarySampleRateHz == 48000.0
                    && loaded.DurationSeconds == 400.0 / 12000.0,
                    "v2 derived: primary rate = first analog (48 kS/s); duration = longest block (400/12000 s)");

                List<CaptureEvent> window = loaded.EventsBetween(0.0015, 0.003);
                List<CaptureEvent> whole = loaded.EventsBetween(0.001, 0.0035);
                SelfTest.Check(window.Count == 1 && window[0].Kind == "measurement"
                    && whole.Count == 3,
                    "event query: EventsBetween is a closed interval and order-preserving");

                // ---- v1 back-compat: a v1 file loads transparently --------
                var v1 = new CaptureData
                {
                    SampleRateHz = 1000.0,
                    Samples = new double[100],
                    CreatedUtc = new DateTime(2026, 9, 19, 10, 0, 0, DateTimeKind.Utc),
                    SourceType = "synthetic/noise",
                    SourceParams = new Dictionary<string, object> { { "seed", 7 } }
                };
                for (int i = 0; i < v1.Samples.Length; i++) v1.Samples[i] = i * 0.05;
                v1.Annotations = new CaptureAnnotations();
                v1.Annotations.Points.Add(new CaptureAnnotation(0.05, "pt"));
                string v1Path = Path.Combine(dir, "legacy.enfcap");
                CaptureFile.Save(v1Path, v1);
                UnifiedCapture fromV1 = CaptureFile.LoadUnified(v1Path);
                bool v1Ok = fromV1.Analog.Count == 1 && fromV1.Digital.Count == 0
                    && fromV1.Analog[0].Name == "CH1" && fromV1.Analog[0].SampleRateHz == 1000.0
                    && fromV1.Analog[0].Samples.Length == 100
                    && fromV1.Analog[0].ProbeScale == 1.0 && fromV1.Analog[0].Unit == "V"
                    && Dicts.AsInt(fromV1.SourceParams, "seed", -1) == 7
                    && fromV1.Annotations != null && fromV1.Annotations.Count == 1;
                if (v1Ok)
                {
                    for (int i = 0; i < 100; i++)
                    {
                        if (fromV1.Analog[0].Samples[i] != v1.Samples[i]) { v1Ok = false; break; }
                    }
                }
                SelfTest.Check(v1Ok,
                    "v1 back-compat: a legacy file loads as a one-channel capture (CH1, defaults, params, annotations)",
                    "analog " + fromV1.Analog.Count);

                // ---- v1 bridges --------------------------------------------
                UnifiedCapture bridged = UnifiedCapture.FromAnalog(v1);
                CaptureData back = bridged.ToAnalog();
                SelfTest.Check(back.SampleRateHz == v1.SampleRateHz && back.Samples == v1.Samples
                    && back.SourceType == v1.SourceType && back.Annotations == v1.Annotations,
                    "bridge: FromAnalog -> ToAnalog preserves the v1 fields (arrays SHARED, not copied)");

                var logic = new LogicCapture(new uint[300], 2000000.0, 16);
                for (int i = 0; i < 300; i++) logic.Words[i] = (uint)(i % 65536);
                UnifiedCapture logicWrapped = UnifiedCapture.FromLogic(logic, null);
                LogicCapture logicBack = logicWrapped.ToLogic();
                bool logicOk = logicWrapped.Digital[0].Name == "LA"
                    && logicBack.SampleRateHz == 2000000.0 && logicBack.LaneCount == 16
                    && logicBack.SampleCount == 300;
                if (logicOk)
                {
                    for (int i = 0; i < 300; i++)
                    {
                        if (logicBack.Words[i] != logic.Words[i]) { logicOk = false; break; }
                    }
                }
                SelfTest.Check(logicOk,
                    "bridge: FromLogic (default name LA) -> ToLogic round-trips words, lanes, rate");

                // ---- event list semantics ----------------------------------
                var ordered = new UnifiedCapture();
                ordered.AddEvent(0.003, "user", "a", "third");
                ordered.AddEvent(0.001, "user", "a", "first");
                ordered.AddEvent(0.002, "user", "a", "second");
                ordered.AddEvent(0.002, "user", "a", "second-bis");
                SelfTest.Check(ordered.Events.Count == 4
                    && ordered.Events[0].Label == "first" && ordered.Events[1].Label == "second"
                    && ordered.Events[2].Label == "second-bis" && ordered.Events[3].Label == "third",
                    "events: AddEvent keeps the list time-sorted and STABLE for equal times",
                    ordered.Events[0].Label + "/" + ordered.Events[1].Label + "/"
                        + ordered.Events[2].Label + "/" + ordered.Events[3].Label);

                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    ordered.AddEvent(-0.001, "user", "a", "negative");
                }, "events: a negative time is rejected");
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    ordered.AddEvent(double.NaN, "user", "a", "nan");
                }, "events: a NaN time is rejected");
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    ordered.AddEvent(0.01, "  ", "a", "blank kind");
                }, "events: a blank kind is rejected");

                // ---- honest projections ------------------------------------
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    logicWrapped.ToAnalog();
                }, "projection: ToAnalog on a digital-only capture is an honest error");
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    bridged.ToLogic();
                }, "projection: ToLogic on an analog-only capture is an honest error");

                // ---- save-time validation ----------------------------------
                var dup = new UnifiedCapture();
                dup.Analog.Add(new AnalogChannel { Name = "X", SampleRateHz = 1000.0, Samples = new double[] { 1 } });
                dup.Analog.Add(new AnalogChannel { Name = "X", SampleRateHz = 1000.0, Samples = new double[] { 1 } });
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    CaptureFile.SaveUnified(Path.Combine(dir, "dup.enfcap"), dup);
                }, "save validation: duplicate channel names are rejected");

                var badRate = new UnifiedCapture();
                badRate.Analog.Add(new AnalogChannel { Name = "CH1", SampleRateHz = 0.0, Samples = new double[] { 1 } });
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    CaptureFile.SaveUnified(Path.Combine(dir, "rate.enfcap"), badRate);
                }, "save validation: a zero sample rate is rejected");

                var badLanes = new UnifiedCapture();
                badLanes.Digital.Add(new DigitalGroup { Name = "LA", SampleRateHz = 1000.0, LaneCount = 33, Words = new uint[] { 0 } });
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    CaptureFile.SaveUnified(Path.Combine(dir, "lanes.enfcap"), badLanes);
                }, "save validation: 33 lanes is rejected (the format bound is 1..32)");

                // ---- file integrity ----------------------------------------
                var simple = new UnifiedCapture();
                simple.Analog.Add(new AnalogChannel { Name = "CH1", SampleRateHz = 1000.0, Samples = new double[50] });
                for (int i = 0; i < 50; i++) simple.Analog[0].Samples[i] = i * 0.1;
                simple.Digital.Add(new DigitalGroup { Name = "LA", SampleRateHz = 1000.0, LaneCount = 16, Words = new uint[20] });
                string simplePath = Path.Combine(dir, "simple.enfcap");
                CaptureFile.SaveUnified(simplePath, simple);

                byte[] saved = File.ReadAllBytes(simplePath);
                saved[saved.Length - 1] ^= 0x01;
                string tamperedPath = Path.Combine(dir, "tampered.enfcap");
                File.WriteAllBytes(tamperedPath, saved);
                SelfTest.CheckThrows<InvalidDataException>(delegate
                {
                    CaptureFile.LoadUnified(tamperedPath);
                }, "integrity: a flipped payload byte fails the checksum");

                byte[] cut = new byte[saved.Length - 5];
                Buffer.BlockCopy(File.ReadAllBytes(simplePath), 0, cut, 0, cut.Length);
                string truncatedPath = Path.Combine(dir, "truncated.enfcap");
                File.WriteAllBytes(truncatedPath, cut);
                SelfTest.CheckThrows<InvalidDataException>(delegate
                {
                    CaptureFile.LoadUnified(truncatedPath);
                }, "integrity: a truncated file is rejected by the exact length check");

                var futureHeader = new Dictionary<string, object> { { "schema_version", 3 } };
                byte[] futureBytes = new UTF8Encoding(false).GetBytes(Json.Write(futureHeader));
                string futurePath = Path.Combine(dir, "future.enfcap");
                using (var stream = new FileStream(futurePath, FileMode.Create, FileAccess.Write))
                {
                    byte[] magic = Encoding.ASCII.GetBytes(CaptureFile.Magic);
                    stream.Write(magic, 0, magic.Length);
                    byte[] lenBytes = BitConverter.GetBytes(futureBytes.Length);
                    stream.Write(lenBytes, 0, 4);
                    stream.Write(futureBytes, 0, futureBytes.Length);
                }
                SelfTest.CheckThrows<InvalidDataException>(delegate
                {
                    CaptureFile.LoadUnified(futurePath);
                }, "integrity: schema v3 is refused with the documented unsupported-version error");

                // ---- the metadata-only capture ------------------------------
                var empty = new UnifiedCapture();
                empty.Notes = "metadata only";
                empty.SourceType = "session/reference";
                string emptyPath = Path.Combine(dir, "empty.enfcap");
                CaptureFile.SaveUnified(emptyPath, empty);
                UnifiedCapture emptyLoaded = CaptureFile.LoadUnified(emptyPath);
                SelfTest.Check(emptyLoaded.Analog.Count == 0 && emptyLoaded.Digital.Count == 0
                    && emptyLoaded.Notes == "metadata only" && emptyLoaded.SourceType == "session/reference"
                    && emptyLoaded.PrimarySampleRateHz == 0.0 && emptyLoaded.DurationSeconds == 0.0,
                    "edge: a metadata-only capture (zero blocks) round-trips — the session container's shape");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }

    // ====================================================================
    // Epoch 1.2: the EVENT DATABASE — the indexed, queryable view over a
    // capture's events (annotations included as virtual events), plus the
    // decoder -> event adapter. Span events (R98) make protocol frames
    // first-class; the timeline UI (R99) renders from Between /
    // Intersecting / Density. Expected numbers below are derived from the
    // exact query semantics — start-based closed windows for Between,
    // overlap-with-touching for Intersecting, last-bin-closed Density.
    // ====================================================================
    internal static class EventDatabaseTests
    {
        public static void Run()
        {
            SelfTest.Section("Data/event database (E1.2)");

            // ---- the mixed regression capture ---------------------------
            // events: trigger@0.0002 (point), decode span [1..2 ms] lane 0,
            // measurement@1.5 ms channel 0, error span [2.5..3.5 ms],
            // user@3 ms; annotations: point@0.5 ms, region [4..4.5 ms].
            var mixed = new UnifiedCapture();
            mixed.Analog.Add(new AnalogChannel { Name = "CH1", SampleRateHz = 1000.0, Samples = new double[100] });
            mixed.AddEvent(0.0002, "trigger", "trigger", "edge rising CH1");
            CaptureEvent decode = mixed.AddSpanEvent(0.001, 0.002, "decode", "uart-rx", "0x48 'H'");
            decode.Lane = 0;
            CaptureEvent measured = mixed.AddEvent(0.0015, "measurement", "user", "Vpp 3.2");
            measured.Channel = 0;
            mixed.AddSpanEvent(0.0025, 0.0035, "error", "i2c", "NACK from 0x50");
            mixed.AddEvent(0.003, "user", "user", "note the glitch");
            mixed.Annotations = new CaptureAnnotations();
            mixed.Annotations.Points.Add(new CaptureAnnotation(0.0005, "mark A"));
            mixed.Annotations.Regions.Add(new CaptureRegion(0.004, 0.0045, "hold"));

            var db = new EventDatabase(mixed);
            SelfTest.Check(db.Count == 7 && db.All().Count == 7
                && db.First != null && db.First.Kind == "trigger" && db.First.TimeSeconds == 0.0002
                && db.Last != null && db.Last.Kind == "annotation" && db.Last.TimeSeconds == 0.004,
                "database: 5 stored events + 2 annotations-as-events = 7, time-sorted (first the trigger @0.2 ms, last the hold region @4 ms)",
                "count " + db.Count + ", first " + (db.First == null ? "none" : db.First.Kind)
                    + ", last " + (db.Last == null ? "none" : db.Last.Kind));

            SelfTest.Check(string.Join(",", db.Kinds.ToArray()) == "annotation,decode,error,measurement,trigger,user"
                && string.Join(",", db.Sources.ToArray()) == "i2c,trigger,uart-rx,user",
                "indexes: kinds and sources are distinct + sorted",
                string.Join(",", db.Kinds.ToArray()) + " | " + string.Join(",", db.Sources.ToArray()));

            SelfTest.Check(db.CountOfKind("annotation") == 2 && db.CountOfKind("decode") == 1
                && db.CountOfSource("user") == 4 && db.CountOfKind("nope") == 0,
                "indexes: per-kind/per-source counts (user = 2 events + 2 annotations); an absent kind counts 0");

            List<CaptureEvent> between = db.Between(0.001, 0.003);
            SelfTest.Check(between.Count == 4
                && string.Join(",", KindsOf(between).ToArray()) == "decode,measurement,error,user"
                && db.Between(0.003, 0.001).Count == 0,
                "Between: START-based closed window [1..3 ms] -> 4 events in time order; an inverted window is empty",
                string.Join(",", KindsOf(between).ToArray()));

            SelfTest.Check(db.Between(0.0016, 0.0024).Count == 0
                && db.Intersecting(0.0016, 0.0024).Count == 1
                && db.Intersecting(0.0016, 0.0024)[0].Label == "0x48 'H'",
                "span semantics: no event STARTS in the 1.6..2.4 ms gap, but the decode span [1..2 ms] INTERSECTS it",
                "between " + db.Between(0.0016, 0.0024).Count
                    + ", intersecting " + db.Intersecting(0.0016, 0.0024).Count);

            SelfTest.Check(db.Intersecting(0.0034, 0.0035).Count == 1
                && db.Intersecting(0.0034, 0.0035)[0].Kind == "error",
                "span semantics: touching the window edge counts (the error span ends exactly at 3.5 ms)");

            SelfTest.Check(db.Query(null, null, 0, null, null, null).Count == 1
                && db.Query(null, null, 0, null, null, null)[0].Label == "0x48 'H'"
                && db.Query(null, null, null, 0, null, null).Count == 1
                && db.Query(null, null, null, 0, null, null)[0].Label == "Vpp 3.2",
                "query: by lane (the decode event) and by channel (the measurement event)");

            SelfTest.Check(db.Query("annotation", null, null, null, 0.0, 0.001).Count == 1
                && db.Query("annotation", null, null, null, 0.0, 0.001)[0].Label == "mark A"
                && db.Query("nope", null, null, null, null, null).Count == 0,
                "query: kind + time window combined; an absent kind short-circuits to empty");

            SelfTest.Check(db.Nearest(0.0002) != null && db.Nearest(0.0002).Kind == "trigger"
                && db.Nearest(0.0014) != null && db.Nearest(0.0014).Kind == "measurement"
                && db.Nearest(0.00125) != null && db.Nearest(0.00125).Kind == "decode",
                "nearest: exact hit, the closer side, and a TIE (1.25 ms is equidistant) resolves to the EARLIER event",
                db.Nearest(0.00125) == null ? "none" : db.Nearest(0.00125).Kind);

            var emptyDb = new EventDatabase(new UnifiedCapture());
            SelfTest.Check(emptyDb.Count == 0 && emptyDb.First == null && emptyDb.Last == null
                && emptyDb.Nearest(0.5) == null && emptyDb.Between(0.0, 1.0).Count == 0
                && emptyDb.Summary() == "no events",
                "empty database: honest empties (no first/last/nearest, no events)");

            SelfTest.Check(db.Search("nack").Count == 1 && db.Search("nack")[0].Kind == "error"
                && db.Search("0x").Count == 2 && db.Search("0x")[0].TimeSeconds == 0.001
                && db.Search("0x")[1].TimeSeconds == 0.0025
                && db.Search("").Count == 0,
                "search: case-insensitive label substring, time-ordered; a blank needle finds nothing",
                "nack " + db.Search("nack").Count + ", 0x " + db.Search("0x").Count);

            int[] density = db.Density(0.0002, 0.004, 2);
            SelfTest.Check(density.Length == 2 && density[0] == 4 && density[1] == 3,
                "density: start-based histogram, LAST bin closed (the region starting exactly at the 4 ms window end counts)",
                density[0] + "/" + density[1]);

            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            {
                db.Density(0.0, 1.0, 0);
            }, "density: zero bins is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                db.Density(1.0, 1.0, 4);
            }, "density: an empty window is rejected");

            SelfTest.Check(db.Summary() == "7 events · annotation 2 · decode 1 · error 1 · measurement 1 · trigger 1 · user 1",
                "summary: the status-bar line, kinds alphabetical",
                db.Summary());

            // ---- annotations are virtual: never double-stored ------------
            string dir = Path.Combine(Path.GetTempPath(),
                "OcsFFT-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                string mixedPath = Path.Combine(dir, "mixed.enfcap");
                CaptureFile.SaveUnified(mixedPath, mixed);
                UnifiedCapture loaded = CaptureFile.LoadUnified(mixedPath);
                var loadedDb = new EventDatabase(loaded);
                SelfTest.Check(loaded.Events.Count == 5 && loaded.Annotations.Count == 2
                    && loadedDb.Count == 7
                    && loaded.Events[0].EndSeconds == null
                    && loaded.Events[1].EndSeconds != null && loaded.Events[1].EndSeconds.Value == 0.002
                    && loaded.Events[3].EndSeconds != null && loaded.Events[3].EndSeconds.Value == 0.0035,
                    "file round-trip: annotations stay annotations (5 events stored, 7 indexed again); spans survive the 'end' key; points stay points",
                    "events " + loaded.Events.Count + ", db " + loadedDb.Count);

                // ---- a real decoder feeding the pipeline ------------------
                var uart = new Enf.OcsFFT.Core.Signals.Decoders.UartDecoder();
                uint[] stream = UartStream(new[] { 0x48, 0x69 }, 3, 2);
                var logicCapture = new LogicCapture(stream, 1000000.0, 10);
                var uartConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
                uartConfig.MapPin("rx", 0);
                uartConfig.SetOption("baud", "100000");
                Enf.OcsFFT.Core.Signals.Decoders.DecoderResult decoded = uart.Decode(logicCapture, uartConfig);
                List<CaptureEvent> decodeEvents = DecodeEvents.FromDecoderResult("uart", decoded);
                SelfTest.Check(decoded.Error == null && decodeEvents.Count == 2
                    && decodeEvents[0].Source == "uart-rx" && decodeEvents[0].Lane == 0
                    && decodeEvents[0].Label == "0x48 'H'"
                    && decodeEvents[0].TimeSeconds == 30e-6 && decodeEvents[0].EndSeconds == 130e-6
                    && decodeEvents[1].Label == "0x69 'i'"
                    && decodeEvents[1].TimeSeconds == 130e-6 && decodeEvents[1].EndSeconds == 230e-6,
                    "decoder adapter: UART 'Hi' @100 kBd -> 2 span events (source = row kind 'uart-rx', lane paired from annotations, mirror-exact 30..130/130..230 us)",
                    decoded.Error ?? (decodeEvents.Count + " events"));

                UnifiedCapture fed = UnifiedCapture.FromLogic(logicCapture, "LA");
                int added = DecodeEvents.AddTo(fed, "uart", decoded);
                string fedPath = Path.Combine(dir, "fed.enfcap");
                CaptureFile.SaveUnified(fedPath, fed);
                UnifiedCapture fedLoaded = CaptureFile.LoadUnified(fedPath);
                SelfTest.Check(added == 2 && fed.Events.Count == 2
                    && fed.Events[0].TimeSeconds == 30e-6
                    && fedLoaded.Events.Count == 2
                    && fedLoaded.Events[1].EndSeconds != null && fedLoaded.Events[1].EndSeconds.Value == 230e-6
                    && fedLoaded.Events[1].Lane == 0,
                    "decoder feed: AddTo inserts sorted, and the events round-trip through .enfcap (span + lane survive)");

                // ---- span validation --------------------------------------
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    mixed.AddSpanEvent(0.001, 0.0009, "user", "t", "end before start");
                }, "span events: an end before the start is rejected");
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    mixed.AddSpanEvent(0.001, double.NaN, "user", "t", "NaN end");
                }, "span events: a NaN end is rejected");
                SelfTest.CheckThrows<ValidationError>(delegate
                {
                    mixed.AddSpanEvent(-0.001, 0.001, "user", "t", "negative start");
                }, "span events: a negative start is rejected");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static List<string> KindsOf(List<CaptureEvent> events)
        {
            var kinds = new List<string>();
            foreach (CaptureEvent entry in events)
            {
                kinds.Add(entry.Kind);
            }
            return kinds;
        }

        /// <summary>Idle-high UART stream: 10 samples/bit, LSB-first, one stop bit
        /// (the 6.2 golden shape — frames at 30..130 us and 130..230 us @1 MS/s).</summary>
        /// <summary>Idle-high UART stream: 10 samples/bit, LSB-first, one stop bit
        /// (the 6.2 golden shape — frames at 30..130 us and 130..230 us @1 MS/s).</summary>
        private static uint[] UartStream(int[] bytes, int idlePrefixBits, int idleSuffixBits)
        {
            var bits = new List<int>();
            for (int i = 0; i < idlePrefixBits; i++) bits.Add(1);
            foreach (int b in bytes)
            {
                bits.Add(0);
                for (int k = 0; k < 8; k++) bits.Add((b >> k) & 1);
                bits.Add(1);
            }
            for (int i = 0; i < idleSuffixBits; i++) bits.Add(1);
            uint[] samples = new uint[bits.Count * 10];
            for (int s = 0; s < samples.Length; s++) samples[s] = (uint)(bits[s / 10] & 1);
            return samples;
        }
    }

    // ====================================================================
    // Epoch 1.2 (R99): TimelineModel — the pure database -> pixel-space
    // mapping behind the event timeline strip. Every expected number
    // below is hand-derived from the mapping contract
    //   x(t) = (t - from) / (to - from) * widthPx
    // with span clamping, start-based density (last bin closed), the
    // 400-point cull budget and the 48-px label gate.
    // ====================================================================
    internal static class TimelineModelTests
    {
        public static void Run()
        {
            SelfTest.Section("Data/event timeline (E1.2)");

            // ---- the 7-event mixed database (the R98 golden set) --------
            var db = BuildMixedDb();
            TimelinePrepared p = TimelineModel.Prepare(db, 0.0, 0.005, 1000, 10);

            SelfTest.Check(p.Marks.Count == 7 && !p.PointsCulled
                && p.Marks[0].Kind == "trigger" && !p.Marks[0].IsSpan && Math.Abs(p.Marks[0].X - 40) < 1e-6
                && p.Marks[1].Kind == "annotation" && !p.Marks[1].IsSpan && Math.Abs(p.Marks[1].X - 100) < 1e-6
                && p.Marks[2].IsSpan && Math.Abs(p.Marks[2].X0 - 200) < 1e-6 && Math.Abs(p.Marks[2].X1 - 400) < 1e-6
                && p.Marks[3].Kind == "measurement" && Math.Abs(p.Marks[3].X - 300) < 1e-6
                && p.Marks[4].IsSpan && Math.Abs(p.Marks[4].X0 - 500) < 1e-6 && Math.Abs(p.Marks[4].X1 - 700) < 1e-6
                && p.Marks[5].Kind == "user" && Math.Abs(p.Marks[5].X - 600) < 1e-6
                && p.Marks[6].IsSpan && Math.Abs(p.Marks[6].X0 - 800) < 1e-6 && Math.Abs(p.Marks[6].X1 - 900) < 1e-6,
                "golden mapping [0..5 ms] @1000 px: 7 marks in time order at x = 40/100/200-400/300/500-700/600/800-900",
                p.Marks.Count + " marks, first x " + (p.Marks.Count > 0 ? p.Marks[0].X.ToString("0.##", CultureInfo.InvariantCulture) : "-"));

            SelfTest.Check(p.Marks[2].ShowLabel && p.Marks[4].ShowLabel && p.Marks[6].ShowLabel
                && !p.Marks[0].ShowLabel && !p.Marks[3].ShowLabel,
                "labels: the three spans (200/200/100 px wide) pass the 48-px gate; points never carry labels");

            int binSum = 0;
            foreach (TimelineBin bin in p.Bins) binSum += bin.Count;
            SelfTest.Check(p.Bins.Count == 100
                && Math.Abs(p.Bins[4].StartSeconds - 0.0002) < 1e-9
                && Math.Abs(p.Bins[0].WidthSeconds - 0.00005) < 1e-12
                && p.Bins[4].Count == 1 && p.Bins[10].Count == 1 && p.Bins[20].Count == 1
                && p.Bins[30].Count == 1 && p.Bins[50].Count == 1 && p.Bins[60].Count == 1 && p.Bins[80].Count == 1
                && p.Bins[0].Count == 0 && p.Bins[99].Count == 0
                && p.Bins[4].Height == 1.0 && binSum == 7,
                "density: 100 bins of 50 us; the 7 starts land in bins 4/10/20/30/50/60/80; heights normalized to 1",
                "bins " + p.Bins.Count + ", sum " + binSum);

            SelfTest.Check(p.TotalEvents == 7 && p.PointCount == 4 && p.SpanCount == 3,
                "totals: 7 intersecting events = 4 points + 3 spans");

            // ---- a partial window: clamping + edge geometry -------------
            TimelinePrepared part = TimelineModel.Prepare(db, 0.0015, 0.0026, 1000, 100);
            SelfTest.Check(part.TotalEvents == 3 && part.PointCount == 1 && part.SpanCount == 2
                && part.Marks.Count == 3
                && part.Marks[0].IsSpan && part.Marks[0].X0 == 0.0
                && Math.Abs(part.Marks[0].X1 - 454.545) < 0.01 && part.Marks[0].ShowLabel
                && !part.Marks[1].IsSpan && part.Marks[1].X == 0.0
                && part.Marks[2].IsSpan && Math.Abs(part.Marks[2].X0 - 909.091) < 0.01
                && part.Marks[2].X1 == 1000.0 && part.Marks[2].ShowLabel,
                "partial window [1.5..2.6 ms]: the decode span clamps to x=0, the error span to x=1000; the measurement point sits at the left edge",
                part.Marks.Count + " marks");

            int partSum = 0;
            foreach (TimelineBin bin in part.Bins) partSum += bin.Count;
            SelfTest.Check(part.Bins.Count == 10 && part.Bins[0].Count == 1 && part.Bins[9].Count == 1
                && partSum == 2,
                "partial density: only STARTS inside the window count (the decode start @1 ms does not; starts are start-based)",
                "sum " + partSum);

            // ---- hit testing ---------------------------------------------
            CaptureEvent hitA = TimelineModel.HitTest(db, p, 40);
            CaptureEvent hitB = TimelineModel.HitTest(db, p, 100);
            SelfTest.Check(hitA != null && hitA.Kind == "trigger"
                && hitB != null && hitB.Kind == "annotation" && hitB.Label == "mark A",
                "hit test: x=40 -> the trigger, x=100 -> the point annotation");

            CaptureEvent hitEnd = TimelineModel.HitTest(db, p, 960);
            SelfTest.Check(hitEnd != null && hitEnd.Kind == "annotation" && hitEnd.TimeSeconds == 0.004
                && TimelineModel.HitTest(db, p, -0.5) == null
                && TimelineModel.HitTest(db, p, 1000.5) == null,
                "hit test: x=960 nearest is the region @4 ms; outside the strip is null",
                hitEnd == null ? "none" : hitEnd.Label);

            SelfTest.Check(Math.Abs(TimelineModel.TimeAt(p, 500) - 0.0025) < 1e-9,
                "inverse map: TimeAt(x=500) = 2.5 ms (the exact linear inverse)");

            // ---- the point cull budget ------------------------------------
            var dense = new UnifiedCapture();
            dense.Analog.Add(new AnalogChannel { Name = "CH1", SampleRateHz = 1000.0, Samples = new double[10] });
            for (int i = 0; i <= 400; i++)
            {
                dense.AddEvent(i * 1e-6, "user", "burst", "p" + i.ToString(CultureInfo.InvariantCulture));
            }
            dense.AddSpanEvent(0.0002, 0.0003, "decode", "uart-rx", "0x48 'H'");
            var denseDb = new EventDatabase(dense);
            TimelinePrepared culled = TimelineModel.Prepare(denseDb, 0.0, 0.005, 1000, 10);
            int culledSum = 0;
            foreach (TimelineBin bin in culled.Bins) culledSum += bin.Count;
            SelfTest.Check(culled.PointsCulled && culled.PointCount == 401 && culled.SpanCount == 1
                && culled.TotalEvents == 402 && culled.Marks.Count == 1 && culled.Marks[0].IsSpan
                && culledSum == 402,
                "cull: 401 points exceed the 400 budget -> points cull to density (histogram still counts all 402 starts; the span stays drawable)",
                "marks " + culled.Marks.Count + ", bins sum " + culledSum);

            // ---- the label gate --------------------------------------------
            var labelled = new UnifiedCapture();
            labelled.Analog.Add(new AnalogChannel { Name = "CH1", SampleRateHz = 1000.0, Samples = new double[10] });
            labelled.AddSpanEvent(0.0, 0.05, "decode", "uart-rx", "alpha");
            labelled.AddSpanEvent(0.10, 0.14, "decode", "uart-rx", "beta");
            TimelinePrepared labelledPrepared = TimelineModel.Prepare(new EventDatabase(labelled), 0.0, 1.0, 1000, 10);
            SelfTest.Check(labelledPrepared.Marks.Count == 2
                && labelledPrepared.Marks[0].ShowLabel && !labelledPrepared.Marks[1].ShowLabel,
                "label gate: a 50-px span carries its label, a 40-px span does not (the 48-px threshold)");

            // ---- empties + defaults -----------------------------------------
            var emptyDb = new EventDatabase(new UnifiedCapture());
            TimelinePrepared empty = TimelineModel.Prepare(emptyDb, 0.0, 1.0, 480, 10);
            bool noNaN = true;
            foreach (TimelineBin bin in empty.Bins)
            {
                if (double.IsNaN(bin.Height)) noNaN = false;
            }
            SelfTest.Check(empty.Bins.Count == 48 && empty.Marks.Count == 0 && empty.TotalEvents == 0
                && noNaN,
                "empty database: 48 zero bins, no marks, heights 0 (never NaN)");

            TimelinePrepared defaulted = TimelineModel.Prepare(emptyDb, 0.0, 1.0, 480, 0);
            SelfTest.Check(defaulted.Bins.Count == 40 && defaulted.BinPx == 12.0,
                "binPx <= 0 falls back to the 12-px default (480 px -> 40 bins)");

            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                TimelineModel.Prepare(db, 0.001, 0.001, 1000, 10);
            }, "validation: an empty window is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                TimelineModel.Prepare(db, 0.0, 1.0, 0, 10);
            }, "validation: a zero pixel width is rejected");
            SelfTest.CheckThrows<ArgumentNullException>(delegate
            {
                TimelineModel.Prepare(null, 0.0, 1.0, 100, 10);
            }, "validation: a null database is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                TimelineModel.Prepare(db, double.NaN, 1.0, 100, 10);
            }, "validation: a NaN window bound is rejected");
        }

        /// <summary>The 7-event golden database (the R98 regression set):
        /// trigger@0.2 ms · annotation point@0.5 ms · decode span [1..2 ms]
        /// · measurement@1.5 ms · error span [2.5..3.5 ms] · user@3 ms
        /// · annotation region [4..4.5 ms].</summary>
        private static EventDatabase BuildMixedDb()
        {
            var capture = new UnifiedCapture();
            capture.Analog.Add(new AnalogChannel { Name = "CH1", SampleRateHz = 1000.0, Samples = new double[100] });
            capture.AddEvent(0.0002, "trigger", "trigger", "edge rising CH1");
            CaptureEvent decode = capture.AddSpanEvent(0.001, 0.002, "decode", "uart-rx", "0x48 'H'");
            decode.Lane = 0;
            CaptureEvent measured = capture.AddEvent(0.0015, "measurement", "user", "Vpp 3.2");
            measured.Channel = 0;
            capture.AddSpanEvent(0.0025, 0.0035, "error", "i2c", "NACK from 0x50");
            capture.AddEvent(0.003, "user", "user", "note the glitch");
            capture.Annotations = new CaptureAnnotations();
            capture.Annotations.Points.Add(new CaptureAnnotation(0.0005, "mark A"));
            capture.Annotations.Regions.Add(new CaptureRegion(0.004, 0.0045, "hold"));
            return new EventDatabase(capture);
        }
    }

    // ====================================================================
    // Epoch 1.3 (R100): the MATH ENGINE — channel formulas over the
    // generalized ExpressionEvaluator (CH identifiers as per-sample
    // variables) + the MA / one-pole RC LPF / HPF / BPF filters. The RC
    // goldens below were derived from a Python mirror of the EXACT
    // recursion (a = 1 - exp(-2*pi*fc/fs), y[0] = x[0]) BEFORE this
    // suite was written — the R96 rule; MA goldens are hand-derived.
    // ====================================================================
    internal static class MathEngineTests
    {
        public static void Run()
        {
            SelfTest.Section("Math engine (E1.3)");

            // ---- channel formulas (exact arithmetic goldens) ------------
            var ch1 = new double[] { 1, 2, 3 };
            var ch2 = new double[] { 10, 20, 30 };
            var channels = new Dictionary<string, double[]> { { "CH1", ch1 }, { "CH2", ch2 } };
            const double Fs = 1000.0;

            double[] sum = MathEngine.Evaluate("CH1 + CH2", channels, Fs);
            SelfTest.Check(sum.Length == 3 && sum[0] == 11 && sum[1] == 22 && sum[2] == 33,
                "formula: CH1 + CH2 -> [11, 22, 33] (exact)",
                string.Join(",", sum));

            double[] diff = MathEngine.Evaluate("abs(CH1 - CH2)", channels, Fs);
            double[] prod = MathEngine.Evaluate("CH1 * CH2", channels, Fs);
            double[] ratio = MathEngine.Evaluate("CH1 / CH2", channels, Fs);
            SelfTest.Check(diff[0] == 9 && diff[1] == 18 && diff[2] == 27
                && prod[0] == 10 && prod[1] == 40 && prod[2] == 90
                && ratio[0] == 0.1 && ratio[1] == 0.1 && ratio[2] == 0.1,
                "formula: abs(CH1-CH2) / CH1*CH2 / CH1/CH2 (the full roadmap op set)",
                "diff " + string.Join(",", diff) + " · prod " + string.Join(",", prod));

            // R100b: the original golden said sqrt(CH1) -> [3,4,5] but CH1
            // IS [1,2,3] — the engine was right, the golden was not (the R96
            // lesson, caught by the first R100 run). Correct derivation: a
            // third channel [9,16,25] squares to the intended integers.
            var squares = new Dictionary<string, double[]>
            {
                { "CH1", ch1 }, { "CH2", ch2 }, { "CH3", new double[] { 9, 16, 25 } }
            };
            double[] scal = MathEngine.Evaluate("sqrt(CH3)", squares, Fs);
            double[] sq = MathEngine.Evaluate("square(CH2)", squares, Fs);
            SelfTest.Check(scal[0] == 3 && scal[1] == 4 && scal[2] == 5
                && sq[0] == 100 && sq[1] == 400 && sq[2] == 900,
                "formula: sqrt(CH3) -> [3, 4, 5] and square(CH2) -> [100, 400, 900] (functions over channels, 3-channel set)",
                "sqrt " + string.Join(",", scal) + " · square " + string.Join(",", sq));

            double[] mixed = MathEngine.Evaluate("CH1 + n", channels, Fs);
            SelfTest.Check(mixed[0] == 1 && mixed[1] == 3 && mixed[2] == 5,
                "formula: CH1 + n — the sample-index variable still works beside channels");

            double[] extremes = MathEngine.Evaluate("max(CH1, CH2) * 2 - min(CH1, CH2)", channels, Fs);
            SelfTest.Check(extremes[0] == 19 && extremes[1] == 38 && extremes[2] == 57,
                "formula: max/min over channels compose");

            double[] constant = MathEngine.Evaluate("2", channels, Fs);
            SelfTest.Check(constant.Length == 3 && constant[0] == 2 && constant[1] == 2 && constant[2] == 2,
                "formula: a channel-free expression takes the channel length (constant trace)");

            // ---- evaluator back-compat + honest errors ------------------
            SelfTest.CheckThrows<FormatException>(delegate
            {
                ExpressionEvaluator.Evaluate("CH1", 0, 0, 1);
            }, "back-compat: the 3-arg Evaluate has NO channels — 'CH1' is the documented unknown identifier");
            SelfTest.CheckThrows<FormatException>(delegate
            {
                MathEngine.Evaluate("CH3 + CH1", channels, Fs);
            }, "error: an unknown channel name (CH3) is a positioned FormatException");

            var reserved = new Dictionary<string, double[]> { { "t", new double[] { 1, 2, 3 } } };
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MathEngine.Evaluate("t", reserved, Fs);
            }, "error: a channel named 't' is rejected (reserved — it would be shadowed)");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MathEngine.Evaluate("CH1 + CH2",
                    new Dictionary<string, double[]> { { "CH1", ch1 }, { "CH2", new double[] { 1, 2 } } }, Fs);
            }, "error: channels must share ONE length (no silent truncation)");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MathEngine.Evaluate("CH1", new Dictionary<string, double[]>(), Fs);
            }, "error: at least one channel is required");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MathEngine.Evaluate("CH1", channels, 0.0);
            }, "error: the sample rate must be positive");

            // ---- moving average (hand-derived goldens) -------------------
            double[] ramp = { 1, 2, 3, 4 };
            double[] ma3 = MathEngine.MovingAverage(ramp, 3);
            SelfTest.Check(ma3.Length == 4 && ma3[0] == 1.5 && ma3[1] == 2 && ma3[2] == 3 && ma3[3] == 3.5,
                "MA: centered w=3 over [1,2,3,4] -> [1.5, 2, 3, 3.5] (partial windows at the edges)",
                string.Join(",", ma3));
            double[] ma1 = MathEngine.MovingAverage(ramp, 1);
            SelfTest.Check(ma1[0] == 1 && ma1[1] == 2 && ma1[2] == 3 && ma1[3] == 4,
                "MA: w=1 is the identity");
            double[] ma5 = MathEngine.MovingAverage(new double[] { 1, 2, 3, 4, 5 }, 5);
            SelfTest.Check(ma5[0] == 2 && ma5[1] == 2.5 && ma5[2] == 3 && ma5[3] == 3.5 && ma5[4] == 4,
                "MA: w=5 over [1..5] -> [2, 2.5, 3, 3.5, 4]");
            double[] maWide = MathEngine.MovingAverage(new double[] { 1, 2, 3 }, 9);
            SelfTest.Check(maWide[0] == 2 && maWide[1] == 2 && maWide[2] == 2,
                "MA: w >= n yields the whole-array mean everywhere");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MathEngine.MovingAverage(ramp, 0);
            }, "MA: a zero window is rejected");

            // ---- RC filters (Python-mirror goldens, rel 1e-9) -----------
            var step = new double[100];
            for (int i = 1; i < step.Length; i++) step[i] = 1.0;
            double[] lpf = MathEngine.LowPass(step, 1000.0, 100000.0);
            SelfTest.Check(lpf[0] == 0.0
                && Near(lpf[1], 0.06089863257570738) && Near(lpf[2], 0.11808862170182374)
                && Near(lpf[50], 0.9567860817362276) && Near(lpf[99], 0.9980114577653849),
                "LPF: one-pole RC step response @1 kHz/100 kS/s matches the mirror (a = 0.06089863…, y[99] = 0.99801…)",
                "y1=" + lpf[1].ToString("R", CultureInfo.InvariantCulture)
                    + " y50=" + lpf[50].ToString("R", CultureInfo.InvariantCulture)
                    + " y99=" + lpf[99].ToString("R", CultureInfo.InvariantCulture));

            var flat = new double[64];
            for (int i = 0; i < flat.Length; i++) flat[i] = 5.0;
            double[] lpfFlat = MathEngine.LowPass(flat, 1000.0, 100000.0);
            double[] hpfFlat = MathEngine.HighPass(flat, 1000.0, 100000.0);
            double[] bpfFlat = MathEngine.BandPass(flat, 500.0, 2000.0, 100000.0);
            bool flatOk = true;
            for (int i = 0; i < flat.Length; i++)
            {
                if (lpfFlat[i] != 5.0 || hpfFlat[i] != 0.0 || bpfFlat[i] != 0.0) flatOk = false;
            }
            SelfTest.Check(flatOk,
                "filters: DC passes the LPF EXACTLY (5 -> 5) and is removed to EXACTLY 0 by HPF and BPF");

            double[] hpf = MathEngine.HighPass(step, 1000.0, 100000.0);
            SelfTest.Check(hpf[0] == 0.0 && Near(hpf[1], 1.0 - 0.06089863257570738),
                "HPF: the exact complement of the LPF (y[1] = 1 - a = 0.93910136…)",
                "hpf1=" + hpf[1].ToString("R", CultureInfo.InvariantCulture));

            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MathEngine.LowPass(step, 50000.0, 100000.0);
            }, "LPF: a cutoff at Nyquist is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MathEngine.LowPass(step, 0.0, 100000.0);
            }, "LPF: a zero cutoff is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MathEngine.BandPass(step, 2000.0, 500.0, 100000.0);
            }, "BPF: an inverted band is rejected");

            // ---- a composed chain ----------------------------------------
            double[] chain = MathEngine.MovingAverage(
                MathEngine.BandPass(MathEngine.Evaluate("CH1 * CH2", channels, Fs), 100.0, 400.0, 1000.0), 3);
            bool chainOk = chain.Length == 3;
            for (int i = 0; chainOk && i < chain.Length; i++)
            {
                if (double.IsNaN(chain[i]) || double.IsInfinity(chain[i])) chainOk = false;
            }
            SelfTest.Check(chainOk,
                "chain: formula -> BPF -> MA composes; length preserved, every output finite",
                chainOk ? "len " + chain.Length : "bad output");

            // ---- the defensive row-length check ---------------------------
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                ExpressionEvaluator.SampleChannels("CH1", new[] { "CH1", "CH2" },
                    new double[][] { new double[] { 1, 2, 3 }, new double[] { 1, 2 } }, 1000.0, 3);
            }, "defensive: SampleChannels rejects a short row (no silent zero-fill)");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // Epoch 1.4 (R101): MEASUREMENT COMPLETION — the gated-measurement
    // math (statistics/area/top-base/overshoot/preshoot/frequency/delay/
    // phase + measurement events). Every golden below was derived from a
    // Python mirror of the EXACT algorithms BEFORE this suite was
    // written — the R96/R100b rule.
    // ====================================================================
    internal static class MeasurementTests
    {
        public static void Run()
        {
            SelfTest.Section("Measurements (E1.4)");

            // ---- gate ------------------------------------------------------
            int gi0, gi1;
            MeasurementMath.GateWindow(100.0, 1000, 0.02, 0.05, out gi0, out gi1);
            SelfTest.Check(gi0 == 2 && gi1 == 5, "gate: [20..50 ms] @100 S/s -> samples [2..5]");
            MeasurementMath.GateWindow(100.0, 1000, -1.0, 100.0, out gi0, out gi1);
            SelfTest.Check(gi0 == 0 && gi1 == 999,
                "gate: a gate wider than the capture clamps to [0..999] (never invents samples)",
                gi0 + ".." + gi1);

            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                int a0, a1; MeasurementMath.GateWindow(100.0, 1000, 0.02, 0.02, out a0, out a1);
            }, "gate: a zero-span gate is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                int a0, a1; MeasurementMath.GateWindow(100.0, 1000, double.NaN, 1.0, out a0, out a1);
            }, "gate: a NaN bound is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                int a0, a1; MeasurementMath.GateWindow(100.0, 1000, 10.0, 11.0, out a0, out a1);
            }, "gate: a gate starting after the capture end is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                int a0, a1; MeasurementMath.GateWindow(100.0, 1000, 0.005, 0.0055, out a0, out a1);
            }, "gate: a gate falling between two samples is rejected (no sample inside)");

            // ---- statistics: exact integer bundle ---------------------------
            MeasurementStats s = MeasurementMath.Statistics(
                new double[] { 3, 1, 4, 1, 5, 9, 2, 6 }, 0, 7);
            SelfTest.Check(s.Count == 8 && s.Min == 1 && s.Max == 9
                && Near(s.Mean, 3.875) && s.Mean == 3.875
                && s.Median == 3.5
                && Near(s.Rms, 4.650268809434569)
                && Near(s.StdDev, 2.5708704751503917)
                && Near(s.AcRms, 2.5708704751503917),
                "statistics: [3,1,4,1,5,9,2,6] -> mean 3.875, median 3.5, RMS 4.6502688…, StdDev = AC-RMS = 2.5708704… (mirror-exact)",
                "mean " + s.Mean.ToString("R", CultureInfo.InvariantCulture)
                    + " · rms " + s.Rms.ToString("R", CultureInfo.InvariantCulture));

            // ---- statistics: the sine identity -------------------------------
            const double Fs = 100000.0;
            var sine = new double[1000];
            for (int i = 0; i < sine.Length; i++) sine[i] = 1.5 * Math.Sin(2.0 * Math.PI * i / 100.0);
            MeasurementStats ss = MeasurementMath.Statistics(sine, 0, 999);
            SelfTest.Check(Near(ss.Rms, 1.0606601717798212) && Near(ss.StdDev, 1.0606601717798212)
                && Near(ss.AcRms, 1.0606601717798212)
                && Math.Abs(ss.Mean) < 1e-12 && Math.Abs(ss.Median) < 1e-12,
                "statistics: 10 exact cycles of a 1.5 V sine -> RMS = StdDev = AC-RMS = 1.5/sqrt(2) = 1.0606601717…, mean = median = 0",
                "rms " + ss.Rms.ToString("R", CultureInfo.InvariantCulture));

            // ---- area ---------------------------------------------------------
            SelfTest.Check(Near(MeasurementMath.Area(
                BuildConstant(2.0, 101), Fs, 0, 100), 0.002),
                "area: 2 V over a 1 ms gate @100 kS/s = 2 mV·s (trapezoid, exact)");

            SelfTest.Check(Near(MeasurementMath.Area(
                BuildRamp(1000), 1000.0, 0, 999), 499.0005),
                "area: the 0..999 ramp over 1 s @1 kS/s = 499.0005 V·s (mirror-exact)");

            SelfTest.Check(MeasurementMath.Area(BuildConstant(2.0, 10), Fs, 3, 3) == 0.0,
                "area: a single-sample gate integrates to 0 (documented)");

            // ---- pulse metrics (the spike fixture) -----------------------------
            double[] pulse = BuildPulse();
            double top, baseLevel;
            MeasurementMath.TopBase(pulse, 0, 199, out top, out baseLevel);
            SelfTest.Check(top == 1.0 && baseLevel == 0.0,
                "top/base: P95/P5 of the pulse fixture -> top 1.0, base 0.0 (spike-robust: the 1.2 V overshoot does not drag Top up)",
                top.ToString("R", CultureInfo.InvariantCulture) + "/" + baseLevel.ToString("R", CultureInfo.InvariantCulture));

            SelfTest.Check(Near(MeasurementMath.Overshoot(pulse, 0, 199), 20.0),
                "overshoot: (1.2 - 1.0)/1.0 = 20 % of amplitude",
                MeasurementMath.Overshoot(pulse, 0, 199).ToString("R", CultureInfo.InvariantCulture));

            SelfTest.Check(Near(MeasurementMath.Preshoot(pulse, 0, 199), 10.0),
                "preshoot: the 1.1 V excursion before the HELD edge = 10 % (pre-edge ringing is not the edge)",
                MeasurementMath.Preshoot(pulse, 0, 199).ToString("R", CultureInfo.InvariantCulture));

            var falling = new double[200];
            for (int i = 0; i < 100; i++) falling[i] = 1.0;
            SelfTest.Check(MeasurementMath.Preshoot(falling, 0, 199) == 0.0
                && double.IsNaN(MeasurementMath.Overshoot(falling, 0, 199)) == false,
                "preshoot: a falling-only edge has no pre-region -> 0; its overshoot is defined (P95/P95 span)",
                "preshoot " + MeasurementMath.Preshoot(falling, 0, 199).ToString("0.###", CultureInfo.InvariantCulture));

            SelfTest.Check(double.IsNaN(MeasurementMath.Overshoot(BuildConstant(5.0, 50), 0, 49)),
                "overshoot: a flat signal (Top == Base) is NaN, never a fabricated 0 %");

            // ---- frequency ------------------------------------------------------
            SelfTest.Check(Near(MeasurementMath.Frequency(sine, Fs, 0, 999), 1000.0),
                "frequency: mean-period of the 1 kHz sine = 1000.0 Hz exactly (10 crossings, 9 periods)",
                MeasurementMath.Frequency(sine, Fs, 0, 999).ToString("R", CultureInfo.InvariantCulture));

            SelfTest.Check(double.IsNaN(MeasurementMath.Frequency(BuildConstant(5.0, 50), Fs, 0, 49)),
                "frequency: fewer than 2 mid-crossings -> NaN (honest, never 0)");

            // ---- delay / phase ----------------------------------------------------
            var a = new double[600];
            for (int i = 0; i < a.Length; i++) a[i] = Math.Sin(2.0 * Math.PI * i / 100.0);
            var bQuarter = new double[600];
            for (int i = 25; i < 600; i++) bQuarter[i] = a[i - 25];
            SelfTest.Check(MeasurementMath.Delay(a, bQuarter, Fs, 0, 599, 50) == 25.0 / Fs,
                "delay: b = a delayed 25 samples -> exactly 250 us (discrete lag; + = b lags a)",
                MeasurementMath.Delay(a, bQuarter, Fs, 0, 599, 50).ToString("R", CultureInfo.InvariantCulture));

            SelfTest.Check(MeasurementMath.Delay(
                BuildConstant(5.0, 50), BuildConstant(5.0, 50), 1000.0, 0, 49, 10) == 0.0,
                "delay: flat channels correlate best at lag 0 (the overlap shrinks away from 0) -> 0");

            SelfTest.Check(Near(MeasurementMath.Phase(a, bQuarter, Fs, 0, 599, 50), 90.0),
                "phase: a quarter-period delay = 90 degrees",
                MeasurementMath.Phase(a, bQuarter, Fs, 0, 599, 50).ToString("R", CultureInfo.InvariantCulture));

            var bThreeQuarter = new double[600];
            for (int i = 75; i < 600; i++) bThreeQuarter[i] = a[i - 75];
            SelfTest.Check(Near(MeasurementMath.Phase(a, bThreeQuarter, Fs, 0, 599, 100), -90.0),
                "phase: a three-quarter-period delay (270 deg) wraps to -90 ([-180, 180] convention)",
                MeasurementMath.Phase(a, bThreeQuarter, Fs, 0, 599, 100).ToString("R", CultureInfo.InvariantCulture));

            SelfTest.Check(double.IsNaN(MeasurementMath.Phase(
                BuildConstant(5.0, 50), BuildConstant(5.0, 50), Fs, 0, 49, 10)),
                "phase: an undefined reference frequency -> NaN");

            // ---- measurement events (the gate engine's reporter) -----------------
            var capture = new UnifiedCapture();
            capture.Analog.Add(new AnalogChannel { Name = "CH1", SampleRateHz = 1000.0, Samples = new double[100] });
            CaptureEvent pass = MeasurementMath.AddMeasurement(capture, 0.001, "Vpp", 5.0, 4.5, 5.5);
            CaptureEvent fail = MeasurementMath.AddMeasurement(capture, 0.002, "Vpp", 6.0, 4.5, 5.5);
            var db = new EventDatabase(capture);
            SelfTest.Check(pass.Kind == "measurement" && fail.Kind == "error"
                && pass.Label == "Vpp = 5 (limits 4.5 .. 5.5)"
                && fail.Label == "Vpp = 6 (limits 4.5 .. 5.5) — OUT OF LIMITS"
                && db.CountOfKind("measurement") == 1 && db.CountOfKind("error") == 1
                && db.Between(0.0, 0.003).Count == 2,
                "events: in-limit -> kind measurement, out-of-limit -> kind error with the OUT OF LIMITS suffix; both land in the EventDatabase",
                pass.Kind + "/" + fail.Kind + " · " + db.Summary());

            // ---- honest validations ----------------------------------------------
            SelfTest.CheckThrows<ArgumentNullException>(delegate
            {
                MeasurementMath.Statistics(null, 0, 1);
            }, "validation: a null array is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MeasurementMath.Statistics(new double[10], 5, 3);
            }, "validation: i0 > i1 is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MeasurementMath.Statistics(new double[10], 0, 10);
            }, "validation: i1 beyond the array is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MeasurementMath.Delay(new double[10], new double[9], 1000.0, 0, 8, 4);
            }, "validation: delay needs two equal-length channels");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MeasurementMath.Delay(new double[10], new double[10], 1000.0, 0, 9, 0);
            }, "validation: a zero lag bound is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MeasurementMath.Area(new double[10], 0.0, 0, 9);
            }, "validation: a zero sample rate is rejected");
            SelfTest.CheckThrows<ArgumentNullException>(delegate
            {
                MeasurementMath.AddMeasurement(null, 0.0, "Vpp", 5.0, null, null);
            }, "validation: a null capture is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MeasurementMath.AddMeasurement(capture, 0.0, "  ", 5.0, null, null);
            }, "validation: a blank measurement label is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                MeasurementMath.AddMeasurement(capture, 0.0, "Vpp", double.NaN, null, null);
            }, "validation: a NaN measurement value is rejected");
        }

        private static double[] BuildConstant(double value, int count)
        {
            var x = new double[count];
            for (int i = 0; i < count; i++) x[i] = value;
            return x;
        }

        private static double[] BuildRamp(int count)
        {
            var x = new double[count];
            for (int i = 0; i < count; i++) x[i] = i;
            return x;
        }

        /// <summary>The pulse fixture (fs = 1 kS/s, 200 samples): base 0, a 1.1 V
        /// two-sample pre-edge excursion at 85/86, the main edge at 100 (held),
        /// a 1.2 V overshoot spike, then the 1.0 V plateau. Mirror-derived:
        /// Top = 1.0, Base = 0.0, overshoot = 20 %, preshoot = 10 %.</summary>
        private static double[] BuildPulse()
        {
            var x = new double[200];
            x[85] = 1.1;
            x[86] = 1.1;
            x[100] = 1.2;
            for (int i = 101; i < 200; i++) x[i] = 1.0;
            return x;
        }

        // R101b: this helper is PRIVATE PER CLASS (the standing rule) — the
        // first R101 build failed because MeasurementTests used MathEngine-
        // Tests' private Near (catch #9: 13 CS0103s in Core, every metadata
        // and XAML error downstream of that one miss).
        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // Epoch 1.5 (R105): HISTORY MODE — the bounded, thread-safe ring of
    // completed captures. Goldens hand-derived: capacity 3 over 5 adds
    // keeps ids {5,4,3}, drops 2, total 5; ids never recycle.
    // ====================================================================
    internal static class HistoryStoreTests
    {
        public static void Run()
        {
            SelfTest.Section("Data/history store (E1.5)");

            var store = new HistoryStore(3);
            var ch1 = new double[] { 1, 2, 3 };
            for (int i = 1; i <= 5; i++)
            {
                store.Add(new double[][] { ch1 }, 1000.0, "win " + i.ToString(CultureInfo.InvariantCulture),
                    "detail " + i.ToString(CultureInfo.InvariantCulture));
            }
            List<HistoryEntry> entries = store.Entries();
            SelfTest.Check(store.Count == 3 && store.DroppedCount == 2 && store.TotalAdded == 5
                && entries.Count == 3
                && entries[0].Id == 5 && entries[1].Id == 4 && entries[2].Id == 3
                && store.MostRecent == entries[0] && store.MostRecent.Label == "win 5",
                "ring: capacity 3 over 5 adds keeps the NEWEST three (ids 5, 4, 3), drops 2, counts 5 total",
                store.Summary());

            SelfTest.Check(store.ById(4) != null && store.ById(4).Detail == "detail 4" && store.ById(2) == null,
                "lookup: ById finds the retained entry; a DROPPED id is an honest null (ids never recycle)");

            SelfTest.Check(store.Summary() == "3 captures · 2 dropped (ring 3)",
                "summary line is exact",
                store.Summary());

            HistoryEntry kept = store.ById(5);
            SelfTest.Check(kept.Channels[0] == ch1 && kept.SampleRateHz == 1000.0
                && Math.Abs((DateTime.UtcNow - kept.CapturedUtc).TotalMinutes) < 5.0,
                "entry: channels are kept BY REFERENCE, rate and timestamp preserved",
                kept.Label + " / " + kept.Detail);

            store.Clear();
            SelfTest.Check(store.Count == 0 && store.DroppedCount == 0 && store.TotalAdded == 0
                && store.MostRecent == null && store.Summary() == "0 captures",
                "clear: full reset (entries, drop accounting, id sequence)");

            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new HistoryStore(0);
            }, "validation: capacity 0 is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new HistoryStore(10001);
            }, "validation: capacity 10001 is rejected (the bound is 1..10000)");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new HistoryStore(5).Add(null, 1000.0, "x", "");
            }, "validation: null channels are rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new HistoryStore(5).Add(new double[][] { new double[0] }, 1000.0, "x", "");
            }, "validation: an empty channel is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new HistoryStore(5).Add(new double[][] { new double[] { 1 } }, 0.0, "x", "");
            }, "validation: a zero sample rate is rejected");

            // ---- thread smoke: 4 workers x 250 adds on a capacity-10 ring ----
            var shared = new HistoryStore(10);
            var threads = new Thread[4];
            for (int t = 0; t < threads.Length; t++)
            {
                threads[t] = new Thread(delegate(object state)
                {
                    int worker = (int)state;
                    for (int i = 0; i < 250; i++)
                    {
                        shared.Add(new double[][] { new double[] { worker } }, 1000.0, "w" + worker, "");
                    }
                });
                threads[t].Start(t);
            }
            foreach (Thread thread in threads) thread.Join();
            var ids = new HashSet<int>();
            foreach (HistoryEntry entry in shared.Entries()) ids.Add(entry.Id);
            SelfTest.Check(shared.Count == 10 && shared.TotalAdded == 1000 && shared.DroppedCount == 990
                && ids.Count == 10,
                "thread safety: 4 workers x 250 adds -> exactly 10 retained, 1000 counted, 990 dropped, 10 DISTINCT ids",
                shared.Summary());
        }
    }

    // ====================================================================
    // Epoch 1.5 (R105): SEGMENTED ACQUISITION — the trigger-driven
    // sequence-mode collector over EdgeStreamTrigger. Every golden below
    // was derived from a Python mirror of the EXACT state machine BEFORE
    // this suite was written (square wave, period 100, rising crossings
    // at 100/200/300...; the ring absorbs the sample AFTER the trigger
    // check — that off-by-one was caught BY the mirror).
    // ====================================================================
    internal static class SegmentedCollectorTests
    {
        public static void Run()
        {
            SelfTest.Section("Data/segmented acquisition (E1.5)");

            // ---- case A: three 30-sample segments, rearm 0 ----------------
            SegmentedCollector collector = Build(10, 20, 3, 0, 0);
            int completions = FeedSquare(collector, 0, 999);
            List<AcquisitionSegment> segments = collector.Segments();
            bool geometry = completions == 3 && segments.Count == 3
                && collector.Finished && collector.StopReason == "segments" && collector.Examined == 320;
            long[] starts = { 90, 190, 290 };
            long[] trigs = { 100, 200, 300 };
            for (int s = 0; geometry && s < 3; s++)
            {
                AcquisitionSegment seg = segments[s];
                geometry = geometry && seg.StartIndex == starts[s] && seg.TriggerIndex == trigs[s]
                    && seg.Samples.Length == 30 && seg.TriggerIndex - seg.StartIndex == 10
                    && seg.Complete;
                if (geometry)
                {
                    for (int i = 0; i < 10; i++) geometry = geometry && seg.Samples[i] == 0.0;
                    for (int i = 10; i < 30; i++) geometry = geometry && seg.Samples[i] == 1.0;
                }
            }
            SelfTest.Check(geometry,
                "sequence: 3 segments [90..119]/[190..219]/[290..319], trigger at offset 10, ten 0s then twenty 1s, examined 320, stop 'segments'",
                "segments " + segments.Count + ", examined " + collector.Examined);

            // ---- case B: re-arm dead time swallows the 200 crossing ------
            collector = Build(10, 20, 2, 150, 0);
            FeedSquare(collector, 0, 999);
            segments = collector.Segments();
            SelfTest.Check(segments.Count == 2 && segments[0].StartIndex == 90
                && segments[1].StartIndex == 290 && collector.Examined == 320,
                "re-arm: 150 samples of dead time after segment 1 swallows the 200 crossing -> segments start at 90 and 290",
                "starts " + segments[0].StartIndex + "/" + segments[1].StartIndex);

            // ---- case C: pre-clamp at the stream start --------------------
            collector = Build(150, 20, 1, 0, 0);
            FeedSquare(collector, 0, 999);
            AcquisitionSegment clamped = collector.Segments()[0];
            SelfTest.Check(clamped.StartIndex == 0 && clamped.Samples.Length == 120
                && clamped.TriggerIndex - clamped.StartIndex == 100
                && clamped.Samples[49] == 1.0 && clamped.Samples[50] == 0.0 && clamped.Samples[99] == 0.0
                && clamped.Samples[100] == 1.0 && clamped.Samples[119] == 1.0,
                "pre-clamp: pre=150 with only 100 samples seen -> the segment starts at 0 (trigger at offset 100), 120 samples",
                "start " + clamped.StartIndex + ", len " + clamped.Samples.Length);

            // ---- case D: the budget keeps the partial segment -------------
            collector = Build(10, 20, 0, 0, 105);
            FeedSquare(collector, 0, 999);
            segments = collector.Segments();
            bool partial = segments.Count == 1 && segments[0].StartIndex == 90
                && segments[0].Samples.Length == 15 && !segments[0].Complete
                && collector.StopReason == "budget" && collector.Examined == 105;
            if (partial)
            {
                for (int i = 0; i < 10; i++) partial = partial && segments[0].Samples[i] == 0.0;
                for (int i = 10; i < 15; i++) partial = partial && segments[0].Samples[i] == 1.0;
            }
            SelfTest.Check(partial,
                "budget: 105-sample budget cuts the first segment at 15 samples — KEPT with Complete=false (no silent loss)",
                "len " + (segments.Count > 0 ? segments[0].Samples.Length : 0));

            // ---- case E: post = 1 completes at the trigger sample ---------
            collector = Build(10, 1, 1, 0, 0);
            FeedSquare(collector, 0, 999);
            AcquisitionSegment immediate = collector.Segments()[0];
            SelfTest.Check(immediate.StartIndex == 90 && immediate.Samples.Length == 11
                && immediate.Samples[10] == 1.0,
                "post=1: the segment completes AT the trigger sample (11 samples, trigger last)");

            // ---- case F: Stop mid-fill keeps the partial segment ----------
            collector = Build(10, 20, 0, 0, 0);
            FeedSquare(collector, 0, 109);
            collector.Stop("user");
            segments = collector.Segments();
            SelfTest.Check(segments.Count == 1 && segments[0].StartIndex == 90
                && segments[0].Samples.Length == 20 && !segments[0].Complete
                && collector.StopReason == "user" && collector.Finished,
                "stop: Stop mid-fill closes the partial segment (20 samples, Complete=false) and echoes the reason",
                "len " + segments[0].Samples.Length + ", reason " + collector.StopReason);

            // ---- case G: no trigger at all --------------------------------
            collector = Build(10, 20, 0, 0, 50);
            for (long i = 0; i < 50; i++) collector.Feed(i, 0.0);
            SelfTest.Check(collector.SegmentCount == 0 && collector.Finished
                && collector.StopReason == "budget" && collector.Examined == 50,
                "idle: a never-firing trigger with a 50-sample budget stops cleanly with zero segments");

            // ---- snapshot independence ------------------------------------
            collector = Build(10, 20, 0, 0, 0);
            FeedSquare(collector, 0, 119);
            List<AcquisitionSegment> snapshot = collector.Segments();
            FeedSquare(collector, 120, 219);
            SelfTest.Check(snapshot.Count == 1 && collector.SegmentCount == 2,
                "snapshot: Segments() returns a copy — later feeds never mutate an earlier snapshot");

            // ---- stop while idle / running state --------------------------
            collector = Build(10, 20, 0, 0, 0);
            collector.Stop("idle");
            SelfTest.Check(collector.Finished && collector.StopReason == "idle" && collector.SegmentCount == 0,
                "stop while idle: finished with the echoed reason, zero segments");
            collector = Build(10, 20, 0, 0, 0);
            FeedSquare(collector, 0, 50);
            SelfTest.Check(!collector.Finished && collector.StopReason == null,
                "running: mid-stream the collector reports not-finished with a null reason");

            // ---- validation ------------------------------------------------
            SelfTest.CheckThrows<ArgumentNullException>(delegate
            {
                new SegmentedCollector(null, 10, 20, 0, 0, 0);
            }, "validation: a null trigger is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new SegmentedCollector(new EdgeStreamTrigger(0.5, TriggerEdge.Rising), 10, 0, 0, 0, 0);
            }, "validation: post = 0 is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new SegmentedCollector(new EdgeStreamTrigger(0.5, TriggerEdge.Rising), -1, 20, 0, 0, 0);
            }, "validation: a negative pre count is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new SegmentedCollector(new EdgeStreamTrigger(0.5, TriggerEdge.Rising), 10, 20, 0, -5, 0);
            }, "validation: a negative re-arm is rejected");
        }

        /// <summary>The square fixture: period 100 (50 high, 50 low), so rising
        /// crossings of level 0.5 sit at samples 100, 200, 300, ...</summary>
        private static double Sq(long index)
        {
            return (index / 50) % 2 == 0 ? 1.0 : 0.0;
        }

        private static SegmentedCollector Build(int pre, int post, int maxSegments, int rearm, long budget)
        {
            return new SegmentedCollector(new EdgeStreamTrigger(0.5, TriggerEdge.Rising),
                pre, post, maxSegments, rearm, budget);
        }

        /// <summary>Feed the square fixture [from..to]; returns how many feeds
        /// COMPLETED a segment (the Feed return contract).</summary>
        private static int FeedSquare(SegmentedCollector collector, long from, long to)
        {
            int completions = 0;
            for (long i = from; i <= to; i++)
            {
                if (collector.Feed(i, Sq(i))) completions++;
            }
            return completions;
        }
    }

    // ====================================================================
    // Epoch 1.6 (R107): the .enfsession container — captures + config +
    // results + annotations, "load -> restore everything". The payload
    // checksum golden (D8BF10E97F0D63A1 over the 7-sample fixture) and the
    // byte layout were derived in a Python mirror BEFORE this suite.
    // ====================================================================
    internal static class SessionFileTests
    {
        public static void Run()
        {
            SelfTest.Section("Data/session container (E1.6)");
            string dir = Path.Combine(Path.GetTempPath(), "enfsession-selftest-" +
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "workbench.enfsession");
                var document = new SessionDocument
                {
                    Name = "bench A",
                    CreatedUtc = new DateTime(2026, 9, 19, 12, 0, 0, DateTimeKind.Utc),
                    AppTag = "selftest"
                };
                var captureA = new SessionCapture
                {
                    Label = "seg 1/8",
                    SampleRateHz = 1000.0,
                    CreatedUtc = new DateTime(2026, 9, 19, 11, 0, 0, DateTimeKind.Utc),
                    ChannelNames = new[] { "CH1", "CH3" },
                    Channels = new[]
                    {
                        new double[] { 1.0, 2.0, 3.0 },
                        new double[] { -4.5, 5.25, 6.75 }
                    },
                    TriggerIndex = 1
                };
                captureA.Annotations = new CaptureAnnotations();
                captureA.Annotations.AddPoint(0.001, "start");
                captureA.Annotations.AddRegion(0.002, 0.003, "burst");
                var captureB = new SessionCapture
                {
                    Label = "capture #2",
                    SampleRateHz = 48000.0,
                    Channels = new[] { new double[] { 0.125 } }
                };
                document.Captures.Add(captureA);
                document.Captures.Add(captureB);
                document.Config["vdiv_ch1"] = 2.5;
                document.Config["running"] = true;
                document.Config["label"] = "bench A cfg";
                document.Config["count"] = 7;
                document.Results.Add(new SessionResult
                {
                    Name = "Vpp", Channel = "CH1", Value = 7.75, Unit = "V", Pass = true
                });
                document.Results.Add(new SessionResult
                {
                    Name = "mean", Channel = "CH3", Value = 2.5, Unit = "V"
                });

                SessionFile.Save(path, document);
                SessionDocument loaded = SessionFile.Load(path);

                bool bits = loaded.Captures.Count == 2
                    && loaded.Captures[0].Channels.Length == 2
                    && loaded.Captures[0].Channels[0].Length == 3
                    && loaded.Captures[0].Channels[0][0] == 1.0
                    && loaded.Captures[0].Channels[0][2] == 3.0
                    && loaded.Captures[0].Channels[1][0] == -4.5
                    && loaded.Captures[0].Channels[1][2] == 6.75
                    && loaded.Captures[1].Channels[0][0] == 0.125;
                SelfTest.Check(bits,
                    "round-trip: both captures, every channel, bit-exact doubles");
                SelfTest.Check(loaded.Name == "bench A" && loaded.AppTag == "selftest"
                    && loaded.CreatedUtc == document.CreatedUtc
                    && loaded.Captures[0].Label == "seg 1/8"
                    && loaded.Captures[0].SampleRateHz == 1000.0
                    && loaded.Captures[0].CreatedUtc == captureA.CreatedUtc
                    && loaded.Captures[0].TriggerIndex == 1
                    && loaded.Captures[1].TriggerIndex == -1,
                    "round-trip: names, tags, timestamps, rates, trigger offsets");
                SelfTest.Check(loaded.Captures[0].ChannelNames[0] == "CH1"
                    && loaded.Captures[0].ChannelNames[1] == "CH3"
                    && loaded.Captures[1].ChannelNames[0] == "CH1",
                    "round-trip: explicit channel names kept, missing ones defaulted to CH1..CHn");
                SelfTest.Check(loaded.Config.Count == 4
                    && (double)loaded.Config["vdiv_ch1"] == 2.5
                    && (bool)loaded.Config["running"]
                    && (string)loaded.Config["label"] == "bench A cfg"
                    && Convert.ToInt32(loaded.Config["count"], CultureInfo.InvariantCulture) == 7,
                    "round-trip: the opaque config dictionary (double/bool/string/int scalars)");
                SelfTest.Check(loaded.Results.Count == 2
                    && loaded.Results[0].Name == "Vpp" && loaded.Results[0].Pass == true
                    && loaded.Results[0].Value == 7.75 && loaded.Results[0].Unit == "V"
                    && loaded.Results[1].Name == "mean" && loaded.Results[1].Pass == null
                    && loaded.Results[1].Channel == "CH3",
                    "round-trip: result rows with the pass tri-state (true and null)");
                SelfTest.Check(loaded.Captures[0].Annotations != null
                    && loaded.Captures[0].Annotations.Count == 2
                    && loaded.Captures[0].Annotations.Points[0].Label == "start"
                    && Math.Abs(loaded.Captures[0].Annotations.Points[0].TimeSeconds - 0.001) < 1e-12
                    && loaded.Captures[0].Annotations.Regions[0].Label == "burst",
                    "round-trip: annotations ride the capture (point + region)");

                // ---- byte-layout goldens (the Python mirror) ----------------
                byte[] raw = File.ReadAllBytes(path);
                SelfTest.Check(raw[0] == (byte)'E' && raw[7] == (byte)'1'
                    && raw.Length == 12 + BitConverter.ToInt32(raw, 8) + 56,
                    "layout: magic ENFSESS1, int32 header length at 8, 56-byte payload");
                int headerLength = BitConverter.ToInt32(raw, 8);
                var header = (Dictionary<string, object>)Json.Read(
                    new System.Text.UTF8Encoding(false).GetString(raw, 12, headerLength));
                SelfTest.Check(Dicts.AsInt(header, "schema_version", 0) == 1
                    && Dicts.AsString(header, "payload_checksum", "") == "D8BF10E97F0D63A1",
                    "layout: schema 1 declared; the payload checksum matches the Python-mirror golden",
                    Dicts.AsString(header, "payload_checksum", ""));
                SelfTest.Check(raw[12 + headerLength] == 0x00 && raw[12 + headerLength + 7] == 0x3F,
                    "layout: the payload starts with the little-endian bits of 1.0");

                // ---- corruption detection -----------------------------------
                string corruptPath = Path.Combine(dir, "corrupt.enfsession");
                SessionFile.Save(corruptPath, document);
                byte[] bytes = File.ReadAllBytes(corruptPath);
                bytes[bytes.Length - 1] ^= 0xFF;
                File.WriteAllBytes(corruptPath, bytes);
                SelfTest.Check(ThrowsInvalidData(corruptPath),
                    "corruption: a flipped payload byte fails the checksum");

                string magicPath = Path.Combine(dir, "magic.enfsession");
                SessionFile.Save(magicPath, document);
                byte[] magic = File.ReadAllBytes(magicPath);
                magic[0] = (byte)'X';
                File.WriteAllBytes(magicPath, magic);
                SelfTest.Check(ThrowsInvalidData(magicPath), "corruption: bad magic rejected");

                string truncPath = Path.Combine(dir, "trunc.enfsession");
                SessionFile.Save(truncPath, document);
                byte[] trunc = File.ReadAllBytes(truncPath);
                using (var fs = new FileStream(truncPath, FileMode.Create))
                {
                    fs.Write(trunc, 0, trunc.Length - 3);
                }
                SelfTest.Check(ThrowsInvalidData(truncPath), "corruption: a truncated file rejected");

                // ---- counts must sum to the payload (header patched, payload
                //      checksum still valid — only the sum rule can catch it) --
                string sumPath = Path.Combine(dir, "sum.enfsession");
                SessionFile.Save(sumPath, document);
                byte[] sumBytes = File.ReadAllBytes(sumPath);
                int sumHeaderLength = BitConverter.ToInt32(sumBytes, 8);
                var sumHeader = (Dictionary<string, object>)Json.Read(
                    new System.Text.UTF8Encoding(false).GetString(sumBytes, 12, sumHeaderLength));
                var sumCaptures = (object[])sumHeader["captures"];
                var first = (Dictionary<string, object>)sumCaptures[0];
                first["channel_counts"] = new List<object> { 3L, 3L, 2L };   // 8 != 7
                byte[] patchedHeader = new System.Text.UTF8Encoding(false).GetBytes(Json.Write(sumHeader));
                using (var fs = new FileStream(sumPath, FileMode.Create))
                {
                    fs.Write(sumBytes, 0, 8);
                    byte[] len = BitConverter.GetBytes(patchedHeader.Length);
                    fs.Write(len, 0, 4);
                    fs.Write(patchedHeader, 0, patchedHeader.Length);
                    fs.Write(sumBytes, 12 + sumHeaderLength, sumBytes.Length - 12 - sumHeaderLength);
                }
                SelfTest.Check(ThrowsInvalidData(sumPath),
                    "integrity: channel counts that do not sum to the payload are rejected");

                // ---- atomic saves --------------------------------------------
                SelfTest.Check(!File.Exists(path + ".tmp"), "save leaves no temp file");
                document.Name = "bench A v2";
                SessionFile.Save(path, document);
                SelfTest.Check(SessionFile.Load(path).Name == "bench A v2",
                    "save overwrites atomically");

                // ---- validation (honest refusals on save) --------------------
                SelfTest.CheckThrows<ArgumentException>(delegate
                {
                    SessionFile.Save(Path.Combine(dir, "x.enfsession"), new SessionDocument
                    {
                        Captures = { new SessionCapture { SampleRateHz = 0.0,
                            Channels = new[] { new double[] { 1 } } } }
                    });
                }, "validation: a zero sample rate is refused");
                SelfTest.CheckThrows<ArgumentException>(delegate
                {
                    SessionFile.Save(Path.Combine(dir, "x.enfsession"), new SessionDocument
                    {
                        Captures = { new SessionCapture { SampleRateHz = 1.0,
                            Channels = new[] { new double[] { 1 }, new double[0] } } }
                    });
                }, "validation: an empty channel is refused");
                SelfTest.CheckThrows<ArgumentException>(delegate
                {
                    SessionFile.Save(Path.Combine(dir, "x.enfsession"), new SessionDocument
                    {
                        Captures = { new SessionCapture { SampleRateHz = 1.0, TriggerIndex = 9,
                            Channels = new[] { new double[] { 1 } } } }
                    });
                }, "validation: a trigger index outside the capture is refused");
                SelfTest.CheckThrows<ArgumentException>(delegate
                {
                    SessionFile.Save(Path.Combine(dir, "x.enfsession"), new SessionDocument
                    {
                        Results = { new SessionResult { Name = "bad", Value = double.NaN } }
                    });
                }, "validation: a NaN result value is refused");
                SelfTest.CheckThrows<ArgumentException>(delegate
                {
                    var bad = new SessionCapture
                    {
                        SampleRateHz = 1000.0,
                        Channels = new[] { new double[] { 1, 2, 3 } }
                    };
                    bad.Annotations = new CaptureAnnotations();
                    bad.Annotations.AddPoint(10.0, "nowhere");   // capture is 3 ms long
                    SessionFile.Save(Path.Combine(dir, "x.enfsession"), new SessionDocument
                    {
                        Captures = { bad }
                    });
                }, "validation: an annotation outside the capture span is refused");

                // ---- an empty session is a legal session ---------------------
                string emptyPath = Path.Combine(dir, "empty.enfsession");
                SessionFile.Save(emptyPath, new SessionDocument { Name = "blank" });
                SessionDocument empty = SessionFile.Load(emptyPath);
                SelfTest.Check(empty.Name == "blank" && empty.Captures.Count == 0
                    && empty.Config.Count == 0 && empty.Results.Count == 0,
                    "an empty session (no captures) round-trips cleanly");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }

        private static bool ThrowsInvalidData(string path)
        {
            try
            {
                SessionFile.Load(path);
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    // ====================================================================
    // R111 (A2, closes E1.6): the GOLDEN CAPTURE CORPUS — checked-in data
    // fixtures that extend the self-test discipline from code to DATA.
    // Five files in SelfTest/GoldenCaptures (three .enfcap v1, one v2
    // unified, one .enfsession), generated by a Python mirror of the exact
    // file formats and verified bit-level: every checksum below was
    // computed over the real payload bytes before the files were written.
    // A serialization regression (format drift, byte-order change, checksum
    // alteration) breaks these checks — the loader itself also re-verifies
    // the checksum on every load, so a green run proves the bytes intact.
    // ====================================================================
    internal static class GoldenCorpusTests
    {
        public static void Run()
        {
            SelfTest.Section("Data/golden capture corpus (A2)");
            string dir = ResolveCorpusDir();
            SelfTest.Check(dir != null,
                "the golden corpus ships with the build (GoldenCaptures/ next to the exe, or the source tree)",
                dir ?? "not found");
            if (dir == null) return;   // everything below needs the files

            // ---- sine_1khz.enfcap (v1, annotated) ------------------------
            CaptureData sine = CaptureFile.Load(Path.Combine(dir, "sine_1khz.enfcap"));
            SelfTest.Check(sine.SampleRateHz == 100000.0 && sine.Samples.Length == 1000
                && sine.SourceType == "corpus/sine"
                && sine.Annotations != null && sine.Annotations.Points.Count == 2
                && sine.Annotations.Points[0].Label == "peak"
                && Math.Abs(sine.Annotations.Points[0].TimeSeconds - 0.0025) < 1e-12
                && sine.Annotations.Regions.Count == 1
                && Math.Abs(sine.Annotations.Regions[0].StartSeconds - 0.01) < 1e-12
                && Math.Abs(sine.Annotations.Regions[0].EndSeconds - 0.015) < 1e-12,
                "sine fixture: v1 header, annotations (2 points + 1 region) round-trip",
                sine.SourceType + " / " + sine.Samples.Length + " smp");

            double sumSquares = 0.0;
            for (int i = 0; i < sine.Samples.Length; i++) sumSquares += sine.Samples[i] * sine.Samples[i];
            double rms = Math.Sqrt(sumSquares / sine.Samples.Length);
            SelfTest.Check(sine.Samples[0] == 0.0
                && Near(sine.Samples[25], 0.7)
                && Math.Abs(sine.Samples[250]) < 1e-12
                && Near(rms, 0.4949747468305832),
                "sine fixture: 10 cycles of 0.7 V — peak 0.7 @25, zero @250, RMS 0.7/sqrt(2) (the golden values)",
                rms.ToString("R", CultureInfo.InvariantCulture));

            // ---- square_edges.enfcap (v1) ---------------------------------
            CaptureData square = CaptureFile.Load(Path.Combine(dir, "square_edges.enfcap"));
            SelfTest.Check(square.SampleRateHz == 1000000.0 && square.Samples.Length == 1000
                && square.Samples[0] == 1.0
                && square.Samples[30] == 0.5 && square.Samples[31] == 0.0
                && square.Samples[90] == 0.5 && square.Samples[91] == 1.0,
                "square fixture: 10 kHz @ 1 MS/s, 2-sample linear edges (1 -> 0.5 -> 0 and back)");

            // ---- noisy_ramp.enfcap (v1, seeded LCG — bit-deterministic) ---
            CaptureData ramp = CaptureFile.Load(Path.Combine(dir, "noisy_ramp.enfcap"));
            SelfTest.Check(ramp.Samples.Length == 500
                && Near(ramp.Samples[0], 0.0016461517941206694)
                && Near(ramp.Samples[123], 0.24675953226231173)
                && Near(ramp.Samples[499], 1.0085006815753876),
                "ramp fixture: seeded LCG noise (seed 42) reproduces the exact float64s");

            // ---- mixed_2ch.enfcap (v2 unified) ----------------------------
            UnifiedCapture mixed = CaptureFile.LoadUnified(Path.Combine(dir, "mixed_2ch.enfcap"));
            bool mixedModel = mixed.Analog.Count == 2 && mixed.Digital.Count == 1
                && mixed.Analog[0].Name == "CH_A" && mixed.Analog[0].SampleRateHz == 10000.0
                && mixed.Analog[0].Samples.Length == 200 && mixed.Analog[0].ProbeScale == 1.0
                && mixed.Analog[1].Name == "CH_B" && mixed.Analog[1].ProbeScale == 10.0
                && mixed.Digital[0].Name == "SPI" && mixed.Digital[0].LaneCount == 8
                && mixed.Digital[0].Words.Length == 200 && mixed.Digital[0].SampleRateHz == 100000.0;
            SelfTest.Check(mixedModel,
                "mixed fixture: v2 unified — 2 analog (CH_A x1, CH_B x10) + 1 digital group (SPI, 8 lanes)",
                mixed.Analog.Count + " analog / " + mixed.Digital.Count + " digital");
            SelfTest.Check(Near(mixed.Analog[0].Samples[5], 0.5)
                && Near(mixed.Analog[1].Samples[0], 0.25)
                && mixed.Digital[0].Words[0] == 0xA5000000u
                && mixed.Digital[0].Words[199] == 0xA50000C7u,
                "mixed fixture: analog + packed-lane word values (0xA5 counter pattern)");
            SelfTest.Check(mixed.Notes == "the mixed-signal corpus fixture"
                && mixed.TriggerDescription == "edge CH_A rising 0.1"
                && mixed.Annotations != null && mixed.Annotations.Points.Count == 1
                && mixed.Annotations.Points[0].Label == "mid",
                "mixed fixture: notes, trigger description and the annotation point round-trip");

            // ---- v1 transparency through the v2 loader ---------------------
            UnifiedCapture transparent = CaptureFile.LoadUnified(Path.Combine(dir, "sine_1khz.enfcap"));
            SelfTest.Check(transparent.Analog.Count == 1 && transparent.Analog[0].Samples.Length == 1000
                && transparent.Digital.Count == 0
                && Near(transparent.Analog[0].Samples[25], 0.7),
                "v1 files load transparently through the unified (v2) loader");

            // ---- session_min.enfsession (the R107 container as data) ------
            SessionDocument session = SessionFile.Load(Path.Combine(dir, "session_min.enfsession"));
            SelfTest.Check(session.Name == "corpus session" && session.AppTag == "golden-corpus"
                && session.Captures.Count == 2
                && session.Captures[0].Label == "sine head" && session.Captures[0].SampleRateHz == 1000.0
                && session.Captures[0].TriggerIndex == 25
                && session.Captures[1].Label == "steps" && session.Captures[1].TriggerIndex == -1,
                "session fixture: the container round-trips (name, 2 captures, trigger offsets)",
                session.Name);
            SelfTest.Check(session.Captures[0].Channels[0].Length == 100
                && Near(session.Captures[0].Channels[0][25], 0.7)
                && Near(session.Captures[0].Channels[0][99], -0.043953363670519906)
                && session.Captures[1].Channels[0].Length == 3
                && session.Captures[1].Channels[0][0] == 1.0
                && session.Captures[1].Channels[0][2] == 3.0,
                "session fixture: capture payloads bit-faithful (sine head + steps)");
            SelfTest.Check(session.Config.Count == 2
                && (double)session.Config["vdiv_ch1"] == 2.5
                && (string)session.Config["label"] == "corpus"
                && session.Results.Count == 2
                && session.Results[0].Name == "Vpp" && session.Results[0].Pass == true
                && session.Results[1].Name == "mean" && session.Results[1].Pass == null,
                "session fixture: config scalars + the result pass tri-state");

            // ---- byte layout: the container discipline on disk ------------
            // R111b (catch #14): the offsets are DERIVED from Magic.Length —
            // the v1 magic is SEVEN bytes (payload at 11), but this check was
            // first written with the session container's 12 (an 8-byte magic)
            // and demanded one byte too many. The FILE was correct; the assert
            // was off by one. Derived offsets can never drift again (the
            // round-17 loader lesson, now applied to the test side too).
            byte[] raw = File.ReadAllBytes(Path.Combine(dir, "sine_1khz.enfcap"));
            int magicLength = CaptureFile.Magic.Length;
            SelfTest.Check(raw.Length >= magicLength + 4
                && raw[0] == (byte)'E' && raw[magicLength - 1] == (byte)'1'
                && raw.Length == magicLength + 4 + BitConverter.ToInt32(raw, magicLength) + 8000,
                "byte layout: magic + int32 header length right after it + 8000-byte payload (1000 doubles) — offsets derived from Magic.Length");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Max(1.0, Math.Abs(expected));
        }

        /// <summary>Find the corpus: next to the exe (Content copy), or the
        /// source tree (bin runs). Honest null — the caller fails loudly.</summary>
        private static string ResolveCorpusDir()
        {
            var candidates = new List<string>();
            string baseDir = AppContext.BaseDirectory;
            candidates.Add(Path.Combine(baseDir, "GoldenCaptures"));
            string dir = baseDir;
            for (int i = 0; i < 6; i++)
            {
                DirectoryInfo parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
                candidates.Add(Path.Combine(dir, "GoldenCaptures"));
                candidates.Add(Path.Combine(dir, "src", "OcsFFT.Core", "SelfTest", "GoldenCaptures"));
            }
            foreach (string candidate in candidates)
            {
                if (File.Exists(Path.Combine(candidate, "corpus.txt"))) return candidate;
            }
            return null;
        }
    }

    // ====================================================================
    // Epoch 2.1 (R112): the DEVICE ABSTRACTION BORDER — IAcquisitionDevice
    // + SimulationBackend (deterministic SignalGenerator channels) +
    // FileBackend (.enfcap replay, the free-SKU on-ramp). The sensor/units
    // model (2.7 seed) rides every analog channel: the DEVICE applies the
    // profile, consumers only see engineering values. Goldens derived in a
    // Python mirror (shunt scaling; sine chunk values; the mixed_2ch corpus
    // slicing 60/60/60/20 with the 0xA5 word pattern).
    // ====================================================================
    internal static class DeviceBackendTests
    {
        public static void Run()
        {
            SelfTest.Section("Devices/acquisition border (E2.1)");

            // ---- sensor profiles ------------------------------------------
            SensorProfile shunt = SensorProfile.CurrentShunt(100.0, -0.001);
            SelfTest.Check(Near(shunt.ToEngineering(0.0025), 0.249)
                && Near(shunt.ToEngineering(-0.01), -1.001)
                && Near(shunt.ToEngineering(0.0), -0.001),
                "sensor profile: engineering = slope*raw + offset (100 A/V shunt, -0.001 A zero-cal)");
            SensorProfile negated = new SensorProfile { Unit = "A", Slope = -50.0 };
            SelfTest.Check(Near(negated.ToEngineering(0.01), -0.5)
                && Near(SensorProfile.Volts().ToEngineering(0.7), 0.7),
                "sensor profile: negative slopes are legal; Volts() is the identity default");
            SelfTest.Check(shunt.Validate() == null
                && new SensorProfile { Slope = 0 }.Validate() != null
                && new SensorProfile { Slope = double.NaN }.Validate() != null
                && new SensorProfile { Unit = " " }.Validate() != null,
                "sensor profile validation: zero/NaN slope and blank units are refused");

            // ---- request validation ---------------------------------------
            var caps = new DeviceCapabilities { DeviceId = "sim:0", Model = "test", SupportsTrigger = false };
            caps.Channels.Add(new DeviceChannel { Id = "CH1", Name = "CH1", MinRateHz = 1000, MaxRateHz = 100000 });
            SelfTest.Check(new AcquisitionRequest { SampleRateHz = 1000 }.Validate(caps) != null,
                "request: an empty channel list is refused");
            SelfTest.Check(new AcquisitionRequest
                {
                    SampleRateHz = 1000,
                    Channels = { new ChannelRequest { ChannelId = "NOPE" } }
                }.Validate(caps) != null,
                "request: an unknown channel is refused");
            SelfTest.Check(new AcquisitionRequest
                {
                    SampleRateHz = 999999,
                    Channels = { new ChannelRequest { ChannelId = "CH1" } }
                }.Validate(caps) != null,
                "request: a rate outside the channel bounds is refused");
            SelfTest.Check(new AcquisitionRequest
                {
                    SampleRateHz = 1000,
                    Channels = { new ChannelRequest { ChannelId = "CH1" } },
                    Trigger = new TriggerRequest { Mode = "edge", ChannelId = "CH1", Level = 0.5 }
                }.Validate(caps) != null,
                "request: a trigger against a non-trigger device is refused honestly");

            // ---- SimulationBackend: frames, values, units -----------------
            SimulationBackend sim = BuildSimDevice();
            sim.Open();
            SelfTest.Check(sim.State == DeviceState.Idle
                && sim.Capabilities.FindChannel("CH_VOLT") != null
                && sim.Capabilities.FindChannel("CH_AMP").Profile.Unit == "A",
                "simulation: open -> Idle; capabilities carry the channel profiles (CH_AMP in amperes)");

            var frames = new List<DeviceFrame>();
            var gotThree = new ManualResetEvent(false);
            sim.DataAvailable += delegate(object sender, DeviceDataEventArgs e)
            {
                lock (frames)
                {
                    frames.Add(e.Frame);
                    if (frames.Count == 3) gotThree.Set();
                }
            };
            sim.Configure(new AcquisitionRequest
            {
                SampleRateHz = 100000.0,
                Channels =
                {
                    new ChannelRequest { ChannelId = "CH_VOLT" },
                    new ChannelRequest { ChannelId = "CH_AMP" }
                }
            });
            SelfTest.Check(sim.State == DeviceState.Armed, "simulation: Configure -> Armed");
            sim.Start();
            bool collected = gotThree.WaitOne(5000);
            sim.Stop();
            SelfTest.Check(collected && sim.State == DeviceState.Idle,
                "simulation: Start -> Streaming; Stop -> Idle (frames were collected)");
            lock (frames)
            {
                SelfTest.Check(frames.Count >= 3
                    && frames[0].FirstSampleIndex == 0
                    && frames[1].FirstSampleIndex == 250
                    && frames[2].FirstSampleIndex == 500
                    && frames[0].SampleRateHz == 100000.0
                    && frames[0].Channels.Count == 2,
                    "simulation: frames arrive in order (indexes 0/250/500, 250 samples each, 2 channels lockstep)",
                    frames.Count.ToString(CultureInfo.InvariantCulture) + " frames");
                double[] f0 = FindChannelData(frames[0], "CH_VOLT");
                double[] f1 = FindChannelData(frames[1], "CH_VOLT");
                double[] f2 = FindChannelData(frames[2], "CH_VOLT");
                SelfTest.Check(f0 != null && f1 != null && f2 != null
                    && Near(f0[125], 0.7)
                    && Math.Abs(f1[0]) < 1e-12
                    && Near(f2[249], 0.0439533636705204),
                    "simulation: the sine goldens (0.7 @125, zero @250, 0.0439533636705204 @749) — mirror-derived");
                DeviceChannelData amps = FindChannelDataObject(frames[0], "CH_AMP");
                SelfTest.Check(amps != null && amps.Unit == "A" && Near(amps.Analog[125], 7.0),
                    "simulation: the DEVICE applies the sensor profile — raw 0.7 V arrives as 7.0 A");
            }

            // determinism: a second device with the same seeds replays identically
            SimulationBackend sim2 = BuildSimDevice();
            sim2.Open();
            var firstFrame = new DeviceFrame[1];
            var gotOne = new ManualResetEvent(false);
            sim2.DataAvailable += delegate(object sender, DeviceDataEventArgs e)
            {
                if (firstFrame[0] == null) { firstFrame[0] = e.Frame; gotOne.Set(); }
            };
            sim2.Configure(new AcquisitionRequest
            {
                SampleRateHz = 100000.0,
                Channels = { new ChannelRequest { ChannelId = "CH_VOLT" } }
            });
            sim2.Start();
            gotOne.WaitOne(5000);
            sim2.Stop();
            SelfTest.Check(firstFrame[0] != null
                && Near(FindChannelData(firstFrame[0], "CH_VOLT")[125], 0.7),
                "simulation: deterministic per seed — a fresh device reproduces the exact stream");

            // state machine honesty
            SelfTest.CheckThrows<InvalidOperationException>(delegate
            {
                SimulationBackend s = BuildSimDevice();
                s.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 100000.0,
                    Channels = { new ChannelRequest { ChannelId = "CH_VOLT" } }
                });
            }, "simulation: Configure before Open is refused");
            SelfTest.CheckThrows<InvalidOperationException>(delegate
            {
                SimulationBackend s = BuildSimDevice();
                s.Open();
                s.Start();
            }, "simulation: Start before Configure is refused");
            SelfTest.CheckThrows<InvalidOperationException>(delegate
            {
                SimulationBackend s = BuildSimDevice();
                s.Open();
                s.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 100000.0,
                    Channels = { new ChannelRequest { ChannelId = "CH_VOLT" } }
                });
                s.Start();
                s.Stop();
                s.Start();   // Idle, not Armed
            }, "simulation: Start after Stop (Idle) is refused — re-Configure first");
            sim.Stop();   // already idle: the documented no-op
            sim.Close();
            sim2.Close();
            SelfTest.Check(sim.State == DeviceState.Disconnected,
                "simulation: Close -> Disconnected; Stop when idle is a safe no-op");

            // ---- the fault path -------------------------------------------
            var faulted = new SimulationBackend(BuildFaultCaps(),
                new Dictionary<string, ISampleSource> { { "CH1", new ThrowingSource() } }, 16, 0);
            faulted.Open();
            faulted.Configure(new AcquisitionRequest
            {
                SampleRateHz = 1000.0,
                Channels = { new ChannelRequest { ChannelId = "CH1" } }
            });
            string faultMessage = null;
            var faultSeen = new ManualResetEvent(false);
            faulted.Error += delegate(object sender, DeviceErrorEventArgs e)
            {
                faultMessage = e.Message;
                faultSeen.Set();
            };
            faulted.Start();
            faultSeen.WaitOne(5000);
            SelfTest.Check(faulted.State == DeviceState.Faulted
                && faultMessage != null && faultMessage.Contains("source exploded"),
                "simulation: a failing source faults the device and reports through Error",
                faultMessage ?? "no error");

            // ---- ctor honesty ----------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                var badCaps = new DeviceCapabilities();
                badCaps.Channels.Add(new DeviceChannel { Id = "D0", Digital = true, LaneCount = 4 });
                new SimulationBackend(badCaps, new Dictionary<string, ISampleSource>(), 16, 0);
            }, "simulation: digital channels are refused (no digital sources — use FileBackend)");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                var badCaps = new DeviceCapabilities();
                badCaps.Channels.Add(new DeviceChannel { Id = "CH9" });
                new SimulationBackend(badCaps, new Dictionary<string, ISampleSource>(), 16, 0);
            }, "simulation: an analog channel without a source is refused");

            // ---- FileBackend: the golden corpus as a device ----------------
            string corpus = ResolveCorpusDir();
            SelfTest.Check(corpus != null, "file backend: the corpus is reachable");
            if (corpus != null)
            {
                var file = new FileBackend(Path.Combine(corpus, "mixed_2ch.enfcap"));
                SelfTest.CheckThrows<InvalidOperationException>(delegate { file.Start(); },
                    "file backend: Start before Open is refused");
                file.Open();
                SelfTest.Check(file.State == DeviceState.Idle
                    && file.Capabilities.Channels.Count == 3
                    && file.Capabilities.FindChannel("CH_A").Profile.Unit == "V"
                    && file.Capabilities.FindChannel("SPI").LaneCount == 8
                    && file.Capabilities.MemorySamples == 600
                    && file.Capabilities.DeviceId.StartsWith("file:", StringComparison.Ordinal),
                    "file backend: capabilities are built FROM the capture (3 channels, units, lanes, 600 samples)");

                var replay = new List<DeviceFrame>();
                int completions = 0;
                var replayDone = new ManualResetEvent(false);
                file.SamplesPerFrame = 60;
                file.DataAvailable += delegate(object sender, DeviceDataEventArgs e)
                {
                    lock (replay) replay.Add(e.Frame);
                };
                file.Completed += delegate
                {
                    if (Interlocked.Increment(ref completions) == 1) replayDone.Set();
                };
                // R112c (catch #16): the fixture is DELIBERATELY mixed-rate
                // (analog 10 kHz, SPI 100 kHz) and the 2.1 request model is
                // one-rate-per-acquisition — so the analog pair replays as
                // one acquisition and the digital group as its own. The first
                // build asked for all three at 10 kHz; the per-channel bounds
                // validation refused it (the system working as designed).
                file.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 10000.0,
                    Channels =
                    {
                        new ChannelRequest { ChannelId = "CH_A" },
                        new ChannelRequest { ChannelId = "CH_B" }
                    }
                });
                file.Start();
                replayDone.WaitOne(5000);
                file.Stop();
                lock (replay)
                {
                    SelfTest.Check(completions == 1 && replay.Count == 4
                        && replay[0].FirstSampleIndex == 0 && replay[0].Channels.Count == 2
                        && replay[0].Channels[0].Analog.Length == 60
                        && replay[1].FirstSampleIndex == 60
                        && replay[2].FirstSampleIndex == 120
                        && replay[3].FirstSampleIndex == 180 && replay[3].Channels[0].Analog.Length == 20,
                        "file backend: the analog pair replays in 60-chunks -> 4 frames (60/60/60/20), Completed exactly once");
                    SelfTest.Check(Near(FindChannelData(replay[0], "CH_A")[5], 0.5)
                        && Near(FindChannelData(replay[0], "CH_B")[0], 0.25),
                        "file backend: frame 0 values (CH_A 0.5, CH_B 0.25 — lockstep)");
                    // frame 2 = samples 120..179 (CH_B[179] at offset 59).
                    SelfTest.Check(Near(FindChannelData(replay[2], "CH_B")[59], 0.23776412907378755),
                        "file backend: tail value CH_B[179] = 0.23776412907378755 in frame 2");
                }

                // the honest refusal itself, as a golden (what ENF's run caught)
                SelfTest.CheckThrows<ArgumentException>(delegate
                {
                    var f = new FileBackend(Path.Combine(corpus, "mixed_2ch.enfcap"));
                    f.Open();
                    f.Configure(new AcquisitionRequest
                    {
                        SampleRateHz = 10000.0,
                        Channels =
                        {
                            new ChannelRequest { ChannelId = "CH_A" },
                            new ChannelRequest { ChannelId = "SPI" }
                        }
                    });
                }, "file backend: a mixed-rate request under ONE rate is refused (SPI stores 100 kHz — replay never lies about rates)");

                // the digital group replays as its own acquisition at ITS rate
                var spiFile = new FileBackend(Path.Combine(corpus, "mixed_2ch.enfcap"));
                spiFile.Open();
                spiFile.SamplesPerFrame = 60;
                var spiFrames = new List<DeviceFrame>();
                var spiDone = new ManualResetEvent(false);
                spiFile.DataAvailable += delegate(object sender, DeviceDataEventArgs e)
                {
                    lock (spiFrames) spiFrames.Add(e.Frame);
                };
                spiFile.Completed += delegate { spiDone.Set(); };
                spiFile.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 100000.0,
                    Channels = { new ChannelRequest { ChannelId = "SPI" } }
                });
                spiFile.Start();
                spiDone.WaitOne(5000);
                spiFile.Close();
                lock (spiFrames)
                {
                    SelfTest.Check(spiFrames.Count == 4
                        && spiFrames[0].SampleRateHz == 100000.0
                        && spiFrames[0].Channels.Count == 1
                        && FindChannelDataObject(spiFrames[0], "SPI").Digital[0] == 0xA5000000u
                        && FindChannelDataObject(spiFrames[0], "SPI").LaneCount == 8
                        && FindChannelDataObject(spiFrames[3], "SPI").Digital[19] == 0xA50000C7u,
                        "file backend: the SPI group replays alone at 100 kHz — word 0 = 0xA5000000, word 199 = 0xA50000C7");
                }

                // subset replay
                var file2 = new FileBackend(Path.Combine(corpus, "mixed_2ch.enfcap"));
                file2.Open();
                file2.SamplesPerFrame = 60;
                var subset = new List<DeviceFrame>();
                var subsetDone = new ManualResetEvent(false);
                file2.DataAvailable += delegate(object sender, DeviceDataEventArgs e)
                {
                    lock (subset) subset.Add(e.Frame);
                };
                file2.Completed += delegate { subsetDone.Set(); };
                file2.Configure(new AcquisitionRequest
                {
                    SampleRateHz = 10000.0,
                    Channels = { new ChannelRequest { ChannelId = "CH_A" } }
                });
                file2.Start();
                subsetDone.WaitOne(5000);
                file2.Close();
                SelfTest.Check(subset.Count == 4 && subset[0].Channels.Count == 1
                    && subset[0].Channels[0].ChannelId == "CH_A"
                    && Near(subset[0].Channels[0].Analog[5], 0.5),
                    "file backend: a channel-subset request replays only that channel");

                // honest refusals
                SelfTest.CheckThrows<ArgumentException>(delegate
                {
                    var f = new FileBackend(Path.Combine(corpus, "mixed_2ch.enfcap"));
                    f.Open();
                    f.Configure(new AcquisitionRequest
                    {
                        SampleRateHz = 999999.0,
                        Channels = { new ChannelRequest { ChannelId = "CH_A" } }
                    });
                }, "file backend: a rate that is not the stored rate is refused (replay is never resampled)");
                SelfTest.CheckThrows<ArgumentException>(delegate
                {
                    var f = new FileBackend(Path.Combine(corpus, "mixed_2ch.enfcap"));
                    f.Open();
                    f.Configure(new AcquisitionRequest
                    {
                        SampleRateHz = 10000.0,
                        Channels = { new ChannelRequest { ChannelId = "CH_A" } },
                        Trigger = new TriggerRequest { Mode = "edge", ChannelId = "CH_A" }
                    });
                }, "file backend: trigger requests are refused (replay is not triggerable)");
                SelfTest.CheckThrows<InvalidDataException>(delegate
                {
                    string temp = Path.Combine(Path.GetTempPath(), "enfsim-corrupt-" +
                        Guid.NewGuid().ToString("N") + ".enfcap");
                    File.Copy(Path.Combine(corpus, "mixed_2ch.enfcap"), temp);
                    byte[] bytes = File.ReadAllBytes(temp);
                    bytes[bytes.Length - 1] ^= 0xFF;
                    File.WriteAllBytes(temp, bytes);
                    try
                    {
                        new FileBackend(temp).Open();
                    }
                    finally
                    {
                        try { File.Delete(temp); } catch (IOException) { }
                    }
                }, "file backend: a corrupted file refuses to open (checksum, honest InvalidDataException)");
            }
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Max(1.0, Math.Abs(expected));
        }

        /// <summary>The corpus resolver, PRIVATE PER CLASS (the standing
        /// catch-#9 rule — this exact mistake broke R112's first build:
        /// DeviceBackendTests called GoldenCorpusTests' private resolver).</summary>
        private static string ResolveCorpusDir()
        {
            var candidates = new List<string>();
            string baseDir = AppContext.BaseDirectory;
            candidates.Add(Path.Combine(baseDir, "GoldenCaptures"));
            string dir = baseDir;
            for (int i = 0; i < 6; i++)
            {
                DirectoryInfo parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
                candidates.Add(Path.Combine(dir, "GoldenCaptures"));
                candidates.Add(Path.Combine(dir, "src", "OcsFFT.Core", "SelfTest", "GoldenCaptures"));
            }
            foreach (string candidate in candidates)
            {
                if (File.Exists(Path.Combine(candidate, "corpus.txt"))) return candidate;
            }
            return null;
        }

        private static double[] FindChannelData(DeviceFrame frame, string channelId)
        {
            foreach (DeviceChannelData data in frame.Channels)
            {
                if (data.ChannelId == channelId) return data.Analog;
            }
            return null;
        }

        private static DeviceChannelData FindChannelDataObject(DeviceFrame frame, string channelId)
        {
            foreach (DeviceChannelData data in frame.Channels)
            {
                if (data.ChannelId == channelId) return data;
            }
            return null;
        }

        /// <summary>The 2-channel mirror device: a raw sine volt channel and
        /// the SAME sine behind a 10 A/V shunt profile (1 kHz, 0.7 V, 100 kS/s).</summary>
        private static SimulationBackend BuildSimDevice()
        {
            var caps = new DeviceCapabilities { DeviceId = "sim:mirror", Model = "test sim", MaxSampleRateHz = 100000 };
            caps.Channels.Add(new DeviceChannel
            {
                Id = "CH_VOLT", Name = "CH_VOLT", MinRateHz = 1000, MaxRateHz = 100000,
                Profile = SensorProfile.Volts()
            });
            caps.Channels.Add(new DeviceChannel
            {
                Id = "CH_AMP", Name = "CH_AMP", MinRateHz = 1000, MaxRateHz = 100000,
                Profile = SensorProfile.CurrentShunt(10.0, 0.0)
            });
            var sources = new Dictionary<string, ISampleSource>();
            sources["CH_VOLT"] = new SignalGenerator(100000.0, new[] { new Tone(1000.0, 0.7, 0.0) }, 0.0, 0.0, 1);
            sources["CH_AMP"] = new SignalGenerator(100000.0, new[] { new Tone(1000.0, 0.7, 0.0) }, 0.0, 0.0, 1);
            return new SimulationBackend(caps, sources, 250, 0);
        }

        private static DeviceCapabilities BuildFaultCaps()
        {
            var caps = new DeviceCapabilities { DeviceId = "sim:fault", Model = "fault test" };
            caps.Channels.Add(new DeviceChannel { Id = "CH1", Name = "CH1", MinRateHz = 1, MaxRateHz = 100000 });
            return caps;
        }

        /// <summary>A source that explodes on Generate — exercises the fault path.</summary>
        private sealed class ThrowingSource : ISampleSource
        {
            public double SampleRateHz { get { return 1000.0; } }
            public long SamplesEmitted { get { return 0; } }
            public double[] Generate(int count)
            {
                throw new InvalidOperationException("source exploded");
            }
            public void Reset() { }
        }
    }

    // ====================================================================
    // DeviceBridgeTests — R115 (App adoption): DeviceStreamSource, the
    // push->pull bridge every instrument lives on. Goldens derive from the
    // stream semantics documented in the class header (mirror-first).
    // ====================================================================

    internal static class DeviceBridgeTests
    {
        public static void Run()
        {
            SelfTest.Section("Devices/stream bridge (R115)");

            // ---- honest refusals ------------------------------------------
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { new DeviceStreamSource(null, "CH1", 1000, 8); },
                "null device refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new DeviceStreamSource(new FakeDevice(), "", 1000, 8); },
                "empty channel id refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new DeviceStreamSource(new FakeDevice(), "CH1", 0, 8); },
                "non-positive sample-rate hint refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { new DeviceStreamSource(new FakeDevice(), "CH1", 1000, 0); },
                "zero capacity refused");

            // ---- partial drains: what arrived, in order, nothing invented --
            FakeDevice device = new FakeDevice();
            DeviceStreamSource tap = new DeviceStreamSource(device, "CH1", 1000, DeviceStreamSource.DefaultCapacity);
            device.Push(Frame(0, 0.5, 1.5, 2.5, 3.5, 4.5, 5.5, 6.5, 7.5, 8.5, 9.5));
            double[] a = tap.Generate(4);
            double[] b = tap.Generate(4);
            double[] c = tap.Generate(4);
            SelfTest.CheckEqual(4, a.Length, "partial drain: first quarter");
            SelfTest.CheckEqual(4, b.Length, "partial drain: second quarter");
            SelfTest.CheckEqual(2, c.Length, "underrun returns only what arrived (2 of the remaining 2)");
            SelfTest.Check(Near(a[0], 0.5) && Near(a[3], 3.5) && Near(b[0], 4.5) && Near(c[0], 8.5) && Near(c[1], 9.5),
                "values drain strictly in arrival order",
                "a[0]=" + a[0].ToString(CultureInfo.InvariantCulture) + " c[1]=" + c[1].ToString(CultureInfo.InvariantCulture));
            SelfTest.CheckEqual(0, tap.Generate(5).Length, "nothing new -> empty chunk (live-stream contract)");

            // ---- only OUR channel: foreign data and channel-less frames ----
            device.Push(Frame(30, "CH2", -1, -2));
            device.Push(Frame(30, new DeviceChannelData[0]));
            SelfTest.Check(tap.BufferedCount == 0 && tap.FramesReceived == 1,
                "frames for other channels / without our channel change nothing",
                "buffered " + tap.BufferedCount + " frames " + tap.FramesReceived);
            tap.Dispose();

            // ---- overflow: the ring drops the OLDEST and counts it --------
            FakeDevice overflowDevice = new FakeDevice();
            DeviceStreamSource small = new DeviceStreamSource(overflowDevice, "CH1", 1000, 8);
            overflowDevice.Push(Frame(0, 0, 1, 2, 3, 4));
            overflowDevice.Push(Frame(5, 5, 6, 7, 8, 9));
            double[] kept = small.Generate(100);
            bool keptOk = kept.Length == 8;
            for (int i = 0; keptOk && i < 8; i++) keptOk = Near(kept[i], 2 + i);
            SelfTest.Check(keptOk && small.OverflowDroppedSamples == 2,
                "ring overflow drops the OLDEST 2 samples, counted — the tail continues 2..9",
                "dropped " + small.OverflowDroppedSamples + " first " + (kept.Length > 0 ? kept[0].ToString(CultureInfo.InvariantCulture) : "-"));
            small.Dispose();

            // ---- gaps: the jump is counted AND visible in the data --------
            FakeDevice gapDevice = new FakeDevice();
            DeviceStreamSource gapTap = new DeviceStreamSource(gapDevice, "CH1", 1000, 64);
            gapDevice.Push(Frame(0, 1, 2, 3, 4));
            gapDevice.Push(Frame(10, 11, 12, 13, 14));
            double[] jumped = gapTap.Generate(100);
            SelfTest.Check(jumped.Length == 8 && gapTap.GapCount == 1 && gapTap.GapSamples == 6
                && Near(jumped[3], 4) && Near(jumped[4], 11),
                "a first-index jump counts 1 gap / 6 samples and the data itself shows the jump (4 -> 11)",
                "gaps " + gapTap.GapCount + "/" + gapTap.GapSamples);
            gapTap.Dispose();

            // ---- duplicates: overlapping frames skipped whole, counted ----
            FakeDevice dupDevice = new FakeDevice();
            DeviceStreamSource dupTap = new DeviceStreamSource(dupDevice, "CH1", 1000, 64);
            dupDevice.Push(Frame(0, 1, 2, 3, 4));
            dupDevice.Push(Frame(0, 99, 99, 99, 99));
            double[] original = dupTap.Generate(100);
            bool origOk = original.Length == 4;
            for (int i = 0; origOk && i < 4; i++) origOk = Near(original[i], 1 + i);
            SelfTest.Check(origOk && dupTap.DuplicatesSkipped == 1,
                "a frame starting below the expected index is skipped whole and counted — the original data stands",
                "dups " + dupTap.DuplicatesSkipped);
            dupTap.Dispose();

            // ---- the rate hint holds until a real frame replaces it -------
            FakeDevice rateDevice = new FakeDevice();
            DeviceStreamSource rateTap = new DeviceStreamSource(rateDevice, "CH1", 1000, 8);
            bool hintOk = Near(rateTap.SampleRateHz, 1000);
            rateDevice.Push(Frame(0, 1));
            SelfTest.Check(hintOk && Near(rateTap.SampleRateHz, 48000),
                "SampleRateHz passes the hint through, then tracks the live frames",
                rateTap.SampleRateHz.ToString(CultureInfo.InvariantCulture));
            rateTap.Dispose();

            // ---- Reset discards pending, never launders the accounting ----
            FakeDevice resetDevice = new FakeDevice();
            DeviceStreamSource resetTap = new DeviceStreamSource(resetDevice, "CH1", 1000, 8);
            resetDevice.Push(Frame(0, 1, 2, 3, 4));
            resetTap.Generate(2);
            resetTap.Reset();
            SelfTest.Check(resetTap.BufferedCount == 0 && resetTap.SamplesEmitted == 0
                && resetTap.FramesReceived == 1,
                "Reset drops pending samples and the emission counter, keeps the honesty counters",
                "frames " + resetTap.FramesReceived);
            resetTap.Dispose();

            // ---- Dispose unsubscribes: late frames change nothing ---------
            FakeDevice lateDevice = new FakeDevice();
            DeviceStreamSource lateTap = new DeviceStreamSource(lateDevice, "CH1", 1000, 8);
            lateDevice.Push(Frame(0, 7, 8));
            lateTap.Dispose();
            lateDevice.Push(Frame(2, 9, 10));
            double[] leftover = lateTap.Generate(100);
            SelfTest.Check(lateTap.FramesReceived == 1 && leftover.Length == 2 && Near(leftover[0], 7),
                "after Dispose late frames change nothing (already-buffered data may still drain)",
                "frames " + lateTap.FramesReceived + " leftover " + leftover.Length);
            lateTap.Dispose();

            // ---- push/pull race: the conservation invariant holds ---------
            FakeDevice raceDevice = new FakeDevice();
            DeviceStreamSource raceTap = new DeviceStreamSource(raceDevice, "CH1", 1000, 4096);
            const int RaceFrames = 200, RaceLen = 100;   // 20000 samples total
            DeviceStreamSource raceTapRef = raceTap;
            Thread pusher = new Thread(delegate()
            {
                for (int i = 0; i < RaceFrames; i++)
                {
                    double[] values = new double[RaceLen];
                    for (int k = 0; k < RaceLen; k++) values[k] = (i * RaceLen + k) % 97;
                    raceDevice.Push(Frame(i * RaceLen, values));
                }
            });
            long emittedTotal = 0;
            int idleSpins = 0;
            pusher.Start();
            while (raceTapRef.FramesReceived < RaceFrames || raceTapRef.BufferedCount > 0)
            {
                double[] chunk = raceTapRef.Generate(64);
                emittedTotal += chunk.Length;
                if (chunk.Length == 0 && ++idleSpins < 5000) Thread.Sleep(1);
                if (idleSpins >= 5000) break;   // never hang a self-test
            }
            pusher.Join(5000);
            long conserved = emittedTotal + raceTapRef.BufferedCount + raceTapRef.OverflowDroppedSamples;
            SelfTest.Check(conserved == (long)RaceFrames * RaceLen && emittedTotal > 0,
                "concurrent push/pull conserves every sample: emitted + buffered + overflow-dropped == pushed",
                "conserved " + conserved + " of " + ((long)RaceFrames * RaceLen)
                    + " (dropped " + raceTapRef.OverflowDroppedSamples + ")");
            raceTapRef.Dispose();
        }

        private static bool Near(double a, double b)
        {
            return Math.Abs(a - b) < 1e-9;
        }

        private static DeviceFrame Frame(long firstIndex, params double[] analog)
        {
            DeviceFrame frame = new DeviceFrame { FirstSampleIndex = firstIndex, SampleRateHz = 48000 };
            frame.Channels.Add(new DeviceChannelData { ChannelId = "CH1", Unit = "V", Analog = analog });
            return frame;
        }

        private static DeviceFrame Frame(long firstIndex, string otherChannel, params double[] analog)
        {
            DeviceFrame frame = new DeviceFrame { FirstSampleIndex = firstIndex, SampleRateHz = 48000 };
            frame.Channels.Add(new DeviceChannelData { ChannelId = otherChannel, Unit = "V", Analog = analog });
            return frame;
        }

        private static DeviceFrame Frame(long firstIndex, DeviceChannelData[] channels)
        {
            DeviceFrame frame = new DeviceFrame { FirstSampleIndex = firstIndex, SampleRateHz = 48000 };
            foreach (DeviceChannelData channel in channels) frame.Channels.Add(channel);
            return frame;
        }

        /// <summary>The minimal contract holder: pushes frames synchronously
        /// so every bridge check is deterministic.</summary>
        private sealed class FakeDevice : IAcquisitionDevice
        {
            public DeviceCapabilities Capabilities
            {
                get { throw new NotSupportedException("not used by the bridge"); }
            }

            public DeviceState State { get { return DeviceState.Streaming; } }

            public event EventHandler<DeviceDataEventArgs> DataAvailable;
            public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }
            public event EventHandler Completed { add { } remove { } }

            public void Open() { }
            public void Close() { }
            public void Configure(AcquisitionRequest request) { }
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }

            public void Push(DeviceFrame frame)
            {
                EventHandler<DeviceDataEventArgs> handler = DataAvailable;
                if (handler != null) handler(this, new DeviceDataEventArgs(frame));
            }
        }
    }


    // ====================================================================
    // ScpiTests — R116 (E2.4): the SCPI engine. Goldens derive from the
    // IEEE 488.2 / SCPI-1999 rules documented in ScpiEngine.cs (the short
    // forms, the error codes, the FIFO queue, the 9.91E+307 NaN encoding).
    // ====================================================================

    internal static class ScpiTests
    {
        public static void Run()
        {
            SelfTest.Section("Automation/SCPI engine (E2.4)");

            // ---- the short-form rule, directly --------------------------
            SelfTest.Check(
                ScpiEngine.ShortForm("ERROR") == "ERR" && ScpiEngine.ShortForm("MAXIMUM") == "MAX"
                && ScpiEngine.ShortForm("MINIMUM") == "MIN" && ScpiEngine.ShortForm("PTPEAK") == "PTP"
                && ScpiEngine.ShortForm("SRATE") == "SRAT" && ScpiEngine.ShortForm("CHANNEL") == "CHAN"
                && ScpiEngine.ShortForm("MEASURE") == "MEAS" && ScpiEngine.ShortForm("VERSION") == "VERS"
                && ScpiEngine.ShortForm("DC") == "DC" && ScpiEngine.ShortForm("STOP") == "STOP",
                "SCPI short forms: 4 letters, or 3 when the 4th is a vowel (ERRor->ERR, MAXimum->MAX, PTPeak->PTP)",
                "ERR=" + ScpiEngine.ShortForm("ERROR") + " PTP=" + ScpiEngine.ShortForm("PTPEAK"));

            FakeInstrument fake = new FakeInstrument();
            ScpiEngine scpi = new ScpiEngine(fake);

            // ---- IEEE 488.2 common commands ------------------------------
            SelfTest.CheckEqual("ENF,OcsFFT,Fake-01,UT-R116", scpi.Execute("*IDN?"), "*IDN? identity");
            SelfTest.CheckEqual("1", scpi.Execute("*opc?"), "*OPC? answers 1 (case-insensitive common command)");
            SelfTest.CheckEqual("1999.0", scpi.Execute("SYSTem:VERSion?"), "SYSTem:VERSion? answers the SCPI version");
            SelfTest.Check(scpi.Execute("") == null && scpi.PendingErrorCount == 0,
                "a blank line is a documented no-op (no response, no error)");

            // ---- long/short/case equivalence ------------------------------
            string longForm = scpi.Execute("ACQuire:SRATe?");
            string shortForm = scpi.Execute("acq:srat?");
            string mixedForm = scpi.Execute("ACQUIRE:SRATE?");
            SelfTest.Check(longForm == "1000000" && longForm == shortForm && longForm == mixedForm,
                "ACQuire:SRATe? == acq:srat? == ACQUIRE:SRATE? (mnemonics case-insensitive, long/short equal)",
                longForm + " / " + shortForm + " / " + mixedForm);

            // ---- set/get round-trip + parameter errors --------------------
            SelfTest.Check(scpi.Execute("ACQuire:SRATe 2.5E6") == null
                && fake.LogContains("rate(2500000)")
                && scpi.Execute("ACQuire:SRATe?") == "2500000",
                "SRATe set/get round-trips (invariant number format, no unit suffixes in v1)");
            SelfTest.Check(scpi.Execute("ACQuire:SRATe abc") == null
                && Drains(scpi, "-121,"),
                "an unparseable number queues -121 (invalid character in number)");
            SelfTest.Check(scpi.Execute("ACQuire:SRATe") == null && Drains(scpi, "-109,"),
                "a missing parameter queues -109");
            SelfTest.Check(scpi.Execute("ACQuire:SRATe 5,6") == null && Drains(scpi, "-108,"),
                "too many parameters queue -108");
            SelfTest.Check(scpi.Execute("ACQuire:SRATe 0") == null && Drains(scpi, "-222,"),
                "a non-positive sample rate queues -222 (out of range)");
            SelfTest.Check(scpi.Execute("ACQuire:SRATe? 5") == null && Drains(scpi, "-108,"),
                "a query with a parameter queues -108");

            // ---- undefined headers and query-form mismatches --------------
            SelfTest.Check(scpi.Execute("FOO:BAR?") == null
                && DrainsStartsWith(scpi, "-113,\"Undefined header"),
                "an unknown header queues -113 with the header echoed");
            SelfTest.Check(scpi.Execute("MEASure:VOLTage:DC CH1") == null
                && Drains(scpi, "-113,"),
                "a query-only header without '?' is a DIFFERENT (undefined) header: -113");
            SelfTest.Check(scpi.Execute(":::") == null && Drains(scpi, "-102,"),
                "garbage syntax queues -102");
            SelfTest.Check(scpi.Execute("*") == null && Drains(scpi, "-102,"),
                "a bare '*' queues -102");

            // ---- run/stop/state -------------------------------------------
            SelfTest.Check(scpi.Execute("ACQuire:RUN") == null && scpi.Execute("ACQuire:STATe?") == "RUN"
                && fake.LogContains("run()"),
                "ACQuire:RUN starts the acquisition, STATe? answers RUN");
            SelfTest.Check(scpi.Execute("ACQuire:STOP") == null && scpi.Execute("ACQuire:STATe?") == "STOP"
                && fake.LogContains("stop()"),
                "ACQuire:STOP stops it, STATe? answers STOP");

            // ---- channel suffix + enable ----------------------------------
            SelfTest.Check(scpi.Execute("ACQuire:CHANnel3:ENABle ON") == null
                && fake.LogContains("enable(3,True)")
                && scpi.Execute("ACQuire:CHAN3:ENAB?") == "1",
                "the mnemonic suffix selects the channel (CHANnel3 == CHAN3); booleans answer 1/0");
            SelfTest.Check(scpi.Execute("acq:chan4:enab off") == null
                && fake.LogContains("enable(4,False)")
                && scpi.Execute("ACQuire:CHAN4:ENABle?") == "0",
                "short+casing+ON/OFF all accepted together");
            SelfTest.Check(scpi.Execute("ACQuire:CHANnel5:ENABle ON") == null && Drains(scpi, "-222,"),
                "a suffix outside 1..4 queues -222");
            SelfTest.Check(scpi.Execute("ACQuire:CHAN3:ENAB maybe") == null && Drains(scpi, "-108,"),
                "a bad boolean queues -108");

            // ---- measurements ---------------------------------------------
            SelfTest.Check(scpi.Execute("MEASure:VOLTage:DC? CH1") == "0.25"
                && scpi.Execute("MEAS:VOLT:DC? ch1") == "0.25"
                && scpi.Execute("MEAS:VOLT:DC? 1") == "0.25",
                "MEASure:VOLTage:DC? answers the mean (CH1/ch1/1 all accepted)");
            SelfTest.Check(scpi.Execute("MEAS:VOLT:PTP? CH1") == "2.5"
                && scpi.Execute("MEAS:VOLT:MIN? CH1") == "-1"
                && scpi.Execute("MEAS:VOLT:MAX? CH1") == "1.5",
                "PTPeak/MINimum/MAXimum answer their snapshot values");
            double acRms;
            bool acParsed = double.TryParse(scpi.Execute("MEAS:VOLTage:AC? CH1"),
                NumberStyles.Float, CultureInfo.InvariantCulture, out acRms);
            SelfTest.Check(acParsed && Near(acRms, Math.Sqrt(0.3 * 0.3 - 0.25 * 0.25)),
                "MEASure:VOLTage:AC? answers sqrt(rms^2 - mean^2)",
                acRms.ToString("R", CultureInfo.InvariantCulture));
            SelfTest.Check(scpi.Execute("MEASure:FREQuency? CH1") == "1000",
                "MEASure:FREQuency? answers the frequency");
            SelfTest.Check(scpi.Execute("MEAS:VOLT:DC? CH2") == "9.91E+307",
                "a channel without data answers 9.91E+307 (the SCPI NaN encoding)");
            SelfTest.Check(scpi.Execute("MEAS:VOLT:DC? CH9") == null && Drains(scpi, "-222,")
                && scpi.Execute("MEAS:VOLT:DC? banana") == null && Drains(scpi, "-222,"),
                "unknown channels queue -222 (CH9, banana)");

            // ---- the error queue: FIFO, drain, *CLS, overflow -------------
            bool fifoQueued = scpi.Execute("FOO1?") == null && scpi.Execute("ACQuire:SRATe 0") == null;
            string fifoFirst = scpi.Execute("SYSTem:ERRor?");   // null-guarded (catch #20): a regression FAILS, never crashes
            string fifoSecond = scpi.Execute("SYSTem:ERRor?");
            string fifoThird = scpi.Execute("SYSTem:ERRor?");
            SelfTest.Check(fifoQueued
                && fifoFirst != null && fifoFirst.StartsWith("-113,", StringComparison.Ordinal)
                && fifoSecond != null && fifoSecond.StartsWith("-222,", StringComparison.Ordinal)
                && fifoThird == "0,\"No error\"",
                "SYSTem:ERRor? drains FIFO and ends at 0,No error",
                fifoFirst + " | " + fifoSecond + " | " + fifoThird);
            SelfTest.Check(scpi.Execute("FOO?") == null && scpi.Execute("ACQuire:SRATe -1") == null
                && scpi.Execute("*CLS") == null && fake.LogContains("cls()")
                && scpi.Execute("SYSTem:ERRor?") == "0,\"No error\"",
                "*CLS clears the queue and reaches the instrument");
            for (int i = 0; i < 300; i++) scpi.Execute("FOO" + i.ToString(CultureInfo.InvariantCulture) + "?");
            bool overflowOk = scpi.PendingErrorCount == 256;
            string firstOut = scpi.Execute("SYSTem:ERRor?");   // null-guarded (catch #20)
            overflowOk = overflowOk && firstOut != null
                && firstOut.StartsWith("-113,\"Undefined header: FOO0?", StringComparison.Ordinal);
            string lastOut = "";
            for (int i = 1; i < 256; i++)
            {
                string drained = scpi.Execute("SYSTem:ERRor?");
                if (drained != null) lastOut = drained;
            }
            overflowOk = overflowOk && lastOut == "-350,\"Queue overflow\""
                && scpi.Execute("SYSTem:ERRor?") == "0,\"No error\"";
            SelfTest.Check(overflowOk,
                "a full queue keeps 256 entries, loses the NEWEST (-350 Queue overflow), the oldest survives in FIFO order",
                "pending " + scpi.PendingErrorCount + " first " + firstOut + " last " + lastOut);
        }

        /// <summary>Dequeue one error; true when it starts with the expected code.</summary>
        private static bool Drains(ScpiEngine scpi, string prefix)
        {
            string error = scpi.Execute("SYSTem:ERRor?");
            return error != null && error.StartsWith(prefix, StringComparison.Ordinal);
        }

        private static bool DrainsStartsWith(ScpiEngine scpi, string prefix)
        {
            return Drains(scpi, prefix);
        }

        private static bool Near(double a, double b)
        {
            return Math.Abs(a - b) < 1e-12;
        }

        /// <summary>A deterministic instrument: records every call, answers
        /// fixed measurement values (CH1 populated, CH2 empty).</summary>
        private sealed class FakeInstrument : IScpiInstrument
        {
            private readonly List<string> _log = new List<string>();
            private readonly bool[] _enabled = { true, true, false, false };
            private double _rate = 1e6;
            private bool _running;

            public string Identity()
            {
                return "ENF,OcsFFT,Fake-01,UT-R116";
            }

            public void Clear()
            {
                _log.Add("cls()");
            }

            public int ChannelCount
            {
                get { return 4; }
            }

            public double GetSampleRate()
            {
                return _rate;
            }

            public void SetSampleRate(double hz)
            {
                _rate = hz;
                _log.Add("rate(" + hz.ToString("0.#", CultureInfo.InvariantCulture) + ")");
            }

            public void Run()
            {
                _running = true;
                _log.Add("run()");
            }

            public void Stop()
            {
                _running = false;
                _log.Add("stop()");
            }

            public bool IsRunning()
            {
                return _running;
            }

            public bool IsChannelEnabled(int channel)
            {
                return _enabled[channel - 1];
            }

            public void SetChannelEnabled(int channel, bool enabled)
            {
                _enabled[channel - 1] = enabled;
                _log.Add("enable(" + channel.ToString(CultureInfo.InvariantCulture)
                    + "," + enabled + ")");
            }

            public ScpiMeasurement Measure(int channel)
            {
                if (channel == 1)
                {
                    return new ScpiMeasurement
                    {
                        Count = 1000, Mean = 0.25, Min = -1, Max = 1.5,
                        Vpp = 2.5, Rms = 0.3, FrequencyHz = 1000
                    };
                }
                return new ScpiMeasurement
                {
                    Count = 0, Mean = double.NaN, Min = double.NaN, Max = double.NaN,
                    Vpp = double.NaN, Rms = double.NaN, FrequencyHz = double.NaN
                };
            }

            public bool LogContains(string entry)
            {
                return _log.Contains(entry);
            }
        }
    }

    // ====================================================================
    // ProtocolTests — R117 (E2.5): protocol search + trigger over the
    // Event DB, and smart recognition (A6). Goldens derive from the
    // documented matching/detection contracts (mirror-first).
    // ====================================================================

    internal static class ProtocolTests
    {
        public static void Run()
        {
            SelfTest.Section("Protocols/search + trigger (E2.5)");

            // ---- pattern parsing ------------------------------------------
            ProtocolPattern hi = ProtocolPattern.Parse("48 69");
            SelfTest.Check(hi.Bytes.Length == 2 && hi.Bytes[0] == 0x48 && hi.Bytes[1] == 0x69,
                "pattern: Parse('48 69') -> two bytes");
            ProtocolPattern pair = ProtocolPattern.Parse("0x2A");
            ProtocolPattern tight = ProtocolPattern.Parse("4869");
            SelfTest.Check(pair.Bytes.Length == 1 && pair.Bytes[0] == 0x2A
                && tight.Bytes.Length == 2 && tight.Bytes[0] == 0x48 && tight.Bytes[1] == 0x69,
                "pattern: Parse('0x2A') one byte; '4869' reads as byte pairs");
            SelfTest.Check(ProtocolPattern.Text("Hi").Bytes.Length == 2
                && ProtocolPattern.Text("Hi").Bytes[0] == 0x48,
                "pattern: Text('Hi') == 48 69");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { ProtocolPattern.Parse("GG"); },
                "pattern: a non-hex digit is rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { ProtocolPattern.Parse(""); },
                "pattern: an empty sequence is rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { ProtocolPattern.Text("\u20AC"); },
                "pattern: a character above byte range is rejected");

            // ---- label bytes ----------------------------------------------
            SelfTest.Check(ProtocolMatcher.ParseLabelByte("0x48 'H'") == 0x48
                && ProtocolMatcher.ParseLabelByte("ACK 0x2A") == 0x2A
                && ProtocolMatcher.ParseLabelByte("0x1F done") == 0x1F
                && !ProtocolMatcher.ParseLabelByte("no hex").HasValue
                && !ProtocolMatcher.ParseLabelByte("0x").HasValue
                && !ProtocolMatcher.ParseLabelByte("0x123").HasValue,
                "label bytes: the first 0xNN token; no token / bare 0x / 3+ digits -> null");

            // ---- the decoded fixture: 'Hi ENF' @ 100 kbaud on lane 0 ------
            byte[] message = { 0x48, 0x69, 0x20, 0x45, 0x4E, 0x46 };
            LogicCapture logic = new LogicCapture(BuildUartWords(message, 10, 0), 1000000.0, 4);
            var uart = new Enf.OcsFFT.Core.Signals.Decoders.UartDecoder();
            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            config.MapPin("rx", 0);
            config.SetOption("baud", "100000");
            Enf.OcsFFT.Core.Signals.Decoders.DecoderResult decoded = uart.Decode(logic, config);
            SelfTest.Check(decoded.Error == null && decoded.Rows.Count == 6,
                "fixture: 'Hi ENF' decodes to 6 rows",
                decoded.Error ?? ("rows " + decoded.Rows.Count));
            UnifiedCapture capture = UnifiedCapture.FromLogic(logic, "LA");
            DecodeEvents.AddTo(capture, "uart", decoded);
            var database = new EventDatabase(capture);

            List<ProtocolMatch> found = ProtocolMatcher.Find(database, ProtocolPattern.Text("Hi"));
            SelfTest.Check(found.Count == 1 && found[0].StartSeconds == 20e-6
                && Near(found[0].EndSeconds, 230e-6) && found[0].Source == "uart-rx"
                && found[0].Lane == 0 && found[0].ByteCount == 2,
                "search: 'Hi' spans rows 0..1 (20 .. 230 us, uart-rx, lane 0)",
                found.Count == 1
                    ? "end " + found[0].EndSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "matches " + found.Count);
            List<ProtocolMatch> enf = ProtocolMatcher.Find(database, ProtocolPattern.Parse("45 4E 46"));
            SelfTest.Check(enf.Count == 1 && Near(enf[0].StartSeconds, 350e-6)
                && Near(enf[0].EndSeconds, 670e-6),
                "search: 'ENF' spans rows 3..5 (350 .. 670 us)",
                enf.Count == 1
                    ? "start " + enf[0].StartSeconds.ToString("F6", CultureInfo.InvariantCulture)
                    : "matches " + enf.Count);
            SelfTest.Check(ProtocolMatcher.Find(database, ProtocolPattern.Parse("48 48")).Count == 0,
                "search: a non-occurring sequence finds nothing");
            var scoped = ProtocolPattern.Text("Hi");
            scoped.Source = "uart-rx";
            var wrongScope = ProtocolPattern.Text("Hi");
            wrongScope.Source = "banana";
            SelfTest.Check(ProtocolMatcher.Find(database, scoped).Count == 1
                && ProtocolMatcher.Find(database, wrongScope).Count == 0,
                "search: the source scope filters streams (uart-rx vs banana)");
            SelfTest.Check(ProtocolMatcher.FindNext(database, ProtocolPattern.Text("Hi"), 100e-6) == null
                && ProtocolMatcher.FindNext(database, ProtocolPattern.Text("Hi"), 0.0) != null,
                "trigger: FindNext arms after a time — 'Hi' only exists at t=0");
            ProtocolMatch next = ProtocolMatcher.FindNext(database, ProtocolPattern.Parse("45 4E 46"), 300e-6);
            SelfTest.Check(next != null && Near(next.StartSeconds, 350e-6),
                "trigger: FindNext finds 'ENF' at 350 us when armed at 300 us",
                next == null ? "no match" : "start " + next.StartSeconds.ToString("F6", CultureInfo.InvariantCulture));
            SelfTest.Check(ProtocolMatcher.Find(database, ProtocolPattern.Text("Hi"), 200e-6, null).Count == 0,
                "search: the time window filters by event start ('Hi' starts at 0)");

            // ---- synthetic streams: breaks and interleaving ----------------
            UnifiedCapture synthetic = new UnifiedCapture();
            synthetic.AddEvent(0.0, "decode", "synth", "0x01").Lane = 0;
            synthetic.AddEvent(1.0, "decode", "synth", "no byte here").Lane = 0;
            synthetic.AddEvent(2.0, "decode", "synth", "0x03").Lane = 0;
            var synthDb = new EventDatabase(synthetic);
            SelfTest.Check(ProtocolMatcher.Find(synthDb, ProtocolPattern.Parse("01 03")).Count == 0
                && ProtocolMatcher.Find(synthDb, ProtocolPattern.Parse("01")).Count == 1
                && ProtocolMatcher.Find(synthDb, ProtocolPattern.Parse("03")).Count == 1,
                "search: an event without a byte BREAKS the sequence (01 zz 03 never spans)");
            UnifiedCapture interleaved = new UnifiedCapture();
            interleaved.AddEvent(0.0, "decode", "synth", "0x0A").Lane = 0;
            interleaved.AddEvent(1.0, "decode", "synth", "0x0B").Lane = 1;
            interleaved.AddEvent(2.0, "decode", "synth", "0x0C").Lane = 0;
            var interDb = new EventDatabase(interleaved);
            SelfTest.Check(ProtocolMatcher.Find(interDb, ProtocolPattern.Parse("0A 0C")).Count == 0
                && ProtocolMatcher.Find(interDb, ProtocolPattern.Parse("0B")).Count == 1,
                "search: a stream is CONSECUTIVE events of one (source, lane) — interleaving breaks it");

            // ==================================================================
            SelfTest.Section("Protocols/auto-detect (A6)");

            List<ProtocolGuess> uartGuesses = ProtocolAutoDetect.Detect(logic);
            ProtocolGuess uartGuess = uartGuesses.Count > 0 ? uartGuesses[0] : null;
            SelfTest.Check(uartGuess != null && uartGuess.Protocol == "UART"
                && (int)uartGuess.Suggested["lane"] == 0
                && Near((double)uartGuess.Suggested["baud"], 100000.0)
                && (long)uartGuess.Suggested["standard-baud"] == 100000
                && uartGuess.Confidence >= 0.9,
                "auto-detect: the UART lane is recognised (baud 100000 exact, standard 100000)",
                uartGuess == null ? "no guesses" : uartGuess.Summary);

            LogicCapture pwmLogic = new LogicCapture(BuildPwmWords(100, 25, 10, 1), 1000000.0, 4);
            ProtocolGuess pwmGuess = null;
            bool pwmUartLeak = false;
            foreach (ProtocolGuess guess in ProtocolAutoDetect.Detect(pwmLogic))
            {
                if (guess.Protocol == "PWM" && (int)guess.Suggested["lane"] == 1) pwmGuess = guess;
                if (guess.Protocol == "UART" && (int)guess.Suggested["lane"] == 1) pwmUartLeak = true;
            }
            SelfTest.Check(pwmGuess != null && Near((double)pwmGuess.Suggested["frequency-hz"], 10000.0)
                && Math.Abs((double)pwmGuess.Suggested["duty"] - 0.25) < 0.01 && !pwmUartLeak,
                "auto-detect: PWM recognised (10 kHz, duty 0.25) and the periodic lane is NOT also UART",
                pwmGuess == null ? "no PWM guess" : pwmGuess.Summary);

            LogicCapture mixedLogic = new LogicCapture(
                CombineWords(BuildUartWords(message, 10, 0), BuildPwmWords(100, 25, 10, 5)),
                1000000.0, 8);
            bool mixedUart = false, mixedPwm = false;
            foreach (ProtocolGuess guess in ProtocolAutoDetect.Detect(mixedLogic))
            {
                if (guess.Protocol == "UART" && (int)guess.Suggested["lane"] == 0) mixedUart = true;
                if (guess.Protocol == "PWM" && (int)guess.Suggested["lane"] == 5) mixedPwm = true;
            }
            SelfTest.Check(mixedUart && mixedPwm,
                "auto-detect: a mixed capture reports BOTH (UART on D0, PWM on D5)");

            LogicCapture i2cLogic = new LogicCapture(BuildI2cWords(2, 3), 1000000.0, 4);
            ProtocolGuess i2cGuess = null;
            foreach (ProtocolGuess guess in ProtocolAutoDetect.Detect(i2cLogic))
            {
                if (guess.Protocol == "I2C" && (int)guess.Suggested["scl-lane"] == 2
                    && (int)guess.Suggested["sda-lane"] == 3) i2cGuess = guess;
            }
            SelfTest.Check(i2cGuess != null && i2cGuess.Confidence >= 0.9,
                "auto-detect: I2C recognised (SCL=D2, SDA=D3)",
                i2cGuess == null ? "no I2C guess" : i2cGuess.Summary);

            LogicCapture spiLogic = new LogicCapture(BuildSpiWords(0, 1, 2), 1000000.0, 4);
            ProtocolGuess spiGuess = null;
            bool spiUartLeak = false;
            foreach (ProtocolGuess guess in ProtocolAutoDetect.Detect(spiLogic))
            {
                if (guess.Protocol == "SPI" && (int)guess.Suggested["clk-lane"] == 0
                    && (int)guess.Suggested["cs-lane"] == 1) spiGuess = guess;
                if (guess.Protocol == "UART") spiUartLeak = true;
            }
            List<int> spiData = spiGuess != null && spiGuess.Suggested.ContainsKey("data-lanes")
                ? (List<int>)spiGuess.Suggested["data-lanes"] : null;
            SelfTest.Check(spiGuess != null && spiData != null && spiData.Contains(2)
                && spiGuess.Confidence >= 0.95 && !spiUartLeak,
                "auto-detect: SPI recognised (CLK=D0, CS=D1, data on D2) and no lane masquerades as UART",
                spiGuess == null ? "no SPI guess" : spiGuess.Summary);

            SelfTest.Check(ProtocolAutoDetect.Detect(
                new LogicCapture(new uint[500], 1000000.0, 4)).Count == 0,
                "auto-detect: an unrecognised (quiet) capture returns an EMPTY list — never a fabricated guess");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { ProtocolAutoDetect.Detect(null); },
                "auto-detect: a null capture is refused");
        }

        private static bool Near(double a, double b)
        {
            return Math.Abs(a - b) <= 1e-9 * Math.Max(1.0, Math.Abs(b));
        }

        /// <summary>'Hi ENF' style bytes -> lane levels: two leading IDLE
        /// bits (the decoder needs the high->low start EDGE — catch #22),
        /// then per byte: start, 8 LSB-first data bits, stop, one idle bit
        /// — EVERY slot expanded to spb samples (the original builder
        /// ignored spb and emitted one sample per slot: 1 sample/bit, which
        /// the decoder and the auto-detector both honestly refused).</summary>
        private static uint[] BuildUartWords(byte[] bytes, int spb, int lane)
        {
            var levels = new List<bool>();
            Action<bool> add = delegate(bool level)
            {
                for (int s = 0; s < spb; s++) levels.Add(level);
            };
            add(true);
            add(true);
            foreach (byte value in bytes)
            {
                add(false);
                for (int bit = 0; bit < 8; bit++) add((value >> bit & 1) != 0);
                add(true);
                add(true);
            }
            uint[] words = new uint[levels.Count];
            for (int i = 0; i < words.Length; i++)
            {
                if (levels[i]) words[i] |= (uint)(1 << lane);
            }
            return words;
        }

        private static uint[] BuildPwmWords(int period, int highSamples, int cycles, int lane)
        {
            uint[] words = new uint[period * cycles];
            for (int i = 0; i < words.Length; i++)
            {
                if (i % period < highSamples) words[i] |= (uint)(1 << lane);
            }
            return words;
        }

        /// <summary>An I2C-looking pair: idle, START, 0x50 + ack, 0xAA +
        /// ack, STOP (half-bit = 1 sample here; edge alignment is what the
        /// detector reads).</summary>
        private static uint[] BuildI2cWords(int sclLane, int sdaLane)
        {
            var scl = new List<bool>();
            var sda = new List<bool>();
            Action<int, bool, bool> add = delegate(int count, bool clock, bool data)
            {
                for (int i = 0; i < count; i++) { scl.Add(clock); sda.Add(data); }
            };
            add(2, true, true);
            add(1, true, false);
            foreach (byte value in new byte[] { 0x50, 0xAA })
            {
                for (int bit = 7; bit >= 0; bit--)
                {
                    bool level = (value >> bit & 1) != 0;
                    add(1, false, level);
                    add(1, true, level);
                }
                add(1, false, false);
                add(1, true, false);
            }
            add(1, true, true);
            add(2, true, true);
            uint[] words = new uint[scl.Count];
            for (int i = 0; i < words.Length; i++)
            {
                if (scl[i]) words[i] |= (uint)(1 << sclLane);
                if (sda[i]) words[i] |= (uint)(1 << sdaLane);
            }
            return words;
        }

        /// <summary>Mode-0-looking SPI: CS low through two 8-pulse clock
        /// bursts, MOSI toggling exactly on the falling clock edges.</summary>
        private static uint[] BuildSpiWords(int clkLane, int csLane, int mosiLane)
        {
            const int Half = 5, Pulses = 8, Bursts = 2, Idle = 100;
            var words = new List<uint>();
            bool mosi = false;
            for (int b = 0; b < Bursts; b++)
            {
                words.Add(PackSpi(false, false, mosi, clkLane, csLane, mosiLane));
                for (int pulse = 0; pulse < Pulses; pulse++)
                {
                    for (int h = 0; h < Half; h++)
                    {
                        words.Add(PackSpi(false, false, mosi, clkLane, csLane, mosiLane));
                    }
                    for (int h = 0; h < Half; h++)
                    {
                        words.Add(PackSpi(true, false, mosi, clkLane, csLane, mosiLane));
                    }
                    mosi = !mosi;
                }
                for (int h = 0; h < Half; h++)
                {
                    words.Add(PackSpi(false, false, mosi, clkLane, csLane, mosiLane));
                }
                words.Add(PackSpi(false, true, mosi, clkLane, csLane, mosiLane));
                for (int i = 0; i < Idle; i++)
                {
                    words.Add(PackSpi(false, true, mosi, clkLane, csLane, mosiLane));
                }
            }
            return words.ToArray();
        }

        private static uint PackSpi(bool clock, bool chipSelect, bool data,
            int clkLane, int csLane, int dataLane)
        {
            uint word = 0;
            if (clock) word |= 1u << clkLane;
            if (chipSelect) word |= 1u << csLane;
            if (data) word |= 1u << dataLane;
            return word;
        }

        /// <summary>OR two lane sets into one capture; the SHORTER one
        /// holds its last level (no phantom trailing edge).</summary>
        private static uint[] CombineWords(uint[] first, uint[] second)
        {
            int count = Math.Max(first.Length, second.Length);
            uint[] words = new uint[count];
            for (int i = 0; i < count; i++)
            {
                uint a = i < first.Length ? first[i] : first[first.Length - 1];
                uint b = i < second.Length ? second[i] : second[second.Length - 1];
                words[i] = a | b;
            }
            return words;
        }
    }

    // ====================================================================
    // PassFailTests — R119 (E3.1): the time-domain waveform mask (A3) and
    // the standard harmonic limit lines (D5). Goldens derive from the
    // documented contracts; every fixture is an explicit array.
    // ====================================================================

    internal static class PassFailTests
    {
        public static void Run()
        {
            SelfTest.Section("Pass/fail engine (E3.1)");

            // ---- mask construction ----------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new WaveformMask(new MaskSegment[0]); },
                "mask: an empty mask is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new WaveformMask(new[]
                {
                    Seg(0.0, 0.002, -1, 1),
                    Seg(0.001, 0.003, -1, 1)   // overlaps the first
                });
            }, "mask: overlapping segments are rejected");
            WaveformMask touching = new WaveformMask(new[]
            {
                Seg(0.0, 0.001, -1, 1),
                Seg(0.001, 0.002, -0.5, 0.5)
            });
            SelfTest.Check(touching.SegmentCount == 2,
                "mask: touching segments (Start == previous End) are legal");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new WaveformMask(new[] { Seg(0.002, 0.001, -1, 1) }); },
                "mask: End <= Start is rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new WaveformMask(new[] { Seg(0.0, 0.001, 1, -1) }); },
                "mask: Max < Min is rejected");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                new WaveformMask(new[] { Seg(0.0, 0.001, double.NaN, 1) });
            }, "mask: a non-finite bound is rejected");

            // ---- the main fixture: A [0,1ms]x[-1,1], gap, B [2,3ms]x[-0.5,0.5]
            WaveformMask mask = new WaveformMask(new[]
            {
                Seg(0.0, 0.001, -1.0, 1.0),
                Seg(0.002, 0.003, -0.5, 0.5)
            });
            // fs 10 kHz, 30 samples: i0..10 inside A (i10 at A's INCLUSIVE
            // end passes), i11..19 the gap (outside), i20 the B start
            // boundary (0.5 == Max passes), i21 0.75 FAILS (first), i22..29
            // in B with i26 -0.6 FAILING and i29 0.5 == Max passing.
            // (The Python mirror caught the original 18/2/10 — i10 is NOT
            // in the gap: A's end is inclusive. Catch #22 discipline.)
            double[] wave = new double[30];
            double[] head = { 0.9, -0.9, 0, 0.5, -0.5, 0.99, -0.99, 0.3, -0.3, 0.1 };
            for (int i = 0; i < 10; i++) wave[i] = head[i];
            for (int i = 10; i < 20; i++) wave[i] = 0.0;   // the gap
            wave[20] = 0.5;
            wave[21] = 0.75;
            double[] tail = { 0.1, -0.1, 0.25, -0.25, -0.6, -0.49, 0.0, 0.5 };
            for (int k = 0; k < 8; k++) wave[22 + k] = tail[k];

            WaveformMaskResult main = mask.Evaluate(wave, 10000.0, 0.0);
            SelfTest.Check(main.PassCount == 19 && main.FailCount == 2 && main.OutsideCount == 9
                && !main.Passed,
                "mask: exact accounting — 19 pass / 2 fail / 9 outside (the inclusive segment end; gaps never judged; value==Max passes)",
                main.PassCount + "/" + main.FailCount + "/" + main.OutsideCount);
            SelfTest.Check(main.FirstFailure != null
                && Near(main.FirstFailure.TimeSeconds, 0.0021)
                && main.FirstFailure.SampleIndex == 21
                && Near(main.FirstFailure.Value, 0.75)
                && main.Failures.Count == 2,
                "mask: the first failure is exact (t=2.1 ms, index 21, 0.75 V) and the list carries both",
                main.FirstFailure == null ? "none" : main.FirstFailure.SampleIndex.ToString(CultureInfo.InvariantCulture));

            // ---- boundary ownership ---------------------------------------
            double[] boundaryWave = new double[11];
            boundaryWave[10] = 0.9;   // t = 1 ms: the shared A|B boundary
            WaveformMaskResult boundary = touching.Evaluate(boundaryWave, 10000.0, 0.0);
            SelfTest.Check(boundary.PassCount == 11 && boundary.FailCount == 0,
                "mask: a sample at a shared boundary belongs to the EARLIER segment (0.9 vs [-1,1] passes, not [-0.5,0.5])",
                boundary.PassCount + "/" + boundary.FailCount);
            double[] endWave = new double[31];
            endWave[30] = 0.4;   // t = 3 ms: the last segment's End
            WaveformMaskResult end = mask.Evaluate(endWave, 10000.0, 0.0);
            SelfTest.Check(end.OutsideCount == 9 && end.PassCount == 22 && end.FailCount == 0,
                "mask: the last segment's End is INCLUSIVE (t=End is judged — 22 pass / 9 gap-outside; an exclusive end would say 21/10)",
                end.PassCount + "/" + end.OutsideCount);

            // ---- NaN policies ---------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                mask.Evaluate(new double[] { 0.0, double.NaN, 0.0 }, 10000.0, 0.0);
            }, "mask: a NaN sample INSIDE a segment is a hard error (never judged)");
            double[] gapNan = new double[16];
            gapNan[15] = double.NaN;   // t = 1.5 ms: in the gap
            WaveformMaskResult gapResult = mask.Evaluate(gapNan, 10000.0, 0.0);
            SelfTest.Check(gapResult.OutsideCount == 5 && gapResult.FailCount == 0,
                "mask: a NaN sample in a gap is never evaluated (outside, no throw)");

            // ---- the failure cap ------------------------------------------
            WaveformMask capMask = new WaveformMask(new[] { Seg(0.0, 1.0, -1.0, 1.0) });
            double[] alwaysFail = new double[5000];
            for (int i = 0; i < alwaysFail.Length; i++) alwaysFail[i] = 2.0;
            WaveformMaskResult capped = capMask.Evaluate(alwaysFail, 5000.0, 0.0);
            SelfTest.Check(capped.FailCount == 5000 && capped.Failures.Count == WaveformMask.FailureCap
                && capped.FirstFailure.SampleIndex == 0,
                "mask: the failure list is capped at 4096 — FailCount stays the truth (5000)",
                capped.Failures.Count + " of " + capped.FailCount);
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { mask.Evaluate(null, 10000.0, 0.0); },
                "mask: null samples are rejected");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { mask.Evaluate(wave, 0.0, 0.0); },
                "mask: a non-positive sample rate is rejected");

            // ---- harmonic limit lines -------------------------------------
            HarmonicLimitTable classA = HarmonicLimitTable.Iec61000_3_2_ClassA(230.0);
            SelfTest.Check(classA.OrderCount == 39
                && Near(classA.LimitOf(3).Value, 2.30) && Near(classA.LimitOf(5).Value, 1.14)
                && Near(classA.LimitOf(7).Value, 0.77) && Near(classA.LimitOf(9).Value, 0.40)
                && Near(classA.LimitOf(11).Value, 0.33) && Near(classA.LimitOf(13).Value, 0.21)
                && Near(classA.LimitOf(15).Value, 0.15) && Near(classA.LimitOf(8).Value, 0.23)
                && Near(classA.LimitOf(40).Value, 0.046) && Near(classA.LimitOf(2).Value, 1.08),
                "limits: the FULL IEC 61000-3-2 Class A table (H2-H40): odd 15-39 = 2.25/n, even 8-40 = 1.84/n",
                classA.Name);

            var passing = new Dictionary<int, double> { { 3, 1.00 }, { 5, 1.14 }, { 7, 0.77 } };
            HarmonicGateResult pass = HarmonicGate.Evaluate(classA, passing);
            SelfTest.Check(pass.Passed && pass.FailingCount == 0 && pass.Verdicts.Count == 39
                && CountStatus(pass, LimitStatus.NotMeasured) == 36,
                "limits: on-the-limit values PASS (inclusive); unmeasured table orders are NotMeasured, never failures",
                pass.FailingCount + " failing, " + CountStatus(pass, LimitStatus.NotMeasured) + " not measured");

            var failing = new Dictionary<int, double> { { 3, 1.0 }, { 5, 1.5 }, { 7, 0.2 } };
            HarmonicGateResult fail = HarmonicGate.Evaluate(classA, failing);
            SelfTest.Check(!fail.Passed && fail.FailingCount == 1 && fail.FirstFailingOrder == 5
                && fail.Verdicts[0].Order == 2 && fail.Verdicts[5].Order == 7,
                "limits: H5 = 1.5 A fails against 1.14 (first failing order 5); verdicts ascend by order",
                fail.FirstFailingOrder.HasValue ? fail.FirstFailingOrder.Value.ToString(CultureInfo.InvariantCulture) : "none");

            var nanMeasured = new Dictionary<int, double> { { 3, double.NaN } };
            HarmonicGateResult nanResult = HarmonicGate.Evaluate(classA, nanMeasured);
            HarmonicVerdict nanH3 = nanResult.Verdicts.Find(
                delegate(HarmonicVerdict v) { return v.Order == 3; });
            SelfTest.Check(nanH3 != null && nanH3.Status == LimitStatus.NotMeasured
                && nanResult.Passed,
                "limits: a NaN measurement is NotMeasured (honest), not a failure");

            HarmonicLimitTable custom = new HarmonicLimitTable("custom H2",
                new Dictionary<int, double> { { 2, 0.05 } });
            SelfTest.Check(!HarmonicGate.Evaluate(custom,
                new Dictionary<int, double> { { 2, 0.06 } }).Passed
                && HarmonicGate.Evaluate(custom,
                new Dictionary<int, double> { { 2, 0.05 } }).Passed,
                "limits: a custom table works — 0.06 fails, 0.05 on the limit passes");

            SelfTest.Check(HarmonicGate.EvaluateThd(5.0, 4.9) == LimitStatus.Pass
                && HarmonicGate.EvaluateThd(5.0, 5.0) == LimitStatus.Pass
                && HarmonicGate.EvaluateThd(5.0, 5.1) == LimitStatus.Fail
                && HarmonicGate.EvaluateThd(5.0, double.NaN) == LimitStatus.NotMeasured,
                "limits: the IEEE-519 style THD gate — 4.9% and 5.0% pass, 5.1% fails, NaN is NotMeasured");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { HarmonicGate.EvaluateThd(0.0, 1.0); },
                "limits: a non-positive THD limit is rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new HarmonicLimitTable(" ", new Dictionary<int, double> { { 3, 1.0 } }); },
                "limits: a blank table name is rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new HarmonicLimitTable("x", new Dictionary<int, double> { { 0, 1.0 } }); },
                "limits: order 0 is rejected");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new HarmonicLimitTable("x", new Dictionary<int, double> { { 3, 0.0 } }); },
                "limits: a non-positive limit is rejected");
        }

        private static int CountStatus(HarmonicGateResult result, LimitStatus status)
        {
            int count = 0;
            foreach (HarmonicVerdict verdict in result.Verdicts)
            {
                if (verdict.Status == status) count++;
            }
            return count;
        }

        private static MaskSegment Seg(double start, double end, double min, double max)
        {
            return new MaskSegment { StartSeconds = start, EndSeconds = end, MinValue = min, MaxValue = max };
        }

        private static bool Near(double a, double b)
        {
            return Math.Abs(a - b) < 1e-9;
        }
    }

    // ====================================================================
    // SequenceTests — R120 (E3.2): YAML test sequences. Parser goldens and
    // end-to-end runs; the numeric goldens are Python-mirrored (vpp 6.6
    // exact on the coherent 1 kHz/100 kHz sine; 101 in-mask samples).
    // ====================================================================

    internal static class SequenceTests
    {
        public static void Run()
        {
            SelfTest.Section("Automation/test sequences (E3.2)");

            // ---- the YAML subset parser ---------------------------------
            var scalars = (Dictionary<string, object>)YamlSubset.Parse("a: 1\nb: x\nflag: true");
            SelfTest.Check(scalars.Count == 3 && scalars["a"] is double && (double)scalars["a"] == 1.0
                && Equals(scalars["b"], "x") && scalars["flag"] is bool && (bool)scalars["flag"],
                "yaml: scalars — numbers, strings, booleans");
            var nested = (Dictionary<string, object>)YamlSubset.Parse(
                "outer:\n  inner: 2.5\n  list:\n    - 1\n    - two");
            var outer = (Dictionary<string, object>)nested["outer"];
            var innerList = (List<object>)outer["list"];
            SelfTest.Check((double)outer["inner"] == 2.5 && innerList.Count == 2
                && innerList[0] is double && Equals(innerList[1], "two"),
                "yaml: nested block mapping + block list");
            var flow = (Dictionary<string, object>)YamlSubset.Parse(
                "l: [1, a, true]\nm: {x: -4.0, y: b}");
            var flowList = (List<object>)flow["l"];
            var flowMap = (Dictionary<string, object>)flow["m"];
            SelfTest.Check(flowList.Count == 3 && (bool)flowList[2]
                && (double)flowMap["x"] == -4.0 && Equals(flowMap["y"], "b"),
                "yaml: flow list and flow map (negative numbers survive)");
            var commented = (Dictionary<string, object>)YamlSubset.Parse(
                "# head\n\na: 1 # tail\n");
            SelfTest.Check(commented.Count == 1 && (double)commented["a"] == 1.0,
                "yaml: comments and blank lines are ignored");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { YamlSubset.Parse("\ta: 1"); },
                "yaml: a tab in the indentation is refused (spaces only)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { YamlSubset.Parse("a: 1\na: 2"); },
                "yaml: duplicate keys are refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { YamlSubset.Parse("l: [1, 2"); },
                "yaml: an unclosed flow list is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { YamlSubset.Parse("# only a comment"); },
                "yaml: an empty document is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { YamlSubset.Parse("a:\n  b: 1\n c: 2"); },
                "yaml: inconsistent indentation is refused");
            // catch #26 (ENF's HTML-load repro): a head line that is neither
            // '- item' nor 'key: value' is refused plain-language — never a
            // framework ArgumentOutOfRangeException from Substring.
            SelfTest.CheckThrows<ArgumentException>(
                delegate { YamlSubset.Parse("hello"); },
                "yaml: a bare scalar document is refused (never a framework crash)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { YamlSubset.Parse("<!DOCTYPE html>"); },
                "yaml: loading a non-YAML file is refused (ENF's saved-report repro)");
            try
            {
                YamlSubset.Parse("a:\n  hello");
                SelfTest.Check(false, "yaml: a nested bare line is refused with its line number");
            }
            catch (ArgumentException ex)
            {
                SelfTest.Check(ex.Message.Contains("Line 2") && ex.Message.Contains("mapping"),
                    "yaml: a nested bare line is refused with its line number", ex.Message);
            }

            // ---- a full passing sequence ----------------------------------
            const string good = @"
name: sine-check
rate: 100000
samples: 10000
steps:
  - acquire:
      channels: [ch1]
      ch1.freq: 1000
      ch1.amp: 3.3
  - measure: {channel: ch1, metric: vpp, as: vpp1}
  - assert: {value: vpp1, op: ~=, limit: 6.6, tolerance: 0.001}
  - mask:
      channel: ch1
      segments:
        - {start: 0.0, end: 0.001, min: -4.0, max: 4.0}
";
            TestSequence sequence = TestSequence.Load(good);
            SequenceReport report = sequence.Run();
            SelfTest.Check(report.Passed && report.Steps.Count == 4
                && report.Steps[0].Status == SequenceStatus.Pass
                && report.Steps[1].Status == SequenceStatus.Pass
                && report.Steps[2].Status == SequenceStatus.Pass
                && report.Steps[3].Status == SequenceStatus.Pass,
                "sequence: acquire -> measure -> assert -> mask all pass",
                report.Summary());
            SelfTest.Check(report.Summary() == "sine-check: PASS — 4 step(s), 0 fail, 0 error",
                "sequence: the summary line is exact",
                report.Summary());
            SelfTest.Check(report.Steps[0].Detail == "10000 samples @ 100000 Hz"
                && report.Steps[1].Detail.StartsWith("vpp1 = 6.6", StringComparison.Ordinal)
                && report.Steps[3].Detail == "101 in-mask samples pass",
                "sequence: the step details are exact (vpp 6.6 mirrored; 101 in-mask samples mirrored)",
                report.Steps[1].Detail + " | " + report.Steps[3].Detail);

            // ---- failures CONTINUE by default -----------------------------
            const string failing = @"
name: fail-check
rate: 100000
samples: 1000
steps:
  - acquire: {channels: [ch1], ch1.freq: 1000, ch1.amp: 1.0}
  - measure: {channel: ch1, metric: vpp, as: v}
  - assert: {value: v, op: <=, limit: 1.5}
  - assert: {value: v, op: >, limit: 0.5}
";
            SequenceReport failingReport = TestSequence.Load(failing).Run();
            SelfTest.Check(!failingReport.Passed && failingReport.FailCount == 1
                && failingReport.Steps[2].Status == SequenceStatus.Fail
                && failingReport.Steps[2].Detail.Contains("OUT OF LIMITS")
                && failingReport.Steps[3].Status == SequenceStatus.Pass,
                "sequence: a failed assert is recorded and the run CONTINUES (vpp 2.0 <= 1.5 fails; the next assert passes)",
                failingReport.Summary());

            // ---- stop-on-fail halts ----------------------------------------
            const string halted = @"
name: halt-check
rate: 100000
samples: 1000
stop-on-fail: true
steps:
  - acquire: {channels: [ch1], ch1.freq: 1000, ch1.amp: 1.0}
  - measure: {channel: ch1, metric: vpp, as: v}
  - assert: {value: v, op: <=, limit: 1.5}
  - assert: {value: v, op: >, limit: 0.5}
";
            SequenceReport haltedReport = TestSequence.Load(halted).Run();
            SelfTest.Check(!haltedReport.Passed && haltedReport.FailCount == 1
                && haltedReport.Steps[3].Status == SequenceStatus.NotRun
                && haltedReport.Steps[3].Detail == "halted by stop-on-fail",
                "sequence: stop-on-fail marks the remaining steps NotRun",
                haltedReport.Summary());

            // ---- error paths (recorded, never silent) ---------------------
            const string ghost = @"
name: ghost
steps:
  - acquire: {channels: [ch1], ch1.freq: 1000, ch1.amp: 1.0}
  - assert: {value: ghost, op: <, limit: 5}
";
            SequenceReport ghostReport = TestSequence.Load(ghost).Run();
            SelfTest.Check(!ghostReport.Passed && ghostReport.ErrorCount == 1
                && ghostReport.Steps[1].Status == SequenceStatus.Error
                && ghostReport.Steps[1].Detail.Contains("unknown value"),
                "sequence: asserting an unknown value is a step Error (never a silent pass)");
            const string noAcquire = @"
name: no-acq
steps:
  - measure: {channel: ch1, metric: vpp, as: v}
";
            SequenceReport noAcquireReport = TestSequence.Load(noAcquire).Run();
            SelfTest.Check(noAcquireReport.ErrorCount == 1
                && noAcquireReport.Steps[0].Detail.Contains("no acquisition yet"),
                "sequence: measuring before any acquisition is a step Error");
            const string maskFail = @"
name: mask-fail
rate: 100000
samples: 1000
steps:
  - acquire: {channels: [ch1], ch1.freq: 1000, ch1.amp: 1.0}
  - mask:
      channel: ch1
      segments:
        - {start: 0.0, end: 0.001, min: -0.5, max: 0.5}
";
            SequenceReport maskReport = TestSequence.Load(maskFail).Run();
            SelfTest.Check(!maskReport.Passed && maskReport.Steps[1].Status == SequenceStatus.Fail
                && maskReport.Steps[1].Detail.Contains("OUT OF MASK"),
                "sequence: a violated mask fails with the counts and the first failure",
                maskReport.Steps[1].Detail);

            // ---- metrics, literals, channels -------------------------------
            const string dc = @"
name: dc-check
rate: 100000
samples: 1000
steps:
  - acquire: {channels: [ch1], ch1.freq: 1000, ch1.amp: 0, ch1.offset: 2.5}
  - measure: {channel: ch1, metric: mean, as: m}
  - assert: {value: m, op: ==, limit: 2.5}
  - assert: {value: 6.6, op: ==, limit: 6.6}
";
            SequenceReport dcReport = TestSequence.Load(dc).Run();
            SelfTest.Check(dcReport.Passed,
                "sequence: DC mean is exactly 2.5 and a literal assert (6.6 == 6.6) passes",
                dcReport.Summary());
            const string freq = @"
name: freq-check
rate: 100000
samples: 10000
steps:
  - acquire: {channels: [ch1], ch1.freq: 1000, ch1.amp: 3.3}
  - measure: {channel: ch1, metric: frequency, as: f}
  - assert: {value: f, op: ~=, limit: 1000, tolerance: 1}
";
            SelfTest.Check(TestSequence.Load(freq).Run().Passed,
                "sequence: the frequency metric reads the coherent 1 kHz tone");
            const string twoChannels = @"
name: two-ch
rate: 100000
samples: 10000
steps:
  - acquire: {channels: [ch1, ch2], ch1.freq: 1000, ch1.amp: 3.3, ch2.freq: 1000, ch2.amp: 1.0}
  - measure: {channel: ch1, metric: vpp, as: v1}
  - measure: {channel: ch2, metric: vpp, as: v2}
  - assert: {value: v1, op: ~=, limit: 6.6, tolerance: 0.001}
  - assert: {value: v2, op: ~=, limit: 2.0, tolerance: 0.001}
";
            SelfTest.Check(TestSequence.Load(twoChannels).Run().Passed,
                "sequence: two channels acquire and measure independently (6.6 and 2.0 Vpp)");

            // ---- load-time validation (strict, plain-language) ------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { TestSequence.Load("foo: 1\nsteps:\n  - acquire: {channels: [ch1]}"); },
                "load: an unknown top-level key is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { TestSequence.Load("steps:\n  - print: {x: 1}"); },
                "load: an unknown step kind is refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                TestSequence.Load("steps:\n  - acquire: {channels: [ch1]}\n  - measure: {channel: ch1, metric: peak, as: p}");
            }, "load: an unknown metric is refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                TestSequence.Load("steps:\n  - acquire: {channels: [ch1]}\n  - assert: {value: 1, op: =>, limit: 2}");
            }, "load: an unknown op is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { TestSequence.Load("steps:\n  - acquire: {channels: [ch9]}"); },
                "load: a channel outside ch1..ch4 is refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                TestSequence.Load("steps:\n  - acquire: {channels: [ch1]}\n  - measure: {channel: ch1, metric: vpp, as: v}\n  - measure: {channel: ch1, metric: rms, as: v}");
            }, "load: a duplicate value name is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { TestSequence.Load("name: empty\nsteps: []"); },
                "load: a sequence with no steps is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { TestSequence.Load("rate: 0\nsteps:\n  - acquire: {channels: [ch1]}"); },
                "load: a non-positive rate is refused");
        }
    }




    // ====================================================================
    // E4.3 (R141): the CAN pack opens \u2014 the DBC database + symbolic
    // decode. Goldens are the Python mirror's output (computed BEFORE the
    // code): the J1939 EEC1 fixture (EngineSpeed 24|16@1+ scale 0.125;
    // raw 17200 -> 2150 rpm \u2014 the mirror corrected my hand-picked 0x10
    // byte to 0x30 for the round 2150), the Motorola sawtooth decode, the
    // signed two's complement, and the VAL_ enumerations.
    // ====================================================================

    internal static class CanTests
    {

        /// <summary>The shared demo DBC (the R141/R143 fixture carrier).</summary>
        internal const string DemoDbc = @"VERSION ""

NS_ :

BS_:

BU_: EEC SRC

BO_ 2364539904 EEC1: 8 EEC
 SG_ EngineTorque : 0|8@1+ (0.5,0) [0|100] ""%"" SRC
 SG_ EngineSpeed : 24|16@1+ (0.125,0) [0|8031.875] ""rpm"" SRC
 SG_ EngineState : 16|4@1+ (1,0) [0|15] """" SRC

BO_ 123 MSGB: 8 SRC
 SG_ BigEndianSig : 7|16@0+ (0.1,-10) [-100|100] ""m/s"" EEC
 SG_ SignedSig : 40|16@1- (0.01,0) [-327.68|327.67] ""deg"" EEC

VAL_ 2364539904 EngineState 0 ""Off"" 1 ""Run"" 15 ""Fault"" ;
";

        public static void Run()
        {
            SelfTest.Section("Can/DBC + decode (E4.3)");

            string dbc = DemoDbc;

            CanDatabase database = CanDatabase.Parse(dbc);
            // catch #37: an 'out' argument inside a && chain leaves the
            // variable unassigned when the chain short-circuits - CS0165.
            // Assign in its own statement, THEN assert.
            CanMessage eec1;
            bool eec1Found = database.TryGetMessage(2364539904, out eec1);
            SelfTest.Check(database.MessageCount == 2 && eec1Found
                && eec1.Name == "EEC1" && eec1.Length == 8
                && eec1.Sender == "EEC" && eec1.Signals.Count == 3
                && eec1.Signals[0].Name == "EngineTorque"
                && eec1.Signals[1].Name == "EngineSpeed"
                && eec1.Signals[2].Name == "EngineState",
                "dbc: two messages; EEC1 (id 2364539904, DLC 8, sender EEC) with three signals in order");
            CanSignal speed = eec1.Signals[1];
            SelfTest.Check(speed.StartBit == 24 && speed.BitLength == 16
                && speed.IsIntel && !speed.IsSigned && Near(speed.Scale, 0.125)
                && Near(speed.Max, 8031.875) && speed.Unit == "rpm",
                "dbc: EngineSpeed = 24|16@1+ scale 0.125, max 8031.875, unit rpm (the J1939 SPN 190 layout)");

            var frame = new byte[] { 100, 0, 0x01, 0x30, 0x43, 0, 0, 0 };
            System.Collections.Generic.List<CanDecodedSignal> rows =
                CanDecoder.Decode(eec1, frame);
            SelfTest.Check(rows.Count == 3
                && rows[0].SignalName == "EngineTorque" && rows[0].RawValue == 100
                && Near(rows[0].PhysicalValue, 50) && rows[0].Unit == "%"
                && rows[1].SignalName == "EngineSpeed" && rows[1].RawValue == 17200
                && Near(rows[1].PhysicalValue, 2150.0) && rows[1].Unit == "rpm"
                && rows[1].Label == null,
                "decode: EEC1 -> EngineTorque 100 raw = 50 %, EngineSpeed 17200 raw = 2150 rpm (the mirrored goldens)");
            SelfTest.Check(rows[2].RawValue == 1 && Near(rows[2].PhysicalValue, 1.0)
                && rows[2].Label == "Run" && eec1.Signals[2].Choices.Count == 3,
                "decode: EngineState raw 1 -> label 'Run' (the VAL_ table, 3 entries)");

            var fault = CanDecoder.Decode(eec1,
                new byte[] { 100, 0, 0x0F, 0x30, 0x43, 0, 0, 0 });
            SelfTest.Check(fault[2].RawValue == 15 && fault[2].Label == "Fault",
                "decode: EngineState raw 15 -> label 'Fault'");
            var unlabeled = CanDecoder.Decode(eec1,
                new byte[] { 100, 0, 0x02, 0x30, 0x43, 0, 0, 0 });
            SelfTest.Check(unlabeled[2].RawValue == 2 && unlabeled[2].Label == null,
                "decode: a raw value missing from the VAL_ table -> label null (never an invented label)");

            CanMessage msgb;
            database.TryGetMessage(123, out msgb);
            var be = CanDecoder.Decode(msgb,
                new byte[] { 0x01, 0x02, 0, 0, 0, 0x00, 0x80, 0 });
            SelfTest.Check(be[0].SignalName == "BigEndianSig" && be[0].RawValue == 258
                && Near(be[0].PhysicalValue, 15.800000000000001) && be[0].Unit == "m/s",
                "decode: Motorola sawtooth 7|16@0+ -> raw 258, 15.8 m/s (0.1 x 258 - 10)");
            SelfTest.Check(be[1].RawValue == -32768
                && Near(be[1].PhysicalValue, -327.68000000000001),
                "decode: signed two's complement 0x8000 -> -32768 raw = -327.68 deg");
            var pos = CanDecoder.Decode(msgb,
                new byte[] { 0x01, 0x02, 0, 0, 0, 0x34, 0x12, 0 });
            SelfTest.Check(pos[1].RawValue == 4660
                && Near(pos[1].PhysicalValue, 46.600000000000001),
                "decode: signed 0x1234 -> 4660 raw = 46.6 deg");

            SelfTest.Check(CanDecoder.DecodeFrame(database, 999, frame) == null,
                "decode: an id missing from the database -> null (an honest 'not in the database')");
            System.Collections.Generic.List<CanDecodedSignal> byId =
                CanDecoder.DecodeFrame(database, 2364539904, frame);
            SelfTest.Check(byId != null && byId.Count == 3,
                "decode: DecodeFrame by id -> the three EEC1 signals");

            bool shortRefused = false;
            try { CanDecoder.Decode(eec1, new byte[] { 1, 2, 3, 4 }); }
            catch (ArgumentException ex)
            {
                shortRefused = ex.Message.Contains("needs 8");
            }
            SelfTest.Check(shortRefused,
                "decode: a frame shorter than the DLC is refused ('needs 8')");
            System.Collections.Generic.List<CanDecodedSignal> padded =
                CanDecoder.Decode(msgb,
                    new byte[] { 0x01, 0x02, 0, 0, 0, 0x34, 0x12, 0, 0xFF });
            SelfTest.Check(padded.Count == 2 && Near(padded[1].PhysicalValue,
                    46.600000000000001),
                "decode: bytes beyond the DLC are ignored (a padded log frame decodes normally)");

            bool line4 = false;
            try
            {
                CanDatabase.Parse(@"VERSION ""

BO_ 100 X: 8 E
 SG_ Broken : abc|8@1+ (1,0) [0|1] """" E
");
            }
            catch (ArgumentException ex) { line4 = ex.Message.Contains("line 4"); }
            SelfTest.Check(line4,
                "dbc: a malformed signal line is refused WITH ITS LINE NUMBER (line 4)");

            bool muxed = false;
            try
            {
                CanDatabase.Parse(@"BO_ 200 Y: 8 E
 SG_ Selector M : 0|8@1+ (1,0) [0|255] """" E
");
            }
            catch (ArgumentException ex) { muxed = ex.Message.Contains("multiplexed"); }
            SelfTest.Check(muxed,
                "dbc: multiplexed signals (the M/m markers) are refused honestly \u2014 not supported yet, never a wrong decode");

            bool badVal = false;
            try
            {
                CanDatabase.Parse(@"BO_ 300 Z: 8 E
 SG_ Aaa : 0|8@1+ (1,0) [0|255] """" E
VAL_ 300 Bbb 0 ""x"" ;
");
            }
            catch (ArgumentException ex) { badVal = ex.Message.Contains("unknown signal Bbb"); }
            SelfTest.Check(badVal,
                "dbc: a VAL_ naming an unknown signal is refused with the signal name");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.3 (R143): the CAN -> Event DB bridge. Goldens are the Python
    // mirror's output (computed BEFORE the code): three frames (EEC1 at
    // t=0, MSGB at t=0.5, an unknown id at t=2) -> three typed events,
    // decode x2 + error x1, labels pinned verbatim; the EventDatabase
    // sorts unsorted frames and serves Query/CountOfKind/Search.
    // ====================================================================

    internal static class CanEventBridgeTests
    {
        public static void Run()
        {
            SelfTest.Section("Can/Event DB bridge (E4.3)");

            CanDatabase database = CanDatabase.Parse(CanTests.DemoDbc);
            var frames = new System.Collections.Generic.List<CanLogFrame>
            {
                new CanLogFrame { TimeSeconds = 0.0, Id = 2364539904,
                    Data = new byte[] { 0x64, 0, 0x01, 0x30, 0x43, 0, 0, 0 } },
                new CanLogFrame { TimeSeconds = 0.5, Id = 123,
                    Data = new byte[] { 0x01, 0x02, 0, 0, 0, 0x34, 0x12, 0 } },
                new CanLogFrame { TimeSeconds = 2.0, Id = 0x111,
                    Data = new byte[] { 0x01, 0x02 } }
            };
            UnifiedCapture capture = CanEventBridge.Build(database, frames);
            EventDatabase events = new EventDatabase(capture);
            SelfTest.Check(events.Count == 3 && events.Kinds.Contains("decode")
                && events.Kinds.Contains("error") && events.CountOfSource("can") == 3,
                "bridge: 3 typed events on the CAN log capture (source 'can', kinds decode+error)");
            System.Collections.Generic.List<CaptureEvent> all = events.All();
            SelfTest.Check(all[0].Kind == "decode" && Near(all[0].TimeSeconds, 0.0)
                && all[0].Source == "can" && all[0].Lane == -1 && all[0].Channel == -1
                && all[0].Label == "EEC1: EngineTorque = 50 %; EngineSpeed = 2150 rpm; EngineState = 1 [Run]",
                "bridge: the EEC1 decode event carries the symbolic label verbatim (the mirrored golden)");
            SelfTest.Check(all[1].Kind == "decode" && Near(all[1].TimeSeconds, 0.5)
                && all[1].Label == "MSGB: BigEndianSig = 15.8 m/s; SignedSig = 46.6 deg",
                "bridge: the MSGB decode event at t = 0.5 s");
            SelfTest.Check(all[2].Kind == "error" && Near(all[2].TimeSeconds, 2.0)
                && all[2].Label == "id 0x00000111 \u2014 not in the database",
                "bridge: an unknown id becomes an 'error' event \u2014 never dropped, never guessed");
            SelfTest.Check(events.Query("decode", "can", null, null, null, null).Count == 2
                && events.CountOfKind("error") == 1,
                "bridge: Query(decode, can) -> 2; CountOfKind(error) -> 1 (the Event DB filters)");
            SelfTest.Check(events.Search("2150").Count == 1
                && events.Search("not in the database").Count == 1,
                "bridge: Search finds the events by label text (the Event DB text search)");

            var unsorted = new System.Collections.Generic.List<CanLogFrame>
            {
                frames[2], frames[0], frames[1]
            };
            EventDatabase sorted = new EventDatabase(
                CanEventBridge.Build(database, unsorted));
            SelfTest.Check(sorted.Count == 3 && Near(sorted.First.TimeSeconds, 0.0)
                && Near(sorted.Last.TimeSeconds, 2.0),
                "bridge: unsorted frames land time-sorted (the EventDatabase's stable order)");

            bool nullDb = false;
            try { CanEventBridge.Build(null, frames); }
            catch (ArgumentNullException) { nullDb = true; }
            SelfTest.Check(nullDb, "bridge: a null database is refused");
            bool noFrames = false;
            try
            {
                CanEventBridge.Build(database,
                    new System.Collections.Generic.List<CanLogFrame>());
            }
            catch (ArgumentException) { noFrames = true; }
            SelfTest.Check(noFrames, "bridge: an empty frame list is refused");
            bool badTime = false;
            try
            {
                CanEventBridge.Build(database,
                    new System.Collections.Generic.List<CanLogFrame>
                    {
                        new CanLogFrame { TimeSeconds = double.NaN, Id = 123,
                            Data = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 } }
                    });
            }
            catch (ArgumentException) { badTime = true; }
            SelfTest.Check(badTime, "bridge: a NaN frame time is refused");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.4 (R144): the Education pack opens \u2014 the lab template +
    // grader. Goldens are the Python mirror's output (computed BEFORE the
    // code): the RLC fixture session [null, 2, 2, 0.700, 440.0] ->
    // Info/Pass/Pass/Pass/Fail, earned 40 of 60, 66.666...7 %; the exact
    // binary boundary (expected 2.0, tol 50 %, answer 1.0 -> Pass); the
    // all-unanswered session; the instruction-only NaN score. The mirror
    // also REJECTED my first boundary fixture (0.707 x 0.99 carries
    // float dust and fails) \u2014 the inclusivity golden uses exact
    // binary numbers instead.
    // ====================================================================

    internal static class EducationTests
    {
        public static void Run()
        {
            SelfTest.Section("Education/lab template + grader (E4.4)");

            LabTemplate lab = RlcLab();
            var answers = new System.Collections.Generic.List<LabAnswer>
            {
                null,
                new LabAnswer { ChoiceIndex = 2 },
                new LabAnswer { ChoiceIndex = 2 },
                new LabAnswer { MeasuredValue = 0.700 },
                new LabAnswer { MeasuredValue = 440.0 }
            };
            LabGrade grade = LabGrader.Grade(lab, answers);
            SelfTest.Check(grade.Rows.Count == 5
                && grade.Rows[0].Verdict == "Info"
                && grade.Rows[1].Verdict == "Pass" && grade.Rows[2].Verdict == "Pass"
                && grade.Rows[3].Verdict == "Pass" && grade.Rows[4].Verdict == "Fail"
                && grade.PassCount == 3 && grade.FailCount == 1
                && grade.NotAnsweredCount == 0,
                "grade: the RLC session reads Info/Pass/Pass/Pass/Fail (counts 3/1/0)");
            SelfTest.Check(Near(grade.EarnedPoints, 40) && Near(grade.TotalPoints, 60)
                && Near(grade.PercentScore, 66.666666666666671),
                "grade: earned 40 of 60 points = 66.667 % (the mirrored golden)");

            // ---- the exact binary boundary (inclusive) ---------------------
            LabTemplate boundary = new LabTemplate
            {
                Name = "Boundary",
                Steps =
                {
                    new LabStep { Kind = "measurement", Prompt = "Enter V.",
                        ExpectedValue = 2.0, TolerancePercent = 50.0,
                        Unit = "V", Points = 10 }
                }
            };
            LabGrade onEdge = LabGrader.Grade(boundary,
                new LabAnswer[] { new LabAnswer { MeasuredValue = 1.0 } });
            LabGrade offEdge = LabGrader.Grade(boundary,
                new LabAnswer[] { new LabAnswer { MeasuredValue = 0.9 } });
            SelfTest.Check(onEdge.Rows[0].Verdict == "Pass"
                && offEdge.Rows[0].Verdict == "Fail",
                "grade: the tolerance is INCLUSIVE on the boundary (|1.0-2.0| = 1.0 = 50 % -> Pass; 0.9 -> Fail)");

            // ---- zero tolerance = exact match only ------------------------
            LabTemplate exact = new LabTemplate
            {
                Name = "Exact",
                Steps =
                {
                    new LabStep { Kind = "measurement", Prompt = "RPM?",
                        ExpectedValue = 2150.0, TolerancePercent = 0.0,
                        Unit = "rpm", Points = 10 }
                }
            };
            SelfTest.Check(
                LabGrader.Grade(exact,
                    new LabAnswer[] { new LabAnswer { MeasuredValue = 2150.0 } })
                    .Rows[0].Verdict == "Pass"
                && LabGrader.Grade(exact,
                    new LabAnswer[] { new LabAnswer { MeasuredValue = 2150.1 } })
                    .Rows[0].Verdict == "Fail",
                "grade: tolerance 0 = exact match only (2150.0 Pass, 2150.1 Fail)");

            // ---- the all-unanswered session ---------------------------------
            LabGrade blank = LabGrader.Grade(lab,
                new LabAnswer[] { null, null, null, null, null });
            SelfTest.Check(blank.NotAnsweredCount == 4 && blank.PassCount == 0
                && blank.FailCount == 0 && Near(blank.EarnedPoints, 0)
                && Near(blank.PercentScore, 0.0),
                "grade: an all-unanswered session reads 4 x NotAnswered, 0 of 60 = 0 % (never silent zero-fails)");

            // ---- an instruction-only lab: no verdict ------------------------
            LabTemplate infoOnly = new LabTemplate
            {
                Name = "Info only",
                Steps =
                {
                    new LabStep { Kind = "instruction", Prompt = "Read the manual." }
                }
            };
            LabGrade info = LabGrader.Grade(infoOnly,
                new LabAnswer[] { null });
            SelfTest.Check(info.Rows[0].Verdict == "Info"
                && Near(info.TotalPoints, 0) && double.IsNaN(info.PercentScore),
                "grade: an instruction-only lab scores NaN (no verdict, never 0 %)");

            // ---- the JSON round-trip (incl. hostile strings) ---------------
            LabTemplate hostile = RlcLab();
            hostile.Name = "Lab \"<1>\" \u2014 'quotes' & <script>";
            hostile.Description = "snowman: \u2603";
            string json = hostile.Save();
            LabTemplate back = LabTemplate.Load(json);
            bool stepsEqual = back.Steps.Count == 5;
            if (stepsEqual)
            {
                stepsEqual = back.Steps[1].Choices.Count == 3
                    && back.Steps[1].Choices[0] == "in phase"
                    && back.Steps[1].CorrectIndex == 2
                    && Near(back.Steps[3].ExpectedValue, 0.707)
                    && Near(back.Steps[3].TolerancePercent, 1.0)
                    && back.Steps[3].Unit == "V"
                    && back.Steps[3].Hint == "Scope input coupling: DC."
                    && back.Steps[4].Kind == "measurement";
            }
            SelfTest.Check(back.Name == hostile.Name
                && back.Description == hostile.Description && stepsEqual,
                "json: the lab round-trips through the repo's Json (hostile name/description + every step field intact)");

            // ---- refusals ------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new LabTemplate { Name = "Empty" }.Validate(); },
                "lab: a template with no steps is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    new LabTemplate
                    {
                        Name = "Q",
                        Steps =
                        {
                            new LabStep { Kind = "question", Prompt = "?",
                                Choices = { "only" }, CorrectIndex = 0, Points = 5 }
                        }
                    }.Validate();
                },
                "lab: a question with one choice is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    new LabTemplate
                    {
                        Name = "Q",
                        Steps =
                        {
                            new LabStep { Kind = "question", Prompt = "?",
                                Choices = { "a", "b" }, CorrectIndex = 2, Points = 5 }
                        }
                    }.Validate();
                },
                "lab: CorrectIndex outside the choices is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    new LabTemplate
                    {
                        Name = "M",
                        Steps =
                        {
                            new LabStep { Kind = "measurement", Prompt = "V?",
                                ExpectedValue = 1.0, TolerancePercent = -1.0,
                                Unit = "V", Points = 5 }
                        }
                    }.Validate();
                },
                "lab: a negative tolerance is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    LabGrader.Grade(lab,
                        new LabAnswer[] { null, null, null });
                },
                "grade: an answer count mismatch is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    LabGrader.Grade(lab,
                        new LabAnswer[]
                        {
                            null,
                            new LabAnswer { ChoiceIndex = 7 },
                            null, null, null
                        });
                },
                "grade: an answer picking a choice outside the offered ones is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { LabTemplate.Load("{}"); },
                "json: a lab document without steps is refused");
            SelfTest.Check(!RlcLab().Exam
                && !LabTemplate.Load(RlcLab().Save()).Exam,
                "exam: the flag defaults to false and stays false through a round-trip (the key is absent)");
            SelfTest.Check(LabTemplate.Load(
                    "{\"name\": \"E\", \"exam\": true, \"steps\": "
                    + "[{\"kind\": \"question\", \"prompt\": \"?\", "
                    + "\"points\": 5, \"choices\": [\"a\", \"b\"], "
                    + "\"correct\": 0}]}").Exam
                && LabTemplate.Load(LabTemplate.Load(
                        "{\"name\": \"E\", \"exam\": true, \"steps\": "
                        + "[{\"kind\": \"question\", \"prompt\": \"?\", "
                        + "\"points\": 5, \"choices\": [\"a\", \"b\"], "
                        + "\"correct\": 0}]}").Save()).Exam,
                "exam: the flag parses and round-trips true (the instructor's lock travels in the file)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    LabTemplate.Load("{\"name\": \"X\", \"steps\": "
                        + "[{\"kind\": \"essay\", \"prompt\": \"?\", "
                        + "\"points\": 5}]}");
                },
                "json: an unknown step kind is refused (never a silent misparse)");
        }

        /// <summary>The mirrored RLC fixture lab.</summary>
        internal static LabTemplate RlcLab()
        {
            return new LabTemplate
            {
                Name = "RLC resonance",
                Description = "Series RLC at resonance: measure and compute.",
                Steps =
                {
                    new LabStep { Kind = "instruction",
                        Prompt = "Build the series RLC circuit (R = 1 k, L = 10 m, C = 1 u)." },
                    new LabStep { Kind = "question",
                        Prompt = "At resonance, VL and VC are:",
                        Choices = { "in phase", "180 deg out of phase",
                            "equal magnitude, opposite phase" },
                        CorrectIndex = 2, Points = 10 },
                    new LabStep { Kind = "question",
                        Prompt = "The power factor at resonance is:",
                        Choices = { "0", "0.5", "1.0" }, CorrectIndex = 2,
                        Points = 10 },
                    new LabStep { Kind = "measurement",
                        Prompt = "Measure Vrms across R at resonance.",
                        ExpectedValue = 0.707, TolerancePercent = 1.0,
                        Unit = "V", Hint = "Scope input coupling: DC.", Points = 20 },
                    new LabStep { Kind = "measurement",
                        Prompt = "Compute the reactive power Q.",
                        ExpectedValue = 433.01, TolerancePercent = 0.5,
                        Unit = "VAR", Hint = "Q = V x I x sin(phi).", Points = 20 }
                }
            };
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.4 (R146): the graded lab card as self-contained HTML. Goldens are
    // the Python mirror's content contract (computed BEFORE the code): the
    // 40/60 session -> "Score: 40 / 60", "66.67 %", chips 3/1/0, the
    // student's answers verbatim ("answered: 440 VAR"), the hint ONLY on
    // the failed measurement, the REFERENCE VALUES never printed, the
    // hostile student name escaped, DOCTYPE + inline style and no scripts.
    // ====================================================================

    internal static class LabReportTests
    {
        public static void Run()
        {
            SelfTest.Section("Education/lab report card (E4.4)");

            LabTemplate lab = EducationTests.RlcLab();
            var answers = new System.Collections.Generic.List<LabAnswer>
            {
                null,
                new LabAnswer { ChoiceIndex = 2 },
                new LabAnswer { ChoiceIndex = 2 },
                new LabAnswer { MeasuredValue = 0.700 },
                new LabAnswer { MeasuredValue = 440.0 }
            };
            LabGrade grade = LabGrader.Grade(lab, answers);
            string html = LabReport.BuildHtml(lab, grade, answers, "Ali");

            SelfTest.Check(html.StartsWith("<!DOCTYPE html>",
                    System.StringComparison.Ordinal)
                && html.Contains("<style>") && !html.Contains("<script")
                && html.Contains("Score: 40 / 60")
                && html.Contains("66.67 %") && html.Contains("SCORED 66.67 %"),
                "report: the card opens self-contained (DOCTYPE + inline style, no scripts) with the banner and score line 40 / 60 = 66.67 %");
            SelfTest.Check(html.Contains("3 pass") && html.Contains("1 fail")
                && html.Contains("0 not answered"),
                "report: the chips carry the derived counts (3 pass / 1 fail / 0 not answered)");
            SelfTest.Check(html.Contains("verdict-Pass") && html.Contains("verdict-Fail")
                && html.Contains("verdict-Info")
                && html.Contains("answered: 440 VAR")
                && html.Contains("answered: 0.7 V")
                && html.Contains("answered: equal magnitude, opposite phase"),
                "report: every step row carries its verdict and the student's answer verbatim (0.### formatting)");
            SelfTest.Check(html.Contains("Hint: Q = V x I x sin(phi).")
                && !html.Contains("Hint: Scope input coupling"),
                "report: the hint appears ONLY on the failed measurement (the passed one stays silent)");
            SelfTest.Check(!html.Contains("0.707") && !html.Contains("433.01"),
                "report: the REFERENCE VALUES never print (the player's rule, kept in the card)");

            string hostile = LabReport.BuildHtml(lab, grade, answers,
                "<script>alert(\"x\")</script>");
            SelfTest.Check(hostile.Contains("&lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt;")
                && !hostile.Contains("<script>"),
                "report: a hostile student name renders as text (the documented escaper)");

            LabTemplate infoOnly = new LabTemplate
            {
                Name = "Info only",
                Steps = { new LabStep { Kind = "instruction", Prompt = "Read." } }
            };
            LabGrade infoGrade = LabGrader.Grade(infoOnly,
                new LabAnswer[] { null });
            string infoHtml = LabReport.BuildHtml(infoOnly, infoGrade,
                new LabAnswer[] { null }, "S");
            SelfTest.Check(infoHtml.Contains("no graded steps")
                && infoHtml.Contains("LAB CARD"),
                "report: an instruction-only lab reads 'no graded steps' (no invented verdict)");

            bool misaligned = false;
            try { LabReport.BuildHtml(lab, grade, new LabAnswer[] { null }, "S"); }
            catch (ArgumentException) { misaligned = true; }
            SelfTest.Check(misaligned,
                "report: answers that do not align with the lab are refused");
            bool badChoice = false;
            try
            {
                LabReport.BuildHtml(lab, grade,
                    new LabAnswer[]
                    {
                        null, new LabAnswer { ChoiceIndex = 9 }, null, null, null
                    }, "S");
            }
            catch (ArgumentException) { badChoice = true; }
            SelfTest.Check(badChoice,
                "report: an answer picking a choice outside the offered ones is refused (never a guessed row)");
        }
    }

    // ====================================================================
    // ====================================================================
    // E4.5 (R148 + R148b): the Audio pack opens — IEC 61672-1 A/C
    // weighting + IEC 61260 base-10 octave (CPB) analysis. Goldens are
    // the Python mirror's output (computed BEFORE the code; the formula
    // itself was validated against the published octave table first):
    // A(1000)=0 exactly, A(100)=-19.1428, A(63)=-26.2198; the 1/1 band
    // set [20,20000] = 10 bands, first center 31.6228 with edges
    // [22.3872, 44.6684], the 1000-band [707.9458, 1412.5375]; the
    // three-tone fixture (63 Hz 1 Vrms + 1000 Hz 0.5 Vrms + 20 Hz
    // 0.25 Vrms @ 8192/8192): unweighted 1.0 / 0.5 with OOB 0.25,
    // A-weighted 63-band 0.048866, C 0.909854; edge ownership 707 Hz
    // -> the 501-band, 710 Hz -> the 1000-band.
    // R148b catch #40 (the machine run 1510/1): the engine's Re/Im are
    // the FULL N-bin transform — the first sweep read the conjugate
    // half as positive frequencies and doubled every tone (the fixture
    // total read sqrt(2.5625) = 1.6008, not 1.1180 — the ONLY number
    // that broke; every other sub-condition and the A/C checks passed
    // under the bug, which is why exactly one check failed). Now swept
    // one-sided; DC/Nyquist reported in OutOfBandRms Parseval-exact.
    // Pins: conservation 1.3125 (the bug read 2.625), DC mix 0.790569,
    // Nyquist 0.5 counted once.
    // ====================================================================

    internal static class AudioTests
    {
        public static void Run()
        {
            SelfTest.Section("Audio/weighting + octave (E4.5)");

            // ---- the weighting curves ------------------------------------
            SelfTest.Check(Math.Abs(AudioWeighting.AGainDb(1000.0)) < 1e-12
                && Near(AudioWeighting.AGainDb(100.0), -19.14277694408349)
                && Near(AudioWeighting.AGainDb(63.0), -26.21980117027921)
                && Near(AudioWeighting.AGainDb(31.5), -39.5249943259976)
                && Near(AudioWeighting.AGainDb(8000.0), -1.147126340590202),
                "weight A: 0 dB at 1 kHz exactly; -19.14 @ 100 Hz, -26.22 @ 63 Hz, -39.52 @ 31.5 Hz, -1.15 @ 8 kHz (the mirrored IEC pins)");
            SelfTest.Check(Math.Abs(AudioWeighting.CGainDb(1000.0)) < 1e-12
                && Near(AudioWeighting.CGainDb(63.0), -0.82056213527363964)
                && Near(AudioWeighting.CGainDb(100.0), -0.29963583893660378)
                && Near(AudioWeighting.CGainDb(31.5), -3.0304866424937087),
                "weight C: 0 dB at 1 kHz exactly; -0.82 @ 63 Hz, -0.30 @ 100 Hz, -3.03 @ 31.5 Hz");
            SelfTest.Check(AudioWeighting.GainDb(SoundWeighting.None, 5000.0) == 0.0
                && Near(AudioWeighting.GainDb(SoundWeighting.A, 63.0),
                    AudioWeighting.AGainDb(63.0)),
                "weight: the dispatcher \u2014 None is exactly 0 (Z-weighting), A matches AGainDb");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { AudioWeighting.AGainDb(0.0); },
                "weight: a non-positive frequency is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { AudioWeighting.GainDb((SoundWeighting)99, 1000.0); },
                "weight: an unknown weighting value is refused");

            // ---- the band sets ---------------------------------------------
            System.Collections.Generic.List<OctaveBand> bands11 =
                OctaveAnalysis.BuildBands(20.0, 20000.0, 1);
            SelfTest.Check(bands11.Count == 10
                && Near(bands11[0].CenterHz, 31.6227766016838)
                && Near(bands11[0].LowerHz, 22.3872113856834)
                && Near(bands11[0].UpperHz, 44.66835921509632)
                && bands11[5].CenterHz == 1000.0
                && Near(bands11[5].LowerHz, 707.9457843841378)
                && Near(bands11[5].UpperHz, 1412.537544622754),
                "octave: 10 x 1/1 bands in [20, 20000]; first 31.6228 [22.3872..44.6684]; the 1 kHz band [707.9458..1412.5375] (base-10, IEC 61260)");
            System.Collections.Generic.List<OctaveBand> bands13 =
                OctaveAnalysis.BuildBands(20.0, 20000.0, 3);
            SelfTest.Check(bands13.Count == 30
                && Near(bands13[0].CenterHz, 25.11886431509578)
                && Near(bands13[29].CenterHz, 19952.62314968881),
                "octave: 30 x 1/3 bands in [20, 20000] (25.1189 .. 19952.62)");

            // ---- the three-tone fixture --------------------------------------
            const int n = 8192;
            const double fs = 8192.0;
            var signal = new double[n];
            for (int i = 0; i < n; i++)
            {
                signal[i] = Math.Sqrt(2.0) * 1.0 * Math.Sin(2.0 * Math.PI * 63.0 * i / fs)
                    + Math.Sqrt(2.0) * 0.5 * Math.Sin(2.0 * Math.PI * 1000.0 * i / fs)
                    + Math.Sqrt(2.0) * 0.25 * Math.Sin(2.0 * Math.PI * 20.0 * i / fs);
            }
            OctaveResult flat = OctaveAnalysis.Analyze(signal, fs, 20.0, 20000.0, 1,
                SoundWeighting.None);
            SelfTest.Check(Near(flat.Bands[1].Rms, 1.000000000000005)
                && Near(flat.Bands[5].Rms, 0.4999999999999993)
                && flat.Bands[0].Rms < 1e-9 && flat.Bands[2].Rms < 1e-9
                && Near(flat.OutOfBandRms, 0.2499999999999997)
                && Near(flat.TotalInBandRms, 1.118033988749899),
                "octave: the 63 Hz tone lands 1.0 Vrms in its band, 1 kHz 0.5 Vrms; the 20 Hz tone is OUT OF BAND 0.25 Vrms (reported, never dropped)");
            OctaveResult aWeighted = OctaveAnalysis.Analyze(signal, fs, 20.0, 20000.0, 1,
                SoundWeighting.A);
            SelfTest.Check(Near(aWeighted.Bands[1].WeightedRms, 0.04886635452694665)
                && Near(aWeighted.Bands[5].WeightedRms, 0.4999999999999993)
                && aWeighted.Bands[1].WeightedRms < aWeighted.Bands[1].Rms,
                "octave A: the 63 Hz band attenuates to 0.048866 (A(63) = -26.22 dB); the 1 kHz band is untouched (A(1 kHz) = 0)");
            OctaveResult cWeighted = OctaveAnalysis.Analyze(signal, fs, 20.0, 20000.0, 1,
                SoundWeighting.C);
            SelfTest.Check(Near(cWeighted.Bands[1].WeightedRms, 0.90985438657490236),
                "octave C: the 63 Hz band reads 0.909854 (C(63) = -0.82 dB \u2014 the flat curve)");

            // ---- R148b (catch #40): the books balance ---------------------
            SelfTest.Check(Near(flat.TotalInBandRms * flat.TotalInBandRms
                    + flat.OutOfBandRms * flat.OutOfBandRms, 1.3125),
                "octave: the books balance — in-band RMS² + out-of-band RMS² = the capture's own RMS² (1.3125; the R148 sweep doubled the conjugate half and read 2.625)");
            var offsetSignal = new double[n];
            for (int i = 0; i < n; i++)
            {
                offsetSignal[i] = 0.75 + Math.Sqrt(2.0) * 0.25
                    * Math.Sin(2.0 * Math.PI * 20.0 * i / fs);
            }
            OctaveResult offsetResult = OctaveAnalysis.Analyze(offsetSignal, fs,
                20.0, 20000.0, 1, SoundWeighting.None);
            SelfTest.Check(Near(offsetResult.OutOfBandRms, 0.7905694150420949)
                && offsetResult.TotalInBandRms < 1e-9,
                "octave: a DC offset is not sound but is never dropped — 0.75 V DC + the 0.25 Vrms rumble both report in OutOfBandRms = 0.790569 (sqrt(0.75² + 0.25²))");
            var nyquistSignal = new double[n];
            for (int i = 0; i < n; i++)
            {
                nyquistSignal[i] = 0.5 * Math.Cos(Math.PI * i);
            }
            OctaveResult nyquistResult = OctaveAnalysis.Analyze(nyquistSignal, fs,
                20.0, 20000.0, 1, SoundWeighting.None);
            SelfTest.Check(Near(nyquistResult.OutOfBandRms, 0.5)
                && nyquistResult.TotalInBandRms < 1e-9,
                "octave: a Nyquist tone is out of band, counted once — 0.5 Vrms (the R148 sweep read it as a 4096 Hz in-band tone)");

            // ---- edge ownership ------------------------------------------------
            var low = new double[n];
            var high = new double[n];
            for (int i = 0; i < n; i++)
            {
                low[i] = Math.Sqrt(2.0) * 0.5 * Math.Sin(2.0 * Math.PI * 707.0 * i / fs);
                high[i] = Math.Sqrt(2.0) * 0.5 * Math.Sin(2.0 * Math.PI * 710.0 * i / fs);
            }
            OctaveResult lowResult = OctaveAnalysis.Analyze(low, fs, 20.0, 20000.0, 1,
                SoundWeighting.None);
            OctaveResult highResult = OctaveAnalysis.Analyze(high, fs, 20.0, 20000.0, 1,
                SoundWeighting.None);
            SelfTest.Check(Near(lowResult.Bands[4].Rms, 0.5) && lowResult.Bands[5].Rms < 1e-9
                && highResult.Bands[5].Rms > 0.4999 && highResult.Bands[4].Rms < 1e-9,
                "octave: the edge rule \u2014 707 Hz sits in the 501-band (below the 707.95 edge), 710 Hz in the 1 kHz band");

            // ---- refusals --------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { OctaveAnalysis.BuildBands(20.0, 20000.0, 2); },
                "octave: fraction 2 is refused (1 or 3 only)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { OctaveAnalysis.BuildBands(500.0, 100.0, 1); },
                "octave: an inverted range is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var bad = new double[1000];
                    OctaveAnalysis.Analyze(bad, 1000.0, 20.0, 20000.0, 1,
                        SoundWeighting.None);
                },
                "octave: a non-power-of-two capture is refused (the spectrum engine's rule)");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }


    // ====================================================================
    // D13 (R150): the Static I/O pack — the VIRTUAL GPIO bench (the
    // WaveForms pattern, our honest edition). Goldens are the Python
    // mirror's output, computed BEFORE the code (31 mirror sub-checks
    // green): 16 pins D0..D15; LED/Button/Toggle modes; virtual jumpers
    // (ONE source per input); the 2 Hz generator square (high at t=0,
    // low at 0.25, high at 0.5, low at 0.75 — high the first half
    // period); a mode change resets the pin and unplugs everything on
    // it; the mixed word 0x8109 (D0 = LSB); plain-language refusals.
    // ====================================================================

    internal static class StaticIoTests
    {
        public static void Run()
        {
            SelfTest.Section("Static I/O — the virtual GPIO bench (D13)");

            // ---- the fresh board ------------------------------------------
            var board = new StaticIoBoard();
            StaticIoSnapshot blank = board.Snapshot(0.0);
            SelfTest.Check(StaticIoBoard.PinCount == 16
                && blank.WordAll == 0
                && board.ModeOf(0) == StaticIoMode.Led
                && !board.IsOutput(0) && !board.IsOutput(15),
                "sio: a fresh board is 16 LED pins (the safe default — it reads, it does not drive); the blank word is 0x0000");

            // ---- modes ------------------------------------------------------
            board.SetMode(5, StaticIoMode.Toggle);
            SelfTest.Check(board.ModeOf(5) == StaticIoMode.Toggle && board.IsOutput(5),
                "sio: SetMode/ModeOf roundtrip; a Toggle pin is an output");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { board.SetMode(-1, StaticIoMode.Led); },
                "sio: a pin index below 0 is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { board.SetMode(16, StaticIoMode.Led); },
                "sio: a pin index past D15 is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { board.SetMode(0, (StaticIoMode)99); },
                "sio: an unknown mode value is refused");

            // ---- the button (momentary) ----------------------------------------
            board.SetMode(0, StaticIoMode.Button);
            board.Press(0);
            SelfTest.Check(board.Snapshot(0.0).WordAll == 0x0001,
                "sio: a Button pin drives 1 while pressed (word 0x0001)");
            board.Release(0);
            SelfTest.Check(board.Snapshot(0.0).WordAll == 0x0000,
                "sio: released, the button drives 0");

            // ---- the toggle (flip-flop) -----------------------------------------
            board.SetMode(5, StaticIoMode.Toggle);
            board.Flip(5);
            bool wentOn = board.Snapshot(0.0).WordAll == 0x0020;
            board.Flip(5);
            bool wentOff = board.Snapshot(0.0).WordAll == 0x0000;
            board.SetToggle(5, true);
            SelfTest.Check(wentOn && wentOff && board.Snapshot(0.0).WordAll == 0x0020,
                "sio: a Toggle pin flips 0 -> 1 -> 0 and latches via SetToggle");

            // ---- driving the wrong pin is a plain-language refusal ---------------
            SelfTest.CheckThrows<InvalidOperationException>(
                delegate { board.Press(9); },
                "sio: pressing an LED (input) pin is refused");
            SelfTest.CheckThrows<InvalidOperationException>(
                delegate { board.Flip(0); },
                "sio: flipping a Button pin is refused");
            SelfTest.CheckThrows<InvalidOperationException>(
                delegate { board.SetToggle(0, true); },
                "sio: latching a Button pin is refused (a button is momentary)");

            // ---- a mode change resets the pin --------------------------------------
            board.SetMode(5, StaticIoMode.Led);
            SelfTest.Check(board.Snapshot(0.0).WordAll == 0x0000,
                "sio: changing a pin's mode resets its driven state (a fresh pin)");

            // ---- the virtual jumpers -------------------------------------------------
            var wired = new StaticIoBoard();
            wired.SetMode(1, StaticIoMode.Toggle);
            wired.AddWire(1, 9);
            wired.Flip(1);
            StaticIoSnapshot jump = wired.Snapshot(0.0);
            SelfTest.Check(jump.Level[1] && jump.Level[9] && jump.WordAll == 0x0202,
                "sio: a jumper makes the LED follow its driver (word 0x0202 — bits 1 and 9)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { wired.AddWire(9, 10); },
                "sio: a wire cannot START at an LED pin");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { wired.AddWire(1, 1); },
                "sio: a wire cannot END at an output pin");
            wired.SetMode(2, StaticIoMode.Button);
            SelfTest.CheckThrows<ArgumentException>(
                delegate { wired.AddWire(2, 9); },
                "sio: a second wire onto one input is refused — one source per input");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { wired.AddWire(-1, 9); },
                "sio: a wire with an out-of-range pin is refused");
            SelfTest.Check(wired.RemoveWire(9) && !wired.RemoveWire(9)
                && !wired.Snapshot(0.0).Level[9],
                "sio: RemoveWire is true once, then false; the freed LED reads 0");

            // ---- the generator --------------------------------------------------------
            var gen = new StaticIoBoard();
            gen.SetMode(10, StaticIoMode.Led);
            gen.AttachGenerator(10, 2.0);
            SelfTest.Check(gen.Snapshot(0.0).Level[10]
                && !gen.Snapshot(0.25).Level[10]
                && gen.Snapshot(0.5).Level[10]
                && !gen.Snapshot(0.75).Level[10],
                "sio: the 2 Hz generator square — high at t=0, low at 0.25, high at 0.5, low at 0.75");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { gen.AttachGenerator(11, 0.0); },
                "sio: a zero frequency is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { gen.AttachGenerator(11, double.NaN); },
                "sio: a NaN frequency is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { gen.AttachGenerator(16, 1.0); },
                "sio: an out-of-range generator pin is refused");
            gen.SetMode(3, StaticIoMode.Toggle);
            SelfTest.CheckThrows<ArgumentException>(
                delegate { gen.AttachGenerator(3, 1.0); },
                "sio: the generator feeds LEDs, not output pins");

            // ---- one source per input ----------------------------------------------------
            var one = new StaticIoBoard();
            one.SetMode(1, StaticIoMode.Button);
            one.AddWire(1, 9);
            SelfTest.CheckThrows<ArgumentException>(
                delegate { one.AttachGenerator(9, 1.0); },
                "sio: a generator onto a WIRED input is refused (no bus contention)");
            var two = new StaticIoBoard();
            two.SetMode(10, StaticIoMode.Led);
            two.AttachGenerator(10, 1.0);
            two.SetMode(1, StaticIoMode.Button);
            SelfTest.CheckThrows<ArgumentException>(
                delegate { two.AddWire(1, 10); },
                "sio: a wire onto a GENERATOR-fed input is refused");

            // ---- re-tune and detach -------------------------------------------------------
            gen.AttachGenerator(10, 5.0);
            SelfTest.Check(!gen.Snapshot(0.1).Level[10],
                "sio: re-attaching re-tunes (5 Hz reads low at t=0.1 where 2 Hz read high)");
            SelfTest.Check(gen.DetachGenerator(10) && !gen.DetachGenerator(10)
                && !gen.Snapshot(0.0).Level[10],
                "sio: DetachGenerator is true once, then false; the freed pin reads 0");

            // ---- a mode change unplugs everything on the pin -------------------------------
            var rewire = new StaticIoBoard();
            rewire.SetMode(1, StaticIoMode.Toggle);
            rewire.AddWire(1, 9);
            rewire.Flip(1);
            rewire.SetMode(10, StaticIoMode.Led);
            rewire.AttachGenerator(10, 2.0);
            rewire.SetMode(1, StaticIoMode.Led);
            rewire.SetMode(10, StaticIoMode.Button);
            StaticIoSnapshot unplugged = rewire.Snapshot(0.0);
            SelfTest.Check(!unplugged.Level[9] && !unplugged.Level[10]
                && unplugged.WordAll == 0x0000,
                "sio: changing a pin's mode unplugs its wire AND its generator (pull the wire before rewiring)");

            // ---- the word --------------------------------------------------------------------
            var bits = new StaticIoBoard();
            bits.SetMode(0, StaticIoMode.Toggle);
            bits.SetMode(3, StaticIoMode.Toggle);
            bits.SetMode(15, StaticIoMode.Toggle);
            bits.SetMode(8, StaticIoMode.Led);
            bits.AddWire(0, 8);
            bits.Flip(0);
            bits.Flip(3);
            bits.Flip(15);
            StaticIoSnapshot mixed = bits.Snapshot(0.7);
            SelfTest.Check(mixed.WordAll == 0x8109 && mixed.Level[8],
                "sio: the word packs all 16 levels, D0 = LSB — toggles at 0/3/15 with the jumper 0 -> 8 read 0x8109");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { bits.Snapshot(-0.1); },
                "sio: a negative snapshot time is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { bits.Snapshot(double.NaN); },
                "sio: a NaN snapshot time is refused");
        }
    }


    // ====================================================================
    // R152 (Epoch 4.7 opener): the WAVEFORM RULES engine — the ONE engine
    // behind the scope's advanced triggers, the LA's pulse-width trigger
    // and waveform Search & Mark (competitors ship three features; one
    // engine here). Goldens are the Python mirror's output, computed
    // BEFORE the code (the mirror caught my own fixture arithmetic: the
    // square's period is 100 samples, not 200 — the first expected-index
    // list was wrong by hand, right by machine). The pins: square5
    // (1 kHz-class, fs 100 kS/s) -> 9 rising @ 100..900, 10 falling;
    // the 50 us glitch inside 8 clean pulses; timeout @ 1100; runt @ 250;
    // hysteresis kills +-50 mV chatter (49 false edges -> 0).
    // ====================================================================

    internal static class WaveformRulesTests
    {
        public static void Run()
        {
            SelfTest.Section("Waveform rules — the trigger & search engine (E4.7)");

            const double fs = 100000.0;
            double[] square = new double[1000];
            for (int i = 0; i < square.Length; i++)
            {
                square[i] = (i % 100) < 50 ? 1.0 : -1.0;
            }
            double[] glitched = (double[])square.Clone();
            for (int i = 305; i < 350; i++) glitched[i] = -1.0;
            double[] flatTail = new double[1500];
            Array.Copy(square, flatTail, square.Length);
            for (int i = 1000; i < flatTail.Length; i++) flatTail[i] = 1.0;
            double[] runts = new double[400];
            for (int i = 0; i < runts.Length; i++) runts[i] = -1.0;
            for (int i = 50; i < 150; i++) runts[i] = 1.5;
            for (int i = 250; i < 300; i++) runts[i] = 0.5;
            double[] chatter = new double[100];
            for (int i = 0; i < chatter.Length; i++)
            {
                chatter[i] = (i % 2 == 0) ? 0.05 : -0.05;
            }
            double[] lowDip = new double[200];
            for (int i = 0; i < lowDip.Length; i++) lowDip[i] = 1.0;
            for (int i = 60; i < 66; i++) lowDip[i] = -1.0;

            // ---- edges -------------------------------------------------
            var edge = new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Rising = true };
            SelfTest.Check(Indices(WaveformRules.FindAll(square, fs, edge, 0, 999),
                100, 200, 300, 400, 500, 600, 700, 800, 900),
                "wr edge: 9 rising crossings at 100, 200, .. 900 (period 100 samples; the gate is inclusive and x[0] seeds the state)");
            SelfTest.Check(Indices(WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Rising = false }, 0, 999),
                50, 150, 250, 350, 450, 550, 650, 750, 850, 950),
                "wr edge: 10 falling crossings at 50, 150, .. 950");

            // ---- width / glitch ---------------------------------------------
            var inside = new WaveformRule
            {
                Kind = WaveformRuleKind.Width, Level = 0.0,
                MinSeconds = 0.0004, MaxSeconds = 0.0006,
                Polarity = WaveformPolarity.Positive, Mode = WaveformWidthMode.Inside
            };
            SelfTest.Check(Indices(WaveformRules.FindAll(glitched, fs, inside, 0, 999),
                100, 200, 400, 500, 600, 700, 800, 900),
                "wr width: 8 clean 0.5 ms pulses inside 0.4..0.6 ms (the 50 us glitch at 300 excluded)");
            SelfTest.Check(Indices(WaveformRules.FindAll(glitched, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Glitch, Level = 0.0, MaxSeconds = 0.0001 }, 0, 999),
                300),
                "wr glitch: exactly the 50 us narrow pulse at 300 (limit 100 us)");
            SelfTest.Check(Indices(WaveformRules.FindAll(lowDip, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Glitch, Level = 0.0, MaxSeconds = 0.0001 }, 0, 199),
                60),
                "wr glitch: polarity-free — a 60 us LOW dip at 60 is caught too");
            SelfTest.Check(Indices(WaveformRules.FindAll(glitched, fs,
                    new WaveformRule
                    {
                        Kind = WaveformRuleKind.Width, Level = 0.0,
                        MinSeconds = 0.0004, MaxSeconds = 0.0006,
                        Polarity = WaveformPolarity.Positive, Mode = WaveformWidthMode.Outside
                    }, 0, 999),
                300),
                "wr width: Outside the bounds = only the glitch");
            SelfTest.Check(Indices(WaveformRules.FindAll(square, fs,
                    new WaveformRule
                    {
                        Kind = WaveformRuleKind.Width, Level = 0.0,
                        MinSeconds = 0.0004, MaxSeconds = 0.0006,
                        Polarity = WaveformPolarity.Negative, Mode = WaveformWidthMode.Inside
                    }, 0, 999),
                50, 150, 250, 350, 450, 550, 650, 750, 850),
                "wr width: 9 complete low pulses (the last, cut by the gate, is NOT judged — never a guess)");

            // ---- timeout -----------------------------------------------------
            SelfTest.Check(Indices(WaveformRules.FindAll(flatTail, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Timeout, Level = 0.0, MinSeconds = 0.001 }, 0, 1499),
                1100),
                "wr timeout: the flat tail after the last crossing (1000) trips at 1000 + 1 ms = 1100");

            // ---- runt -----------------------------------------------------------
            SelfTest.Check(Indices(WaveformRules.FindAll(runts, fs,
                    new WaveformRule
                    {
                        Kind = WaveformRuleKind.Runt, LowLevel = 0.0, HighLevel = 1.0,
                        Polarity = WaveformPolarity.Positive
                    }, 0, 399),
                250),
                "wr runt: the 0.5 V pulse at 250 crossed Low but never High; the clean 1.5 V pulse is never flagged");
            SelfTest.Check(WaveformRules.FindAll(runts, fs,
                    new WaveformRule
                    {
                        Kind = WaveformRuleKind.Runt, LowLevel = 0.0, HighLevel = 1.0,
                        Polarity = WaveformPolarity.Negative
                    }, 0, 399).Count == 0,
                "wr runt: negative polarity finds nothing (no dip stays above Low)");

            // ---- nth edge + arming ---------------------------------------------
            SelfTest.Check(Indices(WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.NthEdge, Level = 0.0, NthEdge = 3, Rising = true }, 0, 999), 300)
                && Indices(WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.NthEdge, Level = 0.0, NthEdge = 1, Rising = true }, 0, 999), 100),
                "wr nth edge: n=3 -> the third rising at 300; n=1 -> the first at 100");
            WaveformMatch armed = WaveformRules.FindFirst(square, fs, edge, 350, 999);
            SelfTest.Check(armed != null && armed.SampleIndex == 400
                && Near(armed.TimeSeconds, 400 / fs),
                "wr arming: FindFirst from 350 lands on the next rising at 400 (the trigger primitive)");

            // ---- hysteresis + the honest cap --------------------------------------
            SelfTest.Check(WaveformRules.FindAll(chatter, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Hysteresis = 0.0, Rising = true }, 0, 99).Count == 49
                && WaveformRules.FindAll(chatter, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Hysteresis = 0.1, Rising = true }, 0, 99).Count == 0,
                "wr hysteresis: +-50 mV chatter at the level gives 49 false edges at H=0 and ZERO at H=100 mV (the Schmitt rule)");
            double[] longChatter = new double[20000];
            for (int i = 0; i < longChatter.Length; i++)
            {
                longChatter[i] = (i % 2 == 0) ? 0.05 : -0.05;
            }
            SelfTest.Check(WaveformRules.FindAll(longChatter, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Rising = true }, 0, longChatter.Length - 1).Count
                == WaveformRules.MaxMatches,
                "wr cap: FindAll honestly caps at 4096 matches (the WaveformMask memory convention) while FindFirst ignores the cap");

            // ---- refusals ------------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Width, MinSeconds = 0.001, MaxSeconds = 0.0005 }, 0, 999); },
                "wr refusal: width min > max");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Glitch, MaxSeconds = 0.0 }, 0, 999); },
                "wr refusal: a glitch limit <= 0");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Timeout, MinSeconds = 0.0 }, 0, 999); },
                "wr refusal: a timeout <= 0");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Runt, LowLevel = 1.0, HighLevel = 1.0 }, 0, 999); },
                "wr refusal: runt thresholds must satisfy low < high");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.NthEdge, NthEdge = 0 }, 0, 999); },
                "wr refusal: nth edge n < 1");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { WaveformRules.FindAll(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Edge, Level = double.NaN }, 0, 999); },
                "wr refusal: a NaN level");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { WaveformRules.FindAll(square, fs, edge, 500, 100); },
                "wr refusal: an inverted gate");
        }

        private static bool Indices(System.Collections.Generic.List<WaveformMatch> matches,
            params int[] expected)
        {
            if (matches == null || matches.Count != expected.Length) return false;
            for (int i = 0; i < expected.Length; i++)
            {
                if (matches[i].SampleIndex != expected[i]) return false;
            }
            return true;
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }


    // ====================================================================
    // E4.7 (R153): the SCOPE ADOPTION tests. Goldens are the Python
    // mirror's output, computed BEFORE the code (mirror_r153.py - the
    // mirror caught two of my own fixture mistakes first: the zone times
    // were written in microseconds while the fixture pulses are 500 us
    // wide, and the array-side pulse pairing). The anchor contract under
    // test: a STREAM trigger fires at the sample that COMPLETES the
    // condition; the search engine anchors at the pulse START.
    // ====================================================================

    internal static class ScopeTriggerTests
    {
        public static void Run()
        {
            SelfTest.Section("Scope triggers - rule streams, the combo & zones (E4.7)");

            const double fs = 100000.0;
            double[] square = new double[1000];
            for (int i = 0; i < square.Length; i++)
            {
                square[i] = (i % 100) < 50 ? 1.0 : -1.0;
            }
            double[] glitched = (double[])square.Clone();
            for (int i = 305; i < 350; i++) glitched[i] = -1.0;
            double[] flatTail = new double[1500];
            Array.Copy(square, flatTail, square.Length);
            for (int i = 1000; i < flatTail.Length; i++) flatTail[i] = 1.0;
            double[] runts = new double[400];
            for (int i = 0; i < runts.Length; i++) runts[i] = -1.0;
            for (int i = 50; i < 150; i++) runts[i] = 1.5;
            for (int i = 250; i < 300; i++) runts[i] = 0.5;
            double[] chatter = new double[100];
            for (int i = 0; i < chatter.Length; i++)
            {
                chatter[i] = (i % 2 == 0) ? 0.05 : -0.05;
            }
            double[] lowDip = new double[200];
            for (int i = 0; i < lowDip.Length; i++) lowDip[i] = 1.0;
            for (int i = 60; i < 66; i++) lowDip[i] = -1.0;
            // ten 100-sample pulses; even pulses 1.5 V, odd pulses 0.5 V
            double[] heights = new double[1000];
            for (int i = 0; i < heights.Length; i++) heights[i] = -1.0;
            for (int p = 0; p < 10; p++)
            {
                double h = (p % 2 == 0) ? 1.5 : 0.5;
                for (int i = p * 100; i < p * 100 + 50; i++) heights[i] = h;
            }

            var edge = new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Rising = true };

            // ---- the rule stream: every family as a live trigger -----------
            SelfTest.Check(Indices(RunStream(square, fs, edge),
                100, 200, 300, 400, 500, 600, 700, 800, 900),
                "rs edge: 9 rising fires at 100..900 (stream parity with the R152 engine)");
            SelfTest.Check(RunStream(chatter, fs, edge).Count == 49
                && RunStream(chatter, fs, new WaveformRule
                {
                    Kind = WaveformRuleKind.Edge, Level = 0.0, Hysteresis = 0.1, Rising = true
                }).Count == 0,
                "rs hysteresis parity: +-50 mV chatter = 49 fires at H=0, ZERO at H=100 mV");
            SelfTest.Check(Indices(RunStream(glitched, fs, new WaveformRule
                {
                    Kind = WaveformRuleKind.Width, Level = 0.0,
                    MinSeconds = 0.0004, MaxSeconds = 0.0006,
                    Polarity = WaveformPolarity.Positive, Mode = WaveformWidthMode.Inside
                }), 150, 250, 450, 550, 650, 750, 850, 950),
                "rs width: fires at the CLOSING samples of the 8 clean 0.5 ms pulses (the stream anchor; the search engine anchors at the pulse start - both documented)");
            SelfTest.Check(Indices(RunStream(glitched, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Glitch, Level = 0.0, MaxSeconds = 0.0001 }), 305)
                && Indices(RunStream(lowDip, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Glitch, Level = 0.0, MaxSeconds = 0.0001 }), 66),
                "rs glitch: the 50 us pulse completes at 305; the polarity-free low dip at 66");
            SelfTest.Check(Indices(RunStream(flatTail, fs,
                    new WaveformRule { Kind = WaveformRuleKind.Timeout, Level = 0.0, MinSeconds = 0.001 }), 1100),
                "rs timeout: the flat tail completes at 1100 - the exact point the R152 search pinned");
            SelfTest.Check(Indices(RunStream(runts, fs, new WaveformRule
                {
                    Kind = WaveformRuleKind.Runt, LowLevel = 0.0, HighLevel = 1.0,
                    Polarity = WaveformPolarity.Positive
                }), 300)
                && RunStream(runts, fs, new WaveformRule
                {
                    Kind = WaveformRuleKind.Runt, LowLevel = 0.0, HighLevel = 1.0,
                    Polarity = WaveformPolarity.Negative
                }).Count == 0,
                "rs runt: fires at the closing fall 300 (the clean pulse never fires); negative finds nothing");
            SelfTest.Check(Indices(RunStream(square, fs,
                    new WaveformRule { Kind = WaveformRuleKind.NthEdge, Level = 0.0, NthEdge = 3, Rising = true }),
                300, 600, 900),
                "rs nth-edge n=3: re-fires at every 3rd rising -> 300, 600, 900 (a live trigger re-arms forever; the search view takes just the Nth)");
            SelfTest.Check(Indices(RunStream(square, fs, edge, 0.0015),
                100, 300, 500, 700, 900),
                "rs holdoff: 1.5 ms on a 1 ms-period square skips every other edge (suppressed candidates are LOST, never queued)");
            SelfTest.Check(SameFires(RunStream(square, fs, edge, 0.0015, 1),
                    RunStream(square, fs, edge, 0.0015, 7),
                    RunStream(square, fs, edge, 0.0015, 100),
                    RunStream(square, fs, edge, 0.0015))
                && Indices(RunStream(glitched, fs, new WaveformRule
                {
                    Kind = WaveformRuleKind.Width, Level = 0.0,
                    MinSeconds = 0.0004, MaxSeconds = 0.0006,
                    Polarity = WaveformPolarity.Positive, Mode = WaveformWidthMode.Inside
                }, 0.0, 13), 150, 250, 450, 550, 650, 750, 850, 950),
                "rs chunk invariance: chunks 1/7/100/whole give the same fires (edge+holdoff AND width) - the state never sees chunk boundaries");

            // ---- the sequence: A then B over any two triggers ---------------
            var armGlitch = new WaveformRule { Kind = WaveformRuleKind.Glitch, Level = 0.0, MaxSeconds = 0.0001 };
            var fireNextRising = new WaveformRule { Kind = WaveformRuleKind.NthEdge, Level = 0.0, NthEdge = 1, Rising = true };
            SelfTest.Check(Indices(RunSequence(glitched, armGlitch, fireNextRising, 0.001, 0.0), 400),
                "seq A-then-B: arm on the glitch (completes at 305), B = the next rising inside 1 ms -> fire at 400");
            SelfTest.Check(Indices(RunSequence(glitched, armGlitch, fireNextRising, 0.00095, 0.0), 400)
                && RunSequence(glitched, armGlitch, fireNextRising, 0.00094, 0.0).Count == 0,
                "seq window edges: 0.95 ms (deadline exactly 400) still fires - the window is INCLUSIVE; 0.94 ms (deadline 399) expires empty");
            SelfTest.Check(Indices(RunSequence(square, edge,
                    new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Rising = false },
                    double.PositiveInfinity, 0.0025),
                150, 450, 750),
                "seq holdoff: arm=rising fire=falling, no window, holdoff 2.5 ms -> 150, 450, 750 (the sequencer skips real candidates while busy)");

            // ---- zone-qualified triggering from the mask vocabulary ---------
            var hiZone = new MaskSegment { StartSeconds = 0.0, EndSeconds = 0.00004, MinValue = 1.0, MaxValue = 2.0 };
            SelfTest.Check(!ZoneTrigger.Qualifies(heights, fs, Zones(hiZone), ZoneCondition.MustEnter, 100, 0, 999)
                && ZoneTrigger.Qualifies(heights, fs, Zones(hiZone), ZoneCondition.MustEnter, 200, 0, 999),
                "zone MustEnter: candidate 100 (a 0.5 V pulse) fails, 200 (1.5 V) passes - the segment the user drew for the mask IS the zone");
            SelfTest.Check(ZoneTrigger.FindFirst(heights, fs, edge, Zones(hiZone),
                    ZoneCondition.MustEnter, 0, 999).SampleIndex == 200
                && ZoneTrigger.FindFirst(heights, fs, edge, Zones(hiZone),
                    ZoneCondition.MustNotEnter, 0, 999).SampleIndex == 100,
                "zone FindFirst: MustEnter lands on the first tall pulse 200; MustNotEnter on the first short one 100");
            var loZone = new MaskSegment { StartSeconds = 0.0005, EndSeconds = 0.0009, MinValue = -1.5, MaxValue = -0.5 };
            var neverZone = new MaskSegment { StartSeconds = 0.0, EndSeconds = 0.00004, MinValue = -0.2, MaxValue = 0.2 };
            SelfTest.Check(ZoneTrigger.FindFirst(heights, fs, edge, Zones(hiZone, loZone),
                    ZoneCondition.MustEnter, 0, 999).SampleIndex == 200
                && ZoneTrigger.FindFirst(heights, fs, edge, Zones(hiZone, neverZone),
                    ZoneCondition.MustEnter, 0, 999) == null,
                "zone AND: hi+lo -> 200 (both entered); an unsatisfiable second zone -> no candidate (every zone must qualify)");
            var wideZone = new MaskSegment { StartSeconds = 0.0, EndSeconds = 0.0015, MinValue = 1.0, MaxValue = 2.0 };
            SelfTest.Check(ZoneTrigger.FindFirst(heights, fs, edge, Zones(wideZone),
                    ZoneCondition.MustNotEnter, 0, 999).SampleIndex == 900,
                "zone clipped by the gate: candidate 900's 150-sample window is cut at 999 and judged on the VISIBLE part - MustNotEnter finds 900");

            // ---- refusals -----------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new WaveformRuleStream(edge, 0.0, 0.0); },
                "rs refusal: the sample rate must be > 0");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { new WaveformRuleStream(edge, fs, -0.001); },
                "rs refusal: a negative holdoff");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { new WaveformRuleStream(null, fs, 0.0); },
                "rs refusal: a null rule");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    new WaveformRuleStream(new WaveformRule
                    {
                        Kind = WaveformRuleKind.Width,
                        MinSeconds = 0.001, MaxSeconds = 0.0005
                    }, fs, 0.0);
                },
                "rs refusal: width min > max (the R152 rule contract holds on the stream path too)");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate
                {
                    new SequenceTrigger(null, new WaveformRuleStream(edge, fs, 0.0),
                        0.001, fs, 0.0);
                },
                "seq refusal: a null arm trigger");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    new SequenceTrigger(new WaveformRuleStream(edge, fs, 0.0),
                        new WaveformRuleStream(edge, fs, 0.0), -0.001, fs, 0.0);
                },
                "seq refusal: a negative window");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { ZoneTrigger.Qualifies(heights, fs, new List<MaskSegment>(), ZoneCondition.MustEnter, 200, 0, 999); },
                "zone refusal: an empty zone list");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { ZoneTrigger.Qualifies(heights, fs, Zones(hiZone), ZoneCondition.MustEnter, 2000, 0, 999); },
                "zone refusal: a candidate outside the gate");
        }

        // ---- helpers ---------------------------------------------------------

        private static List<long> RunStream(double[] x, double fs, WaveformRule rule)
        {
            return RunStream(x, fs, rule, 0.0, 0);
        }

        private static List<long> RunStream(double[] x, double fs, WaveformRule rule,
            double holdoffSeconds)
        {
            return RunStream(x, fs, rule, holdoffSeconds, 0);
        }

        private static List<long> RunStream(double[] x, double fs, WaveformRule rule,
            double holdoffSeconds, int chunk)
        {
            var stream = new WaveformRuleStream(rule, fs, holdoffSeconds);
            var fires = new List<long>();
            int step = chunk > 0 ? chunk : x.Length;
            for (int start = 0; start < x.Length; start += step)
            {
                int end = Math.Min(start + step, x.Length);
                for (int k = start; k < end; k++)
                {
                    long fire = stream.Feed(k, x[k]);
                    if (fire >= 0) fires.Add(fire);
                }
            }
            return fires;
        }

        private static List<long> RunSequence(double[] x, WaveformRule arm,
            WaveformRule fire, double windowSeconds, double holdoffSeconds)
        {
            var sequence = new SequenceTrigger(
                new WaveformRuleStream(arm, 100000.0, 0.0),
                new WaveformRuleStream(fire, 100000.0, 0.0),
                windowSeconds, 100000.0, holdoffSeconds);
            var fires = new List<long>();
            for (int k = 0; k < x.Length; k++)
            {
                long hit = sequence.Feed(k, x[k]);
                if (hit >= 0) fires.Add(hit);
            }
            return fires;
        }

        private static List<MaskSegment> Zones(params MaskSegment[] segments)
        {
            return new List<MaskSegment>(segments);
        }

        private static bool Indices(List<long> fires, params int[] expected)
        {
            if (fires == null || fires.Count != expected.Length) return false;
            for (int i = 0; i < expected.Length; i++)
            {
                if (fires[i] != expected[i]) return false;
            }
            return true;
        }

        private static bool SameFires(params List<long>[] lists)
        {
            for (int l = 1; l < lists.Length; l++)
            {
                if (lists[l].Count != lists[0].Count) return false;
                for (int i = 0; i < lists[0].Count; i++)
                {
                    if (lists[l][i] != lists[0][i]) return false;
                }
            }
            return true;
        }
    }

    // ====================================================================
    // E4.7 (R153): SEARCH & MARK - rule hits as events on the EventDatabase
    // timeline. The goldens are the Python mirror's output (computed
    // BEFORE the code): one glitch mark at 3 ms, nine edge marks, the
    // 4096 cap on a 20 000-sample chatter capture, and Clear removing
    // ONLY the marks while the decode event survives.
    // ====================================================================

    internal static class SearchAndMarkTests
    {
        public static void Run()
        {
            SelfTest.Section("Search & Mark - rule hits land on the event timeline (E4.7)");

            const double fs = 100000.0;
            var capture = new UnifiedCapture();
            double[] glitched = new double[1000];
            for (int i = 0; i < glitched.Length; i++)
            {
                glitched[i] = (i % 100) < 50 ? 1.0 : -1.0;
            }
            for (int i = 305; i < 350; i++) glitched[i] = -1.0;
            double[] lowDip = new double[200];
            for (int i = 0; i < lowDip.Length; i++) lowDip[i] = 1.0;
            for (int i = 60; i < 66; i++) lowDip[i] = -1.0;
            capture.Analog.Add(new AnalogChannel { Name = "CH1", Samples = glitched, SampleRateHz = fs });
            capture.Analog.Add(new AnalogChannel { Name = "CH2", Samples = lowDip, SampleRateHz = fs });

            List<CaptureEvent> marks = SearchAndMark.Run(capture, 0,
                new WaveformRule { Kind = WaveformRuleKind.Glitch, Level = 0.0, MaxSeconds = 0.0001 },
                "glitch <= 100 us");
            SelfTest.Check(marks.Count == 1 && Near(marks[0].TimeSeconds, 0.003)
                && marks[0].Kind == SearchAndMark.EventKind
                && marks[0].Source == SearchAndMark.EventSource
                && marks[0].Channel == 0
                && marks[0].Label == "glitch <= 100 us",
                "mark run: one glitch mark at t=3 ms, kind search, source rules, channel 0");
            EventDatabase db = new EventDatabase(capture);
            SelfTest.Check(db.CountOfKind(SearchAndMark.EventKind) == 1
                && db.Search("glitch").Count == 1
                && db.Nearest(0.00305) == marks[0],
                "mark timeline: the EventDatabase indexes the marks - Search finds them, Nearest(3.05 ms) lands on the mark (the click-to-zoom primitive)");

            List<CaptureEvent> edges = SearchAndMark.Run(capture, 0,
                new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Rising = true }, null);
            bool sorted = true;
            for (int i = 1; i < capture.Events.Count; i++)
            {
                if (capture.Events[i].TimeSeconds < capture.Events[i - 1].TimeSeconds)
                {
                    sorted = false;
                }
            }
            SelfTest.Check(edges.Count == 9
                && edges[0].Label == SearchAndMark.DefaultLabel
                && sorted,
                "mark run 2: 9 rising-edge marks (t=1..9 ms), the default label applied, the event list stays time-sorted");

            capture.AddEvent(0.002, "decode", "uart", "frame");
            EventDatabase mixed = new EventDatabase(capture);
            SelfTest.Check(mixed.CountOfKind(SearchAndMark.EventKind) == 10
                && mixed.CountOfKind("decode") == 1
                && SearchAndMark.Clear(capture) == 10
                && new EventDatabase(capture).CountOfKind(SearchAndMark.EventKind) == 0
                && new EventDatabase(capture).CountOfKind("decode") == 1,
                "mark coexistence: 10 marks + 1 decode event; Clear removes ONLY the marks (the decode event survives)");

            double[] chatter = new double[20000];
            for (int i = 0; i < chatter.Length; i++)
            {
                chatter[i] = (i % 2 == 0) ? 0.05 : -0.05;
            }
            var big = new UnifiedCapture();
            big.Analog.Add(new AnalogChannel { Name = "CH1", Samples = chatter, SampleRateHz = fs });
            SelfTest.Check(SearchAndMark.Run(big, 0,
                    new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Rising = true },
                    "chatter").Count == WaveformRules.MaxMatches,
                "mark cap honesty: 20 000 samples of +-50 mV chatter yield exactly 4096 marks (the FindAll memory convention)");

            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate
                {
                    SearchAndMark.Run(big, 5,
                        new WaveformRule { Kind = WaveformRuleKind.Edge }, "x");
                },
                "mark refusal: a channel index out of range");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { SearchAndMark.Run(big, 0, null, "x"); },
                "mark refusal: a null rule");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }


    // ====================================================================
    // E4.7 (R154): the LA ADOPTION tests. Goldens are the Python mirror's
    // output, computed BEFORE the code (mirror_r154.py - green on its
    // first run this time; the only contract change after the fact was
    // the ABSOLUTE match-index decision, applied to both sides). The
    // cross-engine pin below is the round's thesis: LogicAnalyzer.Edges
    // (6.1) and the waveform-rules engine on the lane view produce the
    // SAME crossings - trigger and statistics share one truth.
    // ====================================================================

    internal static class LaneRulesTests
    {
        public static void Run()
        {
            SelfTest.Section("LA adoption - lane rules + measurements (E4.7)");

            const double fs = 100000.0;
            const int lanes = 16;
            uint[] squareWords = WordStream();
            uint[] glitchWords = GlitchStream();
            uint[] timeoutWords = TimeoutStream();
            uint[] irregularWords = IrregularStream();

            // ---- the adapter --------------------------------------------------
            double[] lane3 = LaneRules.Extract(squareWords, lanes, 3, 0, 999);
            bool extractClean = lane3.Length == 1000
                && lane3[0] == 1.0 && lane3[50] == 0.0 && lane3[100] == 1.0;
            foreach (double v in lane3)
            {
                if (v != 0.0 && v != 1.0) extractClean = false;
            }
            double[] laneDead = LaneRules.Extract(squareWords, lanes, 1, 0, 999);
            double[] laneHigh = LaneRules.Extract(squareWords, lanes, 0, 0, 999);
            foreach (double v in laneDead) { if (v != 0.0) extractClean = false; }
            foreach (double v in laneHigh) { if (v != 1.0) extractClean = false; }
            SelfTest.Check(extractClean,
                "lane extract: lane 3 is the 0/1 square (1 at 0, 0 at 50, 1 at 100); other bits never leak (lane 1 all low, lane 0 all high)");
            double[] gated = LaneRules.Extract(squareWords, lanes, 3, 100, 199);
            SelfTest.Check(gated.Length == 100 && gated[0] == 1.0 && gated[50] == 0.0,
                "lane extract: the gate is honored (100..199 -> 100 samples, 1 at 100, 0 at 150)");

            // ---- the engine on lanes ------------------------------------------
            SelfTest.Check(Indices(LaneRules.FindAll(squareWords, lanes, fs, 3,
                    new WaveformRule
                    {
                        Kind = WaveformRuleKind.Width, Level = 0.5,
                        MinSeconds = 0.0004, MaxSeconds = 0.0006,
                        Polarity = WaveformPolarity.Positive, Mode = WaveformWidthMode.Inside
                    }, 0, 999), 100, 200, 300, 400, 500, 600, 700, 800, 900),
                "lane width trigger: the 9 clean 0.5 ms high pulses (one engine, three instruments)");
            SelfTest.Check(Indices(LaneRules.FindAll(glitchWords, lanes, fs, 7,
                    new WaveformRule { Kind = WaveformRuleKind.Glitch, Level = 0.5, MaxSeconds = 0.0001 },
                    0, 1499), 200),
                "lane glitch trigger: only the 3-sample pulse at 200 (30 us <= 100 us); the normal 50-sample pulse is not a glitch");
            SelfTest.Check(Indices(LaneRules.FindAll(timeoutWords, lanes, fs, 2,
                    new WaveformRule { Kind = WaveformRuleKind.Timeout, Level = 0.5, MinSeconds = 0.006 },
                    0, 1499), 1150),
                "lane timeout trigger: the quiet tail after the last crossing (550) trips at 550 + 600 = 1150");
            WaveformMatch first = LaneRules.Find(squareWords, lanes, fs, 3,
                new WaveformRule
                {
                    Kind = WaveformRuleKind.Width, Level = 0.5,
                    MinSeconds = 0.0004, MaxSeconds = 0.0006
                }, 0, 999);
            SelfTest.Check(first != null && first.SampleIndex == 100
                && LaneRules.Find(squareWords, lanes, fs, 1,
                    new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.5, Rising = true }, 0, 999) == null,
                "lane Find: the first width match is 100 (FindAll parity, ABSOLUTE index); a lane that never toggles finds nothing");
            EdgeList edges61 = LogicAnalyzer.Edges(new LogicCapture(squareWords, fs, lanes), 9);
            List<WaveformMatch> engineHits = LaneRules.FindAll(squareWords, lanes, fs, 9,
                new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.5, Rising = true }, 0, 999);
            bool crossEngine = edges61.Count > 0 && engineHits.Count > 0;
            int risingSeen = 0;
            for (int e = 0; e < edges61.Count && crossEngine; e++)
            {
                if (!edges61.Rising[e]) continue;
                risingSeen++;
                if (risingSeen > engineHits.Count
                    || engineHits[risingSeen - 1].SampleIndex != edges61.Indices[e])
                {
                    crossEngine = false;
                }
            }
            SelfTest.Check(crossEngine && risingSeen == engineHits.Count,
                "lane cross-engine pin: LogicAnalyzer.Edges (6.1) == the engine's rising crossings on the SAME pseudo-random lane - trigger and statistics share one truth");

            // ---- the measurements ---------------------------------------------
            LaneMeasurementReport square = LaneMeasurements.Measure(
                new LogicCapture(squareWords, fs, lanes), 3);
            SelfTest.Check(square.EdgeCount == 19 && square.RisingCount == 9
                && square.FallingCount == 10 && square.HighCount == 9
                && square.LowCount == 9 && square.PeriodCount == 8,
                "measure square: 19 edges (9 rising, 10 falling), 9 complete highs, 9 complete lows, 8 periods (the leading high and the trailing low are cut - never judged)");
            SelfTest.Check(Near(square.HighMinSeconds, 0.0005) && Near(square.HighMaxSeconds, 0.0005)
                && Near(square.HighMeanSeconds, 0.0005) && Near(square.HighStdSeconds, 0.0)
                && Near(square.LowMeanSeconds, 0.0005) && Near(square.LowStdSeconds, 0.0)
                && Near(square.PeriodMeanSeconds, 0.001) && Near(square.PeriodStdSeconds, 0.0),
                "measure square: every high/low is exactly 0.5 ms (min = max = mean, sd 0), every period exactly 1 ms");
            SelfTest.Check(Near(square.FrequencyHz, 1000.0) && Near(square.DutyCyclePercent, 50.0)
                && Near(square.FirstEdgeSeconds, 0.0005) && Near(square.LastEdgeSeconds, 0.0095),
                "measure square: 1.000 kHz, duty 50.0 %, first edge 0.5 ms, last edge 9.5 ms");

            LaneMeasurementReport irregular = LaneMeasurements.Measure(
                new LogicCapture(irregularWords, fs, lanes), 5);
            SelfTest.Check(irregular.EdgeCount == 7 && irregular.HighCount == 3
                && irregular.LowCount == 3 && irregular.PeriodCount == 3,
                "measure irregular: 7 edges, 3 complete highs (30/40/50 samples), 3 lows (40/50/50), 3 periods (70/90/100) - the trailing low is cut, never judged");
            SelfTest.Check(Near(irregular.HighMinSeconds, 0.0003)
                && Near(irregular.HighMaxSeconds, 0.0005)
                && Near(irregular.HighMeanSeconds, 0.0004)
                && Near(irregular.HighStdSeconds, StdOf(30, 40, 50) / fs),
                "measure irregular highs: min 0.30 ms, max 0.50 ms, mean 0.40 ms, population sd 0.0816 ms");
            SelfTest.Check(Near(irregular.LowMinSeconds, 0.0004)
                && Near(irregular.LowMaxSeconds, 0.0005)
                && Near(irregular.LowMeanSeconds, MeanOf(40, 50, 50) / fs)
                && Near(irregular.LowStdSeconds, StdOf(40, 50, 50) / fs),
                "measure irregular lows: min 0.40 ms, max 0.50 ms, mean 0.4667 ms, sd 0.0471 ms");
            SelfTest.Check(Near(irregular.PeriodMinSeconds, 0.0007)
                && Near(irregular.PeriodMaxSeconds, 0.001)
                && Near(irregular.PeriodMeanSeconds, MeanOf(70, 90, 100) / fs)
                && Near(irregular.PeriodStdSeconds, StdOf(70, 90, 100) / fs),
                "measure irregular periods: min 0.70 ms, max 1.00 ms, mean 0.8667 ms, sd 0.1247 ms");
            SelfTest.Check(Near(irregular.FrequencyHz, 3.0 / (260.0 / fs))
                && Near(irregular.DutyCyclePercent,
                    MeanOf(30, 40, 50) / MeanOf(70, 90, 100) * 100.0)
                && Near(irregular.FirstEdgeSeconds, 0.001)
                && Near(irregular.LastEdgeSeconds, 0.0036),
                "measure irregular: frequency 1153.846 Hz (the 6.1 formula), duty 46.15 % (highMean/periodMean), first edge 1.0 ms, last 3.6 ms");

            LaneMeasurementReport dead = LaneMeasurements.Measure(
                new LogicCapture(squareWords, fs, lanes), 4);
            SelfTest.Check(dead.EdgeCount == 0 && dead.HighCount == 0 && dead.PeriodCount == 0
                && double.IsNaN(dead.HighMeanSeconds) && double.IsNaN(dead.PeriodStdSeconds)
                && dead.FrequencyHz == 0.0 && double.IsNaN(dead.DutyCyclePercent)
                && double.IsNaN(dead.FirstEdgeSeconds),
                "measure a dead lane: 0 edges, every stat NaN, frequency 0.0 (the 6.1 convention), duty NaN - never invented");
            LaneMeasurementReport constant = LaneMeasurements.Measure(
                new LogicCapture(squareWords, fs, lanes), 0);
            SelfTest.Check(constant.EdgeCount == 0 && constant.HighCount == 0
                && constant.FrequencyHz == 0.0 && double.IsNaN(constant.DutyCyclePercent),
                "measure a constant-high lane: no complete pulse, frequency 0.0, duty NaN (honest: no rising edge was ever observed)");
            string summary = square.Summary("D3");
            SelfTest.Check(summary.StartsWith("D3: ", StringComparison.Ordinal)
                && summary.Contains("19 edges")
                && summary.Contains("1000.0 Hz")
                && summary.Contains("duty 50.0 %")
                && summary.Contains("0.500"),
                "measure summary: the deterministic one-liner carries the edges, the frequency, the duty and the width scale");

            // ---- refusals ------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { LaneRules.Extract(new uint[0], lanes, 3, 0, 0); },
                "lane refusal: an empty word stream");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { LaneRules.Extract(squareWords, lanes, lanes, 0, 999); },
                "lane refusal: the lane out of range");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { LaneRules.Extract(squareWords, lanes, 3, 500, 100); },
                "lane refusal: an inverted gate");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    LaneRules.FindAll(squareWords, lanes, fs, 3,
                        new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0.0, Rising = true },
                        0, 999);
                },
                "lane refusal: the ANALOG default level 0 on a lane (would silently call every sample high) - refused in plain language");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    LaneRules.FindAll(squareWords, lanes, fs, 3,
                        new WaveformRule
                        {
                            Kind = WaveformRuleKind.Width, Level = 0.5,
                            MinSeconds = 0.001, MaxSeconds = 0.0005
                        }, 0, 999);
                },
                "lane refusal: width min > max through the lane path");
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { LaneRules.FindAll(squareWords, lanes, fs, 3, null, 0, 999); },
                "lane refusal: a null rule");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { LaneMeasurements.Measure(new LogicCapture(squareWords, fs, lanes), 20); },
                "lane refusal: measure with the lane out of range");
        }

        // ---- fixtures (the mirror's builders, transcribed 1:1) ----------------

        private static uint[] WordStream()
        {
            var words = new uint[1000];
            for (int i = 0; i < words.Length; i++)
            {
                uint w = 0;
                if ((i % 100) < 50) w |= 1u << 3;      // lane 3: the square
                w |= 1u << 0;                           // lane 0: constant high
                if ((i % 10) < 5) w |= 1u << 5;         // lane 5: fast square
                if (((i * 7 + 3) % 13) < 6) w |= 1u << 9;   // lane 9: pseudo-random
                words[i] = w;
            }
            return words;
        }

        private static uint[] GlitchStream()
        {
            var words = new uint[1500];
            words[200] |= 1u << 7;
            words[201] |= 1u << 7;
            words[202] |= 1u << 7;                      // the 3-sample glitch
            for (int i = 500; i < 550; i++) words[i] |= 1u << 7;   // the normal pulse
            return words;
        }

        private static uint[] TimeoutStream()
        {
            var words = new uint[1500];
            for (int i = 500; i < 550; i++) words[i] |= 1u << 2;
            return words;
        }

        private static uint[] IrregularStream()
        {
            var words = new uint[500];
            int[][] pulses = { new[] { 100, 130 }, new[] { 170, 210 },
                new[] { 260, 310 }, new[] { 360, 500 } };
            foreach (int[] pulse in pulses)
            {
                for (int i = pulse[0]; i < pulse[1]; i++) words[i] |= 1u << 5;
            }
            return words;
        }

        // ---- helpers -----------------------------------------------------------

        private static bool Indices(List<WaveformMatch> matches, params int[] expected)
        {
            if (matches == null || matches.Count != expected.Length) return false;
            for (int i = 0; i < expected.Length; i++)
            {
                if (matches[i].SampleIndex != expected[i]) return false;
            }
            return true;
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Max(1.0, Math.Abs(expected));
        }

        private static double MeanOf(params double[] values)
        {
            double sum = 0;
            foreach (double value in values) sum += value;
            return sum / values.Length;
        }

        private static double StdOf(params double[] values)
        {
            double mean = MeanOf(values);
            double sumSquares = 0;
            foreach (double value in values)
            {
                double delta = value - mean;
                sumSquares += delta * delta;
            }
            return Math.Sqrt(sumSquares / values.Length);
        }
    }


    // ====================================================================
    // E4.7 (R155): the DECODER WAVE 1 tests. Goldens are the Python
    // mirror's output, computed BEFORE the code (mirror_r155.py - it
    // caught three of my fixture mistakes first: the lead-in scale, the
    // span arithmetic and the hex nibble conversion). The round's thesis:
    // Modbus frames THE SAME BYTES the UART view shows (UartBytes - one
    // truth), so the 'ENF' golden doubles as the refactor regression.
    // ====================================================================

    internal static class ModbusTests
    {
        public static void Run()
        {
            SelfTest.Section("Decoder wave 1 - Modbus RTU/ASCII + parallel bus (E4.7)");

            const double fs = 1000000.0;
            const long baud = 100000;
            const int lanes = 16;   // ChannelCatalog.DigitalInputCount

            // ---- the shared byte engine --------------------------------------
            var enfCapture = new LogicCapture(SerialWords(new[] { 0x45, 0x4E, 0x46 }), fs, lanes);
            List<UartByte> enf = UartBytes.Extract(enfCapture, 0, baud, 8, 1, "none");
            SelfTest.Check(enf.Count == 3
                && enf[0].Value == 0x45 && enf[1].Value == 0x4E && enf[2].Value == 0x46
                && enf[0].StartSample == 30 && enf[1].StartSample == 130 && enf[2].StartSample == 230
                && enf[2].EndSample == 330.0
                && enf[0].StopHigh && enf[1].StopHigh && enf[2].StopHigh,
                "uart bytes: 'ENF' 100 kbaud 8N1 -> 3 items with the shipped UART golden timings (30..330 us)");
            var uart = new UartDecoder();
            DecoderResult enfRows = uart.Decode(enfCapture, SerialConfig(0, baud));
            SelfTest.Check(enfRows.Error == null && enfRows.Rows.Count == 3
                && enfRows.Rows[0].Text == "0x45 'E'" && enfRows.Rows[1].Text == "0x4E 'N'"
                && enfRows.Rows[2].Text == "0x46 'F'"
                && enfRows.Rows[0].StartSeconds == 30e-6 && enfRows.Rows[2].EndSeconds == 330e-6,
                "uart refactor regression: the UartDecoder (now formatting FROM the shared engine) is byte-identical on the golden");
            uint[] badStop = SerialWords(new[] { 0x45, 0x4E, 0x46 });
            for (int i = 220; i < 230; i++) badStop[i] = 0u;   // byte 2's stop bit
            List<UartByte> bad = UartBytes.Extract(
                new LogicCapture(badStop, fs, lanes), 0, baud, 8, 1, "none");
            SelfTest.Check(bad.Count == 2 && bad[0].Value == 0x45 && bad[0].StopHigh
                && !bad[1].StopHigh,
                "uart bytes: a low stop bit is reported honestly (StopHigh false) - the corruption is never silent",
                "items " + bad.Count);

            // ---- the checksums -------------------------------------------------
            var digits = new List<int>();
            foreach (char ch in "123456789") digits.Add(ch);
            SelfTest.Check(Modbus.Crc16(digits, digits.Count) == 0x4B37,
                "modbus crc16: the standard check value of '123456789' is 0x4B37");
            var query = new List<int> { 0x01, 0x03, 0x00, 0x00, 0x00, 0x0A };
            var response = new List<int> { 0x01, 0x03, 0x14,
                0x00, 0x0A, 0x00, 0x0B, 0x00, 0x0C, 0x00, 0x0D, 0x00, 0x0E,
                0x00, 0x0F, 0x00, 0x10, 0x00, 0x11, 0x00, 0x12, 0x00, 0x13 };
            SelfTest.Check(Modbus.Crc16(query, query.Count) == 0xCDC5
                && Modbus.Crc16(response, response.Count) == 0xD629,
                "modbus crc16: the golden frames' CRCs (query 0xCDC5, response 0xD629)");
            var lrcPayload = new List<int> { 0x01, 0x03, 0x00, 0x6B, 0x00, 0x03 };
            SelfTest.Check(Modbus.Lrc(lrcPayload, lrcPayload.Count) == 0x8E,
                "modbus lrc: the classic 01 03 00 6B 00 03 example -> 0x8E");

            // ---- Modbus RTU ------------------------------------------------------
            var rtu = new ModbusRtuDecoder();
            var wire = new List<int>(query);
            wire.Add(0xC5); wire.Add(0xCD);                     // query + CRC (little-endian)
            var wireResp = new List<int>(response);
            wireResp.Add(0x29); wireResp.Add(0xD6);
            LogicCapture rtuCapture = new LogicCapture(
                EncodeRtuFrames(new[] { wire.ToArray(), wireResp.ToArray(), new[] { 0x01, 0x03 } }, 400),
                fs, lanes);
            DecoderResult rtuRows = rtu.Decode(rtuCapture, SerialConfig(0, baud));
            SelfTest.Check(rtuRows.Error == null && rtuRows.Rows.Count == 3
                && rtuRows.Rows[0].Kind == "rtu"
                && rtuRows.Rows[0].Text == "RTU addr 1 · read holding registers (0x03) · 8 bytes · CRC OK"
                && rtuRows.Rows[1].Text == "RTU addr 1 · read holding registers (0x03) · 25 bytes · CRC OK"
                && rtuRows.Rows[2].Kind == "error"
                && rtuRows.Rows[2].Text == "RTU frame too short (2 bytes)",
                "rtu golden: query CRC OK, response CRC OK, the 2-byte run honestly too short",
                rtuRows.Error ?? ("rows " + rtuRows.Rows.Count));
            SelfTest.Check(rtuRows.Rows[0].StartSeconds == 100e-6 && rtuRows.Rows[0].EndSeconds == 900e-6
                && rtuRows.Rows[1].StartSeconds == 1300e-6 && rtuRows.Rows[1].EndSeconds == 3800e-6
                && rtuRows.Rows[2].StartSeconds == 4200e-6 && rtuRows.Rows[2].EndSeconds == 4400e-6,
                "rtu golden: the row spans are the byte spans (query 100..900 us, response 1300..3800 us, short 4200..4400 us)");
            var corrupt = new List<int>(wire);
            corrupt[corrupt.Count - 1] ^= 0x01;                  // flip the CRC's high byte
            DecoderResult crcErr = rtu.Decode(new LogicCapture(
                EncodeRtuFrames(new[] { corrupt.ToArray() }, 400), fs, lanes), SerialConfig(0, baud));
            SelfTest.Check(crcErr.Error == null && crcErr.Rows.Count == 1
                && crcErr.Rows[0].Kind == "error"
                && crcErr.Rows[0].Text == "RTU addr 1 · read holding registers (0x03) · 8 bytes · CRC error (want 0xCDC5, got 0xCCC5)",
                "rtu crc error: a flipped CRC byte is an error row with want/got - never dropped");
            DecoderResult split = rtu.Decode(new LogicCapture(
                EncodeRtuFrames(new[] { wire.ToArray(), wire.ToArray() }, 385), fs, lanes),
                SerialConfig(0, baud));
            DecoderResult joined = rtu.Decode(new LogicCapture(
                EncodeRtuFrames(new[] { wire.ToArray(), wire.ToArray() }, 384), fs, lanes),
                SerialConfig(0, baud));
            SelfTest.Check(split.Error == null && split.Rows.Count == 2
                && split.Rows[0].Kind == "rtu" && split.Rows[1].Kind == "rtu"
                && joined.Error == null && joined.Rows.Count == 1 && joined.Rows[0].Kind == "error"
                && joined.Rows[0].Text == "RTU addr 1 · read holding registers (0x03) · 16 bytes · CRC error (want 0xD6C5, got 0xCDC5)",
                "rtu gap pin: a 385-sample gap (exactly 3.5 spec char times) splits into 2 CRC-OK frames; 384 samples stays ONE 16-byte frame whose CRC then honestly fails");

            // ---- Modbus ASCII ------------------------------------------------------
            var asciiDecoder = new ModbusAsciiDecoder();
            var asciiWire = new List<int>();
            string frameText = ":0103006B00038E";
            foreach (char ch in frameText + "\r\n") asciiWire.Add(ch);
            DecoderResult asciiRows = asciiDecoder.Decode(
                new LogicCapture(SerialWords(asciiWire.ToArray()), fs, lanes), SerialConfig(0, baud));
            SelfTest.Check(asciiRows.Error == null && asciiRows.Rows.Count == 1
                && asciiRows.Rows[0].Kind == "ascii"
                && asciiRows.Rows[0].Text == "ASCII addr 1 · read holding registers (0x03) · 7 bytes · LRC OK",
                "ascii golden: ':0103006B0003' + LRC 0x8E + CRLF -> one LRC-OK row",
                asciiRows.Error ?? ("rows " + asciiRows.Rows.Count));
            var badLrcWire = new List<int>(asciiWire);
            badLrcWire[13] = 'F';                                // flip the LRC hi digit 8 -> F
            DecoderResult badLrc = asciiDecoder.Decode(
                new LogicCapture(SerialWords(badLrcWire.ToArray()), fs, lanes), SerialConfig(0, baud));
            SelfTest.Check(badLrc.Error == null && badLrc.Rows.Count == 1
                && badLrc.Rows[0].Kind == "error"
                && badLrc.Rows[0].Text == "ASCII addr 1 · read holding registers (0x03) · 7 bytes · LRC error (want 0x8E, got 0xFE)",
                "ascii lrc error: a flipped LRC digit is an error row with want/got");
            var oddWire = new List<int>(asciiWire);
            oddWire.Insert(15, (int)'0');                        // one extra hex digit (15)
            DecoderResult odd = asciiDecoder.Decode(
                new LogicCapture(SerialWords(oddWire.ToArray()), fs, lanes), SerialConfig(0, baud));
            SelfTest.Check(odd.Error == null && odd.Rows.Count == 1
                && odd.Rows[0].Text == "ASCII frame: odd hex digit count (15)",
                "ascii odd digits: 15 hex digits -> an honest odd-count error row");
            var nonHexWire = new List<int>(asciiWire);
            nonHexWire[3] = (int)'.';                            // a '.' inside the frame
            DecoderResult nonHex = asciiDecoder.Decode(
                new LogicCapture(SerialWords(nonHexWire.ToArray()), fs, lanes), SerialConfig(0, baud));
            SelfTest.Check(nonHex.Error == null && nonHex.Rows.Count == 1
                && nonHex.Rows[0].Text == "ASCII frame: non-hex byte 0x2E '.'",
                "ascii non-hex: a '.' inside the frame -> an honest non-hex error row");
            DecoderResult unterminated = asciiDecoder.Decode(
                new LogicCapture(SerialWords(asciiWire.GetRange(0, 15).ToArray()), fs, lanes),
                SerialConfig(0, baud));
            SelfTest.Check(unterminated.Error == null && unterminated.Rows.Count == 1
                && unterminated.Rows[0].Text == "ASCII frame: missing CRLF (unterminated)",
                "ascii unterminated: no CRLF at the stream end -> an honest unterminated row (never invented)");

            // ---- the parallel bus -------------------------------------------------
            var bus = new ParallelBusDecoder();
            uint[] busWords = BusWords();
            var busConfig = new DecoderConfig();
            busConfig.MapPin(ParallelBusDecoder.D0Pin, 0);
            DecoderResult busRows = bus.Decode(new LogicCapture(busWords, fs, lanes), busConfig);
            SelfTest.Check(busRows.Error == null && busRows.Rows.Count == 4
                && busRows.Rows[0].Text == "0x00" && busRows.Rows[0].StartSeconds == 0.0
                && busRows.Rows[0].EndSeconds == 100e-6
                && busRows.Rows[1].Text == "0xA5" && busRows.Rows[1].StartSeconds == 100e-6
                && busRows.Rows[2].Text == "0x5A" && busRows.Rows[2].EndSeconds == 400e-6
                && busRows.Rows[3].Text == "0xFF" && busRows.Rows[3].EndSeconds == 500e-6,
                "parallel free-running: 4 rows (0x00, 0xA5, 0x5A, 0xFF); the repeated 0x5A collapses and spans to the next change",
                busRows.Error ?? ("rows " + busRows.Rows.Count));
            uint[] clockedWords = BusWords();
            foreach (int edgeSample in new[] { 50, 150, 250, 350, 450 })
            {
                clockedWords[edgeSample] |= 1u << 8;             // clock rising edges on lane 8
            }
            var clockedConfig = new DecoderConfig();
            clockedConfig.MapPin(ParallelBusDecoder.D0Pin, 0);
            clockedConfig.MapPin(ParallelBusDecoder.ClkPin, 8);
            DecoderResult clockedRows = bus.Decode(
                new LogicCapture(clockedWords, fs, lanes), clockedConfig);
            SelfTest.Check(clockedRows.Error == null && clockedRows.Rows.Count == 4
                && clockedRows.Rows[0].Text == "0x00" && clockedRows.Rows[0].StartSeconds == 50e-6
                && clockedRows.Rows[0].EndSeconds == 150e-6
                && clockedRows.Rows[1].Text == "0xA5"
                && clockedRows.Rows[2].Text == "0x5A" && clockedRows.Rows[2].EndSeconds == 450e-6
                && clockedRows.Rows[3].Text == "0xFF" && clockedRows.Rows[3].StartSeconds == 450e-6,
                "parallel clocked: sampled on the clock's rising edges (the 6.1 edge rule) -> 0x00, 0xA5, 0x5A, 0xFF",
                clockedRows.Error ?? ("rows " + clockedRows.Rows.Count));
            var decConfig = new DecoderConfig();
            decConfig.MapPin(ParallelBusDecoder.D0Pin, 0);
            decConfig.SetOption(ParallelBusDecoder.FormatOption, "dec");
            DecoderResult decRows = bus.Decode(new LogicCapture(busWords, fs, lanes), decConfig);
            var binConfig = new DecoderConfig();
            binConfig.MapPin(ParallelBusDecoder.D0Pin, 0);
            binConfig.SetOption(ParallelBusDecoder.FormatOption, "bin");
            DecoderResult binRows = bus.Decode(new LogicCapture(busWords, fs, lanes), binConfig);
            var wideConfig = new DecoderConfig();
            wideConfig.MapPin(ParallelBusDecoder.D0Pin, 0);
            wideConfig.SetOption(ParallelBusDecoder.WidthOption, "12");
            DecoderResult wideRows = bus.Decode(new LogicCapture(busWords, fs, lanes), wideConfig);
            SelfTest.Check(decRows.Rows[1].Text == "165" && binRows.Rows[1].Text == "0b10100101"
                && wideRows.Rows[1].Text == "0x0A5",
                "parallel formats: dec 165, bin 0b10100101, and a width-12 bus formats to 3 hex digits");
            var storm = new uint[30000];
            for (int i = 0; i < storm.Length; i += 3)
            {
                storm[i] = ((i / 3) % 2 == 0) ? 0xAAu : 0x55u;
            }
            DecoderResult stormRows = bus.Decode(new LogicCapture(storm, fs, lanes), busConfig);
            SelfTest.Check(stormRows.Error == null
                && stormRows.Rows.Count == ParallelBusDecoder.RowCap + 1
                && stormRows.Rows[ParallelBusDecoder.RowCap].Text
                    == "row cap reached (4096) — the rest of the capture was not decoded",
                "parallel cap honesty: a 30 000-sample storm caps at 4096 rows + the VISIBLE note row (never silent truncation)",
                "rows " + stormRows.Rows.Count);
            int refusals = 0;
            for (int r = 0; r < 6; r++)
            {
                var badConfig = new DecoderConfig();
                badConfig.MapPin(ParallelBusDecoder.D0Pin, 0);
                switch (r)
                {
                    case 0: badConfig.SetOption(ParallelBusDecoder.WidthOption, "0"); break;
                    case 1: badConfig.SetOption(ParallelBusDecoder.WidthOption, "17"); break;
                    case 2: badConfig.MapPin(ParallelBusDecoder.D0Pin, 14); break;   // 14+8 > 16
                    case 3: badConfig.SetOption(ParallelBusDecoder.FormatOption, "oct"); break;
                    case 4: badConfig.SetOption(ParallelBusDecoder.EdgeOption, "both"); break;
                }
                if (bus.Decode(new LogicCapture(busWords, fs, lanes), badConfig).Error != null)
                {
                    refusals++;
                }
            }
            // The clock-range guard, tested the only reachable way: lane 2 is
            // LEGAL to map (0..15) but sits outside a NARROWER capture - the
            // decoder's own range check fires. (Mapping a lane > 15 is refused
            // by DecoderConfig.MapPin itself - the R155b crash.)
            var narrowConfig = new DecoderConfig();
            narrowConfig.MapPin(ParallelBusDecoder.D0Pin, 0);
            narrowConfig.MapPin(ParallelBusDecoder.ClkPin, 2);
            DecoderResult narrow = bus.Decode(new LogicCapture(busWords, fs, 2), narrowConfig);
            SelfTest.Check(refusals == 5 && narrow.Error != null,
                "parallel refusals: width 0/17, d0+width beyond the lanes, bad format, bad edge -> plain-language errors; a clock lane outside a NARROWER capture's lanes -> the decoder's own guard");

            // ---- config refusals + fuzz -----------------------------------------
            SelfTest.Check(rtu.Decode(rtuCapture, new DecoderConfig()).Error != null
                && asciiDecoder.Decode(rtuCapture, SerialConfigText(0, "abc")).Error != null
                && rtu.Decode(rtuCapture, SerialConfigText(0, "abc")).Error != null,
                "modbus refusals: an unmapped rx pin and a non-numeric baud -> honest Errors (no throw)");
            var fuzzRandom = new Random(20260922);
            int fuzzProblems = 0;
            for (int round = 0; round < 12; round++)
            {
                var words = new uint[4096];
                for (int i = 0; i < words.Length; i++) words[i] = (uint)fuzzRandom.Next();
                var capture = new LogicCapture(words, fs, lanes);
                DecoderResult a = rtu.Decode(capture, SerialConfig(0, baud));
                DecoderResult b = asciiDecoder.Decode(capture, SerialConfig(0, baud));
                DecoderResult c = bus.Decode(capture, busConfig);
                foreach (DecoderResult run in new[] { a, b, c })
                {
                    if (run.Error != null) { fuzzProblems++; continue; }
                    foreach (DecoderRow row in run.Rows)
                    {
                        if (row.StartSeconds < 0 || row.EndSeconds > words.Length / fs + 1e-9)
                        {
                            fuzzProblems++;
                        }
                    }
                }
            }
            SelfTest.Check(fuzzProblems == 0,
                "modbus/bus fuzz: 12 random captures x 3 decoders - zero errors, every row span inside the capture",
                fuzzProblems + " problems");
        }

        // ---- fixtures (the mirror's builders, transcribed 1:1) -----------------

        /// <summary>Whole RTU frames with inter-frame silence: a 100-sample
        /// idle lead, 8N1 bytes at 10 samples per bit, gap samples of idle
        /// between frames, a 100-sample tail (the mirror's schedule).</summary>
        private static uint[] EncodeRtuFrames(int[][] frames, int gapSamples)
        {
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            for (int f = 0; f < frames.Length; f++)
            {
                if (f > 0)
                {
                    for (int i = 0; i < gapSamples; i++) levels.Add(1);
                }
                foreach (int value in frames[f])
                {
                    var bits = new List<int> { 0 };
                    for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                    bits.Add(1);
                    foreach (int bit in bits)
                    {
                        for (int r = 0; r < 10; r++) levels.Add(bit);
                    }
                }
            }
            for (int i = 0; i < 100; i++) levels.Add(1);
            var words = new uint[levels.Count];
            for (int i = 0; i < words.Length; i++)
            {
                words[i] = levels[i] == 0 ? 0u : 1u;
            }
            return words;
        }

        /// <summary>The parallel-bus fixture: an 8-bit bus on lanes 0..7 with
        /// values 0x00 / 0xA5 / 0x5A / 0x5A (repeat) / 0xFF over 500 samples.</summary>
        private static uint[] BusWords()
        {
            var words = new uint[500];
            for (int i = 100; i < 200; i++) words[i] = 0xA5;
            for (int i = 200; i < 400; i++) words[i] = 0x5A;
            for (int i = 400; i < 500; i++) words[i] = 0xFF;
            return words;
        }

        // ---- local helpers (the DecoderTests ones are private to that class) --

        /// <summary>The 8N1 waveform builder (the UartWords schedule: a 3-bit
        /// idle lead, start + 8 LSB-first data bits + stop per byte, a 2-bit
        /// tail, 10 samples per bit).</summary>
        private static uint[] SerialWords(int[] bytes)
        {
            var bits = new List<int> { 1, 1, 1 };
            foreach (int value in bytes)
            {
                bits.Add(0);
                for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                bits.Add(1);
            }
            bits.Add(1);
            bits.Add(1);
            var words = new uint[bits.Count * 10];
            int i = 0;
            foreach (int bit in bits)
            {
                for (int r = 0; r < 10; r++, i++)
                {
                    words[i] = bit == 0 ? 0u : 1u;
                }
            }
            return words;
        }

        private static DecoderConfig SerialConfig(int lane, long baud)
        {
            return SerialConfigText(lane, baud.ToString(CultureInfo.InvariantCulture));
        }

        private static DecoderConfig SerialConfigText(int lane, string baud)
        {
            var config = new DecoderConfig();
            config.MapPin(UartDecoder.RxPin, lane);
            config.SetOption(UartDecoder.BaudOption, baud);
            return config;
        }
    }


    // ====================================================================
    // E4.7 (R155c): the LIN + 1-Wire tests. Goldens are the Python
    // mirror's output, computed BEFORE the code (mirror_r155c.py - it
    // caught three of my mirror bugs first: a PID-parity fixture that
    // flipped an ID bit instead of a parity bit, a sample/seconds unit
    // mix in the presence window, and an inverted bit polarity that
    // complemented every byte). Rows are checked as (kind, text) - the
    // R155b lesson.
    // ====================================================================

    internal static class LinOneWireTests
    {
        public static void Run()
        {
            SelfTest.Section("Decoder wave 1 remainder - LIN + 1-Wire (E4.7)");

            const double fs = 1000000.0;
            const long baud = 100000;
            const int lanes = 16;

            // ---- LIN: the vocabulary -----------------------------------------
            SelfTest.Check(Lin.ProtectedId(0x00) == 0x80
                && Lin.ProtectedId(0x01) == 0xC1 && Lin.ProtectedId(0x02) == 0x42
                && Lin.ProtectedId(0x10) == 0x50,
                "lin pid: the standard table anchors (id 0/1/2 -> 0x80/0xC1/0x42) and the demo id 0x10 -> 0x50");
            SelfTest.Check(Lin.Checksum(false, 0x00, new[] { 0xFF, 0xFF, 0, 0, 0, 0, 0, 0 }) == 0x00,
                "lin checksum: END-AROUND CARRY - {FF FF 00x6} classic -> 0x00 (a naive mod-256 sum would say 0x01)");
            int ckClassic = Lin.Checksum(false, 0x50, new[] { 0x2A, 0x01 });
            int ckEnhanced = Lin.Checksum(true, 0x50, new[] { 0x2A, 0x01 });
            SelfTest.Check(ckClassic == 0xD4 && ckEnhanced == 0x84,
                "lin checksum: the golden frames' checksums (classic 0xD4, enhanced 0x84)");

            // ---- LIN: the decoder ----------------------------------------------
            var lin = new LinDecoder();
            int[] frame = { 0x55, 0x50, 0x2A, 0x01, ckClassic };
            DecoderResult golden = lin.Decode(
                new LogicCapture(LinWire(new[] { frame }), fs, lanes), LinConfig(baud));
            SelfTest.Check(golden.Error == null && golden.Rows.Count == 1
                && golden.Rows[0].Kind == "lin"
                && golden.Rows[0].Text == "LIN id 0x10 \u00b7 PID 0x50 \u00b7 2 data bytes \u00b7 classic checksum OK",
                "lin golden: break + 55 + 50 + 2A 01 + ck -> one OK row (kind + text)",
                golden.Error ?? ("rows " + golden.Rows.Count));
            SelfTest.Check(golden.Rows[0].StartSeconds == 100e-6,
                "lin golden: the span starts at the BREAK sample (100 us in)");
            int[] enhFrame = { 0x55, 0x50, 0x2A, 0x01, ckEnhanced };
            DecoderResult enhanced = lin.Decode(
                new LogicCapture(LinWire(new[] { enhFrame }), fs, lanes), LinConfig(baud, "enhanced"));
            SelfTest.Check(enhanced.Error == null && enhanced.Rows.Count == 1
                && enhanced.Rows[0].Text == "LIN id 0x10 \u00b7 PID 0x50 \u00b7 2 data bytes \u00b7 enhanced checksum OK",
                "lin enhanced: the enhanced option folds the PID into the checksum");
            int[] badSync = { 0x54, 0x50, 0x2A, 0x01, ckClassic };
            DecoderResult syncErr = lin.Decode(
                new LogicCapture(LinWire(new[] { badSync }), fs, lanes), LinConfig(baud));
            SelfTest.Check(syncErr.Error == null && syncErr.Rows.Count == 1
                && syncErr.Rows[0].Kind == "error"
                && syncErr.Rows[0].Text == "LIN sync byte is 0x54 (expected 0x55)",
                "lin sync error: 0x54 -> an honest error row");
            int[] badPid = { 0x55, 0xD0, 0x2A, 0x01, ckClassic };
            DecoderResult pidErr = lin.Decode(
                new LogicCapture(LinWire(new[] { badPid }), fs, lanes), LinConfig(baud));
            SelfTest.Check(pidErr.Error == null && pidErr.Rows.Count == 1
                && pidErr.Rows[0].Kind == "error"
                && pidErr.Rows[0].Text == "LIN PID parity error (received 0xD0, want 0x50)",
                "lin pid parity error: PID 0xD0 (id 0x10, a flipped parity bit) -> an honest error row");
            int[] badCk = { 0x55, 0x50, 0x2A, 0x01, ckClassic ^ 0x01 };
            DecoderResult ckErr = lin.Decode(
                new LogicCapture(LinWire(new[] { badCk }), fs, lanes), LinConfig(baud));
            SelfTest.Check(ckErr.Error == null && ckErr.Rows.Count == 1
                && ckErr.Rows[0].Kind == "error"
                && ckErr.Rows[0].Text == "LIN id 0x10 \u00b7 PID 0x50 \u00b7 2 data bytes \u00b7 classic checksum error (want 0xD4, got 0xD5)",
                "lin checksum error: a flipped byte -> want/got - never dropped");
            int[] shortFrame = { 0x55, 0x50, 0x2A };
            DecoderResult shortRows = lin.Decode(
                new LogicCapture(LinWire(new[] { shortFrame }), fs, lanes), LinConfig(baud));
            SelfTest.Check(shortRows.Error == null && shortRows.Rows.Count == 1
                && shortRows.Rows[0].Kind == "error"
                && shortRows.Rows[0].Text == "LIN frame incomplete (3 of 5 bytes after the break)",
                "lin incomplete: only 3 of 5 bytes after the break -> an honest row");
            int[] extraFrame = { 0x55, 0x50, 0x2A, 0x01, ckClassic, 0xAB, 0xCD };
            DecoderResult extraRows = lin.Decode(
                new LogicCapture(LinWire(new[] { extraFrame }), fs, lanes), LinConfig(baud));
            SelfTest.Check(extraRows.Error == null && extraRows.Rows.Count == 2
                && extraRows.Rows[0].Kind == "lin"
                && extraRows.Rows[1].Kind == "error"
                && extraRows.Rows[1].Text == "LIN frame: 2 extra byte(s) beyond the expected length - check the 'length' option",
                "lin extra bytes: 2 beyond the expected length -> a frame row + the check-your-length error row");
            DecoderResult break110 = lin.Decode(
                new LogicCapture(LinWire(new[] { frame }, 110), fs, lanes), LinConfig(baud));
            DecoderResult break100 = lin.Decode(
                new LogicCapture(LinWire(new[] { frame }, 100), fs, lanes), LinConfig(baud));
            SelfTest.Check(break110.Error == null && break110.Rows.Count == 1
                && break100.Error == null && break100.Rows.Count == 0,
                "lin break pin: 11 bit times (110 samples) IS a break (the spec receiver threshold); 10 bit times is NOT (and no valid byte either) -> zero rows");
            int[] noBreak = { 0x55, 0x50, 0x2A, 0x01, ckClassic };
            DecoderResult unbroken = lin.Decode(
                new LogicCapture(LinWire(new[] { noBreak }, 5), fs, lanes), LinConfig(baud));
            SelfTest.Check(unbroken.Error == null && unbroken.Rows.Count == 0,
                "lin no break: bytes without a break belong to no frame -> zero rows (the honest empty)");

            // ---- 1-Wire ---------------------------------------------------------
            SelfTest.Check(OneWire.RomCrc8(new[] { 0x28, 0x46, 0x8B, 0x2D, 0x05, 0x00, 0x00 }) == 0xBA,
                "onewire rom crc: the computed golden (the demo ROM tail)");
            var wire = new OneWireDecoder();
            int[] romPrefix = { 0x28, 0x46, 0x8B, 0x2D, 0x05, 0x00, 0x00 };
            var romFull = new List<int>(romPrefix);
            romFull.Add(OneWire.RomCrc8(romPrefix));
            DecoderResult demo = wire.Decode(
                new LogicCapture(OneWireWire(500, 100, new[] { 0x33 }, romFull.ToArray()), fs, lanes),
                WireConfig());
            bool demoOk = demo.Error == null && demo.Rows.Count == 10
                && demo.Rows[0].Kind == "reset" && demo.Rows[0].Text == "reset 500 us + presence"
                && demo.Rows[1].Kind == "byte" && demo.Rows[1].Text == "0x33 'read ROM'";
            if (demoOk)
            {
                for (int k = 0; k < 8; k++)
                {
                    if (demo.Rows[2 + k].Kind != "byte"
                        || demo.Rows[2 + k].Text != "0x" + romFull[k].ToString("X2"))
                    {
                        demoOk = false;
                    }
                }
            }
            SelfTest.Check(demoOk,
                "onewire golden: reset+presence, 0x33 'read ROM', the 8 ROM bytes (the last equals RomCrc8 of the first seven - the self-consistency pin)",
                demo.Error ?? ("rows " + demo.Rows.Count));
            // hand-build: reset + release + long idle, no writes at all
            var quiet = new List<uint>();
            for (int k = 0; k < 100; k++) quiet.Add(1u);
            for (int k = 0; k < 500; k++) quiet.Add(0u);
            for (int k = 0; k < 1000; k++) quiet.Add(1u);
            DecoderResult noPresence = wire.Decode(new LogicCapture(quiet.ToArray(), fs, lanes), WireConfig());
            SelfTest.Check(noPresence.Error == null && noPresence.Rows.Count == 1
                && noPresence.Rows[0].Kind == "error"
                && noPresence.Rows[0].Text == "reset 500 us \u2014 no presence",
                "onewire no presence: a reset without the slave's answer -> an honest error row");
            DecoderResult bits = wire.Decode(
                new LogicCapture(OneWireWire(500, 100, new[] { 0xFF, 0x00 }, new int[0]), fs, lanes),
                WireConfig());
            SelfTest.Check(bits.Error == null && bits.Rows.Count == 3
                && bits.Rows[1].Text == "0xFF" && bits.Rows[2].Text == "0x00",
                "onewire bit discrimination: 0xFF (all write-1 slots) and 0x00 (all write-0 slots) decode exactly - the 30% sample point");
            uint[] full = OneWireWire(500, 100, new[] { 0x33 }, new int[0]);
            int cut = 100 + 500 + 20 + 100 + 10 + (70 + 70 + 70);
            var interrupted = new List<uint>(full.Length);
            for (int k = 0; k < Math.Min(cut, full.Length); k++) interrupted.Add(full[k]);
            for (int k = 0; k < 20; k++) interrupted.Add(1u);
            for (int k = 0; k < 500; k++) interrupted.Add(0u);
            for (int k = 0; k < 50; k++) interrupted.Add(1u);
            DecoderResult intr = wire.Decode(
                new LogicCapture(interrupted.ToArray(), fs, lanes), WireConfig());
            SelfTest.Check(intr.Error == null && intr.Rows.Count == 3
                && intr.Rows[0].Kind == "reset"
                && intr.Rows[1].Kind == "error" && intr.Rows[1].Text == "byte incomplete (3 of 8 bits)"
                && intr.Rows[2].Kind == "error" && intr.Rows[2].Text == "reset 500 us \u2014 no presence",
                "onewire interrupted byte: 3 slots then a new reset -> the honest incomplete-bit row, then the new reset");

            // ---- refusals + fuzz --------------------------------------------------
            SelfTest.Check(lin.Decode(new LogicCapture(LinWire(new[] { frame }), fs, lanes),
                    LinConfigText(baud, "abc")).Error != null
                && lin.Decode(new LogicCapture(LinWire(new[] { frame }), fs, lanes),
                    LinConfigLength(baud, "9")).Error != null
                && lin.Decode(new LogicCapture(LinWire(new[] { frame }), fs, lanes),
                    LinConfigChecksum(baud, "banana")).Error != null
                && lin.Decode(new LogicCapture(LinWire(new[] { frame }), fs, lanes),
                    new DecoderConfig()).Error != null,
                "lin refusals: a non-numeric baud, length 9, a bad checksum mode, an unmapped pin -> honest Errors (no throw)");
            SelfTest.Check(wire.Decode(new LogicCapture(quiet.ToArray(), fs, lanes),
                    WireConfigText("slot-us", "abc")).Error != null
                && wire.Decode(new LogicCapture(quiet.ToArray(), fs, lanes),
                    WireConfigText("reset-us", "0")).Error != null
                && wire.Decode(new LogicCapture(quiet.ToArray(), fs, lanes),
                    new DecoderConfig()).Error != null,
                "onewire refusals: a bad slot-us, a bad reset-us, an unmapped pin -> honest Errors (no throw)");
            var fuzzRandom = new Random(20260923);
            int fuzzProblems = 0;
            for (int round = 0; round < 12; round++)
            {
                var words = new uint[4096];
                for (int k = 0; k < words.Length; k++) words[k] = (uint)fuzzRandom.Next();
                var capture = new LogicCapture(words, fs, lanes);
                DecoderResult a = lin.Decode(capture, LinConfig(baud));
                DecoderResult b = wire.Decode(capture, WireConfig());
                foreach (DecoderResult run in new[] { a, b })
                {
                    if (run.Error != null) { fuzzProblems++; continue; }
                    foreach (DecoderRow row in run.Rows)
                    {
                        if (row.StartSeconds < 0 || row.EndSeconds > words.Length / fs + 1e-9)
                        {
                            fuzzProblems++;
                        }
                    }
                }
            }
            SelfTest.Check(fuzzProblems == 0,
                "lin/onewire fuzz: 12 random captures x 2 decoders - zero errors, every row span inside the capture",
                fuzzProblems + " problems");
        }

        // ---- fixtures (the mirror's builders, transcribed 1:1) -----------------

        /// <summary>A LIN wire: per frame, a break (breakSamples of low), a
        /// 2-bit delimiter, then 8N1 bytes at 10 samples per bit; a 100-sample
        /// idle lead, 2 idle bits between frames, a 100-sample tail.</summary>
        private static uint[] LinWire(int[][] frames, int breakSamples = 130)
        {
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            for (int f = 0; f < frames.Length; f++)
            {
                if (f > 0)
                {
                    for (int i = 0; i < 20; i++) levels.Add(1);
                }
                for (int i = 0; i < breakSamples; i++) levels.Add(0);
                for (int i = 0; i < 20; i++) levels.Add(1);
                foreach (int value in frames[f])
                {
                    var bits = new List<int> { 0 };
                    for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                    bits.Add(1);
                    foreach (int bit in bits)
                    {
                        for (int r = 0; r < 10; r++) levels.Add(bit);
                    }
                }
            }
            for (int i = 0; i < 100; i++) levels.Add(1);
            var words = new uint[levels.Count];
            for (int i = 0; i < words.Length; i++)
            {
                words[i] = levels[i] == 0 ? 0u : 1u;
            }
            return words;
        }

        /// <summary>A 1-Wire transaction: reset + presence, master WRITE
        /// bytes (1 = 6 us low, 0 = 60 us low, 70 us slots), slave READ bytes
        /// (3 us strobe; the slave holds 30 more us for 0, floats for 1).
        /// At fs = 1 MS/s one sample is one microsecond.</summary>
        private static uint[] OneWireWire(int resetUs, int presenceUs,
            int[] writeBytes, int[] readBytes)
        {
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            Action<int, int> add = delegate(int value, int samples)
            {
                for (int i = 0; i < samples; i++) levels.Add(value);
            };
            add(0, resetUs);
            add(1, 20);
            add(0, presenceUs);
            add(1, 10);
            foreach (int value in writeBytes)
            {
                for (int k = 0; k < 8; k++)
                {
                    int bit = (value >> k) & 1;
                    int low = bit == 1 ? 6 : 60;
                    add(0, low);
                    add(1, 70 - low);
                }
            }
            foreach (int value in readBytes)
            {
                for (int k = 0; k < 8; k++)
                {
                    int bit = (value >> k) & 1;
                    add(0, 3);
                    if (bit == 0)
                    {
                        add(0, 30);
                        add(1, 70 - 33);
                    }
                    else
                    {
                        add(1, 70 - 3);
                    }
                }
            }
            for (int i = 0; i < 100; i++) levels.Add(1);
            var words = new uint[levels.Count];
            for (int i = 0; i < words.Length; i++)
            {
                words[i] = levels[i] == 0 ? 0u : 1u;
            }
            return words;
        }

        // ---- configs ------------------------------------------------------------

        private static DecoderConfig LinConfig(long baud, string checksumMode = "classic")
        {
            var config = new DecoderConfig();
            config.MapPin(LinDecoder.RxPin, 0);
            config.SetOption(LinDecoder.BaudOption, baud.ToString(CultureInfo.InvariantCulture));
            config.SetOption(LinDecoder.LengthOption, "2");
            config.SetOption(LinDecoder.ChecksumOption, checksumMode);
            return config;
        }

        private static DecoderConfig LinConfigText(long baud, string badBaud)
        {
            var config = new DecoderConfig();
            config.MapPin(LinDecoder.RxPin, 0);
            config.SetOption(LinDecoder.BaudOption, badBaud);
            return config;
        }

        private static DecoderConfig LinConfigLength(long baud, string length)
        {
            var config = new DecoderConfig();
            config.MapPin(LinDecoder.RxPin, 0);
            config.SetOption(LinDecoder.BaudOption, baud.ToString(CultureInfo.InvariantCulture));
            config.SetOption(LinDecoder.LengthOption, length);
            return config;
        }

        private static DecoderConfig LinConfigChecksum(long baud, string mode)
        {
            var config = new DecoderConfig();
            config.MapPin(LinDecoder.RxPin, 0);
            config.SetOption(LinDecoder.BaudOption, baud.ToString(CultureInfo.InvariantCulture));
            config.SetOption(LinDecoder.ChecksumOption, mode);
            return config;
        }

        private static DecoderConfig WireConfig()
        {
            var config = new DecoderConfig();
            config.MapPin(OneWireDecoder.DioPin, 0);
            return config;
        }

        private static DecoderConfig WireConfigText(string key, string value)
        {
            var config = new DecoderConfig();
            config.MapPin(OneWireDecoder.DioPin, 0);
            config.SetOption(key, value);
            return config;
        }
    }


    // ====================================================================
    // E4.7 (R156): CAN FROM LANES - the wire-level bridge tests. The CAN
    // pack's symbolic side (DBC -> physical values -> events) already
    // existed; this is the WIRE: a raw lane capture -> frames. Goldens
    // are the Python mirror's output, computed BEFORE the code
    // (mirror_r156.py - which first caught a real engine bug: the SOF
    // bit was never consumed, shifting every field by one; and three of
    // its own fixture bugs: a flip index that hit the SOF, a falsy-zero
    // EOF break, and the ext-id padding). Rows are checked as
    // (kind, text) - the R155b lesson.
    // ====================================================================

    internal static class CanWireTests
    {
        public static void Run()
        {
            SelfTest.Section("CAN from lanes - the wire-level bridge (E4.7)");

            const double fs = 1000000.0;
            const long bitrate = 125000;
            const int lanes = 16;

            // ---- the algorithm anchors ----------------------------------------
            var checkBits = new List<int>();
            byte[] checkBytes = System.Text.Encoding.ASCII.GetBytes("123456789");
            foreach (byte b in checkBytes)
            {
                for (int i = 7; i >= 0; i--) checkBits.Add((b >> i) & 1);
            }
            SelfTest.Check(CanWire.Crc15(checkBits) == 0x059E,
                "can crc15: the RevEng catalogue check value - '123456789' -> 0x059E (poly 0x4599, init 0, MSB-first, no reflect, no xorout)");
            int goldenCrc = CanWire.Crc15(FrameFields(0x123, false, false, 8, new int[8]));
            SelfTest.Check(goldenCrc == 0x044E,
                "can crc15: the golden frame's CRC (std 0x123, 8 zero bytes) = 0x044E");

            // ---- the golden std frame (the stuffing workhorse) -----------------
            var can = new CanWireDecoder();
            var golden = new CanFixture { Id = 0x123, Dlc = 8, Data = new int[8] };
            DecoderResult goldenResult = can.Decode(
                new LogicCapture(CanWireLevel(new[] { golden }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(goldenResult.Error == null && goldenResult.Rows.Count == 1
                && goldenResult.Rows[0].Kind == "can"
                && goldenResult.Rows[0].Text == "CAN 0x123 std \u00b7 8 data bytes (00 00 00 00 00 00 00 00) \u00b7 CRC OK \u00b7 ACK",
                "can golden: std 0x123, 8 zero bytes - a stuffing workhorse (14 stuff bits on the wire) -> one OK row with the payload",
                goldenResult.Error ?? ("rows " + goldenResult.Rows.Count));
            SelfTest.Check(goldenResult.Rows[0].StartSeconds == 100e-6
                && goldenResult.Rows[0].EndSeconds == 0.001074,
                "can golden: the span runs from the SOF (100 us in) to the last EOF bit (0.001074 s)");

            // ---- extended + remote ----------------------------------------------
            var ext = new CanFixture { Id = 0x1ABCDE, Ext = true, Dlc = 2, Data = new[] { 0xFF, 0x00 } };
            DecoderResult extResult = can.Decode(
                new LogicCapture(CanWireLevel(new[] { ext }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(extResult.Error == null && extResult.Rows.Count == 1
                && extResult.Rows[0].Kind == "can"
                && extResult.Rows[0].Text == "CAN 0x001ABCDE ext \u00b7 2 data bytes (FF 00) \u00b7 CRC OK \u00b7 ACK",
                "can extended: id 0x1ABCDE (SRR + IDE + 18 id bits) -> one OK row (ext ids always print as 8 hex digits)",
                extResult.Error ?? extResult.Rows[0].Text);
            var remote = new CanFixture { Id = 0x7FF, Rtr = true, Dlc = 8 };
            DecoderResult remoteResult = can.Decode(
                new LogicCapture(CanWireLevel(new[] { remote }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(remoteResult.Error == null && remoteResult.Rows.Count == 1
                && remoteResult.Rows[0].Text == "CAN 0x7FF std remote \u00b7 DLC 8 \u00b7 CRC OK \u00b7 ACK",
                "can remote: RTR set, DLC 8 - the wire has NO payload -> one OK row showing the requested length",
                remoteResult.Error ?? remoteResult.Rows[0].Text);

            // ---- two frames back-to-back -----------------------------------------
            var first = new CanFixture { Id = 0x2A5, Dlc = 2, Data = new[] { 0xAA, 0x55 } };
            var second = new CanFixture { Id = 0x2A6, Dlc = 1, Data = new[] { 0x3C } };
            DecoderResult pair = can.Decode(
                new LogicCapture(CanWireLevel(new[] { first, second }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(pair.Error == null && pair.Rows.Count == 2
                && pair.Rows[0].Kind == "can" && pair.Rows[1].Kind == "can"
                && pair.Rows[0].StartSeconds < pair.Rows[1].StartSeconds,
                "can back-to-back: two frames through one EOF + intermission -> two OK rows, ordered spans");

            // ---- the error paths ---------------------------------------------------
            var badCrc = new CanFixture { Id = 0x123, Dlc = 8, Data = new int[8],
                CrcOverride = goldenCrc ^ 0x0001 };
            DecoderResult crcResult = can.Decode(
                new LogicCapture(CanWireLevel(new[] { badCrc }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(crcResult.Error == null && crcResult.Rows.Count == 1
                && crcResult.Rows[0].Kind == "error"
                && crcResult.Rows[0].Text == "CAN 0x123 std \u00b7 8 data bytes (00 00 00 00 00 00 00 00) \u00b7 CRC error (want 0x044E, got 0x044F)",
                "can crc error: a flipped CRC bit -> want/got, never dropped",
                crcResult.Error ?? crcResult.Rows[0].Text);
            var flipStuff = new CanFixture { Id = 0x123, Dlc = 8, Data = new int[8], FlipStuff = 0 };
            DecoderResult stuffResult = can.Decode(
                new LogicCapture(CanWireLevel(new[] { flipStuff }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(stuffResult.Error == null && stuffResult.Rows.Count == 1
                && stuffResult.Rows[0].Kind == "error"
                && stuffResult.Rows[0].Text == "CAN stuff error - the stuff bit at raw bit 21 is not the complement of the 5 before it",
                "can stuff error: a flipped stuff bit (6 identical on the wire) -> the honest row with the raw bit index",
                stuffResult.Error ?? stuffResult.Rows[0].Text);
            var noAck = new CanFixture { Id = 0x123, Dlc = 8, Data = new int[8], Ack = false };
            DecoderResult noAckResult = can.Decode(
                new LogicCapture(CanWireLevel(new[] { noAck }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(noAckResult.Error == null && noAckResult.Rows.Count == 1
                && noAckResult.Rows[0].Kind == "error"
                && noAckResult.Rows[0].Text == "CAN 0x123 std \u00b7 8 data bytes (00 00 00 00 00 00 00 00) \u00b7 CRC OK \u00b7 NO ACK",
                "can no ack: a recessive ACK slot - nobody answered -> an honest error row",
                noAckResult.Error ?? noAckResult.Rows[0].Text);
            var breakEof = new CanFixture { Id = 0x2A5, Dlc = 1, Data = new[] { 0x3C }, BreakEof = 0 };
            DecoderResult eofResult = can.Decode(
                new LogicCapture(CanWireLevel(new[] { breakEof }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(eofResult.Error == null && eofResult.Rows.Count == 1
                && eofResult.Rows[0].Kind == "error"
                && eofResult.Rows[0].Text == "CAN form error - the EOF must be recessive",
                "can form error: a dominant bit in the EOF -> the honest row",
                eofResult.Error ?? eofResult.Rows[0].Text);
            var badDlc = new CanFixture { Id = 0x2A5, Dlc = 15 };
            DecoderResult dlcResult = can.Decode(
                new LogicCapture(CanWireLevel(new[] { badDlc }), fs, lanes), CanConfig(bitrate));
            SelfTest.Check(dlcResult.Error == null && dlcResult.Rows.Count == 1
                && dlcResult.Rows[0].Text == "CAN DLC 15 is not valid in classic CAN",
                "can dlc invalid: DLC 15 -> an honest error row (classic CAN is 0..8)",
                dlcResult.Error ?? dlcResult.Rows[0].Text);

            // ---- incomplete + idle ---------------------------------------------------
            uint[] fullWire = CanWireLevel(new[] { golden });
            int cut = 100 + 8 * (1 + 11 + 1 + 1 + 1 + 4) + 8 * 4;
            var partial = new uint[cut];
            for (int i = 0; i < cut; i++) partial[i] = fullWire[i];
            DecoderResult incResult = can.Decode(new LogicCapture(partial, fs, lanes), CanConfig(bitrate));
            SelfTest.Check(incResult.Error == null && incResult.Rows.Count == 1
                && incResult.Rows[0].Kind == "error"
                && incResult.Rows[0].Text == "CAN frame incomplete - the capture ends in the data field",
                "can incomplete: the capture ends mid-data -> the honest row naming the field",
                incResult.Error ?? incResult.Rows[0].Text);
            var quiet = new uint[2000];
            for (int i = 0; i < quiet.Length; i++) quiet[i] = 1u;
            DecoderResult idleResult = can.Decode(new LogicCapture(quiet, fs, lanes), CanConfig(bitrate));
            SelfTest.Check(idleResult.Error == null && idleResult.Rows.Count == 0,
                "can idle: a quiet bus -> zero rows, no error (the honest empty)");

            // ---- refusals + fuzz -------------------------------------------------------
            SelfTest.Check(can.Decode(new LogicCapture(CanWireLevel(new[] { golden }), fs, lanes),
                    CanConfigText("abc")).Error != null
                && can.Decode(new LogicCapture(CanWireLevel(new[] { golden }), fs, lanes),
                    new DecoderConfig()).Error != null
                && can.Decode(new LogicCapture(CanWireLevel(new[] { golden }), fs, lanes),
                    CanConfigText("600000")).Error != null,
                "can refusals: a non-numeric bitrate, an unmapped pin, a bitrate faster than half the capture rate (2 samples per bit) -> honest Errors (no throw)");
            var fuzzRandom = new Random(20260923);
            int fuzzProblems = 0;
            for (int round = 0; round < 12; round++)
            {
                var words = new uint[4096];
                for (int i = 0; i < words.Length; i++) words[i] = (uint)fuzzRandom.Next();
                DecoderResult noise = can.Decode(new LogicCapture(words, fs, lanes), CanConfig(bitrate));
                if (noise.Error != null) { fuzzProblems++; continue; }
                foreach (DecoderRow row in noise.Rows)
                {
                    if (row.StartSeconds < 0 || row.EndSeconds > words.Length / fs + 1e-9)
                    {
                        fuzzProblems++;
                    }
                }
            }
            SelfTest.Check(fuzzProblems == 0,
                "can fuzz: 12 random captures - zero errors, every row span inside the capture",
                fuzzProblems + " problems");
        }

        // ---- fixtures (the mirror's builders, transcribed 1:1) -----------------

        private sealed class CanFixture
        {
            public int Id;
            public bool Ext;
            public bool Rtr;
            public int Dlc;
            public int[] Data = new int[0];
            public bool Ack = true;
            public int CrcOverride = -1;
            /// <summary>Ordinal into the stuff positions (-1 = none).</summary>
            public int FlipStuff = -1;
            /// <summary>EOF bit index to force dominant (-1 = none).</summary>
            public int BreakEof = -1;
        }

        private static void AppendBits(List<int> bits, int value, int width)
        {
            for (int i = width - 1; i >= 0; i--)
            {
                bits.Add((value >> i) & 1);
            }
        }

        /// <summary>The UNSTUFFED field bits, SOF..data - exactly the
        /// CRC-15 coverage.</summary>
        private static List<int> FrameFields(int id, bool ext, bool rtr, int dlc,
            int[] data)
        {
            var bits = new List<int> { 0 };                        // SOF
            if (ext)
            {
                AppendBits(bits, id >> 18, 11);                    // base id
                bits.Add(1);                                       // SRR
                bits.Add(1);                                       // IDE: extended
                AppendBits(bits, id & 0x3FFFF, 18);
                bits.Add(rtr ? 1 : 0);                             // RTR
                bits.Add(0);                                       // r1
            }
            else
            {
                AppendBits(bits, id, 11);
                bits.Add(rtr ? 1 : 0);                             // RTR
                bits.Add(0);                                       // IDE: standard
            }
            bits.Add(0);                                           // r0
            AppendBits(bits, dlc, 4);
            if (!rtr)
            {
                foreach (int value in data) AppendBits(bits, value, 8);
            }
            return bits;
        }

        /// <summary>The UNSTUFFED frame bits, SOF..CRC sequence (the CRC
        /// computed with CanWire.Crc15 unless overridden).</summary>
        private static List<int> FrameBits(int id, bool ext, bool rtr, int dlc,
            int[] data, int crcOverride)
        {
            List<int> bits = FrameFields(id, ext, rtr, dlc, data);
            AppendBits(bits, crcOverride >= 0 ? crcOverride : CanWire.Crc15(bits), 15);
            return bits;
        }

        /// <summary>The transmitter: after 5 identical kept bits insert
        /// the complement; records the stuff positions.</summary>
        private static List<int> StuffBits(List<int> frameBits, List<int> stuffPositions)
        {
            var stuffed = new List<int>();
            int run = 0;
            int last = -1;
            foreach (int bit in frameBits)
            {
                if (run == 5)
                {
                    stuffed.Add(1 - last);
                    stuffPositions.Add(stuffed.Count - 1);
                    run = 0;
                }
                stuffed.Add(bit);
                if (bit == last) run++;
                else { run = 1; last = bit; }
            }
            return stuffed;
        }

        /// <summary>Renders frames to lane levels at 8 samples per bit
        /// (1 MS/s, 125 kbit/s): a 100-sample idle lead, 2 idle bit
        /// times between frames, a 100-sample tail. 1 = recessive
        /// (high), 0 = dominant (low).</summary>
        private static uint[] CanWireLevel(CanFixture[] frames)
        {
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            for (int f = 0; f < frames.Length; f++)
            {
                CanFixture frame = frames[f];
                if (f > 0)
                {
                    for (int i = 0; i < 16; i++) levels.Add(1);
                }
                var stuffPositions = new List<int>();
                List<int> stuffed = StuffBits(
                    FrameBits(frame.Id, frame.Ext, frame.Rtr, frame.Dlc, frame.Data,
                        frame.CrcOverride), stuffPositions);
                if (frame.FlipStuff >= 0 && stuffPositions.Count > 0)
                {
                    int at = stuffPositions[frame.FlipStuff];
                    stuffed[at] ^= 1;
                }
                // the fixed-form tail (never stuffed)
                var tail = new List<int> { 1, frame.Ack ? 0 : 1, 1 };
                for (int i = 0; i < 7; i++) tail.Add(1);           // EOF
                if (frame.BreakEof >= 0) tail[3 + frame.BreakEof] = 0;
                for (int i = 0; i < 3; i++) tail.Add(1);           // intermission
                foreach (int bit in stuffed)
                {
                    for (int r = 0; r < 8; r++) levels.Add(bit);
                }
                foreach (int bit in tail)
                {
                    for (int r = 0; r < 8; r++) levels.Add(bit);
                }
            }
            for (int i = 0; i < 100; i++) levels.Add(1);
            var words = new uint[levels.Count];
            for (int i = 0; i < words.Length; i++)
            {
                words[i] = levels[i] == 0 ? 0u : 1u;
            }
            return words;
        }

        // ---- configs ------------------------------------------------------------

        private static DecoderConfig CanConfig(long bitrate)
        {
            var config = new DecoderConfig();
            config.MapPin(CanWireDecoder.RxPin, 0);
            config.SetOption(CanWireDecoder.BitrateOption,
                bitrate.ToString(CultureInfo.InvariantCulture));
            return config;
        }

        private static DecoderConfig CanConfigText(string bitrate)
        {
            var config = new DecoderConfig();
            config.MapPin(CanWireDecoder.RxPin, 0);
            config.SetOption(CanWireDecoder.BitrateOption, bitrate);
            return config;
        }
    }


    // ====================================================================
    // E4.7 (R157): the modulation family (PM/FSK/BPSK/ASK/Sum on the
    // recipe engine - arbitrary sub-recipe modulators, the roadmap's
    // creative angle vs the competitors' fixed shape lists) + the
    // phase-continuous LIST sweep. Goldens are the Python mirror's
    // output, computed BEFORE the code (mirror_r157.py - which first
    // caught two of its own fixture bugs: a stateless square modulator
    // that restarted at index 0 on every chunk, and an unwrapped-phase
    // reference that broke its own formula match at 1e-12). House style:
    // property checks with tolerance bands, exact checks where the math
    // is exact, and formula re-implementation for the phase engines (the
    // R155b lesson: the test is a second implementation).
    // ====================================================================

    internal static class ModulationFamilyTests
    {
        public static void Run()
        {
            SelfTest.Section("Signal modulation family + list sweep (E4.7)");

            const double fs = 10000;

            // ---- PM -----------------------------------------------------------
            var pm90 = ModulatedSignal.Pm(10000, 100, 1,
                new ArbitrarySignal(new double[] { 1 }, 10000, true), 90);
            double[] pmOut = pm90.Generate(1000);
            double pmDiff = 0;
            for (int i = 0; i < pmOut.Length; i++)
            {
                double want = Math.Sin(2.0 * Math.PI * 100.0 * (i + 1) / fs + Math.PI / 2.0);
                double diff = Math.Abs(pmOut[i] - want);
                if (diff > pmDiff) pmDiff = diff;
            }
            SelfTest.Check(pmDiff < 1e-9,
                "pm: dev 90 deg + constant +1 -> exactly cos(2*pi*f*t) (formula re-implementation, max diff "
                + pmDiff.ToString("E2") + ")");
            var pm0 = ModulatedSignal.Pm(10000, 100, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1), 0);
            SelfTest.Check(Math.Abs(Rms(pm0.Generate(1000)) - 1.0 / Math.Sqrt(2)) < 0.001,
                "pm: deviation 0 == pure carrier RMS (the modulator is ignored)");

            // ---- FSK (CPFSK) ----------------------------------------------------
            var fsk = ModulatedSignal.Fsk(10000, 100, 300, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1));
            double[] fskOut = fsk.Generate(1000);
            int markCycles = CountRisingEdges(Slice(fskOut, 0, 500));
            int spaceCycles = CountRisingEdges(Slice(fskOut, 500, 1000));
            SelfTest.Check(markCycles >= 14 && markCycles <= 16
                && spaceCycles >= 4 && spaceCycles <= 6,
                "fsk: square modulator (mark first half) -> ~15 cycles at 300 Hz, ~5 at 100 Hz (the selected frequency is on the wire): "
                + markCycles + "/" + spaceCycles);
            // CPFSK: the phase integrates the selected frequency - the test-side
            // second implementation (a phase jump anywhere breaks the match)
            var fsk2 = ModulatedSignal.Fsk(10000, 100, 300, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1));
            double[] fsk2Out = fsk2.Generate(1000);
            double[] squareRef = new SignalGenerator(10000,
                new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1).Generate(1000);
            double phase = 0;
            double fskDiff = 0;
            for (int i = 0; i < 1000; i++)
            {
                double f = squareRef[i] >= 0 ? 300.0 : 100.0;
                phase += 2.0 * Math.PI * f / fs;
                phase -= 2.0 * Math.PI * Math.Floor(phase / (2.0 * Math.PI));
                double diff = Math.Abs(fsk2Out[i] - Math.Sin(phase));
                if (diff > fskDiff) fskDiff = diff;
            }
            SelfTest.Check(fskDiff < 1e-9,
                "fsk: CPFSK - the phase integrates the selected frequency and never jumps (formula match "
                + fskDiff.ToString("E2") + ")");

            // ---- BPSK -------------------------------------------------------------
            var bpsk = ModulatedSignal.Bpsk(10000, 100, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1));
            double[] bpOut = bpsk.Generate(1000);
            double anti = 0;
            for (int i = 0; i < 500; i++)
            {
                double diff = Math.Abs(bpOut[i] + bpOut[i + 500]);
                if (diff > anti) anti = diff;
            }
            SelfTest.Check(anti < 1e-9,
                "bpsk: 5 carrier cycles per bit -> the second bit is the exact negation of the first (pi shift, anti-symmetry "
                + anti.ToString("E2") + ")");

            // ---- ASK -----------------------------------------------------------------
            var ook = ModulatedSignal.Ask(10000, 100, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1), 1);
            double[] ookOut = ook.Generate(1000);
            bool lowZero = true;
            for (int i = 500; i < 1000; i++)
            {
                if (ookOut[i] != 0.0) { lowZero = false; break; }
            }
            SelfTest.Check(lowZero,
                "ask: depth 1 (OOK) - the low half is EXACTLY zero");
            SelfTest.Check(Math.Abs(Rms(Slice(ookOut, 0, 500)) - 1.0 / Math.Sqrt(2)) < 0.001,
                "ask: depth 1 (OOK) - the high half is the full carrier");
            var askHalf = ModulatedSignal.Ask(10000, 100, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1), 0.5);
            double askRms = Rms(askHalf.Generate(1000));
            SelfTest.Check(Math.Abs(askRms - Math.Sqrt(0.3125)) < 0.01,
                "ask: depth 0.5 - high half A, low half 0.5A -> RMS = sqrt((0.5+0.125)/2) = 0.5590: " + askRms.ToString("F4"));

            // ---- Sum --------------------------------------------------------------------
            var sum = new SumSignal(10000, 100, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1), 0.5);
            double[] sumOut = sum.Generate(1000);
            double[] sumSquare = new SignalGenerator(10000,
                new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1).Generate(1000);
            double sumDiff = 0;
            for (int i = 0; i < 1000; i++)
            {
                double want = Math.Sin(2.0 * Math.PI * 100.0 * (i + 1) / fs) + 0.5 * sumSquare[i];
                double diff = Math.Abs(sumOut[i] - want);
                if (diff > sumDiff) sumDiff = diff;
            }
            SelfTest.Check(sumDiff < 1e-9,
                "sum: carrier sine + 0.5x square, sample-exact (formula match " + sumDiff.ToString("E2") + ")");

            // ---- list sweep -----------------------------------------------------------------
            var list = new ListSweepGenerator(10000, new[] { 100.0, 200.0, 400.0 }, 0.05, 1, 0);
            double[] listOut = list.Generate(2000);
            int w0 = CountRisingEdges(Slice(listOut, 0, 500));
            int w1 = CountRisingEdges(Slice(listOut, 500, 1000));
            int w2 = CountRisingEdges(Slice(listOut, 1000, 1500));
            int w3 = CountRisingEdges(Slice(listOut, 1500, 2000));
            SelfTest.Check(w0 >= 4 && w0 <= 6 && w1 >= 9 && w1 <= 11 && w2 >= 19 && w2 <= 21
                && w3 >= 4 && w3 <= 6,
                "list sweep: [100, 200, 400] x 0.05 s -> ~5/10/20 cycles per window, then the list LOOPS (~5 again): "
                + w0 + "/" + w1 + "/" + w2 + "/" + w3);
            var listA = new ListSweepGenerator(10000, new[] { 100.0, 200.0, 400.0 }, 0.05, 1, 0);
            double[] oneChunk = listA.Generate(2000);
            var listB = new ListSweepGenerator(10000, new[] { 100.0, 200.0, 400.0 }, 0.05, 1, 0);
            double[] twoChunks = new double[2000];
            double[] first = listB.Generate(700);
            double[] rest = listB.Generate(1300);
            for (int i = 0; i < first.Length; i++) twoChunks[i] = first[i];
            for (int i = 0; i < rest.Length; i++) twoChunks[700 + i] = rest[i];
            bool listChunkOk = true;
            for (int i = 0; i < 2000; i++)
            {
                if (oneChunk[i] != twoChunks[i]) { listChunkOk = false; break; }
            }
            SelfTest.Check(listChunkOk,
                "list sweep: deterministic + chunk-continuous (700+1300 == 2000, exact)");
            double[] mutable = { 100.0, 200.0, 400.0 };
            var protect = new ListSweepGenerator(10000, mutable, 0.05, 1, 0);
            // R157a: probe INSIDE the mutated point's dwell (sample 1050;
            // dwell = 500). The first draft compared chunk 2's [9] with
            // chunk 1's [9] - forgetting the source is STATEFUL (the very
            // property the previous check pins), so those were DIFFERENT
            // absolute samples (9 vs 19, 12 mrad apart) and the check could
            // never pass. Here: one full run, mutate, Reset, regenerate -
            // an aliased table would bend the third dwell and differ.
            double[] run1 = protect.Generate(1051);
            double before = run1[1050];
            mutable[2] = 999.0;
            protect.Reset();
            double[] run2 = protect.Generate(1051);
            SelfTest.Check(run2[1050] == before,
                "list sweep: the frequency table is defensively copied (mutation cannot reach the source)");

            // ---- PM chunk continuity ------------------------------------------------------------
            var pmA = ModulatedSignal.Pm(10000, 100, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1), 45);
            double[] pmOne = pmA.Generate(1000);
            var pmB = ModulatedSignal.Pm(10000, 100, 1,
                new SignalGenerator(10000, new[] { new Tone(10, 1, 0, WaveShape.Square, 0.5) }, 0, 0, 1), 45);
            double[] pmTwoA = pmB.Generate(400);
            double[] pmTwoB = pmB.Generate(600);
            bool pmChunkOk = true;
            for (int i = 0; i < 400; i++)
            {
                if (pmOne[i] != pmTwoA[i]) { pmChunkOk = false; break; }
            }
            for (int i = 0; i < 600; i++)
            {
                if (pmOne[400 + i] != pmTwoB[i]) { pmChunkOk = false; break; }
            }
            SelfTest.Check(pmChunkOk, "pm: deterministic + chunk-continuous (400+600 == 1000, exact)");

            // ---- the honest refusals --------------------------------------------------------------
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
                { ModulatedSignal.Fsk(10000, 100, 6000, 1, new ArbitrarySignal(new double[] { 1 }, 10000, true)); },
                "fsk: mark at Nyquist refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
                { ModulatedSignal.Ask(10000, 100, 1, new ArbitrarySignal(new double[] { 1 }, 10000, true), 1.5); },
                "ask: depth 1.5 refused");
            SelfTest.CheckThrows<ArgumentNullException>(delegate
                { new SumSignal(10000, 100, 1, null, 0.5); },
                "sum: null second signal refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
                { new ListSweepGenerator(10000, new double[0], 0.05, 1, 0); },
                "list sweep: empty list refused");

            // ---- the recipe layer: round-trip + describe + validate + factory ----------
            var family = new List<SignalRecipe>();
            var pmRecipe = new SignalRecipe();
            pmRecipe.Kind = SignalRecipeKind.Pm;
            pmRecipe.SampleRateHz = 48000;
            pmRecipe.CarrierHz = 1000;
            pmRecipe.CarrierAmplitude = 1;
            pmRecipe.PhaseDeviationDeg = 90;
            pmRecipe.Modulator = SimpleToneRecipe(48000, 10);
            family.Add(pmRecipe);
            var fskRecipe = new SignalRecipe();
            fskRecipe.Kind = SignalRecipeKind.Fsk;
            fskRecipe.SampleRateHz = 48000;
            fskRecipe.CarrierHz = 100;
            fskRecipe.MarkHz = 1000;
            fskRecipe.CarrierAmplitude = 1;
            fskRecipe.Modulator = SimpleToneRecipe(48000, 10);
            family.Add(fskRecipe);
            var bpskRecipe = new SignalRecipe();
            bpskRecipe.Kind = SignalRecipeKind.Bpsk;
            bpskRecipe.SampleRateHz = 48000;
            bpskRecipe.CarrierHz = 1000;
            bpskRecipe.CarrierAmplitude = 1;
            bpskRecipe.Modulator = SimpleToneRecipe(48000, 10);
            family.Add(bpskRecipe);
            var askRecipe = new SignalRecipe();
            askRecipe.Kind = SignalRecipeKind.Ask;
            askRecipe.SampleRateHz = 48000;
            askRecipe.CarrierHz = 1000;
            askRecipe.CarrierAmplitude = 1;
            askRecipe.Depth = 1;
            askRecipe.Modulator = SimpleToneRecipe(48000, 10);
            family.Add(askRecipe);
            var sumRecipe = new SignalRecipe();
            sumRecipe.Kind = SignalRecipeKind.Sum;
            sumRecipe.SampleRateHz = 48000;
            sumRecipe.CarrierHz = 1000;
            sumRecipe.CarrierAmplitude = 1;
            sumRecipe.SumWeight = 0.5;
            sumRecipe.Modulator = SimpleToneRecipe(48000, 10);
            family.Add(sumRecipe);
            var listRecipe = new SignalRecipe();
            listRecipe.Kind = SignalRecipeKind.Sweep;
            listRecipe.SampleRateHz = 48000;
            listRecipe.SweepMode = SweepMode.List;
            listRecipe.SweepListHz = new[] { 100.0, 200.0, 400.0 };
            listRecipe.SweepDwellSec = 0.05;
            family.Add(listRecipe);

            bool roundTripOk = true;
            string roundTripDetail = "";
            foreach (SignalRecipe recipe in family)
            {
                SignalRecipe back = SignalRecipe.FromDict(recipe.ToDict());
                if (back.Kind != recipe.Kind
                    || back.CarrierHz != recipe.CarrierHz
                    || back.MarkHz != recipe.MarkHz
                    || back.PhaseDeviationDeg != recipe.PhaseDeviationDeg
                    || back.SumWeight != recipe.SumWeight
                    || back.SweepDwellSec != recipe.SweepDwellSec
                    || back.SweepListHz.Length != recipe.SweepListHz.Length)
                {
                    roundTripOk = false;
                    roundTripDetail = recipe.Kind.ToString();
                    break;
                }
                for (int i = 0; i < recipe.SweepListHz.Length; i++)
                {
                    if (back.SweepListHz[i] != recipe.SweepListHz[i]) { roundTripOk = false; }
                }
                if (recipe.Modulator != null
                    && (back.Modulator == null || back.Modulator.Tones.Count != 1))
                {
                    roundTripOk = false;
                }
            }
            SelfTest.Check(roundTripOk,
                "recipe round-trip: pm/fsk/bpsk/ask/sum/sweep-list survive ToDict->FromDict with every new field",
                roundTripDetail);
            SelfTest.Check(pmRecipe.Describe() == "PM 1000 Hz carrier, \u00b190\u00b0 @ 48000 Hz"
                && fskRecipe.Describe() == "FSK 100/1000 Hz @ 48000 Hz"
                && bpskRecipe.Describe() == "BPSK 1000 Hz carrier @ 48000 Hz"
                && askRecipe.Describe() == "ASK 1000 Hz carrier, depth 1 @ 48000 Hz"
                && sumRecipe.Describe() == "Sum 1000 Hz carrier + 0.5x signal @ 48000 Hz"
                && listRecipe.Describe() == "Sweep list 3 points, 0.05 s dwell @ 48000 Hz",
                "recipe describe: the exact goldens for the new kinds (pm "
                + pmRecipe.Describe() + " | " + listRecipe.Describe() + ")");

            var noModulator = new SignalRecipe();
            noModulator.Kind = SignalRecipeKind.Pm;
            noModulator.SampleRateHz = 48000;
            noModulator.CarrierHz = 1000;
            var badMark = new SignalRecipe();
            badMark.Kind = SignalRecipeKind.Fsk;
            badMark.SampleRateHz = 48000;
            badMark.CarrierHz = 100;
            badMark.MarkHz = 30000;
            badMark.Modulator = SimpleToneRecipe(48000, 10);
            var badDepth = new SignalRecipe();
            badDepth.Kind = SignalRecipeKind.Ask;
            badDepth.SampleRateHz = 48000;
            badDepth.CarrierHz = 1000;
            badDepth.Depth = 1.5;
            badDepth.Modulator = SimpleToneRecipe(48000, 10);
            var badWeight = new SignalRecipe();
            badWeight.Kind = SignalRecipeKind.Sum;
            badWeight.SampleRateHz = 48000;
            badWeight.CarrierHz = 1000;
            badWeight.SumWeight = -1;
            badWeight.Modulator = SimpleToneRecipe(48000, 10);
            var emptyList = new SignalRecipe();
            emptyList.Kind = SignalRecipeKind.Sweep;
            emptyList.SampleRateHz = 48000;
            emptyList.SweepMode = SweepMode.List;
            emptyList.SweepDwellSec = 0.05;
            var zeroDwell = new SignalRecipe();
            zeroDwell.Kind = SignalRecipeKind.Sweep;
            zeroDwell.SampleRateHz = 48000;
            zeroDwell.SweepMode = SweepMode.List;
            zeroDwell.SweepListHz = new[] { 100.0 };
            SelfTest.Check(noModulator.Validate() != null
                && badMark.Validate() != null
                && badDepth.Validate() != null
                && badWeight.Validate() != null
                && emptyList.Validate() != null
                && zeroDwell.Validate() != null,
                "recipe validate: the honest rejections (no modulator, FSK mark at Nyquist, ASK depth 1.5, negative sum weight, empty list, zero dwell)");
            bool factoryOk = true;
            string factoryDetail = "";
            foreach (SignalRecipe recipe in family)
            {
                if (recipe.Validate() != null) { factoryOk = false; factoryDetail = "validation"; break; }
                ISampleSource source = SignalFactory.Create(recipe);
                if (source.Generate(32).Length != 32) { factoryOk = false; factoryDetail = recipe.Kind.ToString(); }
            }
            SelfTest.Check(factoryOk,
                "recipe factory: every new kind builds and generates (polymorphic ISampleSource)",
                factoryDetail);
        }

        private static SignalRecipe SimpleToneRecipe(double sampleRateHz, double toneHz)
        {
            var recipe = new SignalRecipe();
            recipe.Kind = SignalRecipeKind.Tones;
            recipe.SampleRateHz = sampleRateHz;
            recipe.Tones.Add(new ToneRecipe { FrequencyHz = toneHz, Amplitude = 1 });
            return recipe;
        }

        private static double Rms(double[] x)
        {
            double acc = 0;
            foreach (double v in x) { acc += v * v; }
            return Math.Sqrt(acc / x.Length);
        }

        private static int CountRisingEdges(double[] x)
        {
            int count = 0;
            for (int i = 1; i < x.Length; i++)
            {
                if (x[i - 1] <= 0 && x[i] > 0) count++;
            }
            return count;
        }

        private static double[] Slice(double[] x, int start, int end)
        {
            var part = new double[end - start];
            for (int i = 0; i < part.Length; i++) part[i] = x[start + i];
            return part;
        }
    }


    // ====================================================================
    // E4.7 (R158): the spectrum markers suite - delta markers, the
    // marker table, next-peak left/right by TRUE TOPOGRAPHIC PROMINENCE
    // (the mountaineer's definition - the competitors' "peak excursion"
    // is the flat shortcut), and max/min-hold over successive analyses.
    // Goldens are the Python mirror's output, computed BEFORE the code
    // (mirror_r158.py - which first caught three of its own fixture
    // bugs: a chasm-ringed saddle that made the saddle itself a legit
    // 92 dB peak (real spectra have smooth skirts), a hand-arithmetic
    // slip on the plateau's floor, and a "growth" to -3 dB which is
    // SMALLER than 0 dB).
    // ====================================================================

    internal static class SpectrumMarkerTests
    {
        public static void Run()
        {
            SelfTest.Section("Spectrum markers - prominence, deltas, hold (E4.7)");

            // ---- the fixture spectrum (the mirror's, 1:1): fs 64000,
            // N 128 -> 500 Hz bins; A the giant, a smooth skirt down to
            // an -8 dB saddle, C the shoulder, a deep valley, B, a
            // 3-bin plateau, D.
            const double fs = 64000;
            const int n = 128;
            const double binHz = fs / n;
            var db = new double[65];
            for (int k = 0; k < 65; k++) db[k] = -100.0;
            db[10] = 0.0;       // A - the giant
            db[11] = -4.0;      // smooth skirt down to the saddle
            db[12] = -8.0;      // the saddle between A and C
            db[13] = -6.5;
            db[14] = -5.0;      // C - A's shoulder (prominence 3)
            db[15] = -7.0;
            db[16] = -20.0;
            db[17] = -60.0;
            for (int k = 18; k < 40; k++) db[k] = -90.0;
            db[40] = -20.0;     // B
            db[50] = -25.0; db[51] = -25.0; db[52] = -25.0;   // the plateau
            db[60] = -30.0;     // D

            // ---- prominence (the mirror's goldens) ------------------------
            SelfTest.Check(SpectrumPeakSearch.Prominence(db, 10) == 100.0,
                "prominence: the giant A walks to both edges -> 100.0 (height above the floor)");
            SelfTest.Check(SpectrumPeakSearch.Prominence(db, 14) == 3.0,
                "prominence: the shoulder C (-5 dB on A's skirt, -8 dB saddle) is EXACTLY 3.0 - the classic shoulder case");
            SelfTest.Check(SpectrumPeakSearch.Prominence(db, 40) == 70.0,
                "prominence: B (-20 dB above the -90 valley) = 70.0");
            SelfTest.Check(SpectrumPeakSearch.Prominence(db, 52) == 75.0,
                "prominence: the plateau's right edge (52) is the peak, 75.0 (-25 above the -100 floor beside it)");
            SelfTest.Check(SpectrumPeakSearch.Prominence(db, 60) == 70.0,
                "prominence: D (-30 dB above the floor) = 70.0");

            // ---- the peak searches -----------------------------------------
            SelfTest.Check(SpectrumPeakSearch.NextPeakRight(db, 10, 6) == 40,
                "next-peak right (excursion 6): the shoulder C is FILTERED, the next real peak is B at bin 40");
            SelfTest.Check(SpectrumPeakSearch.NextPeakRight(db, 10, 2) == 14,
                "next-peak right (excursion 2): the shoulder C (prominence 3) is KEPT - bin 14");
            SelfTest.Check(SpectrumPeakSearch.NextPeakRight(db, 10, 80) == -1,
                "next-peak right (excursion 80): nothing qualifies -> -1");
            SelfTest.Check(SpectrumPeakSearch.NextPeakLeft(db, 40, 6) == 10,
                "next-peak left from B (excursion 6) -> A at bin 10");
            SelfTest.Check(SpectrumPeakSearch.NextPeakLeft(db, 10, 6) == -1,
                "next-peak left from A (excursion 6) -> nothing to the left -> -1");
            SelfTest.Check(SpectrumPeakSearch.NextPeakRight(db, 40, 6) == 52,
                "next-peak right from B (excursion 6) -> the PLATEAU's right edge 52 (deterministic, documented)");
            SelfTest.Check(SpectrumPeakSearch.HighestPeak(db, 6) == 10,
                "highest peak (excursion 6) -> A at bin 10");
            SelfTest.Check(SpectrumPeakSearch.HighestPeak(db, 1000) == -1,
                "highest peak (excursion 1000) -> none -> -1");

            // ---- the marker table --------------------------------------------
            var set = new SpectrumMarkerSet();
            int m1 = set.Add(5000);
            int m2 = set.Add(7100);
            int m3 = set.Add(30000);
            SelfTest.Check(m1 == 1 && m2 == 2 && m3 == 3,
                "marker table: add returns 1-based numbers 1, 2, 3");
            SelfTest.Check(set.Remove(2) && set.Count == 2
                && set.Markers[0].Number == 1 && set.Markers[1].Number == 3,
                "marker table: remove leaves the others' numbers untouched");
            int m4 = set.Add(900);
            SelfTest.Check(m4 == 2,
                "marker table: the freed number is REUSED (the lowest free)");
            for (int k = 4; k <= 12; k++) set.Add(1000 * k);
            SelfTest.Check(set.Count == SpectrumMarkerSet.Capacity && set.Add(99999) == -1,
                "marker table: capacity 12 (M1..M12) - the 13th is refused (-1)");
            SpectrumMarkerSet roundTrip = SpectrumMarkerSet.FromDict(set.ToDict());
            bool roundTripOk = roundTrip.Count == 12;
            if (roundTripOk)
            {
                foreach (SpectrumMarker marker in set.Markers)
                {
                    SpectrumMarker back = null;
                    foreach (SpectrumMarker candidate in roundTrip.Markers)
                    {
                        if (candidate.Number == marker.Number) { back = candidate; break; }
                    }
                    if (back == null || back.FrequencyHz != marker.FrequencyHz
                        || back.Enabled != marker.Enabled)
                    {
                        roundTripOk = false;
                        break;
                    }
                }
            }
            SelfTest.Check(roundTripOk,
                "marker table: the dict round-trip keeps number, frequency and enabled");

            // ---- the readout + delta (a hand-built result, the mirror's) -----
            var result = new SpectrumResult();
            result.Length = n;
            result.SampleRateHz = fs;
            result.BinWidthHz = binHz;
            result.Frequencies = new double[65];
            result.Amplitudes = new double[65];
            for (int k = 0; k < 65; k++)
            {
                result.Frequencies[k] = k * binHz;
                result.Amplitudes[k] = Math.Pow(10.0, db[k] / 20.0);
            }
            result.Db = db;
            var at7100 = SpectrumMarkers.Read(result, new SpectrumMarker { Number = 1, FrequencyHz = 7100 });
            SelfTest.Check(at7100.SnappedHz == 7000 && at7100.Db == -5.0,
                "readout: a marker at 7100 Hz snaps to bin 14 (7 kHz, -5 dB) - the fs/N quantization is REPORTED, never hidden");
            SelfTest.Check(Math.Abs(at7100.Amplitude - Math.Pow(10.0, -5.0 / 20.0)) < 1e-12,
                "readout: the linear amplitude at the bin = 10^(dB/20)");
            var atEdge = SpectrumMarkers.Read(result, new SpectrumMarker { Number = 2, FrequencyHz = 90000 });
            SelfTest.Check(atEdge.SnappedHz == 32000,
                "readout: out-of-span clamps to the last bin (honest, no throw)");
            SpectrumDeltaReadout delta = SpectrumMarkers.Delta(result,
                new SpectrumMarker { Number = 1, FrequencyHz = 5000 },
                new SpectrumMarker { Number = 3, FrequencyHz = 30000 });
            SpectrumDeltaReadout deltaB = SpectrumMarkers.Delta(result,
                new SpectrumMarker { Number = 1, FrequencyHz = 5000 },
                new SpectrumMarker { Number = 2, FrequencyHz = 20000 });
            // R158a: the first draft kept the mirror's ISOLATED-arithmetic
            // literal (-20.0 dB) while reading the FIXTURE - where 30 kHz is
            // D at -30.0 dB (B holds the -20, at 20 kHz). The implementation
            // was right; the expectation now reads the fixture, and B is
            // pinned alongside so the -20 dB case is kept at the RIGHT marker.
            SelfTest.Check(delta.DeltaHz == 25000 && Math.Abs(delta.DeltaDb - (-30.0)) < 1e-9
                && deltaB.DeltaHz == 15000 && Math.Abs(deltaB.DeltaDb - (-20.0)) < 1e-9,
                "delta: D (30 kHz, -30 dB) vs A -> +25000 Hz, -30.0 dB; B (20 kHz, -20 dB) vs A -> +15000 Hz, -20.0 dB (signs preserved)");

            // ---- the readout integration (chains the already-pinned analyzer) -
            const double ifs = 32768;
            var samples = new double[4096];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = Math.Sin(2.0 * Math.PI * 1000.0 * i / ifs)
                    + 0.5 * Math.Sin(2.0 * Math.PI * 3000.0 * i / ifs);
            }
            SpectrumResult live = SpectrumAnalyzer.Analyze(samples, ifs, WindowKind.Rect, 8);
            var fundamental = SpectrumMarkers.Read(live, new SpectrumMarker { Number = 1, FrequencyHz = 1000 });
            var third = SpectrumMarkers.Read(live, new SpectrumMarker { Number = 2, FrequencyHz = 3000 });
            SelfTest.Check(Math.Abs(fundamental.SnappedHz - 1000.0) < 1e-9
                && Math.Abs(fundamental.Db - 0.0) < 0.05
                && Math.Abs(third.Db - (-6.0206)) < 0.05,
                "readout integration: a live 1 kHz + 3 kHz pair - markers read 0 dB and -6.02 dB at the exact bins (chains the analyzer's pinned amplitudes)");

            // ---- max/min hold ----------------------------------------------------
            var maxHold = new SpectrumHold(SpectrumHoldKind.Max);
            bool feed1 = maxHold.Feed(result);
            var grown = (double[])db.Clone();
            grown[10] = 3.0;    // A GROWS past its old 0 dB
            grown[14] = -9.0;   // C shrinks
            var grownResult = new SpectrumResult();
            grownResult.Length = n;
            grownResult.SampleRateHz = fs;
            grownResult.BinWidthHz = binHz;
            grownResult.Db = grown;
            bool feed2 = maxHold.Feed(grownResult);
            double[] held = maxHold.TraceDb;
            SelfTest.Check(feed1 && feed2 && held[10] == 3.0 && held[14] == -5.0
                && maxHold.Frames == 2,
                "max hold: feeds return True; the trace keeps the per-bin MAX (A's new +3 dB wins, C's dip is ignored)");
            var shortResult = new SpectrumResult();
            shortResult.Length = 64;
            shortResult.SampleRateHz = fs;
            shortResult.BinWidthHz = binHz;
            shortResult.Db = new double[50];
            bool feed3 = maxHold.Feed(shortResult);
            SelfTest.Check(!feed3 && maxHold.Frames == 1 && maxHold.TraceDb.Length == 50,
                "max hold: a length change means the bins changed MEANING -> auto-restart and the feed returns False");
            var minHold = new SpectrumHold(SpectrumHoldKind.Min);
            minHold.Feed(result);
            minHold.Feed(grownResult);
            SelfTest.Check(minHold.TraceDb[14] == -9.0,
                "min hold: the trace keeps the per-bin MIN (C's -9 beats -5)");
            double[] mutationProbe = maxHold.TraceDb;
            mutationProbe[0] = 123.0;
            SelfTest.Check(maxHold.TraceDb[0] != 123.0,
                "hold: TraceDb is a defensive copy (mutation cannot reach the hold)");
        }
    }


    // ====================================================================
    // E4.7 (R159): SEQUENCE + BURST - "the segment playlist (repeats/
    // waits/jumps) + N-cycle/gated output - ONE ENGINE, both features."
    // SequenceSource is the state machine; Burst is the SAME engine
    // configured [WAVE, WAIT, JUMP(0, count-1), WAIT(~forever)]. The
    // count pin 1..1,000,000 (the AFG31000 scan anchor); the steps cap
    // 512 (beyond BOTH scan anchors). Goldens are the Python mirror's
    // output, computed BEFORE the code (mirror_r159.py - which first
    // caught its own fixture bug: an idle-slice test that pointed at
    // the SECOND BURST window instead of a gap). Exactness rule
    // (the R158a lesson): every EXACT check is table-driven - no sine
    // formulas in exact comparisons; cycle checks are tolerance bands.
    // ====================================================================

    internal static class SequenceBurstTests
    {
        public static void Run()
        {
            SelfTest.Section("Sequence + burst - the playlist engine (E4.7)");

            // ---- the two-step playlist ------------------------------------
            var twoStep = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1),
                SequenceStep.Waveform(SignalGenerator.Sine(10000, 200, 1, 0, 1), 500, 1)
            });
            double[] twoOut = twoStep.Generate(4000);
            int[] w = new int[8];
            for (int i = 0; i < 8; i++) w[i] = CountRisingEdges(Slice(twoOut, i * 500, i * 500 + 500));
            SelfTest.Check(w[0] >= 4 && w[0] <= 6 && w[1] >= 9 && w[1] <= 11
                && w[0] == w[2] && w[0] == w[4] && w[0] == w[6],
                "sequence: 100 Hz step then 200 Hz step -> ~5/~10 cycles per window, and the playlist LOOPS (the pattern repeats): "
                + w[0] + "/" + w[1] + "/" + w[2]);

            // ---- repeats hold the budget + the source resets on re-entry --
            var budget = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(SignalGenerator.Sine(10000, 100, 1, 0, 1), 200, 3)
            });
            SelfTest.Check(budget.Generate(600).Length == 600,
                "sequence: 3 repeats x 200 samples = 600 (the budget holds)");
            var reentry = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(new ArbitrarySignal(new double[] { 1, 2, 3 }, 10000, true), 4, 1),
                SequenceStep.Waveform(new ArbitrarySignal(new double[] { 7, 8 }, 10000, true), 3, 1)
            });
            double[] loopTwice = reentry.Generate(14);
            bool loopEqual = true;
            for (int i = 0; i < 7; i++)
            {
                if (loopTwice[i] != loopTwice[7 + i]) { loopEqual = false; break; }
            }
            SelfTest.Check(loopEqual && loopTwice[0] == 1 && loopTwice[4] == 7,
                "sequence: the source RESETS on re-entry - loop 2 replays loop 1 exactly (table-exact)");

            // ---- wait steps: the idle level is EXACT -----------------------
            var waits = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1),
                SequenceStep.Wait(500, 0.25)
            });
            double[] waitOut = waits.Generate(2000);
            bool idleExact = true;
            for (int i = 500; i < 1000; i++) { if (waitOut[i] != 0.25) { idleExact = false; break; } }
            for (int i = 1500; i < 2000; i++) { if (waitOut[i] != 0.25) { idleExact = false; break; } }
            SelfTest.Check(idleExact,
                "sequence: wait steps emit the idle level EXACTLY (0.25 in the even windows, zero waveform leakage)");

            // ---- jumps: times=2 fires twice, then falls through ------------
            var jumper = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1),  // A
                SequenceStep.Jump(0, 2),                                                   // back to A, twice
                SequenceStep.Waveform(SignalGenerator.Sine(10000, 200, 1, 0, 1), 500, 1)   // B
            });
            double[] jumpOut = jumper.Generate(4000);
            int[] jw = new int[8];
            for (int i = 0; i < 8; i++) jw[i] = CountRisingEdges(Slice(jumpOut, i * 500, i * 500 + 500));
            SelfTest.Check(jw[0] >= 4 && jw[0] <= 6 && jw[1] >= 4 && jw[1] <= 6 && jw[2] >= 4 && jw[2] <= 6
                && jw[3] >= 9 && jw[3] <= 11 && jw[0] == jw[4] && jw[3] == jw[7],
                "sequence: JUMP(target, times) - A jumps back twice (A,A,A) then falls through to B, the playlist loops: "
                + jw[0] + "," + jw[1] + "," + jw[2] + "," + jw[3]);

            // ---- a short return ends the step early (documented) -----------
            var shortStep = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(new ArbitrarySignal(new double[] { 7, 8, 9 }, 10000, false), 10, 1),
                SequenceStep.Waveform(new ArbitrarySignal(new double[] { 1, 2, 3 }, 10000, true), 10, 1)
            });
            double[] shortOut = shortStep.Generate(13);
            double[] shortWant = { 7, 8, 9, 1, 2, 3, 1, 2, 3, 1, 2, 3, 1 };
            bool shortOk = true;
            for (int i = 0; i < 13; i++) { if (shortOut[i] != shortWant[i]) { shortOk = false; break; } }
            SelfTest.Check(shortOk,
                "sequence: a non-looping table's SHORT return ends its step early - 7,8,9 then the next step begins (never padded)");

            // ---- the no-progress guard -------------------------------------
            SelfTest.CheckThrows<InvalidOperationException>(delegate
            {
                var stuck = new SequenceSource(10000, new List<SequenceStep>
                {
                    SequenceStep.Jump(0, 1)
                });
                stuck.Generate(10);
            }, "sequence: an all-jump playlist throws (never a silent infinite loop)");

            // ---- chunk continuity at any cut --------------------------------
            var cutA = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(new ArbitrarySignal(new double[] { 1, 2, 3 }, 10000, true), 5, 1),
                SequenceStep.Waveform(new ArbitrarySignal(new double[] { 7, 8 }, 10000, true), 7, 1)
            });
            double[] whole = cutA.Generate(12);
            var cutB = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(new ArbitrarySignal(new double[] { 1, 2, 3 }, 10000, true), 5, 1),
                SequenceStep.Waveform(new ArbitrarySignal(new double[] { 7, 8 }, 10000, true), 7, 1)
            });
            double[] part1 = cutB.Generate(5);
            double[] part2 = cutB.Generate(7);
            bool chunkOk = part1.Length == 5 && part2.Length == 7;
            if (chunkOk)
            {
                for (int i = 0; i < 5; i++) { if (whole[i] != part1[i]) { chunkOk = false; break; } }
                for (int i = 0; i < 7; i++) { if (whole[5 + i] != part2[i]) { chunkOk = false; break; } }
            }
            SelfTest.Check(chunkOk, "sequence: chunk-continuous at any cut (5+7 == 12, exact)");

            // ---- BURST: the same engine, N-cycle gated ----------------------
            var burst = SequenceSource.Burst(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1000, 2, 0.0);
            double[] burstOut = burst.Generate(3000);
            int[] bw = new int[6];
            for (int i = 0; i < 6; i++) bw[i] = CountRisingEdges(Slice(burstOut, i * 500, i * 500 + 500));
            bool burstIdle = true;
            for (int i = 500; i < 1000; i++) { if (burstOut[i] != 0.0) { burstIdle = false; break; } }
            for (int i = 1500; i < 3000; i++) { if (burstOut[i] != 0.0) { burstIdle = false; break; } }
            SelfTest.Check(bw[0] >= 4 && bw[0] <= 6 && bw[1] == 0 && bw[2] >= 4 && bw[2] <= 6
                && bw[3] == 0 && bw[4] == 0 && bw[5] == 0 && burstIdle,
                "burst: 100 Hz x 0.05 s every 0.1 s, count 2 -> ~5 cycles, idle, ~5 cycles, then idle FOREVER (the count is honored): "
                + bw[0] + "," + bw[1] + "," + bw[2]);
            // R159b pins: the zero-times jump is a LEGITIMATE no-op, and
            // burst count 1 (which builds Jump(0, 0)) must gate exactly one
            // burst - the C# ctor had over-validating beyond the mirror
            // contract (times >= 1 + an eager all-jump rejection).
            var zeroJump = new SequenceSource(10000, new List<SequenceStep>
            {
                SequenceStep.Waveform(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1),
                SequenceStep.Jump(0, 0),   // fires zero times - falls through
                SequenceStep.Waveform(SignalGenerator.Sine(10000, 200, 1, 0, 1), 500, 1)
            });
            double[] zeroOut = zeroJump.Generate(1000);
            int zw0 = CountRisingEdges(Slice(zeroOut, 0, 500));
            int zw1 = CountRisingEdges(Slice(zeroOut, 500, 1000));
            SelfTest.Check(zw0 >= 4 && zw0 <= 6 && zw1 >= 9 && zw1 <= 11,
                "sequence: JUMP times 0 = an immediate no-op fall-through (A then B, no repeat): "
                + zw0 + "/" + zw1);
            var single = SequenceSource.Burst(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1000, 1, 0.0);
            double[] singleOut = single.Generate(3000);
            int[] sw = new int[6];
            for (int i = 0; i < 6; i++) sw[i] = CountRisingEdges(Slice(singleOut, i * 500, i * 500 + 500));
            SelfTest.Check(sw[0] >= 4 && sw[0] <= 6 && sw[1] == 0 && sw[2] == 0
                && sw[3] == 0 && sw[4] == 0 && sw[5] == 0,
                "burst: count 1 -> ONE burst then idle forever (the zero-times jump is legitimate): "
                + sw[0] + "," + sw[1] + "," + sw[2]);

            var burst25 = SequenceSource.Burst(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1000, 1, 0.25);
            double[] burstOut25 = burst25.Generate(1500);
            bool idle25 = true;
            for (int i = 500; i < 1000; i++) { if (burstOut25[i] != 0.25) { idle25 = false; break; } }
            SelfTest.Check(idle25, "burst: a nonzero idle level (0.25) is EXACT in the gaps");
            var ramp = SequenceSource.Burst(new ArbitrarySignal(new double[] { 0, 1, 2 }, 10000, true), 2, 5, 3, 0.0);
            double[] rampOut = ramp.Generate(14);
            double[] rampWant = { 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0 };
            bool rampOk = true;
            for (int i = 0; i < 14; i++) { if (rampOut[i] != rampWant[i]) { rampOk = false; break; } }
            SelfTest.Check(rampOk,
                "burst: each burst RESTARTS the waveform (phase 0 every burst) - the ramp replays 0,1 in every burst (table-exact)");

            // ---- the honest refusals ------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(delegate
            { new SequenceSource(10000, new List<SequenceStep>()); },
                "sequence: an empty playlist refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new SequenceSource(10000, new List<SequenceStep>
                { SequenceStep.Waveform(SignalGenerator.Sine(10000, 100, 1, 0, 1), 0, 1) }); },
                "sequence: a zero-duration step refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new SequenceSource(10000, new List<SequenceStep>
                { SequenceStep.Waveform(SignalGenerator.Sine(10000, 100, 1, 0, 1), 10, 0) }); },
                "sequence: zero repeats refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new SequenceSource(10000, new List<SequenceStep>
                { SequenceStep.Jump(5, 1),
                  SequenceStep.Waveform(SignalGenerator.Sine(10000, 100, 1, 0, 1), 10, 1) }); },
                "sequence: a jump outside the playlist refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { SequenceSource.Burst(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1000, 0, 0.0); },
                "burst: count 0 refused (the pin is 1..1,000,000 - the AFG31000 anchor)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { SequenceSource.Burst(SignalGenerator.Sine(10000, 100, 1, 0, 1), 500, 1000, 1000001, 0.0); },
                "burst: count 1,000,001 refused (the pin is 1..1,000,000 - the AFG31000 anchor)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { SequenceSource.Burst(SignalGenerator.Sine(10000, 100, 1, 0, 1), 1000, 500, 1, 0.0); },
                "burst: a period shorter than the burst refused");

            // ---- the recipe layer ------------------------------------------------
            var seqRecipe = new SignalRecipe();
            seqRecipe.Kind = SignalRecipeKind.Sequence;
            seqRecipe.SampleRateHz = 48000;
            seqRecipe.Steps.Add(new SequenceStepRecipe
            {
                Recipe = ToneStepRecipe(48000, 100),
                DurationSec = 0.05,
                Repeats = 1
            });
            seqRecipe.Steps.Add(new SequenceStepRecipe
            {
                Recipe = ToneStepRecipe(48000, 200),
                DurationSec = 0.1,
                Repeats = 2
            });
            var burstRecipe = new SignalRecipe();
            burstRecipe.Kind = SignalRecipeKind.Burst;
            burstRecipe.SampleRateHz = 48000;
            burstRecipe.BurstDurationSec = 0.05;
            burstRecipe.BurstPeriodSec = 0.2;
            burstRecipe.BurstCount = 5;
            burstRecipe.BurstIdleLevel = 0.25;
            burstRecipe.Modulator = ToneStepRecipe(48000, 1000);
            SignalRecipe seqBack = SignalRecipe.FromDict(seqRecipe.ToDict());
            SignalRecipe burstBack = SignalRecipe.FromDict(burstRecipe.ToDict());
            SelfTest.Check(seqBack.Kind == SignalRecipeKind.Sequence
                && seqBack.Steps.Count == 2
                && seqBack.Steps[0].DurationSec == 0.05 && seqBack.Steps[0].Repeats == 1
                && seqBack.Steps[1].DurationSec == 0.1 && seqBack.Steps[1].Repeats == 2
                && seqBack.Steps[0].Recipe != null
                && seqBack.Steps[0].Recipe.Tones.Count == 1
                && seqBack.Steps[0].Recipe.Tones[0].FrequencyHz == 100
                && burstBack.Kind == SignalRecipeKind.Burst
                && burstBack.BurstDurationSec == 0.05 && burstBack.BurstPeriodSec == 0.2
                && burstBack.BurstCount == 5 && burstBack.BurstIdleLevel == 0.25,
                "recipe round-trip: sequence steps (sub-recipe + duration + repeats) and burst fields survive ToDict->FromDict");
            SelfTest.Check(seqRecipe.Describe() == "Sequence 2 steps @ 48000 Hz"
                && burstRecipe.Describe() == "Burst 0.05 s / 0.2 s period x 5 @ 48000 Hz",
                "recipe describe: the exact goldens ("
                + seqRecipe.Describe() + " | " + burstRecipe.Describe() + ")");

            var emptySteps = new SignalRecipe();
            emptySteps.Kind = SignalRecipeKind.Sequence;
            emptySteps.SampleRateHz = 48000;
            var tooMany = new SignalRecipe();
            tooMany.Kind = SignalRecipeKind.Sequence;
            tooMany.SampleRateHz = 48000;
            for (int i = 0; i < 513; i++) tooMany.Steps.Add(new SequenceStepRecipe
            { Recipe = ToneStepRecipe(48000, 100), DurationSec = 0.01 });
            var zeroDur = new SignalRecipe();
            zeroDur.Kind = SignalRecipeKind.Sequence;
            zeroDur.SampleRateHz = 48000;
            zeroDur.Steps.Add(new SequenceStepRecipe { Recipe = ToneStepRecipe(48000, 100), DurationSec = 0 });
            var noMod = new SignalRecipe();
            noMod.Kind = SignalRecipeKind.Burst;
            noMod.SampleRateHz = 48000;
            noMod.BurstDurationSec = 0.05;
            noMod.BurstPeriodSec = 0.2;
            var badPeriod = new SignalRecipe();
            badPeriod.Kind = SignalRecipeKind.Burst;
            badPeriod.SampleRateHz = 48000;
            badPeriod.BurstDurationSec = 0.2;
            badPeriod.BurstPeriodSec = 0.05;
            badPeriod.Modulator = ToneStepRecipe(48000, 1000);
            var badCount = new SignalRecipe();
            badCount.Kind = SignalRecipeKind.Burst;
            badCount.SampleRateHz = 48000;
            badCount.BurstDurationSec = 0.05;
            badCount.BurstPeriodSec = 0.2;
            badCount.BurstCount = 0;
            badCount.Modulator = ToneStepRecipe(48000, 1000);
            SelfTest.Check(emptySteps.Validate() != null && tooMany.Validate() != null
                && zeroDur.Validate() != null && noMod.Validate() != null
                && badPeriod.Validate() != null && badCount.Validate() != null,
                "recipe validate: the honest rejections (no steps, 513 steps - the cap is 512, beyond both scan anchors, zero duration, nothing to gate, period < duration, count 0)");
            bool factoryOk = seqRecipe.Validate() == null && burstRecipe.Validate() == null
                && SignalFactory.Create(seqRecipe).Generate(32).Length == 32
                && SignalFactory.Create(burstRecipe).Generate(32).Length == 32;
            SelfTest.Check(factoryOk,
                "recipe factory: sequence and burst build and generate (polymorphic ISampleSource)");
            // ---- the burst windows through the RECIPE path (the honest data source) --
            var recipeBurst = new SignalRecipe();
            recipeBurst.Kind = SignalRecipeKind.Burst;
            recipeBurst.SampleRateHz = 10000;
            recipeBurst.BurstDurationSec = 0.05;
            recipeBurst.BurstPeriodSec = 0.1;
            recipeBurst.BurstCount = 2;
            recipeBurst.BurstIdleLevel = 0.0;
            recipeBurst.Modulator = ToneStepRecipe(10000, 100);
            var recipeEngine = (SequenceSource)SignalFactory.Create(recipeBurst);
            double[] recipeOut = recipeEngine.Generate(3000);
            int[] rw = new int[6];
            for (int i = 0; i < 6; i++) rw[i] = CountRisingEdges(Slice(recipeOut, i * 500, i * 500 + 500));
            SelfTest.Check(rw[0] >= 4 && rw[0] <= 6 && rw[1] == 0 && rw[2] >= 4 && rw[2] <= 6
                && rw[3] == 0 && rw[4] == 0 && rw[5] == 0,
                "recipe burst integration: the factory-built 100 Hz x 0.05 s / 0.1 s / count 2 gates exactly like the core (windows "
                + rw[0] + "," + rw[1] + "," + rw[2] + "," + rw[3] + ")");
        }

        private static SignalRecipe ToneStepRecipe(double sampleRateHz, double toneHz)
        {
            var recipe = new SignalRecipe();
            recipe.Kind = SignalRecipeKind.Tones;
            recipe.SampleRateHz = sampleRateHz;
            recipe.Tones.Add(new ToneRecipe { FrequencyHz = toneHz, Amplitude = 1 });
            return recipe;
        }

        private static int CountRisingEdges(double[] x)
        {
            int count = 0;
            for (int i = 1; i < x.Length; i++)
            {
                if (x[i - 1] <= 0 && x[i] > 0) count++;
            }
            return count;
        }

        private static double[] Slice(double[] x, int start, int end)
        {
            var part = new double[end - start];
            for (int i = 0; i < part.Length; i++) part[i] = x[start + i];
            return part;
        }
    }


    // ====================================================================
    // E4.7 (R160): PULSE + THE ARB LIBRARY - "pulse first-class (G5) +
    // the built-in arb library (G6)". PulseSource: independent
    // rise/fall/width/delay, the instrument-standard width (the 50%
    // crossing distance -> plateau = width - (rise+fall)/2), arbitrary
    // high/low, zero edges = vertical steps - and it is an ISampleSource
    // so it COMPOSES with the R159 engine (burst a pulse). The library:
    // seven named presets (Sinc..Cardiac), each a PURE EXPRESSION over
    // the phase t in [0,1) evaluated by the SAME ExpressionEvaluator
    // the user's formulas go through - one engine; the competitors'
    // libraries are closed lists (Keysight 17 / Rigol 150), ours is
    // 7 named + UNBOUNDED (every preset's formula is editable). Points
    // pin 2..1,000,000 (the 33600A 1M-point arb anchor).
    // Mirror-first (mirror_r160.py, 17/17 green) - and the mirror caught
    // its OWN fixture four times before the C# existed: 19/20 and 39/40
    // ramp divisions are NOT dyadic (tolerance, not exact), a
    // hand-written plateau golden was wrong (u=110 is the PLATEAU, not
    // the rise), the triangle's mid-fall sits at i=130 (not 140), and
    // haversine's LAST sample (t=0.99) rests at its honest ~0.00099,
    // not zero. Exact checks stay table-driven (the R158a rule); the
    // recipe-factory check reads the FACTORY-BUILT source (the data
    // source, not a parallel fixture).
    // ====================================================================

    internal static class PulseLibraryTests
    {
        public static void Run()
        {
            SelfTest.Section("Pulse + the arb library (E4.7)");

            const double tol = 1e-12;

            // ---- the pulse fixture: every quantity a dyadic rational ----
            // fs=10000, period=0.1 (1000), delay=0.01 (100), rise=0.002 (20),
            // width=0.03 (300), fall=0.004 (40), high=2, low=-1
            // -> plateau = 300-30 = 270; occupied = 330
            double[] s = new PulseSource(10000, 0.1, 0.03, 0.01, 0.002, 0.004, 2, -1).Generate(2600);
            bool fixtureOk = s[99] == -1 && s[100] == -1 && s[110] == 0.5 && s[120] == 2
                && s[389] == 2 && s[390] == 2 && s[410] == 0.5 && s[430] == -1
                && s[999] == -1 && s[1100] == -1 && s[1210] == 2;
            bool fixtureTol = Math.Abs(s[119] - 1.85) < tol
                && Math.Abs(s[429] + 0.925) < tol && Math.Abs(s[2429] + 0.925) < tol;
            SelfTest.Check(fixtureOk && fixtureTol,
                "pulse: the table-exact fixture (delay, rise ramp, plateau, fall ramp, low, the loop into the next period); "
                + "the 19/20 and 39/40 ramp spots at tolerance (not dyadic - the mirror's first catch)");

            SelfTest.Check(s[110] == 0.5 && s[410] == 0.5 && 410 - 110 == 300,
                "pulse: WIDTH is the 50%-crossing distance (up at 110, down at 410 -> 300 samples == 0.03 s)");

            double[] z = new PulseSource(10000, 0.1, 0.03, 0.01, 0, 0, 2, -1).Generate(1200);
            SelfTest.Check(z[100] == 2 && z[399] == 2 && z[400] == -1 && z[1100] == 2,
                "pulse: zero edges = vertical steps (s[100]=high, s[399]=high, s[400]=low, loop at s[1100]=high)");

            double[] tri = new PulseSource(10000, 0.1, 0.002, 0.01, 0.002, 0.002, 2, -1).Generate(200);
            SelfTest.Check(tri[100] == -1 && tri[110] == 0.5 && tri[120] == 2 && tri[130] == 0.5 && tri[140] == -1,
                "pulse: width == (rise+fall)/2 is ACCEPTED (plateau 0 - a pure triangle: rise50 at 110, top at 120, fall50 at 130, low from 140)");

            double[] whole = new PulseSource(10000, 0.1, 0.03, 0.01, 0.002, 0.004, 2, -1).Generate(1000);
            var cut = new PulseSource(10000, 0.1, 0.03, 0.01, 0.002, 0.004, 2, -1);
            double[] part1 = cut.Generate(370);
            double[] part2 = cut.Generate(630);
            bool chunkOk = part1.Length == 370 && part2.Length == 630 && Same(whole, Concat(part1, part2));
            SelfTest.Check(chunkOk, "pulse: chunk-continuous at any cut (370+630 == 1000, exact)");

            double[] run1 = new PulseSource(10000, 0.1, 0.03, 0.01, 0.002, 0.004, 2, -1).Generate(500);
            double[] run2 = new PulseSource(10000, 0.1, 0.03, 0.01, 0.002, 0.004, 2, -1).Generate(500);
            SelfTest.Check(Same(run1, run2), "pulse: a fresh source replays sample-exact (the re-entry reset)");

            bool loopOk = true;
            for (int i = 0; i < 1000; i++)
            {
                if (s[i] != s[i + 1000]) { loopOk = false; break; }
            }
            SelfTest.Check(loopOk, "pulse: loop stability - s[i] == s[i+1000] over a full period");

            double[] bo = SequenceSource.Burst(
                new PulseSource(10000, 0.1, 0.03, 0.01, 0.002, 0.004, 2, -1),
                1000, 1500, 2, 0.0).Generate(3000);
            bool composeOk = bo[110] == 0.5 && bo[1050] == 0.0 && bo[1610] == 0.5
                && bo[2600] == 0.0 && bo[2999] == 0.0;
            if (composeOk)
            {
                for (int i = 0; i < 1000; i++)
                {
                    if (bo[1500 + i] != bo[i]) { composeOk = false; break; }
                }
            }
            SelfTest.Check(composeOk,
                "pulse composes with the R159 engine: burst a pulse (the first burst's fixture spots, the gap idle, the second burst replaying sample-exact, then idle)");

            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PulseSource(10000, 0, 0.03, 0.01, 0.002, 0.004, 2, -1); },
                "pulse: period 0 refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PulseSource(10000, 0.1, 0, 0.01, 0.002, 0.004, 2, -1); },
                "pulse: width 0 refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PulseSource(10000, 0.1, 0.03, -0.001, 0.002, 0.004, 2, -1); },
                "pulse: a negative delay refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PulseSource(10000, 0.1, 0.03, 0.01, -0.002, 0.004, 2, -1); },
                "pulse: a negative edge refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PulseSource(10000, 0.1, 0.019, 0.01, 0.02, 0.02, 2, -1); },
                "pulse: width below the edge budget (rise+fall)/2 refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PulseSource(10000, 0.04, 0.03, 0.01, 0.002, 0.004, 2, -1); },
                "pulse: a period that cannot fit delay + width + the edge budget refused");

            // ---- the library: every preset is a formula -------------------
            double[] si = WaveformLibrary.Build("Sinc", 100);
            SelfTest.Check(si[50] == 1.0 && Math.Abs(si[40]) < tol && Math.Abs(si[60]) < tol
                && Math.Abs(si[45] - 2 / Math.PI) < tol && Math.Abs(si[55] - 2 / Math.PI) < tol,
                "library Sinc: the 0/0 guard peaks EXACTLY 1 at the center, first zeros at 0.5+/-0.1, the +/-pi/2 lobes at 2/pi");

            double[] ga = WaveformLibrary.Build("Gaussian", 100);
            SelfTest.Check(ga[50] == 1.0 && Math.Abs(ga[40] - Math.Exp(-1)) < tol
                && Math.Abs(ga[30] - Math.Exp(-4)) < tol && Math.Abs(ga[0] - Math.Exp(-25)) < tol,
                "library Gaussian: peak 1 at the center, exp(-1) one sigma out, exp(-25) at the edge");

            double[] lor = WaveformLibrary.Build("Lorentz", 100);
            SelfTest.Check(lor[50] == 1.0 && Math.Abs(lor[40] - 0.5) < tol && Math.Abs(lor[30] - 0.2) < tol,
                "library Lorentz: peak 1 at the center, half-max one width out, 0.2 at two widths");

            double[] er = WaveformLibrary.Build("Exp Rise", 100);
            double[] de = WaveformLibrary.Build("Exp Decay", 100);
            bool monoOk = true;
            for (int i = 0; i < 99; i++)
            {
                if (er[i + 1] < er[i] || de[i + 1] > de[i]) { monoOk = false; break; }
            }
            SelfTest.Check(er[0] == 0 && de[0] == 1 && monoOk && er[99] > 0.997
                && Math.Abs(de[50] - Math.Exp(-3)) < tol,
                "library Exp Rise / Exp Decay: rise starts at EXACTLY 0 (monotone up, near 1 at the end); decay starts at EXACTLY 1 (monotone down, exp(-3) at the half)");

            double[] ha = WaveformLibrary.Build("Haversine", 100);
            SelfTest.Check(ha[0] == 0 && Math.Abs(ha[25] - 0.5) < tol && Math.Abs(ha[50] - 1) < tol
                && Math.Abs(ha[75] - 0.5) < tol && ha[99] > 0.0009 && ha[99] < 0.0011,
                "library Haversine: 0 at the origin (exact), 1/2 at the quarter, 1 at the half, 1/2 at three quarters, and the LAST sample (t=0.99) at its honest ~0.00099");

            double[] ca = WaveformLibrary.Build("Cardiac", 100);
            int peak = 0;
            double min = ca[0];
            for (int i = 1; i < 100; i++)
            {
                if (ca[i] > ca[peak]) peak = i;
                if (ca[i] < min) min = ca[i];
            }
            SelfTest.Check(Math.Abs(peak - 37) <= 1 && ca[peak] > 0.99 && min < -0.09
                && Math.Abs(ca[0]) < 1e-6 && Math.Abs(ca[99]) < 1e-6,
                "library Cardiac: the R spike peaks > 0.99 within a sample of phase 0.37, the Q/S dips below -0.09, the tails rest at ~0");

            double[] doubled = WaveformLibrary.BuildExpression("2*" + WaveformLibrary.Formula("Gaussian"), 100);
            bool editOk = true;
            for (int i = 0; i < 100; i++)
            {
                if (Math.Abs(doubled[i] - 2 * ga[i]) > tol) { editOk = false; break; }
            }
            SelfTest.Check(editOk,
                "library: the creative angle - EDIT the preset's own formula (2x Gaussian) and the table follows (the library IS the formula, not a closed list)");

            SelfTest.CheckThrows<ArgumentException>(delegate
            { WaveformLibrary.Build("Nope", 100); },
                "library: an unknown preset refused (with the catalog in the message)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { WaveformLibrary.Build("Sinc", 1); },
                "library: 1 point refused (the pin is 2..1,000,000 - the 33600A anchor)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { WaveformLibrary.Build("Sinc", 1000001); },
                "library: 1,000,001 points refused (the pin is 2..1,000,000)");
            SelfTest.CheckThrows<ArgumentException>(delegate
            { WaveformLibrary.BuildExpression("   ", 100); },
                "library: an empty expression refused");
            SelfTest.CheckThrows<FormatException>(delegate
            { WaveformLibrary.BuildExpression("sin(", 100); },
                "library: a syntax error surfaces honestly (FormatException with the position - never a silent zero table)");

            // ---- the recipe layer ------------------------------------------
            var pulseRecipe = new SignalRecipe();
            pulseRecipe.Kind = SignalRecipeKind.Pulse;
            pulseRecipe.SampleRateHz = 48000;
            pulseRecipe.PulsePeriodSec = 0.01;
            pulseRecipe.PulseWidthSec = 0.003;
            pulseRecipe.PulseDelaySec = 0;
            pulseRecipe.PulseRiseSec = 0.001;
            pulseRecipe.PulseFallSec = 0.001;
            pulseRecipe.PulseHighLevel = 1;
            pulseRecipe.PulseLowLevel = 0;
            var libRecipe = new SignalRecipe();
            libRecipe.Kind = SignalRecipeKind.Library;
            libRecipe.SampleRateHz = 48000;
            libRecipe.LibraryName = "Sinc";
            libRecipe.LibraryPoints = 128;
            libRecipe.LibraryExpression = "";
            var exprRecipe = new SignalRecipe();
            exprRecipe.Kind = SignalRecipeKind.Library;
            exprRecipe.SampleRateHz = 48000;
            exprRecipe.LibraryName = "Expression";
            exprRecipe.LibraryPoints = 256;
            exprRecipe.LibraryExpression = "exp(-6*t)";
            SignalRecipe pulseBack = SignalRecipe.FromDict(pulseRecipe.ToDict());
            SignalRecipe libBack = SignalRecipe.FromDict(libRecipe.ToDict());
            SignalRecipe exprBack = SignalRecipe.FromDict(exprRecipe.ToDict());
            SelfTest.Check(pulseBack.Kind == SignalRecipeKind.Pulse
                && pulseBack.PulsePeriodSec == 0.01 && pulseBack.PulseWidthSec == 0.003
                && pulseBack.PulseDelaySec == 0 && pulseBack.PulseRiseSec == 0.001
                && pulseBack.PulseFallSec == 0.001 && pulseBack.PulseHighLevel == 1
                && pulseBack.PulseLowLevel == 0
                && libBack.Kind == SignalRecipeKind.Library
                && libBack.LibraryName == "Sinc" && libBack.LibraryPoints == 128
                && exprBack.LibraryName == "Expression" && exprBack.LibraryPoints == 256
                && exprBack.LibraryExpression == "exp(-6*t)",
                "recipe round-trip: the seven pulse fields + the library triple (preset name, points, formula) survive ToDict->FromDict");

            SelfTest.Check(pulseRecipe.Describe() == "Pulse 0.01 s / 0.003 s width @ 48000 Hz"
                && libRecipe.Describe() == "Arb Sinc 128 pts @ 48000 Hz"
                && exprRecipe.Describe() == "Arb expression 256 pts @ 48000 Hz",
                "recipe describe: the exact goldens ("
                + pulseRecipe.Describe() + " | " + libRecipe.Describe() + " | " + exprRecipe.Describe() + ")");

            var badWidth = new SignalRecipe();
            badWidth.Kind = SignalRecipeKind.Pulse;
            badWidth.SampleRateHz = 48000;
            badWidth.PulsePeriodSec = 0.01;
            badWidth.PulseWidthSec = 0.001;
            badWidth.PulseRiseSec = 0.002;
            badWidth.PulseFallSec = 0.002;
            var badPeriod = new SignalRecipe();
            badPeriod.Kind = SignalRecipeKind.Pulse;
            badPeriod.SampleRateHz = 48000;
            badPeriod.PulsePeriodSec = 0.001;
            badPeriod.PulseWidthSec = 0.003;
            var badName = new SignalRecipe();
            badName.Kind = SignalRecipeKind.Library;
            badName.SampleRateHz = 48000;
            badName.LibraryName = "Nope";
            badName.LibraryPoints = 128;
            var badPoints = new SignalRecipe();
            badPoints.Kind = SignalRecipeKind.Library;
            badPoints.SampleRateHz = 48000;
            badPoints.LibraryName = "Sinc";
            badPoints.LibraryPoints = 1;
            var badEmpty = new SignalRecipe();
            badEmpty.Kind = SignalRecipeKind.Library;
            badEmpty.SampleRateHz = 48000;
            badEmpty.LibraryName = "Expression";
            badEmpty.LibraryPoints = 256;
            badEmpty.LibraryExpression = "";
            var badSyntax = new SignalRecipe();
            badSyntax.Kind = SignalRecipeKind.Library;
            badSyntax.SampleRateHz = 48000;
            badSyntax.LibraryName = "Expression";
            badSyntax.LibraryPoints = 256;
            badSyntax.LibraryExpression = "sin(";
            SelfTest.Check(badWidth.Validate() != null && badPeriod.Validate() != null
                && badName.Validate() != null && badPoints.Validate() != null
                && badEmpty.Validate() != null && badSyntax.Validate() != null
                && pulseRecipe.Validate() == null && libRecipe.Validate() == null
                && exprRecipe.Validate() == null,
                "recipe validate: the honest rejections (width below the edge budget, period too short, unknown library entry, 1 point, empty formula, a formula that does not parse) and the three valid recipes pass");

            ISampleSource built = SignalFactory.Create(pulseRecipe);
            SelfTest.Check(built is PulseSource && built.Generate(32).Length == 32,
                "recipe factory: the pulse recipe builds a PulseSource and generates");

            var sincRecipe = new SignalRecipe();
            sincRecipe.Kind = SignalRecipeKind.Library;
            sincRecipe.SampleRateHz = 48000;
            sincRecipe.LibraryName = "Sinc";
            sincRecipe.LibraryPoints = 100;
            double[] factoryTable = SignalFactory.Create(sincRecipe).Generate(100);
            SelfTest.Check(factoryTable[50] == 1.0 && Math.Abs(factoryTable[45] - 2 / Math.PI) < tol,
                "recipe factory: the library recipe builds the looping table - and the check READS the factory-built source (the mirror's golden, the honest data source)");
        }

        private static bool Same(double[] a, double[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static double[] Concat(double[] a, double[] b)
        {
            var joined = new double[a.Length + b.Length];
            for (int i = 0; i < a.Length; i++) joined[i] = a[i];
            for (int i = 0; i < b.Length; i++) joined[a.Length + i] = b[i];
            return joined;
        }
    }


    // ====================================================================
    // E4.7 (R161): TRIGGER-ON-DECODE (L3) + CONSOLE CHECKSUMS (C1).
    // L3: the decoded frame arms the trigger - DecodeTrigger.FindFirst
    // decodes with the REAL decoder (the user's own DecoderConfig, no
    // parallel decode), matches the address/byte row kind + the
    // formatted value ("0x50", "0x50 W"/"0x50 R", UART "any"), honors
    // fromSample, and converts the frame start to the sample index;
    // the match then ARMS the WaveformRules edge engine. The decoders'
    // outputs were already mirror-pinned (stages 6.2/6.3: "Hi" at
    // 30/130 us, "0x50 W" at 16 us) - R161 pins the trigger ENGINE over
    // those rows. C1: sum-8/XOR-8/CRC-16 appended to sent commands -
    // the CRC delegates to the RTU decoder's Modbus.Crc16 (ONE engine,
    // the 0x4B37 anchor). Mirror-first (mirror_r161.py, 20/20) - and
    // the mirror caught ONE fixture bug while arming the composition:
    // the engine's window rule seeds the scan with the state AT i0 (a
    // crossing AT i0 is not re-detected), so arming from the match
    // sample 30 finds the 0x48 b3->b4 data-bit edge at 80, while
    // arming ONE SAMPLE EARLY (29) catches the START BIT itself - and
    // the first hand-written golden said 50 (a wrong mental bit pattern
    // for 0x48 - compute, never hand-write).
    // ====================================================================

    internal static class TriggerDecodeChecksumTests
    {
        public static void Run()
        {
            SelfTest.Section("Trigger-on-decode + console checksums (E4.7)");

            // ---- C1: the console checksums ------------------------------
            byte[] std = BytesOf("123456789");
            byte[] meas = BytesOf("MEAS?");
            SelfTest.Check(CommandChecksum.Compute(std, CommandChecksumKind.Crc16) == 0x4B37,
                "checksum: CRC-16/MODBUS anchor - '123456789' -> 0x4B37 (delegated to the RTU decoder's CRC - ONE engine)");
            SelfTest.Check(CommandChecksum.Compute(std, CommandChecksumKind.Sum8) == 0xDD
                && CommandChecksum.Compute(std, CommandChecksumKind.Xor8) == 0x31,
                "checksum: sum-8 -> 0xDD and XOR-8 -> 0x31 of '123456789' (computed by the mirror, never hand-written)");
            SelfTest.Check(CommandChecksum.Compute(new byte[0], CommandChecksumKind.Sum8) == 0
                && CommandChecksum.Compute(new byte[0], CommandChecksumKind.Xor8) == 0
                && CommandChecksum.Compute(new byte[0], CommandChecksumKind.Crc16) == 0xFFFF,
                "checksum: the empty payload's honest identities (sum 0, xor 0, CRC 0xFFFF - the init survives)");
            SelfTest.Check(CommandChecksum.ChecksumHex(meas, CommandChecksumKind.Sum8) == "65"
                && CommandChecksum.ChecksumHex(meas, CommandChecksumKind.Xor8) == "25"
                && CommandChecksum.ChecksumHex(meas, CommandChecksumKind.Crc16) == "F631",
                "checksum: formats - sum/xor as 2 uppercase hex digits, CRC-16 as 4");
            SelfTest.Check(CommandChecksum.AppendTo("MEAS?", meas, CommandChecksumKind.Xor8) == "MEAS? 25"
                && CommandChecksum.AppendTo("MEAS?", meas, CommandChecksumKind.Crc16) == "MEAS? F631"
                && CommandChecksum.AppendTo("MEAS?", meas, CommandChecksumKind.None) == "MEAS?",
                "checksum: AppendTo - text + ' ' + hex; None returns the text unchanged");
            SelfTest.CheckThrows<ArgumentException>(delegate
            { CommandChecksum.AppendTo("x", new byte[0], CommandChecksumKind.Xor8); },
                "checksum: an empty payload has nothing to checksum - refused, never a silent append");
            SelfTest.CheckThrows<ArgumentException>(delegate
            { CommandChecksum.Compute(meas, (CommandChecksumKind)99); },
                "checksum: an undefined kind refused");
            SelfTest.CheckThrows<ArgumentNullException>(delegate
            { CommandChecksum.Compute(null, CommandChecksumKind.Sum8); },
                "checksum: a null payload refused");

            // ---- L3: trigger-on-decode, UART -----------------------------
            const double fs = 1000000.0;
            uint[] hi = UartTests.BuildStream(
                UartTests.StreamBits(new[] { 0x48, 0x69 }, 8, "none", 1, 3, 2), 100000.0, fs);
            var uartCapture = new LogicCapture(hi, fs, 10);
            var uartConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            uartConfig.MapPin("rx", 0);
            uartConfig.SetOption("baud", "100000");

            DecodeTriggerMatch hit = DecodeTrigger.FindFirst(uartCapture, uartConfig,
                DecodeTriggerProtocol.UartByte, "0x48", 0);
            SelfTest.Check(hit != null && hit.SampleIndex == 30 && hit.TimeSeconds == 30e-6
                && hit.FrameText == "0x48 'H'",
                "trigger UART: byte 0x48 -> sample 30, frame \"0x48 'H'\" (the pinned 6.2 fixture)");
            hit = DecodeTrigger.FindFirst(uartCapture, uartConfig, DecodeTriggerProtocol.UartByte, "0x69", 0);
            SelfTest.Check(hit != null && hit.SampleIndex == 130 && hit.FrameText == "0x69 'i'",
                "trigger UART: byte 0x69 -> sample 130");
            hit = DecodeTrigger.FindFirst(uartCapture, uartConfig, DecodeTriggerProtocol.UartByte, "any", 0);
            SelfTest.Check(hit != null && hit.SampleIndex == 30,
                "trigger UART: 'any' -> the first byte frame (30)");
            hit = DecodeTrigger.FindFirst(uartCapture, uartConfig, DecodeTriggerProtocol.UartByte, "any", 50);
            SelfTest.Check(hit != null && hit.SampleIndex == 130,
                "trigger UART: fromSample 50 skips the 0x48 frame -> 130 (the holdoff)");
            SelfTest.Check(DecodeTrigger.FindFirst(uartCapture, uartConfig,
                DecodeTriggerProtocol.UartByte, "any", 131) == null,
                "trigger UART: fromSample 131 (past both frames) -> no match");
            SelfTest.Check(DecodeTrigger.FindFirst(uartCapture, uartConfig,
                DecodeTriggerProtocol.UartByte, "0x55", 0) == null,
                "trigger UART: a byte not on the wire (0x55) -> no match");
            hit = DecodeTrigger.FindFirst(uartCapture, uartConfig, DecodeTriggerProtocol.UartByte, "0X48", 0);
            DecodeTriggerMatch hit2 = DecodeTrigger.FindFirst(uartCapture, uartConfig,
                DecodeTriggerProtocol.UartByte, "48", 0);
            SelfTest.Check(hit != null && hit.SampleIndex == 30 && hit2 != null && hit2.SampleIndex == 30,
                "trigger UART: case/format-insensitive value ('0X48', '48') -> 30");

            // ---- L3: trigger-on-decode, I2C ------------------------------
            uint[] bus = I2cTests.TwoTransactions(0, 1, true);
            var i2cCapture = new LogicCapture(bus, fs, 10);
            var i2cConfig = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            i2cConfig.MapPin("scl", 0);
            i2cConfig.MapPin("sda", 1);

            hit = DecodeTrigger.FindFirst(i2cCapture, i2cConfig, DecodeTriggerProtocol.I2cAddress, "0x50", 0);
            SelfTest.Check(hit != null && hit.SampleIndex == 16 && hit.TimeSeconds == 16e-6
                && hit.FrameText == "0x50 W \u00B7 ACK",
                "trigger I2C: address 0x50 (no qualifier) -> the W row at sample 16 (the pinned 6.3 fixture)");
            hit = DecodeTrigger.FindFirst(i2cCapture, i2cConfig, DecodeTriggerProtocol.I2cAddress, "0x50 W", 0);
            SelfTest.Check(hit != null && hit.SampleIndex == 16,
                "trigger I2C: '0x50 W' -> the same row (16)");
            hit = DecodeTrigger.FindFirst(i2cCapture, i2cConfig, DecodeTriggerProtocol.I2cAddress, "0x50 R", 0);
            SelfTest.Check(hit != null && hit.SampleIndex > 97
                && hit.FrameText == "0x50 R \u00B7 ACK"
                && hit.SampleIndex == (int)Math.Floor(hit.TimeSeconds * fs + 0.5),
                "trigger I2C: '0x50 R' -> the READ row (the qualifier filters; after the write transaction's end at 97 us)");
            SelfTest.Check(DecodeTrigger.FindFirst(i2cCapture, i2cConfig,
                DecodeTriggerProtocol.I2cAddress, "0x01", 0) == null,
                "trigger I2C: a DATA byte's text (0x01) never matches - the kind filter (address rows only)");
            SelfTest.Check(DecodeTrigger.FindFirst(i2cCapture, i2cConfig,
                DecodeTriggerProtocol.I2cAddress, "0x51", 0) == null,
                "trigger I2C: an absent address (0x51) -> no match");
            SelfTest.Check(DecodeTrigger.FindFirst(i2cCapture,
                new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig(),
                DecodeTriggerProtocol.I2cAddress, "0x50", 0) == null,
                "trigger: a decode that errors (unmapped pins) is NO MATCH, never a throw (the decoder rule)");

            // ---- L3: the honest refusals ----------------------------------
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { DecodeTrigger.FindFirst(i2cCapture, i2cConfig, DecodeTriggerProtocol.I2cAddress, "0x80", 0); },
                "trigger: an I2C address above 7 bits refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { DecodeTrigger.FindFirst(uartCapture, uartConfig, DecodeTriggerProtocol.UartByte, "0x100", 0); },
                "trigger: a UART value above a byte refused");
            SelfTest.CheckThrows<FormatException>(delegate
            { DecodeTrigger.FindFirst(i2cCapture, i2cConfig, DecodeTriggerProtocol.I2cAddress, "zz", 0); },
                "trigger: bad hex refused");
            SelfTest.CheckThrows<FormatException>(delegate
            { DecodeTrigger.FindFirst(i2cCapture, i2cConfig, DecodeTriggerProtocol.I2cAddress, "0x50 X", 0); },
                "trigger: a bad qualifier refused (W or R)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { DecodeTrigger.FindFirst(uartCapture, uartConfig, DecodeTriggerProtocol.UartByte, "0x48", -1); },
                "trigger: a negative fromSample refused");

            // ---- the composition: the match ARMS the edge engine ---------
            var lane = new double[uartCapture.SampleCount];
            for (int i = 0; i < lane.Length; i++) lane[i] = uartCapture.Level(0, i);
            var edgeRule = new WaveformRule
            {
                Kind = WaveformRuleKind.Edge,
                Level = 0.5,
                Hysteresis = 0,
                Rising = false
            };
            WaveformMatch fromMatch = WaveformRules.FindFirst(lane, fs, edgeRule, 30, lane.Length - 1);
            WaveformMatch fromEarly = WaveformRules.FindFirst(lane, fs, edgeRule, 29, lane.Length - 1);
            SelfTest.Check(fromMatch != null && fromMatch.SampleIndex == 80
                && fromEarly != null && fromEarly.SampleIndex == 30,
                "composition: the decode match (sample 30) ARMS the edge engine - the window rule (the state at i0 seeds the scan) makes the next falling edge from 30 the 0x48 b3->b4 data-bit edge at 80, while arming ONE SAMPLE EARLY (29) catches the START BIT itself (30)");
        }

        private static byte[] BytesOf(string text)
        {
            var bytes = new byte[text.Length];
            for (int i = 0; i < text.Length; i++) bytes[i] = (byte)text[i];
            return bytes;
        }
    }


    // ====================================================================
    // E4.7 (R162): THE EMC PACK — CISPR detectors (F4) + limit lines
    // with verdicts and save-on-event (F3) + channel power / OBW / ACPR
    // (F5), completing R119's IEC 61000-3-2 into full pre-compliance.
    // The quasi-peak detector is the switched charge/discharge
    // engineering model of the CISPR QP detector (1 ms / 160 ms on the
    // LINEAR envelope, band B/C/D; band A 45/500 selectable), stateful
    // in the R158 SpectrumHold shape so the detectors slot into the
    // SAME hold trace as max/min. The limit lines are piecewise
    // LOG-linear (the EMC convention: the geometric-mean frequency
    // sits at the arithmetic-mean level) with the CISPR 32 Class B
    // conducted presets; bins OUTSIDE the line's span are never judged
    // (no fake pass). Mirror-first (mirror_r162.py, 25/25) - the mirror
    // caught SEVEN of its own fixture bugs before any C# existed: the
    // precharge rule, the PRF == frame-rate ceiling, the one-pole
    // ripple, TWO classic dB slips (3 dB is x2 not x1000; -27 dB is
    // not 0.002), a discharge off-by-one, and the underflow-only dead
    // channel. Exactness: exp/log10 pins at 1e-12; the OBW uniform
    // fixtures are exact.
    // ====================================================================

    internal static class EmcPackTests
    {
        public static void Run()
        {
            SelfTest.Section("The EMC pack - CISPR detectors, limit lines, channel math (E4.7)");

            const double tol = 1e-12;

            // ---- F4: the CISPR detectors ---------------------------------
            var constant = new SpectrumCisprDetector(CisprDetectorKind.QuasiPeak, 0.01);
            double[] dbIn = { -10, -20, -30 };
            constant.FeedDb(dbIn);
            for (int i = 0; i < 50; i++) constant.FeedDb(dbIn);
            double[] tr = constant.TraceDb;
            SelfTest.Check(tr.Length == 3 && Math.Abs(tr[0] + 10) < tol
                && Math.Abs(tr[1] + 20) < tol && Math.Abs(tr[2] + 30) < tol && constant.Frames == 51,
                "QP: a constant trace is an identity (charge tracks exactly; the first frame precharges - never a cold ramp)");

            var constAvg = new SpectrumCisprDetector(CisprDetectorKind.Average, 0.01);
            constAvg.FeedDb(new double[] { -10 });
            for (int i = 0; i < 50; i++) constAvg.FeedDb(new double[] { -10 });
            SelfTest.Check(Math.Abs(constAvg.TraceDb[0] + 10) < tol && constAvg.Frames == 51,
                "AVG: a constant trace is an identity (the one-pole settles on a constant exactly)");

            // the single-pulse decay, stateless recurrence (the mirror's helper)
            double[] pulseSeq = QpState(new double[] { 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, 0.01);
            double charge = 1.0 - Math.Exp(-10.0);
            double decay = Math.Exp(-0.01 / 0.16);
            bool decayOk = pulseSeq[0] == 0 && Math.Abs(pulseSeq[1] - charge) < tol;
            for (int k = 0; k < 10; k++)
            {
                if (Math.Abs(pulseSeq[2 + k] - charge * Math.Pow(decay, k + 1)) >= tol) { decayOk = false; break; }
            }
            SelfTest.Check(decayOk,
                "QP: the single-pulse response - a near-full charge step (1-exp(-10)), then the 160 ms discharge (exact recurrence, computed - the discharge powers are decay^1..decay^10, an off-by-one the mirror caught)");

            SelfTest.Check(SteadyQp(10) < SteadyQp(100) && SteadyQp(100) < SteadyQp(1000) && SteadyQp(1000) <= 1.0,
                "QP: the CISPR signature - the steady-state reading RISES with the pulse repetition frequency (10 Hz < 100 Hz < 1 kHz); at PRF == the frame rate the train is CONTINUOUS, so the reading reaches the peak exactly (never above): "
                + SteadyQp(10).ToString("0.000") + " / " + SteadyQp(100).ToString("0.000") + " / " + SteadyQp(1000).ToString("0.000"));

            var bandA = new SpectrumCisprDetector(CisprDetectorKind.QuasiPeak, 0.001, 45.0, 500.0, 100.0);
            SelfTest.Check(bandA.ChargeMs == 45.0 && bandA.DischargeMs == 500.0,
                "QP: band A constants available (45 ms charge / 500 ms discharge - the 9..150 kHz band)");

            // the average detector: 50%-duty CYCLE MEAN + bounded ripple
            // (the mirror's pin: the sampled point is NOT the mean - a
            // finite-tau one-pole ripples; the mean over one full period
            // is the duty mean)
            var avgDet = new SpectrumCisprDetector(CisprDetectorKind.Average, 0.01);
            double[] f1 = { 0 }, f0 = { -300 };
            for (int cyc = 0; cyc < 4000; cyc++)
            {
                avgDet.FeedDb(f1);
                avgDet.FeedDb(f1);
                avgDet.FeedDb(f0);
                avgDet.FeedDb(f0);
            }
            // R162b: sample ONE FULL steady-state cycle [f1,f1,f0,f0] -
            // the first draft sampled [post-f0, f1, f0, f0] (a NON-period),
            // skewing the mean to 0.4547; the four orbit points of a
            // periodic steady state average to the duty mean EXACTLY
            // (a one-pole's DC gain is 1).
            avgDet.FeedDb(f1);
            double s1 = Math.Pow(10.0, avgDet.TraceDb[0] / 20.0);
            avgDet.FeedDb(f1);
            double s2 = Math.Pow(10.0, avgDet.TraceDb[0] / 20.0);
            avgDet.FeedDb(f0);
            double s3 = Math.Pow(10.0, avgDet.TraceDb[0] / 20.0);
            avgDet.FeedDb(f0);
            double s4 = Math.Pow(10.0, avgDet.TraceDb[0] / 20.0);
            double cycleMean = (s1 + s2 + s3 + s4) / 4.0;
            double ripple = Math.Max(Math.Max(s1, s2), Math.Max(s3, s4))
                          - Math.Min(Math.Min(s1, s2), Math.Min(s3, s4));
            double aa = 1.0 - Math.Exp(-0.01 / 0.1);
            SelfTest.Check(Math.Abs(cycleMean - 0.5) < 1e-9 && ripple < 2.0 * aa,
                "AVG: the steady state of a 50%-duty pulse train - the CYCLE MEAN is the 50% duty mean and the sampled ripple is bounded by the one-pole step (the mirror's own catch)",
                cycleMean.ToString("0.000000") + " ripple " + ripple.ToString("0.000"));

            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new SpectrumCisprDetector(CisprDetectorKind.QuasiPeak, 0.0); },
                "detectors: a nonpositive frame period refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new SpectrumCisprDetector(CisprDetectorKind.QuasiPeak, 0.01, 0.0, 160.0, 100.0); },
                "detectors: a nonpositive charge time refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new SpectrumCisprDetector(CisprDetectorKind.QuasiPeak, 0.01, 1.0, 0.0, 100.0); },
                "detectors: a nonpositive discharge time refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new SpectrumCisprDetector(CisprDetectorKind.Average, 0.01, 1.0, 160.0, 0.0); },
                "detectors: a nonpositive average time refused");
            SelfTest.CheckThrows<ArgumentNullException>(delegate
            { new SpectrumCisprDetector(CisprDetectorKind.QuasiPeak, 0.01).FeedDb(null); },
                "detectors: a null frame refused");

            var restart = new SpectrumCisprDetector(CisprDetectorKind.QuasiPeak, 0.01);
            restart.FeedDb(new double[] { 0, 0 });
            restart.FeedDb(new double[] { 0, 0 });
            bool live = restart.FeedDb(new double[] { 0, 0, 0 });
            SelfTest.Check(!live && restart.Frames == 1,
                "detectors: a length change AUTO-RESTARTS (Feed = false, the honest signal - the SpectrumHold convention)");

            // ---- F3: the limit lines ------------------------------------
            LimitLine qp = EmcLimits.Cispr32ClassBConductedQp;
            LimitLine avg = EmcLimits.Cispr32ClassBConductedAverage;
            SelfTest.Check(qp.Count == 4 && qp.StartMhz == 0.15 && qp.EndMhz == 30
                && qp.ValueAtMhz(0.15) == 66 && qp.ValueAtMhz(0.5) == 56
                && qp.ValueAtMhz(5) == 56 && qp.ValueAtMhz(30) == 60
                && avg.ValueAtMhz(0.15) == 56 && avg.ValueAtMhz(30) == 50,
                "limits: the CISPR 32 Class B conducted tables (QP: 66/56/56/60 and AVG: 56/46/46/50 dBuV at 0.15/0.5/5/30 MHz)");

            SelfTest.Check(Math.Abs(qp.ValueAtMhz(Math.Sqrt(0.15 * 0.5)).Value - 61.0) < tol,
                "limits: LOG-linear interpolation - the geometric-mean frequency sits at the arithmetic-mean level (sqrt(0.15*0.5) -> 61 dBuV)");
            SelfTest.Check(Math.Abs(qp.ValueAtMhz(2.0).Value - 56.0) < tol
                && Math.Abs(qp.ValueAtMhz(15.0).Value - (56.0 + 4.0 * Math.Log10(3.0) / Math.Log10(6.0))) < tol,
                "limits: the flat segments stay flat (2 MHz -> 56) and the rising segment computes (15 MHz -> 56+4*log10(3)/log10(6))");
            SelfTest.Check(qp.ValueAtMhz(40.0) == null && qp.ValueAtMhz(0.1) == null,
                "limits: outside the span there is NO verdict (a 40 MHz bin is never judged by a 0.15..30 MHz line)");

            // frequencies in HZ (the Evaluate contract)
            double[] passF = { 160000, 1000000, 10000000 };
            double[] passDb = { 40, 50, 45 };
            LimitVerdict v = qp.Evaluate(passF, passDb);
            SelfTest.Check(v != null && v.Pass && v.WorstMarginDb > 0 && v.FirstViolationHz == null,
                "verdict: PASS - every in-span bin under the line, the worst margin and its frequency reported");
            double[] failDb = { 40, 57.5, 45 };
            v = qp.Evaluate(passF, failDb);
            SelfTest.Check(v != null && !v.Pass && v.FirstViolationHz == 1000000
                && Math.Abs(v.WorstMarginDb + 1.5) < tol && v.WorstFrequencyHz == 1000000,
                "verdict: FAIL - the 1 MHz bin (limit 56) over by 1.5 dB; the FIRST violation and the WORST margin both reported");
            double[] outF = { 50000, 100000 };
            SelfTest.Check(qp.Evaluate(outF, new double[] { 80, 90 }) == null,
                "verdict: a trace entirely outside the span -> no verdict (not a fake pass)");

            SelfTest.CheckThrows<FormatException>(delegate { LimitLine.Parse(""); },
                "limits: an empty line refused");
            SelfTest.CheckThrows<FormatException>(delegate { LimitLine.Parse("5 56"); },
                "limits: one point refused (a line needs at least two)");
            SelfTest.CheckThrows<FormatException>(delegate { LimitLine.Parse("1 50\n1 60"); },
                "limits: descending frequencies refused");
            SelfTest.CheckThrows<FormatException>(delegate { LimitLine.Parse("0 50\n5 60"); },
                "limits: a nonpositive frequency refused");
            SelfTest.CheckThrows<FormatException>(delegate { LimitLine.Parse("1 50 7\n5 60"); },
                "limits: a malformed line refused");

            // ---- F5: the channel math -----------------------------------
            SelfTest.Check(Math.Abs(ChannelMath.ChannelPowerDb(new double[] { 0 }, 1.0)) < tol,
                "channel power: 0 dB in ONE bin with binHz = 1 -> 0.0 dB (the unit reference)");
            SelfTest.Check(Math.Abs(ChannelMath.ChannelPowerDb(new double[] { 0, 30, 0 }, 1.0)
                - 10.0 * Math.Log10(1002.0)) < tol,
                "channel power: bins {0, 30, 0} dB -> 10*log10(1002) with binHz=1 (a 30 dB bin is x1000; the first draft said 3 dB - the classic dB slip the mirror caught)");
            SelfTest.Check(Math.Abs(ChannelMath.ChannelPowerDb(new double[] { 0 }, 1000.0) - 30.0) < tol,
                "channel power: the bandwidth contributes 10*log10(binHz) (binHz=1000 adds 30 dB)");

            var ten = new double[100];
            for (int i = 0; i < 10; i++) ten[i] = 0;   // 1.0 linear (0 dB)
            for (int i = 10; i < 100; i++) ten[i] = -300; // dead
            SelfTest.Check(ChannelMath.OccupiedBandwidthHz(ten, 100.0, 0.99) == 1000.0,
                "OBW: ten unit-power bins among zeros -> EXACTLY 10 bins (the 0.5%-per-side rule cannot drop a unit bin)");
            var spread = new double[15];
            spread[0] = spread[1] = spread[2] = -3.9794;     // ~0.4 linear
            spread[12] = spread[13] = spread[14] = -3.9794;
            for (int i = 3; i < 12; i++) spread[i] = 0;      // 1.0 linear x9
            SelfTest.Check(ChannelMath.OccupiedBandwidthHz(spread, 1.0, 0.99) == 15.0,
                "OBW: edge bins whose power fits within the 0.5% allowance are dropped from BOTH sides (here 0.4/10.2 = 3.9% each side is NOT dropped - the conservative reading)");
            // R162b: in the dB domain a dead trace is the UNDERFLOW -
            // at -4000 dB, 10^(x/10) is EXACTLY 0.0. A 0 dB array is FULL
            // POWER (1.0 linear - the third dB slip of this class) and
            // honestly occupies ALL 10 bins. An empty trace is dead too.
            var deadDb = new double[10];
            for (int i = 0; i < 10; i++) deadDb[i] = -4000;
            bool obwDead = false;
            try { ChannelMath.OccupiedBandwidthHz(deadDb, 1.0, 0.99); }
            catch (ArgumentException) { obwDead = true; }
            bool obwEmpty = false;
            try { ChannelMath.OccupiedBandwidthHz(new double[0], 1.0, 0.99); }
            catch (ArgumentException) { obwEmpty = true; }
            SelfTest.Check(obwDead && obwEmpty
                && ChannelMath.OccupiedBandwidthHz(new double[10], 1.0, 0.99) == 10.0,
                "OBW: a dead trace refused (the dB-domain dead trace is the UNDERFLOW - -4000 dB bins and an empty trace both throw; a 0 dB trace is FULL power and honestly occupies all 10 bins - the third dB slip of this class)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { ChannelMath.OccupiedBandwidthHz(new double[10], 1.0, 1.5); },
                "OBW: a fraction outside (0,1) refused");

            SelfTest.Check(Math.Abs(ChannelMath.AcprDb(new double[] { 0, 0 }, new double[] { -30, -30 }) + 30.0) < tol,
                "ACPR: main [0, 0] dB, adjacent [-30, -30] dB -> 10*log10(0.002/2) = -30 dB exactly (the ratio, binHz-free; only exact-dB fixtures for hand goldens - the first draft treated -27 dB as 0.002)");
            SelfTest.Check(Math.Abs(ChannelMath.AcprDb(new double[] { 0, 0 }, new double[] { -27, -30 })
                - 10.0 * Math.Log10((Math.Pow(10.0, -2.7) + Math.Pow(10.0, -3.0)) / 2.0)) < tol,
                "ACPR: a computed mixed case ([-27, -30] dB adjacent) - the golden is the computed 10*log10((10^-2.7 + 10^-3)/2)");
            SelfTest.CheckThrows<ArgumentException>(delegate
            { ChannelMath.AcprDb(new double[] { -4000 }, new double[] { 0 }); },
                "ACPR: a main channel so deep it underflows to zero power refused");
        }

        /// <summary>The one-bin QP recurrence, stateless (the mirror's helper).</summary>
        private static double[] QpState(double[] env, double dt)
        {
            double ac = 1.0 - Math.Exp(-dt / 0.001);
            double ad = 1.0 - Math.Exp(-dt / 0.16);
            var q = new double[env.Length];
            q[0] = env[0];
            for (int i = 1; i < env.Length; i++)
            {
                q[i] = q[i - 1] + (env[i] - q[i - 1]) * (env[i] > q[i - 1] ? ac : ad);
            }
            return q;
        }

        /// <summary>The steady-state QP reading of a pulse train at a
        /// given PRF (frames of dt = 1 ms).</summary>
        private static double SteadyQp(double prfHz)
        {
            int period = Math.Max(1, (int)Math.Round(1.0 / prfHz / 0.001));
            var env = new double[4000];
            for (int n = 0; n < 4000; n++) env[n] = n % period == 0 ? 1.0 : 0.0;
            return QpState(env, 0.001)[env.Length - 1];
        }
    }



    // ====================================================================
    // E4.7 (R164, gap C2): the FRAME DASHBOARD — name=value frames from
    // the console's RX stream become named live channels for the
    // workbench charts (the Serial Studio gap, on OUR chart stack). The
    // engine is the SerialLineTap's SIBLING: the same line rules
    // (terminator pairs collapse across chunks, partial lines held, a
    // non-ASCII byte kills the line, every drop counted) generalized to
    // name=value pairs — comma-separated, whitespace tolerated,
    // InvariantCulture doubles, NaN/Infinity REJECTED (the R163 lesson),
    // duplicate name in a frame -> LAST wins, every comma segment is a
    // pair attempt, a frame with >= 1 good pair survives with its bad
    // pairs counted, channels are first-seen-ordered independent
    // drop-oldest rings, and the maxChannels cap is honest (refused
    // pairs are counted, never silently dropped). Pinned by
    // mirror_r164.py (17/17, written FIRST — and it caught SIX of its
    // own fixture bugs before any C# existed: cumulative counter
    // arithmetic x3, the \r\n\r\n phantom-empty-line assumption, the
    // no-'='-segment-is-a-pair-attempt rule, and 1e400 overflowing to
    // infinity on BOTH engines).
    // ====================================================================

    internal static class FrameDashboardTests
    {
        public static void Run()
        {
            SelfTest.Section("The frame dashboard - name=value channels (E4.7)");

            var d = new FrameDashboard(1024, 8);
            d.Feed(Ascii("temp=23.5,pressure=1013.25\n"));
            double tempLast, pressureLast;
            bool tempHas = d.TryGetLast("temp", out tempLast);
            bool pressureHas = d.TryGetLast("pressure", out pressureLast);
            string[] names1 = d.ChannelNames();
            SelfTest.Check(names1.Length == 2 && names1[0] == "temp" && names1[1] == "pressure"
                && tempHas && tempLast == 23.5 && pressureHas && pressureLast == 1013.25
                && d.Count("temp") == 1,
                "frame parse: two channels in FIRST-SEEN order with the exact values and TryGetLast");

            SelfTest.Check(d.FramesParsed == 1 && d.FramesSkipped == 0 && d.PairsParsed == 2
                && d.PairsSkipped == 0 && d.BytesFed == 27,
                "counters: one frame, two pairs, nothing skipped, every byte accounted");

            d.Feed(Ascii("temp=24.0\n"));
            SelfTest.Check(d.Count("temp") == 2 && d.Count("pressure") == 1
                && Same(d.Samples("temp"), new double[] { 23.5, 24.0 }),
                "independent growth: a frame not naming pressure does not grow it (channels count samples independently)");

            d.Feed(Ascii("temp=30,temp=31\n"));
            SelfTest.Check(d.TryGetLast("temp", out tempLast) && tempLast == 31
                && d.Count("temp") == 3 && d.PairsParsed == 5,
                "duplicate name in one frame: LAST wins, both pairs counted (cumulative 2+1+2)");

            d.Feed(Ascii("  hum = 55.5 ,  co2 = 800  \r\n"));
            double humLast, co2Last;
            string[] names2 = d.ChannelNames();
            SelfTest.Check(names2.Length == 4 && names2[2] == "hum" && names2[3] == "co2"
                && d.TryGetLast("hum", out humLast) && humLast == 55.5
                && d.TryGetLast("co2", out co2Last) && co2Last == 800.0,
                "whitespace tolerance around names and values (and \\r\\n = ONE terminator)");

            // chunk continuity: five arbitrary cuts == one feed
            var one = new FrameDashboard(64, 8);
            one.Feed(Ascii("a=1,b=2.5,c=-3\nd=4e2\n"));
            var split = new FrameDashboard(64, 8);
            split.Feed(Ascii("a=1,b"));
            split.Feed(Ascii("=2.5,c=-3"));
            split.Feed(Ascii("\nd"));
            split.Feed(Ascii("=4e2"));
            split.Feed(Ascii("\n"));
            string[] oneNames = one.ChannelNames();
            bool allSame = oneNames.Length == split.ChannelNames().Length;
            for (int i = 0; allSame && i < oneNames.Length; i++)
            {
                allSame = oneNames[i] == split.ChannelNames()[i]
                    && one.Samples(oneNames[i]).SequenceEqual(split.Samples(oneNames[i]));
            }
            SelfTest.Check(allSame && one.FramesParsed == split.FramesParsed
                && one.PairsParsed == split.PairsParsed,
                "chunk continuity: five arbitrary cuts == one feed (channels, values, counters)");

            var cr = new FrameDashboard(64, 8);
            cr.Feed(Ascii("x=1\r"));
            cr.Feed(Ascii("\ny=2\r\n"));
            SelfTest.Check(cr.ChannelNames().Length == 2 && cr.FramesParsed == 2 && cr.FramesSkipped == 0,
                "terminators: a lone \\r ends a line; \\r\\n split across chunks is ONE terminator");

            var blank = new FrameDashboard(64, 8);
            blank.Feed(Ascii("a=1\n\n\nb=2\r\n\r\n"));
            SelfTest.Check(blank.FramesParsed == 2 && blank.FramesSkipped == 2,
                "empty lines are skipped AND counted; \\r\\n\\r\\n collapses to NOTHING (no phantom empty line)");

            var bad = new FrameDashboard(64, 8);
            bad.Feed(Ascii("hello\n"));
            bad.Feed(Ascii("a=xx,b=2\n"));
            bad.Feed(Ascii("a=NaN,b=1e400\n"));   // 1e400 overflows to Infinity on BOTH engines -> refused
            bad.Feed(Ascii("=5\n"));
            bad.Feed(Ascii("a=\n"));
            bad.Feed(Ascii("a=1=2\n"));
            double badB;
            SelfTest.Check(bad.FramesParsed == 1 && bad.FramesSkipped == 5
                && bad.PairsParsed == 1 && bad.PairsSkipped == 7
                && bad.TryGetLast("b", out badB) && badB == 2.0,
                "garbage lines skipped; a frame with >= 1 good pair survives; every comma SEGMENT is a pair attempt (a no-'=' segment counts)");

            var fin = new FrameDashboard(64, 8);
            fin.Feed(Ascii("nan=NaN,inf=Infinity,minus_inf=-Infinity,ok=1e3,neg=-7\n"));
            string[] finNames = fin.ChannelNames();
            double okLast, negLast;
            SelfTest.Check(fin.PairsParsed == 2 && fin.PairsSkipped == 3
                && finNames.Length == 2 && finNames[0] == "ok" && finNames[1] == "neg"
                && fin.TryGetLast("ok", out okLast) && okLast == 1000.0
                && fin.TryGetLast("neg", out negLast) && negLast == -7.0,
                "non-finite values refused (NaN, +Inf, -Inf) while 1e3 and negatives parse");

            var ring = new FrameDashboard(4, 8);
            ring.Feed(Ascii("v=1\nv=2\nv=3\nv=4\nv=5\nv=6\nv=7\nv=8\nv=9\nv=10\n"));
            SelfTest.Check(ring.Count("v") == 4
                && Same(ring.Samples("v"), new double[] { 7, 8, 9, 10 })
                && ring.ValuesDropped == 6,
                "drop-oldest ring: capacity 4 keeps the NEWEST 4, drops counted");

            var cap = new FrameDashboard(64, 2);
            cap.Feed(Ascii("a=1,b=2,c=3\n"));    // c: no slot left
            cap.Feed(Ascii("a=10,c=30\n"));      // c refused AGAIN; a keeps updating
            cap.Feed(Ascii("c=40\n"));           // refused-only frame: understood (parsed), landing refused
            double capA, capB;
            SelfTest.Check(cap.ChannelNames().Length == 2 && cap.PairsRefused == 3
                && cap.TryGetLast("a", out capA) && capA == 10.0
                && cap.TryGetLast("b", out capB) && capB == 2.0
                && cap.FramesParsed == 3 && cap.FramesSkipped == 0,
                "maxChannels: the third name refused and COUNTED (the chart has 7 lines - the cap is honest); existing channels keep updating");

            var ordr = new FrameDashboard(64, 8);
            ordr.Feed(Ascii("z=1,m=2\n"));
            ordr.Feed(Ascii("m=3,a=4\n"));
            string[] ordrNames = ordr.ChannelNames();
            SelfTest.Check(ordrNames.Length == 3 && ordrNames[0] == "z" && ordrNames[1] == "m" && ordrNames[2] == "a",
                "first-seen order is stable when later frames reorder the names");

            var nasc = new FrameDashboard(64, 8);
            nasc.Feed(new byte[] { 116, 194, 176, 61, 53, 10 });   // "t" 0xC2 0xB0 "=" "5" "\n" (UTF-8 degree sign)
            SelfTest.Check(nasc.FramesSkipped == 1 && nasc.ChannelNames().Length == 0,
                "a non-ASCII byte invalidates the WHOLE line (skipped, counted)");

            var unk = new FrameDashboard(64, 8);
            double ghost;
            SelfTest.Check(unk.Count("ghost") == 0 && unk.Samples("ghost").Length == 0
                && !unk.TryGetLast("ghost", out ghost),
                "an unknown channel reads as empty (count 0, no samples, TryGetLast false)");

            var clr = new FrameDashboard(4, 8);
            clr.Feed(Ascii("k=1\n"));
            clr.Clear();
            SelfTest.Check(clr.ChannelNames().Length == 0 && clr.FramesParsed == 0 && clr.BytesFed == 0
                && clr.PairsRefused == 0 && clr.ValuesDropped == 0,
                "Clear: channels and every counter reset");

            SelfTest.CheckThrows<ArgumentException>(delegate
            { new FrameDashboard(0, 8); }, "construction: history < 1 refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
            { new FrameDashboard(64, 0); }, "construction: maxChannels 0 refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
            { new FrameDashboard(64, 65); }, "construction: maxChannels 65 refused");
        }

        private static byte[] Ascii(string text)
        {
            return Encoding.ASCII.GetBytes(text);
        }

        private static bool Same(double[] a, double[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }
    }

    // ====================================================================
    // E4.7 (R163): PRBS (G7) + BANDWIDTH-ADJUSTABLE NOISE (G8) + THE
    // HARMONIC EDITOR (G10). PrbsGenerator: a maximal GALOIS LFSR over
    // the standard BERT masks (PN3..PN25, PN28..PN32 - 26/27 are not in
    // the standard table, refused honestly), pinned BIT FOR BIT by the
    // mirror (mirror_r163.py, 19/19 - whose own first draft used the
    // Fibonacci-parity update and collapsed PN3 to a 3-state cycle; the
    // Galois form visits all 2^n - 1 states). FilteredSource: the
    // bandwidth knob - a one-pole low-pass WRAPPER over any source
    // (cutoff >= Nyquist = the full band = exact passthrough; NaN is
    // guarded explicitly - it slips past every comparison, the mirror
    // caught it; y[0] = x[0], no cold-start transient). Noise = the
    // EXISTING seeded Gaussian engine wrapped (or bare, when white) -
    // one noise engine. Harmonic = a structured Tones recipe (frequency
    // = k*f0) - the factory builds it and RECURSES, so the editor rides
    // the existing sum engine. The mirror's physics lessons pinned
    // here: the init transient's squared energy integrates to
    // ~1/(2*alpha*N) of the window (measure the steady state on the
    // TAIL), and a harmonic SUM's period is the LCM of the components.
    // ====================================================================

    internal static class PrbsNoiseHarmonicTests
    {
        public static void Run()
        {
            SelfTest.Section("PRBS + bandwidth noise + the harmonic editor (E4.7)");

            const double tol = 1e-12;

            // ---- G7: PRBS --------------------------------------------------
            var pn3 = new PrbsGenerator(20000, 5000, 3);   // 4 samples per bit
            double[] pn3Stream = pn3.Generate(56);
            int[] pn3Bits = BitsOf(pn3Stream, 4);
            bool periodOk = true;
            for (int k = 0; k < 7; k++)
            {
                if (pn3Bits[k + 7] != pn3Bits[k]) { periodOk = false; break; }
            }
            int ones = 0;
            for (int k = 0; k < 7; k++) ones += pn3Bits[k];
            SelfTest.Check(periodOk && ones == 4
                && pn3Bits[0] == 1 && pn3Bits[1] == 1 && pn3Bits[2] == 0 && pn3Bits[3] == 0
                && pn3Bits[4] == 1 && pn3Bits[5] == 0 && pn3Bits[6] == 1,
                "PRBS PN3: period 7 exactly, the m-sequence balance (4 ones / 3 zeros), and the mirror's bit-for-bit sequence 1100101");

            var pn7 = new PrbsGenerator(20000, 5000, 7);
            int[] pn7Bits = BitsOf(pn7.Generate(1016), 4);
            bool pn7Period = true;
            for (int k = 0; k < 127; k++)
            {
                if (pn7Bits[k + 127] != pn7Bits[k]) { pn7Period = false; break; }
            }
            int pn7Ones = 0;
            for (int k = 0; k < 127; k++) pn7Ones += pn7Bits[k];
            SelfTest.Check(pn7Period && pn7Ones == 64,
                "PRBS PN7: period 127 exactly (254 bits = two periods), balance 64 ones / 63 zeros");

            var pn15 = new PrbsGenerator(20000, 5000, 15);
            int[] pn15Bits = BitsOf(pn15.Generate(262136), 4);
            bool pn15Period = true;
            for (int k = 0; k < 32767; k++)
            {
                if (pn15Bits[k + 32767] != pn15Bits[k]) { pn15Period = false; break; }
            }
            SelfTest.Check(pn15Period,
                "PRBS PN15: period 32767 exactly (the ITU O.151 workhorse - 65,534 bits = two periods)");

            var pn23 = new PrbsGenerator(20000, 5000, 23);
            int[] pn23Bits = BitsOf(pn23.Generate(128), 4);
            string head = "";
            for (int k = 0; k < 32; k++) head += pn23Bits[k];
            SelfTest.Check(head == "11111111111111100000000000000011",
                "PRBS PN23: the first 32 bits from the all-ones seed match the mirror bit-for-bit (" + head + ")");

            var rate = new PrbsGenerator(10000, 1000, 3);   // 10 samples per bit
            double[] rateStream = rate.Generate(30);
            bool holdOk = true;
            for (int b = 0; b < 3; b++)
            {
                for (int i = 0; i < 10; i++)
                {
                    if (rateStream[b * 10 + i] != (b == 0 ? 1 : b == 1 ? 1 : 0)) { holdOk = false; }
                }
            }
            SelfTest.Check(holdOk && rateStream[0] == 1 && rateStream[10] == 1 && rateStream[20] == 0,
                "PRBS: bits -> samples (10 samples per bit at 1000 bit/s) - each bit held exactly");

            var whole = new PrbsGenerator(10000, 1000, 7).Generate(100);
            var split = new PrbsGenerator(10000, 1000, 7);
            double[] part1 = split.Generate(37);
            double[] part2 = split.Generate(63);
            SelfTest.Check(Same(part1, SliceOf(whole, 0, 37)) && Same(part2, SliceOf(whole, 37, 100)),
                "PRBS: chunk-continuous at any cut (37+63 == 100, exact)");
            SelfTest.Check(Same(new PrbsGenerator(10000, 1000, 7).Generate(50),
                                new PrbsGenerator(10000, 1000, 7).Generate(50)),
                "PRBS: a fresh source replays bit-exact (the re-entry reset)");

            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PrbsGenerator(10000, 1000, 2); }, "PRBS: order 2 refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PrbsGenerator(10000, 1000, 26); }, "PRBS: order 26 refused (not in the standard BERT table)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PrbsGenerator(10000, 1000, 33); }, "PRBS: order 33 refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PrbsGenerator(10000, 0, 7); }, "PRBS: bit rate 0 refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PrbsGenerator(10000, 5000, 7); }, "PRBS: bit rate at Nyquist refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PrbsGenerator(10000, 1000, 3, 0); }, "PRBS: the all-zero seed refused (absorbing)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new PrbsGenerator(10000, 1000, 3, 8); }, "PRBS: a seed too wide for the order refused");

            // ---- G8: the one-pole filter wrapper ---------------------------
            var stepTable = new double[20];
            for (int i = 5; i < 20; i++) stepTable[i] = 1.0;
            var stepFiltered = new FilteredSource(new ArbitrarySignal(stepTable, 10000, true), 100.0);
            double[] stepOut = stepFiltered.Generate(20);
            double alpha = 1.0 - Math.Exp(-2.0 * Math.PI * 100.0 / 10000);
            bool stepOk = stepOut[0] == 0 && stepOut[4] == 0 && Math.Abs(stepOut[5] - alpha) < tol;
            for (int j = 1; j < 15 && stepOk; j++)
            {
                if (Math.Abs(stepOut[5 + j] - (1.0 - Math.Pow(1.0 - alpha, j + 1))) >= tol) stepOk = false;
            }
            SelfTest.Check(stepOk,
                "filter: the step response is the exact one-pole recurrence (the step sample lands at alpha, NOT 1; then 1-(1-alpha)^(j+1))");

            var bareA = new ArbitrarySignal(stepTable, 10000, true);
            var bareB = new ArbitrarySignal(stepTable, 10000, true);
            var passed = new FilteredSource(bareA, 5000.0);   // cutoff == fs/2
            SelfTest.Check(new FilteredSource(bareB, 20000.0).Generate(20) != null
                && Same(passed.Generate(20), bareB.Generate(20)),
                "filter: cutoff >= Nyquist is the FULL BAND - exact passthrough (the wrapper returns the inner stream untouched)");

            var altTable = new double[4096];
            for (int i = 0; i < 4096; i++) altTable[i] = i % 2 == 0 ? 1.0 : -1.0;
            double tailHi = TailRms(new FilteredSource(new ArbitrarySignal(altTable, 10000, true), 2000.0), 4096, 1024);
            double tailLo = TailRms(new FilteredSource(new ArbitrarySignal(altTable, 10000, true), 10.0), 4096, 1024);
            double aHi = 1.0 - Math.Exp(-2.0 * Math.PI * 2000.0 / 10000);
            double aLo = 1.0 - Math.Exp(-2.0 * Math.PI * 10.0 / 10000);
            SelfTest.Check(Math.Abs(tailHi - aHi / (2.0 - aHi)) < 1e-3
                && Math.Abs(tailLo - aLo / (2.0 - aLo)) < 1e-3 && tailLo < tailHi,
                "filter: the steady-state TAIL matches the one-pole Nyquist gain alpha/(2-alpha) at both cutoffs (the whole-window rms would measure the transient's energy ~1/(2*alpha*N) - the mirror's physics catch)");

            var contWhole = new FilteredSource(new ArbitrarySignal(altTable, 10000, true), 100.0).Generate(100);
            var contSrc = new FilteredSource(new ArbitrarySignal(altTable, 10000, true), 100.0);
            double[] cont1 = contSrc.Generate(37);
            double[] cont2 = contSrc.Generate(63);
            SelfTest.Check(Same(cont1, SliceOf(contWhole, 0, 37)) && Same(cont2, SliceOf(contWhole, 37, 100)),
                "filter: chunk-continuous at any cut (the wrapper is stateful across Generate calls)");

            var counted = new FilteredSource(new ArbitrarySignal(altTable, 10000, true), 100.0);
            counted.Generate(40);
            counted.Generate(60);
            bool countOk = counted.SamplesEmitted == 100;
            counted.Reset();
            double[] afterReset = counted.Generate(10);
            var countedPass = new FilteredSource(new ArbitrarySignal(altTable, 10000, true), 5000.0);
            countedPass.Generate(20);
            var countedPrbs = new PrbsGenerator(10000, 1000, 7);
            countedPrbs.Generate(37);
            countedPrbs.Generate(63);
            SelfTest.Check(countOk && counted.SamplesEmitted == 10 && afterReset.Length == 10
                && countedPass.SamplesEmitted == 20 && countedPrbs.SamplesEmitted == 100,
                "sources: SamplesEmitted is part of the ISampleSource contract (the R163a CS0535 catch) - the wrapper accumulates across chunks AND passthrough, Reset zeroes it, the PRBS counts too");

            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new FilteredSource(new ArbitrarySignal(stepTable, 10000, true), 0.0); },
                "filter: cutoff 0 refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new FilteredSource(new ArbitrarySignal(stepTable, 10000, true), double.NaN); },
                "filter: a NaN cutoff refused (it slips past every comparison - guarded explicitly)");
            SelfTest.CheckThrows<ArgumentNullException>(delegate
            { new FilteredSource(null, 100.0); }, "filter: a null inner source refused");

            // ---- G8: the noise path (C#-side pins - the Gaussian engine is
            // seeded C# Random, not mirror-reproducible) --------------------
            var whiteRecipe = new SignalRecipe();
            whiteRecipe.Kind = SignalRecipeKind.NoiseBand;
            whiteRecipe.SampleRateHz = 48000;
            whiteRecipe.NoiseRms = 0.1;
            whiteRecipe.Seed = 42;
            whiteRecipe.NoiseCutoffHz = 24000;   // >= Nyquist: white
            var bandRecipe = new SignalRecipe();
            bandRecipe.Kind = SignalRecipeKind.NoiseBand;
            bandRecipe.SampleRateHz = 48000;
            bandRecipe.NoiseRms = 0.1;
            bandRecipe.Seed = 42;
            bandRecipe.NoiseCutoffHz = 480;      // fs/100
            ISampleSource whiteA = SignalFactory.Create(whiteRecipe);
            ISampleSource whiteB = SignalFactory.Create(whiteRecipe);
            SelfTest.Check(whiteA is SignalGenerator && whiteB is SignalGenerator
                && Same(whiteA.Generate(1000), whiteB.Generate(1000)),
                "noise: the white path builds the BARE seeded generator (no wrapper) and the same seed replays exactly");

            double[] longWhite = whiteA.Generate(100000);
            double sumSq = 0;
            foreach (double v in longWhite) sumSq += v * v;
            double whiteRms = Math.Sqrt(sumSq / longWhite.Length);
            SelfTest.Check(whiteRms > 0.09 && whiteRms < 0.11,
                "noise: the white RMS lands on the request (0.1 +/- 10% over 100k samples): " + whiteRms.ToString("0.0000"));

            ISampleSource banded = SignalFactory.Create(bandRecipe);
            double[] longBand = banded.Generate(100000);
            double bandSumSq = 0;
            foreach (double v in longBand) bandSumSq += v * v;
            double bandRms = Math.Sqrt(bandSumSq / longBand.Length);
            SelfTest.Check(banded is FilteredSource && bandRms < whiteRms,
                "noise: the bandwidth knob works (cutoff fs/100 -> a FilteredSource whose RMS is strictly below the white RMS): "
                + bandRms.ToString("0.0000") + " < " + whiteRms.ToString("0.0000"));

            // ---- G10: the harmonic editor ----------------------------------
            var harm = new SignalRecipe();
            harm.Kind = SignalRecipeKind.Harmonic;
            harm.SampleRateHz = 48000;
            harm.HarmonicFundamentalHz = 100;
            harm.HarmonicAmps = new double[] { 1.0, 0.5 };
            harm.HarmonicPhasesDeg = new double[] { 0, 90 };
            ISampleSource harmSource = SignalFactory.Create(harm);
            double[] harmOut = harmSource.Generate(481);
            SelfTest.Check(Math.Abs(harmOut[0] - 0.5) < tol
                && Math.Abs(harmOut[120] - 0.5) < tol,
                "harmonic: the formula pin - i=0 is EXACTLY 0.5 (sin(0) + 0.5*sin(pi/2)); at i=120 the fundamental peaks and the second harmonic sits at -1 -> 0.5");

            bool lcmOk = true;
            double[] harmLong = SignalFactory.Create(harm).Generate(970);   // R163c: i+480 needs a window >= 490 - the 481-sample pin buffer was too short
            for (int i = 0; i < 10; i++)
            {
                if (Math.Abs(harmLong[i] - harmLong[i + 480]) > 1e-9) { lcmOk = false; break; }
            }
            SelfTest.Check(lcmOk && Math.Abs(harmLong[50] - harmLong[50 + 240]) > 1e-6,
                "harmonic: the SUM's period is the LCM - 480 samples (the fundamental's period); 240 alone is NOT a period");

            var tonesEquiv = new SignalRecipe();
            tonesEquiv.Kind = SignalRecipeKind.Tones;
            tonesEquiv.SampleRateHz = 48000;
            tonesEquiv.Tones.Add(new ToneRecipe { FrequencyHz = 100, Amplitude = 1.0, PhaseDeg = 0 });
            tonesEquiv.Tones.Add(new ToneRecipe { FrequencyHz = 200, Amplitude = 0.5, PhaseDeg = 90 });
            SelfTest.Check(Same(harmOut, SignalFactory.Create(tonesEquiv).Generate(481)),
                "harmonic: ONE ENGINE - the factory-built harmonic source is SAMPLE-EXACT equal to the equivalent Tones recipe (the editor rides the sum engine)");

            // ---- the recipe layer ------------------------------------------
            SignalRecipe harmBack = SignalRecipe.FromDict(harm.ToDict());
            SelfTest.Check(harmBack.Kind == SignalRecipeKind.Harmonic
                && harmBack.HarmonicFundamentalHz == 100
                && harmBack.HarmonicAmps.Length == 2
                && harmBack.HarmonicAmps[0] == 1.0 && harmBack.HarmonicAmps[1] == 0.5
                && harmBack.HarmonicPhasesDeg[0] == 0 && harmBack.HarmonicPhasesDeg[1] == 90,
                "recipe round-trip: the harmonic arrays survive ToDict->FromDict");

            var prbsRecipe = new SignalRecipe();
            prbsRecipe.Kind = SignalRecipeKind.Prbs;
            prbsRecipe.SampleRateHz = 48000;
            prbsRecipe.PrbsOrder = 23;
            prbsRecipe.PrbsBitRateHz = 9600;   // R163c: 1000000 was ABOVE Nyquist at fs=48000 - the recipe was invalid
            prbsRecipe.PrbsSeed = 12345;
            SignalRecipe prbsBack = SignalRecipe.FromDict(prbsRecipe.ToDict());
            SelfTest.Check(prbsBack.Kind == SignalRecipeKind.Prbs && prbsBack.PrbsOrder == 23
                && prbsBack.PrbsBitRateHz == 9600 && prbsBack.PrbsSeed == 12345,
                "recipe round-trip: the PRBS triple (order, bit rate, seed) survives ToDict->FromDict");
            SignalRecipe noiseBack = SignalRecipe.FromDict(bandRecipe.ToDict());
            SelfTest.Check(noiseBack.Kind == SignalRecipeKind.NoiseBand
                && noiseBack.NoiseRms == 0.1 && noiseBack.NoiseCutoffHz == 480 && noiseBack.Seed == 42,
                "recipe round-trip: the noise fields (RMS reused, cutoff new, seed reused) survive");

            SelfTest.Check(prbsRecipe.Describe() == "PRBS PN23 @ 9600 bit/s @ 48000 Hz"
                && whiteRecipe.Describe() == "Noise 0.1 RMS / white @ 48000 Hz"
                && bandRecipe.Describe() == "Noise 0.1 RMS / 480 Hz bw @ 48000 Hz"
                && harm.Describe() == "Harmonics 2 @ 100 Hz @ 48000 Hz",
                "recipe describe: the four exact goldens ("
                + prbsRecipe.Describe() + " | " + whiteRecipe.Describe() + " | "
                + bandRecipe.Describe() + " | " + harm.Describe() + ")");

            var badOrder = new SignalRecipe();
            badOrder.Kind = SignalRecipeKind.Prbs;
            badOrder.SampleRateHz = 48000;
            badOrder.PrbsOrder = 26;
            badOrder.PrbsBitRateHz = 9600;
            var badRate = new SignalRecipe();
            badRate.Kind = SignalRecipeKind.Prbs;
            badRate.SampleRateHz = 48000;
            badRate.PrbsOrder = 7;
            badRate.PrbsBitRateHz = 24000;
            var badSeed = new SignalRecipe();
            badSeed.Kind = SignalRecipeKind.Prbs;
            badSeed.SampleRateHz = 48000;
            badSeed.PrbsOrder = 7;
            badSeed.PrbsBitRateHz = 9600;
            badSeed.PrbsSeed = 1 << 20;   // does not fit 7 bits
            var badCut = new SignalRecipe();
            badCut.Kind = SignalRecipeKind.NoiseBand;
            badCut.SampleRateHz = 48000;
            badCut.NoiseRms = 0.1;
            badCut.NoiseCutoffHz = 0;
            var badFund = new SignalRecipe();
            badFund.Kind = SignalRecipeKind.Harmonic;
            badFund.SampleRateHz = 48000;
            badFund.HarmonicFundamentalHz = 0;
            badFund.HarmonicAmps = new double[] { 1 };
            badFund.HarmonicPhasesDeg = new double[] { 0 };
            var badHigh = new SignalRecipe();
            badHigh.Kind = SignalRecipeKind.Harmonic;
            badHigh.SampleRateHz = 48000;
            badHigh.HarmonicFundamentalHz = 1000;
            badHigh.HarmonicAmps = new double[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };
            badHigh.HarmonicPhasesDeg = new double[25];
            var badParallel = new SignalRecipe();
            badParallel.Kind = SignalRecipeKind.Harmonic;
            badParallel.SampleRateHz = 48000;
            badParallel.HarmonicFundamentalHz = 100;
            badParallel.HarmonicAmps = new double[] { 1, 1 };
            badParallel.HarmonicPhasesDeg = new double[] { 0 };
            var badEmpty = new SignalRecipe();
            badEmpty.Kind = SignalRecipeKind.Harmonic;
            badEmpty.SampleRateHz = 48000;
            badEmpty.HarmonicFundamentalHz = 100;
            badEmpty.HarmonicAmps = new double[0];
            badEmpty.HarmonicPhasesDeg = new double[0];
            SelfTest.Check(badOrder.Validate() != null && badRate.Validate() != null
                && badSeed.Validate() != null && badCut.Validate() != null
                && badFund.Validate() != null && badHigh.Validate() != null
                && badParallel.Validate() != null && badEmpty.Validate() != null
                && prbsRecipe.Validate() == null && whiteRecipe.Validate() == null
                && bandRecipe.Validate() == null && harm.Validate() == null,
                "recipe validate: the honest rejections (order 26, bit rate at Nyquist, a seed that does not fit the order, cutoff 0, fundamental 0, harmonic 25 above Nyquist, non-parallel arrays, an empty editor) and the four valid recipes pass");

            ISampleSource prbsBuilt = SignalFactory.Create(prbsRecipe);
            SelfTest.Check(prbsBuilt is PrbsGenerator && prbsBuilt.Generate(32).Length == 32,
                "recipe factory: the PRBS recipe builds a PrbsGenerator and generates");
        }

        private static int[] BitsOf(double[] stream, int samplesPerBit)
        {
            int n = stream.Length / samplesPerBit;
            var bits = new int[n];
            for (int k = 0; k < n; k++) bits[k] = stream[k * samplesPerBit] > 0.5 ? 1 : 0;
            return bits;
        }

        private static double TailRms(FilteredSource source, int total, int tail)
        {
            double[] x = source.Generate(total);
            double sumSq = 0;
            for (int i = x.Length - tail; i < x.Length; i++) sumSq += x[i] * x[i];
            return Math.Sqrt(sumSq / tail);
        }

        private static bool Same(double[] a, double[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static double[] SliceOf(double[] x, int start, int end)
        {
            var part = new double[end - start];
            for (int i = 0; i < part.Length; i++) part[i] = x[start + i];
            return part;
        }
    }

    // ====================================================================
    // E4.2 (R139): the order WATERFALL over an RPM sweep. Goldens are the
    // Python mirror's output (computed BEFORE the code): the 10->20 Hz
    // linear sweep (4096 Hz, 4 s, 4 PPR, blocks of 1024) \u2014 239 edges,
    // 16 blocks all measured, RPM 619.91 -> 1180.28 strictly increasing,
    // order-2 smeared 0.487..0.512 by the sweep itself (the short-block
    // resolution physics a Campbell diagram shows).
    // ====================================================================

    internal static class MotorWaterfallTests
    {
        public static void Run()
        {
            SelfTest.Section("Motor/order waterfall (E4.2)");

            const int n = 16384;
            const double fs = 4096.0;
            const int ppr = 4;

            // the fixture: rotation 10 + 2.5t Hz; rev-phase 10t + 1.25t^2
            var edges = new System.Collections.Generic.List<int>();
            for (int k = 1; ; k++)
            {
                double t = (-10.0 + Math.Sqrt(100.0 + 1.25 * k)) / 2.5;
                if (t >= 4.0) break;
                edges.Add((int)Math.Round(t * fs));
            }
            var signal = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = i / fs;
                signal[i] = 0.5 * Math.Sin(2.0 * 2.0 * Math.PI * (10.0 * t + 1.25 * t * t));
            }
            SelfTest.Check(edges.Count == 239 && edges[0] == 102 && edges[238] == 16333,
                "waterfall fixture: 239 tach edges, first at 102, last at 16333 (the mirrored sweep)");

            int[] orders = { 1, 2 };
            OrderWaterfallResult result = OrderWaterfall.Analyze(signal, fs,
                edges.ToArray(), ppr, orders, 1024, 1024);
            SelfTest.Check(result.Blocks.Count == 16 && result.SkippedBlocks == 0
                && result.Orders.Length == 2 && result.BlockSamples == 1024,
                "waterfall: 16 blocks of 1024, none skipped, orders {1, 2}");
            SelfTest.Check(Near(result.Blocks[0].Rpm, 619.9103139013453)
                && Near(result.Blocks[0].TimeSec, 0.0)
                && Near(result.Blocks[0].OrderPeaks[0], 0.07068636068478187)
                && Near(result.Blocks[0].OrderPeaks[1], 0.4895194137632842),
                "waterfall block 0: RPM 619.91, order-1 leakage 70.7 m, order-2 0.4895 (the mirrored goldens)");
            SelfTest.Check(Near(result.Blocks[7].Rpm, 880.6174200661521)
                && Near(result.Blocks[7].TimeSec, 1.75)
                && Near(result.Blocks[7].OrderPeaks[1], 0.5052529256249336),
                "waterfall block 7 (t = 1.75 s): RPM 880.62, order-2 0.5053");
            SelfTest.Check(Near(result.Blocks[15].Rpm, 1180.277481323373)
                && Near(result.Blocks[15].TimeSec, 3.75)
                && Near(result.Blocks[15].OrderPeaks[1], 0.5036279566654321),
                "waterfall block 15 (t = 3.75 s): RPM 1180.28, order-2 0.5036");

            bool increasing = true;
            double previous = double.NegativeInfinity;
            double minOrder2 = double.MaxValue, maxOrder2 = double.MinValue;
            foreach (WaterfallBlock block in result.Blocks)
            {
                if (block.Rpm <= previous) increasing = false;
                previous = block.Rpm;
                if (block.OrderPeaks[1] < minOrder2) minOrder2 = block.OrderPeaks[1];
                if (block.OrderPeaks[1] > maxOrder2) maxOrder2 = block.OrderPeaks[1];
            }
            SelfTest.Check(increasing, "waterfall: the RPM profile is strictly increasing (the run-up)");
            SelfTest.Check(Near(minOrder2, 0.4869972830020439)
                && Near(maxOrder2, 0.5121883361537412),
                "waterfall: order-2 smears 0.487..0.512 across the sweep (the short-block resolution physics)");

            // ---- skipped blocks: no reference, no verdict ---------------------
            // catch #36: the first sparse fixture was head-invented (3 edges
            // in block 0) and wrongly demanded a measured block — one
            // revolution needs ppr+1 = 5 edges. The mirrored fixture: five
            // edges inside block 0 (RPM exactly 307.2), none elsewhere.
            OrderWaterfallResult sparse = OrderWaterfall.Analyze(signal, fs,
                new[] { 100, 300, 500, 700, 900 }, ppr, orders, 1024, 1024);
            SelfTest.Check(sparse.Blocks.Count == 16 && sparse.SkippedBlocks == 15
                && Near(sparse.Blocks[0].Rpm, 307.2)
                && sparse.Blocks[0].OrderPeaks != null
                && sparse.Blocks[0].OrderPeaks.Length == 2
                && double.IsNaN(sparse.Blocks[1].Rpm)
                && sparse.Blocks[1].OrderPeaks == null,
                "waterfall: a block without a measurable revolution is skipped (Rpm NaN, no orders) \u2014 never a guess");

            // ---- overlap -------------------------------------------------------
            OrderWaterfallResult overlap = OrderWaterfall.Analyze(signal, fs,
                edges.ToArray(), ppr, orders, 1024, 512);
            SelfTest.Check(overlap.Blocks.Count == 31 && overlap.SkippedBlocks == 0,
                "waterfall: hop 512 overlaps \u2014 31 blocks");

            // ---- refusals --------------------------------------------------------
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate
                {
                    OrderWaterfall.Analyze(signal, fs, edges.ToArray(), ppr, orders, 1024, 0);
                },
                "waterfall: a hop < 1 is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate
                {
                    OrderWaterfall.Analyze(signal, fs, edges.ToArray(), ppr, orders, 1, 1);
                },
                "waterfall: a block size < 2 is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    OrderWaterfall.Analyze(signal, fs, new[] { 500, 400 }, ppr, orders, 1024, 1024);
                },
                "waterfall: non-increasing edges are refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate
                {
                    OrderWaterfall.Analyze(signal, fs, new[] { n + 5 }, ppr, orders, 1024, 1024);
                },
                "waterfall: an edge outside the vibration capture is refused (one clock)");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.2 (R137): the Motor pack opens \u2014 tachometer RPM + steady-state
    // order analysis. Goldens are the Python mirror's output (computed
    // BEFORE the code): the 1920 RPM fixture (4 PPR @ 4096 Hz, 127 honest
    // edges, 31 complete revolutions) and the order rows (1/3/5 with
    // phases +90/0/+60; the non-synchronous 137 Hz probe reads 0.4 and
    // never leaks into an order slot).
    // ====================================================================

    internal static class MotorTests
    {
        public static void Run()
        {
            SelfTest.Section("Motor/tach + orders (E4.2)");

            const int n = 4096;
            const double fs = 4096.0;
            // tach: 128 Hz square (16 high / 16 low) = 32 rev/s @ 4 PPR
            var tach = new double[n];
            for (int i = 0; i < n; i++) tach[i] = (i % 32) < 16 ? 1.0 : 0.0;

            // ---- edges + the RPM profile -----------------------------------
            int[] edges = RpmAnalysis.DetectRisingEdges(tach, 0.2, 0.8);
            SelfTest.Check(edges.Length == 127 && edges[0] == 32 && edges[1] == 64
                && edges[2] == 96 && edges[126] == 4064,
                "tach: 127 rising edges (the tach starts high \u2014 no invented edge at 0; first at 32, last at 4064)");
            RpmProfile profile = RpmAnalysis.FromEdges(edges, fs, 4);
            SelfTest.Check(profile.CompleteRevolutions == 31
                && Near(profile.MeanRpm, 1920.0) && Near(profile.MinRpm, 1920.0)
                && Near(profile.MaxRpm, 1920.0)
                && profile.RpmPerRevolution.Length == 31
                && Near(profile.RpmPerRevolution[30], 1920.0),
                "tach: 31 complete revolutions, mean = min = max = 1920 RPM");
            SelfTest.Check(Near(RpmAnalysis.Analyze(tach, fs, 0.2, 0.8, 4).MeanRpm,
                profile.MeanRpm), "tach: the one-call Analyze matches FromEdges");

            // ---- the vibration signal + orders ------------------------------
            var signal = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = i;
                signal[i] = 0.3 * Math.Sin(2.0 * Math.PI * 32.0 * t / fs)
                    + 0.5 * Math.Cos(2.0 * Math.PI * 96.0 * t / fs)
                    + 0.2 * Math.Sin(2.0 * Math.PI * 160.0 * t / fs + Math.PI / 6.0)
                    + 0.4 * Math.Sin(2.0 * Math.PI * 137.0 * t / fs)
                    + 0.1;
            }
            double rotationHz = profile.MeanRpm / 60.0;
            OrderRow[] rows = OrderAnalysis.AmplitudesAtOrders(signal, fs,
                rotationHz, new[] { 1, 3, 5 });
            SelfTest.Check(rows.Length == 3 && Near(rows[0].FrequencyHz, 32.0)
                && Near(rows[1].FrequencyHz, 96.0) && Near(rows[2].FrequencyHz, 160.0),
                "orders: order N sits at N x rotation (32 / 96 / 160 Hz at 1920 RPM)");
            SelfTest.Check(Near(rows[0].PeakAmplitude, 0.3000000000000001)
                && Near(rows[1].PeakAmplitude, 0.4999999999999999)
                && Near(rows[2].PeakAmplitude, 0.2)
                && Near(rows[0].RmsAmplitude, 0.2121320343559643)
                && Near(rows[1].RmsAmplitude, 0.3535533905932737),
                "orders: the 1x/3x/5x amplitudes read 0.300 / 0.500 / 0.200 (the mirrored goldens)");
            SelfTest.Check(Near(rows[0].PhaseDeg, 90.00000000000001)
                && Math.Abs(rows[1].PhaseDeg) < 1e-9
                && Near(rows[2].PhaseDeg, 59.99999999999928),
                "orders: phases +90 / 0 / +60 deg (the A*cos(2*pi*f*t - phi) convention)");
            SelfTest.Check(Near(OrderAnalysis.PeakAmplitudeAt(signal, fs, 137.0),
                0.4000000000000001),
                "orders: the non-synchronous 137 Hz probe reads 0.400 \u2014 and never leaks into an order slot");

            // ---- refusals ------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { RpmAnalysis.DetectRisingEdges(tach, 0.8, 0.2); },
                "tach: hysteresis with low >= high is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { RpmAnalysis.FromEdges(edges, fs, 0); },
                "tach: pulses-per-revolution < 1 is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { RpmAnalysis.FromEdges(new[] { 10, 50 }, fs, 4); },
                "tach: fewer than one complete revolution is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var bad = (double[])tach.Clone();
                    bad[7] = double.NaN;
                    RpmAnalysis.DetectRisingEdges(bad, 0.2, 0.8);
                },
                "tach: a NaN sample is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate
                {
                    OrderAnalysis.AmplitudesAtOrders(signal, fs, rotationHz,
                        new[] { 1, 100 });
                },
                "orders: order 100 (3200 Hz) is at/above Nyquist \u2014 refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { OrderAnalysis.PeakAmplitudeAt(signal, fs, 0.0); },
                "orders: a non-positive frequency is refused");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.1 (R135): Classes C + D \u2014 the measurement-relative limit
    // tables. Goldens are the Python mirror's output (computed BEFORE the
    // code): Class C fixture (I1 1 Arms + H3 0.35) -> lambda 0.939475,
    // H3 limit 0.2818423814454051, 1 fail, first H3; Class D fixture
    // (P 100 W, H3 0.6 Apk, H5 0.5 Apk) -> limits 0.34 / 0.19, 2 fails.
    // ====================================================================

    internal static class PowerClassCDTests
    {
        public static void Run()
        {
            SelfTest.Section("Power/Class C+D (E4.1)");

            const int n = 1024;
            const double fs = 1024.0;
            var theta = new double[n];
            for (int i = 0; i < n; i++) theta[i] = 2.0 * Math.PI * 50.0 * i / fs;
            var volts = new double[n];
            for (int i = 0; i < n; i++) volts[i] = Math.Sin(theta[i]);

            // ---- Class C: limits are % of I1 (H3 = 30 x lambda %) ----------
            var ampsC = new double[n];   // I1 1 Arms, H3 .35, H5 .08, H7 .06, H2 .01, H11 .02
            for (int i = 0; i < n; i++)
            {
                double t = theta[i];
                ampsC[i] = Math.Sqrt(2.0) * (
                    1.00 * Math.Sin(t) + 0.35 * Math.Sin(3.0 * t)
                    + 0.08 * Math.Sin(5.0 * t) + 0.06 * Math.Sin(7.0 * t)
                    + 0.01 * Math.Sin(2.0 * t) + 0.02 * Math.Sin(11.0 * t));
            }
            PowerMetrics mc = PowerAnalysis.Analyze(volts, ampsC, fs, 20);
            HarmonicGateResult gc = PowerCompliance.EvaluateClassC(mc);
            SelfTest.Check(Near(mc.PowerFactor, 0.9394746048180171)
                && gc.Verdicts.Count == 20 && gc.FailingCount == 1
                && gc.FirstFailingOrder == 3 && !gc.Passed,
                "class C: lambda 0.9395 -> 20 verdicts, one failure at H3");
            HarmonicVerdict ch2 = Verdict(gc, 2), ch3 = Verdict(gc, 3), ch5 = Verdict(gc, 5);
            SelfTest.Check(ch2 != null && Near(ch2.Limit, 0.02) && ch2.Status == LimitStatus.Pass
                && ch3 != null && Near(ch3.Limit, 0.2818423814454051)
                && ch3.Status == LimitStatus.Fail && Near(ch3.Measured, 0.35)
                && ch5 != null && Near(ch5.Limit, 0.1) && ch5.Status == LimitStatus.Pass,
                "class C: H2 limit 20 mA (pass), H3 limit 281.8 mA = 30 x lambda % of I1 (FAIL), H5 100 mA (pass)");

            // ---- Class D: limits = min(mA/W x P, cap) -----------------------
            var voltsD = new double[n];
            var ampsD = new double[n];   // V 200 Vpk; I1 1 Apk, H3 0.6 Apk, H5 0.5 Apk
            for (int i = 0; i < n; i++)
            {
                double t = theta[i];
                voltsD[i] = 200.0 * Math.Sin(t);
                ampsD[i] = 1.0 * Math.Sin(t) + 0.6 * Math.Sin(3.0 * t)
                    + 0.5 * Math.Sin(5.0 * t);
            }
            PowerMetrics md = PowerAnalysis.Analyze(voltsD, ampsD, fs, 20);
            SelfTest.Check(Near(md.ActiveW, 100.0),
                "class D fixture: P = 100 W (inside the 75..600 W applicability)");
            HarmonicGateResult gd = PowerCompliance.EvaluateClassD(md);
            SelfTest.Check(gd.Verdicts.Count == 19 && gd.FailingCount == 2
                && gd.FirstFailingOrder == 3,
                "class D: 19 verdicts, two failures (H3, H5), first H3");
            HarmonicVerdict dh3 = Verdict(gd, 3), dh5 = Verdict(gd, 5), dh7 = Verdict(gd, 7);
            SelfTest.Check(dh3 != null && Near(dh3.Limit, 0.34)
                && dh3.Status == LimitStatus.Fail && Near(dh3.Measured, 0.4242640687119285)
                && dh5 != null && Near(dh5.Limit, 0.19) && dh5.Status == LimitStatus.Fail
                && dh7 != null && Near(dh7.Limit, 0.1) && dh7.Status == LimitStatus.Pass,
                "class D: H3 limit 0.34 A = 3.4 mA/W x 100 W (measured 0.424 FAIL); H5 0.19 A (FAIL); H7 0.1 A (pass)");

            // ---- Vnom scaling ------------------------------------------------
            HarmonicLimitTable a400 = HarmonicLimitTable.Iec61000_3_2_ClassA(400.0);
            HarmonicLimitTable b400 = HarmonicLimitTable.Iec61000_3_2_ClassB(400.0);
            SelfTest.Check(Near(a400.LimitOf(3).Value, 1.3225)
                && Near(b400.LimitOf(3).Value, 1.98375)
                && a400.Name.Contains("400 V")
                && Near(HarmonicLimitTable.Iec61000_3_2_ClassA(230.0).LimitOf(3).Value, 2.30),
                "class A/B Vnom scaling: 230/400 x 2.30 = 1.3225 A (B 1.98375); default 230 V unchanged");

            // ---- refusals ------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var low = new double[n];   // 50 W -> below Class D
                    var vLow = new double[n];
                    for (int i = 0; i < n; i++)
                    {
                        vLow[i] = 100.0 * Math.Sin(theta[i]);
                        low[i] = 1.0 * Math.Sin(theta[i]);
                    }
                    PowerCompliance.EvaluateClassD(PowerAnalysis.Analyze(vLow, low, fs, 20));
                },
                "class D: P = 50 W is outside 75..600 W \u2014 refused (use Class A)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var dc = new double[n];
                    PowerCompliance.EvaluateClassC(PowerAnalysis.Analyze(volts, dc, fs, 20));
                },
                "class C: a capture with no measurable fundamental is refused (limits are relative to I1)");
        }

        private static HarmonicVerdict Verdict(HarmonicGateResult result, int order)
        {
            return result.Verdicts.Find(delegate(HarmonicVerdict v) { return v.Order == order; });
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.1 (R134): drive efficiency (2V2I / 3V3I). Goldens are the Python
    // mirror's output (computed BEFORE the code): 41.6667 % (DC 48 W in,
    // 1-AC 20 W out), 75 % (1-AC 10 W in, 3-AC 7.5 W out) and an honest
    // over-unity 200 % (flagged, never clamped).
    // ====================================================================

    internal static class EfficiencyTests
    {
        public static void Run()
        {
            SelfTest.Section("Power/efficiency (E4.1)");

            const int n = 1024;
            const double fs = 1024.0;
            var theta = new double[n];
            for (int i = 0; i < n; i++) theta[i] = 2.0 * Math.PI * 50.0 * i / fs;

            // ---- 2V2I: DC 48 V x 1 A in; 1-phase 20 Vpk x 2 Apk out --------
            var vdc = new double[n];
            var idc = new double[n];
            var vac = new double[n];
            var iac = new double[n];
            for (int i = 0; i < n; i++)
            {
                vdc[i] = 48.0;
                idc[i] = 1.0;
                vac[i] = 20.0 * Math.Sin(theta[i]);
                iac[i] = 2.0 * Math.Sin(theta[i]);
            }
            EfficiencyResult e2 = EfficiencyAnalysis.Measure2V2I(vdc, idc, vac, iac, fs, 5);
            SelfTest.Check(Near(e2.PinW, 48.0) && Near(e2.PoutW, 20.00000000000002)
                && Near(e2.LossW, 27.99999999999998)
                && Near(e2.EfficiencyPercent, 41.66666666666671)
                && !e2.OverUnity && e2.Mode == "2V2I (DC in, 1-AC out)",
                "eff 2V2I: 48 W DC in, 20 W AC out — loss 28 W, eta 41.667 %");

            // ---- 3V3I: 1-phase 10 Vpk x 2 Apk in; 3-phase 5 Vpk x 1 Apk out --
            // catch #35: the first transcription CLONED THE VOLTAGES as the
            // currents (5 A instead of 1 A -> Pout 37.5 W, eta 375 %) — the
            // engine honestly measured the wrong fixture. Channels get
            // EXPLICIT amplitudes now, never a clone of another channel.
            var vin = new double[n];
            var iin = new double[n];
            var va = new double[n];
            var vb = new double[n];
            var vc = new double[n];
            var ia = new double[n];
            var ib = new double[n];
            var ic = new double[n];
            for (int i = 0; i < n; i++)
            {
                vin[i] = 10.0 * Math.Sin(theta[i]);
                iin[i] = 2.0 * Math.Sin(theta[i]);
                double t = theta[i];
                va[i] = 5.0 * Math.Sin(t);
                vb[i] = 5.0 * Math.Sin(t - 2.0 * Math.PI / 3.0);
                vc[i] = 5.0 * Math.Sin(t + 2.0 * Math.PI / 3.0);
                ia[i] = 1.0 * Math.Sin(t);
                ib[i] = 1.0 * Math.Sin(t - 2.0 * Math.PI / 3.0);
                ic[i] = 1.0 * Math.Sin(t + 2.0 * Math.PI / 3.0);
            }
            EfficiencyResult e3 = EfficiencyAnalysis.Measure3V3I(vin, iin,
                va, vb, vc, ia, ib, ic, fs, 5);
            SelfTest.Check(Near(e3.PinW, 10.00000000000001) && Near(e3.PoutW, 7.5)
                && Near(e3.LossW, 2.500000000000011)
                && Near(e3.EfficiencyPercent, 74.99999999999991)
                && !e3.OverUnity && e3.Mode == "3V3I (1-AC in, 3-AC out)",
                "eff 3V3I: 10 W 1-AC in, 7.5 W 3-AC out — eta 75 %");

            // ---- over-unity: reported and flagged, never clamped -------------
            // 1 W in (1 V x 1 A DC), 20 W out -> 2000 %
            var oneV = new double[n];
            var oneA = new double[n];
            for (int i = 0; i < n; i++) { oneV[i] = 1.0; oneA[i] = 1.0; }
            EfficiencyResult overUnity = EfficiencyAnalysis.Measure2V2I(oneV, oneA,
                vac, iac, fs, 5);
            SelfTest.Check(Near(overUnity.PinW, 1.0) && Near(overUnity.PoutW, 20.00000000000002)
                && Near(overUnity.EfficiencyPercent, 2000.000000000002)
                && overUnity.OverUnity && overUnity.LossW < 0,
                "eff: a Pout > Pin reading is reported at 2000 % with the OverUnity flag — never clamped");

            // ---- refusals -------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var zeros = new double[n];
                    EfficiencyAnalysis.Measure2V2I(zeros, zeros, vac, iac, fs, 5);
                },
                "eff: an input drawing no power is refused (efficiency undefined)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { EfficiencyAnalysis.Measure2V2I(vdc, new double[n - 1], vac, iac, fs, 5); },
                "eff: mismatched DC channel lengths are refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var bad = (double[])idc.Clone();
                    bad[3] = double.NaN;
                    EfficiencyAnalysis.Measure2V2I(vdc, bad, vac, iac, fs, 5);
                },
                "eff: a NaN input sample is refused");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.1 (R133): three-phase + Clarke-Park. Goldens are the Python
    // mirror's output (computed BEFORE the code): four fixtures at
    // 1024 samples / 1024 Hz / 50 Hz — A balanced unity, B balanced 60-deg
    // lag, C unbalanced (Ib at half) + zero-sequence, D negative sequence.
    // ====================================================================

    internal static class PolyPhaseTests
    {
        public static void Run()
        {
            SelfTest.Section("Power/three-phase + Clarke-Park (E4.1)");

            const int n = 1024;
            const double fs = 1024.0;
            var theta = new double[n];
            for (int i = 0; i < n; i++) theta[i] = 2.0 * Math.PI * 50.0 * i / fs;
            var va = new double[n];
            var vb = new double[n];
            var vc = new double[n];
            for (int i = 0; i < n; i++)
            {
                va[i] = Math.Sin(theta[i]);
                vb[i] = Math.Sin(theta[i] - 2.0 * Math.PI / 3.0);
                vc[i] = Math.Sin(theta[i] + 2.0 * Math.PI / 3.0);
            }

            // ---- A: balanced, unity power factor ----------------------------
            PolyPhaseMetrics a = PolyPhaseAnalysis.Analyze(va, vb, vc,
                (double[])va.Clone(), (double[])vb.Clone(), (double[])vc.Clone(), fs, 5);
            SelfTest.Check(Near(a.TotalActiveW, 1.5) && Near(a.TotalApparentVa, 1.5)
                && Near(a.TotalPowerFactor, 1.0) && Math.Abs(a.TotalNonActiveVar) < 1e-9,
                "poly A: balanced unity — P = S = 1.5 W, PF 1, Q 0");
            SelfTest.Check(Near(a.I1Rms, 0.7071067811865469)
                && a.I2Rms < 1e-12 && a.I0Rms < 1e-12 && Math.Abs(a.UnbalancePercent) < 1e-9,
                "poly A: I1 707.1 mA, I2 = I0 = 0, unbalance 0 %");
            SelfTest.Check(Near(a.IdRms, 0.7071067811865475) && Math.Abs(a.IqRms) < 1e-12,
                "poly A: dq view — id 707.1 mA, iq 0 (d aligned with the voltage)");
            SelfTest.Check(a.SequenceOrder == "ABC" && a.PerPhase.Count == 3
                && Near(a.PerPhase[0].ActiveW, 0.5) && Near(a.PerPhase[1].ActiveW, 0.5)
                && Near(a.PerPhase[2].ActiveW, 0.5),
                "poly A: order ABC; three per-phase sets, each P 0.5 W");

            // ---- B: balanced, current lags 60 degrees ------------------------
            var ibB = new double[n];
            var icB = new double[n];
            var iaB = new double[n];
            for (int i = 0; i < n; i++)
            {
                iaB[i] = Math.Sin(theta[i] - Math.PI / 3.0);
                ibB[i] = Math.Sin(theta[i] - Math.PI / 3.0 - 2.0 * Math.PI / 3.0);
                icB[i] = Math.Sin(theta[i] - Math.PI / 3.0 + 2.0 * Math.PI / 3.0);
            }
            PolyPhaseMetrics b = PolyPhaseAnalysis.Analyze(va, vb, vc, iaB, ibB, icB, fs, 5);
            SelfTest.Check(Near(b.TotalActiveW, 0.75) && Near(b.TotalApparentVa, 1.5)
                && Near(b.TotalPowerFactor, 0.5)
                && Near(b.TotalNonActiveVar, 1.299038105676658),
                "poly B: lag 60 — P 0.75 W, S 1.5 VA, PF 0.5, Q +1.299 VAR");
            SelfTest.Check(Near(b.IdRms, 0.3535533905932736)
                && Near(b.IqRms, -0.6123724356957857),
                "poly B: id 353.6 mA, iq -612.4 mA (negative = lagging, inductive)");

            // ---- C: unbalanced (Ib half) + zero-sequence ---------------------
            var iaC = new double[n];
            var ibC = new double[n];
            var icC = new double[n];
            for (int i = 0; i < n; i++)
            {
                iaC[i] = va[i] + 0.2 * Math.Sin(theta[i]);
                ibC[i] = 0.5 * vb[i] + 0.2 * Math.Sin(theta[i]);
                icC[i] = vc[i] + 0.2 * Math.Sin(theta[i]);
            }
            PolyPhaseMetrics c = PolyPhaseAnalysis.Analyze(va, vb, vc, iaC, ibC, icC, fs, 5);
            SelfTest.Check(Near(c.UnbalancePercent, 20.0),
                "poly C: the IEC unbalance factor reads exactly 20 % (I2/I1)");
            SelfTest.Check(Near(c.I1Rms, 0.5892556509887901)
                && Near(c.I2Rms, 0.1178511301977593)
                && Near(c.I0Rms, 0.224845626053866),
                "poly C: sequence currents I1/I2/I0 (589.3 / 117.9 / 224.8 mA)");
            SelfTest.Check(Near(c.TotalActiveW, 1.25)
                && Near(c.TotalApparentVa, 1.276202516672616)
                && Near(c.TotalPowerFactor, 0.9794683709440308),
                "poly C: totals — P 1.25 W, S 1.2762 VA, PF 0.9795");
            SelfTest.Check(Near(c.IdRms, c.I1Rms) && Math.Abs(c.IqRms) < 1e-12,
                "poly C: id still equals I1 — the dq view is immune to zero-sequence");

            // ---- D: negative sequence (b/c swapped) ---------------------------
            PolyPhaseMetrics d = PolyPhaseAnalysis.Analyze(va, vb, vc,
                (double[])va.Clone(), (double[])vc.Clone(), (double[])vb.Clone(), fs, 5);
            SelfTest.Check(d.SequenceOrder == "ACB"
                && Near(d.I2Rms, 0.7071067811865469) && d.I1Rms < 1e-12
                && double.IsNaN(d.UnbalancePercent),
                "poly D: swapped phases — order ACB, pure negative sequence, unbalance NaN (no verdict, never 0)");

            // ---- refusals ------------------------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    PolyPhaseAnalysis.Analyze(va, vb, new double[n - 1],
                        va, vb, vc, fs, 5);
                },
                "poly: unequal channel lengths are refused (all six must match)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var bad = (double[])va.Clone();
                    bad[9] = double.NaN;
                    PolyPhaseAnalysis.Analyze(va, vb, vc, bad, vb, vc, fs, 5);
                },
                "poly: a NaN sample is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { PolyPhaseAnalysis.Analyze(va, vb, vc, va, vb, vc, 0.0, 5); },
                "poly: a non-positive sample rate is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var shortVa = new double[1000];
                    PolyPhaseAnalysis.Analyze(shortVa, shortVa, shortVa,
                        shortVa, shortVa, shortVa, fs, 5);
                },
                "poly: a non-power-of-two block is refused");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.1 (R130): the compliance gate — PowerMetrics vs the standard
    // limit tables. Goldens are the Python mirror's output (computed
    // BEFORE the code): a 50 Hz block with designed currents (I2 = 0.3,
    // I3 = 2.5, I5 = 0.5, I17 = 0.15 A RMS) vs the full Class A table
    // -> 2 failures (H3, H17), 20 NotMeasured (orders beyond the
    // analysis range); vs Class B (x 1.5) every measured order passes.
    // ====================================================================

    internal static class PowerComplianceTests
    {
        public static void Run()
        {
            SelfTest.Section("Power/compliance gate (E4.1)");

            // ---- the tables ---------------------------------------------
            HarmonicLimitTable classA = HarmonicLimitTable.Iec61000_3_2_ClassA(230.0);
            HarmonicLimitTable classB = HarmonicLimitTable.Iec61000_3_2_ClassB(230.0);
            SelfTest.Check(classB.OrderCount == 39
                && Near(classB.LimitOf(3).Value, 3.45)
                && Near(classB.LimitOf(17).Value, 0.1985294117647059),
                "compliance: Class B is the full Class A table x 1.5 (H3 3.45 A, H17 0.1985 A)");

            // ---- the fixture: a 50 Hz block with designed harmonics -------
            const int n = 1024;
            const double fs = 5120.0;
            var theta = new double[n];
            for (int i = 0; i < n; i++) theta[i] = 2.0 * Math.PI * 10.0 * i / n;
            var volts = new double[n];
            var amps = new double[n];
            for (int i = 0; i < n; i++)
            {
                volts[i] = Math.Sin(theta[i]);
                amps[i] = Math.Sin(theta[i])
                    + 0.3 * Math.Sqrt(2.0) * Math.Sin(2.0 * theta[i])
                    + 2.5 * Math.Sqrt(2.0) * Math.Sin(3.0 * theta[i])
                    + 0.5 * Math.Sqrt(2.0) * Math.Sin(5.0 * theta[i])
                    + 0.15 * Math.Sqrt(2.0) * Math.Sin(17.0 * theta[i]);
            }
            PowerMetrics metrics = PowerAnalysis.Analyze(volts, amps, fs, 20);

            // ---- vs Class A: two failures, twenty honestly not measured ----
            HarmonicGateResult a = PowerCompliance.EvaluateCurrent(metrics, classA);
            SelfTest.Check(a.Verdicts.Count == 39 && !a.Passed && a.FailingCount == 2
                && a.FirstFailingOrder == 3 && CountNotMeasured(a) == 20,
                "compliance: vs Class A — H3 and H17 fail (first failing 3); orders 21..40 are NotMeasured, never failures");
            SelfTest.Check(Verdict(a, 2) != null && Verdict(a, 2).Status == LimitStatus.Pass
                && Verdict(a, 3) != null && Verdict(a, 3).Status == LimitStatus.Fail
                && Near(Verdict(a, 3).Measured, 2.5)
                && Verdict(a, 5) != null && Verdict(a, 5).Status == LimitStatus.Pass
                && Verdict(a, 17) != null && Verdict(a, 17).Status == LimitStatus.Fail
                && Near(Verdict(a, 17).Measured, 0.15),
                "compliance: the verdicts read back (H2 0.3<=1.08 pass, H3 2.5>2.30 fail, H5 pass, H17 0.15>0.1324 fail)");

            // ---- vs Class B: the same current passes -----------------------
            HarmonicGateResult b = PowerCompliance.EvaluateCurrent(metrics, classB);
            SelfTest.Check(b.Passed && b.FailingCount == 0,
                "compliance: vs Class B (x 1.5) the same current passes (H3 2.5 <= 3.45)");

            // ---- the THD gate ------------------------------------------------
            SelfTest.Check(Near(metrics.CurrentThdPercent, 363.6619309193637),
                "compliance: the fixture's current THD = 363.66 % (the mirrored golden)");
            SelfTest.Check(PowerCompliance.EvaluateCurrentThd(metrics, 365.0) == LimitStatus.Pass
                && PowerCompliance.EvaluateCurrentThd(metrics, 363.0) == LimitStatus.Fail
                && PowerCompliance.EvaluateCurrentThd(metrics, metrics.CurrentThdPercent) == LimitStatus.Pass,
                "compliance: the THD gate — 365 % passes, 363 % fails, ON the limit passes (inclusive)");

            // ---- honesty: no fundamental current -> no THD verdict ------------
            var dcAmps = new double[n];
            for (int i = 0; i < n; i++) dcAmps[i] = 1.0;
            PowerMetrics dc = PowerAnalysis.Analyze(volts, dcAmps, fs, 20);
            SelfTest.Check(PowerCompliance.EvaluateCurrentThd(dc, 5.0) == LimitStatus.NotMeasured,
                "compliance: a current with no measurable fundamental gets NO THD verdict (NotMeasured, never a silent pass)");

            // ---- refusals -----------------------------------------------------
            SelfTest.CheckThrows<ArgumentNullException>(
                delegate { PowerCompliance.EvaluateCurrent(null, classA); },
                "compliance: null metrics are refused");
        }

        private static HarmonicVerdict Verdict(HarmonicGateResult result, int order)
        {
            return result.Verdicts.Find(delegate(HarmonicVerdict v) { return v.Order == order; });
        }

        private static int CountNotMeasured(HarmonicGateResult result)
        {
            int count = 0;
            foreach (HarmonicVerdict verdict in result.Verdicts)
            {
                if (verdict.Status == LimitStatus.NotMeasured) count++;
            }
            return count;
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E4.1 (R129): the Power pack — single-phase AC metrology. Goldens are
    // the Python mirror's output (computed BEFORE the code, catch #22):
    // fixtures of 1024 samples @ 5120 Hz = exactly 10 cycles of 50 Hz.
    // ====================================================================

    internal static class PowerAnalysisTests
    {
        public static void Run()
        {
            SelfTest.Section("Power/AC analysis (E4.1)");

            const int n = 1024;
            const double fs = 5120.0;
            var theta = new double[n];
            for (int i = 0; i < n; i++) theta[i] = 2.0 * Math.PI * 10.0 * i / n;
            var volts = new double[n];
            for (int i = 0; i < n; i++) volts[i] = Math.Sin(theta[i]);

            // ---- A: in phase ----------------------------------------------
            var ampsA = new double[n];
            for (int i = 0; i < n; i++) ampsA[i] = Math.Sin(theta[i]);
            PowerMetrics a = PowerAnalysis.Analyze(volts, ampsA, fs, 40);
            SelfTest.Check(Near(a.Vrms, 0.7071067811865476)
                && Near(a.Irms, 0.7071067811865476)
                && Near(a.ActiveW, 0.5) && Near(a.ApparentVa, 0.5),
                "power A: in phase — Vrms = Irms = 0.7071, P = S = 0.5 W");
            SelfTest.Check(Math.Abs(a.NonActiveVar) < 1e-9 && Near(a.PowerFactor, 1.0)
                && Near(a.DisplacementFactor, 1.0) && Math.Abs(a.PhaseDeg) < 1e-9
                && Near(a.FundamentalHz, 50.0),
                "power A: Q = 0, PF = DPF = 1, phi = 0, fundamental 50 Hz");
            SelfTest.Check(Math.Abs(a.VoltageThdPercent) < 1e-9
                && Math.Abs(a.CurrentThdPercent) < 1e-9,
                "power A: both channels clean (THD 0)");

            // ---- B: current lags 60 degrees ---------------------------------
            var ampsB = new double[n];
            for (int i = 0; i < n; i++) ampsB[i] = Math.Sin(theta[i] - Math.PI / 3.0);
            PowerMetrics b = PowerAnalysis.Analyze(volts, ampsB, fs, 40);
            SelfTest.Check(Near(b.ActiveW, 0.25) && Near(b.ApparentVa, 0.5)
                && Near(b.NonActiveVar, 0.4330127018922193),
                "power B: lag 60 deg — P = 0.25 W, Q = +0.4331 VAR (lagging is positive)");
            SelfTest.Check(Near(b.PowerFactor, 0.5) && Near(b.DisplacementFactor, 0.5)
                && Near(b.PhaseDeg, -60.0),
                "power B: PF = DPF = 0.5, phi = -60 deg");

            // ---- C: 30 % third-harmonic distortion ---------------------------
            var ampsC = new double[n];
            for (int i = 0; i < n; i++)
            {
                ampsC[i] = Math.Sin(theta[i]) + 0.3 * Math.Sin(3.0 * theta[i]);
            }
            PowerMetrics c = PowerAnalysis.Analyze(volts, ampsC, fs, 40);
            SelfTest.Check(Near(c.Irms, 0.7382411530116699)
                && Near(c.ApparentVa, 0.5220153254455274)
                && Near(c.PowerFactor, 0.9578262852211513),
                "power C: distortion — Irms 0.7382, S 0.5220, TRUE PF 0.9578");
            SelfTest.Check(Near(c.ActiveW, 0.5) && Near(c.DisplacementFactor, 1.0)
                && Near(c.NonActiveVar, 0.15),
                "power C: P still 0.5 W at DPF = 1 — the missing 0.043 is DISTORTION (Q = 0.15)");
            SelfTest.Check(Near(c.CurrentThdPercent, 30.0)
                && Math.Abs(c.VoltageThdPercent) < 1e-9,
                "power C: current THD 30 %, voltage clean");
            PowerHarmonicRow h1 = Row(c, 1);
            PowerHarmonicRow h3 = Row(c, 3);
            SelfTest.Check(h1 != null && Near(h1.VoltsRms, 0.7071067811865476)
                && Near(h1.AmpsRms, 0.7071067811865476) && Near(h1.Watts, 0.5)
                && h3 != null && h3.VoltsRms < 1e-9 && Near(h3.AmpsRms, 0.2121320343559643)
                && Math.Abs(h3.Watts) < 1e-9,
                "power C: order 1 carries all 0.5 W; order 3 = 212.1 mA RMS, 0 W");
            double sumWatts = 0.0;
            foreach (PowerHarmonicRow row in c.Harmonics) sumWatts += row.Watts;
            SelfTest.Check(Near(sumWatts, c.ActiveW),
                "power C: the per-order rows sum back to P (nothing hidden)");

            // ---- plain-language refusals --------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { PowerAnalysis.Analyze(volts, new double[n - 1], fs, 40); },
                "power: unequal channel lengths are refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var bad = (double[])ampsA.Clone();
                    bad[7] = double.NaN;
                    PowerAnalysis.Analyze(volts, bad, fs, 40);
                },
                "power: a NaN sample is refused (metrics must be finite)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { PowerAnalysis.Analyze(volts, ampsA, 0.0, 40); },
                "power: a non-positive sample rate is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { PowerAnalysis.Analyze(volts, new double[1000], fs, 40); },
                "power: a non-power-of-two block is refused (the spectrum engine's rule)");
        }

        private static PowerHarmonicRow Row(PowerMetrics metrics, int order)
        {
            foreach (PowerHarmonicRow row in metrics.Harmonics)
            {
                if (row.Order == order) return row;
            }
            return null;
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-9 * Math.Abs(expected);
        }
    }

    // ====================================================================
    // E3.6 (R127): the IoT power-profiler pack — state classification,
    // charge/energy, battery life, A/B regression. Every golden is the
    // Python mirror's output (computed BEFORE the code, catch #22):
    // 3060 samples, 6 segments, 123 uC total, mean 401.96 uA,
    // 405.9 uJ @ 3.3 V, avg 1.0347222e-5 A, life 4026.8456 days.
    // ====================================================================

    internal static class PowerProfilerTests
    {
        public static void Run()
        {
            SelfTest.Section("Power/IoT profiler (E3.6)");

            // ---- the mirrored fixture --------------------------------------
            // 3 x (sleep 10 uA x 0.1 s + active 20 mA x 2 ms) @ 10 kS/s
            const double fs = 10000.0;
            var amps = new List<double>();
            for (int cycle = 0; cycle < 3; cycle++)
            {
                for (int i = 0; i < 1000; i++) amps.Add(10e-6);
                for (int i = 0; i < 20; i++) amps.Add(20e-3);
            }
            var bands = new[]
            {
                new PowerBand("sleep", 0.0, 100e-6),
                new PowerBand("active", 1e-3, 100e-3)
            };
            PowerProfile profile = PowerProfiler.Analyze(amps.ToArray(), fs, bands, 3.3);

            PowerStateStats sleep = StateOf(profile, "sleep");
            PowerStateStats active = StateOf(profile, "active");
            SelfTest.Check(profile.SampleCount == 3060
                && Near(profile.DurationSeconds, 0.306)
                && profile.Segments.Count == 6 && profile.States.Count == 2
                && profile.UnclassifiedCount == 0,
                "power: the fixture profiles into 2 states / 6 segments (0.306 s)");
            SelfTest.Check(sleep != null && sleep.SampleCount == 3000
                && Near(sleep.DurationSeconds, 0.3) && Near(sleep.MeanAmps, 10e-6)
                && Near(sleep.ChargeCoulombs, 3e-6) && sleep.SegmentCount == 3,
                "power: sleep — 3000 samples, 0.3 s, mean 10 uA, charge 3 uC");
            SelfTest.Check(active != null && active.SampleCount == 60
                && Near(active.DurationSeconds, 0.006) && Near(active.MeanAmps, 20e-3)
                && Near(active.ChargeCoulombs, 120e-6) && active.SegmentCount == 3,
                "power: active — 60 samples, 6 ms, mean 20 mA, charge 120 uC");
            SelfTest.Check(Near(profile.TotalChargeCoulombs, 123e-6)
                && Near(profile.MeanAmps, 0.00040196078431372555),
                "power: total charge 123 uC, mean current 401.96 uA (the mirrored golden)");
            SelfTest.Check(Near(profile.EnergyJoules, 0.0004059),
                "power: energy at 3.3 V = 405.9 uJ");
            PowerSegment burst = profile.Segments[1];
            SelfTest.Check(burst.State == "active" && burst.StartIndex == 1000
                && burst.EndIndexInclusive == 1019 && Near(burst.DurationSeconds, 0.002),
                "power: the second segment is the first burst (samples 1000..1019, 2 ms)");

            // ---- unclassified: a spike outside every band ------------------
            var spiked = new List<double>(amps);
            spiked.Add(5.0);   // 5 A — outside both bands
            PowerProfile spikedProfile = PowerProfiler.Analyze(spiked.ToArray(), fs, bands, 0.0);
            PowerStateStats spikedActive = StateOf(spikedProfile, "active");
            SelfTest.Check(spikedProfile.UnclassifiedCount == 1
                && Near(spikedProfile.UnclassifiedChargeCoulombs, 5.0 / fs)
                && spikedActive != null && spikedActive.SampleCount == 60,
                "power: a sample outside every band is unclassified — counted, never silently lumped");

            // ---- shunt conversion -------------------------------------------
            double[] shuntAmps = PowerProfiler.FromShunt(new[] { 0.02, 0.04 }, 2.0);
            SelfTest.Check(shuntAmps.Length == 2 && Near(shuntAmps[0], 0.01)
                && Near(shuntAmps[1], 0.02),
                "power: shunt conversion (V / ohms)");

            // ---- plain-language refusals -------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    PowerProfiler.Analyze(amps.ToArray(), fs, new[]
                    {
                        new PowerBand("a", 0.0, 0.01), new PowerBand("b", 0.005, 1.0)
                    }, 0.0);
                },
                "power: overlapping bands are refused (a sample must belong to one state)");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { PowerProfiler.Analyze(amps.ToArray(), fs, new PowerBand[0], 0.0); },
                "power: an empty band set is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    var withNaN = new[] { 1e-3, double.NaN };
                    PowerProfiler.Analyze(withNaN, fs, bands, 0.0);
                },
                "power: a NaN sample is refused (a profile must be finite)");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { PowerProfiler.Analyze(amps.ToArray(), 0.0, bands, 0.0); },
                "power: a non-positive sample rate is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { PowerProfiler.FromShunt(new[] { 0.02 }, 0.0); },
                "power: a non-positive shunt resistance is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate { PowerProfiler.Analyze(new double[0], fs, bands, 0.0); },
                "power: an empty capture is refused");

            // ---- battery life (the event model) ------------------------------
            double avg = BatteryLife.AverageCurrent(10e-6, 100, 300e-6);
            SelfTest.Check(Near(avg, 1.0347222222222223e-05),
                "power: avg = sleep + events/day x charge/event / 86400 (10 uA + 100 x 300 uC)");
            SelfTest.Check(Near(BatteryLife.EstimateDays(1000.0, avg), 4026.8456375838928),
                "power: a 1000 mAh cell lasts 4026.85 days at that average");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { BatteryLife.EstimateDays(0.0, avg); },
                "power: a non-positive capacity is refused");
            SelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { BatteryLife.EstimateDays(1000.0, 0.0); },
                "power: a non-positive average current is refused");

            // ---- A/B regression compare ----------------------------------------
            PowerProfile worse = PowerProfiler.Analyze(Scaled(amps, "active", 1.5).ToArray(),
                fs, bands, 0.0);
            PowerCompareResult regression = PowerCompare.Compare(profile, worse, 20.0);
            PowerCompareRow activeRow = RowOf(regression, "active");
            SelfTest.Check(activeRow != null && Near(activeRow.DeltaPercent, 50.0)
                && !activeRow.Pass && !regression.OverallPassed,
                "power: +50 % active current vs 20 % tolerance = a REGRESSION (FAIL)");
            PowerProfile better = PowerProfiler.Analyze(Scaled(amps, "active", 1.1).ToArray(),
                fs, bands, 0.0);
            PowerCompareResult ok = PowerCompare.Compare(profile, better, 20.0);
            SelfTest.Check(ok.OverallPassed && RowOf(ok, "active") != null
                && Near(RowOf(ok, "active").DeltaPercent, 10.0),
                "power: +10 % vs 20 % tolerance passes (row +10.0 %)");
            // catch #30 + #31: the one-sided state's band must be disjoint —
            // #30: 4..6 mA sat INSIDE 'active'. #31: 100 uA..1 mA merely
            // TOUCHED both neighbours (inclusive bounds -> the boundary
            // sample would belong to two states). A valid band lives in the
            // gap WITHOUT touching: 'wake' 200 uA..900 uA, samples at 500 uA.
            var wakeBands = new[]
            {
                new PowerBand("sleep", 0.0, 100e-6),
                new PowerBand("wake", 200e-6, 900e-6),
                new PowerBand("active", 1e-3, 100e-3)
            };
            var withWake = new List<double>(amps);
            for (int i = 0; i < 10; i++) withWake.Add(500e-6);
            PowerProfile extra = PowerProfiler.Analyze(withWake.ToArray(), fs, wakeBands, 0.0);
            PowerCompareResult oneSided = PowerCompare.Compare(profile, extra, 20.0);
            SelfTest.Check(oneSided.CandidateOnlyStates == 1 && oneSided.BaselineOnlyStates == 0
                && !oneSided.OverallPassed
                && StateOf(extra, "wake") != null,
                "power: a state that appears on one side only is reported, not judged silently");
        }

        private static bool Near(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 1e-12 * Math.Max(1.0, Math.Abs(expected));
        }

        private static PowerStateStats StateOf(PowerProfile profile, string name)
        {
            foreach (PowerStateStats row in profile.States)
            {
                if (row.State == name) return row;
            }
            return null;
        }

        private static PowerCompareRow RowOf(PowerCompareResult result, string name)
        {
            foreach (PowerCompareRow row in result.Rows)
            {
                if (row.State == name) return row;
            }
            return null;
        }

        /// <summary>Scale one state's samples (the A/B variants).</summary>
        private static List<double> Scaled(List<double> source, string state, double factor)
        {
            var result = new List<double>(source.Count);
            foreach (double value in source)
            {
                bool inState = state == "sleep" ? value < 1e-4 : value > 1e-3;
                result.Add(inState ? value * factor : value);
            }
            return result;
        }

    }

    // ====================================================================
    // E3.5 (R126): the exports — MAT (the MATLAB Level-5 writer, verified
    // BYTE-IDENTICAL against scipy.io.savemat in the sandbox before the
    // code was written) and VCD (the FPGA interchange). Every golden
    // below is the mirror's output, not an imagination (catch #29).
    // ====================================================================

    internal static class MatExportTests
    {
        public static void Run()
        {
            SelfTest.Section("Exports/MATLAB mat (E3.5)");

            // ---- the 128-byte header ---------------------------------------
            byte[] file = MatExport.Bytes(new Dictionary<string, double[]>
            {
                { "x", new[] { 1.0 } }
            });
            SelfTest.Check(file.Length > 128
                && file[0] == (byte)'M' && file[1] == (byte)'A' && file[2] == (byte)'T'
                && file[124] == 0 && file[125] == 1
                && file[126] == (byte)'I' && file[127] == (byte)'M',
                "mat: the 128-byte header (text + version 0x0100 + the IM endian mark)");

            // ---- the scipy golden: byte-identical payload -------------------
            var variables = new Dictionary<string, double[]>
            {
                { "samples", new[] { 1.0, 2.0, 3.0 } },
                { "sample_rate", new[] { 1000.0 } }
            };
            byte[] goldenFile = MatExport.Bytes(variables);
            byte[] golden = HexBytes(
                "0e000000500000000600000008000000060000000000000005000000080000000100000003000000010000000700000073616d706c6573000900000018000000000000000000f03f000000000000004000000000000008400e000000480000000600000008000000060000000000000005000000080000000100000001000000010000000b00000073616d706c655f72617465000000000009000000080000000000000000408f40");
            SelfTest.Check(goldenFile.Length == 128 + golden.Length
                && SameBytes(goldenFile, 128, golden),
                "mat: the payload is byte-identical to scipy.io.savemat (the sandbox oracle)");

            // ---- short names + determinism ----------------------------------
            var shortNames = new Dictionary<string, double[]>
            {
                { "ch1", new[] { 1.0, -2.5, 3.25 } },
                { "sample_rate", new[] { 2500000.0 } }
            };
            byte[] once = MatExport.Bytes(shortNames);
            byte[] twice = MatExport.Bytes(shortNames);
            SelfTest.Check(once.Length == twice.Length && SameBytes(once, 0, twice)
                && once.Length > 128,
                "mat: deterministic — same variables, byte-identical file");

            // ---- plain-language refusals -------------------------------------
            SelfTest.CheckThrows<ArgumentException>(
                delegate { MatExport.Bytes(new Dictionary<string, double[]>()); },
                "mat: an empty variable set is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    MatExport.Bytes(new Dictionary<string, double[]> { { "x", null } });
                },
                "mat: a variable with no values is refused");
            SelfTest.CheckThrows<ArgumentException>(
                delegate
                {
                    MatExport.Bytes(new Dictionary<string, double[]> { { "j\u00e4", new[] { 1.0 } } });
                },
                "mat: a non-ASCII variable name is refused");
        }

        private static byte[] HexBytes(string hex)
        {
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }
            return bytes;
        }

        private static bool SameBytes(byte[] left, int offset, byte[] right)
        {
            if (left.Length - offset != right.Length) return false;
            for (int i = 0; i < right.Length; i++)
            {
                if (left[offset + i] != right[i]) return false;
            }
            return true;
        }
    }

    internal static class VcdExportTests
    {
        public static void Run()
        {
            SelfTest.Section("Exports/VCD (E3.5)");

            // ---- the exact fixture (the mirror's verbatim output) -----------
            var capture = new LogicCapture(new uint[] { 0, 1, 0, 5, 5 }, 1000000.0, 3);
            string expected = "$version ENF OcsFFT " + VcdExport.RoundToken() + " $end\n"
                + "$timescale 1 us $end\n"
                + "$scope module enf $end\n"
                + "$var wire 1 ! D0 $end\n"
                + "$var wire 1 \" D1 $end\n"
                + "$var wire 1 # D2 $end\n"
                + "$upscope $end\n"
                + "$enddefinitions $end\n"
                + "#0\n"
                + "0!\n"
                + "0\"\n"
                + "0#\n"
                + "#1\n"
                + "1!\n"
                + "#2\n"
                + "0!\n"
                + "#3\n"
                + "1!\n"
                + "1#\n";
            SelfTest.Check(VcdExport.Export(capture) == expected,
                "vcd: the fixture exports the exact mirrored text (changes only; no #4 — sample 4 changed nothing)");

            // ---- the timescale ladder ----------------------------------------
            SelfTest.Check(VcdExport.Export(new LogicCapture(
                    new uint[] { 0, 1 }, 10000000000.0, 1)).Contains("$timescale 100 ps $end"),
                "vcd: 10 GS/s picks the 100 ps timescale");
            string quarter = VcdExport.Export(new LogicCapture(
                new uint[] { 0, 1 }, 2500000.0, 1));
            SelfTest.Check(quarter.Contains("$timescale 100 ns $end") && quarter.Contains("#4\n"),
                "vcd: 2.5 MS/s picks 100 ns with an integer step of 4");

            // ---- the quantized fallback ---------------------------------------
            string odd = VcdExport.Export(new LogicCapture(
                new uint[] { 0, 1 }, 3000000.0, 1));
            SelfTest.Check(odd.Contains("$timescale 1 ps $end") && odd.Contains("$comment"),
                "vcd: a non-integral period quantizes to 1 ps AND SAYS SO in a $comment");

            // ---- a constant capture: exactly one timestamp --------------------
            string flat = VcdExport.Export(new LogicCapture(
                new uint[] { 7, 7, 7, 7 }, 1000000.0, 3));
            SelfTest.Check(CountOf(flat, "\n#") == 1,
                "vcd: a capture with no changes emits exactly one timestamp (#0)");

            // ---- determinism by construction -----------------------------------
            SelfTest.Check(VcdExport.Export(capture) == expected && !expected.Contains("$date"),
                "vcd: deterministic — no $date, same capture, identical file");

            // ---- all 16 bench lanes --------------------------------------------
            string wide = VcdExport.Export(new LogicCapture(
                new uint[] { 0, 0xFFFF }, 1000000.0, 16));
            SelfTest.Check(CountOf(wide, "$var wire 1 ") == 16
                && wide.Contains("$var wire 1 ! D0 $end")
                && wide.Contains("$var wire 1 0 D15 $end"),
                "vcd: 16 lanes with running ids (ASCII 33..48)");
        }

        private static int CountOf(string text, string needle)
        {
            int count = 0;
            int at = text.IndexOf(needle, StringComparison.Ordinal);
            while (at >= 0)
            {
                count++;
                at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal);
            }
            return count;
        }
    }

    // ====================================================================
    // E3.4 (second half, R125): the Python notebook generator. Structure
    // (nbformat 4.5), honest paths (forward slashes, no raw-string traps),
    // graceful degradation (matplotlib guarded), determinism.
    // ====================================================================

    internal static class PythonNotebookTests
    {
        public static void Run()
        {
            SelfTest.Section("Automation/Python notebook (E3.4)");

            const string capturePath = "C:\\Data\\My Run.enfcap";
            string notebook = PythonNotebook.ForCapture(capturePath, "D:\\repo\\sdk\\python");

            // ---- the notebook is valid nbformat JSON (house round-trip) ----
            object parsed = Json.Read(notebook);
            var document = parsed as Dictionary<string, object>;
            SelfTest.Check(document != null
                && Dicts.AsInt(document, "nbformat", 0) == 4
                && Dicts.AsInt(document, "nbformat_minor", 0) == 5,
                "notebook: parses back and declares nbformat 4.5");
            // catch #28: Json.Read returns JSON arrays as an IEnumerable that
            // is NOT List<object> (SessionFile's `as IEnumerable` pattern) —
            // the first round cast to List<object>, which silently gave null
            // (two FAILs + an uncaught NRE in the foreach on ENF's machine).
            // Materialize once, guard, and never leave an NRE path again.
            var cells = NotebookList(document != null ? document["cells"] : null);
            SelfTest.Check(cells != null && cells.Count == 5,
                "notebook: markdown header + four code cells");
            if (cells == null) return;   // honest early exit — nothing more to check
            var first = cells[0] as Dictionary<string, object>;
            SelfTest.Check(first != null && "markdown".Equals(first["cell_type"])
                && NotebookText(first).Contains("My Run.enfcap"),
                "notebook: the header cell is markdown and names the file");

            // ---- honest paths: forward slashes, never a backslash trap ----
            string allCode = "";
            foreach (object cellObject in cells)
            {
                var cell = (Dictionary<string, object>)cellObject;
                allCode += NotebookText(cell);
            }
            // catch #29: the expectation must be DERIVED FROM THE EMITTER —
            // the generator assigns the path to a variable and calls
            // read_capture(CAPTURE); the first round imagined an inline call
            // the emitter never produces (masked by the catch-#28 NRE).
            SelfTest.Check(allCode.Contains("CAPTURE = \"C:/Data/My Run.enfcap\"")
                && allCode.Contains("enf.read_capture(CAPTURE)")
                && !allCode.Contains("C:\\Data"),
                "notebook: the embedded path uses forward slashes (no raw-string trap)");
            SelfTest.Check(allCode.Contains("sys.path.insert(0, \"D:/repo/sdk/python\")"),
                "notebook: the SDK hint is embedded when the folder is known");

            // ---- nbformat 4.5 shape: outputs/execution_count/unique ids ----
            bool codeShape = true, idsUnique = true;
            var seenIds = new HashSet<string>();
            foreach (object cellObject in cells)
            {
                var cell = (Dictionary<string, object>)cellObject;
                string id = cell.ContainsKey("id") ? cell["id"] as string : null;
                if (id == null || !seenIds.Add(id)) idsUnique = false;
                if ("code".Equals(cell["cell_type"]))
                {
                    var outputs = NotebookList(cell.ContainsKey("outputs") ? cell["outputs"] : null);
                    if (outputs == null || outputs.Count != 0
                        || cell.ContainsKey("execution_count") == false
                        || cell["execution_count"] != null)
                    {
                        codeShape = false;
                    }
                }
            }
            SelfTest.Check(codeShape && idsUnique,
                "notebook: code cells carry empty outputs + null execution_count; ids unique");

            // ---- source lines end with \n except each cell's last ----------
            bool lineShape = true;
            foreach (object cellObject in cells)
            {
                var cell = (Dictionary<string, object>)cellObject;
                var source = NotebookList(cell["source"]);
                if (source == null) { lineShape = false; continue; }
                for (int i = 0; i < source.Count; i++)
                {
                    string line = (string)source[i];
                    if (i < source.Count - 1 && !line.EndsWith("\n", StringComparison.Ordinal))
                    {
                        lineShape = false;
                    }
                }
            }
            SelfTest.Check(lineShape, "notebook: source lines keep the nbformat newline convention");

            // ---- graceful degradation + determinism -------------------------
            SelfTest.Check(allCode.Contains("except ImportError"),
                "notebook: matplotlib is guarded (the notebook runs without it)");
            SelfTest.Check(PythonNotebook.ForCapture(capturePath, "D:\\repo\\sdk\\python") == notebook,
                "notebook: deterministic — same input, byte-identical output");

            // ---- the session variant + the honest TODO ----------------------
            string sessionNotebook = PythonNotebook.ForSession("C:\\Data\\run.enfsession", "");
            SelfTest.Check(sessionNotebook.Contains("read_session")
                && sessionNotebook.Contains("channel_names")
                && sessionNotebook.Contains("TODO: point sys.path"),
                "notebook: the session variant iterates channels; a missing SDK folder becomes a TODO, never a guess");

            // ---- the plain-script twin (no Jupyter needed) ------------------
            string script = PythonNotebook.ScriptForCapture(capturePath, "D:\\repo\\sdk\\python");
            SelfTest.Check(script.StartsWith("# ENF", StringComparison.Ordinal)
                && script.Contains("read_capture")
                && !script.Contains("cell_type"),
                "script: the .py twin runs the same walk without Jupyter");

            // ---- SdkPath: honest — either found (reader.py exists) or null --
            string sdk = PythonNotebook.SdkPath();
            SelfTest.Check(sdk == null
                || System.IO.File.Exists(System.IO.Path.Combine(sdk, "enf", "reader.py")),
                "SdkPath: only reports a folder that really holds the SDK");
        }

        /// <summary>Materialize a Json.Read array (IEnumerable, not
        /// List<object> — catch #28); null when the value is not a list.</summary>
        private static List<object> NotebookList(object value)
        {
            var enumerable = value as System.Collections.IEnumerable;
            if (enumerable == null) return null;
            var result = new List<object>();
            foreach (object item in enumerable)
            {
                result.Add(item);
            }
            return result;
        }

        private static string NotebookText(Dictionary<string, object> cell)
        {
            var sb = new StringBuilder();
            var source = NotebookList(cell["source"]);
            if (source == null) return "";
            foreach (object line in source)
            {
                sb.Append((string)line);
            }
            return sb.ToString();
        }
    }

    // ====================================================================
    // E3.3 — HTML report (R121). The self-contained report document:
    // structure, verdict banner, chips, escaping (hostile names render
    // as text, never code), snapshot semantics of the `report` step,
    // and the load-time path validation. All expected strings were
    // mirrored in Python BEFORE the suite was written (catch #22).
    // ====================================================================

    internal static class ReportTests
    {
        public static void Run()
        {
            SelfTest.Section("Automation/HTML report (E3.3)");

            // ---- a full passing run ----------------------------------------
            const string good = @"
name: sine-check
rate: 100000
samples: 10000
steps:
  - acquire:
      channels: [ch1]
      ch1.freq: 1000
      ch1.amp: 3.3
  - measure: {channel: ch1, metric: vpp, as: vpp1}
  - assert: {value: vpp1, op: ~=, limit: 6.6, tolerance: 0.001}
  - mask:
      channel: ch1
      segments:
        - {start: 0.0, end: 0.001, min: -4.0, max: 4.0}
";
            string html = HtmlReport.FromRun(TestSequence.Load(good).Run());
            SelfTest.Check(
                html.StartsWith("<!DOCTYPE html>", StringComparison.Ordinal)
                && html.TrimEnd().EndsWith("</html>", StringComparison.Ordinal)
                && html.Contains("<style>") && html.Contains("<html lang=\"en\">")
                && html.Contains("<meta charset=\"utf-8\">"),
                "report: the document is well-formed (doctype, style, lang, charset)");
            SelfTest.Check(
                !html.Contains("<script") && !html.Contains("http://")
                && !html.Contains("https://") && !html.Contains("src="),
                "report: self-contained — no scripts, no external references");
            SelfTest.Check(html.Contains("banner-pass") && html.Contains("PASS — sine-check"),
                "report: a passing run gets the PASS banner");
            SelfTest.Check(html.Contains("100000 Hz") && html.Contains("10000 samples"),
                "report: the header shows rate and samples");
            SelfTest.Check(
                html.Contains(">4 steps<") && html.Contains(">4 pass<") && html.Contains(">0 fail<")
                && html.Contains(">0 error<") && html.Contains(">0 not-run<"),
                "report: the summary chips are exact (4/4/0/0/0)");
            SelfTest.Check(CountOf(html, "class=\"step\"") == 4 && CountOf(html, ">pass</span>") == 4,
                "report: every step appears as a row");
            SelfTest.Check(html.Contains(">vpp1</td>") && html.Contains(">6.6</td>"),
                "report: the measured-values table carries vpp1 = 6.6");
            SelfTest.Check(html.Contains("101 in-mask samples pass"),
                "report: the mask detail is shown verbatim");
            SelfTest.Check(html.Contains(BuildInfo.Tag) && html.Contains("no external resources"),
                "report: the footer carries the build tag");

            // ---- a halted run (fail + NotRun) ------------------------------
            const string halted = @"
name: halt-check
rate: 100000
samples: 1000
stop-on-fail: true
steps:
  - acquire: {channels: [ch1], ch1.freq: 1000, ch1.amp: 1.0}
  - measure: {channel: ch1, metric: vpp, as: v}
  - assert: {value: v, op: <=, limit: 1.5}
  - assert: {value: v, op: >, limit: 0.5}
";
            string haltedHtml = HtmlReport.FromRun(TestSequence.Load(halted).Run());
            SelfTest.Check(haltedHtml.Contains("banner-fail") && haltedHtml.Contains("FAIL — halt-check"),
                "report: a halted run gets the FAIL banner");
            SelfTest.Check(
                haltedHtml.Contains(">4 steps<") && haltedHtml.Contains(">2 pass<")
                && haltedHtml.Contains(">1 fail<") && haltedHtml.Contains(">0 error<")
                && haltedHtml.Contains(">1 not-run<"),
                "report: the halted chips are exact (4 steps: 2 pass, 1 fail, 1 not-run)");
            SelfTest.Check(haltedHtml.Contains("status-not-run")
                && haltedHtml.Contains("halted by stop-on-fail")
                && haltedHtml.Contains("OUT OF LIMITS"),
                "report: the NotRun row and the failing detail are both shown (no silent loss)");

            // ---- an error run ------------------------------------------------
            const string broken = @"
name: broken
steps:
  - acquire: {channels: [ch1]}
  - assert: {value: nope, op: <, limit: 5}
";
            string brokenHtml = HtmlReport.FromRun(TestSequence.Load(broken).Run());
            SelfTest.Check(brokenHtml.Contains("banner-error") && brokenHtml.Contains("ERROR — broken"),
                "report: an error run gets the ERROR banner (never dressed up as FAIL)");
            SelfTest.Check(
                brokenHtml.Contains(">2 steps<") && brokenHtml.Contains(">1 pass<")
                && brokenHtml.Contains(">0 fail<") && brokenHtml.Contains(">1 error<")
                && brokenHtml.Contains(">0 not-run<")
                && brokenHtml.Contains("unknown value 'nope'"),
                "report: the error chips are exact and the message is shown verbatim");

            // ---- escaping: a hostile sequence name ----------------------------
            const string hostile = @"
name: A & B <script>alert(""x"")</script> &amp;
steps:
  - acquire: {channels: [ch1]}
  - measure: {channel: ch1, metric: vpp, as: v<b>""q""}
";
            string hostileHtml = HtmlReport.FromRun(TestSequence.Load(hostile).Run());
            SelfTest.Check(!hostileHtml.Contains("<script") && !hostileHtml.Contains("<b>"),
                "report: hostile names never inject markup");
            SelfTest.Check(hostileHtml.Contains(
                "A &amp; B &lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt; &amp;amp;"),
                "report: the hostile name is escaped exactly (mirrored golden)");
            SelfTest.Check(hostileHtml.Contains("v&lt;b&gt;&quot;q&quot;"),
                "report: a hostile value name is escaped too");
            SelfTest.Check(hostileHtml.Contains("banner-pass"),
                "report: escaping does not disturb the verdict");

            // ---- the report step: snapshot of the run so far -----------------
            const string snapshot = @"
name: snapshot-demo
steps:
  - acquire:
      channels: [ch1]
      ch1.freq: 1000
      ch1.amp: 3.3
  - measure: {channel: ch1, metric: vpp, as: vpp1}
  - report: {}
  - assert: {value: vpp1, op: ~=, limit: 6.6, tolerance: 0.001}
";
            SequenceReport snapshotRun = TestSequence.Load(snapshot).Run();
            SelfTest.Check(snapshotRun.Passed && snapshotRun.Steps.Count == 4
                && snapshotRun.GeneratedReports.Count == 1,
                "report step: the run passes and produces exactly one snapshot");
            string snap = snapshotRun.GeneratedReports[0];
            SelfTest.Check(snap.Contains(">2 steps<") && snap.Contains(">2 pass<")
                && snap.Contains("vpp1 = 6.6") && !snap.Contains("~="),
                "report step: the snapshot holds the run SO FAR (2 steps; the later assert is not in it)");
            SelfTest.Check(snapshotRun.Steps[2].Status == SequenceStatus.Pass
                && snapshotRun.Steps[2].Detail == "report generated — 2 step(s)",
                "report step: its own row passes with the step count");

            // ---- load-time path validation (no disk I/O in the suite) --------
            try
            {
                TestSequence.Load("name: x\nsteps:\n  - report: {path: reports\\run.html}");
                SelfTest.Check(false, "report: a relative path is refused at load time");
            }
            catch (ArgumentException ex)
            {
                SelfTest.Check(ex.Message.Contains("absolute"),
                    "report: a relative path is refused at load time", ex.Message);
            }
            try
            {
                TestSequence.Load("name: x\nsteps:\n  - report: {path: D:\\reports\\run.txt}");
                SelfTest.Check(false, "report: a non-.html path is refused at load time");
            }
            catch (ArgumentException ex)
            {
                SelfTest.Check(ex.Message.Contains(".html"),
                    "report: a non-.html path is refused at load time", ex.Message);
            }
            SelfTest.CheckThrows<ArgumentException>(
                delegate { TestSequence.Load("name: x\nsteps:\n  - report: {title: x}"); },
                "report: an unknown report key is refused");
            TestSequence withPath = TestSequence.Load(
                "name: x\nsteps:\n  - report: {path: D:\\reports\\run.html}");
            TestSequence withUpper = TestSequence.Load(
                "name: x\nsteps:\n  - report: {path: C:\\a\\run.HTML}");
            SelfTest.Check(withPath.Steps.Count == 1 && withUpper.Steps.Count == 1,
                "report: absolute .html/.HTML paths load (file write itself is a manual test)");
        }

        private static int CountOf(string text, string needle)
        {
            int count = 0;
            int at = text.IndexOf(needle, StringComparison.Ordinal);
            while (at >= 0)
            {
                count++;
                at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal);
            }
            return count;
        }
    }

}
