// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / PartsVaultTests.cs
// ---------------------------------------------------------------------
// Verifies electronics inventory CRUD, SI engineering value parsing,
// resistor IEC 60062 colour-band + SMD marking decoding, BOM matching
// and atomic deduction, CSV/JSON persistence, and undo delete.
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;
using Enf.OcsFFT.Core.Inventory;

namespace Enf.OcsFFT.Core
{
    internal static class PartsVaultTests
    {
        public static void Run()
        {
            // 1. Engineering value parser (SI prefixes + shorthand)
            SelfTestHost.Check(Math.Abs(4700.0 - EngineeringValueParser.TryParseEngineeringValue("4k7")) <= 1e-6, "4k7 parses to 4700");
            SelfTestHost.Check(Math.Abs(4.7 - EngineeringValueParser.TryParseEngineeringValue("4R7")) <= 1e-6, "4R7 parses to 4.7");
            SelfTestHost.Check(Math.Abs(1e-7 - EngineeringValueParser.TryParseEngineeringValue("100nF")) <= 1e-12, "100nF parses to 1e-7");
            SelfTestHost.Check(Math.Abs(1e-5 - EngineeringValueParser.TryParseEngineeringValue("10uH")) <= 1e-10, "10uH parses to 1e-5");
            SelfTestHost.Check(Math.Abs(2.2e6 - EngineeringValueParser.TryParseEngineeringValue("2M2")) <= 1.0, "2M2 parses to 2.2M");
            SelfTestHost.Check(double.IsNaN(EngineeringValueParser.TryParseEngineeringValue("STM32H743")), "non-numeric MPN yields NaN");

            // 2. Resistor IEC 60062 color bands (4-band & 5-band) + SMD codes
            ResistorColorSpec r4 = EngineeringValueParser.ComputeResistorColorBands(4700.0, "±5%", false);
            SelfTestHost.Check(r4.Valid && r4.Bands.Length == 4
                && r4.Bands[0] == ResistorColorCode.Yellow
                && r4.Bands[1] == ResistorColorCode.Violet
                && r4.Bands[2] == ResistorColorCode.Red
                && r4.Bands[3] == ResistorColorCode.Gold
                && r4.SmdCode == "472",
                "4.7k 5% 4-band = Yellow-Violet-Red-Gold, SMD 472");

            ResistorColorSpec r5 = EngineeringValueParser.ComputeResistorColorBands(10000.0, "±1%", true);
            SelfTestHost.Check(r5.Valid && r5.Bands.Length == 5
                && r5.Bands[0] == ResistorColorCode.Brown
                && r5.Bands[1] == ResistorColorCode.Black
                && r5.Bands[2] == ResistorColorCode.Black
                && r5.Bands[3] == ResistorColorCode.Red
                && r5.Bands[4] == ResistorColorCode.Brown
                && r5.SmdCode == "1002",
                "10k 1% 5-band = Brown-Black-Black-Red-Brown, SMD 1002");

            // 3. Store CRUD + Stock In/Out + Undo Delete + Movement Ledger
            var store = new PartsVaultStore();
            InventoryPartItem added = store.AddPart(new InventoryPartItem
            {
                Category = PartCategory.Resistor,
                Name = "4.7k Precision",
                PartNumber = "RC0603FR-074K7L",
                Manufacturer = "Yageo",
                ValueText = "4k7",
                Tolerance = "±1%",
                PowerOrVoltageRating = "0.1W",
                Package = "0603",
                Location = "Rack A · Bin 2",
                Quantity = 20,
                MinStock = 5,
                UnitPrice = 0.02,
            }, "Initial bench stock");

            SelfTestHost.Check(!string.IsNullOrEmpty(added.Id) && !string.IsNullOrEmpty(added.Sku), "AddPart assigns Id and Sku");
            SelfTestHost.Check(Math.Abs(4700.0 - added.NormalizedValue) <= 1e-6, "AddPart parses NormalizedValue");

            SelfTestHost.Check(store.AdjustStock(added.Id, -16, "Prototype PCB"), "AdjustStock deducts 16");
            InventoryPartItem afterDeduct = store.GetById(added.Id);
            SelfTestHost.CheckEqual(4, afterDeduct.Quantity, "Quantity drops to 4");
            SelfTestHost.Check(afterDeduct.Health == StockHealth.LowStock, "Quantity <= MinStock triggers LowStock");

            // Update specs
            afterDeduct.Location = "Rack A · Bin 9";
            afterDeduct.Quantity = 25;
            SelfTestHost.Check(store.UpdatePart(afterDeduct, "Relocated & restocked"), "UpdatePart succeeds");
            SelfTestHost.CheckEqual("Rack A · Bin 9", store.GetById(added.Id).Location, "UpdatePart persists new location");

            // Delete & Undo
            SelfTestHost.Check(store.DeletePart(added.Id, "Cleanup test"), "DeletePart removes item");
            SelfTestHost.CheckEqual(0, store.PartCount, "PartCount is 0 after delete");
            SelfTestHost.Check(store.CanUndoDelete, "Undo stack available");
            InventoryPartItem restored = store.UndoLastDelete();
            SelfTestHost.Check(restored != null && store.PartCount == 1, "UndoLastDelete restores deleted part");

            // 4. Starter Kit, Query sort by engineering value, BOM Check & Deduction
            int seeded = store.SeedStarterLabKit(false);
            SelfTestHost.Check(seeded >= 15, "Starter lab kit seeds realistic electronics stock");

            List<InventoryPartItem> resistors = store.Query(null, PartCategory.Resistor, false, VaultSortField.EngineeringValue, false);
            SelfTestHost.Check(resistors.Count >= 4, "Query filters resistors");
            for (int i = 1; i < resistors.Count; i++)
            {
                SelfTestHost.Check(resistors[i - 1].NormalizedValue <= resistors[i].NormalizedValue,
                    "Resistors sorted numerically by Ohm value");
            }

            BomCheckReport bom = store.CheckBom("10k x5\n100nF x10\nSTM32H743IIT6 x1");
            SelfTestHost.Check(bom.AllSatisfied && bom.MatchedCount == 3, "BOM check matches all 3 lines");
            int deducted = store.DeductBom("10k x5\n100nF x10", "Lab filter board");
            SelfTestHost.CheckEqual(2, deducted, "DeductBom deducts 2 matched lines");

            // 5. JSON & CSV round-trip persistence
            string tempFile = Path.Combine(Path.GetTempPath(), "ocsfft_vault_test_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                int countBefore = store.PartCount;
                store.SaveToFile(tempFile);
                var reloaded = new PartsVaultStore();
                SelfTestHost.Check(reloaded.LoadFromFile(tempFile), "LoadFromFile succeeds");
                SelfTestHost.CheckEqual(countBefore, reloaded.PartCount, "JSON round-trip preserves all SKUs");

                string csv = reloaded.ExportCsv();
                var csvStore = new PartsVaultStore();
                int csvImported = csvStore.ImportCsv(csv, false);
                SelfTestHost.CheckEqual(countBefore, csvImported, "CSV round-trip imports all rows");
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }
    }
}
