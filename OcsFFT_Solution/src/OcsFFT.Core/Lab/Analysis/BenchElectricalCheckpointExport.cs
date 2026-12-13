using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Literal machine-readable exact record differences. In
    /// particular absent, undetermined and exact zero remain different.</summary>
    public static class BenchElectricalCheckpointExport
    {
        public static IReadOnlyDictionary<string,string> Create(BenchElectricalCheckpointComparison comparison)
        {
            if(comparison==null) throw new ArgumentNullException(nameof(comparison));
            var result=new SortedDictionary<string,string>(StringComparer.Ordinal);
            result.Add("comparison.txt",comparison.Describe());
            result.Add("comparison.csv",Csv(comparison));
            result.Add("comparison.json",Json(comparison));
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(result);
        }
        private static object Values(BenchElectricalVisualItem item)
        {
            if(item==null) return null;
            return new
            {
                id=item.Id,
                targetKind=item.TargetKind.ToString(),
                item.Orientation,
                item.VoltageVolts,
                item.CurrentAmps,
                voltageAvailable=item.VoltageVolts.HasValue,
                currentDetermined=item.CurrentAmps.HasValue,
                item.CurrentDirection,
                item.VoltagePolarity,
                item.CurrentLevel,
                item.VoltageLevel,
                item.Qualification
            };
        }
        private static object Pin(BenchElectricalVisualCheckpoint pin)
        {
            if(pin==null) return null;
            return new
            {
                localTrajectoryIdentity=pin.Epoch,
                pin.Label,
                sourceKind=pin.Frame.IsStaticOperatingPoint?"dc_operating_point":"transient_endpoint",
                physicalSeconds=pin.Frame.AcceptedPhysicalSeconds,
                phase=pin.Frame.IsStaticOperatingPoint?(double?)null:pin.Frame.Phase,
                symbolicPeriodSeconds=pin.Frame.IsStaticOperatingPoint?(double?)null:pin.Frame.SymbolicPeriodSeconds,
                pin.Frame.VoltageReferenceVolts,
                pin.Frame.CurrentReferenceAmps,
                pin.Frame.LastAcceptedBeforeFault,
                pin.Frame.MissingItems,
                pin.Frame.OmittedByLimit,
                presentation=new
                {
                    pin.Policy.Enabled,
                    pin.Policy.ShowCurrent,
                    pin.Policy.ShowVoltage,
                    pin.Policy.MotionRequested,
                    pin.Policy.MotionAllowed,
                    pin.Policy.SceneVisible,
                    pin.Policy.MappedTargets,
                    pin.Policy.VisibleMarkers,
                    pin.Policy.MissingGeometry
                }
            };
        }
        public static string Json(BenchElectricalCheckpointComparison comparison)
        {
            if(comparison==null) throw new ArgumentNullException(nameof(comparison));
            var targets=new List<object>();
            foreach(var row in comparison.Targets)
            {
                targets.Add(new
                {
                    row.Key,
                    before=Values(row.Before),
                    after=Values(row.After),
                    row.InventoryChanged,
                    row.VoltageChanged,
                    row.CurrentChanged,
                    row.OrientationChanged,
                    row.QualificationChanged,
                    visualMagnitudeChanged=row.GeometryMappingChanged
                });
            }
            return JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory exact display checkpoint comparison",
                version=1,
                relation=comparison.Relation.ToString(),
                before=Pin(comparison.Before),
                after=Pin(comparison.After),
                comparison.CanComparePhysicalTime,
                comparison.PhysicalSecondsDifference,
                comparison.SameElectricalValues,
                comparison.SameAcceptanceQualification,
                comparison.ChangedQualifications,
                comparison.SameVisualMapping,
                comparison.SameSymbolicPhase,
                comparison.SamePresentationPolicy,
                comparison.SameGeometryCounts,
                comparison.AddedTargets,
                comparison.RemovedTargets,
                comparison.ChangedVoltages,
                comparison.ChangedCurrents,
                comparison.ChangedOrientations,
                comparison.UnexpectedSameEndpointMutation,
                comparison.Summary,
                comparisonRule="Exact nullable published-record equality; no tolerance, interpolation, inferred crossings, accuracy or owner-pass certificate.",
                trajectoryRule="Identities are local to a window reset epoch; different identities do not define a physical interval.",
                geometryRule="Equal counts do not prove identical geometry. Use exact renderer geometry export for the current frame.",
                nullRule="An absent target is a null object. An undetermined value in a present target is a null number. Exact zero is numeric zero.",
                targets
            },new JsonSerializerOptions {WriteIndented=true});
        }
        public static string Csv(BenchElectricalCheckpointComparison comparison)
        {
            if(comparison==null) throw new ArgumentNullException(nameof(comparison));
            var text=new StringBuilder("target_key,before_present,after_present,before_V,before_I,after_V,after_I,before_orientation,after_orientation,inventory_changed,voltage_changed,current_changed,orientation_changed,visual_magnitude_changed\n");
            foreach(var row in comparison.Targets)
            {
                text.Append(Cell(row.Key));
                text.Append(',').Append(Bool(row.Before!=null));
                text.Append(',').Append(Bool(row.After!=null));
                text.Append(',').Append(Number(row.Before?.VoltageVolts));
                text.Append(',').Append(Number(row.Before?.CurrentAmps));
                text.Append(',').Append(Number(row.After?.VoltageVolts));
                text.Append(',').Append(Number(row.After?.CurrentAmps));
                text.Append(',').Append(Cell(row.Before?.Orientation));
                text.Append(',').Append(Cell(row.After?.Orientation));
                text.Append(',').Append(Bool(row.InventoryChanged));
                text.Append(',').Append(Bool(row.VoltageChanged));
                text.Append(',').Append(Bool(row.CurrentChanged));
                text.Append(',').Append(Bool(row.OrientationChanged));
                text.Append(',').Append(Bool(row.GeometryMappingChanged)).Append('\n');
            }
            return text.ToString();
        }
        private static string Number(double? value)
        {
            return value?.ToString("G17",CultureInfo.InvariantCulture)??"";
        }
        private static string Bool(bool value)
        {
            return value?"true":"false";
        }
        private static string Cell(string value)
        {
            return "\""+(value??"").Replace("\"","\"\"")+"\"";
        }
    }
}
