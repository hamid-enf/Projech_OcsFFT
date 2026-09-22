// =====================================================================
// ENF OcsFFT — Core / StaticIo / StaticIoBoard.cs
// ---------------------------------------------------------------------------
// R150 (D13, the Static I/O pack): the VIRTUAL GPIO bench — the WaveForms
// static-I/O pattern, honest edition.
//   · 16 virtual pins D0..D15 (the bench standard — ChannelCatalog's
//     digital count; the same names the scope/Logic Analyzer lanes use).
//   · Each pin is an LED (input) · Button (momentary output) · Toggle
//     (flip-flop output). The default is LED for every pin — a fresh
//     board reads, it does not drive.
//   · VIRTUAL JUMPERS: a wire from an output pin to an input pin — the
//     LED follows the driven level. This is the physical lab wire in
//     software: it teaches that static I/O is levels on wires, nothing
//     more. ONE SOURCE PER INPUT (a wire or a generator, never both —
//     two sources on one line is bus contention, refused in plain
//     language, never a silent override).
//   · The GENERATOR: a square wave feeding one input (the pattern-gen
//     seed). Level(t) = ((t·f) mod 1) < 0.5 — high the first half
//     period, exact and deterministic; the same arithmetic the Python
//     mirror ran before this file existed.
//   · Pin precedence: outputs drive; an input reads generator, then
//     wire, then 0 (the virtual board's pull-down — documented, not a
//     floating mystery).
//   · Snapshot(t) is a PURE function of (config, driven, t) — the model
//     owns no clock; the window does. Deterministic, mirrorable.
// HONEST SCOPE: this bench is SIMULATED. The real GPIO rides the 2.6
// STM32 wire (roadmap Epoch 2.6); when it lands, the same pin set maps
// to real hardware — the virtual jumpers become physical ones.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Channels;

namespace Enf.OcsFFT.Core.StaticIo
{
    /// <summary>What one virtual pin does.</summary>
    public enum StaticIoMode
    {
        /// <summary>An input — the LED shows the pin's level.</summary>
        Led,
        /// <summary>A momentary output — high while pressed.</summary>
        Button,
        /// <summary>A flip-flop output — stays until flipped.</summary>
        Toggle
    }

    /// <summary>One virtual jumper: an output pin driving an input pin.</summary>
    public sealed class StaticIoWire
    {
        /// <summary>The driving (Button/Toggle) pin index.</summary>
        public int FromOutput;
        /// <summary>The driven (LED) pin index.</summary>
        public int ToInput;
    }

    /// <summary>The evaluated state of all pins at one instant.</summary>
    public sealed class StaticIoSnapshot
    {
        /// <summary>Per-pin electrical level (D0 first).</summary>
        public bool[] Level;
        /// <summary>All levels as one word, D0 = LSB.</summary>
        public int WordAll;
        /// <summary>The instant this snapshot was taken at.</summary>
        public double TimeSeconds;
    }

    /// <summary>The virtual GPIO board — pure model, no clock, no UI.</summary>
    public sealed class StaticIoBoard
    {
        /// <summary>D0..D15 — the bench's digital width.</summary>
        public const int PinCount = ChannelCatalog.DigitalInputCount;

        private readonly StaticIoMode[] _modes = new StaticIoMode[PinCount];
        private readonly bool[] _driven = new bool[PinCount];
        private readonly Dictionary<int, int> _wires = new Dictionary<int, int>();
        private readonly Dictionary<int, double> _generators = new Dictionary<int, double>();

        public StaticIoBoard()
        {
            for (int i = 0; i < PinCount; i++) _modes[i] = StaticIoMode.Led;
        }

        // ---- configuration -------------------------------------------------

        /// <summary>Set one pin's mode. The pin starts fresh: its driven
        /// state resets and anything connected to it (a wire from/to it,
        /// a generator on it) is unplugged — like pulling the wire off a
        /// real pin before rewiring the breadboard.</summary>
        public void SetMode(int pin, StaticIoMode mode)
        {
            CheckPinRange(pin, "pin");
            if (mode != StaticIoMode.Led && mode != StaticIoMode.Button
                && mode != StaticIoMode.Toggle)
            {
                throw new ArgumentOutOfRangeException("mode",
                    "unknown pin mode " + (int)mode + ".");
            }
            _modes[pin] = mode;
            _driven[pin] = false;
            _wires.Remove(pin);
            List<int> unplugged = null;
            foreach (KeyValuePair<int, int> wire in _wires)
            {
                if (wire.Value == pin)
                {
                    if (unplugged == null) unplugged = new List<int>();
                    unplugged.Add(wire.Key);
                }
            }
            if (unplugged != null)
            {
                foreach (int toInput in unplugged) _wires.Remove(toInput);
            }
            _generators.Remove(pin);
        }

        /// <summary>The pin's current mode.</summary>
        public StaticIoMode ModeOf(int pin)
        {
            CheckPinRange(pin, "pin");
            return _modes[pin];
        }

        /// <summary>True when the pin drives (Button or Toggle).</summary>
        public bool IsOutput(int pin)
        {
            CheckPinRange(pin, "pin");
            return _modes[pin] != StaticIoMode.Led;
        }

        // ---- driving --------------------------------------------------------

        /// <summary>Press a Button pin (high while held).</summary>
        public void Press(int pin)
        {
            MustBe(pin, StaticIoMode.Button, "press");
            _driven[pin] = true;
        }

        /// <summary>Release a Button pin.</summary>
        public void Release(int pin)
        {
            MustBe(pin, StaticIoMode.Button, "release");
            _driven[pin] = false;
        }

