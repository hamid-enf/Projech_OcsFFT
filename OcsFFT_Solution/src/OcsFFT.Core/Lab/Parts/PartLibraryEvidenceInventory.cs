using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Explicit boundary between supported generic solver templates
    /// and exact-name reference CAD. Counts are not readiness percentages.</summary>
    public static class PartLibraryEvidenceInventory
    {
        public static IReadOnlyDictionary<string,string> Create(PartNumberCatalog catalog)
        {
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            var text=new StringBuilder();
            text.AppendLine("PART LIBRARY EVIDENCE INVENTORY — supported generic models versus reference identities");
            text.Append("Loaded reference-manifest UTF-8 SHA-256: ").AppendLine(catalog.ManifestSha256);
            text.AppendLine("This identifies the exact manifest text loaded by this application, separately from the retrieved upstream CAD-file digest. Reformatting a manifest changes this digest without establishing different physical facts.");
            text.Append("Supported solver templates: ").AppendLine(PartLibrary.All.Length.ToString(CultureInfo.InvariantCulture));
            text.Append("Source-qualified reference identities: ").AppendLine(catalog.Entries.Count.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("No automatic association is made by family name, pin count, similar appearance, model kind or package. A reference ordering code never relabels a generic solver template. The two inventories are not added into a count of working calibrated components.");
            var csv=new StringBuilder("inventory,identity,manufacturer,package,simulation_placement,exact_manufacturer_verification,source_kind,source_reference,limitation\n");
            text.AppendLine();
            text.AppendLine("SUPPORTED SOLVER DEFINITIONS — provenance is not upgraded by this inventory");
            foreach(var template in PartLibrary.All)
            {
                var parameter=template.Default;
                text.Append(template.Definition.Value).Append(" · ").AppendLine(template.Label);
                text.Append("Default parameter: ").Append(parameter.Name).Append(" [").Append(parameter.Unit).Append("] min=")
                    .Append(N(parameter.Min)).Append(" typ=").Append(N(parameter.Typ)).Append(" max=").AppendLine(N(parameter.Max));
                text.Append("Provenance: ").Append(parameter.Provenance.Source).Append(" · ").AppendLine(parameter.Provenance.Reference);
                text.Append("Package renderer: ").AppendLine(template.Footprint.PackageId);
                text.AppendLine("A supported stamp and generic rendering do not verify a manufacturer's exact ordering code, physical package tolerances or model performance.");
                csv.Append("supported_solver,").Append(Cell(template.Definition.Value)).Append(",,").Append(Cell(template.Footprint.PackageId))
                    .Append(",true,false,").Append(Cell(parameter.Provenance.Source.ToString())).Append(',').Append(Cell(parameter.Provenance.Reference))
                    .Append(',').Append(Cell("Generic supported model; not automatically bound to an exact manufacturer part number.")).Append('\n');
            }
            text.AppendLine();
            text.AppendLine("EXACT-NAME CAD REFERENCES — NOT AVAILABLE FOR PLACEMENT/SIMULATION");
            foreach(var part in catalog.Entries)
            {
                text.AppendLine(part.ToString());
                text.Append("Identity evidence: ").AppendLine(part.IdentityBasis);
                text.Append("Source: ").AppendLine(part.Source.Url);
                text.Append("Source bytes SHA-256: ").AppendLine(part.Source.Sha256);
                text.Append("Pad map / symbol gates: ").Append(part.Pads.Count).Append(" / ").AppendLine(part.Gates.Count.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("Manufacturer electrical/mechanical/identity verification: absent. Physical 3D height: unavailable. Electrical model binding: absent. CAD browsing and pin highlighting do not alter these states.");
                csv.Append("reference_only,").Append(Cell(part.PartNumber)).Append(',').Append(Cell(part.Manufacturer)).Append(',').Append(Cell(part.Package))
                    .Append(",false,false,").Append(Cell(part.Source.Kind.ToString())).Append(',').Append(Cell(part.Source.Url)).Append(',')
                    .Append(Cell("Primary manufacturer evidence and supported electrical model not yet verified; CAD coordinates only.")).Append('\n');
            }
            text.AppendLine();
            text.AppendLine("This inventory does not inspect every placed instance's edited values, accepted thermal/electrical state or saved document identity. Use the separate current-document parameter inventory and accepted branch/graphics exports for that evidence. No owner test, build, calibration or readiness is implied.");
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new SortedDictionary<string,string>(StringComparer.Ordinal)
            {
                ["part-library-evidence.txt"]=text.ToString(),
                ["part-library-evidence.csv"]=csv.ToString()
            });
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
        private static string Cell(string value) { return "\""+(value??"").Replace("\"","\"\"")+"\""; }
    }
}
