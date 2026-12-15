using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class ProjectPhysicalDigitalProgram
    {
        public ComponentInstanceId Target { get; }
        public ComponentInstanceId ChipSelectDriver { get; }
        public ComponentInstanceId ClockDriver { get; }
        public ComponentInstanceId DataDriver { get; }
        public AssemblyDigitalFrameProgram Program { get; }
        public ProjectPhysicalDigitalProgram(ComponentInstanceId target,ComponentInstanceId chipSelect,ComponentInstanceId clock,ComponentInstanceId data,AssemblyDigitalFrameProgram program)
        {
            if(target.IsEmpty||chipSelect.IsEmpty||clock.IsEmpty||data.IsEmpty||program==null) throw new ArgumentException("Actual target and three explicit main-graph source identities required.");
            if(new[] {target,chipSelect,clock,data}.Distinct().Count()!=4) throw new ArgumentException("Serial source identities and target must be independent components.");
            Target=target;
            ChipSelectDriver=chipSelect;
            ClockDriver=clock;
            DataDriver=data;
            Program=program;
        }
        public LabProject Apply(LabProject project)
        {
            var target=project.PhysicalParts.Require(Target).Construction().Analog?.DigitalPot
                ??throw new ArgumentException("Target must retain an independent digital-potentiometer IC, never a manual wiper or a package-only substitute.");
            var intended=new AssemblyDigitalFrameProgram(target,Program.ChipSelect.Before,Program.HalfPeriod,Program.Frames);
            if(Program.End>=project.PhysicalSettings.Duration) throw new ArgumentException("Complete serial program must end before retained run duration.");
            if(project.PhysicalSettings.Step>Program.HalfPeriod*.25) throw new ArgumentException("Digital source program needs retained maximum step at most one quarter half-period. This is an explicit scheduling constraint, not automatic timing alteration.");
            RequireDriver(project,ChipSelectDriver,"CS",intended.ChipSelect);
            RequireDriver(project,ClockDriver,"SCLK",intended.Clock);
            RequireDriver(project,DataDriver,"SDI",intended.Data);
            var next=ProjectPhysicalOperation.SetBoundary(project,ChipSelectDriver,"drive",intended.ChipSelect);
            next=ProjectPhysicalOperation.SetBoundary(next,ClockDriver,"drive",intended.Clock);
            next=ProjectPhysicalOperation.SetBoundary(next,DataDriver,"drive",intended.Data);
            return next;
        }
        private void RequireDriver(LabProject project,ComponentInstanceId id,string targetPin,AssemblyDrive drive)
        {
            var source=project.PhysicalParts.Require(id).Construction();
            if(source.Primitive!=AssemblyPrimitive.VoltageDriver) throw new ArgumentException("Serial controls must be existing explicitly finite-output voltage drivers: "+id);
            var positive=project.Graph.NetOf(PinId.Of(id,"P"));
            var negative=project.Graph.NetOf(PinId.Of(id,"N"));
            var signal=project.Graph.NetOf(PinId.Of(Target,targetPin));
            var vss=project.Graph.NetOf(PinId.Of(Target,"VSS"));
            var vdd=project.Graph.NetOf(PinId.Of(Target,"VDD"));
            if(positive.IsEmpty||negative.IsEmpty||signal.IsEmpty||vss.IsEmpty||vdd.IsEmpty||positive!=signal||negative!=vss)
                throw new ArgumentException("Wire existing driver "+id+" P to target "+targetPin+" and N to target VSS explicitly before programming.");
            if(signal==vss||signal==vdd) throw new ArgumentException("Serial signal is shorted to an actual IC rail; no driver program may override that wiring.");
            if(drive.Timeline!=null&&drive.Timeline.MaximumAbsoluteValue>source.Value.Typ) throw new ArgumentException("Program exceeds retained source voltage support: "+id);
            foreach(string other in new[] {"CS","SCLK","SDI"}.Where(p=>p!=targetPin))
                if(project.Graph.NetOf(PinId.Of(Target,other))==signal) throw new ArgumentException("Two digital input pins share a net; independent serial source schedules would contend.");
        }
        public string Describe(LabProject project)
        {
            var text=new StringBuilder("Actual MAIN digital-pot serial source program\n");
            text.Append("Target IC: ").AppendLine(Target.Value);
            text.Append("CS driver: ").AppendLine(ChipSelectDriver.Value);
            text.Append("SCLK driver: ").AppendLine(ClockDriver.Value);
            text.Append("SDI driver: ").AppendLine(DataDriver.Value);
            text.Append("Half-period: ").Append(Program.HalfPeriod.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" s");
            foreach(var frame in Program.Frames)
                text.Append(frame.Start.ToString("G17",CultureInfo.InvariantCulture)).Append(" s : educational command 0x").Append(((frame.Word>>8)&255).ToString("X2",CultureInfo.InvariantCulture)).Append(" data ").Append(frame.Word&255).AppendLine();
            text.AppendLine("Applying this program only changes three already placed, already wired finite-output source timelines. No hidden sources, ground, load, IC power rail or direct register write are introduced.");
            text.AppendLine("Actual node voltages, finite source impedances and IC supply state decide which edges are accepted. Frames are sampled at accepted interval starts; no asynchronous edge localization or manufacturer SPI compatibility is claimed.");
            var candidate=Apply(project);
            text.Append("Candidate main-document physical parts: ").Append(candidate.PhysicalParts.Count).AppendLine(" (no implicit inventory change)");
            return text.ToString();
        }
        public static IReadOnlyList<AssemblyDigitalFrame> ParseFrames(string text)
        {
            if(text==null||text.Length>16384) throw new ArgumentException("Bounded explicit serial-frame text required.");
            var result=new List<AssemblyDigitalFrame>();
            foreach(string row in text.Replace("\r\n","\n").Replace("\r","\n").Split('\n').Select(r=>r.Trim()).Where(r=>r.Length>0&&!r.StartsWith("#",StringComparison.Ordinal)))
            {
                var fields=row.Split(',').Select(r=>r.Trim()).ToArray();
                if(fields.Length!=3) throw new ArgumentException("Frame row is start_seconds,hex_command,decimal_data.");
                if(!double.TryParse(fields[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double seconds)||!double.IsFinite(seconds)) throw new ArgumentException("Finite explicit frame start required.");
                string command=fields[1].StartsWith("0x",StringComparison.OrdinalIgnoreCase)?fields[1].Substring(2):fields[1];
                if(!int.TryParse(command,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int cmd)||!int.TryParse(fields[2],NumberStyles.Integer,CultureInfo.InvariantCulture,out int data)) throw new ArgumentException("Explicit hexadecimal command and decimal data required.");
                result.Add(new AssemblyDigitalFrame(seconds,cmd,data));
            }
            if(result.Count<1||result.Count>24) throw new ArgumentException("One to 24 educational serial frames required.");
            return result.AsReadOnly();
        }
        public static ProjectPhysicalDigitalProgram Create(LabProject project,ComponentInstanceId target,ComponentInstanceId chipSelect,ComponentInstanceId clock,ComponentInstanceId data,double volts,double halfPeriod,string frames)
        {
            var spec=project.PhysicalParts.Require(target).Construction().Analog?.DigitalPot??throw new ArgumentException("Actual retained digital IC target required.");
            var program=new AssemblyDigitalFrameProgram(spec,volts,halfPeriod,ParseFrames(frames));
            return new ProjectPhysicalDigitalProgram(target,chipSelect,clock,data,program);
        }
    }
}
