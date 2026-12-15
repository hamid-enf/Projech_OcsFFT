using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    /// <summary>Small authored documents; no solver trajectory or generated dataset.</summary>
    internal static class CircuitReviewFixture
    {
        internal static readonly ComponentInstanceId First = new ComponentInstanceId("student.first.part");
        internal static readonly ComponentInstanceId Second = new ComponentInstanceId("student.second.part");
        internal static readonly NetId Signal = new NetId("student.signal");
        internal static readonly NetId Return = new NetId("student.return");
        internal static readonly NetId Empty = new NetId("student.empty");
        internal static readonly WireRouteId Route = new WireRouteId("student.route");

        internal static ProjectPhysicalPart Part()
        {
            return new AnalogCatalog().Entries.First(entry => entry.IsPhysical
                && entry.PhysicalPart.Construction().Primitive == AssemblyPrimitive.Resistor).PhysicalPart;
        }

        internal static LabProject Create(bool connect = true, bool route = false)
        {
            var part = Part();
            var project = ProjectPhysicalEdits.Add(new LabProject(), First, part,
                new Placement(.12, .08, .03, 0), "R2");
            project = ProjectPhysicalEdits.Add(project, Second, part,
                new Placement(.18, .08, .03, 0), "R1");
            project.Graph.AddNet(Signal, false).Name = "Signal";
            project.Graph.AddNet(Return, false).Name = "Return";
            project.Graph.AddNet(Empty, false).Name = "Spare";
            if (connect)
            {
                project.Graph.Connect(Pin(First, "P"), Signal);
                project.Graph.Connect(Pin(Second, "P"), Signal);
                project.Graph.Connect(Pin(First, "N"), Return);
            }
            if (route)
            {
                if (!connect)
                    throw new ArgumentException("Authored connected fixture route requires explicit graph connections.");
                project.WireRoutes.Add(new WireRoute(Route, Pin(First, "P"), Pin(Second, "P"),
                    new[] { new WireRoutePoint(.15, .09, .04) }, WireRoutingMode.Polyline, 0xFF4488DD, .00045));
            }
            return project;
        }

        internal static PinId Pin(ComponentInstanceId owner, string name)
        {
            return PinId.Of(owner, name);
        }

        internal static CircuitReviewRow Row(CircuitReviewSnapshot snapshot, CircuitReviewKind kind)
        {
            return snapshot.Rows.First(row => row.Kind == kind);
        }

        internal static CircuitReviewSnapshot Snapshot()
        {
            return CircuitReviewSnapshot.Inspect(Create(route: true));
        }

        internal static void CheckSourceUnchanged(LabProject project, string original, string context)
        {
            SelfTestHost.Check(project.ToJson() == original, "review operation leaves actual source document untouched: " + context);
        }

        internal static CircuitReviewRow Finding(CircuitReviewSnapshot snapshot, string code)
        {
            return snapshot.Findings.First(row => row.Code == code);
        }
    }
}
