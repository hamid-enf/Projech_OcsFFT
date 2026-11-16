// =====================================================================
// ENF OcsFFT — Core / Audio / WaveInMicrophone.cs
// ---------------------------------------------------------------------
// LX-12: Live sound-card input via winmm waveIn* (zero NuGet, same
// architecture as WaveOutSpeaker.cs):
//   * 8 pinned buffers, callback sets an AutoResetEvent only
//   * Background pump thread writes PCM16 mono/stereo into a bounded ring
//   * Open failure is soft (IsOpen=false + OpenError, never throws)
//   * Explicit clock-domain note: PC sound-card clock is NOT synchronized
//     to the ENF STM32 hardware sample clock.
// =====================================================================

using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace Enf.OcsFFT.Core.Audio
{
    public sealed class WaveInMicrophone : IDisposable
    {
        public const string ClockSyncNote = "PC sound-card audio clock is independent and unsynchronized with the ENF board clock.";

        private const int BufferCount = 8;
        private const int CallbackFunction = 0x30000;
        private const int WimData = 0x3C0;
        private const uint WhdrDone = 0x1;
        private const uint WaveMapper = 0xFFFFFFFF;

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormatEx
        {
            public ushort FormatTag;
            public ushort Channels;
            public uint SamplesPerSec;
            public uint AvgBytesPerSec;
            public ushort BlockAlign;
            public ushort BitsPerSample;
            public ushort ExtraSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHdr
        {
            public IntPtr Data;
            public uint BufferLength;
            public uint BytesRecorded;
            public IntPtr User;
            public uint Flags;
            public uint Loops;
            public IntPtr Next;
            public IntPtr Reserved;
        }

        private delegate void WaveInProc(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

        [DllImport("winmm.dll")]
        private static extern int waveInGetNumDevs();

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(out IntPtr phwi, uint uDeviceID, ref WaveFormatEx pwfx,
            WaveInProc dwCallback, IntPtr dwInstance, int fdwOpen);

        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, int cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, int cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, int cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr hwi);

        private readonly object _ringGate = new object();
        private readonly double[] _ring;
        private int _ringHead;
        private int _ringCount;

        private readonly int _sampleRateHz;
        private readonly int _channels;
        private readonly int _framesPerBuffer;

        private IntPtr _hWaveIn;
        private WaveInProc _callbackDelegate;
        private AutoResetEvent _dataReadyEvent;
        private Thread _pumpThread;
        private volatile bool _stopRequested;

        private GCHandle[] _dataHandles;
        private byte[][] _pcmBuffers;
        private IntPtr[] _headerPtrs;

        public bool IsOpen { get; private set; }
        public string OpenError { get; private set; }
        public int SampleRateHz { get { return _sampleRateHz; } }
        public int Channels { get { return _channels; } }
        public long TotalFramesCaptured { get; private set; }

        public WaveInMicrophone(int sampleRateHz = 48000, int channels = 1, int framesPerBuffer = 480, int ringCapacitySamples = 480000)
        {
            if (sampleRateHz < 8000) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (channels < 1 || channels > 2) throw new ArgumentOutOfRangeException("channels");
            if (framesPerBuffer < 64) throw new ArgumentOutOfRangeException("framesPerBuffer");
            if (ringCapacitySamples < framesPerBuffer) throw new ArgumentOutOfRangeException("ringCapacitySamples");

            _sampleRateHz = sampleRateHz;
            _channels = channels;
            _framesPerBuffer = framesPerBuffer;
            _ring = new double[ringCapacitySamples];
        }

        public static int GetDeviceCount()
        {
            try
            {
                return waveInGetNumDevs();
            }
            catch
            {
                return 0;
            }
        }

        public bool TryOpen(uint deviceId = WaveMapper)
        {
            if (IsOpen) return true;
            try
            {
                if (waveInGetNumDevs() <= 0)
                {
                    OpenError = "No Windows waveIn recording device found.";
                    return false;
                }

                var wfx = new WaveFormatEx
                {
                    FormatTag = 1,
                    Channels = (ushort)_channels,
                    SamplesPerSec = (uint)_sampleRateHz,
                    BlockAlign = (ushort)(_channels * 2),
                    AvgBytesPerSec = (uint)(_sampleRateHz * _channels * 2),
                    BitsPerSample = 16,
                    ExtraSize = 0
                };

                _callbackDelegate = OnWaveInCallback;
                _dataReadyEvent = new AutoResetEvent(false);

                int rc = waveInOpen(out _hWaveIn, deviceId, ref wfx, _callbackDelegate, IntPtr.Zero, CallbackFunction);
                if (rc != 0 || _hWaveIn == IntPtr.Zero)
                {
                    OpenError = "waveInOpen failed with MMRESULT " + rc.ToString(CultureInfo.InvariantCulture) + ".";
                    CleanupNativeHandles();
                    return false;
                }

                int bufBytes = _framesPerBuffer * _channels * 2;
                int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
                _pcmBuffers = new byte[BufferCount][];
                _dataHandles = new GCHandle[BufferCount];
                _headerPtrs = new IntPtr[BufferCount];

                for (int i = 0; i < BufferCount; i++)
                {
                    _pcmBuffers[i] = new byte[bufBytes];
                    _dataHandles[i] = GCHandle.Alloc(_pcmBuffers[i], GCHandleType.Pinned);
                    var hdr = new WaveHdr
                    {
                        Data = _dataHandles[i].AddrOfPinnedObject(),
                        BufferLength = (uint)bufBytes
                    };
                    _headerPtrs[i] = Marshal.AllocHGlobal(hdrSize);
                    Marshal.StructureToPtr(hdr, _headerPtrs[i], false);

                    waveInPrepareHeader(_hWaveIn, _headerPtrs[i], hdrSize);
                    waveInAddBuffer(_hWaveIn, _headerPtrs[i], hdrSize);
                }

                _stopRequested = false;
                _pumpThread = new Thread(PumpLoop)
                {
                    IsBackground = true,
                    Name = "WaveInMicrophonePump"
                };
                _pumpThread.Start();

                rc = waveInStart(_hWaveIn);
                if (rc != 0)
                {
                    OpenError = "waveInStart failed with MMRESULT " + rc.ToString(CultureInfo.InvariantCulture) + ".";
                    Dispose();
                    return false;
                }

                IsOpen = true;
                OpenError = null;
                return true;
            }
            catch (Exception ex)
            {
                OpenError = ex.Message;
                CleanupNativeHandles();
                return false;
            }
        }

        /// <summary>Software loopback / synthetic injection into the bounded ring
        /// for headless testing without a physical microphone.</summary>
        public void InjectNormalizedSamples(double[] monoSamples)
        {
            if (monoSamples == null || monoSamples.Length == 0) return;
            lock (_ringGate)
            {
                for (int i = 0; i < monoSamples.Length; i++)
                {
                    _ring[_ringHead] = monoSamples[i];
                    _ringHead = (_ringHead + 1) % _ring.Length;
                    if (_ringCount < _ring.Length) _ringCount++;
                }
                TotalFramesCaptured += monoSamples.Length;
            }
        }

        /// <summary>Copy up to maxSamples most recent mono samples in chronological order.</summary>
        public double[] ReadLatest(int maxSamples)
        {
            if (maxSamples <= 0) return new double[0];
            lock (_ringGate)
            {
                int count = Math.Min(maxSamples, _ringCount);
                var result = new double[count];
                int start = (_ringHead - count + _ring.Length) % _ring.Length;
                for (int i = 0; i < count; i++)
                {
                    result[i] = _ring[(start + i) % _ring.Length];
                }
                return result;
            }
        }

        private void OnWaveInCallback(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
        {
            if (uMsg == WimData && _dataReadyEvent != null)
            {
                try { _dataReadyEvent.Set(); } catch { }
            }
        }

        private void PumpLoop()
        {
            int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
            while (!_stopRequested)
            {
                _dataReadyEvent.WaitOne(50);
                if (_stopRequested || _hWaveIn == IntPtr.Zero) break;

                for (int i = 0; i < BufferCount; i++)
                {
                    if (_headerPtrs[i] == IntPtr.Zero) continue;
                    var hdr = (WaveHdr)Marshal.PtrToStructure(_headerPtrs[i], typeof(WaveHdr));
                    if ((hdr.Flags & WhdrDone) != 0)
                    {
                        int recorded = (int)hdr.BytesRecorded;
                        if (recorded > 0)
                        {
                            PushPcm16Bytes(_pcmBuffers[i], recorded);
                        }
                        if (!_stopRequested)
                        {
                            waveInAddBuffer(_hWaveIn, _headerPtrs[i], hdrSize);
                        }
                    }
                }
            }
        }

        private void PushPcm16Bytes(byte[] bytes, int byteCount)
        {
            int frameBytes = _channels * 2;
            int frames = byteCount / frameBytes;
            if (frames <= 0) return;

            lock (_ringGate)
            {
                for (int f = 0; f < frames; f++)
                {
                    int off = f * frameBytes;
                    double val;
                    if (_channels == 1)
                    {
                        short s = (short)(bytes[off] | (bytes[off + 1] << 8));
                        val = s / 32768.0;
                    }
                    else
                    {
                        short sl = (short)(bytes[off] | (bytes[off + 1] << 8));
                        short sr = (short)(bytes[off + 2] | (bytes[off + 3] << 8));
                        val = 0.5 * (sl + sr) / 32768.0;
                    }
                    _ring[_ringHead] = val;
                    _ringHead = (_ringHead + 1) % _ring.Length;
                    if (_ringCount < _ring.Length) _ringCount++;
                }
                TotalFramesCaptured += frames;
            }
        }

        public void Dispose()
        {
            _stopRequested = true;
            IsOpen = false;
            if (_dataReadyEvent != null)
            {
                try { _dataReadyEvent.Set(); } catch { }
            }
            if (_pumpThread != null && _pumpThread.IsAlive)
            {
                _pumpThread.Join(500);
            }
            CleanupNativeHandles();
        }

        private void CleanupNativeHandles()
        {
            if (_hWaveIn != IntPtr.Zero)
            {
                try { waveInReset(_hWaveIn); } catch { }
                if (_headerPtrs != null)
                {
                    int hdrSize = Marshal.SizeOf(typeof(WaveHdr));
                    for (int i = 0; i < _headerPtrs.Length; i++)
                    {
                        if (_headerPtrs[i] != IntPtr.Zero)
                        {
                            try { waveInUnprepareHeader(_hWaveIn, _headerPtrs[i], hdrSize); } catch { }
                            Marshal.FreeHGlobal(_headerPtrs[i]);
                            _headerPtrs[i] = IntPtr.Zero;
                        }
                    }
                }
                try { waveInClose(_hWaveIn); } catch { }
                _hWaveIn = IntPtr.Zero;
            }
            if (_dataHandles != null)
            {
                for (int i = 0; i < _dataHandles.Length; i++)
                {
                    if (_dataHandles[i].IsAllocated) _dataHandles[i].Free();
                }
                _dataHandles = null;
            }
            if (_dataReadyEvent != null)
            {
                _dataReadyEvent.Dispose();
                _dataReadyEvent = null;
            }
        }
    }
}
