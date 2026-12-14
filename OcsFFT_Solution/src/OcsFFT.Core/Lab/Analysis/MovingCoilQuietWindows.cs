using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilQuietWindow
    {
        public int FirstInterval { get; }
        public int LastInterval { get; }
        public double Start { get; }
        public double End { get; }
        public double InputWork { get; }
        public double AcousticWork { get; }
        public double MaximumPosition { get; }
        public double MaximumVelocity { get; }
        public double MaximumPressure { get; }
        internal MovingCoilQuietWindow(PhysicalAssemblyRun run,string component,int first,int last)
        {
            FirstInterval=first;
            LastInterval=last;
            Start=run.Samples[first-1].Seconds;
            End=run.Samples[last].Seconds;
            double input=0,acoustic=0,x=0,u=0,pressure=0;
            for(int index=first;index<=last;index++)
            {
                var p=new MovingCoilInterval(run,component,index);
                input+=p.TerminalWork;
                acoustic+=p.Reconstructed.AcousticWork;
                x=Math.Max(x,Math.Abs(p.Reconstructed.Position));
                u=Math.Max(u,Math.Abs(p.Reconstructed.Velocity));
                pressure=Math.Max(pressure,Math.Abs(p.Reconstructed.Pressure));
            }
            InputWork=input;
            AcousticWork=acoustic;
            MaximumPosition=x;
            MaximumVelocity=u;
            MaximumPressure=pressure;
        }
    }
    public sealed class MovingCoilQuietWindows
    {
        public IReadOnlyList<MovingCoilQuietWindow> Windows { get; }
        public double PositionTolerance { get; }
        public double VelocityTolerance { get; }
        public double CurrentTolerance { get; }
        public double PressureTolerance { get; }
        public double TemperatureSlopeTolerance { get; }
        public double ObservedDuration => Windows.Sum(p=>p.End-p.Start);
        public MovingCoilQuietWindows(PhysicalAssemblyRun run,string component,double positionTolerance,double velocityTolerance,double currentTolerance,double pressureTolerance,double temperatureSlopeTolerance)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained moving-coil run required.");
            foreach(double value in new[] {positionTolerance,velocityTolerance,currentTolerance,pressureTolerance,temperatureSlopeTolerance})
                if(!double.IsFinite(value)||value<=0) throw new ArgumentException("Explicit positive finite state/thermal-rate tolerances required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.MovingCoil==null) throw new ArgumentException("Independent moving coil required.");
            PositionTolerance=positionTolerance;
            VelocityTolerance=velocityTolerance;
            CurrentTolerance=currentTolerance;
            PressureTolerance=pressureTolerance;
            TemperatureSlopeTolerance=temperatureSlopeTolerance;
            var windows=new List<MovingCoilQuietWindow>();
            int first=-1;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var p=run.Samples[index];
                var old=run.Samples[index-1];
                double dt=p.Seconds-old.Seconds;
                if(!double.IsFinite(dt)||dt<=0) throw new ArgumentException("Strictly increasing retained receipt times required.");
                double t=p.State(run.Layout,part,MovingCoilModel.Temperature),ot=old.State(run.Layout,part,MovingCoilModel.Temperature);
                bool inside=Math.Abs(p.State(run.Layout,part,MovingCoilModel.Position))<=positionTolerance
                    &&Math.Abs(p.State(run.Layout,part,MovingCoilModel.Velocity))<=velocityTolerance
                    &&Math.Abs(p.State(run.Layout,part,MovingCoilModel.Current))<=currentTolerance
                    &&Math.Abs(p.State(run.Layout,part,MovingCoilModel.Pressure))<=pressureTolerance
                    &&Math.Abs((t-ot)/dt)<=temperatureSlopeTolerance;
                if(inside&&first<0) first=index;
                if(!inside&&first>=0)
                {
                    windows.Add(new MovingCoilQuietWindow(run,component,first,index-1));
                    first=-1;
                }
            }
            if(first>=0) windows.Add(new MovingCoilQuietWindow(run,component,first,run.Samples.Count-1));
            Windows=windows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Observed endpoint near-rest windows under EXPLICIT thresholds\n");
            text.AppendLine("|x| <= "+N(PositionTolerance)+" m; |u| <= "+N(VelocityTolerance)+" m/s; |Ibranch| <= "+N(CurrentTolerance)+" A; |pressure| <= "+N(PressureTolerance)+" Pa; |finite-difference dT/dt| <= "+N(TemperatureSlopeTolerance)+" K/s");
            text.AppendLine("Observed qualifying windows "+Windows.Count+"; total right-endpoint interval exposure "+N(ObservedDuration)+" s");
            foreach(var p in Windows) text.AppendLine("["+N(p.Start)+", "+N(p.End)+"] s | terminal input "+N(p.InputWork)+" J | acoustic export "+N(p.AcousticWork)+" J | maxima |x|/|u|/|pressure| "+N(p.MaximumPosition)+" / "+N(p.MaximumVelocity)+" / "+N(p.MaximumPressure));
            text.AppendLine("Every interval is classified by its accepted endpoint; origin of a qualifying interval need not itself satisfy the thresholds. Windows can end at the retained run boundary and are right-censored. These user-selected thresholds are not settling specifications, audibility limits, permanent rest, continuous-time bounds, manufacturer tolerances or automatic test criteria. Future source edges can re-excite the transducer. Coil temperature need not equal ambient simply because its short-window slope is small. No hidden filtering, interpolation, solver replay or silent threshold relaxation occurs.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("first_interval,last_interval,start_s,end_s,terminal_input_J,acoustic_export_J,max_abs_x_m,max_abs_u_mps,max_abs_pressure_Pa\n");
            foreach(var p in Windows) text.AppendLine(string.Join(",",p.FirstInterval,p.LastInterval,N(p.Start),N(p.End),N(p.InputWork),N(p.AcousticWork),N(p.MaximumPosition),N(p.MaximumVelocity),N(p.MaximumPressure)));
            return text.ToString();
        }
    }
}
