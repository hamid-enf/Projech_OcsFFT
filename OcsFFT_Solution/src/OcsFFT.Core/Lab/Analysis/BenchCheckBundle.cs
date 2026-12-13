using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Portable reproduction context, intentionally distinct from
    /// numerical result exports. This layer neither reads logs nor solves.</summary>
    public static class BenchCheckBundle
    {
        public static IReadOnlyDictionary<string,string> Create(LabProject document,
            BenchConnectionReport inspection,LabStarterProject origin,string transportText,
            IReadOnlyDictionary<string,string> electricalPresentation=null)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            if(inspection==null) throw new ArgumentNullException(nameof(inspection));
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal)
            {
                ["current-bench.ocslab"]=document.ToJson(),
                ["connections.txt"]=inspection.ToText(),
                ["transport-ui.txt"]=transportText??"Transport UI context not supplied.",
                ["owner-observations.txt"]=ObservationTemplate(),
                ["README.txt"]=Readme(origin!=null,electricalPresentation!=null)
            };
            foreach(var inventory in BenchDocumentInventory.Create(document)) files.Add(inventory.Key,inventory.Value);
            if(origin!=null)
            {
                // This manifest describes origin, NOT a claim that the owner
                // has not edited, removed or rewired components since loading.
                files.Add("original-starter-guide.txt",Guide(origin.Guide));
                files.Add("original-starter-wiring.txt","ORIGINAL STARTER ONLY — current-bench.ocslab is authoritative for the current edited document.\n"+string.Join("\n",origin.Wiring)+"\n");
            }
            if(electricalPresentation!=null)
            {
                if(electricalPresentation.Count>64) throw new ArgumentException("Electrical presentation attachment inventory exceeds its bounded 64-artifact budget.");
                long characters=0;
                foreach(var attachment in electricalPresentation)
                {
                    ValidatePresentationArtifactName(attachment.Key);
                    string content=attachment.Value??"Unavailable; no replacement value supplied.";
                    characters+=content.Length;
                    if(content.Length>8*1024*1024||characters>16*1024*1024)
                        throw new ArgumentException("Electrical presentation attachments exceed the bounded text budget; use their dedicated exporter.");
                    files.Add("electrical-presentation/"+attachment.Key,content);
                }
            }
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
        }

        private static void ValidatePresentationArtifactName(string name)
        {
            if(string.IsNullOrWhiteSpace(name)||name.Length>180||name.StartsWith("/",StringComparison.Ordinal)
                ||name.IndexOf('\\')>=0||name.IndexOf(':')>=0)
                throw new ArgumentException("Electrical presentation attachment has an unsafe or unbounded relative name.");
            foreach(char character in name)
                if(char.IsControl(character)) throw new ArgumentException("Electrical presentation attachment names cannot contain control characters.");
            foreach(string segment in name.Split('/'))
                if(segment.Length==0||segment=="."||segment=="..")
                    throw new ArgumentException("Electrical presentation attachment cannot contain empty, dot or parent path segments.");
        }
        private static string Readme(bool hasOrigin,bool hasPresentation)
        {
            var text=new StringBuilder();
            text.AppendLine("CIRCUIT LABORATORY — OWNER CHECK CONTEXT v1");
            text.AppendLine("This archive is NOT an executed self-test, certified numerical result, calibration, readiness or pass certificate.");
            text.AppendLine();
            text.AppendLine("current-bench.ocslab: editable current document, including component values, seating, breadboards, jumpers, instrument settings/tips and visual routes. Runtime C/L/thermal state is intentionally not checkpointed. Opening it does not restore a running trajectory.");
            text.AppendLine("inventory-*.csv: literal quoted CSV views of saved document settings, not solved branch values or a complete substitute for JSON. Open as text/import as text if using a spreadsheet.\n");
            text.AppendLine("connections.txt: source-document-only connectivity inspection. No numerical solve or raw acquisition was performed to create it. Absence of findings cannot prove operation.");
            text.AppendLine("transport-ui.txt: literal front-panel/transport context at export. These text fields may be invalid or differ from settings captured by an older accepted run or scope frame. Unit indices are explicitly documented there.");
            text.AppendLine("owner-observations.txt: blank report form. Fill observed behavior, exact actions and first failure rather than treating the starter reference as measured data.");
            if(hasOrigin)
            {
                text.AppendLine("original-starter-guide.txt / original-starter-wiring.txt: historical baseline at explicit preset load. They do not certify the current edited bench still matches the baseline. No identity is embedded into project schema or inferred on reopen.");
            }
            text.AppendLine();
            text.AppendLine("REPRODUCTION");
            text.AppendLine("1. Preserve the failing workspace before replacing it. Open current-bench.ocslab explicitly in Circuit Laboratory.");
            text.AppendLine("2. Restore the desired transport text fields from transport-ui.txt. Play/record/time display/source frequency are independent settings.");
            text.AppendLine("3. Inspect tip positions, shared/isolated returns, source enables and the first reported compile/solve/acquisition refusal.");
            text.AppendLine("4. Run the intended owner action sequence. Pause/resume tests require one trajectory; reopening creates a different initial-state experiment.");
            text.AppendLine("5. For accepted physical branch-balance/thermal evidence or raw scope waveforms, use the separate application exporters. This bundle does not replace those result formats.");
            if(hasPresentation)
                text.AppendLine("electrical-presentation/: optional detached original accepted display frame, bounded selected-publication dots/cursors and presentation diagnostics, when available. These are explicitly display observations, not raw scope waveforms, all solver steps, restart state or an owner test pass. Historical pins and OFF/interruption state are separately labelled; no assumption that current UI fields equal an older run's captured settings is made.");
            else text.AppendLine("No optional electrical-presentation attachments were supplied. Missing attachments do not imply zero current/voltage or failed electrical operation.");
            text.AppendLine();
            text.AppendLine("Logs are not read or automatically included. If needed, the owner may attach the matching lab-<UTC>-<session>.log from %LOCALAPPDATA%\\OcsFFT\\Logs\\CircuitLab after reviewing it. Avoid unrelated logs or private files.");
            text.AppendLine("No build, executable test, UI interaction or convergence check is implied by generating this archive.");
            return text.ToString();
        }

        private static string Guide(LabStarterCircuit guide)
        {
            var text=new StringBuilder();
            text.AppendLine("ORIGINAL STARTER BASELINE — not current-run evidence");
            text.AppendLine(guide.Title);
            text.AppendLine(guide.Purpose);
            text.AppendLine();
            text.AppendLine("Ideal explanatory reference, NOT exact pass bounds:");
            text.AppendLine(guide.IdealReference);
            text.AppendLine();
            text.AppendLine("Owner checks (unexecuted by archive generation):");
            for(int i=0;i<guide.OwnerChecks.Count;i++) text.Append(i+1).Append(". ").AppendLine(guide.OwnerChecks[i]);
            text.AppendLine();
            text.Append("Engine ceiling s: ").AppendLine(guide.MaximumStepSeconds.ToString("G17",CultureInfo.InvariantCulture));
            text.Append("Record s: ").AppendLine(guide.RecordSeconds.ToString("G17",CultureInfo.InvariantCulture));
            text.Append("Playback physical s / wall s: ").AppendLine(guide.PlaybackRate.ToString("G17",CultureInfo.InvariantCulture));
            text.Append("Scope s/div: ").AppendLine(guide.SecondsPerDivision.ToString("G17",CultureInfo.InvariantCulture));
            text.AppendLine(guide.Limitation);
            return text.ToString();
        }

        private static string ObservationTemplate()
        {
            return "OWNER OBSERVATIONS — fill manually; blanks mean unknown, not pass\n"
                +"Application version / commit:\n"
                +"Operating system / GPU / display scale (if relevant):\n"
                +"Starter origin or custom project:\n"
                +"Changes since original starter:\n"
                +"Exact initial-state choice (unenergized / DC equilibrium):\n"
                +"Physical engine ceiling, playback rate and record duration:\n"
                +"Exact sequence to first failure:\n"
                +"Expected qualitative behavior and why:\n"
                +"Observed behavior / exact error text:\n"
                +"Accepted physical time at failure (not wall time):\n"
                +"PSU CV/CC/trip state and actual readback, not setpoint:\n"
                +"Generator enable, amplitude convention, frequency, tips:\n"
                +"Scope channel, coupling, tip/return, raw vs history, trigger state:\n"
                +"Pause/resume result:\n"
                +"Stop/reset result:\n"
                +"Save/reopen values and physical wiring result:\n"
                +"Wire selection / top identification / dock behavior:\n"
                +"Matching separate raw/accepted-evidence exports and log filename:\n"
                +"Reproduction frequency / additional notes:\n";
        }
    }
}
