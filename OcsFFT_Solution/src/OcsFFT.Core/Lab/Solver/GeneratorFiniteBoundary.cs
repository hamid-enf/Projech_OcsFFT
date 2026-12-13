using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum GeneratorFiniteBoundaryKind { BurstEnd, SweepHoldStart }

    /// <summary>A finite autonomous source-law boundary, not a predicted circuit
    /// transition. Periodic edges, noise knots and regulator active sets are not
    /// enumerated here. They retain their existing sampling/model requirements.</summary>
    public sealed class GeneratorFiniteBoundary
    {
        public int Channel { get; }
        public GeneratorFiniteBoundaryKind Kind { get; }
        public double EpochSeconds { get; }
        public double SourceAgeSeconds { get; }
        public double PhysicalSeconds { get; }
        public GeneratorSettings Settings { get; }
        public bool HasPossibleVoltageDiscontinuity { get { return Kind==GeneratorFiniteBoundaryKind.BurstEnd; } }
        public string Description { get; }

        internal GeneratorFiniteBoundary(int channel,GeneratorSettings settings,double epoch)
        {
            if(settings==null) throw new ArgumentNullException(nameof(settings));
            Channel=channel;
            Settings=settings;
            EpochSeconds=epoch;
            if(settings.Mode==GeneratorMode.Burst)
            {
                Kind=GeneratorFiniteBoundaryKind.BurstEnd;
                SourceAgeSeconds=settings.BurstCycles/settings.FrequencyHz;
                Description="Finite burst ends; the boundary sample uses the exact left-side waveform law. Later source samples use the post-burst offset plus source noise. Storage is not reset.";
            }
            else if(settings.Mode==GeneratorMode.LinearSweep||settings.Mode==GeneratorMode.LogSweep)
            {
                Kind=GeneratorFiniteBoundaryKind.SweepHoldStart;
                SourceAgeSeconds=settings.SweepSeconds;
                Description="One-shot sweep reaches its end and holds final frequency. Voltage is continuous; this is a source-law derivative boundary, not necessarily a receiver edge.";
            }
            else throw new ArgumentException("This generator mode has no finite autonomous boundary.");
            PhysicalSeconds=epoch+SourceAgeSeconds;
            if(!double.IsFinite(PhysicalSeconds)||PhysicalSeconds<=epoch)
                throw new ArgumentException("Finite source-law boundary cannot be represented after this physical source epoch.");
        }

        internal string Identity(long revision)
        {
            return "source-r"+revision.ToString(CultureInfo.InvariantCulture)+"-ch"+Channel.ToString(CultureInfo.InvariantCulture)
                +"-"+Kind+"-"+BitConverter.DoubleToInt64Bits(PhysicalSeconds).ToString("X16",CultureInfo.InvariantCulture);
        }

        public double BoundaryOpenCircuitLeftVolts()
        {
            return Kind==GeneratorFiniteBoundaryKind.BurstEnd?Settings.SourceVoltsAtBurstEndLeft():Settings.SourceVolts(SourceAgeSeconds);
        }

        public double BoundaryOpenCircuitRightVolts()
        {
            return Settings.SourceVolts(SourceAgeSeconds);
        }
    }

    public enum GeneratorBoundaryReceiptState
    {
        ReachedAwaitingLaterSample,
        LaterSampleAccepted,
        SourceChangedBeforeLaterSample
    }

    /// <summary>Acknowledges an accepted left-side boundary sample. A later
    /// sample is separately acknowledged; reaching a boundary at record end
    /// must not manufacture evidence that its right-side law was ever solved.</summary>
    public sealed class GeneratorBoundaryReceipt
    {
        public string Id { get; }
        public long TimelineRevision { get; }
        public GeneratorFiniteBoundary Boundary { get; }
        public double BoundarySeconds { get { return Boundary.PhysicalSeconds; } }
        public int Channel { get { return Boundary.Channel; } }
        public GeneratorFiniteBoundaryKind Kind { get { return Boundary.Kind; } }
        public double? FirstLaterAcceptedSampleSeconds { get; }
        public GeneratorBoundaryReceiptState State { get; }
        public double OpenCircuitLeftVolts { get; }
        public double OpenCircuitRightVolts { get; }
        public bool BoundarySampleUsesLeftLaw { get { return true; } }
        public string Limitation { get; }="Open-circuit source-law values, not measured terminal or receiver voltages. A finite boundary does not establish causal connectivity, settling, an impulse model, switch loss or complete source-edit replay.";

        internal GeneratorBoundaryReceipt(GeneratorFiniteBoundary boundary,long revision)
        {
            Boundary=boundary??throw new ArgumentNullException(nameof(boundary));
            if(revision<0) throw new ArgumentException("Source timeline revision must be nonnegative.");
            TimelineRevision=revision;
            Id=boundary.Identity(revision);
            OpenCircuitLeftVolts=boundary.BoundaryOpenCircuitLeftVolts();
            OpenCircuitRightVolts=boundary.BoundaryOpenCircuitRightVolts();
            State=GeneratorBoundaryReceiptState.ReachedAwaitingLaterSample;
        }

        private GeneratorBoundaryReceipt(GeneratorBoundaryReceipt previous,double? later,GeneratorBoundaryReceiptState state)
        {
            Boundary=previous.Boundary;
            TimelineRevision=previous.TimelineRevision;
            Id=previous.Id;
            OpenCircuitLeftVolts=previous.OpenCircuitLeftVolts;
            OpenCircuitRightVolts=previous.OpenCircuitRightVolts;
            FirstLaterAcceptedSampleSeconds=later;
            State=state;
        }

        internal GeneratorBoundaryReceipt AcceptLater(double physicalSeconds,bool sameSourceLaw)
        {
            if(State!=GeneratorBoundaryReceiptState.ReachedAwaitingLaterSample) return this;
            if(!double.IsFinite(physicalSeconds)||physicalSeconds<=BoundarySeconds)
                throw new ArgumentException("A right-side source-law acknowledgement needs a strictly later accepted physical sample.");
            return new GeneratorBoundaryReceipt(this,sameSourceLaw?physicalSeconds:(double?)null,
                sameSourceLaw?GeneratorBoundaryReceiptState.LaterSampleAccepted:GeneratorBoundaryReceiptState.SourceChangedBeforeLaterSample);
        }
    }
}
