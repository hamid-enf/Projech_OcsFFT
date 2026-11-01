// Compiled separately against an older Core and the current Core. The older
// build writes a deterministic fixture; current Core validates it and rejects
// meaningful tampering. This is synthetic compatibility, not a user's real
// certificate or a Windows/Framework execution.
using System;
using System.Collections.Generic;
using System.IO;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Calibration;
internal static class CertificateCompatibility
{
    private static int Main(string[] args)
    {
        if (args.Length != 2) return 2;
        if (args[0] == "write")
        {
            CalTable table = CalTable.CreateFromSiliconVref(3.28, "Synthetic board", "synthetic firmware");
            table.CalibratedUtc = "2025-01-02T03:04:05Z";
            table.AdcChannels[0].GainTrim = 1.025;
            table.AdcChannels[0].OffsetVolts = -0.011;
            table.DacChannels[0].GainTrim = 0.975;
            File.WriteAllText(args[1], EnfCalFile.Serialize(table));
            Console.WriteLine("WROTE SYNTHETIC LEGACY CERTIFICATE"); return 0;
        }
        if (args[0] != "verify") return 2;
        string json = File.ReadAllText(args[1]);
        CalTable round = EnfCalFile.Deserialize(json);
        bool known = Math.Abs(round.MeasuredVrefVolts - 3.28) < 1e-14
            && Math.Abs(round.AdcChannels[0].GainTrim - 1.025) < 1e-14
            && Math.Abs(round.DacChannels[0].GainTrim - 0.975) < 1e-14;
        var tree = (IDictionary<string, object>)Json.Read(json);
        tree["nominal_vref_v"] = 3.7; bool rejected = false;
        try { EnfCalFile.Deserialize(Json.Write(tree)); } catch (InvalidDataException) { rejected = true; }
        // Existing v1 FNV canonicalization covers selected fields at G12,
        // not all JSON bytes and not authenticated integrity. Do not silently
        // describe it as a security signature or as bitwise tamper detection.
        var limited = (IDictionary<string, object>)Json.Read(json);
        limited["notes"] = "synthetic modified note";
        limited["nominal_vref_v"] = 3.3000000000001;
        CalTable limitation = EnfCalFile.Deserialize(Json.Write(limited));
        bool knownLimit = limitation.Notes == "synthetic modified note" && limitation.NominalVrefVolts != round.NominalVrefVolts;
        Console.WriteLine("LEGACY CERTIFICATE: " + (known && rejected && knownLimit ? "PASS" : "FAIL")
            + "; selected-field G12/FNV limitation observed; synthetic reader model, not a Windows certificate");
        return known && rejected && knownLimit ? 0 : 1;
    }
}
