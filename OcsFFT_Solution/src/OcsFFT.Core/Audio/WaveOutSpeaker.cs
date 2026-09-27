// =====================================================================
// ENF OcsFFT — Core / Audio / WaveOutSpeaker.cs
// ---------------------------------------------------------------------------
// SL-2 (R216): the DEVICE half of the speaker playback — a thin winmm
// waveOut pump. No NuGet, in-box since Windows 3: waveOutOpen (stereo,
// 16-bit, 48 kS/s, WAVE_MAPPER), four pinned 10 ms buffers, one
// background pump thread that refills every returned buffer from the
// SpeakerEngine's ring. The engine owns ALL the math (mirror-pinned);
// this class owns only the device plumbing.
//
// Rules honored here:
//   * the pump thread is a background thread — a hung close can never
//     keep the process alive (LAW-C8's anti-freeze spirit);
//   * an open failure is a SOFT failure: IsOpen=false + OpenError set,
//     never a throw — the chart keeps playing, only the sound is gone;
//   * the callback does the minimum (sets an event), as winmm demands;
//   * Dispose is idempotent and joins the pump with a timeout.
// =====================================================================

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Enf.OcsFFT.Core.Audio
{
    /// <summary>The winmm pump: pulls frames from a SpeakerEngine to the
    /// default audio device.</summary>
    public sealed class WaveOutSpeaker : IDisposable
    {
        private const int BufferCount = 4;
        private const int FramesPerBuffer = 480;        // 10 ms at 48 kS/s
        private const int WaveMapper = -1;
        private const int CallbackFunction = 0x30000;
        private const int WomanDone = 0x3BD;            // WOM_DONE
        private const uint WhdrDone = 0x1;

        // ------------------------------------------------------------------
        // winmm interop
        // ------------------------------------------------------------------
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormatEx
        {
            public ushort FormatTag;      // 1 = PCM
            public ushort Channels;       // 2
            public uint SamplesPerSec;    // 48000
            public uint AvgBytesPerSec;   // 48000 * 4
            public ushort BlockAlign;     // 4
            public ushort BitsPerSample;  // 16
            public ushort ExtraSize;      // 0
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

        private delegate void WaveOutProc(IntPtr waveOut, int message,
            IntPtr instance, IntPtr param1, IntPtr param2);

        [DllImport("winmm.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int waveOutOpen(out IntPtr waveOut, int deviceId,
            ref WaveFormatEx format, WaveOutProc callback, IntPtr instance,
            int flags);

        [DllImport("winmm.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int waveOutPrepareHeader(IntPtr waveOut,
            IntPtr header, uint headerSize);

        [DllImport("winmm.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int waveOutWrite(IntPtr waveOut,
            IntPtr header, uint headerSize);

        [DllImport("winmm.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int waveOutUnprepareHeader(IntPtr waveOut,
            IntPtr header, uint headerSize);

        [DllImport("winmm.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int waveOutReset(IntPtr waveOut);

        [DllImport("winmm.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int waveOutClose(IntPtr waveOut);

        // ------------------------------------------------------------------
        // state
        // ------------------------------------------------------------------
        private readonly SpeakerEngine _engine;
        private readonly WaveOutProc _callback;        // kept alive (GC rule)
        private IntPtr _waveOut;
        private readonly short[][] _buffers = new short[BufferCount][];
        private readonly GCHandle[] _bufferPins = new GCHandle[BufferCount];
        private readonly WaveHdr[] _headers = new WaveHdr[BufferCount];
        private GCHandle _headerPin;
        private readonly AutoResetEvent _done = new AutoResetEvent(false);
        private Thread _pump;
        private volatile bool _running;

        /// <summary>True when the device opened and the pump runs.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>The soft open failure (null when open).</summary>
        public string OpenError { get; private set; }

        /// <summary>Open the default audio device and start pumping the
        /// engine's ring. A failure is SOFT: IsOpen stays false and
        /// OpenError carries the reason — the caller's chart/streams are
        /// never taken down with it.</summary>
        public WaveOutSpeaker(SpeakerEngine engine)
        {
            if (engine == null) throw new ArgumentNullException("engine");
            _engine = engine;
            _callback = OnWaveMessage;

            var format = new WaveFormatEx
            {
                FormatTag = 1,
                Channels = 2,
                SamplesPerSec = (uint)SpeakerEngine.DeviceRateHz,
                AvgBytesPerSec = (uint)(SpeakerEngine.DeviceRateHz * 4),
                BlockAlign = 4,
                BitsPerSample = 16,
                ExtraSize = 0
            };
            int result = waveOutOpen(out _waveOut, WaveMapper, ref format,
                _callback, IntPtr.Zero, CallbackFunction);
            if (result != 0)
            {
                OpenError = "The audio device refused to open (winmm result " +
                    result.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    ") — playback continues on the chart only.";
                return;
            }

            try
            {
                _headerPin = GCHandle.Alloc(_headers, GCHandleType.Pinned);
                for (int i = 0; i < BufferCount; i++)
                {
                    _buffers[i] = new short[FramesPerBuffer * 2];
                    _bufferPins[i] = GCHandle.Alloc(_buffers[i], GCHandleType.Pinned);
                    _headers[i].Data = Marshal.UnsafeAddrOfPinnedArrayElement(
                        _buffers[i], 0);
                    _headers[i].BufferLength = (uint)(_buffers[i].Length * 2);
                    _headers[i].Flags = 0;
                    waveOutPrepareHeader(_waveOut, HeaderPtr(i), HeaderSize);
                }

                _running = true;
                _pump = new Thread(PumpLoop)
                {
                    Name = "OcsFFT.SpeakerPump",
                    IsBackground = true
                };
                _pump.Start();

                // prime: every buffer starts DONE so the first pump pass
                // fills and submits all four
                for (int i = 0; i < BufferCount; i++) _headers[i].Flags = WhdrDone;
                _done.Set();
                IsOpen = true;
            }
            catch (Exception)
            {
                Dispose();
                OpenError = "The audio pump failed to start — playback " +
                    "continues on the chart only.";
            }
        }

        private static uint HeaderSize
        {
            get { return (uint)Marshal.SizeOf(typeof(WaveHdr)); }
        }

        private IntPtr HeaderPtr(int index)
        {
            return Marshal.UnsafeAddrOfPinnedArrayElement(_headers, index);
        }

        // the winmm callback: the MINIMUM (event set), per the docs
        private void OnWaveMessage(IntPtr waveOut, int message,
            IntPtr instance, IntPtr param1, IntPtr param2)
        {
            if (message == WomanDone) _done.Set();
        }

        private void PumpLoop()
        {
            while (_running)
            {
                _done.WaitOne(200);   // the timeout is the hung-close safety
                if (!_running) break;
                for (int i = 0; i < BufferCount; i++)
                {
                    if (!_running) break;
                    if ((_headers[i].Flags & WhdrDone) == 0) continue;
                    // refill from the engine's ring (zero-fills on deficit,
                    // counts the underrun — honest silence)
                    _engine.ReadInterleaved(_buffers[i], FramesPerBuffer);
                    _headers[i].Flags = 0;
                    waveOutWrite(_waveOut, HeaderPtr(i), HeaderSize);
                }
            }
        }

        /// <summary>Stop the pump, reset the device, release every pin.
        /// Idempotent.</summary>
        public void Dispose()
        {
            if (_pump != null)
            {
                _running = false;
                _done.Set();
                _pump.Join(500);
                _pump = null;
            }
            if (_waveOut != IntPtr.Zero)
            {
                waveOutReset(_waveOut);
                for (int i = 0; i < BufferCount; i++)
                {
                    if (_headers[i].Data != IntPtr.Zero)
                    {
                        waveOutUnprepareHeader(_waveOut, HeaderPtr(i), HeaderSize);
                    }
                }
                waveOutClose(_waveOut);
                _waveOut = IntPtr.Zero;
            }
            for (int i = 0; i < BufferCount; i++)
            {
                if (_bufferPins[i].IsAllocated) _bufferPins[i].Free();
            }
            if (_headerPin.IsAllocated) _headerPin.Free();
            IsOpen = false;
        }
    }
}
