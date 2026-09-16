// =====================================================================
// ENF OcsFFT — Tests / Program.cs
// ---------------------------------------------------------------------------
// Dependency-free console test runner for the non-UI layers (core,
// transport, licensing). Mirrors the spirit of the 411-test Python suite
// of the reference application.
//
// Run: build the solution, then run Enf.OcsFFT.Core.Tests.exe
//      (or `dotnet test`-free: `tests\run-tests.bat`). Exit code 0 = green.
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Tests;
using Enf.OcsFFT.Licensing;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.Core.Tests
{
    // ====================================================================
    // Synthetic signal sources (Phase 2 smoke / Phase 3 Signal Lab)
    // ====================================================================
    internal static class SignalGeneratorTests
    {
        public static void Run()
        {
            Program.Section("Signals / SignalGenerator");

            // --- DC-only signal: exact values, no noise drift possible.
            var dc = new SignalGenerator(1000, null, 0, 2.5, 1);
            double[] dcChunk = dc.Generate(64);
            bool allDc = true;
            foreach (double v in dcChunk) { if (v != 2.5) { allDc = false; break; } }
            Program.Check(allDc, "dc-only signal is exactly the offset");

            // --- Pure sine at fs/4: analytically known sequence 0, A, 0, -A.
            var sine = SignalGenerator.Sine(1000, 250, 1.0, 0, 1);
            double[] s = sine.Generate(8);
            Program.Check(Math.Abs(s[0]) < 1e-12, "sine fs/4 starts at 0");
            Program.Check(Math.Abs(s[1] - 1.0) < 1e-12, "sine fs/4 second sample is +A");
            Program.Check(Math.Abs(s[3] + 1.0) < 1e-12, "sine fs/4 fourth sample is -A");

            // --- Nyquist guard: out-of-band tone must throw.
            bool threw = false;
            try { new SignalGenerator(1000, new[] { new Tone(600, 1, 0) }, 0, 0, 1); }
            catch (ArgumentOutOfRangeException) { threw = true; }
            Program.Check(threw, "tone above Nyquist rejected");

            // --- Determinism: same seed => identical noise.
            var g1 = new SignalGenerator(48000, null, 1.0, 0, 42);
            var g2 = new SignalGenerator(48000, null, 1.0, 0, 42);
            double[] n1 = g1.Generate(1000);
            double[] n2 = g2.Generate(1000);
            bool identical = true;
            for (int i = 0; i < n1.Length; i++) { if (n1[i] != n2[i]) { identical = false; break; } }
            Program.Check(identical, "same seed => bit-identical output");

            var g3 = new SignalGenerator(48000, null, 1.0, 0, 43);
            double[] n3 = g3.Generate(1000);
            Program.Check(n3[0] != n1[0] || n3[1] != n1[1], "different seed => different noise");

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
            Program.Check(continuous, "chunked generation identical to one-shot");

            // --- RMS sanity: sine RMS = A / sqrt(2) within tolerance (noise off).
            var pure = SignalGenerator.Sine(1_000_000, 12345, 1.0, 0, 1);
            double[] p = pure.Generate(100000);
            double acc = 0;
            foreach (double v in p) { acc += v * v; }
            double rms = Math.Sqrt(acc / p.Length);
            Program.Check(Math.Abs(rms - 1.0 / Math.Sqrt(2)) < 0.01,
                "sine RMS ~ A/sqrt(2): " + rms.ToString("F4"));

            // --- SamplesEmitted bookkeeping.
            Program.CheckEqual(100000L, pure.SamplesEmitted, "sample counter tracks");

            // --- Reset returns to the initial state.
            pure.Reset();
            double[] again = pure.Generate(4);
            bool resetWorked = again[0] == p[0] && again[1] == p[1] && again[2] == p[2] && again[3] == p[3];
            Program.Check(resetWorked, "reset restores initial state");
        }
    }

    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.WriteLine("ENF OcsFFT — core test suite");
            Console.WriteLine(new string('=', 60));

            try
            {
                CodecTests.Run();
                EnumTests.Run();
                HistoryTests.Run();
                AggregatorTests.Run();
                BufferTests.Run();
                RendererTests.Run();
                CommandButtonTests.Run();
                ProfileTests.Run();
                ConfigTests.Run();
                LicensingTests.Run();
                LoopbackTests.Run();
                StatsTests.Run();
                PerformanceTests.Run();
                SignalGeneratorTests.Run();
            }
            catch (Exception ex)
            {
                Fail("UNCAUGHT", ex.ToString());
            }

            Console.WriteLine(new string('=', 60));
            Console.WriteLine("Passed: " + _passed + "   Failed: " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------
        // Assert helpers
        // ------------------------------------------------------------------
        public static void Check(bool condition, string name, string detail = null)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("  [PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("  [FAIL] " + name + (detail == null ? "" : " — " + detail));
            }
        }

        public static void CheckEqual<T>(T expected, T actual, string name)
        {
            bool equal = EqualityComparer<T>.Default.Equals(expected, actual);
            Check(equal, name, equal ? null : "expected <" + expected + "> got <" + actual + ">");
        }

        public static void CheckThrows<TException>(Action action, string name) where TException : Exception
        {
            try
            {
                action();
                Check(false, name, "no exception thrown");
            }
            catch (TException)
            {
                Check(true, name);
            }
            catch (Exception ex)
            {
                Check(false, name, "wrong exception: " + ex.GetType().Name);
            }
        }

        public static void Fail(string name, string detail)
        {
            _failed++;
            Console.WriteLine("  [FAIL] " + name + " — " + detail);
        }

        public static void Section(string title)
        {
            Console.WriteLine();
            Console.WriteLine("— " + title);
        }
    }

    // ====================================================================
    // Codec
    // ====================================================================
    internal static class CodecTests
    {
        public static void Run()
        {
            Program.Section("Codec");

            byte[] hello = Codec.ParseHex("48 65 6C 6C 6F");
            Program.CheckEqual("Hello", Encoding.UTF8.GetString(hello), "parse hex spaced");

            byte[] prefixed = Codec.ParseHex("0x48,0x65;0x6C-0x6C:0x6F");
            Program.CheckEqual(hello.Length, prefixed.Length, "parse hex mixed separators");

            byte[] compact = Codec.ParseHex("48656C6C6F");
            Program.CheckEqual("Hello", Encoding.UTF8.GetString(compact), "parse hex compact");

            Program.CheckThrows<ValidationError>(delegate { Codec.ParseHex("48 65G"); }, "invalid hex rejected");
            Program.CheckThrows<ValidationError>(delegate { Codec.ParseHex("48 655"); }, "odd digits rejected");

            Program.CheckEqual("48 65 6C", Codec.FormatHex(new byte[] { 0x48, 0x65, 0x6C }), "format hex upper");
            Program.CheckEqual("48:65:6c", Codec.FormatHex(new byte[] { 0x48, 0x65, 0x6C }, false, ":"), "format hex lower+colon");

            string dump = Codec.FormatHexDump(new byte[] { 0x00, 0x41, 0x0A }, 3);
            string[] lines = dump.TrimEnd('\n').Split('\n');
            Program.CheckEqual(1, lines.Length, "hexdump line count");
            Program.Check(lines[0].StartsWith("00000000"), "hexdump offset column");
            Program.Check(lines[0].EndsWith(".A."), "hexdump ascii column");

            Program.CheckEqual(".A.", Codec.ToPrintableAscii(new byte[] { 0x00, 0x41, 0x0A }), "printable ascii");

            Program.CheckEqual("Hé", Codec.DecodeText(new byte[] { 0x48, 0xC3, 0xA9 }, "utf-8"), "utf8 decode");

            byte[] payload = Codec.BuildPayload("AT", false, LineEnding.CrLf, "utf-8");
            Program.CheckEqual(4, payload.Length, "payload length with CRLF");
            Program.CheckEqual((byte)0x0D, payload[2], "payload CR");
            Program.CheckEqual((byte)0x0A, payload[3], "payload LF");

            byte[] hexPayload = Codec.BuildPayload("41 42", true, LineEnding.None, "utf-8");
            Program.CheckEqual("AB", Encoding.UTF8.GetString(hexPayload), "hex payload build");

            var lines2 = Codec.SplitLinesKeepEnds("a\nb\r\nc\rd");
            Program.CheckEqual(4, lines2.Count, "split lines count");
            Program.CheckEqual("b\r\n", lines2[1], "split lines keeps CRLF");
        }
    }

    // ====================================================================
    // Enums
    // ====================================================================
    internal static class EnumTests
    {
        public static void Run()
        {
            Program.Section("Enums");

            Program.CheckEqual(LineEnding.CrLf, LineEndingExtensions.Coerce("crlf", LineEnding.None), "coerce by value");
            Program.CheckEqual(LineEnding.Lf, LineEndingExtensions.Coerce("LF (\\n)", LineEnding.None), "coerce by label");
            Program.CheckEqual(LineEnding.None, LineEndingExtensions.Coerce("bogus", LineEnding.None), "coerce fallback");
            Program.CheckEqual(ParityMode.Mark, ParityModeExtensions.Coerce("Mark", ParityMode.None), "parity coerce");
            Program.CheckEqual(DataBitsMode.Seven, DataBitsModeExtensions.Coerce(7, DataBitsMode.Eight), "databits numeric coerce");
            Program.CheckEqual(2, DataBitsMode.Eight.Numeric(), "databits numeric");
            Program.CheckEqual(1.5, StopBitsMode.OnePointFive.Numeric(), "stopbits numeric");
            Program.CheckEqual(0, (int)FlowControlMode.None, "flow none");
        }
    }

    // ====================================================================
    // History
    // ====================================================================
    internal static class HistoryTests
    {
        public static void Run()
        {
            Program.Section("Send history");

            var history = new SendHistory(3);
            history.Add("AT");
            history.Add("AT+RST");
            history.Add("AT");
            Program.CheckEqual(2, history.Count, "duplicate top entry ignored");

            history.Add("AT+GMR");
            Program.CheckEqual(3, history.Count, "limit enforced");
            Program.CheckEqual("AT+GMR", history.Entries[0], "newest first");

            history.Add("AT");
            Program.CheckEqual("AT", history.Entries[0], "existing entry moved to top");

            history.ResetCursor();
            Program.CheckEqual("AT", history.NavigateUp(), "nav up 1");
            Program.CheckEqual("AT+GMR", history.NavigateUp(), "nav up 2");
            Program.CheckEqual("AT+RST", history.NavigateUp(), "nav up clamped at oldest");
            Program.CheckEqual("AT+RST", history.NavigateUp(), "nav up stays at oldest");
            Program.CheckEqual("AT+GMR", history.NavigateDown(), "nav down");
            Program.CheckEqual("AT", history.NavigateDown(), "nav down 2");
            Program.CheckEqual("", history.NavigateDown(), "nav down to draft");
            Program.CheckEqual("", history.NavigateDown(), "nav down below draft");
        }
    }

    // ====================================================================
    // RxAggregator
    // ====================================================================
    internal static class AggregatorTests
    {
        public static void Run()
        {
            Program.Section("RxAggregator");

            var agg = new RxAggregator(1024);
            agg.Push(new byte[600], 600);
            agg.Push(new byte[600], 600);
            Program.Check(agg.Pending <= 1024, "ceiling enforced", "pending=" + agg.Pending);
            Program.Check(agg.TotalDropped >= 600 - (1024 - 600), "drops counted", "dropped=" + agg.TotalDropped);

            RxBatch batch = agg.Drain(0);
            Program.Check(batch.Data.Length == agg.Pending, "drain all returns pending");
            Program.Check(agg.Pending == 0, "drain empties");

            agg.Push(new byte[5000], 5000);
            RxBatch partial = agg.Drain(1000);
            Program.CheckEqual(1000, partial.Data.Length, "bounded drain");
            Program.CheckEqual(4000, agg.Pending, "remainder stays queued");

            agg.ResetCounters();
            Program.CheckEqual(0L, agg.TotalReceived, "counters reset");
        }
    }

    // ====================================================================
    // TerminalBuffer
    // ====================================================================
    internal static class BufferTests
    {
        public static void Run()
        {
            Program.Section("TerminalBuffer");

            var buffer = new TerminalBuffer();
            buffer.Append(Direction.Rx, Encoding.UTF8.GetBytes("hello"), 5);
            buffer.Append(Direction.Tx, Encoding.UTF8.GetBytes("ping"), 4);
            buffer.AppendText(Direction.Info, "connected");

            Program.CheckEqual(3, buffer.ChunkCount, "chunk count");
            Program.CheckEqual(9L, buffer.TotalBytes, "byte count excludes text chunks");
            Program.Check(buffer.Snapshot()[2].Text == "connected", "text chunk round-trips");

            buffer.ByteBudget = 6;
            Program.Check(buffer.TotalBytes <= 6, "byte budget trimming", "bytes=" + buffer.TotalBytes);
            Program.Check(buffer.DroppedChunks >= 1, "dropped chunks counted");

            buffer.ByteBudget = 5L * 1024 * 1024;
            buffer.Append(Direction.Rx, new byte[64], 64);
            byte[] raw = buffer.ToRawBytes();
            Program.Check(raw.Length >= 64, "raw export includes rx bytes");

            long skipped;
            List<TerminalChunk> tail = buffer.Tail(8, out skipped);
            Program.Check(tail.Count >= 1, "tail returns chunks");
            Program.Check(skipped >= 0, "tail reports skipped");
        }
    }

    // ====================================================================
    // Renderer
    // ====================================================================
    internal static class RendererTests
    {
        public static void Run()
        {
            Program.Section("TerminalRenderer");

            var options = new RenderOptions { DisplayMode = DisplayMode.Ascii, ShowTimestamp = true };
            var renderer = new TerminalRenderer(options);

            var chunks = new List<TerminalChunk>();
            chunks.Add(new TerminalChunk { Direction = Direction.Rx, Data = Encoding.UTF8.GetBytes("Hel"), TimestampUtc = DateTime.UtcNow });
            chunks.Add(new TerminalChunk { Direction = Direction.Rx, Data = Encoding.UTF8.GetBytes("lo\n"), TimestampUtc = DateTime.UtcNow });
            chunks.Add(new TerminalChunk { Direction = Direction.Tx, Data = Encoding.UTF8.GetBytes("ping\n"), TimestampUtc = DateTime.UtcNow });

            List<RenderSegment> segments = renderer.RenderChunks(chunks);
            string text = TerminalRenderer.ToPlainText(segments);

            Program.Check(text.Contains("Hello"), "partial lines joined across chunks: " + text.Replace("\n", "\\n"));
            Program.Check(text.Contains("ping"), "tx rendered");
            int stamps = segments.Count(s => s.IsTimestamp);
            Program.CheckEqual(2, stamps, "timestamp at line starts only");

            // Direction change mid-line forces a break before TX.
            renderer.Reset();
            var midLine = new List<TerminalChunk>();
            midLine.Add(new TerminalChunk { Direction = Direction.Rx, Data = Encoding.UTF8.GetBytes("abc"), TimestampUtc = DateTime.UtcNow });
            midLine.Add(new TerminalChunk { Direction = Direction.Tx, Data = Encoding.UTF8.GetBytes("def\n"), TimestampUtc = DateTime.UtcNow });
            string mixed = TerminalRenderer.ToPlainText(renderer.RenderChunks(midLine));
            Program.Check(mixed.Contains("abc\ndef"), "direction switch breaks the line: " + mixed.Replace("\n", "\\n"));

            // Hex mode.
            renderer.Reset();
            var hexRenderer = new TerminalRenderer(new RenderOptions { DisplayMode = DisplayMode.Hex });
            string hex = TerminalRenderer.ToPlainText(hexRenderer.RenderChunks(
                new List<TerminalChunk> { new TerminalChunk { Direction = Direction.Rx, Data = new byte[] { 0x41, 0x42 } } }));
            Program.Check(hex.Contains("41 42"), "hex mode renders hex: " + hex);

            // Hex+ASCII mode.
            renderer.Reset();
            var both = new TerminalRenderer(new RenderOptions { DisplayMode = DisplayMode.Both, HexBytesPerLine = 16 });
            string dump = TerminalRenderer.ToPlainText(both.RenderChunks(
                new List<TerminalChunk> { new TerminalChunk { Direction = Direction.Rx, Data = Encoding.UTF8.GetBytes("Hi!") } }));
            Program.Check(dump.Contains("48 69 21"), "hexdump hex column");
            Program.Check(dump.Contains("Hi!"), "hexdump ascii column");

            // UTF-8 character split across chunks.
            renderer.Reset();
            var split = new List<TerminalChunk>();
            split.Add(new TerminalChunk { Direction = Direction.Rx, Data = new byte[] { 0x48, 0xC3 }, TimestampUtc = DateTime.UtcNow });
            split.Add(new TerminalChunk { Direction = Direction.Rx, Data = new byte[] { 0xA9 }, TimestampUtc = DateTime.UtcNow });
            string joined = TerminalRenderer.ToPlainText(renderer.RenderChunks(split));
            Program.Check(joined.Contains("Hé"), "split UTF-8 reassembled: " + joined);
        }
    }

    // ====================================================================
    // CommandButton
    // ====================================================================
    internal static class CommandButtonTests
    {
        public static void Run()
        {
            Program.Section("CommandButton");

            var button = new CommandButton { Name = "Reset", Command = "AT+RST", HexMode = false };
            button.AutoSend.Enabled = true;
            button.AutoSend.IntervalMs = 10;
            Program.CheckThrows<ValidationError>(button.Validate, "auto-send below minimum rejected");
            button.AutoSend.IntervalMs = 20;
            button.Validate();
            Program.Check(true, "minimum auto-send accepted");

            button.HexMode = true;
            button.Command = "GG";
            Program.CheckThrows<ValidationError>(button.Validate, "hex command validated");

            button.Command = "41 42";
            button.Validate();

            var copy = button.Duplicate();
            Program.Check(copy.Id != button.Id, "duplicate gets fresh identity");
            Program.CheckEqual(button.Command, copy.Command, "duplicate copies command");
            Program.Check(copy.AutoSend.Enabled, "duplicate copies auto-send");

            // Round-trip through JSON.
            string json = Json.Write(button.ToDict());
            var readBack = CommandButton.FromDict(Json.Read(json));
            Program.CheckEqual(button.Command, readBack.Command, "json round-trip command");
            Program.CheckEqual(button.AutoSend.IntervalMs, readBack.AutoSend.IntervalMs, "json round-trip auto-send");
            Program.CheckEqual(button.Id, readBack.Id, "json round-trip id");

            // Repair of hostile data.
            var hostile = new Dictionary<string, object>
            {
                { "name", "" },
                { "command", new string('x', 10000) },
                { "hex_mode", "yes" },
                { "auto_send", new Dictionary<string, object> { { "interval_ms", -5 } } }
            };
            var repaired = CommandButton.FromDict(hostile);
            Program.CheckEqual("Command", repaired.Name, "empty name repaired");
            Program.Check(repaired.Command.Length <= CommandButton.MaxCommandLength, "command length clamped");
            Program.Check(repaired.HexMode, "bool-ish string coerced");
            Program.CheckEqual(AutoSendLimits.MinIntervalMs, repaired.AutoSend.IntervalMs, "interval clamped up");
        }
    }

    // ====================================================================
    // Profiles
    // ====================================================================
    internal static class ProfileTests
    {
        public static void Run()
        {
            Program.Section("Profiles");

            Profile starter = Profile.CreateStarter("Test", 3);
            Program.CheckEqual(3, starter.Buttons.Count, "starter button count");
            Program.CheckEqual("Command 2", starter.Buttons[1].Name, "starter names");

            var manager = new ProfileManager();
            manager.SetProfiles(new List<Profile> { starter }, starter.Id);
            Program.CheckEqual(starter.Id, manager.ActiveProfile.Id, "active profile resolved");

            Profile added = manager.Add("Second");
            Program.Check(added != null, "profile added");
            Program.CheckEqual(2, manager.Profiles.Count, "manager count");

            Profile clone = starter.Duplicate();
            Program.Check(clone.Id != starter.Id, "duplicate new identity");
            Program.CheckEqual(starter.Buttons.Count, clone.Buttons.Count, "duplicate copies buttons");
            foreach (CommandButton b in clone.Buttons)
            {
                Program.Check(b.Id != starter.Buttons[clone.Buttons.IndexOf(b)].Id, "cloned button new identity");
            }

            manager.Remove(starter.Id);
            Program.Check(manager.Find(starter.Id) == null, "profile removed");
            Program.Check(manager.ActiveProfile != null, "active falls back");

            // JSON round-trip with a button carrying hostile data.
            var profile = Profile.CreateStarter("RT", 1);
            profile.History.Add("hello");
            string json = Json.Write(profile.ToDict());
            var back = Profile.FromDict(Json.Read(json));
            Program.CheckEqual(profile.Name, back.Name, "profile json round-trip");
            Program.CheckEqual(1, back.Buttons.Count, "profile buttons round-trip");
            Program.CheckEqual("hello", back.History[0], "profile history round-trip");

            var corrupt = new Dictionary<string, object>
            {
                { "name", "corrupt" },
                { "buttons", new List<object> { "not-a-dict", new Dictionary<string, object> { { "name", "ok" } } } }
            };
            var repaired = Profile.FromDict(corrupt);
            Program.CheckEqual(1, repaired.Buttons.Count, "corrupt button entries skipped");
        }
    }

    // ====================================================================
    // Config store
    // ====================================================================
    internal static class ConfigTests
    {
        public static void Run()
        {
            Program.Section("ConfigStore");

            string dir = Path.Combine(Path.GetTempPath(), "ocsfft-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "config.json");
                var store = new ConfigStore(path);

                ConfigLoadResult first = store.Load();
                Program.Check(first.UsedDefaults, "missing file yields defaults");
                Program.Check(first.Config.Profiles.Count >= 1, "defaults include a starter profile");

                first.Config.Serial.Port = "COM9";
                first.Config.Serial.BaudRate = 921600;
                first.Config.Profiles[0].Buttons[0].Name = "Ping";
                store.Save(first.Config);

                var second = new ConfigStore(path);
                ConfigLoadResult reloaded = second.Load();
                Program.CheckEqual("COM9", reloaded.Config.Serial.Port, "port round-trips");
                Program.CheckEqual(921600, reloaded.Config.Serial.BaudRate, "baud round-trips");
                Program.CheckEqual("Ping", reloaded.Config.Profiles[0].Buttons[0].Name, "button name round-trips");

                // A second save must leave the previous version in .bak.
                reloaded.Config.Serial.Port = "COM10";
                second.Save(reloaded.Config);
                Program.Check(File.Exists(path + ".bak"), "backup exists after second save");
                string bakText = File.ReadAllText(path + ".bak");
                Program.Check(bakText.Contains("COM9") && !bakText.Contains("COM10"), "bak holds previous version");
                var third = new ConfigStore(path);
                ConfigLoadResult current = third.Load();
                Program.CheckEqual("COM10", current.Config.Serial.Port, "current version loads");

                // Corrupt file → quarantine + defaults (the good .bak case below
                // overwrites this scenario deliberately).
                File.WriteAllText(path, "{ this is not json !!!");
                var fourth = new ConfigStore(path);
                ConfigLoadResult quarantined = fourth.Load();
                Program.Check(quarantined.QuarantinedAs != null || quarantined.UsedDefaults,
                    "corrupt config quarantined or defaulted");

                // Corrupt file with a good backup → restore from backup.
                var good = AppConfig.Defaults();
                good.Serial.Port = "COM7";
                File.WriteAllText(path, "{ broken again");
                File.WriteAllText(path + ".bak", Json.Write(good.ToDict()));
                var fifth = new ConfigStore(path);
                ConfigLoadResult restored = fifth.Load();
                Program.Check(restored.FromBackup, "backup restored when primary corrupt");
                Program.CheckEqual("COM7", restored.Config.Serial.Port, "backup values survive");

                // Hostile values repaired instead of rejected.
                var hostile = new Dictionary<string, object>
                {
                    { "serial", new Dictionary<string, object> { { "baud_rate", "not-a-number" }, { "data_bits", 7 } } },
                    { "terminal", new Dictionary<string, object> { { "max_buffer_bytes", 1 }, { "display_mode", "SUCH" } } },
                    { "appearance", new Dictionary<string, object> { { "command_button_columns", 99 } } },
                    { "schema_version", 999 }
                };
                var repaired = AppConfig.FromDict(hostile);
                Program.CheckEqual(115200, repaired.Serial.BaudRate, "bad baud repaired to default");
                Program.CheckEqual(DataBitsMode.Seven, repaired.Serial.DataBits, "numeric data bits coerced");
                Program.Check(repaired.Terminal.MaxBufferBytes >= 64 * 1024, "buffer clamped up");
                Program.CheckEqual(DisplayMode.Ascii, repaired.Terminal.DisplayMode, "bad display mode falls back");
                Program.Check(repaired.Appearance.CommandButtonColumns <= 8, "columns clamped");
                Program.Check(repaired.Profiles.Count >= 1, "profiles defaulted when missing");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }

    // ====================================================================
    // Licensing
    // ====================================================================
    internal static class LicensingTests
    {
        public static void Run()
        {
            Program.Section("Licensing");

            LicenseManager.Initialize(new FreeDefaultProvider(), false);
            Program.CheckEqual(Edition.Free, LicenseManager.CurrentEdition, "default provider is Free");
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.SerialCore), "free tier: serial core on");
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.SerialHexTools), "free tier: hex tools on");
            Program.Check(!LicenseManager.IsFeatureEnabled(FeatureId.SerialUnlimitedButtons), "free tier: unlimited buttons off");
            Program.Check(!LicenseManager.IsFeatureEnabled(FeatureId.FftAnalyzer), "free tier: FFT analyzer off");
            Program.Check(!LicenseManager.IsFeatureEnabled(FeatureId.EthernetTransport), "free tier: ethernet off");

            LicenseManager.ApplyProvider(new DevLicenseProvider());
            Program.CheckEqual(Edition.Pro, LicenseManager.CurrentEdition, "dev provider is Pro");
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.FftAnalyzer), "pro tier: FFT analyzer on");
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.EthernetTransport), "pro tier: ethernet on");

            LicenseManager.SetDevUnlockAll(true);
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.PluginExtensions), "dev unlock opens everything");

            LicenseManager.SetDevUnlockAll(false);
            Program.Check(!LicenseManager.IsFeatureEnabled(FeatureId.PluginExtensions), "dev unlock off restores gates");

            // Expired licence degrades to Free.
            var expired = new LicenseInfo
            {
                Edition = Edition.Pro,
                ExpiresUtc = DateTime.UtcNow.AddDays(-1)
            };
            Program.Check(expired.IsExpired, "expiry detected");
            Program.CheckEqual(Edition.Free, expired.EffectiveEdition, "expired degrades to Free");

            // Edition feature sets are supersets.
            foreach (FeatureId feature in EditionFeatures.For(Edition.Free))
            {
                Program.Check(EditionFeatures.Contains(Edition.Pro, feature), "pro ⊇ free: " + feature);
            }

            LicenseManager.Initialize(new DevLicenseProvider(), true);
        }
    }

    // ====================================================================
    // Loopback transport + worker-style read loop
    // ====================================================================
    internal static class LoopbackTests
    {
        public static void Run()
        {
            Program.Section("Loopback transport");

            var transport = new LoopbackTransport();
            transport.Greeting = "boot ok\r\n";
            transport.AddRule("AT", "OK\r\n");

            transport.Open();
            Program.Check(transport.IsOpen, "opens");

            // Greeting readable.
            var buffer = new byte[256];
            int n = transport.Read(buffer, 0, buffer.Length);
            Program.Check(Encoding.UTF8.GetString(buffer, 0, n) == "boot ok\r\n", "greeting on open");

            // Echo + rule response.
            byte[] sent = Encoding.UTF8.GetBytes("AT+RST\n");
            transport.Write(sent, 0, sent.Length);
            n = transport.Read(buffer, 0, buffer.Length);
            string echoed = Encoding.UTF8.GetString(buffer, 0, n);
            Program.Check(echoed == "AT+RST\nOK\r\n", "echo + auto-reply: " + echoed.Replace("\r", "\\r").Replace("\n", "\\n"));

            transport.Close();
            Program.Check(!transport.IsOpen, "closes");
            Program.Check(transport.BytesAvailable == 0, "close purges rx");

            // Reader-thread pattern: push from a writer thread, drain in batches.
            var pump = new LoopbackTransport();
            pump.Open();
            var writer = new Thread(delegate()
            {
                for (int i = 0; i < 100; i++)
                {
                    byte[] frame = Encoding.UTF8.GetBytes("frame-" + i + ";");
                    pump.Write(frame, 0, frame.Length);
                }
            });
            writer.Start();

            var received = new StringBuilder();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            while (received.Length < "frame-0;".Length * 100 && stopwatch.ElapsedMilliseconds < 5000)
            {
                int count = pump.Read(buffer, 0, buffer.Length);
                if (count > 0) received.Append(Encoding.UTF8.GetString(buffer, 0, count));
                else Thread.Sleep(2);
            }
            writer.Join(2000);
            Program.Check(received.ToString().Contains("frame-99;"), "threaded echo drains fully");
        }
    }

    // ====================================================================
    // Stats
    // ====================================================================
    internal static class StatsTests
    {
        public static void Run()
        {
            Program.Section("Stats / Format");

            var rate = new RateCounter();
            rate.Add(100);
            rate.Add(50);
            Program.CheckEqual(150L, rate.Total, "rate total accumulates");
            Program.Check(rate.RatePerSecond() > 0 && rate.RatePerSecond() <= 150, "rate within window: " + rate.RatePerSecond().ToString("F1"));

            Program.CheckEqual("512 B", Format.Bytes(512), "format bytes");
            Program.Check(Format.Bytes(2048).StartsWith("2.00 kB") || Format.Bytes(2048).StartsWith("2 kB"), "format kB: " + Format.Bytes(2048));
            Program.Check(Format.Rate(1024).EndsWith("/s"), "format rate suffix");
        }
    }

    // ====================================================================
    // Performance profiles
    // ====================================================================
    internal static class PerformanceTests
    {
        public static void Run()
        {
            Program.Section("Performance");

            // Hardware detection: honest values, never zero CPUs.
            HardwareCapabilities hw = HardwareCapabilities.Detect();
            Program.Check(hw.ProcessorCount >= 1, "cpu count detected: " + hw.ProcessorCount);
            Program.Check(hw.TotalMemoryBytes > 0, "memory detected: " + hw.Describe());

            // Tier presets: every budget bounded and monotonic Low -> Maximum.
            PerformanceProfile low = PerformanceProfile.For(PerformanceTier.Low, hw);
            PerformanceProfile balanced = PerformanceProfile.For(PerformanceTier.Balanced, hw);
            PerformanceProfile high = PerformanceProfile.For(PerformanceTier.High, hw);
            PerformanceProfile maximum = PerformanceProfile.For(PerformanceTier.Maximum, hw);

            Program.Check(low.FrameIntervalMs == 50 && low.SerialMaxBytesPerFrame == 128 * 1024, "low preset");
            Program.Check(balanced.FrameIntervalMs == 33, "balanced preset");
            Program.Check(high.FrameIntervalMs == 16 && high.ScopeTargetFps == 60, "high preset");
            Program.Check(maximum.FrameIntervalMs == 8 && maximum.ScopeMaxPointsPerRender == 1000 * 1000, "maximum preset");

            Program.Check(low.SerialMaxBytesPerFrame < balanced.SerialMaxBytesPerFrame &&
                          balanced.SerialMaxBytesPerFrame < high.SerialMaxBytesPerFrame &&
                          high.SerialMaxBytesPerFrame <= maximum.SerialMaxBytesPerFrame, "drain budget monotonic");
            Program.Check(low.FrameIntervalMs > balanced.FrameIntervalMs &&
                          balanced.FrameIntervalMs > high.FrameIntervalMs &&
                          high.FrameIntervalMs > maximum.FrameIntervalMs, "frame interval monotonic");
            Program.Check(low.WorkerPriority <= balanced.WorkerPriority &&
                          balanced.WorkerPriority <= high.WorkerPriority, "priority never above AboveNormal");

            // Auto resolution rules (hardware-shaped, conservative).
            Program.CheckEqual(PerformanceTier.Low,
                PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 2, TotalMemoryBytes = 8L * 1024 * 1024 * 1024 }),
                "auto: weak cpu -> low");
            Program.CheckEqual(PerformanceTier.Low,
                PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 8, TotalMemoryBytes = 2L * 1024 * 1024 * 1024 }),
                "auto: weak ram -> low");
            Program.CheckEqual(PerformanceTier.Balanced,
                PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 4, TotalMemoryBytes = 8L * 1024 * 1024 * 1024 }),
                "auto: mid cpu -> balanced");
            Program.CheckEqual(PerformanceTier.High,
                PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 12, TotalMemoryBytes = 16L * 1024 * 1024 * 1024 }),
                "auto: strong -> high");
            // Auto NEVER escalates to Maximum.
            Program.Check(PerformanceProfile.ResolveAuto(new HardwareCapabilities { ProcessorCount = 64, TotalMemoryBytes = 128L * 1024 * 1024 * 1024 })
                != PerformanceTier.Maximum, "auto never picks maximum");

            // Auto tier goes through the resolver.
            Program.Check(PerformanceProfile.For(PerformanceTier.Auto, new HardwareCapabilities { ProcessorCount = 2, TotalMemoryBytes = 2L * 1024 * 1024 * 1024 }).Tier
                == PerformanceTier.Low, "For(Auto) resolves through hardware");

            // Config round-trip + coercion.
            var settings = new PerformanceSettings { Tier = PerformanceTier.High };
            string json = Json.Write(settings.ToDict());
            var readBack = PerformanceSettings.FromDict(Json.Read(json));
            Program.CheckEqual(PerformanceTier.High, readBack.Tier, "performance json round-trip");
            var hostile = PerformanceSettings.FromDict(new Dictionary<string, object> { { "tier", "turbo" } });
            Program.CheckEqual(PerformanceTier.Auto, hostile.Tier, "bad tier falls back to auto");
            Program.Check(PerformanceTierExtensions.Coerce("MAXIMUM", PerformanceTier.Auto) == PerformanceTier.Maximum, "tier coerce case-insensitive");

            // Describe() renders without throwing and mentions the frame tick.
            Program.Check(low.Describe().Contains("50 ms"), "profile describe: " + low.Describe());
        }
    }
}
