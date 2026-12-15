using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class AssemblyDriveEdge
    {
        public double Seconds { get; }
        public double ValueAfter { get; }
        public AssemblyDriveEdge(double seconds,double valueAfter)
        {
            InstrumentedInputs.Range(seconds,1e-10,10,"Explicit scheduled source edge time");
            InstrumentedInputs.Range(valueAfter,-10000,10000,"Explicit scheduled source value");
            Seconds=seconds;
            ValueAfter=valueAfter;
        }
    }
    public sealed class AssemblyDriveTimeline
    {
        public double Initial { get; }
        public IReadOnlyList<AssemblyDriveEdge> Edges { get; }
        public Provenance Evidence { get; }
        public AssemblyDriveTimeline(double initial,IEnumerable<AssemblyDriveEdge> edges,Provenance evidence)
        {
            InstrumentedInputs.Range(initial,-10000,10000,"Explicit timeline initial value");
            if(string.IsNullOrWhiteSpace(evidence?.Reference)) throw new ArgumentException("Attributed source timeline required.");
            if(edges==null) throw new ArgumentNullException(nameof(edges));
            var list=new List<AssemblyDriveEdge>();
            foreach(var edge in edges)
            {
                if(list.Count==2048) throw new ArgumentException("One to 2048 explicit source edges required.");
                if(edge==null) throw new ArgumentException("Explicit source edges cannot contain null records.");
                list.Add(edge);
            }
            if(list.Count==0) throw new ArgumentException("One to 2048 explicit source edges required.");
            double prior=0;
            foreach(var edge in list)
            {
                if(edge.Seconds-prior<1e-10) throw new ArgumentException("Timeline edges must strictly increase by at least the supported time resolution.");
                prior=edge.Seconds;
            }
            Initial=initial;
            Edges=Array.AsReadOnly(list.ToArray());
            Evidence=evidence;
        }
        public double At(double seconds)
        {
            InstrumentedInputs.Range(seconds,0,10,"Timeline sample time");
            int low=0,high=Edges.Count;
            while(low<high)
            {
                int middle=low+(high-low)/2;
                if(Edges[middle].Seconds<=seconds) low=middle+1;
                else high=middle;
            }
            return low==0?Initial:Edges[low-1].ValueAfter;
        }
        public double MaximumAbsoluteValue => Math.Max(Math.Abs(Initial),Edges.Max(e=>Math.Abs(e.ValueAfter)));
        public AssemblyDriveTimeline WithEdge(int index,double seconds,double value)
        {
            if(index<0||index>=Edges.Count) throw new ArgumentOutOfRangeException(nameof(index));
            return new AssemblyDriveTimeline(Initial,Edges.Select((e,i)=>i==index?new AssemblyDriveEdge(seconds,value):e),Evidence);
        }
        public AssemblyDriveTimeline Append(double seconds,double value)
        {
            return new AssemblyDriveTimeline(Initial,Edges.Concat(new[] {new AssemblyDriveEdge(seconds,value)}),Evidence);
        }
        public AssemblyDriveTimeline Remove(int index)
        {
            if(index<0||index>=Edges.Count) throw new ArgumentOutOfRangeException(nameof(index));
            return new AssemblyDriveTimeline(Initial,Edges.Where((e,i)=>i!=index),Evidence);
        }
    }
}
