using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ReverseChargeInterval
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double EndpointVolts { get; }
        public double ConductionAmps { get; }
        public double StorageAmps { get; }
        public double TerminalAmps => ConductionAmps+StorageAmps;
        public double ExtractedReverseCoulombs { get; }
        public double SignedStorageChangeCoulombs { get; }
        public double MobileChargeCoulombs { get; }
        internal ReverseChargeInterval(DiffusionChargeLaw law,double start,double end,double previousVoltage,double voltage)
        {
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<0||end<=start) throw new ArgumentException("Increasing original accepted times required.");
            law.ValidateState(previousVoltage); law.ValidateState(voltage);
            double nominal=law.Model.BaseCapacitance.Typ;
            StartSeconds=start; EndSeconds=end; EndpointVolts=voltage;
            ConductionAmps=law.Conduction.Current(voltage,out _);
            SignedStorageChangeCoulombs=law.Charge(nominal,voltage)-law.Charge(nominal,previousVoltage);
            StorageAmps=SignedStorageChangeCoulombs/(end-start);
            ExtractedReverseCoulombs=Math.Max(0,-TerminalAmps)*(end-start);
            MobileChargeCoulombs=law.StoredCarrierCharge(voltage);
            foreach(double value in new[]{ConductionAmps,StorageAmps,TerminalAmps,ExtractedReverseCoulombs,SignedStorageChangeCoulombs})
                if(!double.IsFinite(value)) throw new ArgumentException("Reverse-extraction interval arithmetic overflow.");
        }
    }
    /// <summary>Original-step BE electrical charge extraction only. No global
    /// trr claim, imposed tail shape or inference from a family name.</summary>
    public sealed class ReverseChargeExtraction
    {
        public ComponentInstanceId Owner { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double TailThresholdAmps { get; }
        public double ReverseExtractedCoulombs { get; }
        public double PeakReverseAmps { get; }
        public double? FirstReverseEndpointSeconds { get; }
        public double? LastAboveThresholdEndpointSeconds { get; }
        public bool FinalEndpointBelowThreshold { get; }
        public double SignedStorageChangeCoulombs { get; }
        public double ConductionIntegralCoulombs { get; }
        public double SignedTerminalIntegralCoulombs { get; }
        public double StorageTelescopingResidualCoulombs { get; }
        public double MobileChargeRemovedCoulombs { get; }
        public IReadOnlyList<ReverseChargeInterval> Intervals { get; }
        public string Interpretation { get; }="Accepted-step backward-Euler reconstruction for the explicitly selected window. Terminal current = endpoint conduction + exact constitutive charge change / accepted interval. Reverse extracted charge integrates max(-Iterminal,0) using the solver's right-endpoint convention; it includes background displacement and leakage, not solely mobile-carrier removal. Window endpoints must be original retained accepted timestamps. No threshold crossing interpolation, datasheet trr/Qrr qualification, future settling, PIN layer transport, parasitic inductance or oscilloscope bandwidth correction is inferred.";
        private ReverseChargeExtraction(ComponentInstanceId owner,PartValue value,TransientResult run,IList<LabElement> elements,IList<DiodeElement> diodes,double start,double end,double threshold)
        {
            if(run?.Time==null||run.Time.Length<2||run.Method!=IntegrationMethod.BackwardEuler||!run.RetainsEveryAcceptedStep
                ||run.LastRetainedStepIndex-run.FirstRetainedStepIndex+1!=run.Time.Length||run.FirstRetainedStepIndex<0)
                throw new ArgumentException("Reverse extraction needs consecutive original accepted BE steps, not sparse, interpolated or imported voltage knots.");
            if(!double.IsFinite(start)||!double.IsFinite(end)||start>=end||!double.IsFinite(threshold)||threshold<0||threshold>1e6)
                throw new ArgumentException("Finite ordered extraction window and explicit nonnegative tail-current threshold required.");
            var endpoint=DiffusionChargeEvidence.Create(owner,value,run,elements,diodes); var law=endpoint.Law;
            if(run.TemperatureCelsiusByComponent.ContainsKey(owner)) throw new ArgumentException("Temperature-varying recovery needs matching charge-law history; fixed-temperature reconstruction refused.");
            double[] voltage=run.Voltage(JunctionStorageNetwork.Primitive(owner));
            if(voltage.Length!=run.Time.Length) throw new ArgumentException("Diffusion voltage history does not cover all retained accepted timestamps.");
            double[] physicalVoltage=run.Voltage(owner);
            if(physicalVoltage.Length!=voltage.Length) throw new ArgumentException("Physical diode voltage history is missing or not aligned with its intrinsic charge history.");
            for(int i=0;i<voltage.Length;i++)
            {
                if(!double.IsFinite(voltage[i])||physicalVoltage[i]!=voltage[i])
                    throw new ArgumentException("Retained conduction and displacement voltages disagree; terminal history cannot be reconstructed.");
            }
            if(voltage[voltage.Length-1]!=endpoint.Voltage)
                throw new ArgumentException("Retained voltage history does not end at the accepted physical endpoint.");
            int first=-1,last=-1;
            for(int i=0;i<run.Time.Length;i++)
            {
                if(!double.IsFinite(run.Time[i])||run.Time[i]<0||i>0&&run.Time[i]<=run.Time[i-1]) throw new ArgumentException("Invalid original-step timestamp inventory.");
                if(run.Time[i]==start) first=i;
                if(run.Time[i]==end) last=i;
            }
            if(first<0||last<=first) throw new ArgumentException("Extraction bounds must exactly match retained accepted endpoints; no partial step is synthesized.");
            Owner=owner; StartSeconds=start; EndSeconds=end; TailThresholdAmps=threshold;
            var rows=new List<ReverseChargeInterval>(); double reverse=0,peak=0,storage=0,conduction=0,total=0;
            double? firstReverse=null,lastAbove=null;
            for(int i=first+1;i<=last;i++)
            {
                var row=new ReverseChargeInterval(law,run.Time[i-1],run.Time[i],voltage[i-1],voltage[i]); rows.Add(row);
                double dt=row.EndSeconds-row.StartSeconds;
                reverse+=row.ExtractedReverseCoulombs; peak=Math.Max(peak,Math.Max(0,-row.TerminalAmps));
                storage+=row.SignedStorageChangeCoulombs; conduction+=row.ConductionAmps*dt; total+=row.TerminalAmps*dt;
                if(row.TerminalAmps<0&&!firstReverse.HasValue) firstReverse=row.EndSeconds;
                if(-row.TerminalAmps>threshold) lastAbove=row.EndSeconds;
            }
            double expected=law.Charge(law.Model.BaseCapacitance.Typ,voltage[last])-law.Charge(law.Model.BaseCapacitance.Typ,voltage[first]);
            ReverseExtractedCoulombs=reverse; PeakReverseAmps=peak; SignedStorageChangeCoulombs=storage;
            ConductionIntegralCoulombs=conduction; SignedTerminalIntegralCoulombs=total; StorageTelescopingResidualCoulombs=storage-expected;
            MobileChargeRemovedCoulombs=law.StoredCarrierCharge(voltage[first])-law.StoredCarrierCharge(voltage[last]);
            FirstReverseEndpointSeconds=firstReverse; LastAboveThresholdEndpointSeconds=lastAbove;
            FinalEndpointBelowThreshold=Math.Max(0,-rows[rows.Count-1].TerminalAmps)<=threshold;
            foreach(double x in new[]{reverse,peak,storage,conduction,total,StorageTelescopingResidualCoulombs,MobileChargeRemovedCoulombs})
                if(!double.IsFinite(x)) throw new ArgumentException("Reverse extraction aggregate overflow.");
            // Reconstructed last interval must agree with the actual accepted
            // endpoint branch current, within its nonlinear companion tolerance.
            if(last==run.Time.Length-1&&endpoint.StorageAmps.HasValue)
            {
                double actual=endpoint.StorageAmps.Value,reconstructed=rows[rows.Count-1].StorageAmps;
                if(Math.Abs(actual-reconstructed)>1e-8*Math.Max(Math.Abs(actual),Math.Abs(reconstructed))+1e-10*law.Model.BaseCapacitance.Typ*Math.Max(Math.Abs(law.Model.MinimumVoltage.Typ),law.Model.MaximumVoltage.Typ)/(end-run.Time[last-1])+1e-15)
                    throw new ArgumentException("Retained-step charge reconstruction differs from accepted storage current; no recovery result published.");
            }
            Intervals=new ReadOnlyCollection<ReverseChargeInterval>(rows);
        }
        public static ReverseChargeExtraction Create(ComponentInstanceId owner,PartValue value,TransientResult run,IList<LabElement> elements,IList<DiodeElement> diodes,double start,double end,double tailThresholdAmps)
        {
            return new ReverseChargeExtraction(owner,value,run,elements,diodes,start,end,tailThresholdAmps);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation); text.AppendLine();
            text.Append(Owner).Append(" · window ").Append(N(StartSeconds)).Append(" .. ").Append(N(EndSeconds)).Append(" s; ").Append(Intervals.Count).AppendLine(" original accepted intervals");
            text.Append("Reverse extracted terminal charge ").Append(N(ReverseExtractedCoulombs)).Append(" C; peak reverse endpoint current ").Append(N(PeakReverseAmps)).AppendLine(" A");
            text.Append("Mobile charge removed ").Append(N(MobileChargeRemovedCoulombs)).Append(" C; signed total storage change ").Append(N(SignedStorageChangeCoulombs)).AppendLine(" C");
            text.Append("Conduction integral ").Append(N(ConductionIntegralCoulombs)).Append(" C; signed terminal integral ").Append(N(SignedTerminalIntegralCoulombs)).AppendLine(" C");
            text.Append("Charge telescoping residual ").Append(N(StorageTelescopingResidualCoulombs)).AppendLine(" C");
            text.Append("First reverse endpoint ").Append(T(FirstReverseEndpointSeconds)).Append(" s; last endpoint above explicit threshold ").Append(N(TailThresholdAmps)).Append(" A: ").Append(T(LastAboveThresholdEndpointSeconds)).AppendLine(" s");
            text.Append("Final endpoint below threshold: ").Append(FinalEndpointBelowThreshold?"yes":"no").AppendLine(". This does not prove future settling or complete recovery beyond this retained window.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("owner,start_s,end_s,endpoint_V,conduction_A,charge_A,total_A,reverse_extracted_C,signed_storage_change_C,mobile_carrier_C\n");
            foreach(var row in Intervals)
                csv.Append(Owner.Value).Append(',').Append(N(row.StartSeconds)).Append(',').Append(N(row.EndSeconds)).Append(',').Append(N(row.EndpointVolts)).Append(',')
                    .Append(N(row.ConductionAmps)).Append(',').Append(N(row.StorageAmps)).Append(',').Append(N(row.TerminalAmps)).Append(',').Append(N(row.ExtractedReverseCoulombs)).Append(',')
                    .Append(N(row.SignedStorageChangeCoulombs)).Append(',').AppendLine(N(row.MobileChargeCoulombs));
            return csv.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
        private static string T(double? x) { return x.HasValue?N(x.Value):"unavailable"; }
    }
}
