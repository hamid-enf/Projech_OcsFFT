using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Can;
namespace Enf.OcsFFT.Core
{
    internal static class CanMultiplexTests
    {
        private static string Field(string head, string bits, string conversion = "(1,0)")
        {
            return " SG_ " + head + " : " + bits + " " + conversion + " [0|255] \"\" E\n";
        }
        private static bool Has(List<CanDecodedSignal> rows, string name, long raw)
        {
            foreach (CanDecodedSignal row in rows)
                if (row.SignalName == name && row.RawValue == raw) return true;
            return false;
        }
        private static bool Refuses(string text, int line, string reason)
        {
            try { CanDatabase.Parse(text); return false; }
            catch (ArgumentException ex) { return ex.Message.Contains("line " + line) && ex.Message.Contains(reason); }
        }
        public static void Run()
        {
            SelfTestHost.Section("CAN/DBC standard single-selector multiplexing");
            string prefix = "BO_ 16 Choice: 3 E\n";
            string common = Field("Common", "16|8@1+");
            string selector = Field("Mode M", "0|4@1+");
            string fixture = prefix + Field("First m1", "8|8@1+")
                + Field("Second m2", "8|8@1+") + Field("AlsoFirst m1", "8|8@1+")
                + common + selector + "VAL_ 16 First 42 \"forty-two\" ;\n";
            CanDatabase db = CanDatabase.Parse(fixture);
            List<CanDecodedSignal> one = CanDecoder.DecodeFrame(db, 16, new byte[] { 1, 42, 77 });
            List<CanDecodedSignal> two = CanDecoder.DecodeFrame(db, 16, new byte[] { 2, 42, 77 });
            List<CanDecodedSignal> unknown = CanDecoder.DecodeFrame(db, 16, new byte[] { 3, 42, 77 });
            SelfTestHost.Check(one.Count == 4 && Has(one, "First", 42) && Has(one, "AlsoFirst", 42)
                && Has(one, "Common", 77) && Has(one, "Mode", 1) && !Has(one, "Second", 42),
                "dbc mux: selector declared after its variants enables every m1 and all common signals");
            SelfTestHost.Check(two.Count == 3 && Has(two, "Second", 42) && !Has(two, "First", 42)
                && Has(two, "Common", 77) && Has(two, "Mode", 2),
                "dbc mux: changing the selector enables only the matching m2 branch");
            SelfTestHost.Check(unknown.Count == 2 && Has(unknown, "Common", 77) && Has(unknown, "Mode", 3),
                "dbc mux: an undefined selector value yields only common and selector rows");
            string label = null; foreach (CanDecodedSignal row in one) if (row.SignalName == "First") label = row.Label;
            SelfTestHost.Check(label == "forty-two", "dbc mux: active values retain their VAL_ labels");
            var frames = new List<CanLogFrame>
            {
                new CanLogFrame { Id = 16, TimeSeconds = 0, Data = new byte[] { 1, 42, 77 } },
                new CanLogFrame { Id = 16, TimeSeconds = 1, Data = new byte[] { 2, 42, 77 } }
            };
            var capture = CanEventBridge.Build(db, frames);
            string oneLabel = capture.Events[0].Label, twoLabel = capture.Events[1].Label;
            SelfTestHost.Check(capture.Events.Count == 2 && capture.Events[0].Kind == "decode"
                && oneLabel.Contains("First = 42 [forty-two]") && !oneLabel.Contains("Second =")
                && twoLabel.Contains("Second = 42") && !twoLabel.Contains("First ="),
                "dbc mux: CAN event bridge reports only each frame's active branch");

            string motor = prefix + Field("Branch m2", "15|16@0-", "(0.5,-5)")
                + Field("Mode M", "7|4@0-");
            List<CanDecodedSignal> be = CanDecoder.DecodeFrame(CanDatabase.Parse(motor), 16,
                new byte[] { 0x20, 0xff, 0xfe });
            bool scaled = false; foreach (CanDecodedSignal row in be)
                if (row.SignalName == "Branch") scaled = row.RawValue == -2 && row.PhysicalValue == -6;
            SelfTestHost.Check(be.Count == 2 && Has(be, "Mode", 2) && scaled,
                "dbc mux: Motorola signed selector and signal decode, and active signal scaling is preserved");
            List<CanDecodedSignal> neg = CanDecoder.DecodeFrame(CanDatabase.Parse(motor), 16,
                new byte[] { 0xf0, 0xff, 0xfe });
            SelfTestHost.Check(neg.Count == 1 && Has(neg, "Mode", -1),
                "dbc mux: a negative signed selector cannot match unsigned mN identifiers");

            string wide = "BO_ 19 Wide: 8 E\n" + Field("Selector M", "0|4@1+")
                + Field("Small m1", "8|8@1+") + Field("Wide m2", "0|64@1+");
            byte[] payload = new byte[] { 0xf1, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff };
            List<CanDecodedSignal> safe = CanDecoder.DecodeFrame(CanDatabase.Parse(wide), 19, payload);
            SelfTestHost.Check(safe.Count == 2 && Has(safe, "Small", 255),
                "dbc mux: inactive wide branch is not decoded and cannot overflow");
            payload[0] = 0xf2;
            bool activeOverflow = false;
            try { CanDecoder.DecodeFrame(CanDatabase.Parse(wide), 19, payload); }
            catch (ArgumentException e) { activeOverflow = e.Message.Contains("beyond Int64.MaxValue"); }
            SelfTestHost.Check(activeOverflow, "dbc mux: active unsigned overflow remains an explicit error");

            SelfTestHost.Check(Refuses(prefix + Field("Alone m1", "8|8@1+"), 2, "no selector"),
                "dbc mux: an mN branch without M is rejected at its definition line");
            SelfTestHost.Check(Refuses(prefix + selector + Field("Other M", "8|4@1+"), 3, "multiple multiplex"),
                "dbc mux: multiple selectors require unsupported extended multiplexing");
            SelfTestHost.Check(Refuses(prefix + selector + Field("Out m16", "8|8@1+"), 3, "cannot be represented"),
                "dbc mux: mN outside the selector's representable raw range is rejected");
            SelfTestHost.Check(Refuses(prefix + Field("Mode M", "0|4@1+", "(2,0)"), 2, "scale 1"),
                "dbc mux: non-unity selector scaling is refused until its semantics are supported");
            SelfTestHost.Check(Refuses(prefix + selector + Field("Nested m1M", "8|8@1+"), 3, "unsupported multiplex"),
                "dbc mux: mNM/nested multiplexing is never mistaken for simple mN");
            SelfTestHost.Check(Refuses(prefix + selector + Field("TooWide m9223372036854775808", "8|8@1+"), 3, "Int64 range"),
                "dbc mux: branch identifiers above Int64 range are rejected, never aliased to zero");
            SelfTestHost.Check(Refuses(prefix + selector + Field("Bad m-1", "8|8@1+"), 3, "unsupported multiplex"),
                "dbc mux: negative and malformed mN identifiers are rejected");
            SelfTestHost.Check(Refuses(prefix + selector + Field("Twin m1", "8|8@1+")
                    + Field("Twin m2", "8|8@1+"), 4, "duplicate signal name"),
                "dbc mux: duplicate names across branches are rejected before VAL_ can alias");
            string valueType = prefix + selector + "SIG_VALTYPE_ 16 Mode : 1;\n";
            SelfTestHost.Check(Refuses(valueType, 3, "SIG_VALTYPE_"),
                "dbc: actual extended value-type statements are refused rather than ignored");
            SelfTestHost.Check(CanDatabase.Parse("NS_ :\n SIG_VALTYPE_\n" + prefix + selector).MessageCount == 1,
                "dbc: namespace declaration SIG_VALTYPE_ alone remains accepted");
            string tabbed = "BO_\t17 T: 2 E\n SG_\tMode M : 0|4@1+ (1,0) [0|15] \"\" E\n"
                + " SG_\tValue m1 : 8|8@1+ (1,0) [0|255] \"\" E\nVAL_\t17 Value 42 \"answer\" ;\n";
            List<CanDecodedSignal> tabRows = CanDecoder.DecodeFrame(CanDatabase.Parse(tabbed), 17, new byte[] { 1, 42 });
            string tabLabel = null; foreach (CanDecodedSignal row in tabRows) if (row.SignalName == "Value") tabLabel = row.Label;
            SelfTestHost.Check(tabRows.Count == 2 && tabLabel == "answer",
                "dbc mux: tab whitespace after BO_, SG_ and VAL_ is accepted");
            var manual = new CanMessage { Name = "manual", Length = 1 };
            manual.Signals.Add(new CanSignal { Name = "orphan", StartBit = 0, BitLength = 1,
                IsIntel = true, MultiplexRole = CanMultiplexRole.Variant, MultiplexValue = 0 });
            bool manualRefused = false;
            try { CanDecoder.Decode(manual, new byte[] { 0 }); }
            catch (ArgumentException e) { manualRefused = e.Message.Contains("no selector"); }
            SelfTestHost.Check(manualRefused,
                "dbc mux: manually constructed invalid messages are validated at the decoder boundary");
        }
    }
}
