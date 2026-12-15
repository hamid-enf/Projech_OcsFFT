// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / Placement.cs
// ---------------------------------------------------------------------
// Where a part sits in the shared workspace, in metres. The component
// pose is workspace-space; each board independently maps local hole
// coordinates into that same workspace.
//
// THIS FILE IS PART OF THE DOCUMENT, AND IT IS DELIBERATELY NOT PART OF THE
// CIRCUIT. The two claims §4 makes about placement are opposite:
//
//   "Moving a component on the board does not change the simulation."
//   -> placement is NOT connectivity: the graph never reads it and the
//      solver never sees it.
//
//   "Save -> load -> re-run reproduces the waveform bit-for-bit."
//   -> placement IS part of the saved document: a board that comes back
//      with every part stacked at the origin is not the board that was
//      saved, even though it simulates identically.
//
// Both are true at once because the placement lives in its own collection
// beside the graph, keyed by ComponentInstanceId. A placement stored INSIDE
// ComponentInstance would have made the first claim a matter of discipline;
// a placement stored only in the view would have made the second one false.
//
// It is a Core type and not a WPF Point3D on purpose: Core does not reference
// PresentationCore, and a lab that cannot be tested without a message pump is
// a lab whose physics is tested by clicking.
//
// Handbook: §15, §28. Audit: R297 §4 items 2 and 8.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>One part's position and orientation in the shared workspace.</summary>
    public struct Placement : IEquatable<Placement>
    {
        /// <summary>Centre of the part, metres, in workspace coordinates.</summary>
        public double X;
        public double Y;
        public double Z;
        /// <summary>Rotation about Z, radians. Stored, never inferred.</summary>
        public double RotationRadians;

        public Placement(double x, double y, double z, double rotationRadians)
        {
            // A non-finite coordinate is not a layout, it is a bug in whatever
            // computed it, and it would silently poison every distance and
            // every pick ray downstream.
            RequireFinite(x, "x");
            RequireFinite(y, "y");
            RequireFinite(z, "z");
            RequireFinite(rotationRadians, "rotationRadians");
            X = x;
            Y = y;
            Z = z;
            RotationRadians = rotationRadians;
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException(
                    "placement " + name + " is not a finite number; a part cannot be "
                    + "placed at " + value.ToString(CultureInfo.InvariantCulture));
        }

        public bool Equals(Placement other)
        {
            return X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z)
                && RotationRadians.Equals(other.RotationRadians);
        }

        public override bool Equals(object obj)
        {
            return obj is Placement && Equals((Placement)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int h = X.GetHashCode();
                h = (h * 397) ^ Y.GetHashCode();
                h = (h * 397) ^ Z.GetHashCode();
                return (h * 397) ^ RotationRadians.GetHashCode();
            }
        }

        public override string ToString()
        {
            return "(" + X.ToString("R", CultureInfo.InvariantCulture) + ", "
                       + Y.ToString("R", CultureInfo.InvariantCulture) + ", "
                       + Z.ToString("R", CultureInfo.InvariantCulture) + ")"
                       + " @ " + RotationRadians.ToString("R", CultureInfo.InvariantCulture) + " rad";
        }
    }

    /// <summary>
    /// Every placement in a document. Keyed by instance id and NOTHING else:
    /// a placement that could be looked up by index would break the moment a
    /// part was deleted, and a placement that could be looked up by position
    /// would be the connectivity-from-geometry defect this whole design exists
    /// to prevent.
    /// </summary>
    public sealed class PlacementMap
    {
        private readonly SortedDictionary<string, Placement> _byId =
            new SortedDictionary<string, Placement>(StringComparer.Ordinal);

        public int Count { get { return _byId.Count; } }

        public void Set(ComponentInstanceId id, Placement placement)
        {
            if (id.IsEmpty) throw new ArgumentException("a placement needs a component id", nameof(id));
            _byId[id.Value] = new Placement(placement.X,placement.Y,placement.Z,placement.RotationRadians);
        }

        public bool TryGet(ComponentInstanceId id, out Placement placement)
        {
            if (id.IsEmpty) { placement = default(Placement); return false; }
            return _byId.TryGetValue(id.Value, out placement);
        }

        public bool Remove(ComponentInstanceId id)
        {
            return !id.IsEmpty && _byId.Remove(id.Value);
        }

        /// <summary>Ids in ordinal order, so iteration and saving are stable.</summary>
        public IEnumerable<ComponentInstanceId> Ids
        {
            get
            {
                foreach (string key in _byId.Keys)
                    yield return new ComponentInstanceId(key);
            }
        }

        /// <summary>
        /// Ids that exist in the graph but have no placement, and placements
        /// that name no component in the graph. BOTH are reported: the first
        /// is a board with an invisible part, the second is a ghost the user
        /// cannot click and cannot delete. Neither is an exception, because
        /// both are recoverable and a load must not fail over them.
        /// </summary>
        public void Audit(CircuitGraph graph, out List<ComponentInstanceId> unplaced,
                          out List<ComponentInstanceId> ghosts)
        {
            unplaced = new List<ComponentInstanceId>();
            ghosts = new List<ComponentInstanceId>();
            if (graph == null) return;

            for (int i = 0; i < graph.Components.Count; i++)
            {
                ComponentInstance c = graph.Components[i];
                if (!_byId.ContainsKey(c.Id.Value)) unplaced.Add(c.Id);
            }
            foreach (string key in _byId.Keys)
            {
                if (graph.Component(new ComponentInstanceId(key)) == null)
                    ghosts.Add(new ComponentInstanceId(key));
            }
        }
    }
}
