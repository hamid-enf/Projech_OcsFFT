using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BenchElectricalVisualCoverage
    {
        public BenchVisualTargetKind Kind { get; }
        public int Targets { get; }
        public int VoltageUnavailable { get; }
        public int CurrentUndetermined { get; }
        public int ZeroCurrent { get; }
        public int PositiveCurrent { get; }
        public int NegativeCurrent { get; }
        public int PositiveVoltage { get; }
        public int NegativeVoltage { get; }
        public int ZeroVoltage { get; }
        internal BenchElectricalVisualCoverage(BenchVisualTargetKind kind,IEnumerable<BenchElectricalVisualItem> items)
        {
            Kind=kind;
            int count=0,vu=0,iu=0,iz=0,ip=0,im=0,vz=0,vp=0,vm=0;
            foreach(var item in items)
            {
                if(item.TargetKind!=kind) continue;
                count++;
                if(!item.CurrentAmps.HasValue) iu++;
                else if(item.CurrentAmps.Value==0) iz++;
                else if(item.CurrentAmps.Value>0) ip++;
                else im++;
                if(!item.VoltageVolts.HasValue) vu++;
                else if(item.VoltageVolts.Value==0) vz++;
                else if(item.VoltageVolts.Value>0) vp++;
                else vm++;
            }
            Targets=count;
            VoltageUnavailable=vu;
            CurrentUndetermined=iu;
            ZeroCurrent=iz;
            PositiveCurrent=ip;
            NegativeCurrent=im;
            PositiveVoltage=vp;
            NegativeVoltage=vm;
            ZeroVoltage=vz;
        }
        public string Describe()
        {
            return Kind+": "+Targets+" targets; I unknown="+CurrentUndetermined+", zero="+ZeroCurrent
                +", positive="+PositiveCurrent+", negative="+NegativeCurrent+"; V unavailable="+VoltageUnavailable
                +", zero="+ZeroVoltage+", positive="+PositiveVoltage+", negative="+NegativeVoltage+".";
        }
    }

    public sealed class BenchElectricalVisualFinding
    {
        public string Code { get; }
        public string Target { get; }
        public string Detail { get; }
        public string OwnerAction { get; }
        internal BenchElectricalVisualFinding(string code,string target,string detail,string action)
        {
            Code=code;
            Target=target;
            Detail=detail;
            OwnerAction=action;
        }
    }

    /// <summary>Bounded explainability audit of the pinned display inventory.
    /// This never turns absent data into a current, connectivity or pass gate.</summary>
    public sealed class BenchElectricalVisualAudit
    {
        public BenchElectricalVisualFrame Frame { get; }
        public IReadOnlyList<BenchElectricalVisualCoverage> Coverage { get; }
        public IReadOnlyList<BenchElectricalVisualFinding> Findings { get; }
        public int AvailableVoltages { get; }
        public int DeterminedCurrents { get; }
        public int NonzeroCurrents { get; }
        public int MissingTargetCount { get; }
        public int LimitOmissionCount { get; }
        public string Summary { get; }
        public BenchElectricalVisualAudit(BenchElectricalVisualFrame frame)
        {
            Frame=frame;
            var findings=new List<BenchElectricalVisualFinding>();
            var coverage=new List<BenchElectricalVisualCoverage>();
            if(frame==null)
            {
                findings.Add(new BenchElectricalVisualFinding("no-frame","display","No accepted display frame is retained.",
                    "Check global enable, accepted DC/transient analysis and the last refusal. Do not interpret the empty scene as zero voltage/current."));
                Coverage=coverage.AsReadOnly();
                Findings=findings.AsReadOnly();
                Summary="No electrical frame; no coverage percentage, zero signal or successful test is inferred.";
                return;
            }
            foreach(BenchVisualTargetKind kind in Enum.GetValues(typeof(BenchVisualTargetKind)))
                coverage.Add(new BenchElectricalVisualCoverage(kind,frame.Items));
            int volts=0,amps=0,nonzero=0;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in frame.Items)
            {
                string key=item.TargetKind+":"+item.Id;
                if(!seen.Add(key)) findings.Add(new BenchElectricalVisualFinding("duplicate-target",key,
                    "More than one item has the same renderer identity.","Withhold conclusions about the marker; include this frame export with the reproduction."));
                if(item.VoltageVolts.HasValue) volts++;
                else findings.Add(new BenchElectricalVisualFinding("voltage-unavailable",key,
                    "Terminal difference is unavailable, not zero and not a voltage to earth.",
                    "Inspect reference-domain/connectivity and accepted original branch inventory; do not bridge separate floating domains for display."));
                if(item.CurrentAmps.HasValue)
                {
                    amps++;
                    if(item.CurrentAmps.Value!=0) nonzero++;
                }
                else findings.Add(new BenchElectricalVisualFinding("current-undetermined",key,
                    "No determined current for this target; the arrow is intentionally absent.",
                    "Inspect original physical branch ownership and passive terminal binding. Never infer current from a source setpoint or another branch."));
                if(item.CurrentAmps.HasValue&&item.CurrentAmps.Value==0)
                    findings.Add(new BenchElectricalVisualFinding("zero-current",key,
                        "Accepted current is exactly zero. No direction/moving arrow is drawn; this is distinct from unknown current.",
                        "Use the signed numeric readout to distinguish open DC capacitance or another accepted zero from missing data. No significance tolerance is implied."));
                if(item.VoltageLevel>=.99||item.CurrentLevel>=.99)
                    findings.Add(new BenchElectricalVisualFinding("compressed-magnitude",key,
                        "At least one visual magnitude exceeds 99% of the bounded mapping. This is display compression, not clipping or a component limit.",
                        "Read numeric SI values or change the global visual reference. The reference is not a rating, solver tolerance or calibration."));
            }
            AvailableVoltages=volts;
            DeterminedCurrents=amps;
            NonzeroCurrents=nonzero;
            MissingTargetCount=frame.MissingItems;
            LimitOmissionCount=frame.OmittedByLimit;
            if(frame.MissingItems>0) findings.Add(new BenchElectricalVisualFinding("missing-targets","inventory",
                frame.MissingItems+" eligible lookups lacked matched original branch data.",
                "Compare placed targets with the exact compilation/accepted inventory. This count is not the count of all copper strips or unsupported logical wires."));
            if(frame.OmittedByLimit>0) findings.Add(new BenchElectricalVisualFinding("bounded-inventory","inventory",
                frame.OmittedByLimit+" targets were excluded by the display cap of "+BenchElectricalVisualFrame.MaximumItems+".",
                "Reduce the diagnostic circuit or inspect raw solver/equipment exports. Do not infer zero current in unrendered conductors."));
            if(frame.Items.Count==0) findings.Add(new BenchElectricalVisualFinding("empty-inventory","inventory",
                "The accepted frame contains no mapped targets.",
                "Place supported two-terminal parts or explicit board jumpers and inspect their accepted branches. Logical connectivity is not a guessed physical wire current."));
            Coverage=coverage.AsReadOnly();
            Findings=findings.AsReadOnly();
            Summary=frame.ClockLabel+" · "+frame.Items.Count+" display targets; V available "+volts+"; I determined "+amps
                +" (nonzero "+nonzero+"); missing "+frame.MissingItems+"; cap omissions "+frame.OmittedByLimit
                +". Inventory explanation only, not solver/graphics readiness certification.";
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine("ELECTRICAL DISPLAY INVENTORY — exact pinned frame");
            text.AppendLine(Summary);
            text.AppendLine("Counts classify only the bounded published target inventory, not every circuit branch, every rendered mesh or all possible current paths. No fabricated denominator or lab-readiness percentage is provided.");
            if(Frame!=null)
            {
                text.AppendLine(Frame.IsStaticOperatingPoint
                    ?"DC static point: capacitors are open in the DC model; inductor current follows the declared DC convention. There is no acquisition timestamp, symbolic travelling phase or inferred charging history."
                    :"Transient endpoint: one original accepted publication. Sparse frame cadence can alias motion. Sign inventory does not count crossings between publications or establish bandwidth.");
                text.Append("Visual reference V: ").Append(Frame.VoltageReferenceVolts.ToString("G17",CultureInfo.InvariantCulture))
                    .Append(" V; I: ").Append(Frame.CurrentReferenceAmps.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" A.");
            }
            foreach(var row in Coverage) text.AppendLine(row.Describe());
            text.AppendLine();
            foreach(var finding in Findings)
            {
                text.Append('[').Append(finding.Code).Append("] ").AppendLine(finding.Target);
                text.AppendLine(finding.Detail);
                text.Append("Owner inspection: ").AppendLine(finding.OwnerAction);
            }
            text.AppendLine("No findings does not prove accuracy, correct geometry, device calibration, material fidelity or owner acceptance. Use the selected-target SI readout, exact geometry export and original analysis diagnostics together.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("kind,targets,voltage_unavailable,voltage_zero,voltage_positive,voltage_negative,current_undetermined,current_zero,current_positive,current_negative\n");
            foreach(var row in Coverage)
            {
                text.Append(row.Kind).Append(',').Append(row.Targets).Append(',').Append(row.VoltageUnavailable).Append(',')
                    .Append(row.ZeroVoltage).Append(',').Append(row.PositiveVoltage).Append(',').Append(row.NegativeVoltage).Append(',')
                    .Append(row.CurrentUndetermined).Append(',').Append(row.ZeroCurrent).Append(',').Append(row.PositiveCurrent).Append(',').Append(row.NegativeCurrent).Append('\n');
            }
            return text.ToString();
        }
    }
}
