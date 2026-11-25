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
            if (!_available || blockCount <= 0)
            {
                return false;
            }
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
            if (!_available || blockCount <= 0)
            {
                return false;
            }
            return enf_acq_fold_i16_blocks64(src, srcOffset, blockCount, outMin, outMax, outSum, outSumSq, dstOffset) == 0;
        }
    }
}
