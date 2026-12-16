using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Frozen proposed terminal-to-aperture evidence, never a live seat.</summary>
    public sealed class NativeDropContact
    {
        public PinId Pin { get; }
        public int Index { get; }
        public BreadboardContactLocation ProposedHole { get; }
        public BreadboardContactLocation? OriginalHole { get; }
        public NetId EffectiveCopper { get; }
        public bool RetainsOriginalAperture => OriginalHole.HasValue && OriginalHole.Value.Equals(ProposedHole);
        private NativeDropContact(PinId pin, int index, BreadboardContactLocation proposed,
            BreadboardContactLocation? original, NetId copper)
        {
            Pin = pin;
            Index = index;
            ProposedHole = proposed;
            OriginalHole = original;
            EffectiveCopper = copper;
        }
        internal static IReadOnlyList<NativeDropContact> Freeze(LabProject original,
            ComponentInstanceId owner, IReadOnlyList<BreadboardContactLocation> contacts)
        {
            var component = original.Graph.Component(owner)
                ?? throw new ArgumentException("Proposed contact evidence requires original owner.");
            if(contacts.Count == 0) return Array.AsReadOnly(Array.Empty<NativeDropContact>());
            if(contacts.Count != component.Pins.Count || contacts.Count > 64)
                throw new ArgumentException("Frozen drop evidence requires every declared terminal in original order.");
            var result = new List<NativeDropContact>();
            var used = new HashSet<BreadboardContactLocation>();
            for(int index = 0; index < contacts.Count; index++)
            {
                var hole = contacts[index];
                var pin = PinId.Of(owner, component.Pins[index].Name);
                if(!original.Breadboards.TryGet(hole.BoardId, out var board)
                    || !board.Definition.TryGetHolePosition(hole, out _, out _) || !used.Add(hole))
                    throw new ArgumentException("Proposed native terminal evidence needs distinct actual apertures on existing boards.");
                BreadboardContactLocation? before = original.BreadboardSeats.TryGet(pin, out var old) ? old : null;
                result.Add(new NativeDropContact(pin, index, hole, before, board.ElectricalProfile.EffectiveStripId(hole)));
            }
            return result.AsReadOnly();
        }
        internal static IReadOnlyList<BreadboardContactLocation> OriginalContacts(LabProject source, ComponentInstanceId owner)
        {
            var component = source.Graph.Component(owner);
            var seats = source.BreadboardSeats.Seats.Where(s => s.Pin.Owner == owner).ToArray();
            if(seats.Length == 0) return Array.Empty<BreadboardContactLocation>();
            if(component == null || seats.Length != component.Pins.Count)
                throw new ArgumentException("A native drop requires a complete original seating pattern, not partial contact inference.");
            var result = new List<BreadboardContactLocation>();
            foreach(var pin in component.Pins)
            {
                if(!source.BreadboardSeats.TryGet(PinId.Of(owner, pin.Name), out var hole))
                    throw new ArgumentException("Original native seat inventory does not match named package terminals.");
                result.Add(hole);
            }
            return result.AsReadOnly();
        }
    }
}
