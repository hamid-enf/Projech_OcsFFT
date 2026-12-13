using System;
using System.Collections.Generic;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class EagleReferenceImportRequest
    {
        public string DeviceSet { get; }
        public string Device { get; }
        public string Manufacturer { get; }
        public string PartNumber { get; }
        public string Publisher { get; }
        public string SourceUrl { get; }
        public string Revision { get; }
        public string License { get; }
        public string LicenseUrl { get; }
        public string RetrievedUtc { get; }
        public string IdentityEvidence { get; }
        public EagleReferenceImportRequest(string deviceSet,string device,string manufacturer,string partNumber,string publisher,
            string url,string revision,string license,string licenseUrl,string retrievedUtc,string identityEvidence)
        {
            DeviceSet=deviceSet;
            Device=device;
            Manufacturer=manufacturer;
            PartNumber=partNumber;
            Publisher=publisher;
            SourceUrl=url;
            Revision=revision;
            License=license;
            LicenseUrl=licenseUrl;
            RetrievedUtc=retrievedUtc;
            IdentityEvidence=identityEvidence;
        }
    }

    public sealed class EagleReferenceImport
    {
        public PartNumberCatalog Catalog { get; }
        public PartNumberReference Part { get; }
        public IReadOnlyList<string> OmittedFeatures { get; }
        public string NativeSourceSha256 { get; }
        internal EagleReferenceImport(PartNumberCatalog catalog,List<string> omissions,string hash)
        {
            Catalog=catalog;
            Part=catalog.Entries[0];
            OmittedFeatures=Array.AsReadOnly(omissions.ToArray());
            NativeSourceSha256=hash;
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine("LOCAL NATIVE-CAD EXTRACTION — staged, not installed or simulated");
            text.AppendLine(Part.ToString());
            text.Append("Original local file bytes SHA-256: ").AppendLine(NativeSourceSha256);
            text.AppendLine("Manufacturer/full ordering-code and source metadata were explicitly supplied by the owner. They are not independently certified by parsing XML. No electrical ratings, primary datasheet verification, 3D height or solver binding was inferred.");
            text.AppendLine("Native external DTDs and processing instructions are not loaded/executed. Source links are metadata only and are never fetched by this importer. Local file path and unrelated library devices are not copied into the manifest.");
            foreach(string omission in OmittedFeatures) text.Append("Preview omission: ").AppendLine(omission);
            text.AppendLine(new PartReferenceInspection(Part).ToText());
            return text.ToString();
        }
    }
}
