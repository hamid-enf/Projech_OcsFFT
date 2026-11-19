// =====================================================================
// ENF OcsFFT — Core / Inventory / PartsVaultEngine.cs
// ---------------------------------------------------------------------------
// Electronics component inventory, warehouse bin tracking, engineering SI
// value parsing (4k7, 4R7, 100nF, 10uH), IEC 60062 resistor colour-band &
// SMD marking decoder, BOM availability verification/deduction, CSV/JSON
// persistence, and stock movement audit ledger.
//
// Zero WPF dependencies — compiles identically on net472 (C# 7.3) & net10.0.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Inventory
{
    public enum PartCategory
    {
        Resistor = 0,
        Capacitor = 1,
        Inductor = 2,
        Semiconductor = 3,
        IcAndMcu = 4,
        ConnectorAndMech = 5,
        ModuleAndSensor = 6,
        Other = 7,
    }

    public enum StockHealth
    {
        Healthy = 0,
        LowStock = 1,
        OutOfStock = 2,
    }

    public enum MovementKind
    {
        Created = 0,
        StockIn = 1,
        StockOut = 2,
        Edited = 3,
        Deleted = 4,
        Restored = 5,
        BomDeduct = 6,
        Imported = 7,
    }

    public enum VaultSortField
    {
        Sku = 0,
        Category = 1,
        Name = 2,
        EngineeringValue = 3,
        Package = 4,
        Location = 5,
        Quantity = 6,
        UpdatedUtc = 7,
    }

    public sealed class CategorySpecProfile
    {
        public PartCategory Category { get; set; }
        public string DisplayName { get; set; }
        public string ShortBadge { get; set; }
        public string AccentHex { get; set; }
        public string ValueLabel { get; set; }
        public string ToleranceLabel { get; set; }
        public string RatingLabel { get; set; }
        public string SecondaryLabel { get; set; }
        public string ValuePlaceholder { get; set; }
        public string[] SuggestedPackages { get; set; }
    }

    public enum ResistorColorCode
    {
        Black = 0,
        Brown = 1,
        Red = 2,
        Orange = 3,
        Yellow = 4,
        Green = 5,
        Blue = 6,
        Violet = 7,
        Grey = 8,
        White = 9,
        Gold = 10,
        Silver = 11,
        None = 12,
    }

    public sealed class ResistorColorSpec
    {
        public bool Valid { get; set; }
        public bool IsFiveBand { get; set; }
        public ResistorColorCode[] Bands { get; set; }
        public string[] BandNames { get; set; }
        public string SmdCode { get; set; }
        public string Summary { get; set; }
    }

    public sealed class InventoryPartItem
    {
        public string Id { get; set; }
        public string Sku { get; set; }
        public string Name { get; set; }
        public PartCategory Category { get; set; }
        public string PartNumber { get; set; }
        public string Manufacturer { get; set; }
        public string ValueText { get; set; }
        public double NormalizedValue { get; set; }
        public string Tolerance { get; set; }
        public string PowerOrVoltageRating { get; set; }
        public string SecondarySpec { get; set; }
        public string Package { get; set; }
        public string Location { get; set; }
        public int Quantity { get; set; }
        public int MinStock { get; set; }
        public double UnitPrice { get; set; }
        public string Notes { get; set; }
        public string CreatedUtc { get; set; }
        public string UpdatedUtc { get; set; }

        public StockHealth Health
        {
            get
            {
                if (Quantity <= 0) return StockHealth.OutOfStock;
                if (MinStock > 0 && Quantity <= MinStock) return StockHealth.LowStock;
                return StockHealth.Healthy;
            }
        }

        public InventoryPartItem Clone()
        {
            return new InventoryPartItem
            {
                Id = Id,
                Sku = Sku,
                Name = Name,
                Category = Category,
                PartNumber = PartNumber,
                Manufacturer = Manufacturer,
                ValueText = ValueText,
                NormalizedValue = NormalizedValue,
                Tolerance = Tolerance,
                PowerOrVoltageRating = PowerOrVoltageRating,
                SecondarySpec = SecondarySpec,
                Package = Package,
                Location = Location,
                Quantity = Quantity,
                MinStock = MinStock,
                UnitPrice = UnitPrice,
                Notes = Notes,
                CreatedUtc = CreatedUtc,
                UpdatedUtc = UpdatedUtc,
            };
        }
    }

    public sealed class InventoryMovement
    {
        public string TimestampUtc { get; set; }
        public string PartId { get; set; }
        public string Sku { get; set; }
        public string PartName { get; set; }
        public MovementKind Kind { get; set; }
        public int Delta { get; set; }
        public int NewQuantity { get; set; }
        public string Reason { get; set; }
    }

    public sealed class VaultSummary
    {
        public int TotalSkus { get; set; }
        public int TotalUnits { get; set; }
        public int LowStockCount { get; set; }
        public int OutOfStockCount { get; set; }
        public double TotalEstimatedValue { get; set; }
        public Dictionary<PartCategory, int> SkuCountByCategory { get; set; }
        public Dictionary<PartCategory, int> UnitsByCategory { get; set; }
    }

    public sealed class BomLineStatus
    {
        public string RawLine { get; set; }
        public string RequestedQuery { get; set; }
        public int RequestedQty { get; set; }
        public InventoryPartItem MatchedPart { get; set; }
        public int AvailableQty { get; set; }
        public bool IsAvailable { get { return MatchedPart != null && AvailableQty >= RequestedQty; } }
        public string StatusText { get; set; }
    }

    public sealed class BomCheckReport
    {
        public List<BomLineStatus> Lines { get; set; }
        public int MatchedCount { get; set; }
        public int ShortCount { get; set; }
        public int MissingCount { get; set; }
        public bool AllSatisfied { get { return ShortCount == 0 && MissingCount == 0 && Lines.Count > 0; } }
    }

    public static class EngineeringValueParser
    {
        private static readonly CategorySpecProfile[] Profiles =
        {
            new CategorySpecProfile
            {
                Category = PartCategory.Resistor,
                DisplayName = "Resistors",
                ShortBadge = "RES",
                AccentHex = "#FF4EC9D4",
                ValueLabel = "Resistance (e.g. 10k, 4R7, 49.9)",
                ToleranceLabel = "Tolerance (e.g. ±1%, ±0.1%)",
                RatingLabel = "Power Rating (e.g. 0.25W, 0.1W)",
                SecondaryLabel = "TCR / Material (e.g. 50ppm Metal Film)",
                ValuePlaceholder = "10kΩ",
                SuggestedPackages = new[] { "0402", "0603", "0805", "1206", "Axial 1/4W", "Axial 1/2W", "TO-220" },
            },
            new CategorySpecProfile
            {
                Category = PartCategory.Capacitor,
                DisplayName = "Capacitors",
                ShortBadge = "CAP",
                AccentHex = "#FFF0B458",
                ValueLabel = "Capacitance (e.g. 100nF, 22uF, 10pF)",
                ToleranceLabel = "Tolerance (e.g. ±5%, ±10%, ±20%)",
                RatingLabel = "Rated Voltage (e.g. 16V, 50V, 400V)",
                SecondaryLabel = "Dielectric / ESR (e.g. X7R, C0G/NP0, Low-ESR)",
                ValuePlaceholder = "100nF",
                SuggestedPackages = new[] { "0402", "0603", "0805", "1206", "Radial 5x11", "Radial 10x16", "SMD Can" },
            },
            new CategorySpecProfile
            {
                Category = PartCategory.Inductor,
                DisplayName = "Inductors & Chokes",
                ShortBadge = "IND",
                AccentHex = "#FFC586C0",
                ValueLabel = "Inductance (e.g. 10uH, 100nH, 2.2mH)",
                ToleranceLabel = "Tolerance (e.g. ±10%, ±20%)",
                RatingLabel = "Saturation Current Isat (e.g. 2.5A, 6A)",
                SecondaryLabel = "DCR / SRF (e.g. DCR 45mΩ · Shielded)",
                ValuePlaceholder = "10µH",
                SuggestedPackages = new[] { "0402", "0603", "0805", "SMD 4x4", "SMD 6x6", "SMD 12x12", "Toroid" },
            },
            new CategorySpecProfile
            {
                Category = PartCategory.Semiconductor,
                DisplayName = "Diodes & Transistors",
                ShortBadge = "SEMI",
                AccentHex = "#FF5FBF87",
                ValueLabel = "Type / Key Spec (e.g. N-MOSFET 55V 47A)",
                ToleranceLabel = "Polarity / Channel (e.g. N-Ch, Schottky)",
                RatingLabel = "Max Voltage / Current (e.g. 40V / 3A)",
                SecondaryLabel = "Rds(on) / Vf / hFE (e.g. 17mΩ @ 5V)",
                ValuePlaceholder = "N-MOSFET 55V",
                SuggestedPackages = new[] { "SOT-23", "SOT-223", "SMA", "SMB", "SOD-123", "TO-220", "DPAK" },
            },
            new CategorySpecProfile
            {
                Category = PartCategory.IcAndMcu,
                DisplayName = "ICs, Op-Amps & MCUs",
                ShortBadge = "IC",
                AccentHex = "#FF3F8CFF",
                ValueLabel = "Function / Core (e.g. 480MHz Cortex-M7)",
                ToleranceLabel = "Supply Rail (e.g. 3.3V, ±15V, 5V)",
                RatingLabel = "Speed / Current / Bits (e.g. 16-bit, 1A)",
                SecondaryLabel = "Bus / Interface (e.g. SPI/I2C/USB-HS)",
                ValuePlaceholder = "Cortex-M7 480MHz",
                SuggestedPackages = new[] { "SOIC-8", "SOIC-16", "TSSOP-14", "QFN-32", "LQFP-64", "LQFP-176", "DIP-8" },
            },
            new CategorySpecProfile
            {
                Category = PartCategory.ConnectorAndMech,
                DisplayName = "Connectors & Crystals",
                ShortBadge = "CONN",
                AccentHex = "#FFE08B58",
                ValueLabel = "Key Spec / Freq (e.g. 50Ω RF, 25MHz)",
                ToleranceLabel = "Pitch / Stability (e.g. 2.54mm, ±20ppm)",
                RatingLabel = "Current / Load (e.g. 3A, 18pF)",
                SecondaryLabel = "Pins / Mount (e.g. 2x20P Edge, SMD)",
                ValuePlaceholder = "50Ω SMA Edge",
                SuggestedPackages = new[] { "Edge-Mount", "2.54mm THT", "1.27mm SMD", "HC-49S", "SMD 3225", "USB-C" },
            },
            new CategorySpecProfile
            {
                Category = PartCategory.ModuleAndSensor,
                DisplayName = "Modules & Sensors",
                ShortBadge = "MOD",
                AccentHex = "#FF7CC4FF",
                ValueLabel = "Measurement / Function (e.g. 6-Axis IMU)",
                ToleranceLabel = "Supply Voltage (e.g. 3.3V-5V)",
                RatingLabel = "Range / Accuracy (e.g. ±16g / ±2000dps)",
                SecondaryLabel = "Protocol (e.g. I2C / SPI / UART)",
                ValuePlaceholder = "6-Axis IMU",
                SuggestedPackages = new[] { "Breakout", "LGA-14", "DIN-Rail", "Shield Can", "Module" },
            },
            new CategorySpecProfile
            {
                Category = PartCategory.Other,
                DisplayName = "Other / Hardware",
                ShortBadge = "MISC",
                AccentHex = "#FF9A9DA8",
                ValueLabel = "Primary Spec / Value",
                ToleranceLabel = "Grade / Tolerance",
                RatingLabel = "Rating",
                SecondaryLabel = "Attributes",
                ValuePlaceholder = "M3x10 Brass",
                SuggestedPackages = new[] { "Bulk", "Tray", "Reel", "Box", "Bag" },
            },
        };

        public static IReadOnlyList<CategorySpecProfile> AllProfiles
        {
            get { return Profiles; }
        }

        public static CategorySpecProfile GetProfile(PartCategory category)
        {
            for (int i = 0; i < Profiles.Length; i++)
            {
                if (Profiles[i].Category == category) return Profiles[i];
            }
            return Profiles[Profiles.Length - 1];
        }

        /// <summary>
        /// Parses engineering values such as "10k", "4k7", "4R7", "100nF",
        /// "22uF", "2M2", "49.9Ω", "10uH", "330p", "25MHz".
        /// Returns NaN if the string does not represent a numeric quantity.
        /// </summary>
        public static double TryParseEngineeringValue(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return double.NaN;
            string s = raw.Trim();

            // Remove common trailing unit words so "100nF", "10uH", "49.9Ohm", "25MHz" reduce cleanly.
            s = s.Replace("µ", "u").Replace("μ", "u")
                 .Replace("Ω", "R").Replace("ohm", "R").Replace("Ohm", "R").Replace("OHM", "R")
                 .Replace("Hz", "").Replace("hz", "")
                 .Replace(" ", "");

            // Strip trailing unit letters F (Farad) or H (Henry) if preceded by prefix or digit
            if (s.Length >= 2 && (s[s.Length - 1] == 'F' || s[s.Length - 1] == 'H'))
            {
                char prev = s[s.Length - 2];
                if (char.IsDigit(prev) || IsSiMultiplierChar(prev))
                {
                    s = s.Substring(0, s.Length - 1);
                }
            }

            // Look for shorthand like 4k7, 4R7, 2M2, 1u5, 10n5, 3p3
            int prefixPos = -1;
            char prefixChar = '\0';
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (IsSiMultiplierChar(ch) || ch == 'R' || ch == 'r')
                {
                    prefixPos = i;
                    prefixChar = ch;
                    break;
                }
            }

            double multiplier = 1.0;
            string numericText = s;
            if (prefixPos >= 0)
            {
                multiplier = MultiplierForChar(prefixChar);
                string left = s.Substring(0, prefixPos);
                string right = prefixPos + 1 < s.Length ? s.Substring(prefixPos + 1) : string.Empty;

                // Strip trailing non-digit unit characters on right (like "kOhm" -> right already "R" or "")
                StringBuilder digitsRight = new StringBuilder();
                for (int i = 0; i < right.Length; i++)
                {
                    if (char.IsDigit(right[i])) digitsRight.Append(right[i]);
                    else break;
                }

                if (left.Length == 0) return double.NaN;
                if (digitsRight.Length > 0 && left.IndexOf('.') < 0)
                {
                    numericText = left + "." + digitsRight.ToString();
                }
                else
                {
                    numericText = left;
                }
            }

            double baseVal;
            if (!double.TryParse(numericText, NumberStyles.Float, CultureInfo.InvariantCulture, out baseVal))
            {
                return double.NaN;
            }
            if (double.IsNaN(baseVal) || double.IsInfinity(baseVal)) return double.NaN;
            return baseVal * multiplier;
        }

        private static bool IsSiMultiplierChar(char ch)
        {
            return ch == 'p' || ch == 'n' || ch == 'u' || ch == 'm' ||
                   ch == 'k' || ch == 'K' || ch == 'M' || ch == 'G';
        }

        private static double MultiplierForChar(char ch)
        {
            switch (ch)
            {
                case 'p': return 1e-12;
                case 'n': return 1e-9;
                case 'u': return 1e-6;
                case 'm': return 1e-3;
                case 'k':
                case 'K': return 1e3;
                case 'M': return 1e6;
                case 'G': return 1e9;
                case 'R':
                case 'r':
                default: return 1.0;
            }
        }

        public static string FormatOhmsCompact(double ohms)
        {
            if (double.IsNaN(ohms) || ohms <= 0) return "-";
            if (ohms >= 1e6) return (ohms / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MΩ";
            if (ohms >= 1e3) return (ohms / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kΩ";
            if (ohms >= 1.0) return ohms.ToString("0.###", CultureInfo.InvariantCulture) + " Ω";
            return (ohms * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " mΩ";
        }

        /// <summary>
        /// Decodes an Ohm value into IEC 60062 4-band or 5-band resistor color rings
        /// plus standard 3-digit / 4-digit SMD marking.
        /// </summary>
        public static ResistorColorSpec ComputeResistorColorBands(double ohms, string toleranceText, bool fiveBand)
        {
            var spec = new ResistorColorSpec
            {
                IsFiveBand = fiveBand,
                Bands = new ResistorColorCode[0],
                BandNames = new string[0],
                SmdCode = "--",
                Summary = "Enter a valid resistance value (e.g. 4.7k, 10k, 49.9)",
                Valid = false,
            };

            if (double.IsNaN(ohms) || ohms < 0.01 || ohms > 999e6)
            {
                return spec;
            }

            ResistorColorCode tolBand = ToleranceToColor(toleranceText, fiveBand);
            int sigDigits = fiveBand ? 3 : 2;

            // Scale ohms into [10^(sigDigits-1) .. 10^sigDigits - 1] * 10^exp
            double minMantissa = sigDigits == 3 ? 100.0 : 10.0;
            double maxMantissa = sigDigits == 3 ? 999.5 : 99.5;
            int exp = 0;
            double mantissa = ohms;

            while (mantissa >= maxMantissa && exp < 9)
            {
                mantissa /= 10.0;
                exp++;
            }
            while (mantissa < minMantissa && exp > -2)
            {
                mantissa *= 10.0;
                exp--;
            }

            int rounded = (int)Math.Round(mantissa);
            int maxInt = sigDigits == 3 ? 999 : 99;
            if (rounded > maxInt)
            {
                rounded /= 10;
                exp++;
            }

            ResistorColorCode multColor = MultiplierExpToColor(exp);
            if (multColor == ResistorColorCode.None)
            {
                return spec;
            }

            if (fiveBand)
            {
                int d1 = (rounded / 100) % 10;
                int d2 = (rounded / 10) % 10;
                int d3 = rounded % 10;
                spec.Bands = new[]
                {
                    (ResistorColorCode)d1,
                    (ResistorColorCode)d2,
                    (ResistorColorCode)d3,
                    multColor,
                    tolBand,
                };
            }
            else
            {
                int d1 = (rounded / 10) % 10;
                int d2 = rounded % 10;
                spec.Bands = new[]
                {
                    (ResistorColorCode)d1,
                    (ResistorColorCode)d2,
                    multColor,
                    tolBand,
                };
            }

            spec.BandNames = new string[spec.Bands.Length];
            for (int i = 0; i < spec.Bands.Length; i++)
            {
                spec.BandNames[i] = ColorName(spec.Bands[i]);
            }

            spec.SmdCode = ComputeSmdResistorCode(ohms, fiveBand);
            spec.Valid = true;
            spec.Summary = string.Join(" · ", spec.BandNames) + "   |   SMD: " + spec.SmdCode;
            return spec;
        }

        private static string ComputeSmdResistorCode(double ohms, bool fourDigit)
        {
            if (ohms < 10.0)
            {
                string s = ohms.ToString("0.##", CultureInfo.InvariantCulture).Replace(".", "R");
                return s;
            }
            if (ohms < 100.0 && fourDigit)
            {
                return ohms.ToString("0.#", CultureInfo.InvariantCulture).Replace(".", "R");
            }

            int sig = fourDigit ? 3 : 2;
            double lo = sig == 3 ? 100.0 : 10.0;
            double hi = sig == 3 ? 999.5 : 99.5;
            int exp = 0;
            double m = ohms;
            while (m >= hi && exp < 9) { m /= 10.0; exp++; }
            while (m < lo && exp > 0) { m *= 10.0; exp--; }
            int r = (int)Math.Round(m);
            if (r > (sig == 3 ? 999 : 99)) { r /= 10; exp++; }
            return r.ToString(CultureInfo.InvariantCulture) + exp.ToString(CultureInfo.InvariantCulture);
        }

        private static ResistorColorCode MultiplierExpToColor(int exp)
        {
            switch (exp)
            {
                case -2: return ResistorColorCode.Silver;
                case -1: return ResistorColorCode.Gold;
                case 0: return ResistorColorCode.Black;
                case 1: return ResistorColorCode.Brown;
                case 2: return ResistorColorCode.Red;
                case 3: return ResistorColorCode.Orange;
                case 4: return ResistorColorCode.Yellow;
                case 5: return ResistorColorCode.Green;
                case 6: return ResistorColorCode.Blue;
                case 7: return ResistorColorCode.Violet;
                case 8: return ResistorColorCode.Grey;
                case 9: return ResistorColorCode.White;
                default: return ResistorColorCode.None;
            }
        }

        private static ResistorColorCode ToleranceToColor(string tol, bool fiveBand)
        {
            if (!string.IsNullOrWhiteSpace(tol))
            {
                string t = tol.Replace("±", "").Replace("%", "").Trim();
                if (t == "0.05") return ResistorColorCode.Grey;
                if (t == "0.1") return ResistorColorCode.Violet;
                if (t == "0.25") return ResistorColorCode.Blue;
                if (t == "0.5") return ResistorColorCode.Green;
                if (t == "1") return ResistorColorCode.Brown;
                if (t == "2") return ResistorColorCode.Red;
                if (t == "5") return ResistorColorCode.Gold;
                if (t == "10") return ResistorColorCode.Silver;
            }
            return fiveBand ? ResistorColorCode.Brown : ResistorColorCode.Gold;
        }

        public static string ColorName(ResistorColorCode c)
        {
            switch (c)
            {
                case ResistorColorCode.Black: return "Black";
                case ResistorColorCode.Brown: return "Brown";
                case ResistorColorCode.Red: return "Red";
                case ResistorColorCode.Orange: return "Orange";
                case ResistorColorCode.Yellow: return "Yellow";
                case ResistorColorCode.Green: return "Green";
                case ResistorColorCode.Blue: return "Blue";
                case ResistorColorCode.Violet: return "Violet";
                case ResistorColorCode.Grey: return "Grey";
                case ResistorColorCode.White: return "White";
                case ResistorColorCode.Gold: return "Gold";
                case ResistorColorCode.Silver: return "Silver";
                default: return "None";
            }
        }

        public static string ColorHex(ResistorColorCode c)
        {
            switch (c)
            {
                case ResistorColorCode.Black: return "#FF18181B";
                case ResistorColorCode.Brown: return "#FF7C4624";
                case ResistorColorCode.Red: return "#FFDC2626";
                case ResistorColorCode.Orange: return "#FFF97316";
                case ResistorColorCode.Yellow: return "#FFFACC15";
                case ResistorColorCode.Green: return "#FF16A34A";
                case ResistorColorCode.Blue: return "#FF2563EB";
                case ResistorColorCode.Violet: return "#FF9333EA";
                case ResistorColorCode.Grey: return "#FF6B7280";
                case ResistorColorCode.White: return "#FFF8FAFC";
                case ResistorColorCode.Gold: return "#FFD4AF37";
                case ResistorColorCode.Silver: return "#FFC0C7D0";
                default: return "#00000000";
            }
        }
    }

    /// <summary>
    /// Thread-safe persistent electronic parts inventory store with CRUD,
    /// undo-delete stack, movement audit ledger, BOM verification/deduction,
    /// CSV import/export, and JSON persistence via <see cref="Json"/>.
    /// </summary>
    public sealed class PartsVaultStore
    {
        private readonly object _gate = new object();
        private readonly List<InventoryPartItem> _parts = new List<InventoryPartItem>();
        private readonly List<InventoryMovement> _movements = new List<InventoryMovement>();
        private readonly Stack<InventoryPartItem> _deletedUndo = new Stack<InventoryPartItem>();
        private int _nextIdSeq = 1;

        public int PartCount { get { lock (_gate) { return _parts.Count; } } }
        public int MovementCount { get { lock (_gate) { return _movements.Count; } } }
        public bool CanUndoDelete { get { lock (_gate) { return _deletedUndo.Count > 0; } } }

        public InventoryPartItem GetById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_gate)
            {
                for (int i = 0; i < _parts.Count; i++)
                {
                    if (string.Equals(_parts[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        return _parts[i].Clone();
                    }
                }
                return null;
            }
        }

        public InventoryPartItem AddPart(InventoryPartItem draft, string reason = "Initial stock")
        {
            if (draft == null) throw new ArgumentNullException("draft");
            lock (_gate)
            {
                string now = NowUtcIso();
                InventoryPartItem item = draft.Clone();
                if (string.IsNullOrWhiteSpace(item.Id))
                {
                    item.Id = GenerateNextIdUnlocked();
                }
                if (string.IsNullOrWhiteSpace(item.Sku))
                {
                    item.Sku = GenerateSkuUnlocked(item.Category);
                }
                item.Name = (item.Name ?? string.Empty).Trim();
                if (item.Name.Length == 0)
                {
                    item.Name = string.IsNullOrWhiteSpace(item.PartNumber)
                        ? item.Sku
                        : item.PartNumber.Trim();
                }
                item.PartNumber = (item.PartNumber ?? string.Empty).Trim();
                item.Manufacturer = (item.Manufacturer ?? string.Empty).Trim();
                item.ValueText = (item.ValueText ?? string.Empty).Trim();
                item.Tolerance = (item.Tolerance ?? string.Empty).Trim();
                item.PowerOrVoltageRating = (item.PowerOrVoltageRating ?? string.Empty).Trim();
                item.SecondarySpec = (item.SecondarySpec ?? string.Empty).Trim();
                item.Package = (item.Package ?? string.Empty).Trim();
                item.Location = (item.Location ?? string.Empty).Trim();
                item.Notes = (item.Notes ?? string.Empty).Trim();
                if (item.Quantity < 0) item.Quantity = 0;
                if (item.MinStock < 0) item.MinStock = 0;
                if (item.UnitPrice < 0) item.UnitPrice = 0;
                item.NormalizedValue = EngineeringValueParser.TryParseEngineeringValue(item.ValueText);
                item.CreatedUtc = string.IsNullOrWhiteSpace(item.CreatedUtc) ? now : item.CreatedUtc;
                item.UpdatedUtc = now;

                _parts.Add(item);
                RecordMovementUnlocked(item, MovementKind.Created, item.Quantity, reason);
                return item.Clone();
            }
        }

        public bool UpdatePart(InventoryPartItem updated, string reason = "Specs updated")
        {
            if (updated == null || string.IsNullOrWhiteSpace(updated.Id)) return false;
            lock (_gate)
            {
                int idx = FindIndexByIdUnlocked(updated.Id);
                if (idx < 0) return false;

                InventoryPartItem existing = _parts[idx];
                int prevQty = existing.Quantity;

                existing.Sku = string.IsNullOrWhiteSpace(updated.Sku) ? existing.Sku : updated.Sku.Trim();
                existing.Name = (updated.Name ?? string.Empty).Trim();
                existing.Category = updated.Category;
                existing.PartNumber = (updated.PartNumber ?? string.Empty).Trim();
                existing.Manufacturer = (updated.Manufacturer ?? string.Empty).Trim();
                existing.ValueText = (updated.ValueText ?? string.Empty).Trim();
                existing.NormalizedValue = EngineeringValueParser.TryParseEngineeringValue(existing.ValueText);
                existing.Tolerance = (updated.Tolerance ?? string.Empty).Trim();
                existing.PowerOrVoltageRating = (updated.PowerOrVoltageRating ?? string.Empty).Trim();
                existing.SecondarySpec = (updated.SecondarySpec ?? string.Empty).Trim();
                existing.Package = (updated.Package ?? string.Empty).Trim();
                existing.Location = (updated.Location ?? string.Empty).Trim();
                existing.Quantity = Math.Max(0, updated.Quantity);
                existing.MinStock = Math.Max(0, updated.MinStock);
                existing.UnitPrice = Math.Max(0, updated.UnitPrice);
                existing.Notes = (updated.Notes ?? string.Empty).Trim();
                existing.UpdatedUtc = NowUtcIso();

                int delta = existing.Quantity - prevQty;
                MovementKind kind = delta > 0 ? MovementKind.StockIn
                    : delta < 0 ? MovementKind.StockOut
                    : MovementKind.Edited;
                RecordMovementUnlocked(existing, kind, delta, reason);
                return true;
            }
        }

        public bool DeletePart(string id, string reason = "Removed from vault")
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            lock (_gate)
            {
                int idx = FindIndexByIdUnlocked(id);
                if (idx < 0) return false;
                InventoryPartItem removed = _parts[idx];
                _parts.RemoveAt(idx);
                _deletedUndo.Push(removed.Clone());
                RecordMovementUnlocked(removed, MovementKind.Deleted, -removed.Quantity, reason);
                return true;
            }
        }

        public InventoryPartItem UndoLastDelete()
        {
            lock (_gate)
            {
                if (_deletedUndo.Count == 0) return null;
                InventoryPartItem item = _deletedUndo.Pop();
                if (FindIndexByIdUnlocked(item.Id) >= 0)
                {
                    item.Id = GenerateNextIdUnlocked();
                }
                item.UpdatedUtc = NowUtcIso();
                _parts.Add(item);
                RecordMovementUnlocked(item, MovementKind.Restored, item.Quantity, "Undo delete");
                return item.Clone();
            }
        }

        public bool AdjustStock(string id, int delta, string reason = null)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            lock (_gate)
            {
                int idx = FindIndexByIdUnlocked(id);
                if (idx < 0) return false;
                InventoryPartItem item = _parts[idx];
                int next = Math.Max(0, item.Quantity + delta);
                int actualDelta = next - item.Quantity;
                if (actualDelta == 0 && delta != 0) return false;
                item.Quantity = next;
                item.UpdatedUtc = NowUtcIso();
                MovementKind kind = actualDelta >= 0 ? MovementKind.StockIn : MovementKind.StockOut;
                string why = string.IsNullOrWhiteSpace(reason)
                    ? (actualDelta >= 0 ? "Quick restock" : "Bench consume")
                    : reason.Trim();
                RecordMovementUnlocked(item, kind, actualDelta, why);
                return true;
            }
        }

        public List<InventoryPartItem> Query(
            string search,
            PartCategory? categoryFilter,
            bool lowStockOnly,
            VaultSortField sortBy,
            bool descending)
        {
            string q = string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLowerInvariant();
            double numericQuery = q != null ? EngineeringValueParser.TryParseEngineeringValue(q) : double.NaN;

            List<InventoryPartItem> list;
            lock (_gate)
            {
                list = new List<InventoryPartItem>(_parts.Count);
                for (int i = 0; i < _parts.Count; i++)
                {
                    InventoryPartItem p = _parts[i];
                    if (categoryFilter.HasValue && p.Category != categoryFilter.Value) continue;
                    if (lowStockOnly && p.Health == StockHealth.Healthy) continue;
                    if (q != null && !MatchesSearch(p, q, numericQuery)) continue;
                    list.Add(p.Clone());
                }
            }

            list.Sort(delegate(InventoryPartItem a, InventoryPartItem b)
            {
                int cmp = CompareParts(a, b, sortBy);
                return descending ? -cmp : cmp;
            });
            return list;
        }

        public List<InventoryMovement> GetRecentMovements(int maxCount = 200)
        {
            lock (_gate)
            {
                int take = Math.Min(maxCount, _movements.Count);
                var result = new List<InventoryMovement>(take);
                for (int i = _movements.Count - 1; i >= _movements.Count - take; i--)
                {
                    InventoryMovement m = _movements[i];
                    result.Add(new InventoryMovement
                    {
                        TimestampUtc = m.TimestampUtc,
                        PartId = m.PartId,
                        Sku = m.Sku,
                        PartName = m.PartName,
                        Kind = m.Kind,
                        Delta = m.Delta,
                        NewQuantity = m.NewQuantity,
                        Reason = m.Reason,
                    });
                }
                return result;
            }
        }

        public VaultSummary GetSummary()
        {
            lock (_gate)
            {
                var summary = new VaultSummary
                {
                    TotalSkus = _parts.Count,
                    SkuCountByCategory = new Dictionary<PartCategory, int>(),
                    UnitsByCategory = new Dictionary<PartCategory, int>(),
                };
                foreach (PartCategory cat in Enum.GetValues(typeof(PartCategory)))
                {
                    summary.SkuCountByCategory[cat] = 0;
                    summary.UnitsByCategory[cat] = 0;
                }

                for (int i = 0; i < _parts.Count; i++)
                {
                    InventoryPartItem p = _parts[i];
                    summary.TotalUnits += p.Quantity;
                    summary.TotalEstimatedValue += p.Quantity * p.UnitPrice;
                    if (p.Health == StockHealth.LowStock) summary.LowStockCount++;
                    else if (p.Health == StockHealth.OutOfStock) summary.OutOfStockCount++;
                    summary.SkuCountByCategory[p.Category] = summary.SkuCountByCategory[p.Category] + 1;
                    summary.UnitsByCategory[p.Category] = summary.UnitsByCategory[p.Category] + p.Quantity;
                }
                return summary;
            }
        }

        public BomCheckReport CheckBom(string bomText)
        {
            var report = new BomCheckReport { Lines = new List<BomLineStatus>() };
            if (string.IsNullOrWhiteSpace(bomText)) return report;

            string[] rawLines = bomText.Split(new[] { '\r', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries);
            lock (_gate)
            {
                for (int i = 0; i < rawLines.Length; i++)
                {
                    string raw = rawLines[i].Trim();
                    if (raw.Length == 0 || raw.StartsWith("#") || raw.StartsWith("//")) continue;

                    string query;
                    int qty;
                    ParseBomLine(raw, out query, out qty);
                    InventoryPartItem match = FindBestBomMatchUnlocked(query);

                    var status = new BomLineStatus
                    {
                        RawLine = raw,
                        RequestedQuery = query,
                        RequestedQty = qty,
                        MatchedPart = match != null ? match.Clone() : null,
                        AvailableQty = match != null ? match.Quantity : 0,
                    };

                    if (match == null)
                    {
                        report.MissingCount++;
                        status.StatusText = "NOT IN VAULT";
                    }
                    else if (match.Quantity < qty)
                    {
                        report.ShortCount++;
                        status.StatusText = "SHORT (" + match.Quantity + "/" + qty + ")";
                    }
                    else
                    {
                        report.MatchedCount++;
                        status.StatusText = "OK (" + match.Quantity + " avail)";
                    }
                    report.Lines.Add(status);
                }
            }
            return report;
        }

        public int DeductBom(string bomText, string reason = "BOM build deduction")
        {
            BomCheckReport report = CheckBom(bomText);
            if (!report.AllSatisfied) return 0;

            int deductedLines = 0;
            lock (_gate)
            {
                // Re-verify under lock before deducting atomically
                for (int i = 0; i < report.Lines.Count; i++)
                {
                    BomLineStatus line = report.Lines[i];
                    int idx = FindIndexByIdUnlocked(line.MatchedPart.Id);
                    if (idx < 0 || _parts[idx].Quantity < line.RequestedQty) return 0;
                }
                for (int i = 0; i < report.Lines.Count; i++)
                {
                    BomLineStatus line = report.Lines[i];
                    int idx = FindIndexByIdUnlocked(line.MatchedPart.Id);
                    InventoryPartItem part = _parts[idx];
                    part.Quantity -= line.RequestedQty;
                    part.UpdatedUtc = NowUtcIso();
                    RecordMovementUnlocked(part, MovementKind.BomDeduct, -line.RequestedQty, reason);
                    deductedLines++;
                }
            }
            return deductedLines;
        }

        public string ExportCsv()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Id,Sku,Category,Name,PartNumber,Manufacturer,Value,Tolerance,Rating,SecondarySpec,Package,Location,Quantity,MinStock,UnitPrice,Notes");
            lock (_gate)
            {
                for (int i = 0; i < _parts.Count; i++)
                {
                    InventoryPartItem p = _parts[i];
                    sb.Append(CsvEscape(p.Id)).Append(',');
                    sb.Append(CsvEscape(p.Sku)).Append(',');
                    sb.Append(CsvEscape(p.Category.ToString())).Append(',');
                    sb.Append(CsvEscape(p.Name)).Append(',');
                    sb.Append(CsvEscape(p.PartNumber)).Append(',');
                    sb.Append(CsvEscape(p.Manufacturer)).Append(',');
                    sb.Append(CsvEscape(p.ValueText)).Append(',');
                    sb.Append(CsvEscape(p.Tolerance)).Append(',');
                    sb.Append(CsvEscape(p.PowerOrVoltageRating)).Append(',');
                    sb.Append(CsvEscape(p.SecondarySpec)).Append(',');
                    sb.Append(CsvEscape(p.Package)).Append(',');
                    sb.Append(CsvEscape(p.Location)).Append(',');
                    sb.Append(p.Quantity.ToString(CultureInfo.InvariantCulture)).Append(',');
                    sb.Append(p.MinStock.ToString(CultureInfo.InvariantCulture)).Append(',');
                    sb.Append(p.UnitPrice.ToString("0.####", CultureInfo.InvariantCulture)).Append(',');
                    sb.AppendLine(CsvEscape(p.Notes));
                }
            }
            return sb.ToString();
        }

        public int ImportCsv(string csvText, bool mergeBySkuOrMpn = true)
        {
            if (string.IsNullOrWhiteSpace(csvText)) return 0;
            string[] lines = csvText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) return 0;

            int imported = 0;
            lock (_gate)
            {
                for (int row = 1; row < lines.Length; row++)
                {
                    List<string> cols = ParseCsvRow(lines[row]);
                    if (cols.Count < 4) continue;

                    PartCategory cat = PartCategory.Other;
                    if (cols.Count > 2) Enum.TryParse(cols[2].Trim(), true, out cat);

                    string sku = cols.Count > 1 ? cols[1].Trim() : string.Empty;
                    string name = cols.Count > 3 ? cols[3].Trim() : string.Empty;
                    string mpn = cols.Count > 4 ? cols[4].Trim() : string.Empty;
                    string mfg = cols.Count > 5 ? cols[5].Trim() : string.Empty;
                    string val = cols.Count > 6 ? cols[6].Trim() : string.Empty;
                    string tol = cols.Count > 7 ? cols[7].Trim() : string.Empty;
                    string rating = cols.Count > 8 ? cols[8].Trim() : string.Empty;
                    string sec = cols.Count > 9 ? cols[9].Trim() : string.Empty;
                    string pkg = cols.Count > 10 ? cols[10].Trim() : string.Empty;
                    string loc = cols.Count > 11 ? cols[11].Trim() : string.Empty;
                    int qty = 0;
                    if (cols.Count > 12) int.TryParse(cols[12].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out qty);
                    int minStock = 0;
                    if (cols.Count > 13) int.TryParse(cols[13].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minStock);
                    double price = 0;
                    if (cols.Count > 14) double.TryParse(cols[14].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out price);
                    string notes = cols.Count > 15 ? cols[15].Trim() : string.Empty;

                    InventoryPartItem existing = null;
                    if (mergeBySkuOrMpn)
                    {
                        for (int k = 0; k < _parts.Count; k++)
                        {
                            if ((!string.IsNullOrEmpty(sku) && string.Equals(_parts[k].Sku, sku, StringComparison.OrdinalIgnoreCase)) ||
                                (!string.IsNullOrEmpty(mpn) && string.Equals(_parts[k].PartNumber, mpn, StringComparison.OrdinalIgnoreCase)))
                            {
                                existing = _parts[k];
                                break;
                            }
                        }
                    }

                    if (existing != null)
                    {
                        existing.Quantity += Math.Max(0, qty);
                        existing.UpdatedUtc = NowUtcIso();
                        RecordMovementUnlocked(existing, MovementKind.Imported, Math.Max(0, qty), "CSV merge import");
                    }
                    else
                    {
                        var fresh = new InventoryPartItem
                        {
                            Id = GenerateNextIdUnlocked(),
                            Sku = string.IsNullOrEmpty(sku) ? GenerateSkuUnlocked(cat) : sku,
                            Category = cat,
                            Name = string.IsNullOrEmpty(name) ? mpn : name,
                            PartNumber = mpn,
                            Manufacturer = mfg,
                            ValueText = val,
                            NormalizedValue = EngineeringValueParser.TryParseEngineeringValue(val),
                            Tolerance = tol,
                            PowerOrVoltageRating = rating,
                            SecondarySpec = sec,
                            Package = pkg,
                            Location = loc,
                            Quantity = Math.Max(0, qty),
                            MinStock = Math.Max(0, minStock),
                            UnitPrice = Math.Max(0, price),
                            Notes = notes,
                            CreatedUtc = NowUtcIso(),
                            UpdatedUtc = NowUtcIso(),
                        };
                        _parts.Add(fresh);
                        RecordMovementUnlocked(fresh, MovementKind.Imported, fresh.Quantity, "CSV import");
                    }
                    imported++;
                }
            }
            return imported;
        }

        public string SerializeJson()
        {
            lock (_gate)
            {
                var partsList = new List<object>(_parts.Count);
                for (int i = 0; i < _parts.Count; i++)
                {
                    InventoryPartItem p = _parts[i];
                    partsList.Add(new Dictionary<string, object>
                    {
                        { "id", p.Id },
                        { "sku", p.Sku },
                        { "name", p.Name },
                        { "category", p.Category.ToString() },
                        { "partNumber", p.PartNumber },
                        { "manufacturer", p.Manufacturer },
                        { "valueText", p.ValueText },
                        { "tolerance", p.Tolerance },
                        { "rating", p.PowerOrVoltageRating },
                        { "secondarySpec", p.SecondarySpec },
                        { "package", p.Package },
                        { "location", p.Location },
                        { "quantity", p.Quantity },
                        { "minStock", p.MinStock },
                        { "unitPrice", p.UnitPrice },
                        { "notes", p.Notes },
                        { "createdUtc", p.CreatedUtc },
                        { "updatedUtc", p.UpdatedUtc },
                    });
                }

                int movKeep = Math.Min(300, _movements.Count);
                var movList = new List<object>(movKeep);
                for (int i = _movements.Count - movKeep; i < _movements.Count; i++)
                {
                    InventoryMovement m = _movements[i];
                    movList.Add(new Dictionary<string, object>
                    {
                        { "timestampUtc", m.TimestampUtc },
                        { "partId", m.PartId },
                        { "sku", m.Sku },
                        { "partName", m.PartName },
                        { "kind", m.Kind.ToString() },
                        { "delta", m.Delta },
                        { "newQuantity", m.NewQuantity },
                        { "reason", m.Reason },
                    });
                }

                var root = new Dictionary<string, object>
                {
                    { "version", 1 },
                    { "nextIdSeq", _nextIdSeq },
                    { "parts", partsList },
                    { "movements", movList },
                };
                return Json.Write(root);
            }
        }

        public void LoadJson(string jsonText)
        {
            if (string.IsNullOrWhiteSpace(jsonText)) return;
            object parsed = Json.Read(jsonText);
            var root = parsed as Dictionary<string, object>;
            if (root == null) return;

            lock (_gate)
            {
                _parts.Clear();
                _movements.Clear();
                _deletedUndo.Clear();
                _nextIdSeq = GetInt(root, "nextIdSeq", 1);

                object partsObj;
                if (root.TryGetValue("parts", out partsObj))
                {
                    var list = partsObj as System.Collections.IEnumerable;
                    if (list != null)
                    {
                        foreach (object entry in list)
                        {
                            var d = entry as Dictionary<string, object>;
                            if (d == null) continue;
                            PartCategory cat = PartCategory.Other;
                            Enum.TryParse(GetStr(d, "category"), true, out cat);
                            string valText = GetStr(d, "valueText");
                            var item = new InventoryPartItem
                            {
                                Id = GetStr(d, "id"),
                                Sku = GetStr(d, "sku"),
                                Name = GetStr(d, "name"),
                                Category = cat,
                                PartNumber = GetStr(d, "partNumber"),
                                Manufacturer = GetStr(d, "manufacturer"),
                                ValueText = valText,
                                NormalizedValue = EngineeringValueParser.TryParseEngineeringValue(valText),
                                Tolerance = GetStr(d, "tolerance"),
                                PowerOrVoltageRating = GetStr(d, "rating"),
                                SecondarySpec = GetStr(d, "secondarySpec"),
                                Package = GetStr(d, "package"),
                                Location = GetStr(d, "location"),
                                Quantity = GetInt(d, "quantity", 0),
                                MinStock = GetInt(d, "minStock", 0),
                                UnitPrice = GetDouble(d, "unitPrice", 0.0),
                                Notes = GetStr(d, "notes"),
                                CreatedUtc = GetStr(d, "createdUtc"),
                                UpdatedUtc = GetStr(d, "updatedUtc"),
                            };
                            if (string.IsNullOrEmpty(item.Id)) item.Id = GenerateNextIdUnlocked();
                            _parts.Add(item);
                        }
                    }
                }

                object movObj;
                if (root.TryGetValue("movements", out movObj))
                {
                    var mlist = movObj as System.Collections.IEnumerable;
                    if (mlist != null)
                    {
                        foreach (object entry in mlist)
                        {
                            var d = entry as Dictionary<string, object>;
                            if (d == null) continue;
                            MovementKind kind = MovementKind.Edited;
                            Enum.TryParse(GetStr(d, "kind"), true, out kind);
                            _movements.Add(new InventoryMovement
                            {
                                TimestampUtc = GetStr(d, "timestampUtc"),
                                PartId = GetStr(d, "partId"),
                                Sku = GetStr(d, "sku"),
                                PartName = GetStr(d, "partName"),
                                Kind = kind,
                                Delta = GetInt(d, "delta", 0),
                                NewQuantity = GetInt(d, "newQuantity", 0),
                                Reason = GetStr(d, "reason"),
                            });
                        }
                    }
                }

                if (_nextIdSeq <= _parts.Count) _nextIdSeq = _parts.Count + 1;
            }
        }

        public void SaveToFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string json = SerializeJson();
            File.WriteAllText(filePath, json, Encoding.UTF8);
        }

        public bool LoadFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return false;
            string text = File.ReadAllText(filePath, Encoding.UTF8);
            LoadJson(text);
            return true;
        }

        public int SeedStarterLabKit(bool onlyIfEmpty)
        {
            lock (_gate)
            {
                if (onlyIfEmpty && _parts.Count > 0) return 0;
            }

            InventoryPartItem[] seeds =
            {
                Seed(PartCategory.Resistor, "RES-10K-0603", "10 kΩ Precision Resistor", "RC0603FR-0710KL", "Yageo", "10kΩ", "±1%", "0.1W", "100ppm Thick Film", "0603", "Rack A · Drawer 01", 250, 50, 0.012),
                Seed(PartCategory.Resistor, "RES-4K7-0603", "4.7 kΩ Pull-Up Resistor", "RC0603FR-074K7L", "Yageo", "4.7kΩ", "±1%", "0.1W", "100ppm Thick Film", "0603", "Rack A · Drawer 02", 180, 40, 0.012),
                Seed(PartCategory.Resistor, "RES-330R-THT", "330 Ω LED / Gate Resistor", "MFR-25FBF52-330R", "Yageo", "330Ω", "±1%", "0.25W", "50ppm Metal Film", "Axial 1/4W", "Rack A · Bin 08", 95, 25, 0.025),
                Seed(PartCategory.Resistor, "RES-49R9-RF", "49.9 Ω RF Termination", "ERA-3AEB49R9V", "Panasonic", "49.9Ω", "±0.1%", "0.1W", "25ppm Thin Film", "0603", "Rack A · RF Tray", 35, 20, 0.085),
                Seed(PartCategory.Capacitor, "CAP-100N-0603", "100 nF Decoupling MLCC", "GRM188R71H104KA93", "Murata", "100nF", "±10%", "50V", "X7R Ceramic", "0603", "Rack B · Drawer 01", 420, 100, 0.015),
                Seed(PartCategory.Capacitor, "CAP-10U-0805", "10 µF Bulk MLCC", "CL21A106KOQNNNE", "Samsung", "10uF", "±10%", "16V", "X5R Ceramic", "0805", "Rack B · Drawer 03", 110, 30, 0.045),
                Seed(PartCategory.Capacitor, "CAP-22P-C0G", "22 pF XTAL Load Cap", "C0603C220J5GACTU", "KEMET", "22pF", "±5%", "50V", "C0G / NP0", "0603", "Rack B · RF Tray", 85, 25, 0.030),
                Seed(PartCategory.Capacitor, "CAP-470U-ELEC", "470 µF Low-ESR Rail Cap", "EEU-FR1E471", "Panasonic", "470uF", "±20%", "25V", "Low-ESR 32mΩ", "Radial 10x16", "Rack B · Bin 12", 18, 20, 0.420),
                Seed(PartCategory.Inductor, "IND-10U-PWR", "10 µH Shielded Buck Inductor", "SRP6050CA-100M", "Bourns", "10uH", "±20%", "5.5A", "DCR 31mΩ · Shielded", "SMD 6x6", "Rack C · Drawer 02", 24, 10, 0.680),
                Seed(PartCategory.Inductor, "IND-100N-RF", "100 nH High-Q RF Inductor", "LQW18ANR10J00D", "Murata", "100nH", "±5%", "400mA", "SRF 1.3GHz", "0603", "Rack C · RF Tray", 40, 15, 0.140),
                Seed(PartCategory.Semiconductor, "SEMI-1N5819", "1N5819HW Schottky Diode", "1N5819HW-7-F", "Diodes Inc", "Schottky 40V 1A", "Schottky", "40V / 1A", "Vf 0.45V", "SOD-123", "Rack D · Drawer 01", 70, 20, 0.060),
                Seed(PartCategory.Semiconductor, "SEMI-AO3400", "AO3400A Logic N-MOSFET", "AO3400A", "Alpha & Omega", "N-MOSFET 30V 5.7A", "N-Ch", "30V / 5.7A", "Rds(on) 26mΩ", "SOT-23", "Rack D · Drawer 04", 55, 15, 0.095),
                Seed(PartCategory.IcAndMcu, "IC-STM32H743", "STM32H743IIT6 MCU", "STM32H743IIT6", "STMicro", "Cortex-M7 480MHz", "3.3V", "2MB Flash · 1MB RAM", "FMC/SPI/USB-HS/ADC", "LQFP-176", "Rack E · ESD Tray 1", 6, 4, 11.50),
                Seed(PartCategory.IcAndMcu, "IC-OPA2134", "OPA2134 Dual Audio Op-Amp", "OPA2134UA", "TI", "FET Dual Op-Amp 8MHz", "±2.5..±18V", "0.00008% THD+N", "Low-Noise Audio/DSP", "SOIC-8", "Rack E · ESD Tray 2", 14, 6, 3.80),
                Seed(PartCategory.IcAndMcu, "IC-AMS1117-33", "AMS1117-3.3 LDO Regulator", "AMS1117-3.3", "AMS", "3.3V 1A LDO", "±1.5%", "15V max / 1A", "Dropout 1.1V", "SOT-223", "Rack E · Drawer 05", 42, 15, 0.180),
                Seed(PartCategory.ConnectorAndMech, "CONN-SMA-EDGE", "50 Ω Edge-Launch SMA Jack", "142-0701-851", "Cinch", "50Ω RF SMA", "DC-18GHz", "VSWR 1.15", "1.6mm PCB Edge", "Edge-Mount", "Rack F · RF Connectors", 12, 8, 2.40),
                Seed(PartCategory.ConnectorAndMech, "XTAL-25M-SMD", "25.000 MHz Crystal Oscillator", "ABM8G-25.000MHZ-B2", "Abracon", "25MHz", "±20ppm", "18pF Load", "ESR 50Ω", "SMD 3225", "Rack F · Timing Bin", 28, 10, 0.350),
                Seed(PartCategory.ModuleAndSensor, "MOD-INA219", "INA219 I2C Current/Power Sensor", "INA219AIDCNR", "TI", "Bidirectional Shunt Monitor", "3.0-5.5V", "26V Bus · 12-bit", "I2C Fast-Mode", "SOT-23-8", "Rack G · Sensors", 0, 5, 1.90),
            };

            int added = 0;
            for (int i = 0; i < seeds.Length; i++)
            {
                bool exists = false;
                lock (_gate)
                {
                    for (int j = 0; j < _parts.Count; j++)
                    {
                        if (string.Equals(_parts[j].Sku, seeds[i].Sku, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                }
                if (!exists)
                {
                    AddPart(seeds[i], "Starter lab kit");
                    added++;
                }
            }
            return added;
        }

        private static InventoryPartItem Seed(
            PartCategory cat, string sku, string name, string mpn, string mfg,
            string val, string tol, string rating, string sec, string pkg,
            string loc, int qty, int minStock, double price)
        {
            return new InventoryPartItem
            {
                Category = cat,
                Sku = sku,
                Name = name,
                PartNumber = mpn,
                Manufacturer = mfg,
                ValueText = val,
                Tolerance = tol,
                PowerOrVoltageRating = rating,
                SecondarySpec = sec,
                Package = pkg,
                Location = loc,
                Quantity = qty,
                MinStock = minStock,
                UnitPrice = price,
                Notes = string.Empty,
            };
        }

        private int FindIndexByIdUnlocked(string id)
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                if (string.Equals(_parts[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        private string GenerateNextIdUnlocked()
        {
            while (true)
            {
                string candidate = "PRT-" + _nextIdSeq.ToString("D4", CultureInfo.InvariantCulture);
                _nextIdSeq++;
                if (FindIndexByIdUnlocked(candidate) < 0) return candidate;
            }
        }

        private string GenerateSkuUnlocked(PartCategory cat)
        {
            string badge = EngineeringValueParser.GetProfile(cat).ShortBadge;
            int n = _parts.Count + 1;
            while (true)
            {
                string sku = badge + "-" + n.ToString("D3", CultureInfo.InvariantCulture);
                bool collision = false;
                for (int i = 0; i < _parts.Count; i++)
                {
                    if (string.Equals(_parts[i].Sku, sku, StringComparison.OrdinalIgnoreCase))
                    {
                        collision = true;
                        break;
                    }
                }
                if (!collision) return sku;
                n++;
            }
        }

        private void RecordMovementUnlocked(InventoryPartItem part, MovementKind kind, int delta, string reason)
        {
            _movements.Add(new InventoryMovement
            {
                TimestampUtc = NowUtcIso(),
                PartId = part.Id,
                Sku = part.Sku,
                PartName = part.Name,
                Kind = kind,
                Delta = delta,
                NewQuantity = part.Quantity,
                Reason = string.IsNullOrWhiteSpace(reason) ? kind.ToString() : reason.Trim(),
            });
            if (_movements.Count > 1000)
            {
                _movements.RemoveRange(0, _movements.Count - 800);
            }
        }

        private static bool MatchesSearch(InventoryPartItem p, string q, double numericQuery)
        {
            if (ContainsCI(p.Sku, q) || ContainsCI(p.Name, q) || ContainsCI(p.PartNumber, q) ||
                ContainsCI(p.Manufacturer, q) || ContainsCI(p.ValueText, q) || ContainsCI(p.Package, q) ||
                ContainsCI(p.Location, q) || ContainsCI(p.Tolerance, q) || ContainsCI(p.PowerOrVoltageRating, q) ||
                ContainsCI(p.SecondarySpec, q) || ContainsCI(p.Notes, q))
            {
                return true;
            }
            if (!double.IsNaN(numericQuery) && !double.IsNaN(p.NormalizedValue) && numericQuery > 0)
            {
                double ratio = Math.Abs(p.NormalizedValue - numericQuery) / numericQuery;
                if (ratio < 1e-4) return true;
            }
            return false;
        }

        private static bool ContainsCI(string field, string q)
        {
            return !string.IsNullOrEmpty(field) && field.ToLowerInvariant().Contains(q);
        }

        private static int CompareParts(InventoryPartItem a, InventoryPartItem b, VaultSortField sortBy)
        {
            switch (sortBy)
            {
                case VaultSortField.Category:
                    int cc = a.Category.CompareTo(b.Category);
                    return cc != 0 ? cc : string.Compare(a.Sku, b.Sku, StringComparison.OrdinalIgnoreCase);
                case VaultSortField.Name:
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                case VaultSortField.EngineeringValue:
                    bool aNum = !double.IsNaN(a.NormalizedValue);
                    bool bNum = !double.IsNaN(b.NormalizedValue);
                    if (aNum && bNum) return a.NormalizedValue.CompareTo(b.NormalizedValue);
                    if (aNum) return -1;
                    if (bNum) return 1;
                    return string.Compare(a.ValueText, b.ValueText, StringComparison.OrdinalIgnoreCase);
                case VaultSortField.Package:
                    return string.Compare(a.Package, b.Package, StringComparison.OrdinalIgnoreCase);
                case VaultSortField.Location:
                    return string.Compare(a.Location, b.Location, StringComparison.OrdinalIgnoreCase);
                case VaultSortField.Quantity:
                    return a.Quantity.CompareTo(b.Quantity);
                case VaultSortField.UpdatedUtc:
                    return string.Compare(a.UpdatedUtc, b.UpdatedUtc, StringComparison.Ordinal);
                case VaultSortField.Sku:
                default:
                    return string.Compare(a.Sku, b.Sku, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static void ParseBomLine(string raw, out string query, out int qty)
        {
            qty = 1;
            query = raw.Trim();

            // Support comma form: "100nF, 6"
            int commaIdx = query.LastIndexOf(',');
            if (commaIdx > 0)
            {
                int qNum;
                if (int.TryParse(query.Substring(commaIdx + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out qNum) && qNum > 0)
                {
                    qty = qNum;
                    query = query.Substring(0, commaIdx).Trim();
                    return;
                }
            }

            // Support "x4" / "*4" / "×4" at end
            string[] tokens = query.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length >= 2)
            {
                string last = tokens[tokens.Length - 1];
                if (last.StartsWith("x", StringComparison.OrdinalIgnoreCase) || last.StartsWith("*") || last.StartsWith("×"))
                {
                    int qNum;
                    if (int.TryParse(last.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out qNum) && qNum > 0)
                    {
                        qty = qNum;
                        query = string.Join(" ", tokens, 0, tokens.Length - 1).Trim();
                    }
                }
                else
                {
                    int qNum;
                    if (int.TryParse(last, NumberStyles.Integer, CultureInfo.InvariantCulture, out qNum) && qNum > 0)
                    {
                        qty = qNum;
                        query = string.Join(" ", tokens, 0, tokens.Length - 1).Trim();
                    }
                }
            }
        }

        private InventoryPartItem FindBestBomMatchUnlocked(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return null;
            string q = query.Trim().ToLowerInvariant();
            double numVal = EngineeringValueParser.TryParseEngineeringValue(q);

            InventoryPartItem best = null;
            int bestScore = -1;
            for (int i = 0; i < _parts.Count; i++)
            {
                InventoryPartItem p = _parts[i];
                int score = 0;
                if (!string.IsNullOrEmpty(p.PartNumber) && string.Equals(p.PartNumber, query, StringComparison.OrdinalIgnoreCase)) score = 100;
                else if (!string.IsNullOrEmpty(p.Sku) && string.Equals(p.Sku, query, StringComparison.OrdinalIgnoreCase)) score = 95;
                else if (!double.IsNaN(numVal) && !double.IsNaN(p.NormalizedValue) && numVal > 0 && Math.Abs(p.NormalizedValue - numVal) / numVal < 1e-4) score = 80;
                else if (ContainsCI(p.PartNumber, q) || ContainsCI(p.Name, q)) score = 60;
                else if (ContainsCI(p.ValueText, q)) score = 45;

                if (score > 0 && p.Quantity > 0) score += 5;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
            return best;
        }

        private static string CsvEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            if (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0 || s.IndexOf('\n') >= 0 || s.IndexOf('\r') >= 0)
            {
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            }
            return s;
        }

        private static List<string> ParseCsvRow(string line)
        {
            var cols = new List<string>();
            var sb = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            sb.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                else
                {
                    if (c == '"') inQuotes = true;
                    else if (c == ',')
                    {
                        cols.Add(sb.ToString());
                        sb.Clear();
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
            }
            cols.Add(sb.ToString());
            return cols;
        }

        private static string NowUtcIso()
        {
            return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null) return v.ToString();
            return string.Empty;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            int res;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            if (v is double) return (int)Math.Round((double)v);
            if (int.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out res)) return res;
            return fallback;
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (double)v;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            double res;
            if (double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out res)) return res;
            return fallback;
        }
    }
}
