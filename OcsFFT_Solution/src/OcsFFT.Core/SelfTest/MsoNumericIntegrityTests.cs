// CAP-M3: synthetic file -> MSO voltage units and numeric integrity.
// These fixtures do not exercise the real Windows UI or any hardware.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class MsoNumericIntegrityTests
    {
        private static UnifiedCapture Source(int analogCount, bool digital)
        {
            var source = new UnifiedCapture { CreatedUtc = DateTime.UtcNow, SourceType = "synthetic/mso-numeric" };
            for (int c = 0; c < analogCount; c++)
            {
                var values = new double[32];
                for (int i = 0; i < values.Length; i++) values[i] = c + i * 0.125;
                source.Analog.Add(new AnalogChannel { Name = "CH" + (c + 1), SampleRateHz = 1000,
                    ProbeScale = 1.0, Unit = "V", Samples = values });
            }
            if (digital)
            {
                var words = new uint[32];
                for (int i = 0; i < words.Length; i++) words[i] = (uint)((i * 257) & 0xffff);
                words[23] = 0x8001u;
                source.Digital.Add(new DigitalGroup { Name = "LA", SampleRateHz = 2000,
                    LaneCount = 16, Words = words });
            }
            return source;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void Allows(string dir, string name, UnifiedCapture source, int limit,
            Func<MixedCapture, string, bool> inspect, string description)
        {
            string path = Path.Combine(dir, name + ".enfcap");
            CaptureFile.SaveUnifiedNew(path, source);
            byte[] before = File.ReadAllBytes(path);
            string error = null;
            bool valid = false;
            try
            {
                string note;
                MixedCapture view = MixedCapture.FromUnified(CaptureFile.LoadUnified(path), limit, out note);
                valid = inspect(view, note);
            }
            catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(error == null && valid && Same(before, File.ReadAllBytes(path)),
                "CAP-M3: " + description, error ?? (valid ? "source changed" : "view differs"));
        }

        private static void Refuses(string dir, string name, UnifiedCapture source, int limit,
            string token, string description)
        {
            string path = Path.Combine(dir, name + ".enfcap");
            CaptureFile.SaveUnifiedNew(path, source);
            byte[] before = File.ReadAllBytes(path);
            string error = null;
            bool loaded = false;
            try { UnifiedCapture input = CaptureFile.LoadUnified(path); loaded = true; string note; MixedCapture.FromUnified(input, limit, out note); }
            catch (Exception ex) { error = ex.Message; }
            SelfTestHost.Check(loaded && error != null && error.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0
                && Same(before, File.ReadAllBytes(path)), "CAP-M3: " + description,
                error ?? "accepted unexpectedly");
        }

        private static void RefusesV1(string dir, int index, double value, string description)
        {
            var data = new CaptureData { CreatedUtc = DateTime.UtcNow, SourceType = "synthetic/mso-numeric-v1",
                SampleRateHz = 1000, Samples = new double[32] };
            data.Samples[index] = value;
            string path = Path.Combine(dir, "v1-" + index + "-" + description.Replace(' ', '-') + ".enfcap");
            CaptureFile.Save(path, data);
            byte[] before = File.ReadAllBytes(path);
            string error = null;
            bool loaded = false;
            try { UnifiedCapture input = CaptureFile.LoadUnified(path); loaded = true; string note; MixedCapture.FromUnified(input, 16, out note); }
            catch (Exception ex) { error = ex.Message; }
            SelfTestHost.Check(loaded && error != null && error.IndexOf("finite", StringComparison.OrdinalIgnoreCase) >= 0
                && Same(before, File.ReadAllBytes(path)), "CAP-M3: v1 " + description,
                error ?? "accepted unexpectedly");
        }

        // Rebuild only a private fixture's header; the payload and its checksum
        // stay byte-identical. Headers themselves are not checksummed.
        private static void DescriptorFixture(string dir, string label, string field, object value,
            bool remove, int channel, bool v3, bool expectRefusal)
        {
            UnifiedCapture source = Source(channel == 4 ? 5 : 4, v3);
            string original = Path.Combine(dir, label + "-original.enfcap");
            string path = Path.Combine(dir, label + ".enfcap");
            CaptureFile.SaveUnifiedNew(original, source);
            byte[] bytes = File.ReadAllBytes(original);
            int offset = CaptureFile.Magic.Length + 4;
            int length = BitConverter.ToInt32(bytes, CaptureFile.Magic.Length);
            var header = (IDictionary<string, object>)Json.Read(Encoding.UTF8.GetString(bytes, offset, length));
            var entry = (IDictionary<string, object>)((IList)header["analog"])[channel];
            if (remove) entry.Remove(field); else entry[field] = value;
            if (v3)
            {
                header["schema_version"] = CaptureFile.SegmentedUnifiedSchemaVersion;
                foreach (object item in (IList)header["digital"])
                    ((IDictionary<string, object>)item)["segment_count"] = 0;
            }
            byte[] json = new UTF8Encoding(false).GetBytes(Json.Write(header));
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                byte[] magic = Encoding.ASCII.GetBytes(CaptureFile.Magic);
                output.Write(magic, 0, magic.Length);
                byte[] size = BitConverter.GetBytes(json.Length);
                output.Write(size, 0, size.Length);
                output.Write(json, 0, json.Length);
                output.Write(bytes, offset + length, bytes.Length - offset - length);
            }
            byte[] before = File.ReadAllBytes(path);
            bool genericLoaded = false, selectedLoaded = false, converted = false;
            string error = null;
            try { genericLoaded = CaptureFile.LoadUnified(path).Analog.Count > 0; }
            catch (Exception ex) { error = "generic loader: " + ex.Message; }
            try
            {
                UnifiedCapture selected = CaptureFile.LoadUnifiedForMixedCapture(path);
                selectedLoaded = true;
                string note;
                MixedCapture view = MixedCapture.FromUnified(selected, 16, out note);
                converted = view.AnalogChannelCount == 4 && view.SampleCount == 16;
            }
            catch (Exception ex) { error = ex.Message; }
            bool outcome = expectRefusal
                ? !selectedLoaded && error != null && error.IndexOf(field, StringComparison.OrdinalIgnoreCase) >= 0
                : selectedLoaded && converted && error == null;
            SelfTestHost.Check(genericLoaded && outcome && Same(before, File.ReadAllBytes(path)),
                "CAP-M3: descriptor " + label, error ?? (converted ? "accepted" : "not converted"));
        }

        private static void StableScalingInput(double scale, string label)
        {
            UnifiedCapture source = Source(1, false);
            source.Analog[0].ProbeScale = scale;
            for (int i = 0; i < source.Analog[0].Samples.Length; i++) source.Analog[0].Samples[i] = 1e12 + i;
            double[] before = (double[])source.Analog[0].Samples.Clone();
            string firstNote, secondNote;
            MixedCapture first = MixedCapture.FromUnified(source, 16, out firstNote);
            MixedCapture second = MixedCapture.FromUnified(source, 16, out secondNote);
            bool unchanged = true;
            for (int i = 0; i < before.Length; i++) if (source.Analog[0].Samples[i] != before[i]) unchanged = false;
            SelfTestHost.Check(unchanged && first.Analog[0][0] == before[16] * scale
                && second.Analog[0][0] == before[16] * scale,
                "CAP-M3: scaling leaves the in-memory input unchanged on repeated conversion " + label, firstNote);
        }

        private static void SyntheticLiveMidpoint(double lo, double hi, string label)
        {
            double[] raw = new double[32];
            for (int i = 0; i < raw.Length; i++) raw[i] = i % 2 == 0 ? lo : hi;
            string note;
            MixedCapture aligned = MixedCapture.AlignStreams(new[] { raw }, 1000,
                null, 0, 0, 16, out note);
            SelfTestHost.Check(aligned.Level(0, 0) == 0 && aligned.Level(0, 1) == 1
                && aligned.Analog[0][0] == lo && aligned.Analog[0][1] == hi
                && raw[0] == lo && raw[1] == hi,
                "CAP-M3: synthetic Live analog comparator " + label, note);
        }

        private static void SyntheticLiveInterpolation(double first, double second, string label)
        {
            double[] raw = new double[32]; uint[] words = new uint[32];
            for (int i = 0; i < raw.Length; i++) { raw[i] = i % 2 == 0 ? first : second; words[i] = (uint)i; }
            words[23] = 0x8001u;
            string note;
            MixedCapture aligned = MixedCapture.AlignStreams(new[] { raw }, 1000,
                words, 2000, 16, 32, out note);
            SelfTestHost.Check(aligned.Analog[0][0] == first && aligned.Analog[0][1] == 0.0
                && aligned.Analog[0][2] == second && aligned.Words[23] == 0x8001u
                && aligned.LaneCount == 16 && raw[0] == first && raw[1] == second && words[23] == 0x8001u,
                "CAP-M3: synthetic Live mixed interpolation " + label, note);
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-M3 MSO voltage and numeric integrity");
            string dir = Path.Combine(Path.GetTempPath(), "enf-mso-numeric-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Temporary fixture path already exists.");
            Directory.CreateDirectory(dir);
            try
            {
                string[] unsupported = { "A", "mV", "Vpp", "v", " V", "V ", "mA", "ohm" };
                for (int i = 0; i < unsupported.Length; i++)
                {
                    UnifiedCapture source = Source(1, true); source.Analog[0].Unit = unsupported[i];
                    Refuses(dir, "unit-" + i, source, 16, "unit", "displayed unit '" + unsupported[i] + "' is not relabelled as volts");
                }
                for (int c = 0; c < 4; c++)
                {
                    UnifiedCapture source = Source(4, false); source.Analog[c].Unit = "A";
                    Refuses(dir, "unit-channel-" + c, source, 16, "unit", "displayed analog channel " + c + " must have V units");
                }
                double[] exceptional = { double.NaN, double.PositiveInfinity, double.NegativeInfinity };
                for (int i = 0; i < exceptional.Length; i++)
                {
                    UnifiedCapture analog = Source(1, false); analog.Analog[0].Samples[0] = exceptional[i];
                    Refuses(dir, "analog-nonfinite-" + i, analog, 16, "finite", "analog-only non-finite outside the crop is refused " + i);
                    UnifiedCapture mixed = Source(1, true); mixed.Analog[0].Samples[31] = exceptional[i];
                    Refuses(dir, "mixed-nonfinite-" + i, mixed, 16, "finite", "mixed non-finite outside the crop is refused " + i);
                    RefusesV1(dir, 0, exceptional[i], "non-finite-" + i + "-outside-crop");
                }
                for (int c = 0; c < 4; c++)
                {
                    UnifiedCapture source = Source(4, false); source.Analog[c].Samples[7] = double.NaN;
                    Refuses(dir, "nan-channel-" + c, source, 16, "finite", "non-finite data in displayed channel " + c + " is refused");
                }
                foreach (double sign in new[] { 1.0, -1.0 })
                {
                    UnifiedCapture overflow = Source(1, false);
                    overflow.Analog[0].Samples[0] = sign * double.MaxValue;
                    overflow.Analog[0].ProbeScale = 2.0;
                    Refuses(dir, sign > 0 ? "overflow-positive" : "overflow-negative", overflow, 16, "scale",
                        "probe scaling overflow is refused even outside the displayed crop");
                    UnifiedCapture underflow = Source(1, false);
                    underflow.Analog[0].Samples[0] = sign * double.Epsilon;
                    underflow.Analog[0].ProbeScale = 0.5;
                    Refuses(dir, sign > 0 ? "underflow-positive" : "underflow-negative", underflow, 16, "underflow",
                        "a nonzero sample scaled to zero is refused");
                }
                UnifiedCapture nearOverflow = Source(1, false);
                nearOverflow.Analog[0].Samples[0] = double.MaxValue;
                nearOverflow.Analog[0].ProbeScale = 1.0 + 5e-13;
                Refuses(dir, "near-unity-overflow", nearOverflow, 16, "scale",
                    "near-unity scale overflow outside the crop is not ignored");
                UnifiedCapture subnormal = Source(1, false); subnormal.Analog[0].ProbeScale = 0.5;
                for (int i = 0; i < 32; i++) subnormal.Analog[0].Samples[i] = 2.0 * double.Epsilon;
                Allows(dir, "subnormal-survives", subnormal, 16, delegate(MixedCapture m, string n) {
                    return m.Analog[0][0] == double.Epsilon;
                }, "a representable scaled subnormal remains usable");
                UnifiedCapture ordinary = Source(2, true); ordinary.Analog[1].ProbeScale = 2.0;
                Allows(dir, "ordinary", ordinary, 64, delegate(MixedCapture m, string n) {
                    return m.AnalogChannelCount == 2 && m.SampleCount == 32 && m.LaneCount == 16
                        && m.Words[23] == 0x8001u && m.Level(15, 23) == 1
                        && Math.Abs(m.Analog[0][3] - 0.1875) < 1e-12
                        && Math.Abs(m.Analog[1][3] - 2.375) < 1e-12;
                }, "ordinary V scaling and 16-lane mixed capture remain usable");
                UnifiedCapture near = Source(1, false); near.Analog[0].ProbeScale = 1.0 + 5e-13;
                for (int i = 0; i < 32; i++) near.Analog[0].Samples[i] = 1e12;
                double expected = 1e12 * near.Analog[0].ProbeScale;
                Allows(dir, "near-unity", near, 16, delegate(MixedCapture m, string n) {
                    return expected != 1e12 && m.Analog[0][0] == expected;
                }, "a near-unity scale is applied, not silently rounded to one");
                UnifiedCapture nearDown = Source(1, false); nearDown.Analog[0].ProbeScale = 1.0 - 5e-13;
                for (int i = 0; i < 32; i++) nearDown.Analog[0].Samples[i] = 1e12;
                double expectedDown = 1e12 * nearDown.Analog[0].ProbeScale;
                Allows(dir, "near-unity-down", nearDown, 16, delegate(MixedCapture m, string n) {
                    return expectedDown != 1e12 && m.Analog[0][0] == expectedDown;
                }, "a near-unity scale below one is applied exactly");
                UnifiedCapture digitalOnly = Source(0, true);
                Allows(dir, "digital-only", digitalOnly, 16, delegate(MixedCapture m, string n) {
                    return m.SampleCount == 16 && m.LaneCount == 16 && m.Level(15, 7) == 1
                        && n.IndexOf("monitor", StringComparison.OrdinalIgnoreCase) >= 0;
                }, "digital-only 16-lane capture still opens with a synthetic monitor");
                UnifiedCapture ignored = Source(5, false);
                ignored.Analog[4].Unit = "A"; ignored.Analog[4].Samples[0] = double.NaN;
                Allows(dir, "undisplayed-fifth", ignored, 16, delegate(MixedCapture m, string n) {
                    return m.AnalogChannelCount == 4 && m.SampleCount == 16;
                }, "unit and sample data in a discarded fifth analog channel are not interpreted");
                for (int polarity = 0; polarity < 2; polarity++)
                {
                    UnifiedCapture big = Source(1, false);
                    double lo = polarity == 0 ? double.MaxValue / 2.0 : -double.MaxValue;
                    double hi = polarity == 0 ? double.MaxValue : -double.MaxValue / 2.0;
                    for (int i = 0; i < 32; i++) big.Analog[0].Samples[i] = i % 2 == 0 ? lo : hi;
                    Refuses(dir, "extreme-midpoint-" + polarity, big, 16, "magnitude",
                        "finite extreme displayed values are refused before overflowing RMS " + polarity);
                }
                UnifiedCapture tiny = Source(1, false);
                for (int i = 0; i < 32; i++) tiny.Analog[0].Samples[i] = i % 2 == 0 ? 0.0 : double.Epsilon;
                Allows(dir, "subnormal-midpoint", tiny, 16, delegate(MixedCapture m, string n) {
                    return m.Level(0, 0) == 0 && m.Level(0, 1) == 1;
                }, "subnormal comparator midpoint does not round the lower level high");
                UnifiedCapture extremes = Source(1, true);
                for (int i = 0; i < 32; i++) extremes.Analog[0].Samples[i] = i % 2 == 0 ? double.MaxValue : -double.MaxValue;
                Refuses(dir, "extreme-interpolation", extremes, 32, "magnitude",
                    "finite mixed extremes are refused before overflowing RMS");
                double safeLimit = 0.5 * Math.Sqrt(double.MaxValue / 16.0);
                UnifiedCapture boundary = Source(1, false);
                for (int i = 0; i < 32; i++) boundary.Analog[0].Samples[i] = i % 2 == 0 ? -safeLimit : safeLimit;
                Allows(dir, "magnitude-boundary", boundary, 16, delegate(MixedCapture m, string n) {
                    MixedCorrelationReport report = MixedCorrelationMath.Analyze(m, 0, 0, true);
                    return !double.IsInfinity(report.AnalogVpp) && !double.IsNaN(report.AnalogVpp)
                        && !double.IsInfinity(report.AnalogVrms) && !double.IsNaN(report.AnalogVrms)
                        && report.AnalogVrms > 0.0 && report.AnalogVpp > 0.0;
                }, "magnitude bound keeps the existing correlation Vpp and RMS finite");
                UnifiedCapture above = Source(1, false);
                for (int i = 0; i < 32; i++) above.Analog[0].Samples[i] = 1.01 * safeLimit;
                Refuses(dir, "magnitude-above", above, 16, "magnitude",
                    "values above the conservative RMS magnitude bound are refused");
                double mixedLimit = 0.5 * Math.Sqrt(double.MaxValue / 32.0);
                UnifiedCapture boundaryMixed = Source(1, true);
                for (int i = 0; i < 32; i++) boundaryMixed.Analog[0].Samples[i] = i % 2 == 0 ? -mixedLimit : mixedLimit;
                Allows(dir, "magnitude-mixed-boundary", boundaryMixed, 32, delegate(MixedCapture m, string n) {
                    MixedCorrelationReport report = MixedCorrelationMath.Analyze(m, 0, 0, true);
                    return m.SampleCount == 32 && !double.IsInfinity(report.AnalogVrms) && !double.IsNaN(report.AnalogVrms);
                }, "magnitude uses the aligned mixed sample count");
                for (int c = 0; c < 4; c++)
                {
                    UnifiedCapture oversized = Source(4, false);
                    oversized.Analog[c].Samples[16] = c % 2 == 0 ? 1e200 : -1e200;
                    Refuses(dir, "magnitude-channel-" + c, oversized, 16, "magnitude",
                        "excessive magnitude in displayed channel " + c + " is refused");
                }
                UnifiedCapture cropped = Source(1, false); cropped.Analog[0].Samples[0] = double.MaxValue;
                Allows(dir, "finite-extreme-outside-crop", cropped, 16, delegate(MixedCapture m, string n) {
                    return m.SampleCount == 16 && m.Analog[0][0] == 2.0;
                }, "a finite unscaled extreme discarded by the crop is not measured");
                object[] badUnits = { null, new Dictionary<string, object> { { "unit", "A" } }, new object[0], true, 1 };
                for (int i = 0; i < badUnits.Length; i++)
                    DescriptorFixture(dir, "bad-unit-" + i, "unit", badUnits[i], false, 0, false, true);
                object[] badScales = { null, new Dictionary<string, object>(), new object[0], "2", "bad", true };
                for (int i = 0; i < badScales.Length; i++)
                    DescriptorFixture(dir, "bad-scale-" + i, "probe_scale", badScales[i], false, 0, false, true);
                for (int c = 0; c < 4; c++)
                {
                    DescriptorFixture(dir, "bad-unit-channel-" + c, "unit", null, false, c, false, true);
                    DescriptorFixture(dir, "bad-scale-channel-" + c, "probe_scale", null, false, c, false, true);
                }
                DescriptorFixture(dir, "v3-bad-unit", "unit", null, false, 1, true, true);
                DescriptorFixture(dir, "v3-bad-scale", "probe_scale", null, false, 1, true, true);
                DescriptorFixture(dir, "missing-unit", "unit", null, true, 0, false, false);
                DescriptorFixture(dir, "missing-scale", "probe_scale", null, true, 0, false, false);
                DescriptorFixture(dir, "v3-missing-scale", "probe_scale", null, true, 0, true, false);
                DescriptorFixture(dir, "fifth-bad-unit", "unit", null, false, 4, false, false);
                DescriptorFixture(dir, "fifth-bad-scale", "probe_scale", null, false, 4, false, false);
                StableScalingInput(1.0 + 5e-13, "near unity");
                StableScalingInput(2.0, "ordinary");
                SyntheticLiveMidpoint(double.MaxValue / 2.0, double.MaxValue, "large positive");
                SyntheticLiveMidpoint(-double.MaxValue, -double.MaxValue / 2.0, "large negative");
                SyntheticLiveMidpoint(0.0, double.Epsilon, "subnormal");
                SyntheticLiveMidpoint(-2.0 * double.Epsilon, -double.Epsilon, "negative adjacent subnormals");
                SyntheticLiveMidpoint(-1.25, 2.75, "ordinary values");
                SyntheticLiveInterpolation(double.MaxValue, -double.MaxValue, "positive to negative");
                SyntheticLiveInterpolation(-double.MaxValue, double.MaxValue, "negative to positive");
                SyntheticLiveInterpolation(4.0, -4.0, "ordinary values");
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
