using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum WorkbenchDragInputState { Armed, Moving, Completed, Cancelled }
    public enum WorkbenchDragSampleOutcome { BelowThreshold, Accepted, ProjectionUnavailable, OutsideViewport }

    /// <summary>
    /// Pointer coordinates are device-independent pixels, not world metres.
    /// World samples must be projected onto the same frozen plane throughout
    /// a gesture. This class neither changes a document nor moves a camera.
    /// </summary>
    public sealed class WorkbenchDragInput
    {
        public const double DefaultThreshold = 3.5;
        public const double MaximumViewportExtent = 1000000;
        public double Width { get; }
        public double Height { get; }
        public double DownX { get; }
        public double DownY { get; }
        public double Threshold { get; }
        public ExteriorPoint Anchor { get; }
        public Placement Original { get; }
        public Placement Proposed { get; private set; }
        public WorkbenchDragInputState State { get; private set; }
        public WorkbenchDragSampleOutcome LastOutcome { get; private set; }
        public bool HasAcceptedSample { get; private set; }
        public bool CanComplete => State == WorkbenchDragInputState.Moving
            && HasAcceptedSample && LastOutcome == WorkbenchDragSampleOutcome.Accepted;
        public double OffsetX => Proposed.X - Original.X;
        public double OffsetY => Proposed.Y - Original.Y;

        public WorkbenchDragInput(Placement original, double downX, double downY,
            double width, double height, ExteriorPoint anchor, double threshold = DefaultThreshold)
        {
            PhysicalMountGeometry.RequirePose(original);
            RequireViewport(width, height);
            RequirePointer(downX, downY);
            RequireWorld(anchor);
            if(!Inside(downX, downY, width, height))
                throw new ArgumentException("Drag must begin inside the viewport.");
            if(!double.IsFinite(threshold) || threshold < 0 || threshold > 100)
                throw new ArgumentOutOfRangeException(nameof(threshold));
            Original = original;
            Proposed = original;
            DownX = downX;
            DownY = downY;
            Width = width;
            Height = height;
            Anchor = anchor;
            Threshold = threshold;
            State = WorkbenchDragInputState.Armed;
            LastOutcome = WorkbenchDragSampleOutcome.BelowThreshold;
        }

        public static void RequireViewport(double width, double height)
        {
            if(!double.IsFinite(width) || !double.IsFinite(height)
                || width <= 0 || height <= 0
                || width > MaximumViewportExtent || height > MaximumViewportExtent)
                throw new ArgumentException("Finite positive supported viewport dimensions required.");
        }

        private static void RequirePointer(double x, double y)
        {
            if(!double.IsFinite(x) || !double.IsFinite(y))
                throw new ArgumentException("Finite device-independent pointer coordinates required.");
        }

        private static void RequireWorld(ExteriorPoint point)
        {
            if(!double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.Z))
                throw new ArgumentException("Finite projected drag point required.");
        }

        private static bool Inside(double x, double y, double width, double height)
        {
            return x >= 0 && y >= 0 && x <= width && y <= height;
        }

        private void RequireOpen()
        {
            if(State != WorkbenchDragInputState.Armed && State != WorkbenchDragInputState.Moving)
                throw new InvalidOperationException("Closed pointer gesture cannot accept another sample.");
        }

        public bool MatchesViewport(double width, double height)
        {
            RequireViewport(width, height);
            return Width == width && Height == height;
        }

        /// <summary>
        /// Missing projection and outside-window samples block completion. They
        /// never silently authorize the last good preview on a different ray.
        /// A later good sample may resume the same open gesture.
        /// </summary>
        public WorkbenchDragSampleOutcome Sample(double x, double y, double width, double height,
            bool projectionAvailable, ExteriorPoint projected)
        {
            RequireOpen();
            RequirePointer(x, y);
            if(!MatchesViewport(width, height))
                throw new ArgumentException("Viewport changed during drag; cancel and start a new gesture.");
            if(!Inside(x, y, Width, Height))
                return LastOutcome = WorkbenchDragSampleOutcome.OutsideViewport;
            if(!projectionAvailable)
                return LastOutcome = WorkbenchDragSampleOutcome.ProjectionUnavailable;
            RequireWorld(projected);
            // Reject a caller accidentally projecting a later sample onto the
            // breadboard or body plane instead of the original gesture plane.
            if(Math.Abs(projected.Z - Anchor.Z) > NativePoseGeometry.PositionTolerance)
                throw new ArgumentException("Drag projection plane changed during the gesture.");
            double screenX = x - DownX;
            double screenY = y - DownY;
            if(State == WorkbenchDragInputState.Armed
                && screenX * screenX + screenY * screenY < Threshold * Threshold)
                return LastOutcome = WorkbenchDragSampleOutcome.BelowThreshold;
            double worldX = projected.X - Anchor.X;
            double worldY = projected.Y - Anchor.Y;
            var proposed = new Placement(Original.X + worldX, Original.Y + worldY,
                Original.Z, Original.RotationRadians);
            PhysicalMountGeometry.RequirePose(proposed);
            Proposed = proposed;
            HasAcceptedSample = true;
            State = WorkbenchDragInputState.Moving;
            return LastOutcome = WorkbenchDragSampleOutcome.Accepted;
        }

        /// <summary>Call Sample at the actual release coordinate before Complete.</summary>
        public Placement Complete()
        {
            RequireOpen();
            if(!CanComplete)
                throw new InvalidOperationException("Release needs a valid in-viewport projected motion sample.");
            State = WorkbenchDragInputState.Completed;
            return Proposed;
        }

        public void Cancel()
        {
            if(State == WorkbenchDragInputState.Cancelled) return;
            RequireOpen();
            Proposed = Original;
            State = WorkbenchDragInputState.Cancelled;
        }
    }
}
