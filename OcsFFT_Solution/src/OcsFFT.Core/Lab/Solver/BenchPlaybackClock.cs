using System;
using System.Diagnostics;
using System.Threading;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Presentation time is a request, never evidence of solved time.
    /// A playback interval of one microsecond at rate one requests one physical
    /// microsecond per wall second. Integration and rendering use other clocks.</summary>
    public sealed class BenchPlaybackClock
    {
        public double IntervalSeconds { get; }
        public double IntervalsPerWallSecond { get; }
        public double PhysicalSecondsPerWallSecond { get; }
        public BenchPlaybackClock(double intervalSeconds,double intervalsPerWallSecond)
        {
            if(!double.IsFinite(intervalSeconds)||intervalSeconds<=0||!double.IsFinite(intervalsPerWallSecond)||intervalsPerWallSecond<=0)
                throw new ArgumentException("Playback interval and rate must be finite and positive.");
            IntervalSeconds=intervalSeconds; IntervalsPerWallSecond=intervalsPerWallSecond;
            PhysicalSecondsPerWallSecond=intervalSeconds*intervalsPerWallSecond;
            if(!double.IsFinite(PhysicalSecondsPerWallSecond)||PhysicalSecondsPerWallSecond<=0)
                throw new ArgumentException("Playback rate is outside representable physical time.");
        }
        public static string FormatTime(double seconds,double unitSeconds,string unit)
        {
            if(!double.IsFinite(unitSeconds)||unitSeconds<=0) throw new ArgumentException("Invalid time display unit.");
            return (seconds/unitSeconds).ToString("G7",System.Globalization.CultureInfo.InvariantCulture)+" "+unit;
        }
    }
    /// <summary>Bounded worker slice. Performs all intermediate solves, returning
    /// only an accepted state; never fills a display frame with synthetic steps.
    /// Budget is checked between steps, not in the middle of a matrix solve.</summary>
    public static class BenchWorkerSlice
    {
        public static int AdvanceUntil(TransientSession session,double requestedSeconds,double wallBudgetSeconds,CancellationToken cancellation)
        {
            if(session==null) throw new ArgumentNullException(nameof(session));
            if(!double.IsFinite(requestedSeconds)||requestedSeconds<0||!double.IsFinite(wallBudgetSeconds)||wallBudgetSeconds<=0)
                throw new ArgumentException("A finite target and positive worker budget are required.");
            var watch=Stopwatch.StartNew(); int advanced=0;
            while(session.State==SimulationRunState.Running&&!cancellation.IsCancellationRequested)
            {
                double next=session.IsContinuous?session.Time+session.StepSeconds:Math.Min(session.EndSeconds,session.Time+session.StepSeconds);
                if(next>requestedSeconds+session.StepSeconds*1e-9||next<=session.Time) break;
                int count=session.Advance(1,cancellation); advanced+=count;
                if(count==0||watch.Elapsed.TotalSeconds>=wallBudgetSeconds) break;
            }
            return advanced;
        }
    }
}
