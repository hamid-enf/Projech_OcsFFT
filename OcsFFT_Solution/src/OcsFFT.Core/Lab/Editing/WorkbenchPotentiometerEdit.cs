using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// A static document edit, not a live solver command. Both native library
    /// pots and retained physical constructions use the same mechanical step.
    /// Callers must publish through their ordinary document transaction.
    /// </summary>
    public static class WorkbenchPotentiometerEdit
    {
        public const double NormalStep = .01;
        public const double FineStep = .001;

        public static bool TryPosition(LabProject project, ComponentInstanceId owner,
            out double position)
        {
            if(project == null) throw new ArgumentNullException(nameof(project));
            position = 0;
            if(project.Graph.Component(owner) == null) return false;
            if(project.PhysicalParts.TryGet(owner, out var retained))
            {
                var model = retained.Construction().Analog?.Potentiometer;
                if(model == null) return false;
                position = model.Position;
                return true;
            }
            if(!project.Values.TryGet(owner, out var value) || value.Potentiometer == null)
                return false;
            position = value.Potentiometer.Position;
            return true;
        }

        public static double Destination(double position, int direction, bool fine)
        {
            if(!double.IsFinite(position) || position < 0 || position > 1)
                throw new ArgumentOutOfRangeException(nameof(position));
            if(direction != -1 && direction != 1)
                throw new ArgumentOutOfRangeException(nameof(direction));
            // Decimal rounding avoids hundreds of repeat-key steps leaving a
            // nominal endpoint just below one through accumulated roundoff.
            return Math.Clamp(Math.Round(position + direction *
                (fine ? FineStep : NormalStep), 12), 0, 1);
        }

        public static LabProject Prepare(LabProject project, ComponentInstanceId owner,
            int direction, bool fine = false)
        {
            if(!TryPosition(project, owner, out double position))
                throw new ArgumentException("Select a manual potentiometer first.");
            double next = Destination(position, direction, fine);
            if(project.PhysicalParts.TryGet(owner, out _))
                return ProjectPhysicalOperation.SetConstant(project, owner, "position", next);
            var candidate = ProjectPhysicalEdits.Copy(project);
            if(!candidate.Values.TryGet(owner, out var previous))
                throw new InvalidOperationException("Potentiometer disappeared from the private document copy.");
            var model = previous.Potentiometer.At(next);
            candidate.Values.Set(owner, new PartValue(model.Primary(), potentiometer:model));
            // Reopen now, before a UI can replace its authoritative workspace.
            return ProjectPhysicalEdits.Copy(candidate);
        }
    }
}
