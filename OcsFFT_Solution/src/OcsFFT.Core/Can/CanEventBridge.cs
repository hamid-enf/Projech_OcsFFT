// =====================================================================
// ENF OcsFFT — Core / Can / CanEventBridge.cs
// ---------------------------------------------------------------------------
// R143 (E4.3, the CAN pack's closing item): the CAN → EVENT DB bridge
// — decoded frames become TYPED EVENTS on a UnifiedCapture, so the
// EventDatabase (the queryable/filterable view) serves them exactly as
// it serves the Logic Analyzer's decode output:
//   · a decoded frame  -> Kind "decode", Source "can",
//     Label "EEC1: EngineTorque = 50 %; EngineSpeed = 2150 rpm; …"
//   · an unknown id    -> Kind "error", Source "can",
//     Label "id 0x00000111 — not in the database" (an honest verdict
//     as an event — it lands in the timeline, never silently dropped)
//   · Lane/Channel stay -1 (CAN is neither a digital lane nor an
//     analog channel).
// Describe() is the SINGLE source of the human text — the window's log
// rows and the event labels can never drift apart.
// The bridge takes CLEAN frames (the log parser skips malformed lines);
// a frame that cannot decode throws with a plain-language message.
// Goldens mirrored in Python BEFORE this code.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Can
{
    /// <summary>One clean log frame with its timeline position.</summary>
    public sealed class CanLogFrame
    {
        public double TimeSeconds;
        public uint Id;
        public byte[] Data;
    }

    /// <summary>Decoded frames → typed events (the Event DB feed).</summary>
    public static class CanEventBridge
    {
        /// <summary>The human text for one decoded frame — the single
        /// source used by BOTH the log rows and the event labels:
        /// "Name: Sig = value unit [label]; Sig2 = …".</summary>
        public static string Describe(CanMessage message,
            System.Collections.Generic.List<CanDecodedSignal> signals)
        {
            if (message == null) throw new ArgumentNullException("message");
            if (signals == null) throw new ArgumentNullException("signals");
            var parts = new List<string>(signals.Count);
            foreach (CanDecodedSignal signal in signals)
            {
                string text = signal.SignalName + " = "
                    + signal.PhysicalValue.ToString("0.###",
                        CultureInfo.InvariantCulture);
                if (!string.IsNullOrEmpty(signal.Unit))
                {
                    text += " " + signal.Unit;
                }
                if (!string.IsNullOrEmpty(signal.Label))
                {
                    text += " [" + signal.Label + "]";
                }
                parts.Add(text);
            }
            return message.Name + ": " + string.Join("; ", parts);
        }

        /// <summary>Build the event capture for a frame list. Frames need
        /// not be time-sorted (the EventDatabase sorts, stable); times
        /// must be finite and >= 0; data must be non-empty. Unknown ids
        /// become "error" events (never dropped, never guessed).</summary>
        public static UnifiedCapture Build(CanDatabase database,
            IList<CanLogFrame> frames)
        {
            if (database == null) throw new ArgumentNullException("database");
            if (frames == null || frames.Count == 0)
            {
                throw new ArgumentException("no frames — nothing to bridge.");
            }
            var capture = new UnifiedCapture
            {
                SourceType = "can-log",
                TriggerDescription = "CAN log replay: " + frames.Count
                    + " frame(s), " + database.MessageCount + " message(s) in the database"
            };
            for (int i = 0; i < frames.Count; i++)
            {
                CanLogFrame frame = frames[i];
                if (frame == null)
                {
                    throw new ArgumentException("frame " + i + " is null.");
                }
                if (double.IsNaN(frame.TimeSeconds) || double.IsInfinity(frame.TimeSeconds)
                    || frame.TimeSeconds < 0)
                {
                    throw new ArgumentException("frame " + i + " has an invalid time ("
                        + frame.TimeSeconds.ToString("0.###",
                            CultureInfo.InvariantCulture) + " s).");
                }
                if (frame.Data == null || frame.Data.Length == 0)
                {
                    throw new ArgumentException("frame " + i + " has no data bytes.");
                }
                CanMessage message;
                if (!database.TryGetMessage(frame.Id, out message))
                {
                    capture.Events.Add(new CaptureEvent
                    {
                        TimeSeconds = frame.TimeSeconds,
                        Kind = "error",
                        Source = "can",
                        Label = "id 0x" + frame.Id.ToString("X8",
                            CultureInfo.InvariantCulture)
                            + " — not in the database"
                    });
                    continue;
                }
                List<CanDecodedSignal> signals = CanDecoder.Decode(message, frame.Data);
                capture.Events.Add(new CaptureEvent
                {
                    TimeSeconds = frame.TimeSeconds,
                    Kind = "decode",
                    Source = "can",
                    Label = Describe(message, signals)
                });
            }
            return capture;
        }
    }
}
