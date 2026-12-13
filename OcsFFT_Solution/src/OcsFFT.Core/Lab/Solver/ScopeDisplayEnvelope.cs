using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Rendering-only, time-bucketed first/min/max/last envelope.
    /// Output consists exclusively of original samples in chronological order.
    /// It is NOT a lower-rate acquisition and must never feed measurements,
    /// triggering, FFT, persistence or receiver filtering.</summary>
    public static class ScopeDisplayEnvelope
    {
        public static bool Reduce(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,int maximumPoints,out double[] displayTime,out double[] displayVoltage)
        {
            if(time.Length!=voltage.Length||time.Length<2||maximumPoints<6)
                throw new ArgumentException("Envelope needs matching records, at least two samples and a six-point display budget.");
            for(int i=0;i<time.Length;i++)
                if(!double.IsFinite(time[i])||!double.IsFinite(voltage[i])||(i>0&&time[i]<=time[i-1]))
                    throw new ArgumentException("Envelope samples must be finite and strictly increasing in physical time.");
            if(time.Length<=maximumPoints)
            { displayTime=time.ToArray(); displayVoltage=voltage.ToArray(); return false; }
            int buckets=(maximumPoints-2)/4;
            double start=time[0],span=time[time.Length-1]-start;
            if(!double.IsFinite(span)||span<=0) throw new ArgumentException("Envelope time span is not representable.");
            var indices=new List<int>(maximumPoints) {0};
            int first=1;
            while(first<time.Length-1)
            {
                int bin=Math.Min(buckets-1,(int)Math.Floor((time[first]-start)/span*buckets));
                int last=first,minimum=first,maximum=first;
                while(last+1<time.Length-1)
                {
                    int nextBin=Math.Min(buckets-1,(int)Math.Floor((time[last+1]-start)/span*buckets));
                    if(nextBin!=bin) break;
                    last++;
                    if(voltage[last]<voltage[minimum]) minimum=last;
                    if(voltage[last]>voltage[maximum]) maximum=last;
                }
                var selected=new[]{first,minimum,maximum,last}; Array.Sort(selected);
                foreach(int index in selected) if(indices[indices.Count-1]!=index) indices.Add(index);
                first=last+1;
            }
            if(indices[indices.Count-1]!=time.Length-1) indices.Add(time.Length-1);
            displayTime=new double[indices.Count]; displayVoltage=new double[indices.Count];
            for(int i=0;i<indices.Count;i++) { displayTime[i]=time[indices[i]]; displayVoltage[i]=voltage[indices[i]]; }
            return true;
        }
    }
}
