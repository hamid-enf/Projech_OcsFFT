using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Ordered frame source. Implementations must validate the complete
    /// frame, preserve raw plane bytes, and document buffer ownership. A false
    /// result means the source ended, never that the capture is complete.
    /// Transport reordering/repair must happen BEFORE this interface.</summary>
    public interface IFrameSourceV2
    {
        bool ReadNext(out FrameV2 frame, out ReadOnlyMemory<byte> payload);
    }
}
