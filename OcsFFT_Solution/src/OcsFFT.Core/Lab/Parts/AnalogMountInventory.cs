using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public enum AnalogMountRoute
    {
        NativeRetainedFootprint,
        FixedPackageWithOptionalBreakout,
        FixedPackageWithoutAutomaticBreakout,
        MovingConnectorNeedsIndependentHarness
    }
    public sealed class AnalogMountInventoryRow
    {
        public string Key { get; }
        public string Name { get; }
        public AnalogMountRoute Route { get; }
        public IReadOnlyList<string> Pins { get; }
        public bool HasCarrier { get; }
        public bool CanAttachRigidCarrier { get; }
        public string CarrierRefusal { get; }
        public double? CarrierLength { get; }
        public double? CarrierWidth { get; }
        public double? HeaderPitch { get; }
        public int? HeaderColumns { get; }
        public bool CanMoveAsRetainedAssembly { get; }
        public string DirectGeometry { get; }
        public string MovementBoundary { get; }
        public string EvidenceBoundary { get; }
        internal AnalogMountInventoryRow(AnalogCatalogEntry entry)
        {
            Key=entry.Key;
            Name=entry.Name;
            Pins=Array.AsReadOnly(entry.PinNames.ToArray());
            EvidenceBoundary="Source geometry inventory only; not an executed fit, rendered screenshot, electrical validation or manufacturer CAD certificate.";
            MovementBoundary="A valid retained world pose can be moved transactionally. Existing occupied contacts must be detached or reseated in exact holes; refusal retains the original document.";
            if(!entry.IsPhysical)
            {
                Route=AnalogMountRoute.NativeRetainedFootprint;
                HasCarrier=entry.Template.Footprint?.IsSmdCarrier==true;
                CanAttachRigidCarrier=false;
                CanMoveAsRetainedAssembly=false;
                CarrierRefusal="Existing native footprint route; separate retained-part carrier attachment does not apply.";
                DirectGeometry=entry.Template.Footprint==null
                    ?"No declared native footprint; do not infer a generic two-pin body."
                    :"Existing native "+entry.Template.Footprint.PackageId+"; fixed pitch (m): "+N(entry.Template.Footprint.PinPitchM);
                MovementBoundary="Existing native movement/insertion path; this inventory does not certify it by pretending it is a retained physical part.";
                return;
            }
            var part=entry.PhysicalPart;
            HasCarrier=part.Carrier!=null;
            CanMoveAsRetainedAssembly=true;
            var construction=part.Construction();
            if(construction.Instrumented?.Connector!=null)
            {
                Route=AnalogMountRoute.MovingConnectorNeedsIndependentHarness;
                CanAttachRigidCarrier=false;
                CarrierRefusal="Moving and fixed mated contacts cannot be soldered to a rigid ideal carrier without an explicit independent flexible harness model.";
                DirectGeometry="Actual mating geometry retained; moving endpoints cannot masquerade as fixed breadboard headers.";
                return;
            }
            var ends=part.Pins.Select(part.LocalEndpoint).ToArray();
            double minimum=ends.Min(p=>p.Z);
            double maximum=ends.Max(p=>p.Z);
            DirectGeometry="Actual fixed endpoint count: "+Pins.Count.ToString(CultureInfo.InvariantCulture)+
                "; z spread (m): "+N(maximum-minimum)+
                ". Direct seating still requires every real endpoint to fit distinct actual free holes.";
            try
            {
                var carrier=part.Carrier??DipBreakoutCarrier.Create(part);
                CanAttachRigidCarrier=true;
                CarrierLength=carrier.Length;
                CarrierWidth=carrier.Width;
                HeaderPitch=carrier.Pitch;
                HeaderColumns=carrier.Columns;
                CarrierRefusal="";
                Route=AnalogMountRoute.FixedPackageWithOptionalBreakout;
            }
            catch(ArgumentException error)
            {
                CanAttachRigidCarrier=false;
                CarrierRefusal=error.Message;
                Route=AnalogMountRoute.FixedPackageWithoutAutomaticBreakout;
            }
        }
        private static string N(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine(Name);
            text.Append("Exact library key: ").AppendLine(Key);
            text.Append("Mount route: ").AppendLine(Route.ToString());
            text.Append("Actual ordered pins: ").AppendLine(string.Join(", ",Pins));
            text.AppendLine(DirectGeometry);
            if(CanAttachRigidCarrier)
            {
                text.Append("Separate carrier outline (m): ").Append(N(CarrierLength.Value)).Append(" × ")
                    .AppendLine(N(CarrierWidth.Value));
                text.Append("Header pitch (m): ").AppendLine(N(HeaderPitch.Value));
                text.Append("Header columns per side: ").AppendLine(HeaderColumns.Value.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("Carrier geometry availability does not establish a free board fit. Full named pin mapping, copper-strip isolation, apertures, body clearance and actual insertion must be checked.");
            }
            else text.Append("Automatic carrier boundary: ").AppendLine(CarrierRefusal);
            text.AppendLine(MovementBoundary);
            text.AppendLine(EvidenceBoundary);
            return text.ToString();
        }
    }
    public sealed class AnalogMountInventory
    {
        public IReadOnlyList<AnalogMountInventoryRow> Rows { get; }
        public int NativeCount => Rows.Count(r=>r.Route==AnalogMountRoute.NativeRetainedFootprint);
        public int CarrierCapableCount => Rows.Count(r=>r.CanAttachRigidCarrier);
        public int MovingConnectorCount => Rows.Count(r=>r.Route==AnalogMountRoute.MovingConnectorNeedsIndependentHarness);
        private AnalogMountInventory(IEnumerable<AnalogCatalogEntry> entries)
        {
            if(entries==null) throw new ArgumentNullException(nameof(entries));
            var array=entries.ToArray();
            if(array.Length>1000||array.Any(e=>e==null))
                throw new ArgumentException("Bounded explicit nonnull existing library inventory required.");
            if(array.Select(e=>e.Key).Distinct(StringComparer.Ordinal).Count()!=array.Length)
                throw new ArgumentException("Repeated library rows cannot inflate mounting coverage.");
            Rows=Array.AsReadOnly(array.OrderBy(e=>e.Key,StringComparer.Ordinal)
                .Select(e=>new AnalogMountInventoryRow(e)).ToArray());
        }
        public static AnalogMountInventory Inspect(IEnumerable<AnalogCatalogEntry> entries)
        {
            return new AnalogMountInventory(entries);
        }
        public AnalogMountInventoryRow Require(string key)
        {
            return Rows.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Unknown exact mounting-inventory key: "+key);
        }
        public string Describe()
        {
            var text=new StringBuilder("Existing analog library mounting inventory\n");
            text.AppendLine("No insertion or solver operation has been performed. Rows are never marked passing merely because an adapter geometry can be constructed.");
            text.Append("Rows: ").AppendLine(Rows.Count.ToString(CultureInfo.InvariantCulture));
            text.Append("Native footprint routes: ").AppendLine(NativeCount.ToString(CultureInfo.InvariantCulture));
            text.Append("Rigid carrier-capable retained routes: ").AppendLine(CarrierCapableCount.ToString(CultureInfo.InvariantCulture));
            text.Append("Moving-connector harness boundaries: ").AppendLine(MovingConnectorCount.ToString(CultureInfo.InvariantCulture));
            foreach(var row in Rows)
                text.AppendLine().AppendLine(row.Describe());
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("library_key,name,mount_route,pin_count,ordered_pins,carrier_capable,carrier_length_m,carrier_width_m,carrier_refusal\n");
            string Quote(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
            string Number(double? value) => value.HasValue?value.Value.ToString("G17",CultureInfo.InvariantCulture):"";
            foreach(var row in Rows)
                text.Append(Quote(row.Key)).Append(',').Append(Quote(row.Name)).Append(',')
                    .Append(row.Route).Append(',').Append(row.Pins.Count.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(Quote(string.Join(" | ",row.Pins))).Append(',').Append(row.CanAttachRigidCarrier?"true":"false").Append(',')
                    .Append(Number(row.CarrierLength)).Append(',').Append(Number(row.CarrierWidth)).Append(',')
                    .Append(Quote(row.CarrierRefusal)).Append('\n');
            return text.ToString();
        }
    }
}
