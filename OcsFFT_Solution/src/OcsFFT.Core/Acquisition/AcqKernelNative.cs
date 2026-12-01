using System;
using System.Runtime.InteropServices;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Experimental P/Invoke bridge to the scalar Enf.AcqKernel.dll fold kernel.
    /// It is not yet selected by the pyramid ingestion path; availability alone
    /// is not evidence that native acceleration or a throughput target is met.
    /// </summary>
    internal static class AcqKernelNative
    {
        public const string DllName = "Enf.AcqKernel.dll";
        public const int ExpectedAbiVersion = 1;

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int enf_acq_abi_version();

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int enf_acq_fold_i8_blocks64(
            [In] sbyte[] src,
            int srcOffset,
            int blockCount,
            [Out] short[] outMin,
            [Out] short[] outMax,
            [Out] long[] outSum,
            [Out] ulong[] outSumSq,
            int dstOffset);

        [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int enf_acq_fold_i16_blocks64(
            [In] short[] src,
            int srcOffset,
            int blockCount,
            [Out] short[] outMin,
            [Out] short[] outMax,
            [Out] long[] outSum,
            [Out] ulong[] outSumSq,
            int dstOffset);

        private static readonly bool _available;
        private static readonly string _probeStatus;

        static AcqKernelNative()
        {
            bool ok = false;
            string status = "managed System.Runtime.Intrinsics active";
            try
            {
                int v = enf_acq_abi_version();
                if (v == ExpectedAbiVersion)
                {
                    ok = true;
                    status = "Enf.AcqKernel.dll ABI v" + v + " available";
                }
                else
                {
                    status = "Enf.AcqKernel.dll ABI mismatch (" + v + " != " + ExpectedAbiVersion + ")";
                }
            }
            catch (DllNotFoundException)
            {
                status = "Enf.AcqKernel.dll not present (using .NET 10 AVX2/SSE2 intrinsics)";
            }
            catch (BadImageFormatException)
            {
                status = "Enf.AcqKernel.dll bitness mismatch (using .NET 10 AVX2/SSE2 intrinsics)";
            }
            catch (EntryPointNotFoundException)
            {
                status = "Enf.AcqKernel.dll entry point missing (using .NET 10 AVX2/SSE2 intrinsics)";
            }
            catch (Exception ex)
            {
                status = "Enf.AcqKernel.dll probe error: " + ex.GetType().Name;
            }
            _available = ok;
            _probeStatus = status;
        }

        public static bool Available
        {
            get { return _available; }
        }

        public static string ProbeStatus
        {
            get { return _probeStatus; }
        }

        // Native code receives pointers, not managed array lengths. Validate
        // all ranges before crossing the interop boundary, using long to avoid
        // overflow in offset + 64 * blockCount.
        private static bool ValidBuffers(int sourceLength, int srcOffset, int blockCount,
            short[] outMin, short[] outMax, long[] outSum, ulong[] outSumSq, int dstOffset)
        {
            if (srcOffset < 0 || dstOffset < 0 || blockCount <= 0 || outMin == null
                || outMax == null || outSum == null || outSumSq == null) return false;
            long sourceEnd = (long)srcOffset + 64L * blockCount;
            long destinationEnd = (long)dstOffset + blockCount;
            return sourceEnd <= sourceLength && destinationEnd <= outMin.Length
                && destinationEnd <= outMax.Length && destinationEnd <= outSum.Length
                && destinationEnd <= outSumSq.Length;
        }

        public static bool TryFoldInt8Blocks64(
            sbyte[] src,
            int srcOffset,
            int blockCount,
            short[] outMin,
            short[] outMax,
            long[] outSum,
            ulong[] outSumSq,
            int dstOffset)
        {
            if (!_available || src == null || !ValidBuffers(src.Length, srcOffset, blockCount,
                outMin, outMax, outSum, outSumSq, dstOffset)) return false;
            return enf_acq_fold_i8_blocks64(src, srcOffset, blockCount, outMin, outMax, outSum, outSumSq, dstOffset) == 0;
        }

        public static bool TryFoldInt16Blocks64(
            short[] src,
            int srcOffset,
            int blockCount,
            short[] outMin,
            short[] outMax,
            long[] outSum,
            ulong[] outSumSq,
            int dstOffset)
        {
            if (!_available || src == null || !ValidBuffers(src.Length, srcOffset, blockCount,
                outMin, outMax, outSum, outSumSq, dstOffset)) return false;
            return enf_acq_fold_i16_blocks64(src, srcOffset, blockCount, outMin, outMax, outSum, outSumSq, dstOffset) == 0;
        }
    }
}
