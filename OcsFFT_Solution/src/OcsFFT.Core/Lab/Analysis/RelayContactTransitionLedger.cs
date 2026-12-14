using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayContactTransition
    {
        public string Contact { get; }
        public double LowerSeconds { get; }
        public double UpperSeconds { get; }
        public bool BeforeTouching { get; }
        public bool AfterTouching { get; }
        public bool BeforePressure { get; }
        public bool AfterPressure { get; }
        public double BeforeForce { get; }
        public double AfterForce { get; }
        public double BeforeCompression { get; }
        public double AfterCompression { get; }
        public double AfterKelvin { get; }
        public double AfterSiemens { get; }
        internal RelayContactTransition(string contact,double lower,double upper,RelayPressureContact before,RelayPressureContact after,double threshold)
        {
            Contact=contact;
            LowerSeconds=lower;
            UpperSeconds=upper;
            BeforeTouching=before.Touching;
            AfterTouching=after.Touching;
            BeforePressure=before.NormalForce>threshold;
            AfterPressure=after.NormalForce>threshold;
            BeforeForce=before.NormalForce;
            AfterForce=after.NormalForce;
            BeforeCompression=before.Compression;
            AfterCompression=after.Compression;
            AfterKelvin=after.Temperature;
            AfterSiemens=after.Conductance;
        }
    }
    public sealed class RelayContactTransitionLedger
    {
        public string Component { get; }
        public double PressureClassificationThreshold { get; }
        public IReadOnlyList<RelayContactTransition> Transitions { get; }
        public double RepresentedBothUnpressurizedSeconds { get; }
        public double RepresentedBothTouchingSeconds { get; }
        public double LargestTransitionBracketSeconds { get; }
        public bool CompleteRun { get; }
        public RelayContactTransitionLedger(PhysicalAssemblyRun run,string component,double pressureThreshold=0)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(pressureThreshold)||pressureThreshold<0) throw new ArgumentException("Actual accepted relay trajectory and explicit nonnegative pressure-classification threshold required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var model=part.Coupled?.RelayContacts??throw new ArgumentException("Retained compliant relay construction required.");
            var relay=part.Coupled.Relay;
            var transitions=new List<RelayContactTransition>();
            double bothOpen=0,bothTouching=0;
            RelayPressureContact Contact(int index,bool no)
            {
                var sample=run.Samples[index];
                double position=sample.State(run.Layout,part,"position"),velocity=sample.State(run.Layout,part,"velocity");
                double kelvin=sample.State(run.Layout,part,no?RelayContactPhysics.NoTemperature:RelayContactPhysics.NcTemperature);
                return model.Contact(relay,no,position,velocity,kelvin);
            }
            for(int index=1;index<run.Samples.Count;index++)
            {
                double lower=run.Samples[index-1].Seconds,upper=run.Samples[index].Seconds;
                var no=Contact(index,true);
                var nc=Contact(index,false);
                if(no.NormalForce<=pressureThreshold&&nc.NormalForce<=pressureThreshold) bothOpen+=upper-lower;
                if(no.Touching&&nc.Touching) bothTouching+=upper-lower;
                foreach(bool normallyOpen in new[] {true,false})
                {
                    var before=Contact(index-1,normallyOpen);
                    var after=normallyOpen?no:nc;
                    if(before.Touching==after.Touching&&(before.NormalForce>pressureThreshold)==(after.NormalForce>pressureThreshold)) continue;
                    transitions.Add(new RelayContactTransition(normallyOpen?"NO":"NC",lower,upper,before,after,pressureThreshold));
                }
            }
            Component=component;
            CompleteRun=run.IsComplete;
            PressureClassificationThreshold=pressureThreshold;
            Transitions=transitions.AsReadOnly();
            RepresentedBothUnpressurizedSeconds=bothOpen;
            RepresentedBothTouchingSeconds=bothTouching;
            LargestTransitionBracketSeconds=transitions.Count==0?0:transitions.Max(p=>p.UpperSeconds-p.LowerSeconds);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual represented pressure/touch transition brackets / "+Component+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; classification threshold = "+N(PressureClassificationThreshold)+" N; represented changes = "+Transitions.Count);
            text.AppendLine("The threshold classifies this report only and never changes actual contact conductance or the main mechanical/thermal solver.");
            foreach(var row in Transitions)
            {
                text.AppendLine(row.Contact+" changed within ("+N(row.LowerSeconds)+", "+N(row.UpperSeconds)+"] s");
                text.AppendLine("  touching "+row.BeforeTouching+" → "+row.AfterTouching+"; force above threshold "+row.BeforePressure+" → "+row.AfterPressure);
                text.AppendLine("  actual normal force "+N(row.BeforeForce)+" → "+N(row.AfterForce)+" N; compression "+N(row.BeforeCompression)+" → "+N(row.AfterCompression)+" m");
                text.AppendLine("  accepted temperature = "+N(row.AfterKelvin)+" K; pressure conductance = "+N(row.AfterSiemens)+" S");
            }
            text.AppendLine("Represented both unpressurized / both geometrically touching duration = "+N(RepresentedBothUnpressurizedSeconds)+" / "+N(RepresentedBothTouchingSeconds)+" s");
            text.AppendLine("Largest represented transition bracket = "+N(LargestTransitionBracketSeconds)+" s. No event is assigned a fabricated exact time inside its bracket. Changes missing between endpoints, threshold sensitivity and unresolved leaf modes remain unknown; this is not a certified bounce count/duration or operate/release measurement.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,contact,lower_s,upper_s,before_touching,after_touching,before_pressure,after_pressure,threshold_N,before_force_N,after_force_N,before_compression_m,after_compression_m,after_kelvin,after_siemens\n");
            foreach(var row in Transitions)
                text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),row.Contact,N(row.LowerSeconds),N(row.UpperSeconds),row.BeforeTouching?"true":"false",row.AfterTouching?"true":"false",row.BeforePressure?"true":"false",row.AfterPressure?"true":"false",N(PressureClassificationThreshold),N(row.BeforeForce),N(row.AfterForce),N(row.BeforeCompression),N(row.AfterCompression),N(row.AfterKelvin),N(row.AfterSiemens)}));
            return text.ToString();
        }
    }
}
