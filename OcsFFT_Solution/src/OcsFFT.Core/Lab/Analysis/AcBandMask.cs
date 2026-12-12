using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcBandLimit
    {
        public double FrequencyHz { get; }
        public double MinimumVolts { get; }
        public double MaximumVolts { get; }
        public AcBandLimit(double frequency,double minimum,double maximum)
        {
            if(!double.IsFinite(frequency)||frequency<=0||!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum<0||maximum<minimum)
                throw new ArgumentException("Band limits need positive finite frequency and finite 0 <= minimum <= maximum in volts.");
            FrequencyHz=frequency;
            MinimumVolts=minimum;
            MaximumVolts=maximum;
        }
    }
    public sealed class AcBandMask
    {
        public string Description { get; }
        public IReadOnlyList<AcBandLimit> Knots { get; }
        public AcBandMask(string description,IList<AcBandLimit> knots)
        {
            if(string.IsNullOrWhiteSpace(description)||description.Length>512||knots==null||knots.Count<2||knots.Count>128)
                throw new ArgumentException("A named band mask requires 2..128 ordered knots.");
            var snapshot=new List<AcBandLimit>();
            double previous=0;
            foreach(var knot in knots)
            {
                if(knot==null||knot.FrequencyHz<=previous)
                    throw new ArgumentException("Band-mask knots must be nonnull and strictly increasing; no implicit sorting or extrapolation.");
                snapshot.Add(knot);
                previous=knot.FrequencyHz;
            }
            Description=description;
            Knots=snapshot.AsReadOnly();
        }
        public AcBandLimit At(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<Knots[0].FrequencyHz||frequency>Knots[Knots.Count-1].FrequencyHz)
                throw new ArgumentException("Frequency outside band-mask coverage; extrapolation refused.");
            for(int i=0;i<Knots.Count;i++)
            {
                var right=Knots[i];
                if(frequency==right.FrequencyHz)
                    return right;
                if(frequency<right.FrequencyHz)
                {
                    var left=Knots[i-1];
                    double t=(frequency-left.FrequencyHz)/(right.FrequencyHz-left.FrequencyHz);
                    return new AcBandLimit(frequency,(1-t)*left.MinimumVolts+t*right.MinimumVolts,
                        (1-t)*left.MaximumVolts+t*right.MaximumVolts);
                }
            }
            throw new ArgumentException("Band-mask interval not found.");
        }
        public static IReadOnlyList<double> Grid(double start,double stop,int points,AcBandMask mask=null)
        {
            if(!double.IsFinite(start)||!double.IsFinite(stop)||start<=0||stop<=start||points<3||points>513)
                throw new ArgumentException("Band campaign requires finite 0 < start < stop and 3..513 logarithmic points.");
            if(mask!=null)
            {
                mask.At(start);
                mask.At(stop);
            }
            var frequencies=new SortedSet<double>();
            double a=Math.Log(start),b=Math.Log(stop);
            for(int i=0;i<points;i++)
            {
                double f=i==0?start:i==points-1?stop:Math.Exp(a+(b-a)*i/(points-1));
                if(!double.IsFinite(f)||f<start||f>stop)
                    throw new ArgumentException("Frequency grid exceeds finite numeric support.");
                frequencies.Add(f);
            }
            if(frequencies.Count!=points)
                throw new ArgumentException("Requested frequency points are not numerically distinct at this scale.");
            if(mask!=null)
                foreach(var knot in mask.Knots)
                    if(knot.FrequencyHz>start&&knot.FrequencyHz<stop)
                        frequencies.Add(knot.FrequencyHz);
            if(frequencies.Count>641)
                throw new ArgumentException("Merged band grid exceeds 641 frequencies.");
            return new List<double>(frequencies).AsReadOnly();
        }
    }
}