        /// <summary>Set a Toggle pin's latched state.</summary>
        public void SetToggle(int pin, bool on)
        {
            MustBe(pin, StaticIoMode.Toggle, "set");
            _driven[pin] = on;
        }

        /// <summary>Flip a Toggle pin.</summary>
        public void Flip(int pin)
        {
            MustBe(pin, StaticIoMode.Toggle, "toggle");
            _driven[pin] = !_driven[pin];
        }

        private void MustBe(int pin, StaticIoMode mode, string action)
        {
            CheckPinRange(pin, "pin");
            if (_modes[pin] != mode)
            {
                throw new InvalidOperationException("D" + pin + " is "
                    + _modes[pin] + " — only " + mode + " pins " + action + ".");
            }
        }

        // ---- wiring (the virtual jumpers) ------------------------------------

        /// <summary>Wire an output pin to an input pin (one source per
        /// input; a wire never starts at an LED nor ends at a driver).</summary>
        public void AddWire(int fromOutput, int toInput)
        {
            CheckPinRange(fromOutput, "fromOutput");
            CheckPinRange(toInput, "toInput");
            if (!IsOutput(fromOutput))
            {
                throw new ArgumentException("D" + fromOutput
                    + " is an LED (input) — a wire starts at a Button/Toggle pin.");
            }
            if (IsOutput(toInput))
            {
                throw new ArgumentException("D" + toInput
                    + " is a Button/Toggle (output) — a wire ends at an LED pin.");
            }
            int existingFrom;
            if (_wires.TryGetValue(toInput, out existingFrom))
            {
                throw new ArgumentException("D" + toInput + " is already wired from D"
                    + existingFrom + " — one source per input.");
            }
            if (_generators.ContainsKey(toInput))
            {
                throw new ArgumentException("D" + toInput
                    + " is fed by the generator — one source per input (detach it first).");
            }
            _wires[toInput] = fromOutput;
        }

        /// <summary>Remove the wire feeding an input. True when one was removed.</summary>
        public bool RemoveWire(int toInput)
        {
            CheckPinRange(toInput, "toInput");
            return _wires.Remove(toInput);
        }

        /// <summary>A fresh copy of the wire list (never the live state).</summary>
        public List<StaticIoWire> GetWires()
        {
            var copy = new List<StaticIoWire>();
            foreach (KeyValuePair<int, int> wire in _wires)
            {
                copy.Add(new StaticIoWire { FromOutput = wire.Value, ToInput = wire.Key });
            }
            copy.Sort(delegate(StaticIoWire a, StaticIoWire b) { return a.ToInput.CompareTo(b.ToInput); });
            return copy;
        }

        // ---- the generator (a square wave feeding one input) ------------------

        /// <summary>Attach (or re-tune) the square-wave generator on an
        /// input pin. Replaces the existing frequency on that pin.</summary>
        public void AttachGenerator(int toInput, double frequencyHz)
        {
            CheckPinRange(toInput, "toInput");
            if (double.IsNaN(frequencyHz) || double.IsInfinity(frequencyHz)
                || frequencyHz <= 0)
            {
                throw new ArgumentException("the generator frequency must be > 0 (got "
                    + frequencyHz.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
            if (IsOutput(toInput))
            {
                throw new ArgumentException("D" + toInput
                    + " is a Button/Toggle (output) — the generator feeds an LED pin.");
            }
            if (_wires.ContainsKey(toInput))
            {
                throw new ArgumentException("D" + toInput + " is wired from D"
                    + _wires[toInput]
                    + " — one source per input (remove the wire first).");
            }
            _generators[toInput] = frequencyHz;
        }

        /// <summary>Detach the generator from an input. True when one was detached.</summary>
        public bool DetachGenerator(int toInput)
        {
            CheckPinRange(toInput, "toInput");
            return _generators.Remove(toInput);
        }

        /// <summary>The generator frequency on an input (0 = none).</summary>
        public double GetGeneratorHz(int input)
        {
            CheckPinRange(input, "input");
            double frequency;
            return _generators.TryGetValue(input, out frequency) ? frequency : 0.0;
        }

        // ---- evaluation ----------------------------------------------------------

        /// <summary>Evaluate every pin at one instant. Pure: the same
        /// (config, driven, t) always yields the same levels.</summary>
        public StaticIoSnapshot Snapshot(double timeSeconds)
        {
            if (double.IsNaN(timeSeconds) || double.IsInfinity(timeSeconds)
                || timeSeconds < 0)
            {
                throw new ArgumentOutOfRangeException("timeSeconds",
                    "the snapshot time must be >= 0 (got " + timeSeconds.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
            var snapshot = new StaticIoSnapshot
            {
                Level = new bool[PinCount],
                TimeSeconds = timeSeconds
            };
            int word = 0;
            for (int pin = 0; pin < PinCount; pin++)
            {
                bool level;
                if (_modes[pin] != StaticIoMode.Led)
                {
                    level = _driven[pin];
                }
                else
                {
                    double frequency;
                    int fromOutput;
                    if (_generators.TryGetValue(pin, out frequency))
                    {
                        level = (timeSeconds * frequency) % 1.0 < 0.5;
                    }
                    else if (_wires.TryGetValue(pin, out fromOutput))
                    {
                        level = _driven[fromOutput];
                    }
                    else
                    {
                        level = false;   // the virtual pull-down
                    }
                }
                snapshot.Level[pin] = level;
                if (level) word |= 1 << pin;
            }
            snapshot.WordAll = word;
            return snapshot;
        }

        private static void CheckPinRange(int pin, string name)
        {
            if (pin < 0 || pin >= PinCount)
            {
                throw new ArgumentOutOfRangeException(name,
                    "the pin index must be 0.." + (PinCount - 1) + " (got " + pin + ").");
            }
        }
    }
}
