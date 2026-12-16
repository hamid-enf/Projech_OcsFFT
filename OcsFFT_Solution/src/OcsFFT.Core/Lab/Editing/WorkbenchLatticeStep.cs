using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>A deterministic keyboard direction resolved in the actual board frame.</summary>
    public readonly struct WorkbenchLatticeStep
    {
        public int Columns { get; }
        public int Rows { get; }
        public double WorldX { get; }
        public double WorldY { get; }
        public bool IsZero => Columns == 0 && Rows == 0;

        private WorkbenchLatticeStep(int columns, int rows, double pitch, double angle)
        {
            Columns = columns;
            Rows = rows;
            double x = columns * pitch;
            double y = rows * pitch;
            WorldX = x * Math.Cos(angle) - y * Math.Sin(angle);
            WorldY = x * Math.Sin(angle) + y * Math.Cos(angle);
        }

        public static WorkbenchLatticeStep FromWorld(double dx, double dy,
            double pitch, double boardAngle)
        {
            if(!double.IsFinite(dx) || !double.IsFinite(dy) || !double.IsFinite(boardAngle))
                throw new ArgumentException("Finite world direction and board angle required.");
            if(!double.IsFinite(pitch) || pitch <= 0 || pitch > .1)
                throw new ArgumentException("Explicit positive supported board pitch required.");
            double cosine = Math.Cos(boardAngle);
            double sine = Math.Sin(boardAngle);
            double x = dx * cosine + dy * sine;
            double y = -dx * sine + dy * cosine;
            if(!double.IsFinite(x) || !double.IsFinite(y))
                throw new ArgumentException("Board-local direction overflowed represented coordinates.");
            bool tiny = Math.Max(Math.Abs(x), Math.Abs(y)) < pitch * .5;
            bool singleKey = (dx == 0 || dy == 0)
                && Math.Max(Math.Abs(dx), Math.Abs(dy)) <= pitch * 1.01;
            // One arrow at 45 degrees must choose one lattice axis, not become
            // a two-hole diagonal. Ties choose columns consistently.
            if(tiny || singleKey)
            {
                if(Math.Abs(x) + pitch * 1e-12 >= Math.Abs(y)) y = 0;
                else x = 0;
            }
            int Step(double value)
            {
                if(Math.Abs(value) < 1e-12) return 0;
                double steps = Math.Round(value / pitch, MidpointRounding.AwayFromZero);
                if(!double.IsFinite(steps) || Math.Abs(steps) > 100)
                    throw new ArgumentException("Keyboard movement exceeds 100 actual lattice steps.");
                return steps == 0 ? Math.Sign(value) : (int)steps;
            }
            return new WorkbenchLatticeStep(Step(x), Step(y), pitch, boardAngle);
        }

        public static Placement NativeProposal(LabProject source, ComponentInstanceId owner,
            double dx, double dy)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            if(!double.IsFinite(dx) || !double.IsFinite(dy))
                throw new ArgumentException("Finite keyboard displacement required.");
            var component = source.Graph.Component(owner)
                ?? throw new ArgumentException("Native movement owner is missing.");
            if(source.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Retained packages must use retained rigid motion.");
            if(!source.Placements.TryGet(owner, out var pose))
                throw new ArgumentException("Native movement requires an authoritative pose.");
            var seats = source.BreadboardSeats.Seats.Where(s => s.Pin.Owner == owner).ToArray();
            if(seats.Length == 0)
                return new Placement(pose.X + dx, pose.Y + dy, pose.Z, pose.RotationRadians);
            if(seats.Length != component.Pins.Count
                || component.Pins.Any(p => !seats.Any(s => s.Pin == PinId.Of(owner, p.Name))))
                throw new ArgumentException("Native lattice movement requires complete actual terminal seating.");
            var ids = seats.Select(s => s.Location.BoardId).Distinct().ToArray();
            if(ids.Length != 1 || !source.Breadboards.TryGet(ids[0], out var board))
                throw new ArgumentException("Native lattice movement cannot bridge independent or missing boards.");
            var step = FromWorld(dx, dy, board.Definition.PitchM, board.Placement.RotationRadians);
            return new Placement(pose.X + step.WorldX, pose.Y + step.WorldY,
                pose.Z, pose.RotationRadians);
        }
    }
}
