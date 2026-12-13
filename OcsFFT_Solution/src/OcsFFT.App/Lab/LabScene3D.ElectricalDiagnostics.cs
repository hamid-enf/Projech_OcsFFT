using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private void RefuseElectricalGeometry(BenchElectricalVisualItem item,string reason)
        {
            ElectricalUnrenderableItemCount++;
            _electricalGeometryRefusals[ElectricalKey(item)]=reason;
        }
        private string ElectricalMappingReason(BenchElectricalVisualItem item)
        {
            string key=ElectricalKey(item);
            if(_electricalGeometryRefusals.TryGetValue(key,out var reason)) return reason;
            if(_electricalGlyphs.ContainsKey(key)) return "Mapped to the cached rendered route/body axis; not inferred connectivity.";
            if(!_electricalEnabled) return "Electrical renderer is disabled by global/visibility policy.";
            if(_electricalPlacements==null) return "Scene placements have not been supplied.";
            return "No glyph retained for this frame; geometry is unavailable, not zero electrical signal.";
        }
        private string ElectricalCurrentMarkerReason(BenchElectricalVisualItem item,ElectricalGlyph glyph)
        {
            if(!_electricalCurrent) return "Current markers disabled by global preference.";
            if(!item.CurrentAmps.HasValue) return "Current undetermined; no arrow substituted.";
            if(item.CurrentAmps.Value==0) return "Exact accepted zero current; no directional arrow.";
            if(glyph==null) return "Electrical value present, but no matched geometry.";
            if(glyph.RouteLengthMetres<=0) return "Zero-length route; direction cannot be drawn.";
            if(!glyph.HasCurrentMarkers) return "Expected nonzero current marker is absent; inspect retained scene state.";
            return _electricalFrame.IsStaticOperatingPoint?"Stationary conventional-current direction at accepted DC point."
                :_electricalMotionAllowed?"Symbolic accepted-time phase; no wall-clock advancement.":"Stationary direction under reduced-motion/visibility policy.";
        }
        private string ElectricalVoltageMarkerReason(BenchElectricalVisualItem item,ElectricalGlyph glyph)
        {
            if(!_electricalVoltage) return "Voltage markers disabled by global preference.";
            if(!item.VoltageVolts.HasValue) return "Terminal voltage unavailable, not zero or earth voltage.";
            if(item.VoltageVolts.Value==0) return "Exact accepted zero terminal difference; no signed bar.";
            if(glyph==null) return "Electrical value present, but no matched geometry.";
            return glyph.HasVoltageMarker?"Signed terminal-difference bar with bounded magnitude mapping.":"Expected nonzero voltage bar is absent; inspect retained scene state.";
        }
        public string ElectricalPresentationDiagnostics(BenchElectricalVisualFrame pinned)
        {
            RequireElectricalDiagnosticFrame(pinned);
            var text=new StringBuilder();
            text.AppendLine("RETAINED ELECTRICAL PRESENTATION — exact frame identity");
            text.AppendLine(pinned.ClockLabel);
            text.Append("Renderer enabled: ").Append(_electricalEnabled).Append("; current: ").Append(_electricalCurrent)
                .Append("; voltage: ").Append(_electricalVoltage).Append("; motion policy: ").AppendLine(_electricalMotionAllowed.ToString());
            text.Append("Mapped: ").Append(ElectricalRenderedItemCount).Append("; refused geometry: ").Append(ElectricalUnrenderableItemCount)
                .Append("; shown markers: ").AppendLine(ElectricalVisibleMarkerCount.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("A mapped target can legitimately have no marker: exact zero, undetermined value or disabled quantity. Mapping, electrical availability and visible marker counts must not be conflated.");
            foreach(var item in pinned.Items)
            {
                _electricalGlyphs.TryGetValue(ElectricalKey(item),out var glyph);
                text.AppendLine();
                text.AppendLine(ElectricalKey(item));
                text.Append("Geometry: ").AppendLine(ElectricalMappingReason(item));
                text.Append("Current: ").AppendLine(ElectricalCurrentMarkerReason(item,glyph));
                text.Append("Voltage: ").AppendLine(ElectricalVoltageMarkerReason(item,glyph));
                if(glyph!=null)
                {
                    text.Append("Cached route length: ").Append(glyph.RouteLengthMetres.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" m");
                    text.Append("Actual marker count: ").AppendLine(glyph.MarkerCount.ToString(CultureInfo.InvariantCulture));
                }
            }
            text.AppendLine();
            text.AppendLine("This describes retained renderer state, not a screenshot, visibility through occlusion, camera projection, successful hit testing or physical field validation. Overlays are non-pickable; current/voltage markers do not create connections.");
            return text.ToString();
        }
        public string ElectricalPresentationDiagnosticsCsv(BenchElectricalVisualFrame pinned)
        {
            RequireElectricalDiagnosticFrame(pinned);
            var text=new StringBuilder("target_key,mapped,route_length_m,marker_count,current_markers,voltage_marker,mapping_reason,current_reason,voltage_reason\n");
            foreach(var item in pinned.Items)
            {
                _electricalGlyphs.TryGetValue(ElectricalKey(item),out var glyph);
                text.Append(DiagnosticCell(ElectricalKey(item))).Append(',').Append(glyph!=null?"true":"false").Append(',');
                if(glyph!=null) text.Append(glyph.RouteLengthMetres.ToString("G17",CultureInfo.InvariantCulture));
                text.Append(',');
                if(glyph!=null) text.Append(glyph.MarkerCount.ToString(CultureInfo.InvariantCulture));
                text.Append(',').Append(glyph!=null&&glyph.HasCurrentMarkers?"true":"false");
                text.Append(',').Append(glyph!=null&&glyph.HasVoltageMarker?"true":"false");
                text.Append(',').Append(DiagnosticCell(ElectricalMappingReason(item)));
                text.Append(',').Append(DiagnosticCell(ElectricalCurrentMarkerReason(item,glyph)));
                text.Append(',').Append(DiagnosticCell(ElectricalVoltageMarkerReason(item,glyph))).Append('\n');
            }
            return text.ToString();
        }
        private void RequireElectricalDiagnosticFrame(BenchElectricalVisualFrame pinned)
        {
            if(pinned==null||!ReferenceEquals(pinned,_electricalFrame))
                throw new ArgumentException("Renderer diagnostics unavailable for this frame identity: hidden, disabled, rebuilt without a frame or superseded. No historical geometry is guessed.");
        }
        private static string DiagnosticCell(string value)
        {
            return "\""+(value??"").Replace("\"","\"\"")+"\"";
        }
    }
}
