using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class AnalogMountInventoryTests
    {
        public static void Run()
        {
            CompleteExistingInventory();
            StableOrdering();
            NoDuplicates();
            ExactLookup();
            UnknownLookup();
            EmptyInventory();
            NullInventory();
            NullEntry();
            DuplicateEntry();
            NativeRoute();
            PhysicalRoute();
            ConnectorBoundary();
            AllPins();
            CarrierDimensions();
            SourceImmutable();
            PowerScope();
            DigitalScope();
            ReportLimits();
            CsvHeader();
            RepeatedInventory();
        }
        private static AnalogMountInventory Inventory()
        {
            return AnalogMountInventory.Inspect(new AnalogCatalog().Entries);
        }
        private static void CompleteExistingInventory()
        {
            var catalog=new AnalogCatalog();
            var inventory=AnalogMountInventory.Inspect(catalog.Entries);
            Check(inventory.Rows.Count==catalog.Entries.Count,"mount inventory includes each currently selectable analog row exactly once");
            Check(inventory.Rows.Count>0,"existing analog shelf is not replaced by empty coverage");
        }
        private static void StableOrdering()
        {
            var inventory=Inventory();
            Check(inventory.Rows.Select(r=>r.Key).SequenceEqual(inventory.Rows.Select(r=>r.Key).OrderBy(k=>k,StringComparer.Ordinal)),"mount inventory sorted by exact ordinal key");
        }
        private static void NoDuplicates()
        {
            var inventory=Inventory();
            Check(inventory.Rows.Select(r=>r.Key).Distinct(StringComparer.Ordinal).Count()==inventory.Rows.Count,"mount coverage cannot double-count library key");
        }
        private static void ExactLookup()
        {
            var inventory=Inventory();
            foreach(var row in inventory.Rows)
                Check(ReferenceEquals(inventory.Require(row.Key),row),"lookup returns exact existing row, not first member of family");
        }
        private static void UnknownLookup()
        {
            var inventory=Inventory();
            Reject(()=>inventory.Require("not.a.real.mount.key"),"unknown mounting key");
            Reject(()=>inventory.Require(null),"null mounting key");
        }
        private static void EmptyInventory()
        {
            var inventory=AnalogMountInventory.Inspect(Array.Empty<AnalogCatalogEntry>());
            Check(inventory.Rows.Count==0,"explicit empty selection stays empty");
            Check(inventory.NativeCount==0&&inventory.CarrierCapableCount==0&&inventory.MovingConnectorCount==0,"empty mounting summary has zero routes");
        }
        private static void NullInventory()
        {
            Reject(()=>AnalogMountInventory.Inspect(null),"null mounting inventory cannot silently choose complete catalog");
        }
        private static void NullEntry()
        {
            Reject(()=>AnalogMountInventory.Inspect(new AnalogCatalogEntry[] {null}),"null library row cannot be described as movable");
        }
        private static void DuplicateEntry()
        {
            var first=new AnalogCatalog().Entries.First();
            Reject(()=>AnalogMountInventory.Inspect(new[] {first,first}),"duplicate row cannot inflate component audit");
        }
        private static void NativeRoute()
        {
            var catalog=new AnalogCatalog();
            var inventory=AnalogMountInventory.Inspect(catalog.Entries);
            foreach(var entry in catalog.Entries.Where(e=>!e.IsPhysical))
            {
                var row=inventory.Require(entry.Key);
                Check(row.Route==AnalogMountRoute.NativeRetainedFootprint,"native model stays on native placement route");
                Check(!row.CanMoveAsRetainedAssembly,"native path not falsely certified by retained motion implementation");
                Check(!row.CanAttachRigidCarrier,"native body not converted to retained law just to add generic adapter");
            }
        }
        private static void PhysicalRoute()
        {
            var catalog=new AnalogCatalog();
            var inventory=AnalogMountInventory.Inspect(catalog.Entries);
            foreach(var entry in catalog.Entries.Where(e=>e.IsPhysical))
            {
                var row=inventory.Require(entry.Key);
                Check(row.CanMoveAsRetainedAssembly,"retained model has actual transactional movement route");
                Check(row.Route!=AnalogMountRoute.NativeRetainedFootprint,"retained package cannot masquerade as native two-pin footprint");
                Check(row.CanAttachRigidCarrier||!string.IsNullOrWhiteSpace(row.CarrierRefusal),"unsupported automatic adaptation has explicit reason");
            }
        }
        private static void ConnectorBoundary()
        {
            var catalog=new AnalogCatalog();
            var inventory=AnalogMountInventory.Inspect(catalog.Entries);
            foreach(var entry in catalog.Entries.Where(e=>e.PhysicalPart?.Construction().Instrumented?.Connector!=null))
            {
                var row=inventory.Require(entry.Key);
                Check(row.Route==AnalogMountRoute.MovingConnectorNeedsIndependentHarness,"moving connector has explicit harness boundary");
                Check(!row.CanAttachRigidCarrier,"moving mated contacts cannot be rigidly soldered to fixed headers");
                Check(row.CarrierRefusal.Contains("moving",StringComparison.OrdinalIgnoreCase),"connector boundary explained instead of silently skipped");
            }
        }
        private static void AllPins()
        {
            var catalog=new AnalogCatalog();
            var inventory=AnalogMountInventory.Inspect(catalog.Entries);
            foreach(var entry in catalog.Entries)
                Check(inventory.Require(entry.Key).Pins.SequenceEqual(entry.PinNames),"mount row preserves entire actual ordered terminal inventory");
        }
        private static void CarrierDimensions()
        {
            foreach(var row in Inventory().Rows.Where(r=>r.CanAttachRigidCarrier))
            {
                Check(row.CarrierLength>0&&row.CarrierWidth>0,"carrier-capable row includes actual positive PCB dimensions");
                Check(row.HeaderPitch==DipBreakoutCarrier.StandardPitch,"unattached default inventory uses explicit standard header pitch");
                Check(row.HeaderColumns==(row.Pins.Count+1)/2,"complete terminal inventory determines DIP column count");
            }
        }
        private static void SourceImmutable()
        {
            var entry=new AnalogCatalog().Entries.First(e=>e.IsPhysical);
            string before=Bytes(entry.PhysicalPart);
            AnalogMountInventory.Inspect(new[] {entry});
            Check(Bytes(entry.PhysicalPart)==before,"mounting inspection cannot rewrite catalog body or constitutive record");
            Check(entry.PhysicalPart.Carrier==null,"catalog inspection does not attach adapters as a side effect");
        }
        private static void PowerScope()
        {
            var catalog=new AnalogCatalog();
            var inventory=AnalogMountInventory.Inspect(catalog.Entries);
            foreach(var function in new[] {GeneralIcFunction.ExternalRampPwm,GeneralIcFunction.HBridgeDriver,
                GeneralIcFunction.FloatingPowerSwitch,GeneralIcFunction.PiecewisePowerRectifier})
            {
                var entry=catalog.Entries.Single(e=>e.PhysicalPart?.Construction().Analog?.GeneralIc?.Function==function);
                Check(inventory.Require(entry.Key).CanAttachRigidCarrier,"existing analog power function participates in carrier inventory: "+function);
            }
        }
        private static void DigitalScope()
        {
            if(!CircuitLabScope.AnalogOnly) return;
            var catalog=new AnalogCatalog();
            Check(!catalog.Entries.Any(e=>e.PhysicalPart?.Construction().Analog?.GeneralIc?.Function==GeneralIcFunction.ParallelAdc8),"mount inventory does not reopen deferred converter scope");
            Check(!catalog.Entries.Any(e=>e.PhysicalPart?.Construction().Analog?.GeneralIc?.Function==GeneralIcFunction.SpiSram256),"mount inventory does not reopen deferred serial-memory scope");
        }
        private static void ReportLimits()
        {
            string report=Inventory().Describe();
            Check(report.Contains("not an executed fit"),"mount inventory does not claim executed seating acceptance");
            Check(report.Contains("No insertion or solver operation"),"mount inventory states inspection-only operation");
        }
        private static void CsvHeader()
        {
            string csv=Inventory().Csv();
            Check(csv.StartsWith("library_key,name,mount_route,pin_count,ordered_pins,carrier_capable"),"CSV carries exact identity, pin count and explicit capability fields");
            Check(csv.Contains("carrier_refusal"),"CSV retains explicit unsupported boundary");
        }
        private static void RepeatedInventory()
        {
            Check(Inventory().Csv()==Inventory().Csv(),"repeated source inventory yields deterministic CSV");
            Check(Inventory().Describe()==Inventory().Describe(),"repeated source inventory yields deterministic route review");
        }
    }
}
