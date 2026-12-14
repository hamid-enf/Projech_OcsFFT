using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageCycle
    {
        public int Ordinal { get; }
        public double Start { get; }
        public double End { get; }
        public int AcceptedIntervals { get; }
        public double MeanOutput { get; }
        public double MinimumOutput { get; }
        public double MaximumOutput { get; }
        public double Ripple => MaximumOutput-MinimumOutput;
        public double LoadWork { get; }
        public double SourceWork { get; }
        public double FirstOutput { get; }
        public double LastOutput { get; }
        public double OutputEndpointChange => LastOutput-FirstOutput;
        public double MagneticEndpointChange { get; }
        public double CapacitorEndpointChange { get; }
        public double JunctionEndpointChange { get; }
        internal PowerStageCycle(int ordinal,IReadOnlyList<PowerStagePoint> points,double firstOutput,double firstMagnetic,double firstCapacitor,double firstKelvin)
        {
            if(points.Count==0) throw new ArgumentException("A cycle needs complete accepted intervals.");
            Ordinal=ordinal;
            Start=points[0].Start;
            End=points[points.Count-1].End;
            AcceptedIntervals=points.Count;
            MeanOutput=points.Sum(p=>p.Step*p.OutputVolts)/(End-Start);
            MinimumOutput=points.Min(p=>p.OutputVolts);
            MaximumOutput=points.Max(p=>p.OutputVolts);
            LoadWork=points.Sum(p=>p.Step*p.LoadWatts);
            SourceWork=points.Sum(p=>p.Step*p.SourceEmfWatts);
            FirstOutput=firstOutput;
            LastOutput=points[points.Count-1].OutputVolts;
            MagneticEndpointChange=points[points.Count-1].ExternalInductorEnergy-firstMagnetic;
            CapacitorEndpointChange=points[points.Count-1].ExternalCapacitorEnergy-firstCapacitor;
            JunctionEndpointChange=points[points.Count-1].MaximumJunctionKelvin-firstKelvin;
        }
    }
    public sealed class PowerStageCycleReview
    {
        public IReadOnlyList<PowerStageCycle> Cycles { get; }
        public int UnpairedPeriodWindows { get; }
        public double Period { get; }
        public PowerStageCycleReview(PowerStageReview review)
        {
            if(review==null) throw new ArgumentNullException(nameof(review));
            double period=review.Ports.Period;
            double tolerance=Math.Max(1e-15,review.Ports.WindowEnd*1e-12);
            var cycles=new List<PowerStageCycle>();
            int first=(int)Math.Ceiling((review.Ports.WindowStart-tolerance)/period);
            int last=(int)Math.Floor((review.Ports.WindowEnd+tolerance)/period);
            if(last-first>20000) throw new ArgumentException("Explicit cycle review exceeds retained report budget.");
            int missing=0;
            for(int ordinal=first;ordinal<last;ordinal++)
            {
                double start=ordinal*period,end=(ordinal+1)*period;
                var points=review.Points.Where(p=>p.Start>=start-tolerance&&p.End<=end+tolerance).ToArray();
                if(points.Length==0||Math.Abs(points[0].Start-start)>tolerance||Math.Abs(points[points.Length-1].End-end)>tolerance)
                {
                    missing++;
                    continue;
                }
                var prior=review.Points.LastOrDefault(p=>Math.Abs(p.End-start)<=tolerance);
                var initial=review.Run.Samples.FirstOrDefault(p=>Math.Abs(p.Seconds-start)<=tolerance);
                if(initial==null)
                {
                    missing++;
                    continue;
                }
                double output=initial.NodeVolts[review.Ports.OutputPositive]-initial.NodeVolts[review.Ports.OutputNegative];
                double magnetic=prior?.ExternalInductorEnergy??InitialMagnetic(review,initial);
                double capacitor=prior?.ExternalCapacitorEnergy??InitialCapacitor(review,initial);
                double kelvin=prior?.MaximumJunctionKelvin??InitialKelvin(review,initial);
                cycles.Add(new PowerStageCycle(ordinal,points,output,magnetic,capacitor,kelvin));
            }
            Cycles=cycles.AsReadOnly();
            UnpairedPeriodWindows=missing;
            Period=period;
        }
        private static double InitialCapacitor(PowerStageReview review,PhysicalAssemblySnapshot sample)
        {
            return review.Run.Document.Components.Where(p=>p.Primitive==Domain.AssemblyPrimitive.Capacitor).Sum(p=>
            {
                double volts=sample.NodeVolts[p.Node("P")]-sample.NodeVolts[p.Node("N")];
                return .5*p.Value.Typ*volts*volts;
            });
        }
        private static double InitialMagnetic(PowerStageReview review,PhysicalAssemblySnapshot sample)
        {
            double energy=0;
            foreach(var part in review.Run.Document.Components)
            {
                if(part.Primitive==Domain.AssemblyPrimitive.Inductor)
                {
                    double current=sample.NextMemory.Get(part.Id+".inductor-current");
                    energy+=.5*part.Value.Typ*current*current;
                }
                if(part.Analog?.Transformer!=null)
                    for(int i=0;i<part.Analog.Transformer.WindingCount;i++)
                        for(int j=0;j<part.Analog.Transformer.WindingCount;j++)
                            energy+=.5*sample.State(review.Run.Layout,part,"winding-"+i)*AssemblyAnalogStamp.Inductance(part.Analog.Transformer,i,j)*sample.State(review.Run.Layout,part,"winding-"+j);
            }
            return energy;
        }
        private static double InitialKelvin(PowerStageReview review,PhysicalAssemblySnapshot sample)
        {
            return review.Run.Document.Components.Where(p=>p.Analog?.GeneralIc!=null)
                .Select(p=>sample.State(review.Run.Layout,p,IntegratedCircuits.GeneralIcModel.Junction)).DefaultIfEmpty(0).Max();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual explicitly period-aligned stage windows\n");
            text.AppendLine("Explicit analysis period = "+N(Period)+" s; complete paired cycles = "+Cycles.Count+"; skipped unpaired windows = "+UnpairedPeriodWindows);
            foreach(var p in Cycles.TakeLast(20))
            {
                text.AppendLine("Cycle "+p.Ordinal+": mean="+N(p.MeanOutput)+" V; ripple="+N(p.Ripple)+" V; endpoint output change="+N(p.OutputEndpointChange)+" V");
                text.AppendLine("  source/load work="+N(p.SourceWork)+" / "+N(p.LoadWork)+" J; magnetic/capacitor increments="+N(p.MagneticEndpointChange)+" / "+N(p.CapacitorEndpointChange)+" J; maximum-junction endpoint change="+N(p.JunctionEndpointChange)+" K");
            }
            text.AppendLine("A small adjacent-cycle output change alone is NOT steady state: capacitor, magnetic and thermal states may still drift, and exact switch memory may differ. No arbitrary settling percentage or efficiency certification is emitted. Unaligned boundaries are skipped, never interpolated into invented work.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("cycle,start_s,end_s,intervals,mean_output_V,min_output_V,max_output_V,ripple_V,source_J,load_J,endpoint_output_delta_V,magnetic_delta_J,external_cap_delta_J,max_junction_delta_K\n");
            foreach(var p in Cycles)
                text.AppendLine(string.Join(",",p.Ordinal,N(p.Start),N(p.End),p.AcceptedIntervals,N(p.MeanOutput),N(p.MinimumOutput),N(p.MaximumOutput),N(p.Ripple),N(p.SourceWork),N(p.LoadWork),N(p.OutputEndpointChange),N(p.MagneticEndpointChange),N(p.CapacitorEndpointChange),N(p.JunctionEndpointChange)));
            return text.ToString();
        }
    }
}
