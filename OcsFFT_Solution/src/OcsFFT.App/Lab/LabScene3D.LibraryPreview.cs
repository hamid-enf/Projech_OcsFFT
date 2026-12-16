using System;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        /// <summary>
        /// Reuse the actual placed-part body/pin builders without rebuilding a
        /// bench, allocating board meshes, connecting nets, or running a solver.
        /// All WPF Freezables are created on the caller's dispatcher thread.
        /// </summary>
        internal static Model3DGroup LibraryPreview(AnalogCatalogEntry entry)
        {
            if (entry == null)
                throw new ArgumentNullException(nameof(entry));
            if (entry.PhysicalPart != null)
                return BreakoutCarrierVisual.Wrap(entry.PhysicalPart,
                    PhysicalAssemblyVisual.Body(entry.PhysicalPart.Construction(), null, null, false));
            var template = entry.Template;
            var owner = new ComponentInstanceId("library-preview");
            var graph = new CircuitGraph();
            var component = graph.AddComponent(owner, template.Definition, "");
            graph.SetPins(owner, template.Pins);
            var values = new ValueMap();
            values.Set(owner, entry.CreateValue());
            var renderer = new LabScene3D(new Viewport3D())
            {
                PartValues = values,
                _activeGraph = graph
            };
            var pose = new Placement(0, 0, 0, 0);
            renderer.AddComponentBody(component, pose);
            for (int index = 0; index < component.Pins.Count; index++)
                renderer.AddPin(owner, component.Pins[index].Name, pose, index, component.Pins.Count);
            renderer.AddComponentDetails(component, pose);
            return renderer.Scene;
        }
    }
}
