using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AssemblyDigitalFrame
    {
        public double Start { get; }
        public int Word { get; }
        public AssemblyDigitalFrame(double start,int command,int data)
        {
            InstrumentedInputs.Range(start,1e-6,9,"SPI frame start");
            if(command!=0x11&&command!=0x20&&command!=0x21) throw new ArgumentException("Only explicitly defined educational SPI commands accepted.");
            if(data<0||data>255||(command!=0x11&&data!=0)) throw new ArgumentException("Invalid educational SPI data byte.");
            Start=start;
            Word=(command<<8)|data;
        }
    }
    public sealed class AssemblyDigitalFrameProgram
    {
        public AssemblyDrive ChipSelect { get; }
        public AssemblyDrive Clock { get; }
        public AssemblyDrive Data { get; }
        public double End { get; }
        public double HalfPeriod { get; }
        public IReadOnlyList<AssemblyDigitalFrame> Frames { get; }
        public AssemblyDigitalFrameProgram(DigitalPotentiometerSpecification specification,double logicVolts,double halfPeriod,IEnumerable<AssemblyDigitalFrame> frames)
        {
            if(specification==null) throw new ArgumentNullException(nameof(specification));
            InstrumentedInputs.Range(logicVolts,specification.MinimumSupplyVolts,specification.MaximumSupplyVolts,"Logic source rail");
            InstrumentedInputs.Range(halfPeriod,Math.Max(1e-7,specification.MinimumClockHalfPeriodSeconds*4),.01,"Protocol scheduling half period");
            var list=frames?.ToArray()??throw new ArgumentNullException(nameof(frames));
            if(list.Length<1||list.Length>24||list.Any(f=>f==null)) throw new ArgumentException("One to twenty-four explicit SPI frames required.");
            var cs=new List<AssemblyDriveEdge>();
            var clock=new List<AssemblyDriveEdge>();
            var data=new List<AssemblyDriveEdge>();
            bool previousData=false;
            double end=0;
            foreach(var frame in list)
            {
                if(frame.Start<=end+halfPeriod*2) throw new ArgumentException("Frames must be ordered with an explicit deselected interframe interval.");
                int command=(frame.Word>>8)&255,code=frame.Word&255;
                if(command==0x11&&code>=specification.Codes) throw new ArgumentException("Program writes a code outside the retained ladder inventory.");
                cs.Add(new AssemblyDriveEdge(frame.Start,0));
                for(int bit=0;bit<16;bit++)
                {
                    bool high=(frame.Word&(1<<(15-bit)))!=0;
                    double setup=frame.Start+(1+bit*2)*halfPeriod;
                    if(high!=previousData)
                    {
                        data.Add(new AssemblyDriveEdge(setup,high?logicVolts:0));
                        previousData=high;
                    }
                    clock.Add(new AssemblyDriveEdge(setup+halfPeriod*.5,logicVolts));
                    clock.Add(new AssemblyDriveEdge(setup+halfPeriod*1.5,0));
                }
                end=frame.Start+34*halfPeriod;
                cs.Add(new AssemblyDriveEdge(end,logicVolts));
            }
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational SPI source edge program. Actual electrical node voltages are sampled at accepted interval starts; no manufacturer protocol compatibility or asynchronous threshold localization claimed");
            ChipSelect=new AssemblyDrive(new AssemblyDriveTimeline(logicVolts,cs,evidence));
            Clock=new AssemblyDrive(new AssemblyDriveTimeline(0,clock,evidence));
            Data=data.Count==0?AssemblyDrive.Constant(0):new AssemblyDrive(new AssemblyDriveTimeline(0,data,evidence));
            End=end;
            HalfPeriod=halfPeriod;
            Frames=Array.AsReadOnly(list);
        }
        public static PhysicalAssemblyDocument Example()
        {
            var a=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.DigitalPotentiometer);
            var program=new AssemblyDigitalFrameProgram(a.DigitalPot,4.9,.00001,new[] {
                new AssemblyDigitalFrame(.0001,0x11,32),
                new AssemblyDigitalFrame(.0007,0x11,224),
                new AssemblyDigitalFrame(.0013,0x20,0),
                new AssemblyDigitalFrame(.0019,0x21,0)
            });
            var b=new AssemblyRecipeBuilder("wired.digital-pot-four-frames");
            b.Node("supply",5).Node("wiper",2.5).Node("cs",4.9).Node("clock").Node("data");
            b.Source("supply-source","supply",5,-.10,.05,.001);
            b.Source("cs-source","cs",0,-.10,.015,.01,program.ChipSelect);
            b.Source("clock-source","clock",0,-.10,-.02,.01,program.Clock);
            b.Source("data-source","data",0,-.10,-.055,.01,program.Data);
            b.Analog("digital-pot",a,0,0,AssemblyRecipeBuilder.Links("A","supply","W","wiper","B","0","VDD","supply","VSS","0","CS","cs","SCLK","clock","SDI","data"));
            b.Primitive("load",AssemblyPrimitive.Resistor,"wiper","0",100000,.06,.025);
            b.Primitive("memory",AssemblyPrimitive.Capacitor,"wiper","0",1e-9,.06,-.025);
            return b.Build(.000001,program.End+.0001);
        }
    }
}
