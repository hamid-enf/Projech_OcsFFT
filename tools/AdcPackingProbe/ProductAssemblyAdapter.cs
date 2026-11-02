using System;
using System.Reflection;
using Enf.OcsFFT.Transport;

// Exercise the *compiled product assembly* without making its intentionally
// internal, unused codec a public API. Unwrap reflection's exception so the
// shared malformed-input checks see the actual product exception types.
internal static class PackedDecoder
{
    private static readonly MethodInfo Decoder = typeof(EnfDevice).Assembly
        .GetType("Enf.OcsFFT.Transport.EnfPackedAdc", true)
        .GetMethod("Decode", BindingFlags.Static | BindingFlags.NonPublic);

    internal static short[] Decode(int bits, int count, byte[] payload)
    {
        try { return (short[])Decoder.Invoke(null, new object[] { bits, count, payload }); }
        catch (TargetInvocationException ex)
        {
            if (ex.InnerException != null) throw ex.InnerException;
            throw;
        }
    }
}
