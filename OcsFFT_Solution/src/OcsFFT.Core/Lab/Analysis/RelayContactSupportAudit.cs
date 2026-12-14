using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayContactSupportAudit
    {
        public string Component { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<DielectricDomainWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public double LargestActualStep { get; }
        public double DeclaredMaximumStep { get; }
        public double MaximumForcePartitionDifference { get; }
        public double MaximumKinematicResidual { get; }
        public double MaximumReciprocalLinkEntropyRate { get; }
        public RelayContactSupportAudit(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted compliant relay trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Coupled?.RelayContacts??throw new ArgumentException("Retained compliant relay required.");
            var relay=part.Coupled.Relay;
            var witnesses=new List<DielectricDomainWitness>();
            double largestStep=0,forceDifference=0,kinematic=0,entropy=0;
            double maximumPosition=relay.Value("travel"),maximumForce=model.Value("maximumNormalForce");
            for(int index=0;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                double S(string key) => sample.State(run.Layout,part,key);
                void Add(string key,string unit,double actual,double minimum,double maximum,double tolerance)
                    => witnesses.Add(new DielectricDomainWitness(key,unit,sample.Seconds,sample.HasIntervalReceipt,actual,minimum,maximum,tolerance));
                Add("armature-position","m",S("position"),0,maximumPosition,1e-12);
                Add("linear-core-flux-density","T",relay.FluxDensity(S("linkage")),-relay.Value("maximumTesla"),relay.Value("maximumTesla"),1e-9);
                double tc=S(RelayContactPhysics.CoilTemperature),tn=S(RelayContactPhysics.NoTemperature),tk=S(RelayContactPhysics.NcTemperature);
                foreach(var pair in new[] {("coil-frame",tc),("NO",tn),("NC",tk)}) Add(pair.Item1+"-temperature","K",pair.Item2,model.Value("minimumKelvin"),model.Value("maximumKelvin"),1e-7);
                double ambient=part.Environment.At(index==0?sample.Seconds:run.Samples[index-1].Seconds+(sample.Seconds-run.Samples[index-1].Seconds)*.5);
                Add("actual-prescribed-ambient","K",ambient,model.Value("minimumKelvin"),model.Value("maximumKelvin"),1e-7);
                double linkEntropy=model.Value("coilNoConductance")*(tc-tn)*(tc-tn)/(tc*tn)+model.Value("coilNcConductance")*(tc-tk)*(tc-tk)/(tc*tk)+model.Value("noNcConductance")*(tn-tk)*(tn-tk)/(tn*tk);
                entropy=Math.Max(entropy,linkEntropy);
                if(index==0) continue;
                var r=new RelayContactInterval(run,component,index);
                largestStep=Math.Max(largestStep,r.Seconds);
                forceDifference=Math.Max(forceDifference,Math.Abs(r.ActualMagneticForce-r.AppliedSplitForce));
                kinematic=Math.Max(kinematic,Math.Abs(r.KinematicResidual));
                Add("actual-integration-step","s",r.Seconds,0,model.Value("maximumStep"),1e-15);
                Add("coil-current","A",r.CoilAmps,-relay.Value("maximumCoilAmps"),relay.Value("maximumCoilAmps"),1e-12);
                Add("NO-current","A",r.NoAmps,-relay.Value("maximumContactAmps"),relay.Value("maximumContactAmps"),1e-12);
                Add("NC-current","A",r.NcAmps,-relay.Value("maximumContactAmps"),relay.Value("maximumContactAmps"),1e-12);
                Add("NO-normal-force","N",r.No.NormalForce,0,maximumForce,1e-12);
                Add("NC-normal-force","N",r.Nc.NormalForce,0,maximumForce,1e-12);
                Add("NO-compression","m",r.No.Compression,0,maximumPosition*(1-model.Value("noTouchFraction")),1e-12);
                Add("NC-compression","m",r.Nc.Compression,0,maximumPosition*model.Value("ncTouchFraction"),1e-12);
                double energyCeiling=.5*model.Value("noStiffness")*maximumPosition*maximumPosition+.5*model.Value("ncStiffness")*maximumPosition*maximumPosition;
                Add("convex-contact-method-defect","J",r.ContactDefect,0,4*energyCeiling,1e-18);
                double elasticForceCeiling=model.Value("noStiffness")*maximumPosition*(1-model.Value("noTouchFraction"))+model.Value("ncStiffness")*maximumPosition*model.Value("ncTouchFraction");
                double dampingCeiling=r.Seconds*(2*maximumForce+elasticForceCeiling)*Math.Abs(r.IntervalVelocity);
                Add("contact-viscous-heat","J",r.ContactDampingWork,0,dampingCeiling,1e-18);
                Add("reciprocal-link-entropy-production","W/K",linkEntropy,0,3*Math.Max(model.Value("coilNoConductance"),Math.Max(model.Value("coilNcConductance"),model.Value("noNcConductance")))*Math.Pow(model.Value("maximumKelvin")-model.Value("minimumKelvin"),2)/Math.Pow(model.Value("minimumKelvin"),2),1e-18);
            }
            Component=component;
            CompleteRun=run.IsComplete;
            Witnesses=witnesses.AsReadOnly();
            OutsideCount=witnesses.Count(w=>w.Outside);
            LargestActualStep=largestStep;
            DeclaredMaximumStep=model.Value("maximumStep");
            MaximumForcePartitionDifference=forceDifference;
            MaximumKinematicResidual=kinematic;
            MaximumReciprocalLinkEntropyRate=entropy;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual represented compliant relay support/passivity witnesses / "+Component+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; outside dimensional comparison tolerance = "+OutsideCount);
            foreach(var group in Witnesses.GroupBy(w=>w.Quantity,StringComparer.Ordinal))
            {
                var tightest=group.OrderBy(w=>w.NearestMargin).First();
                text.AppendLine(group.Key+" ["+tightest.Unit+"]: "+group.Count()+" represented endpoints; outside = "+group.Count(w=>w.Outside));
                text.AppendLine("  tightest t = "+N(tightest.Seconds)+" s; actual = "+N(tightest.Actual)+"; bounds ["+N(tightest.Minimum)+", "+N(tightest.Maximum)+"]; margin = "+N(tightest.NearestMargin)+"; comparison tolerance = "+N(tightest.Tolerance));
            }
            text.AppendLine("Largest actual interval / declared support maximum = "+N(LargestActualStep)+" / "+N(DeclaredMaximumStep)+" s");
            text.AppendLine("Maximum actual-field versus applied partitioned force difference = "+N(MaximumForcePartitionDifference)+" N; kinematic residual = "+N(MaximumKinematicResidual)+" m/s");
            text.AppendLine("Maximum retained reciprocal-link entropy-production rate = "+N(MaximumReciprocalLinkEntropyRate)+" W/K; this checks the passive heat-link sign, not full material entropy or calibrated thermodynamics.");
            text.AppendLine("These are represented endpoints against implementation/model support, not switching ratings, safety approval or proof about unresolved contact crossings. Numerical method defects are distinct from actual heat. Force partition and permitted maximum step do not prove continuous-time bounce fidelity; compare independently retained smaller-step trajectories.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,quantity,unit,time_s,has_interval,actual,minimum,maximum,margin,comparison_tolerance,outside\n");
            foreach(var w in Witnesses)
                text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),InstrumentationComplexSystem.Quote(w.Quantity),w.Unit,N(w.Seconds),w.HasInterval?"true":"false",N(w.Actual),N(w.Minimum),N(w.Maximum),N(w.NearestMargin),N(w.Tolerance),w.Outside?"true":"false"}));
            return text.ToString();
        }
    }
}
