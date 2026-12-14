using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DielectricDomainWitness
    {
        public string Quantity { get; }
        public string Unit { get; }
        public double Seconds { get; }
        public bool HasInterval { get; }
        public double Actual { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Tolerance { get; }
        public double NearestMargin => Math.Min(Actual-Minimum,Maximum-Actual);
        public bool Outside => NearestMargin< -Tolerance;
        public DielectricDomainWitness(string quantity,string unit,double seconds,bool interval,double actual,double minimum,double maximum,double floor)
        {
            if(new[] {seconds,actual,minimum,maximum,floor}.Any(v=>!double.IsFinite(v))||minimum>maximum||floor<0) throw new ArgumentException("Finite ordered dimensional dielectric witness required.");
            Quantity=quantity;
            Unit=unit;
            Seconds=seconds;
            HasInterval=interval;
            Actual=actual;
            Minimum=minimum;
            Maximum=maximum;
            Tolerance=floor+1e-12*Math.Max(Math.Abs(actual),Math.Max(Math.Abs(minimum),Math.Abs(maximum)));
        }
    }
    public sealed class DielectricSupportAudit
    {
        public string Component { get; }
        public string Path { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<DielectricDomainWitness> Witnesses { get; }
        public int OutsideCount { get; }
        public double MaximumStepToActualRelaxationTime { get; }
        public double MaximumStepToAmbientThermalTime { get; }
        public double MinimumRepresentedRelaxationSeconds { get; }
        public double MaximumRepresentedRelaxationSeconds { get; }
        public double PositivePinAddedCumulativeCharge { get; }
        public double NegativePinAddedCumulativeCharge => -PositivePinAddedCumulativeCharge;
        public double FastDisplacementCharge { get; }
        public double RelaxationCharge { get; }
        public double? RetainedLeakageCharge { get; }
        public double PolarizationChargeIncrement { get; }
        public double FastChargeIncrement { get; }
        public double RelaxationContinuityResidual => RelaxationCharge-PolarizationChargeIncrement;
        public double FastContinuityResidual => FastDisplacementCharge-FastChargeIncrement;
        public DielectricSupportAudit(PhysicalAssemblyRun run,string componentId,string pathId)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted dielectric trajectory required for represented support audit.");
            var part=run.Document.Components.Single(c=>c.Id==componentId);
            var path=part.Coupled?.Dielectrics?.Paths.SingleOrDefault(p=>p.Id==pathId)??throw new ArgumentException("Existing actual retained dielectric path required.");
            Component=componentId;
            Path=pathId;
            CompleteRun=run.IsComplete;
            var witnesses=new List<DielectricDomainWitness>();
            double maxRelaxationRatio=0,maxThermalRatio=0,minRelaxation=double.PositiveInfinity,maxRelaxation=0;
            double totalCharge=0,fastCharge=0,relaxationCharge=0,leakageCharge=0;
            for(int index=0;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                double volts=sample.NodeVolts[part.Node(path.PositivePin)]-sample.NodeVolts[part.Node(path.NegativePin)];
                double polarization=sample.State(run.Layout,part,path.PolarizationKey);
                double kelvin=sample.State(run.Layout,part,path.TemperatureKey);
                double ambient=part.Environment.At(index==0?sample.Seconds:run.Samples[index-1].Seconds+(sample.Seconds-run.Samples[index-1].Seconds)*.5);
                void Add(string key,string unit,double actual,double minimum,double maximum,double floor)
                    => witnesses.Add(new DielectricDomainWitness(key,unit,sample.Seconds,sample.HasIntervalReceipt,actual,minimum,maximum,floor));
                double maximumVolts=path.Value("maximumVolts");
                Add("terminal-voltage","V",volts,-maximumVolts,maximumVolts,1e-9);
                Add("polarization-voltage","V",polarization,-maximumVolts,maximumVolts,1e-9);
                Add("dielectric-temperature","K",kelvin,path.Value("minimumKelvin"),path.Value("maximumKelvin"),1e-7);
                Add("prescribed-ambient","K",ambient,path.Value("minimumKelvin"),path.Value("maximumKelvin"),1e-7);
                double actualRelaxation=path.RelaxationOhms(kelvin)*path.Value("relaxationCapacitance");
                minRelaxation=Math.Min(minRelaxation,actualRelaxation);
                maxRelaxation=Math.Max(maxRelaxation,actualRelaxation);
                if(index==0) continue;
                var receipt=new DielectricIntervalReceipt(run,componentId,pathId,index);
                double dt=receipt.Seconds;
                maxRelaxationRatio=Math.Max(maxRelaxationRatio,dt/actualRelaxation);
                maxThermalRatio=Math.Max(maxThermalRatio,dt*path.Value("ambientConductance")/path.Value("thermalCapacity"));
                totalCharge+=dt*receipt.TotalAmps;
                fastCharge+=dt*receipt.FastAmps;
                relaxationCharge+=dt*receipt.RelaxationAmps;
                leakageCharge+=dt*(receipt.RetainedLeakageAmps??0);
                double fieldCeiling=.5*(path.Value("fastCapacitance")+path.Value("relaxationCapacitance"))*maximumVolts*maximumVolts;
                double minimumRelaxationOhms=Math.Min(path.RelaxationOhms(path.Value("minimumKelvin")),path.RelaxationOhms(path.Value("maximumKelvin")));
                double? lowLeakage=path.LeakageOhms(path.Value("minimumKelvin")),highLeakage=path.LeakageOhms(path.Value("maximumKelvin"));
                double maximumLeakageHeat=lowLeakage.HasValue?maximumVolts*maximumVolts/Math.Min(lowLeakage.Value,highLeakage.Value):0;
                double heatCeiling=dt*(4*maximumVolts*maximumVolts/minimumRelaxationOhms+maximumLeakageHeat);
                Add("fast-plus-polarization-field-energy","J",receipt.StoredAfter,0,fieldCeiling,1e-20);
                Add("BE-method-defect","J",receipt.MethodDefect,0,4*fieldCeiling,1e-20);
                Add("generated-resistor-heat","J",receipt.HeatGenerated,0,heatCeiling,1e-20);
            }
            var first=run.Samples.First();
            var last=run.Samples.Last();
            double Voltage(PhysicalAssemblySnapshot sample) => sample.NodeVolts[part.Node(path.PositivePin)]-sample.NodeVolts[part.Node(path.NegativePin)];
            FastChargeIncrement=path.Value("fastCapacitance")*(Voltage(last)-Voltage(first));
            PolarizationChargeIncrement=path.Value("relaxationCapacitance")*(last.State(run.Layout,part,path.PolarizationKey)-first.State(run.Layout,part,path.PolarizationKey));
            PositivePinAddedCumulativeCharge=totalCharge;
            FastDisplacementCharge=fastCharge;
            RelaxationCharge=relaxationCharge;
            RetainedLeakageCharge=path.HasRetainedConductiveLeakage?leakageCharge:null;
            MaximumStepToActualRelaxationTime=maxRelaxationRatio;
            MaximumStepToAmbientThermalTime=maxThermalRatio;
            MinimumRepresentedRelaxationSeconds=minRelaxation;
            MaximumRepresentedRelaxationSeconds=maxRelaxation;
            Witnesses=witnesses.AsReadOnly();
            OutsideCount=witnesses.Count(w=>w.Outside);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual represented dielectric support / charge continuity / "+Component+" / "+Path+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; represented dimensioned witnesses = "+Witnesses.Count+"; outside comparison tolerance = "+OutsideCount);
            foreach(var group in Witnesses.GroupBy(w=>w.Quantity,StringComparer.Ordinal))
            {
                var tightest=group.OrderBy(w=>w.NearestMargin).First();
                text.AppendLine(group.Key+" ["+tightest.Unit+"]: "+group.Count()+" endpoints; outside = "+group.Count(w=>w.Outside));
                text.AppendLine("  Tightest at "+N(tightest.Seconds)+" s; actual = "+N(tightest.Actual)+"; support ["+N(tightest.Minimum)+", "+N(tightest.Maximum)+"]; margin = "+N(tightest.NearestMargin)+"; comparison tolerance = "+N(tightest.Tolerance));
            }
            text.AppendLine("Actual represented relaxation R(T)C range = "+N(MinimumRepresentedRelaxationSeconds)+" .. "+N(MaximumRepresentedRelaxationSeconds)+" s");
            text.AppendLine("Largest represented dt / actual R(T)C = "+N(MaximumStepToActualRelaxationTime)+"; dt / ambient thermal time = "+N(MaximumStepToAmbientThermalTime));
            text.AppendLine("These dimensionless time ratios describe sampled resolution only, NOT a convergence/accuracy proof or permission to ignore the owner's step-refinement validation.");
            text.AppendLine("Positive/negative pin added cumulative charge = "+N(PositivePinAddedCumulativeCharge)+" / "+N(NegativePinAddedCumulativeCharge)+" C");
            text.AppendLine("Fast integrated displacement = "+N(FastDisplacementCharge)+" C; fast charge increment = "+N(FastChargeIncrement)+" C; continuity residual = "+N(FastContinuityResidual)+" C");
            text.AppendLine("Integrated relaxation current = "+N(RelaxationCharge)+" C; polarization charge increment = "+N(PolarizationChargeIncrement)+" C; continuity residual = "+N(RelaxationContinuityResidual)+" C");
            text.AppendLine("Retained conductive leakage charge = "+(RetainedLeakageCharge.HasValue?N(RetainedLeakageCharge.Value)+" C":"Unknown / unmodeled, not verified zero"));
            text.AppendLine("Reactive and relaxation current can cross the chosen terminal boundary without a DC metallic short. All pair contributions are equal/opposite at their actual endpoints. This inventory cannot certify a physical isolation barrier, between-endpoint withstand, damage, discharge arcs or manufacturer CMTI.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,path,quantity,unit,time_s,has_interval,actual,supported_minimum,supported_maximum,margin,comparison_tolerance,outside\n");
            foreach(var row in Witnesses)
                text.AppendLine(string.Join(",",new[] {Q(Component),Q(Path),Q(row.Quantity),Q(row.Unit),N(row.Seconds),row.HasInterval?"true":"false",N(row.Actual),N(row.Minimum),N(row.Maximum),N(row.NearestMargin),N(row.Tolerance),row.Outside?"true":"false"}));
            return text.ToString();
        }
    }
}
