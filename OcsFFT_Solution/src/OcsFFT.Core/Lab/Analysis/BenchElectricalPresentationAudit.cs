using System;
using System.Collections.Generic;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Consistency checks between captured display policy and bounded
    /// scene counts. Does not claim visibility, geometry equality or accuracy.</summary>
    public sealed class BenchElectricalPresentationAudit
    {
        public BenchElectricalVisualFrame Frame { get; }
        public BenchElectricalPresentationPolicy Policy { get; }
        public int EligibleCurrentTargets { get; }
        public int EligibleVoltageTargets { get; }
        public int MaximumPossibleMarkers { get; }
        public int MinimumExpectedVoltageMarkers { get; }
        public bool EffectiveMotion { get; }
        public IReadOnlyList<string> Inconsistencies { get; }
        public IReadOnlyList<string> Explanations { get; }
        public BenchElectricalPresentationAudit(BenchElectricalVisualFrame frame,BenchElectricalPresentationPolicy policy)
        {
            Frame=frame;
            Policy=policy??throw new ArgumentNullException(nameof(policy));
            var issues=new List<string>();
            var notes=new List<string>();
            int current=0,voltage=0;
            if(frame!=null)
            {
                foreach(var item in frame.Items)
                {
                    if(item.CurrentAmps.HasValue&&item.CurrentAmps.Value!=0) current++;
                    if(item.VoltageVolts.HasValue&&item.VoltageVolts.Value!=0) voltage++;
                }
            }
            EligibleCurrentTargets=policy.ShowCurrent?current:0;
            EligibleVoltageTargets=policy.ShowVoltage?voltage:0;
            bool rendererActive=policy.Enabled&&policy.SceneVisible;
            EffectiveMotion=rendererActive&&policy.MotionRequested&&policy.MotionAllowed&&frame!=null&&!frame.IsStaticOperatingPoint;
            int count=frame?.Items.Count??0;
            int arrowUpper=3*Math.Min(EligibleCurrentTargets,policy.MappedTargets);
            int voltageUpper=Math.Min(EligibleVoltageTargets,policy.MappedTargets);
            MaximumPossibleMarkers=rendererActive?arrowUpper+voltageUpper:0;
            // Every mapped nonzero V target has a bar, even on a degenerate
            // route. No analogous lower bound is imposed for direction arrows:
            // a zero-length cable cannot have a meaningful tangent.
            MinimumExpectedVoltageMarkers=rendererActive?Math.Max(0,EligibleVoltageTargets-Math.Max(0,count-policy.MappedTargets)):0;
            if(policy.MappedTargets>count)
                issues.Add("Mapped target count exceeds this exact frame's inventory. Scene counts may belong to a different frame.");
            if(policy.MissingGeometry>count)
                issues.Add("Geometry refusal count exceeds the exact frame inventory.");
            if(rendererActive&&frame!=null&&policy.MappedTargets+policy.MissingGeometry>count)
                issues.Add("Mapped plus geometry-refused targets exceed the frame inventory; the categories must not overlap.");
            if(policy.VisibleMarkers>MaximumPossibleMarkers)
                issues.Add("Retained marker count exceeds the upper bound from nonzero known values and current display flags. Inspect stale/duplicate geometry or mismatched captured policy.");
            if(policy.VisibleMarkers<MinimumExpectedVoltageMarkers)
                issues.Add("Fewer total markers are retained than the minimum mapped nonzero voltage-bar count. Inspect scene rebuild and policy/frame identity.");
            if(!rendererActive&&(policy.MappedTargets!=0||policy.VisibleMarkers!=0))
                issues.Add("Disabled/hidden electrical renderer still reports retained glyphs or visible markers. Values may be retained, but overlay geometry should be cleared by policy.");
            if(frame==null&&(policy.MappedTargets>0||policy.VisibleMarkers>0||policy.MissingGeometry>0))
                issues.Add("Scene electrical inventory exists without a retained accepted display frame.");
            if(!policy.MotionRequested&&policy.MotionAllowed)
                issues.Add("Captured motion policy permits motion even though the global requested-motion flag is false.");
            if(frame==null)
                notes.Add("No frame: absence does not classify the circuit as zero, disconnected or successfully reset at the physical solver level.");
            else if(frame.IsStaticOperatingPoint)
                notes.Add("Static accepted DC point: effective travelling motion is always false, independent of the user's motion preference. No phase or physical acquisition time is manufactured.");
            else
                notes.Add("Transient symbolic motion is eligible only at accepted publications. Effective motion eligibility is not proof of frame cadence, an active timer or continuously moving particles.");
            if(!policy.Enabled)
                notes.Add("Global OFF: geometry is suppressed. A detached accepted DC observation or transient runtime may still exist independently of display state.");
            if(!policy.SceneVisible)
                notes.Add("Scene hidden/closed/minimized: electrical overlay geometry is suppressed; this does not itself pause the physical session.");
            if(!policy.ShowCurrent)
                notes.Add("Current display flag OFF: known nonzero currents remain in numeric/export data but do not require arrows.");
            if(!policy.ShowVoltage)
                notes.Add("Voltage display flag OFF: known terminal differences remain in numeric/export data but do not require bars.");
            if(policy.MotionRequested&&!policy.MotionAllowed)
                notes.Add("Requested motion is blocked by reduced-motion/visibility policy. Stationary direction arrows are intentional, not frozen electrical time evidence.");
            if(frame!=null&&frame.UndeterminedCurrentItems>0)
                notes.Add("Undetermined currents do not contribute to the eligible arrow inventory. They are not exact-zero observations.");
            if(frame!=null&&frame.KnownZeroCurrentItems>0)
                notes.Add("Exactly zero accepted currents have no directional arrow. No numerical significance threshold is inferred.");
            if(policy.MissingGeometry>0)
                notes.Add("Some targets have electrical values but no matched scene route/footprint. Inspect per-target renderer diagnostics rather than guessing geometry from connectivity.");
            if(rendererActive&&frame!=null&&policy.MappedTargets+policy.MissingGeometry<count)
                notes.Add("Some frame targets are neither mapped nor explicitly geometry-refused, for example before scene placements exist. Inspect renderer initialization; no completeness claim follows.");
            if(policy.VisibleMarkers==0&&EligibleCurrentTargets+EligibleVoltageTargets==0)
                notes.Add("No marker is numerically eligible under current flags. An empty overlay can be correct even when targets are mapped.");
            if(EffectiveMotion)
                notes.Add("Do not use apparent speed, travel length or strobing as a frequency, propagation velocity, charge-density or bandwidth measurement.");
            Inconsistencies=issues.AsReadOnly();
            Explanations=notes.AsReadOnly();
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine("CAPTURED ELECTRICAL PRESENTATION CONSISTENCY");
            text.AppendLine(Policy.Describe());
            text.Append("Source: ").AppendLine(Frame?.ClockLabel??"no retained frame");
            text.Append("Nonzero known current targets eligible under flags: ").AppendLine(EligibleCurrentTargets.ToString());
            text.Append("Nonzero known voltage targets eligible under flags: ").AppendLine(EligibleVoltageTargets.ToString());
            text.Append("Possible marker upper bound: ").AppendLine(MaximumPossibleMarkers.ToString());
            text.Append("Mapped voltage marker lower bound: ").AppendLine(MinimumExpectedVoltageMarkers.ToString());
            text.Append("Effective symbolic-motion eligibility: ").AppendLine(EffectiveMotion.ToString());
            text.AppendLine("Current implementation uses three arrows per eligible nondegenerate route and one bar per mapped nonzero voltage. Bounds use counts, not an assumed association between missing geometry and electrical quantities.");
            foreach(string issue in Inconsistencies) text.Append("INSPECT: ").AppendLine(issue);
            foreach(string note in Explanations) text.Append("Context: ").AppendLine(note);
            text.AppendLine("No inconsistency is a consistency observation only, not a runtime pass, owner acceptance, screenshot/occlusion check, correctness certificate or proof that all requested lab facilities are balanced.");
            return text.ToString();
        }
    }
}
