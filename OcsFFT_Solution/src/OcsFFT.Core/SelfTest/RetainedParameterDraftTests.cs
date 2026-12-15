using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedParameterDraftTests
    {
        public static void Run()
        {
            OriginalSnapshot();
            NumericEditing();
            EquivalentText();
            Filtering();
            ResetField();
            ResetEverything();
            Attribution();
            ErrorRecovery();
            InvalidInputs();
            SeparateDrafts();
            Uncertainty();
            CrossFieldRefusal();
        }

        private static AssemblyComponent Original()
        {
            return new AnalogCatalog().Entries.Where(entry => entry.IsPhysical)
                .Select(entry => entry.PhysicalPart.Construction())
                .First(construction => construction.Analog?.LinearPass != null);
        }

        private static RetainedParameterField Idle(RetainedParameterDraft draft)
        {
            return draft.Fields.Single(field => field.Key == "idleAmps");
        }

        private static void OriginalSnapshot()
        {
            var original = Original();
            string before = PhysicalAssemblyJson.WriteComponentConstruction(original);
            var draft = new RetainedParameterDraft(original);
            SelfTestHost.Check(!draft.IsDirty, "new parameter draft is clean");
            SelfTestHost.Check(draft.Reference == "", "new draft does not invent a coefficient source");
            SelfTestHost.Check(draft.UncertaintyText == "", "new draft does not invent zero uncertainty");
            SelfTestHost.Check(draft.Changes().Count == 0, "new draft has no numerical changes");
            SelfTestHost.Check(draft.Differences().Count == 0, "new draft review is empty");
            foreach (var field in draft.Fields)
            {
                SelfTestHost.Check(draft.Text(field.Path) == field.ValueText, "draft text starts from exact retained default");
                SelfTestHost.Check(draft.ValidationError(field.Path) == "", "retained defaults pass field-level validation");
            }
            var result = draft.Commit();
            SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(result) == before,
                "accepting untouched parameters retains the entire construction");
            SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(original) == before,
                "creating and committing a clean draft leaves original immutable");
        }

        private static void NumericEditing()
        {
            var draft = new RetainedParameterDraft(Original());
            var idle = Idle(draft);
            draft.SetText(idle.Path, "4mA");
            SelfTestHost.Check(draft.Text(idle.Path) == "4mA", "draft retains user text until apply");
            SelfTestHost.Check(draft.IsDirty, "editing field marks draft pending");
            SelfTestHost.Check(draft.ValidationError(idle.Path) == "", "typed dimensional SI value validates");
            var changes = draft.Changes();
            SelfTestHost.Check(changes.Count == 1, "one edited value yields one numerical change");
            SelfTestHost.Check(changes[0].Path == idle.Path && changes[0].Value == .004,
                "draft changes contain actual amperes, not prefix-scaled display text");
            draft.Reference = "Lab exercise supply-current assumption";
            var next = draft.Commit();
            SelfTestHost.Check(next.Analog.LinearPass.V("idleAmps") == .004, "committed draft uses typed existing model edit");
            SelfTestHost.Check(draft.IsDirty, "core draft remains a reviewable snapshot until UI reloads accepted result");
        }

        private static void EquivalentText()
        {
            var original = Original();
            var draft = new RetainedParameterDraft(original);
            var idle = Idle(draft);
            string equivalent = idle.Value.ToString("E16", CultureInfo.InvariantCulture);
            draft.SetText(idle.Path, equivalent);
            SelfTestHost.Check(draft.IsDirty, "textually changed entry remains visible as pending even when numerically equal");
            SelfTestHost.Check(draft.Changes().Count == 0, "equivalent numeric spelling cannot relabel evidence");
            SelfTestHost.Check(draft.Differences().Count == 0, "review excludes equivalent numeric spelling");
            SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(draft.Commit())
                == PhysicalAssemblyJson.WriteComponentConstruction(original), "equivalent entry commits without attribution downgrade");
        }

        private static void Filtering()
        {
            var draft = new RetainedParameterDraft(Original());
            SelfTestHost.Check(draft.Search("").Count == draft.Fields.Count, "blank parameter query shows all existing inputs");
            SelfTestHost.Check(draft.Search(null).Count == draft.Fields.Count, "null search is a blank filter");
            SelfTestHost.Check(draft.Search("   ").Count == draft.Fields.Count, "whitespace filter does not hide fields");
            SelfTestHost.Check(draft.Search("not-a-real-coefficient").Count == 0, "unknown search has no invented field");
            var idle = Idle(draft);
            SelfTestHost.Check(draft.Search("idleAmps").Any(field => field.Path == idle.Path), "search finds exact original key");
            SelfTestHost.Check(draft.Search("IDLEAMPS").Any(field => field.Path == idle.Path), "search is case independent without changing identity");
            SelfTestHost.Check(draft.Search("Regulator idleAmps").Single().Path == idle.Path,
                "search words may match group and key together");
            SelfTestHost.Check(draft.Search("", true).Count == 0, "clean draft has no changed-only fields");
            draft.SetText(idle.Path, "4mA");
            SelfTestHost.Check(draft.Search("", true).Single().Path == idle.Path, "changed filter exposes only pending entry");
            SelfTestHost.Check(draft.Search("idleAmps", true).Count == 1, "search and changed filter compose");
            SelfTestHost.Check(draft.Search("not-a-real-coefficient", true).Count == 0, "changed filter does not bypass query");
        }

        private static void ResetField()
        {
            var draft = new RetainedParameterDraft(Original());
            var idle = Idle(draft);
            draft.SetText(idle.Path, "invalid");
            SelfTestHost.Check(draft.ValidationError(idle.Path).Length > 0, "invalid field has an actionable message");
            draft.Reset(idle.Path);
            SelfTestHost.Check(draft.Text(idle.Path) == idle.ValueText, "field reset recovers original exact text");
            SelfTestHost.Check(!draft.IsDirty, "resetting only changed field cleans draft");
            SelfTestHost.Check(draft.ValidationError(idle.Path) == "", "field reset clears parse failure");
            draft.Reference = "Keep this source while resetting one field";
            draft.Reset(idle.Path);
            SelfTestHost.Check(draft.Reference.StartsWith("Keep", StringComparison.Ordinal),
                "single-field reset does not discard attribution for other edits");
        }

        private static void ResetEverything()
        {
            var draft = new RetainedParameterDraft(Original());
            foreach (var field in draft.Fields)
                draft.SetText(field.Path, "not valid");
            draft.Reference = "Temporary source";
            draft.UncertaintyText = "2.5";
            SelfTestHost.Check(draft.IsDirty, "multiple edited controls mark draft dirty");
            draft.ResetAll();
            SelfTestHost.Check(!draft.IsDirty, "reset all restores every retained numeric default");
            SelfTestHost.Check(draft.Reference == "" && draft.UncertaintyText == "", "reset all clears only draft attribution fields");
            SelfTestHost.Check(draft.Changes().Count == 0, "reset draft cannot produce hidden model changes");
            SelfTestHost.Check(draft.Fields.All(field => draft.ValidationError(field.Path) == ""),
                "reset all clears every invalid text entry");
        }

        private static void Attribution()
        {
            var draft = new RetainedParameterDraft(Original());
            var idle = Idle(draft);
            draft.SetText(idle.Path, "4mA");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Commit(), "changed draft cannot silently inherit manufacturer source");
            draft.Reference = "   ";
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Commit(), "whitespace attribution is not a source");
            draft.Reference = "  Exercise 4 current assumption  ";
            var next = draft.Commit();
            var changed = next.Analog.LinearPass.Inputs.Export().Single(field => field.Name == idle.Key);
            SelfTestHost.Check(changed.Provenance.Reference == "Exercise 4 current assumption", "entered attribution is bounded and trimmed");
            SelfTestHost.Check(changed.Provenance.Source == SourceKind.UserDefined, "edited draft is honestly user supplied");
            SelfTestHost.Check(changed.Provenance.UncertaintyPct == null, "blank uncertainty remains unstated");
        }

        private static void ErrorRecovery()
        {
            var original = Original();
            string before = PhysicalAssemblyJson.WriteComponentConstruction(original);
            var draft = new RetainedParameterDraft(original);
            var idle = Idle(draft);
            draft.Reference = "Exercise assumption";
            foreach (string invalid in new[] { "", "4mV", "NaN", "-1", "2" })
            {
                draft.SetText(idle.Path, invalid);
                SelfTestHost.Check(draft.ValidationError(idle.Path).Length > 0, "bad entry is rejected before applying: " + invalid);
                SelfTestHost.CheckThrows<ArgumentException>(() => draft.Commit(), "bad entry cannot mutate staged law: " + invalid);
                SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(original) == before,
                    "failed commit retains original model for correction");
            }
            draft.SetText(idle.Path, "4mA");
            SelfTestHost.Check(draft.ValidationError(idle.Path) == "", "corrected field clears validation error");
            SelfTestHost.Check(draft.Commit().Analog.LinearPass.V(idle.Key) == .004, "same draft can recover after repeated refused entries");
        }

        private static void InvalidInputs()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(() => new RetainedParameterDraft(null), "draft requires an actual construction");
            var draft = new RetainedParameterDraft(Original());
            var idle = Idle(draft);
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.SetText(idle.Path, null), "null numeric text refused");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.SetText(idle.Path, new string('1', 121)), "numeric text budget enforced");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.SetText("unknown", "1"), "text setter cannot add a field");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Text("unknown"), "text getter cannot fabricate a field");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Reset("unknown"), "reset cannot fabricate a field");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.ValidationError("unknown"), "validation cannot silently accept unknown field");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Search(new string('x', 401)), "bounded search refuses overlong input");
            SelfTestHost.Check(!draft.IsDirty, "rejected text operations do not dirty the draft");
        }

        private static void SeparateDrafts()
        {
            var original = Original();
            var first = new RetainedParameterDraft(original);
            var second = new RetainedParameterDraft(original);
            var idle = Idle(first);
            first.SetText(idle.Path, "4mA");
            SelfTestHost.Check(first.IsDirty && !second.IsDirty, "simultaneous views have isolated pending entries");
            SelfTestHost.Check(second.Text(idle.Path) == idle.ValueText, "one draft cannot overwrite another draft's text");
            first.Reference = "First editor";
            var changed = first.Commit();
            SelfTestHost.Check(!second.IsDirty && second.Changes().Count == 0, "committing one draft leaves other snapshot intact");
            var third = new RetainedParameterDraft(changed);
            SelfTestHost.Check(Idle(third).Value == .004 && !third.IsDirty, "reloading committed model produces new clean defaults");
            SelfTestHost.Check(original.Analog.LinearPass.V(idle.Key) == idle.Value, "all isolated drafts retain original catalog law");
        }

        private static void Uncertainty()
        {
            var draft = new RetainedParameterDraft(Original());
            draft.SetText(Idle(draft).Path, "4mA");
            draft.Reference = "Exercise assumption";
            foreach (string invalid in new[] { "-1", "101", "NaN", "Infinity", "1%", "2,5" })
            {
                draft.UncertaintyText = invalid;
                SelfTestHost.CheckThrows<ArgumentException>(() => draft.Commit(), "invalid uncertainty cannot be silently converted: " + invalid);
            }
            foreach (string valid in new[] { "0", "2.5", "100" })
            {
                draft.UncertaintyText = valid;
                var next = draft.Commit();
                var source = next.Analog.LinearPass.Inputs.Export().Single(field => field.Name == "idleAmps").Provenance;
                SelfTestHost.Check(source.UncertaintyPct == double.Parse(valid, CultureInfo.InvariantCulture),
                    "explicit numeric uncertainty is retained exactly");
            }
        }

        private static void CrossFieldRefusal()
        {
            var original = Original();
            var draft = new RetainedParameterDraft(original);
            var minimum = draft.Fields.Single(field => field.Key == "uvloOff");
            var maximum = draft.Fields.Single(field => field.Key == "uvloOn");
            draft.SetText(minimum.Path, maximum.ValueText);
            draft.Reference = "Deliberate conflicting support exercise";
            SelfTestHost.Check(draft.ValidationError(minimum.Path) == "",
                "field-local validity is distinct from whole-model consistency");
            SelfTestHost.CheckThrows<ArgumentException>(() => draft.Commit(),
                "existing whole-model constructor rejects incompatible supply range instead of weakening its law");
            draft.Reset(minimum.Path);
            SelfTestHost.Check(draft.Changes().Count == 0, "cross-field refusal can be corrected without closing editor");
        }
    }
}
