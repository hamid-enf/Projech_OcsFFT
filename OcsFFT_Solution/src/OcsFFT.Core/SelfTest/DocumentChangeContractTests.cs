using System;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DocumentChangeContractTests
    {
        public static void Run()
        {
            KnownSchemaClassified();
            UnknownClassification();
            ExactWhitelist();
            MissingWhitelistSection();
            CaseSensitiveWhitelist();
            EmptyWhitelistNoChange();
            EmptyWhitelistChanged();
            DuplicateWhitelist();
            NullWhitelist();
            OversizedWhitelist();
            InvalidWhitelistNames();
            TitleClassification();
            VersionClassification();
            AmbientClassification();
            ProbeClassification();
            RoutingModeClassification();
            LayoutClassification();
            SavedStateClassification();
            ModelCompatibilityClassification();
            WhitelistDoesNotMutate();
        }
        private static ProjectDocumentChangeInventory Change(Action<LabProject> edit)
        {
            var before=Project(Primitive());
            var after=ProjectPhysicalEdits.Copy(before);
            edit(after);
            return ProjectDocumentChangeInventory.Inspect(before,after);
        }
        private static void KnownSchemaClassified()
        {
            using(var document=JsonDocument.Parse(Project(Primitive()).ToJson()))
                foreach(var property in document.RootElement.EnumerateObject())
                    Check(ProjectDocumentChangeInventory.Classify(property.Name)!=ProjectDocumentSectionKind.Unknown,
                        "current serialized section explicitly classified: "+property.Name);
        }
        private static void UnknownClassification()
        {
            Check(ProjectDocumentChangeInventory.Classify("future.section")==ProjectDocumentSectionKind.Unknown,"unknown future section remains explicit unknown");
            Check(ProjectDocumentChangeInventory.Classify("PLACEMENTS")==ProjectDocumentSectionKind.Unknown,"section classification ordinal, not case folding");
        }
        private static void ExactWhitelist()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,Moved(before));
            inventory.RequireOnlySections(new[] {"placements"});
            Check(inventory.HasChanges,"whitelist permission does not erase actual change record");
        }
        private static void MissingWhitelistSection()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,Moved(before));
            Reject(()=>inventory.RequireOnlySections(new[] {"nets","values"}),"movement cannot pass unrelated section contract");
        }
        private static void CaseSensitiveWhitelist()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,Moved(before));
            Reject(()=>inventory.RequireOnlySections(new[] {"Placements"}),"case mismatch cannot authorize changed serialized field");
        }
        private static void EmptyWhitelistNoChange()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,before);
            inventory.RequireOnlySections(Array.Empty<string>());
            Check(!inventory.HasChanges,"empty contract permits unchanged document only");
        }
        private static void EmptyWhitelistChanged()
        {
            var inventory=Change(p=>p.Title="different");
            Reject(()=>inventory.RequireOnlySections(Array.Empty<string>()),"empty whitelist cannot hide metadata changes");
        }
        private static void DuplicateWhitelist()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,Moved(before));
            inventory.RequireOnlySections(new[] {"placements","placements"});
            Check(inventory.Sections.Count==1,"repeated permission does not duplicate change record");
        }
        private static void NullWhitelist()
        {
            var before=Project(Primitive());
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectDocumentChangeInventory.Inspect(before,before).RequireOnlySections(null),"null operation contract");
        }
        private static void OversizedWhitelist()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,before);
            Reject(()=>inventory.RequireOnlySections(Enumerable.Repeat("placements",65)),"section producer limited at item 65");
            inventory.RequireOnlySections(Enumerable.Repeat("placements",64));
            Check(inventory.Sections.Count==0,"maximum-size permission list does not invent changes");
        }
        private static void InvalidWhitelistNames()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,before);
            Reject(()=>inventory.RequireOnlySections(new string[] {null}),"null section name");
            Reject(()=>inventory.RequireOnlySections(new[] {" "}),"whitespace section name");
            Reject(()=>inventory.RequireOnlySections(new[] {new string('s',161)}),"unbounded section name");
        }
        private static void TitleClassification()
        {
            var inventory=Change(p=>p.Title="a title, not an electrical law");
            Check(inventory.Sections.Single().Kind==ProjectDocumentSectionKind.Metadata,"title is metadata record");
            Check(inventory.RequiresFreshRuntimeAcceptance,"metadata inventory not authority to bypass full-document runtime matching");
        }
        private static void VersionClassification()
        {
            var inventory=Change(p=>p.AppVersion="owner-checkpoint");
            Check(inventory.Sections.Single().Name=="appVersion","application version section identified");
            Check(inventory.Sections.Single().Kind==ProjectDocumentSectionKind.Metadata,"application version metadata category");
        }
        private static void AmbientClassification()
        {
            var inventory=Change(p=>p.AmbientCelsius=35);
            Check(inventory.Sections.Single().Kind==ProjectDocumentSectionKind.Parameter,"ambient condition classified as parameter, not cosmetic placement");
            Check(!inventory.OnlyPlacementRecordsChanged,"ambient edit not mistaken for movement");
        }
        private static void ProbeClassification()
        {
            var inventory=Change(p=>p.ProbeLoading="Ideal");
            Check(inventory.Sections.Single().Name=="probeLoading","probe-loading record identified");
            Check(inventory.Sections.Single().Kind==ProjectDocumentSectionKind.Instrument,"probe loading belongs to measurement contract");
        }
        private static void RoutingModeClassification()
        {
            var inventory=Change(p=>p.AutomaticCableMode=WireRoutingMode.Orthogonal);
            Check(inventory.Sections.Single().Kind==ProjectDocumentSectionKind.Routing,"cable mode is routing record");
            Check(!inventory.LogicalGraphRecordsChanged,"routing-mode record does not rewrite logical nets");
        }
        private static void LayoutClassification()
        {
            var inventory=Change(p=>Check(p.InstrumentLayout.TryPlace("$scope",-.145,.4),"authored instrument move is in bounds"));
            Check(inventory.Sections.Single().Name=="instrumentLayout","instrument bench placement record identified");
            Check(inventory.Sections.Single().Kind==ProjectDocumentSectionKind.Instrument,"instrument layout explicitly categorized");
        }
        private static void SavedStateClassification()
        {
            var inventory=Change(p=>
            {
                p.State=new StateSnapshot();
                p.State.Set(new StateVariableId("c1.v"),1.25);
            });
            Check(inventory.Sections.Any(s=>s.Name=="state"&&s.Kind==ProjectDocumentSectionKind.SavedRuntimeState),"saved state is not just component coefficient metadata");
            Check(inventory.RequiresFreshRuntimeAcceptance,"saved state changes require independent runtime acceptance");
        }
        private static void ModelCompatibilityClassification()
        {
            var before=Project(Primitive());
            before.State=new StateSnapshot();
            before.State.ModelVersions["resistor.metal-film"]=1;
            var after=ProjectPhysicalEdits.Copy(before);
            after.State.ModelVersions["resistor.metal-film"]=2;
            var inventory=ProjectDocumentChangeInventory.Inspect(before,after);
            Check(inventory.Sections.Any(s=>s.Kind==ProjectDocumentSectionKind.ModelCompatibility),"model version mismatch separately categorized");
            Check(!inventory.OnlyPlacementRecordsChanged,"model compatibility edit not a pose-only change");
        }
        private static void WhitelistDoesNotMutate()
        {
            var before=Project(Primitive());
            var after=Moved(before);
            string oldText=before.ToJson(),newText=after.ToJson();
            var inventory=ProjectDocumentChangeInventory.Inspect(before,after);
            Reject(()=>inventory.RequireOnlySections(new[] {"nets"}),"unexpected section refusal exercised");
            Check(before.ToJson()==oldText&&after.ToJson()==newText,"contract rejection changes neither endpoint document");
        }
    }
}
