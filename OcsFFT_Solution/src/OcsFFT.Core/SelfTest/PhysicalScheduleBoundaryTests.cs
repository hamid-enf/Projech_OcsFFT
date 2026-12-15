using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalScheduleBoundaryTests
    {
        private const string Evidence="Authored unrun explicit boundary schedule witness";
        public static void Run()
        {
            NewlineDialects();
            CommentsDoNotSwallowCarriageReturnRows();
            SplitNumbersAreNotConcatenated();
            TimelineFieldGrammar();
            TimelineNumberGrammar();
            TimelineOrdering();
            TimelineSamples();
            TimelineAttribution();
            TimelineExportRoundtrip();
            PulseSamples();
            RampedPulseSamples();
            PulseExportRoundtrip();
            RampedPulseExportIsNotFlattened();
            TimeZeroPulseExportIsNotFlattened();
            SquareEdges();
            SquareTimingRefusals();
            ShiftTimeline();
            ShiftPulse();
            ShiftRefusals();
            ReviewShowsUncompletedSchedule();
            CultureIndependence();
        }
        private static AssemblyDrive Timeline(string text)
        {
            return ProjectPhysicalSchedule.Timeline(text,Evidence);
        }
        private static void NewlineDialects()
        {
            foreach(string newline in new[] {"\n","\r\n","\r"})
            {
                var drive=Timeline("initial,2"+newline+".1,3"+newline+".2,-4"+newline);
                SelfTestHost.Check(drive.Timeline.Initial==2,"schedule lines: all conventional line endings preserve initial value");
                SelfTestHost.Check(drive.Timeline.Edges.Count==2,"schedule lines: all conventional line endings preserve edge inventory");
                SelfTestHost.Check(drive.At(.1)==3&&drive.At(.2)==-4,"schedule lines: CR rows cannot be concatenated into numeric tokens");
                SelfTestHost.Check(drive.Evidence.Reference==Evidence,"schedule lines: line-ending normalization does not change attribution");
            }
        }
        private static void CommentsDoNotSwallowCarriageReturnRows()
        {
            var drive=Timeline("# comment\rinitial,0\r# middle comment\r.1,1\r# tail");
            SelfTestHost.Check(drive.Timeline.Edges.Count==1,"schedule comments: CR ends a comment rather than swallowing next command");
            SelfTestHost.Check(drive.At(.1)==1,"schedule comments: command after CR comment remains active");
            var mixed=Timeline("# header\r\ninitial,0\r.1,1\n.2,2\r\n");
            SelfTestHost.Check(mixed.Timeline.Edges.Count==2,"schedule comments: mixed newline dialects preserve both commands");
            SelfTestHost.Check(mixed.At(.2)==2,"schedule comments: mixed newline parsing retains final boundary");
        }
        private static void SplitNumbersAreNotConcatenated()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,1\r2\n.1,3"),"schedule tokens: embedded CR cannot turn initial 1 and row 2 into 12");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n.1,1\r2"),"schedule tokens: embedded CR cannot turn edge 1 and row 2 into 12");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n.\r1,2"),"schedule tokens: CR cannot join decimal fragments into a time");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n.1,1e\r2"),"schedule tokens: CR cannot join exponent fragments into a value");
        }
        private static void TimelineFieldGrammar()
        {
            foreach(string text in new[] {
                "", "# no data", "initial,0", "0,0\n.1,1", "Initial,0\n.1,1",
                "initial,0,1\n.1,1", "initial,\n.1,1", "initial,0\n.1,",
                "initial,0\n,1", "initial,0\n.1,1,2", "initial,0\n.1=1",
                "initial,0\n\".1\",1", "initial,0\n.1,\"1\"", "initial,0\n.1,1 # inline"
            })
                SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline(text),"schedule fields: malformed initial/edge row is refused: "+text);
            var spaced=Timeline("  initial , 0  \n\n # comment\n .1 , 1 \n");
            SelfTestHost.Check(spaced.At(.1)==1,"schedule fields: surrounding whitespace and whole-line comments are accepted");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Timeline(null,Evidence),"schedule fields: null document refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline(new string(' ',131073)),"schedule fields: text beyond explicit input budget refused");
        }
        private static void TimelineNumberGrammar()
        {
            foreach(string number in new[] {"NaN","Infinity","-Infinity","1e999","-1e999","1_000","1 000","0x10"})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,"+number+"\n.1,1"),"schedule numbers: invalid initial scalar refused: "+number);
                SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n"+number+",1"),"schedule numbers: invalid edge time refused: "+number);
                SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n.1,"+number),"schedule numbers: invalid edge value refused: "+number);
            }
            var exponent=Timeline("initial,-1e1\n1e-1,+2e1");
            SelfTestHost.Check(exponent.At(0)==-10&&exponent.At(.1)==20,"schedule numbers: finite invariant scientific notation is retained");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,10001\n.1,1"),"schedule numbers: initial outside retained drive support refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n.1,-10001"),"schedule numbers: edge outside retained drive support refused");
        }
        private static void TimelineOrdering()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n0,1"),"schedule order: time-zero edge cannot replace explicit initial boundary");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n-.1,1"),"schedule order: negative edge refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n.2,1\n.1,2"),"schedule order: decreasing times are not silently sorted");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n.1,1\n.1,2"),"schedule order: duplicate times do not become last-write-wins");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n.1,1\n.10000000001,2"),"schedule order: subresolution edge separation refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0\n10.0001,1"),"schedule order: edge beyond explicit ten-second support refused");
            var maximum=Timeline("initial,0\n10,1");
            SelfTestHost.Check(maximum.At(10)==1,"schedule order: exact supported terminal clock remains representable");
        }
        private static void TimelineSamples()
        {
            var drive=Timeline("initial,-2\n.1,3\n.2,-4\n.3,5");
            SelfTestHost.Check(drive.At(0)==-2,"schedule sample: initial boundary is explicit");
            SelfTestHost.Check(drive.At(.1-1e-8)==-2,"schedule sample: first edge is not applied early");
            SelfTestHost.Check(drive.At(.1)==3,"schedule sample: first edge is right-continuous");
            SelfTestHost.Check(drive.At(.15)==3,"schedule sample: boundary holds between edges");
            SelfTestHost.Check(drive.At(.2)==-4,"schedule sample: second edge applies at exact declared clock");
            SelfTestHost.Check(drive.At(.3)==5&&drive.At(10)==5,"schedule sample: final boundary holds to support end");
            SelfTestHost.Check(drive.Timeline.MaximumAbsoluteValue==5,"schedule sample: retained amplitude inventory includes all edge values");
        }
        private static void TimelineAttribution()
        {
            foreach(string attribution in new[] {null,""," ",new string('x',1501)})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Timeline("initial,0\n.1,1",attribution),"schedule attribution: missing or oversized human attribution refused");
            string boundary=new string('x',1500);
            var drive=ProjectPhysicalSchedule.Timeline("initial,0\n.1,1",boundary);
            SelfTestHost.Check(drive.Evidence.Reference==boundary,"schedule attribution: exact attribution budget is retained");
            SelfTestHost.Check(drive.Evidence.Source==SourceKind.UserDefined,"schedule attribution: edited timeline is explicitly user-defined");
        }
        private static void TimelineExportRoundtrip()
        {
            var original=Timeline("initial,-2.25\n.001,3.5\n.007,-4.75");
            string exported=ProjectPhysicalSchedule.Export(original);
            var reopened=Timeline(exported);
            SelfTestHost.Check(reopened.Timeline.Initial==original.Timeline.Initial,"schedule export: initial boundary roundtrips exactly");
            SelfTestHost.Check(reopened.Timeline.Edges.Count==original.Timeline.Edges.Count,"schedule export: exact edge count roundtrips");
            for(int i=0;i<original.Timeline.Edges.Count;i++)
            {
                SelfTestHost.Check(reopened.Timeline.Edges[i].Seconds==original.Timeline.Edges[i].Seconds,"schedule export: each clock roundtrips without decimal loss");
                SelfTestHost.Check(reopened.Timeline.Edges[i].ValueAfter==original.Timeline.Edges[i].ValueAfter,"schedule export: each boundary roundtrips without decimal loss");
            }
            SelfTestHost.Check(ProjectPhysicalSchedule.Export(reopened)==exported,"schedule export: repeated serialization is deterministic");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalSchedule.Export(null),"schedule export: null drive refused");
        }
        private static void PulseSamples()
        {
            var pulse=ProjectPhysicalSchedule.Pulse(-2,5,.1,.3,0,Evidence);
            SelfTestHost.Check(pulse.Timeline==null,"pulse: compact prescribed pulse is retained rather than discretized");
            SelfTestHost.Check(pulse.At(0)==-2&&pulse.At(.09)==-2,"pulse: before boundary remains until on clock");
            SelfTestHost.Check(pulse.At(.1)==5&&pulse.At(.2)==5,"pulse: active boundary applies on half-open interval");
            SelfTestHost.Check(pulse.At(.3)==-2&&pulse.At(10)==-2,"pulse: return boundary applies at off clock");
            SelfTestHost.Check(pulse.Evidence.Reference==Evidence,"pulse: attribution preserved");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Pulse(0,1,.2,.1,0,Evidence),"pulse: reverse on/off clocks refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Pulse(0,1,.1,.1,0,Evidence),"pulse: zero-width interval refused");
        }
        private static void RampedPulseSamples()
        {
            var pulse=ProjectPhysicalSchedule.Pulse(0,10,.1,.3,.1,Evidence);
            Close(pulse.At(.1),0,"ramped pulse: rising edge starts at before value");
            Close(pulse.At(.15),5,"ramped pulse: rising midpoint is linear prescribed boundary");
            Close(pulse.At(.2),10,"ramped pulse: rising ramp reaches active value");
            Close(pulse.At(.3),10,"ramped pulse: falling edge starts at active value");
            Close(pulse.At(.35),5,"ramped pulse: falling midpoint is linear prescribed boundary");
            Close(pulse.At(.4),0,"ramped pulse: falling ramp returns to before boundary");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Pulse(0,1,.1,.2,.11,Evidence),"ramped pulse: ramp longer than active interval refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Pulse(0,1,.1,.2,1e-12,Evidence),"ramped pulse: unsupported subresolution ramp refused");
        }
        private static void PulseExportRoundtrip()
        {
            var original=ProjectPhysicalSchedule.Pulse(-2,5,.1,.3,0,Evidence);
            var reopened=Timeline(ProjectPhysicalSchedule.Export(original));
            SelfTestHost.Check(reopened.Timeline.Edges.Count==2,"pulse export: nonzero-on square pulse has two exact explicit edges");
            foreach(double time in new[] {0,.05,.1,.2,.3,.4,10})
                SelfTestHost.Check(reopened.At(time)==original.At(time),"pulse export: zero-ramp nonzero-on timeline preserves declared boundary at "+time);
        }
        private static void RampedPulseExportIsNotFlattened()
        {
            var pulse=ProjectPhysicalSchedule.Pulse(0,1,.1,.3,.01,Evidence);
            string text=ProjectPhysicalSchedule.Export(pulse);
            SelfTestHost.Check(text.Contains("not flattened",StringComparison.Ordinal),"ramped export: template warns about retained pulse/ramp semantics");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline(text),"ramped export: template cannot silently import as staircase approximation");
            SelfTestHost.Check(pulse.RampSeconds==.01,"ramped export: exporting does not alter retained ramp");
        }
        private static void TimeZeroPulseExportIsNotFlattened()
        {
            var pulse=ProjectPhysicalSchedule.Pulse(0,1,0,.3,0,Evidence);
            string text=ProjectPhysicalSchedule.Export(pulse);
            SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline(text),"time-zero pulse export: active initial edge cannot silently become wrong before boundary");
            SelfTestHost.Check(pulse.At(0)==1,"time-zero pulse export: source retains active time-zero boundary");
            SelfTestHost.Check(text.Contains("time-zero",StringComparison.Ordinal),"time-zero pulse export: unsupported template explains the distinction");
        }
        private static void SquareEdges()
        {
            var square=ProjectPhysicalSchedule.Square(-1,2,.1,.02,.03,3,Evidence);
            SelfTestHost.Check(square.Timeline.Edges.Count==6,"square: complete cycles create exactly two explicit edges each");
            SelfTestHost.Check(square.Timeline.Initial==-1,"square: initial external boundary remains explicit");
            for(int cycle=0;cycle<3;cycle++)
            {
                Close(square.Timeline.Edges[cycle*2].Seconds,.1+cycle*.05,"square: cycle starts use declared high+low period");
                Close(square.Timeline.Edges[cycle*2+1].Seconds,.12+cycle*.05,"square: return clock uses declared high duration");
                SelfTestHost.Check(square.Timeline.Edges[cycle*2].ValueAfter==2,"square: rising command retains active boundary");
                SelfTestHost.Check(square.Timeline.Edges[cycle*2+1].ValueAfter==-1,"square: return command retains initial boundary");
            }
            SelfTestHost.Check(square.Evidence.Reference==Evidence,"square: explicit source attribution retained");
        }
        private static void SquareTimingRefusals()
        {
            foreach(int cycles in new[] {0,-1,1025})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Square(0,1,.1,.01,.01,cycles,Evidence),"square: unsupported cycle inventory refused");
            foreach(double bad in new[] {0,-.1,double.NaN,double.PositiveInfinity,1e-12})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Square(0,1,bad,.01,.01,1,Evidence),"square: invalid first edge refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Square(0,1,.1,bad,.01,1,Evidence),"square: invalid high duration refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Square(0,1,.1,.01,bad,1,Evidence),"square: invalid low duration refused");
            }
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Square(0,1,9,2,2,2,Evidence),"square: resulting clocks outside drive support refused");
        }
        private static void ShiftTimeline()
        {
            var source=Timeline("initial,0\n.1,2\n.3,0");
            var shifted=ProjectPhysicalSchedule.Shift(source,.2);
            Close(shifted.Timeline.Edges[0].Seconds,.3,"schedule shift: first edge translated");
            Close(shifted.Timeline.Edges[1].Seconds,.5,"schedule shift: second edge translated");
            SelfTestHost.Check(shifted.Timeline.Initial==source.Timeline.Initial,"schedule shift: initial boundary unchanged");
            SelfTestHost.Check(shifted.Evidence.Reference==source.Evidence.Reference,"schedule shift: original explicit attribution preserved");
            SelfTestHost.Check(source.Timeline.Edges[0].Seconds==.1,"schedule shift: source clocks are immutable");
            SelfTestHost.Check(shifted.At(.2)==0&&shifted.At(.4)==2,"schedule shift: translated boundary sampled on translated clock");
        }
        private static void ShiftPulse()
        {
            var source=ProjectPhysicalSchedule.Pulse(-1,3,.1,.3,.01,Evidence);
            var shifted=ProjectPhysicalSchedule.Shift(source,.2);
            Close(shifted.On,.3,"pulse shift: on clock translated");
            Close(shifted.Off,.5,"pulse shift: off clock translated");
            SelfTestHost.Check(shifted.RampSeconds==source.RampSeconds,"pulse shift: ramp duration is not stretched");
            SelfTestHost.Check(shifted.Before==source.Before&&shifted.During==source.During,"pulse shift: boundary amplitudes retained");
            SelfTestHost.Check(source.On==.1&&source.Off==.3,"pulse shift: source schedule remains unchanged");
        }
        private static void ShiftRefusals()
        {
            var source=Timeline("initial,0\n.1,1");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Shift(null,0),"shift refusal: null boundary refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Shift(source,double.NaN),"shift refusal: nonfinite translation refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Shift(source,-.2),"shift refusal: translated negative edge refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Shift(source,10),"shift refusal: translated edge beyond support refused");
            SelfTestHost.Check(source.Timeline.Edges.Single().Seconds==.1,"shift refusal: failed translation cannot modify source");
        }
        private static void ReviewShowsUncompletedSchedule()
        {
            var timeline=Timeline("initial,0\n.1,1\n.3,0");
            string review=ProjectPhysicalSchedule.Review(timeline,.2,"V");
            SelfTestHost.Check(review.Contains("IN RUN",StringComparison.Ordinal)&&review.Contains("AFTER RUN",StringComparison.Ordinal),"schedule review: clocks beyond run remain explicit rather than truncated");
            SelfTestHost.Check(review.Contains(Evidence,StringComparison.Ordinal),"schedule review: attribution remains visible");
            var pulse=ProjectPhysicalSchedule.Pulse(0,1,.1,.3,.01,Evidence);
            SelfTestHost.Check(ProjectPhysicalSchedule.Review(pulse,.2,"V").Contains("before the prescribed return",StringComparison.Ordinal),"schedule review: incomplete prescribed pulse is not presented as completed");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Review(timeline,0,"V"),"schedule review: invalid run duration refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.Review(timeline,.2," "),"schedule review: unspecified dimensional unit refused");
        }
        private static void CultureIndependence()
        {
            var original=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                var drive=Timeline("initial,0.25\n0.1,1.5");
                SelfTestHost.Check(drive.At(0)==.25&&drive.At(.1)==1.5,"schedule culture: Swedish current culture does not reinterpret decimal points");
                string text=ProjectPhysicalSchedule.Export(drive);
                SelfTestHost.Check(text.Contains("initial,0.25",StringComparison.Ordinal),"schedule culture: export uses invariant decimal grammar");
                SelfTestHost.Check(Timeline(text).At(.1)==1.5,"schedule culture: export remains readable under Swedish current culture");
                SelfTestHost.CheckThrows<ArgumentException>(()=>Timeline("initial,0,25\n.1,1"),"schedule culture: decimal comma cannot masquerade as valid two-field row");
            }
            finally
            {
                CultureInfo.CurrentCulture=original;
            }
        }
        private static void Close(double actual,double expected,string context)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-12,context);
        }
    }
}
