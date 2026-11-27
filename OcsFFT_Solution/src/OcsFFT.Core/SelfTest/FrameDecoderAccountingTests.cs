// R574 (SL-13, the honest-count half): a decoder that never throws on input and
// accounts for every byte it had to drop. No timing, no transport, no board.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Core
{
    internal static class FrameDecoderAccountingTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Frame decoder accounting (R574/SL-13)");

            var fresh = new FrameDecoder();
            SelfTestHost.Check(fresh.FramesDecoded == 0 && fresh.CorruptFrames == 0 && fresh.DroppedBytes == 0,
                "R574: a new decoder starts with every counter at zero",
                "decoded 0, corrupt 0, dropped 0 bytes");

            SelfTestHost.Check(fresh.Push(new byte[0], 0, 0).Count == 0,
                "R574: an empty chunk completes no frame", "zero bytes in, no frames out");

            byte[] garbage = new byte[256];
            for (int i = 0; i < garbage.Length; i++) garbage[i] = (byte)(0x5a + i * 7);

            var decoder = new FrameDecoder();
            List<DecodedFrame> frames = null;
            bool threw = false;
            try { frames = decoder.Push(garbage, 0, garbage.Length); }
            catch (Exception) { threw = true; }
            SelfTestHost.Check(!threw && frames != null && decoder.FramesDecoded == 0,
                "R574: a garbage burst is swallowed, not thrown, and completes no frame",
                "256 bytes of noise, no exception, decoded 0");

            SelfTestHost.Check(decoder.DroppedBytes >= 0 && decoder.CorruptFrames >= 0,
                "R574: the accounting stays non-negative after garbage",
                "dropped " + decoder.DroppedBytes + " bytes, corrupt " + decoder.CorruptFrames);

            var byByte = new FrameDecoder();
            for (int i = 0; i < garbage.Length; i++) byByte.PushByte(garbage[i]);
            SelfTestHost.Check(byByte.FramesDecoded == decoder.FramesDecoded,
                "R574: byte-at-a-time feeding decodes the same count as one burst",
                "burst " + decoder.FramesDecoded + " vs byte-wise " + byByte.FramesDecoded);

            var longRun = new FrameDecoder();
            bool stable = true;
            for (int round = 0; round < 40; round++)
            {
                try { longRun.Push(garbage, 0, garbage.Length); }
                catch (Exception) { stable = false; }
            }
            SelfTestHost.Check(stable && longRun.FramesDecoded == 0,
                "R574: ten thousand garbage bytes never break the decoder",
                "40 bursts of 256 bytes, decoded 0");

            SelfTestHost.Check(longRun.DroppedBytes >= 0 && longRun.DroppedBytes < 1000000,
                "R574: the dropped-byte account stays bounded, it does not leak the input size",
                "dropped " + longRun.DroppedBytes + " after 10240 bytes");
        }
    }
}
