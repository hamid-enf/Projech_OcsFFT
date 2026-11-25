// Test-only adapter: compile the actual product decoder with the shared
// independent vector runner; no stream or capability is enabled.
internal static class PackedDecoder
{
    internal static short[] Decode(int bits, int count, byte[] payload)
    {
        return Enf.OcsFFT.Transport.EnfPackedAdc.Decode(bits, count, payload);
    }
}
