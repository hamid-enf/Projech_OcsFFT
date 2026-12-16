using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// A native value edit owns complete canonical before/after documents.
    /// Selection, camera and accepted solver trajectories are not draft data.
    /// </summary>
    public sealed class WorkbenchValueDraft
    {
        private readonly ProjectPublicationPlan _plan;
        public ComponentInstanceId Owner { get; }
        public string Label => _plan.Label;
        public bool ChangesDocument => _plan.ChangesDocument;
        public string BeforeFingerprint => _plan.BeforeFingerprint;
        public string AfterFingerprint => _plan.AfterFingerprint;

        private WorkbenchValueDraft(LabProject source, ComponentInstanceId owner,
            PartValue replacement, string label)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            if(replacement == null) throw new ArgumentNullException(nameof(replacement));
            var next = ProjectPhysicalEdits.Copy(source);
            var component = next.Graph.Component(owner)
                ?? throw new ArgumentException("Selected value owner no longer exists.");
            if(next.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Retained constructions must use their construction editor, not native ValueMap substitution.");
            if(!next.Values.TryGet(owner, out var previous))
                throw new ArgumentException("Selected native owner has no configured value to replace.");
            if(PartLibrary.Resolve(component, next.Values) == null)
                throw new ArgumentException("Selected value owner has no supported native definition.");
            var template=PartLibrary.Resolve(component,next.Values);
            var expected=template.NewValue();
            RequireParameterShape(expected.Primary,replacement.Primary,"primary");
            RequireParameterShape(expected.Source,replacement.Source,"source/emission");
            if(previous.SourceDefinition?.Sha256!=replacement.SourceDefinition?.Sha256)
                throw new ArgumentException("Value editing cannot silently remove or replace a source-defined package/identity binding.");
            Owner = owner;
            next.Values.Set(owner, replacement);
            // Strict persistence owns definition/value compatibility. It must
            // run before a UI adopts any mutable graph or value collection.
            next = ProjectPhysicalEdits.Copy(next);
            next.State = null;
            next.Scope.Invalidate();
            next.DcSupply.InvalidateReadbacks();
            next = ProjectPhysicalEdits.Copy(next);
            var changes = ProjectDocumentChangeInventory.Inspect(source, next);
            changes.RequireOnlySections(new[] {"values", "state", "scope", "dcSupply"});
            _plan = new ProjectPublicationPlan(label, source, next);
        }

        private static void RequireParameterShape(ParameterSpec expected,ParameterSpec actual,string role)
        {
            if(expected==null&&actual==null) return;
            if(expected==null||actual==null||expected.Name!=actual.Name||expected.Unit!=actual.Unit)
                throw new ArgumentException("Native replacement has incompatible "+role+" parameter identity or units.");
        }

        public static WorkbenchValueDraft Prepare(LabProject source,
            ComponentInstanceId owner, PartValue replacement, string label = "Configure native value")
        {
            return new WorkbenchValueDraft(source, owner, replacement, label);
        }

        public bool Matches(LabProject authoritative)
        {
            return _plan.MatchesBefore(authoritative);
        }

        public LabProject Original()
        {
            return _plan.Before();
        }

        public LabProject Candidate()
        {
            return _plan.After();
        }

        public ProjectPublicationPlan Publication()
        {
            return new ProjectPublicationPlan(Label, Original(), Candidate());
        }

        public ProjectDocumentChangeInventory InspectChanges()
        {
            return _plan.InspectChanges();
        }

        public string Describe()
        {
            return "Native value draft: " + Owner + "\n" + Label
                + "\nNo live maps were modified. Publish only against the reviewed original document."
                + "\nSaved runtime observations are invalidated, not recomputed.\n"
                + InspectChanges().Describe();
        }
    }
}
