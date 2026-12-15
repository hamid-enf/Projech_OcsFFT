using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Prepared transaction for the existing main-project physical placement.
    /// Rendering must succeed before the caller adopts Project. The source
    /// document remains untouched throughout planning and failed seating.
    /// </summary>
    public sealed class AnalogLibraryPlacement
    {
        public LabProject Project { get; }
        public ComponentInstanceId Owner { get; }
        public string Reference { get; }
        public bool Seated { get; }
        public string Notice { get; }

        private AnalogLibraryPlacement(
            LabProject project,
            ComponentInstanceId owner,
            string reference,
            bool seated,
            string notice)
        {
            Project = project;
            Owner = owner;
            Reference = reference;
            Seated = seated;
            Notice = notice;
        }

        public static AnalogLibraryPlacement Prepare(
            LabProject source,
            AnalogCatalogEntry entry,
            BoardId board,
            bool preferBreadboard = true,
            ProjectPhysicalPart configured = null)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (entry?.PhysicalPart == null)
                throw new ArgumentException("A retained analog library entry is required.");
            var part = configured ?? entry.PhysicalPart;
            if (part.CatalogId != entry.PhysicalPart.CatalogId
                || part.Pins.Count != entry.PinCount
                || part.Pins.Any(pin => !entry.PinNames.Contains(pin)))
                throw new ArgumentException("Optional parameter editing must preserve the selected component identity and external pin inventory.");
            if (!CircuitLabScope.Includes(part.Construction().Analog))
                throw new ArgumentException(CircuitLabScope.DeferredReason);
            string reference = NextReference(source, entry.ReferencePrefix);
            var owner = new ComponentInstanceId(reference.ToLowerInvariant());
            var pose = FindBenchSpace(source, part);
            var placed = ProjectPhysicalEdits.Add(source, owner, part, pose, reference);
            string seatingNotice = "";
            if (preferBreadboard && placed.Breadboards.TryGet(board, out _))
            {
                try
                {
                    // Reuse the actual rigid-endpoint/contact fit. Never move
                    // individual leads or silently short package pins together.
                    var candidates = PhysicalSeatCandidateSearch.Find(placed, owner, board, maximumCandidates: 24);
                    var candidate = candidates.Candidates.FirstOrDefault(item => item.Targets.Values
                        .Select(location => (location.BoardId, location.StripId))
                        .Distinct().Count() == part.Pins.Count);
                    if (candidate != null)
                    {
                        var seated = ProjectPhysicalSeating.Seat(placed, owner, candidate.Targets, candidate.Insertion);
                        return new AnalogLibraryPlacement(
                            seated,
                            owner,
                            reference,
                            true,
                            reference + " placed in compatible free breadboard holes. Wire its named terminals, then press Play.");
                    }
                    seatingNotice = "No compatible free hole pattern with separate copper strips for the package pins was found.";
                }
                catch (ArgumentException ex)
                {
                    // Some existing educational packages are not breadboard
                    // footprints. Keep their original geometry and explain the
                    // bench route rather than inventing a different package.
                    seatingNotice = "Breadboard fit unavailable: " + ex.Message;
                }
            }
            return new AnalogLibraryPlacement(
                placed,
                owner,
                reference,
                false,
                reference + " placed beside the breadboard. " + seatingNotice
                    + " Wire the visible named terminals directly. No connection or ground was added automatically.");
        }

        public static string NextReference(LabProject project, string prefix)
        {
            if (project == null)
                throw new ArgumentNullException(nameof(project));
            if (string.IsNullOrWhiteSpace(prefix))
                throw new ArgumentException("A reference prefix is required.");
            var references = project.Graph.Components
                .Select(component => component.Reference)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (int number = 1; number <= 100000; number++)
            {
                string reference = prefix + number.ToString(CultureInfo.InvariantCulture);
                var owner = new ComponentInstanceId(reference.ToLowerInvariant());
                if (project.Graph.Component(owner) == null && !references.Contains(reference))
                    return reference;
            }
            throw new InvalidOperationException("No free bounded component reference remains.");
        }

        private static Placement FindBenchSpace(LabProject project, ProjectPhysicalPart part)
        {
            // This is an initial visible bench pose, not electrical topology.
            // Actual compatible seating is attempted separately and atomically.
            double radius = Math.Max(.012, part.Span);
            for (int row = 0; row < 12; row++)
            {
                for (int column = 0; column < 8; column++)
                {
                    double x = .15 + column * .035;
                    double y = -.18 + row * .035;
                    if (Math.Abs(x) + radius >= .48 || Math.Abs(y) + radius >= .48)
                        continue;
                    bool occupied = false;
                    foreach (var component in project.Graph.Components)
                    {
                        if (!project.Placements.TryGet(component.Id, out var existing))
                            continue;
                        double otherRadius = .012;
                        if (project.PhysicalParts.TryGet(component.Id, out var other))
                            otherRadius = Math.Max(otherRadius, other.Span);
                        else
                        {
                            var template = PartLibrary.Find(component.Definition);
                            if (template != null)
                                otherRadius = Math.Max(otherRadius, template.Footprint.BodyLengthM);
                        }
                        double dx = existing.X - x;
                        double dy = existing.Y - y;
                        if (dx * dx + dy * dy < (radius + otherRadius) * (radius + otherRadius))
                        {
                            occupied = true;
                            break;
                        }
                    }
                    if (!occupied)
                        return new Placement(x, y, 0, 0);
                }
            }
            throw new InvalidOperationException("The component staging area is full. Move existing parts to free visible space before placing another package.");
        }
    }
}
