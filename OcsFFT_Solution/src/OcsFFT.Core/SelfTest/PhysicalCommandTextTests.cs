using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalCommandTextTests
    {
        public static void Run()
        {
            NewlineDialects();
            CommentsAndWhitespace();
            EmptyRetainsRestState();
            RowFieldCount();
            EnumIdentity();
            IntegerGrammar();
            TimeGrammar();
            CommandIdentity();
            CommandSpecificFields();
            FieldMagnitude();
            CommandInventoryBudget();
            CommandTextBudget();
            ParserDoesNotSort();
            ExportRoundtrip();
            CultureIndependentNumbers();
            DeferredFrameParserNewlineCompatibility();
        }
        private static void DeferredFrameParserNewlineCompatibility()
        {
            foreach(string newline in new[] {"\n","\r\n","\r"})
            {
                string text="# Compatibility only; no digital simulation"+newline+".001,11,127"+newline+".002,20,0";
                var frames=ProjectPhysicalDigitalProgram.ParseFrames(text);
                SelfTestHost.Check(frames.Count==2,"deferred frame compatibility: shared newline fix retains both historical educational frames");
                SelfTestHost.Check(frames[0].Start==.001&&frames[0].Word==0x117F,"deferred frame compatibility: command/data radix and first clock unchanged");
                SelfTestHost.Check(frames[1].Start==.002&&frames[1].Word==0x2000,"deferred frame compatibility: second command remains a distinct frame");
            }
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalDigitalProgram.ParseFrames(".001,11,1\r27"),"deferred frame compatibility: CR cannot join data fragments into a different accepted byte");
            var prefixed=ProjectPhysicalDigitalProgram.ParseFrames(".001,0x11,255").Single();
            SelfTestHost.Check(prefixed.Word==0x11FF,"deferred frame compatibility: existing prefixed hexadecimal command format retained");
        }
        private static void NewlineDialects()
        {
            foreach(string newline in new[] {"\n","\r\n","\r"})
            {
                string text="press,.1,Press,0,all,0"+newline+"release,.2,Release,0,all,0";
                var commands=ProjectPhysicalSchedule.SwitchCommands(text);
                SelfTestHost.Check(commands.Count==2,"switch text lines: every conventional newline retains both commands");
                SelfTestHost.Check(commands[0].Id=="press"&&commands[0].Kind==SwitchCommandKind.Press,"switch text lines: first command identity and action retained");
                SelfTestHost.Check(commands[1].Id=="release"&&commands[1].Kind==SwitchCommandKind.Release,"switch text lines: second command identity and action retained");
                SelfTestHost.Check(commands[0].Seconds==.1&&commands[1].Seconds==.2,"switch text lines: clocks do not concatenate across CR");
            }
        }
        private static void CommentsAndWhitespace()
        {
            var commands=ProjectPhysicalSchedule.SwitchCommands("# header\r  choose , .1 , Select , 1 , 0 , 0 \r# tail");
            SelfTestHost.Check(commands.Count==1,"switch text comments: CR comment does not swallow following command");
            var command=commands.Single();
            SelfTestHost.Check(command.Id=="choose"&&command.Position==1&&command.Pole==0,"switch text whitespace: trimmed field grammar preserves explicit position/pole");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("press,.1,Press,0,all,0 # inline"),"switch text comments: inline text cannot silently change numeric interpretation");
        }
        private static void EmptyRetainsRestState()
        {
            foreach(string text in new[] {""," ","# no external action\n","# first\r# second"})
                SelfTestHost.Check(ProjectPhysicalSchedule.SwitchCommands(text).Count==0,"switch text rest: empty/comment-only input explicitly retains rest state");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands(null),"switch text rest: null is not an explicit empty schedule");
        }
        private static void RowFieldCount()
        {
            foreach(string text in new[] {
                "press,.1,Press,0,all", "press,.1,Press,0,all,0,extra", ",.1,Press,0,all,0",
                "press,,Press,0,all,0", "press,.1,,0,all,0", "press,.1,Press,,all,0",
                "press,.1,Press,0,,0", "press,.1,Press,0,all,", "press;.1;Press;0;all;0"
            })
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands(text),"switch text fields: exactly six nonempty unquoted fields required");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("press,.1,Press,0,all,1\r2"),"switch text fields: CR cannot concatenate scalar fragments into valid field");
        }
        private static void EnumIdentity()
        {
            foreach(string kind in new[] {"press","PRESS","unknown","999","-1"})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,"+kind+",0,all,0"),"switch text kind: unknown or differently-cased command kind refused");
            var reset=ProjectPhysicalSchedule.SwitchCommands("reset,.1,Reset,0,all,0").Single();
            SelfTestHost.Check(reset.Kind==SwitchCommandKind.Reset,"switch text kind: exact existing reset command remains representable");
        }
        private static void IntegerGrammar()
        {
            foreach(string value in new[] {"1.0","1e0","NaN","2147483648","-2147483649"})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,Select,"+value+",all,0"),"switch text integer: position must be explicit supported integer");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,Select,0,"+value+",0"),"switch text integer: pole must be explicit integer or lowercase all");
            }
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,Select,0,ALL,0"),"switch text integer: all-poles token is exact rather than inferred");
            var command=ProjectPhysicalSchedule.SwitchCommands("id,.1,Select,15,7,0").Single();
            SelfTestHost.Check(command.Position==15&&command.Pole==7,"switch text integer: declared broad parser position/pole support endpoints retained");
        }
        private static void TimeGrammar()
        {
            foreach(string value in new[] {"0","-.1","NaN","Infinity","1e999","1000001"})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,"+value+",Press,0,all,0"),"switch text clock: unsupported mechanical command time refused");
            var command=ProjectPhysicalSchedule.SwitchCommands("id,1e-3,Press,0,all,0").Single();
            SelfTestHost.Check(command.Seconds==.001,"switch text clock: finite invariant scientific notation retained");
        }
        private static void CommandIdentity()
        {
            foreach(string id in new[] {"bad id","bad/id","bad\"id"})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands(id+",.1,Press,0,all,0"),"switch text identity: ambiguous mechanical command identifier refused");
            var command=ProjectPhysicalSchedule.SwitchCommands("authored.command-1,.1,Press,0,all,0").Single();
            SelfTestHost.Check(command.Id=="authored.command-1","switch text identity: explicit stable mechanical command identifier retained");
        }
        private static void CommandSpecificFields()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,Press,1,all,0"),"switch text semantics: Press cannot carry selector position");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,Release,0,0,0"),"switch text semantics: Release cannot carry explicit selector pole");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,Select,0,all,.1"),"switch text semantics: Select cannot carry magnetic boundary");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,MagneticField,1,all,.1"),"switch text semantics: magnetic field command cannot carry selector position");
            var magnetic=ProjectPhysicalSchedule.SwitchCommands("id,.1,MagneticField,0,all,-.2").Single();
            SelfTestHost.Check(magnetic.FieldTesla==-.2&&magnetic.Kind==SwitchCommandKind.MagneticField,"switch text semantics: signed explicit magnetic boundary remains distinct action");
        }
        private static void FieldMagnitude()
        {
            foreach(string value in new[] {"NaN","Infinity","-Infinity","10.01","-10.01"})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,.1,MagneticField,0,all,"+value),"switch text field: nonfinite or unsupported field magnitude refused");
            foreach(string value in new[] {"-10","10"})
                SelfTestHost.Check(Math.Abs(ProjectPhysicalSchedule.SwitchCommands("id,.1,MagneticField,0,all,"+value).Single().FieldTesla)==10,"switch text field: exact supported signed endpoints retained");
        }
        private static void CommandInventoryBudget()
        {
            string exact=string.Join("\n",Enumerable.Range(0,256).Select(i=>"cmd"+i+","+(i+1).ToString(CultureInfo.InvariantCulture)+",Press,0,all,0"));
            var commands=ProjectPhysicalSchedule.SwitchCommands(exact);
            SelfTestHost.Check(commands.Count==256,"switch text budget: exact explicit mechanical command count accepted");
            SelfTestHost.Check(commands[255].Id=="cmd255","switch text budget: last allowed command retained");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands(exact+"\nexcess,257,Press,0,all,0"),"switch text budget: first excess command refused");
        }
        private static void CommandTextBudget()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands(new string(' ',131073)),"switch text budget: oversized plain text refused before parsing");
            string comments="#"+new string('x',131071);
            SelfTestHost.Check(ProjectPhysicalSchedule.SwitchCommands(comments).Count==0,"switch text budget: exact text-size boundary retains valid whole-line comment semantics");
        }
        private static void ParserDoesNotSort()
        {
            var commands=ProjectPhysicalSchedule.SwitchCommands("later,.2,Select,1,all,0\nearlier,.1,Select,0,all,0");
            SelfTestHost.Check(commands[0].Seconds==.2&&commands[1].Seconds==.1,"switch parser authority: textual order retained rather than silently repaired");
            var construction=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.ContactSwitch).Switch;
            SelfTestHost.CheckThrows<ArgumentException>(()=>new SwitchActuationPlan(construction.Assembly.Electrical,construction.Assembly.Bounce,commands),"switch plan authority: complete plan refuses unordered commands before adoption");
        }
        private static void ExportRoundtrip()
        {
            var document=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.ContactSwitch).Switch;
            string text=ProjectPhysicalSchedule.ExportCommands(document.Plan);
            var commands=ProjectPhysicalSchedule.SwitchCommands(text);
            SelfTestHost.Check(commands.Count==document.Plan.Commands.Count,"switch export: complete retained command inventory roundtrips");
            for(int i=0;i<commands.Count;i++)
            {
                var a=commands[i];
                var b=document.Plan.Commands[i];
                SelfTestHost.Check(a.Id==b.Id&&a.Kind==b.Kind,"switch export: exact command identity and action retained");
                SelfTestHost.Check(a.Seconds==b.Seconds&&a.Position==b.Position&&a.Pole==b.Pole&&a.FieldTesla==b.FieldTesla,"switch export: all prescribed command fields roundtrip exactly");
            }
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalSchedule.ExportCommands(null),"switch export: missing complete plan refused");
        }
        private static void CultureIndependentNumbers()
        {
            var original=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                var command=ProjectPhysicalSchedule.SwitchCommands("id,0.125,MagneticField,0,all,0.25").Single();
                SelfTestHost.Check(command.Seconds==.125&&command.FieldTesla==.25,"switch culture: invariant decimal grammar independent of Swedish current culture");
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalSchedule.SwitchCommands("id,0,125,MagneticField,0,all,0,25"),"switch culture: decimal comma cannot change six-field schedule grammar");
            }
            finally
            {
                CultureInfo.CurrentCulture=original;
            }
        }
    }
}
