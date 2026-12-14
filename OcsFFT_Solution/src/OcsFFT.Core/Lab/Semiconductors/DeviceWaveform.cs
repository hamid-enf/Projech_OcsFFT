using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public readonly struct DeviceWavePoint
    {
        public double Seconds { get; }
        public double Volts { get; }
        public DeviceWavePoint(double seconds,double volts)
        {
            DeviceRules.Range(seconds,"waveform time",0,60);
            DeviceRules.Range(volts,"waveform voltage",-2000,2000);
            Seconds=seconds;
            Volts=volts;
        }
    }
    public sealed class DeviceWaveform
    {
        public IReadOnlyList<DeviceWavePoint> Points { get; }
        public DeviceWaveform(IEnumerable<DeviceWavePoint> points)
        {
            var list=points?.ToList()??throw new ArgumentNullException(nameof(points));
            if(list.Count<1||list.Count>256||list[0].Seconds!=0)
                throw new ArgumentException("Waveform requires 1..256 explicitly ordered points beginning at time zero.");
            for(int i=1;i<list.Count;i++)
                if(list[i].Seconds<=list[i-1].Seconds) throw new ArgumentException("Waveform breakpoints must be strictly increasing; use a finite ramp, not coincident steps.");
            Points=list.AsReadOnly();
        }
        public double At(double seconds)
        {
            DeviceRules.Range(seconds,"waveform sample",0,60);
            if(seconds<=Points[0].Seconds) return Points[0].Volts;
            for(int i=1;i<Points.Count;i++)
            {
                var right=Points[i];
                if(seconds>right.Seconds) continue;
                var left=Points[i-1];
                double f=(seconds-left.Seconds)/(right.Seconds-left.Seconds);
                return left.Volts+f*(right.Volts-left.Volts);
            }
            return Points[Points.Count-1].Volts;
        }
        public double? NextBoundary(double after,double end)
        {
            foreach(var point in Points)
                if(point.Seconds>after&&point.Seconds<=end) return point.Seconds;
            return null;
        }
        public static DeviceWaveform Constant(double volts)
        {
            return new DeviceWaveform(new[] {new DeviceWavePoint(0,volts)});
        }
        public static DeviceWaveform Pulse(double low,double high,double on,double rise,double off,double fall)
        {
            DeviceRules.Range(rise,"rise time",1e-12,60);
            DeviceRules.Range(fall,"fall time",1e-12,60);
            if(on<=0||off<=on+rise) throw new ArgumentException("Pulse requires a positive start and a nonzero high plateau.");
            return new DeviceWaveform(new[] {
                new DeviceWavePoint(0,low),new DeviceWavePoint(on,low),new DeviceWavePoint(on+rise,high),
                new DeviceWavePoint(off,high),new DeviceWavePoint(off+fall,low)
            });
        }
        public string Csv()
        {
            var text=new StringBuilder("time_s,volts\n");
            foreach(var point in Points)
                text.Append(point.Seconds.ToString("G17",CultureInfo.InvariantCulture)).Append(',').Append(point.Volts.ToString("G17",CultureInfo.InvariantCulture)).AppendLine();
            return text.ToString();
        }
    }
}
