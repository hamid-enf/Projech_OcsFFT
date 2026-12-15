using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerSupportRow
    {
        public string Constraint { get; }
        public string Unit { get; }
        public int Index { get; }
        public double Seconds { get; }
        public double Actual { get; }
        public double Lower { get; }
        public double Upper { get; }
        public double Margin => Math.Min(Actual-Lower,Upper-Actual);
        /// <summary>Only the step row uses the same roundoff allowance as the accepting stamp.</summary>
        public double NumericalTolerance { get; }
        public bool Inside => Actual>=Lower&&Actual<=Upper+NumericalTolerance;
        internal OpticalCouplerSupportRow(string constraint,string unit,int index,double seconds,double actual,double lower,double upper,double numericalTolerance=0)
        {
            Constraint=constraint;
            Unit=unit;
            Index=index;
            Seconds=seconds;
            Actual=actual;
            Lower=lower;
            Upper=upper;
            NumericalTolerance=numericalTolerance;
        }
    }
    public sealed class OpticalCouplerSupportReview
    {
        public IReadOnlyList<OpticalCouplerSupportRow> LimitingRows { get; }
        public bool AllInside => LimitingRows.All(p=>p.Inside);
        public OpticalCouplerSupportReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual optical support endpoint window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.OpticalCoupler??throw new ArgumentException("Actual independent optical model required.");
            var limits=new Dictionary<string,OpticalCouplerSupportRow>(StringComparer.Ordinal);
            void Record(int index,string key,string unit,double actual,double lower,double upper,double numericalTolerance=0)
            {
                if(!double.IsFinite(actual)) throw new ArgumentException("Finite retained support value required.");
                var row=new OpticalCouplerSupportRow(key,unit,index,run.Samples[index].Seconds,actual,lower,upper,numericalTolerance);
                if(!limits.TryGetValue(key,out var old)||row.Margin<old.Margin) limits[key]=row;
            }
            for(int index=first;index<=end;index++)
            {
                var p=run.Samples[index];
                double V(string a,string b) => p.NodeVolts[part.Node(a)]-p.NodeVolts[part.Node(b)];
                double led=p.State(run.Layout,part,OpticalCouplerModel.LedKelvin),detector=p.State(run.Layout,part,OpticalCouplerModel.DetectorKelvin);
                Record(index,"led-temperature","K",led,m.V("minimumKelvin"),m.V("maximumKelvin"));
                Record(index,"detector-temperature","K",detector,m.V("minimumKelvin"),m.V("maximumKelvin"));
                Record(index,"optical-energy","J",p.State(run.Layout,part,OpticalCouplerModel.PhotonEnergy),0,m.V("maximumOpticalJoules"));
                Record(index,"led-terminal","V",V("A","K"),-m.V("maximumLedVolts"),m.V("maximumLedVolts"));
                Record(index,"detector-terminal","V",V("C","E"),-m.V("maximumOutputVolts"),m.V("maximumOutputVolts"));
                foreach(string a in new[] {"A","K"})
                    foreach(string b in new[] {"C","E"}) Record(index,"barrier."+a+b,"V",V(a,b),-m.V("maximumBarrierVolts"),m.V("maximumBarrierVolts"));
                if(index==0) continue;
                double i=p.State(run.Layout,part,OpticalCouplerModel.Current),junction=V("A","K")-m.V("ledSeriesOhms")*i;
                Record(index,"led-conduction","A",i,-m.V("maximumCurrent"),m.V("maximumCurrent"));
                Record(index,"led-junction","V",junction,m.V("minimumJunctionVolts"),m.V("maximumJunctionVolts"));
                Record(index,"junction-normalized","1",junction/m.ThermalVolts(led),-1e6,40);
                // The accepting stamp allows relative 1e-10 time subtraction
                // roundoff. Keep the raw margin visible; use that same allowance
                // only for this row, never for voltage/current/energy support.
                Record(index,"step","s",p.Seconds-run.Samples[index-1].Seconds,0,m.V("maximumStep"),m.V("maximumStep")*1e-10);
                foreach(string pin in OpticalCouplerModel.Pins) Record(index,"pin."+pin,"A",p.TerminalCurrents[component+":"+pin],-m.V("maximumPinAmps"),m.V("maximumPinAmps"));
                double ambient=part.Environment.At((p.Seconds+run.Samples[index-1].Seconds)*.5);
                Record(index,"ambient","K",ambient,m.V("minimumKelvin"),m.V("maximumKelvin"));
            }
            LimitingRows=Array.AsReadOnly(limits.Values.OrderBy(p=>p.Constraint,StringComparer.Ordinal).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual retained optical-coupler declared-domain margins\n");
            text.AppendLine("All inspected values inside support (step roundoff allowance disclosed below) "+AllInside);
            foreach(var row in LimitingRows)
                text.AppendLine(row.Constraint+" ["+row.Unit+"] | "+N(row.Actual)+" in ["+N(row.Lower)+", "+N(row.Upper)+"] | nearest-bound margin "+N(row.Margin)+" | numerical allowance "+N(row.NumericalTolerance)+" at "+N(row.Seconds)+" s");
            text.AppendLine("These are constitutive support limits, NOT device ratings, thermal safety, isolation withstand, short-circuit clamps or commercial specifications. Initial algebraic current guesses are not used as accepted current/junction receipts. Positive endpoint margin does not bound unobserved between-step extrema or validate the educational law. Exponential continuation is trial-only; normalized accepted junction voltage above 40 is refused.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("constraint,unit,endpoint,seconds,actual,lower,upper,nearest_bound_margin,numerical_allowance,inside\n");
            foreach(var row in LimitingRows)
                text.AppendLine(string.Join(",",row.Constraint,row.Unit,row.Index,N(row.Seconds),N(row.Actual),N(row.Lower),N(row.Upper),N(row.Margin),N(row.NumericalTolerance),row.Inside));
            return text.ToString();
        }
    }
}
