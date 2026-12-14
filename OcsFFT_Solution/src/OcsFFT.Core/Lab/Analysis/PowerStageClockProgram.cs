using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageClockProgram
    {
        public AssemblyDrive PhaseA { get; }
        public AssemblyDrive PhaseB { get; }
        public double Period { get; }
        public double Duration { get; }
        public double PhaseAOnSeconds { get; }
        public double PhaseBOnSeconds { get; }
        public double TotalDeadSeconds { get; }
        public PowerStageClockProgram(SwitchedPowerStageDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var a=new List<AssemblyDriveEdge>();
            var b=new List<AssemblyDriveEdge>();
            double period=design.Period,dead=design.V("deadSeconds"),duty=design.V("duty");
            double high=design.V("logicVolts")*.9;
            for(int cycle=0;cycle<(int)design.V("cycles");cycle++)
            {
                double start=cycle*period;
                a.Add(new AssemblyDriveEdge(start+dead,high));
                a.Add(new AssemblyDriveEdge(start+duty*period-dead,0));
                b.Add(new AssemblyDriveEdge(start+duty*period+dead,high));
                b.Add(new AssemblyDriveEdge(start+period-dead,0));
                b.Add(new AssemblyDriveEdge(start+period,0));
            }
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit external nonoverlapping two-phase source program; neither a hidden oscillator nor commercial controller timing qualification");
            PhaseA=new AssemblyDrive(new AssemblyDriveTimeline(0,a,evidence));
            PhaseB=new AssemblyDrive(new AssemblyDriveTimeline(0,b,evidence));
            Period=period;
            Duration=design.Duration;
            PhaseAOnSeconds=design.V("cycles")*(duty*period-2*dead);
            PhaseBOnSeconds=design.V("cycles")*((1-duty)*period-2*dead);
            TotalDeadSeconds=Duration-PhaseAOnSeconds-PhaseBOnSeconds;
        }
        public void AddTo(AssemblyRecipeBuilder builder,SwitchedPowerStageDesign design)
        {
            builder.Node("phase-a",0).Node("phase-b",0);
            builder.Source("phase-a-driver","phase-a",0,-.13,-.045,design.V("clockSourceOhms"),PhaseA);
            builder.Source("phase-b-driver","phase-b",0,-.13,-.075,design.V("clockSourceOhms"),PhaseB);
        }
        public bool HasSourceOverlap()
        {
            var times=PhaseA.Timeline.Edges.Select(e=>e.Seconds).Concat(PhaseB.Timeline.Edges.Select(e=>e.Seconds)).Distinct().OrderBy(t=>t).ToArray();
            foreach(double time in times) if(PhaseA.At(time)>0&&PhaseB.At(time)>0) return true;
            return false;
        }
    }
}
