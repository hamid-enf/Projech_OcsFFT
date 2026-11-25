// =====================================================================
// ENF OcsFFT — Core / Motion / MotorPlanner.cs
// ---------------------------------------------------------------------------
// R154: THE ALLOCATION. One owner decides which physical outputs a motor
// may take, and refuses honestly when the board cannot serve the request
// (his standing law: a capability the silicon does not have is LOCKED,
// never faked).
//
// The rules, straight from the firmware (see MotorMath's header):
//   1. A channel is owned by ONE consumer (a motor, the rack row, a
//      protocol). Two owners on one CCR register fight, and the last
//      writer silently wins — the worst kind of bug on a bench.
//   2. A PATTERN needs the timer's one DMA path: at most ONE patterned
//      consumer per timer (pat_by_tim[slot] in enf_pwm.c).
//   3. A timer's frequency is shared: two channels of TIM1 cannot run at
//      1 kHz and 50 Hz. The planner groups by timer and REFUSES a mix.
//   4. Servo/DC are static duties — they need no DMA, so they can share a
//      timer (same carrier) freely.
//   5. A stepper in DriverStepDir mode owns 2 outputs (STEP on a
//      pattern-capable pin, DIR on any pin of the same timer) and is the
//      timer's ONE patterned consumer.
//   6. A 4-wire/5-wire stepper owns 4 outputs on the SAME timer and is
//      HOST-clocked (see HostStepCeilingHz) — no pattern anywhere.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Core.Motion
{
    /// <summary>One physical output a motor has claimed.</summary>
    public sealed class MotorPin
    {
        public int OutputIndex;
        public int Timer;
        public int Channel;
        public string PinName = "";
        public string Role = "";     // "PWM", "DIR", "STEP", "EN", "A+", …
        public PwmOutputInfo Info;

        public override string ToString()
        {
            return Role + "=" + PinName + " (TIM" + Timer + " CH" + Channel + ")";
        }
    }

    /// <summary>A motor's live configuration.</summary>
    public sealed class MotorSlot
    {
        public MotorKind Kind;
        public string Name = "";
        public StepperWiring Wiring = StepperWiring.DriverStepDir;
        public StepperMode Mode = StepperMode.Full;
        public readonly List<MotorPin> Pins = new List<MotorPin>();

        /// <summary>Servo: the commanded angle. DC: the target speed.
        /// Stepper: the target RPM.</summary>
        public double Setpoint;

        /// <summary>DC/stepper safety: the duty ceiling this motor may
        /// ever receive (a gearbox, a belt, a small driver).</summary>
        public double MaxDutyPercent = 100.0;
        public double MinDutyPercent = 0.0;

        /// <summary>R183 hardware safety gate: every newly added motor starts
        /// Disarmed (Armed == false, zero pins driven) until the operator
        /// explicitly selects its pin(s) and arms output.</summary>
        public bool Armed;

        public bool HasPattern
        {
            get
            {
                foreach (MotorPin pin in Pins)
                {
                    if (pin.Role == "STEP") return true;
                }
                return false;
            }
        }

        public int TimerNumber
        {
            get { return Pins.Count > 0 ? Pins[0].Timer : 0; }
        }

        public string PinsText()
        {
            var sb = new System.Text.StringBuilder();
            foreach (MotorPin pin in Pins)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(pin.ToString());
            }
            return sb.ToString();
        }
    }

    /// <summary>The allocation result: a plan or a reason.</summary>
    public sealed class MotorAllocation
    {
        public MotorSlot Slot;
        public string Refusal;      // null when it succeeded

        public bool Ok { get { return Refusal == null; } }
    }

    /// <summary>The planner over a board's own descriptor.</summary>
    public sealed class MotorPlanner
    {
        private readonly List<PwmOutputInfo> _outputs;
        private readonly List<MotorSlot> _slots = new List<MotorSlot>();

        public MotorPlanner(List<PwmOutputInfo> outputs)
        {
            _outputs = outputs ?? new List<PwmOutputInfo>();
        }

        /// <summary>R183: read-only view of the board's PWM output descriptors for explicit pin selectors.</summary>
        public IList<PwmOutputInfo> Outputs
        {
            get { return _outputs.AsReadOnly(); }
        }

        /// <summary>R183: suggest a non-binding default tuple of free output indices on one compatible timer
        /// to pre-populate pin selector dropdowns WITHOUT claiming or energizing any hardware pin.</summary>
        public int[] SuggestDefaultOutputs(MotorKind kind, StepperWiring wiring, MotorSlot except = null)
        {
            int need = OutputCount(kind, wiring);
            var byTimer = new Dictionary<int, List<int>>();
            for (int i = 0; i < _outputs.Count; i++)
            {
                if (IsClaimed(i, except)) continue;
                int timer = _outputs[i].Timer;
                if (!byTimer.ContainsKey(timer)) byTimer[timer] = new List<int>();
                byTimer[timer].Add(i);
            }
            foreach (KeyValuePair<int, List<int>> pair in byTimer)
            {
                if (HasCarrierConflict(pair.Key, kind, except)) continue;
                if (kind == MotorKind.Stepper && TimerHasPattern(pair.Key, except)) continue;
                List<int> cands = pair.Value;
                if (cands.Count < need) continue;
                var chosen = new List<int>();
                for (int i = 0; i < cands.Count && chosen.Count < need; i++)
                {
                    if (kind == MotorKind.Stepper && wiring == StepperWiring.DriverStepDir
                        && chosen.Count == 0 && !_outputs[cands[i]].PatternCapable)
                    {
                        continue;
                    }
                    chosen.Add(cands[i]);
                }
                if (chosen.Count == need) return chosen.ToArray();
            }
            var fallback = new int[need];
            for (int k = 0; k < need; k++)
            {
                fallback[k] = _outputs.Count > 0 ? (k % _outputs.Count) : -1;
            }
            return fallback;
        }

        private bool HasCarrierConflict(int timer, MotorKind kind, MotorSlot except)
        {
            foreach (MotorSlot other in _slots)
            {
                if (other == except) continue;
                if (other.TimerNumber != timer) continue;
                if (other.Kind != kind) return true;
            }
            return false;
        }

        /// <summary>R183: explicitly validate and claim the exact user-selected output pin(s)
        /// for a motor when the operator clicks Arm Output. Refuses cleanly on duplicate pins,
        /// already-claimed pins, cross-timer pairs, carrier frequency conflicts, or non-DMA STEP pins.</summary>
        public MotorAllocation AllocateExplicit(MotorSlot slot, int[] outputIndices)
        {
            if (slot == null) throw new ArgumentNullException("slot");
            var result = new MotorAllocation { Slot = slot };
            int need = OutputCount(slot.Kind, slot.Wiring);
            if (_outputs.Count == 0)
            {
                result.Refusal = "the board described no PWM outputs — connect a board first (motors drive real pins).";
                return result;
            }
            if (outputIndices == null || outputIndices.Length != need)
            {
                result.Refusal = "explicit pin selection needs exactly " + need.ToString(CultureInfo.InvariantCulture)
                    + " pin(s) for " + slot.Kind + ".";
                return result;
            }

            for (int i = 0; i < need; i++)
            {
                int idx = outputIndices[i];
                if (idx < 0 || idx >= _outputs.Count || _outputs[idx] == null)
                {
                    result.Refusal = "pin slot " + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + " is out of range — choose a valid board PWM pin.";
                    return result;
                }
                for (int j = 0; j < i; j++)
                {
                    if (outputIndices[j] == idx)
                    {
                        result.Refusal = "pin " + _outputs[idx].PinName + " is selected twice ("
                            + RoleName(slot, j) + " and " + RoleName(slot, i)
                            + ") — each role needs its own physical pin.";
                        return result;
                    }
                }
                if (IsClaimed(idx, slot))
                {
                    result.Refusal = "pin " + _outputs[idx].PinName + " (TIM" + _outputs[idx].Timer
                        + " CH" + _outputs[idx].Channel + ") is already claimed by another armed motor — choose a free pin or disarm the other motor first.";
                    return result;
                }
            }

            int timer0 = _outputs[outputIndices[0]].Timer;
            for (int i = 1; i < need; i++)
            {
                PwmOutputInfo info = _outputs[outputIndices[i]];
                if (info.Timer != timer0)
                {
                    result.Refusal = RoleName(slot, 0) + " (" + _outputs[outputIndices[0]].PinName + " on TIM"
                        + timer0.ToString(CultureInfo.InvariantCulture) + ") and " + RoleName(slot, i)
                        + " (" + info.PinName + " on TIM" + info.Timer.ToString(CultureInfo.InvariantCulture)
                        + ") must share ONE hardware timer so carrier ARR stays coherent.";
                    return result;
                }
            }

            if (HasCarrierConflict(timer0, slot.Kind, slot))
            {
                result.Refusal = "TIM" + timer0.ToString(CultureInfo.InvariantCulture)
                    + " is already running a different motor family with a different PWM carrier frequency — pick pins on another timer.";
                return result;
            }

            if (slot.Kind == MotorKind.Stepper && slot.Wiring == StepperWiring.DriverStepDir)
            {
                PwmOutputInfo stepInfo = _outputs[outputIndices[0]];
                if (!stepInfo.PatternCapable)
                {
                    result.Refusal = "STEP pin " + stepInfo.PinName + " (TIM" + stepInfo.Timer + " CH" + stepInfo.Channel
                        + ") has no DMA pattern stream — select a [DMA]-capable pin for STEP.";
                    return result;
                }
                if (TimerHasPattern(timer0, slot))
                {
                    result.Refusal = "TIM" + timer0.ToString(CultureInfo.InvariantCulture)
                        + " already runs a DMA pulse pattern (one pattern per timer in firmware) — select STEP+DIR on another timer.";
                    return result;
                }
            }

            slot.Pins.Clear();
            for (int i = 0; i < need; i++)
            {
                int idx = outputIndices[i];
                PwmOutputInfo info = _outputs[idx];
                slot.Pins.Add(new MotorPin
                {
                    OutputIndex = idx,
                    Timer = info.Timer,
                    Channel = info.Channel,
                    PinName = info.PinName,
                    Info = info,
                    Role = RoleName(slot, i)
                });
            }
            if (!_slots.Contains(slot)) _slots.Add(slot);
            return result;
        }

        /// <summary>How many outputs a kind needs (0 = it depends on the
        /// wiring, see NeeedsFor).</summary>
        public static int OutputCount(MotorKind kind, StepperWiring wiring)
        {
            if (kind == MotorKind.Servo) return 1;
            if (kind == MotorKind.Dc) return 2;
            return wiring == StepperWiring.DriverStepDir ? 2 : 4;
        }

        /// <summary>Is this output index taken by any motor?</summary>
        public bool IsClaimed(int outputIndex, MotorSlot except = null)
        {
            foreach (MotorSlot slot in _slots)
            {
                if (slot == except) continue;
                foreach (MotorPin pin in slot.Pins)
                {
                    if (pin.OutputIndex == outputIndex) return true;
                }
            }
            return false;
        }

        /// <summary>Outputs on the same timer already used by a PATTERN.</summary>
        private bool TimerHasPattern(int timer, MotorSlot except)
        {
            foreach (MotorSlot slot in _slots)
            {
                if (slot == except) continue;
                if (slot.TimerNumber == timer && slot.HasPattern) return true;
            }
            return false;
        }

        private PwmOutputInfo Find(int index)
        {
            if (index < 0 || index >= _outputs.Count) return null;
            return _outputs[index];
        }

        /// <summary>Free outputs, in descriptor order.</summary>
        public List<int> FreeOutputs(MotorSlot except = null)
        {
            var free = new List<int>();
            for (int i = 0; i < _outputs.Count; i++)
            {
                if (!IsClaimed(i, except)) free.Add(i);
            }
            return free;
        }

        /// <summary>Try to allocate the slot. Returns the same object with
        /// Refusal set when the board cannot serve it — the caller shows
        /// the reason; nothing is half-allocated.</summary>
        public MotorAllocation Allocate(MotorSlot slot)
        {
            if (slot == null) throw new ArgumentNullException("slot");
            var result = new MotorAllocation { Slot = slot };
            int need = OutputCount(slot.Kind, slot.Wiring);
            if (_outputs.Count == 0)
            {
                result.Refusal = "the board described no PWM outputs — connect a board first "
                    + "(motors drive real pins; the simulation cannot).";
                return result;
            }

            // the candidate set: free outputs, grouped by timer
            var byTimer = new Dictionary<int, List<int>>();
            for (int i = 0; i < _outputs.Count; i++)
            {
                if (IsClaimed(i, slot)) continue;
                int timer = _outputs[i].Timer;
                if (!byTimer.ContainsKey(timer)) byTimer[timer] = new List<int>();
                byTimer[timer].Add(i);
            }

            // a patterned member needs a PatternCapable pin on a timer
            // that has no other patterned consumer
            foreach (KeyValuePair<int, List<int>> pair in byTimer)
            {
                List<int> candidates = pair.Value;
                if (candidates.Count < need) continue;
                if (slot.Kind == MotorKind.Stepper && TimerHasPattern(pair.Key, slot)) continue;

                var chosen = new List<int>();
                for (int i = 0; i < candidates.Count && chosen.Count < need; i++)
                {
                    if (slot.Kind == MotorKind.Stepper
                        && slot.Wiring == StepperWiring.DriverStepDir
                        && chosen.Count == 0 && !_outputs[candidates[i]].PatternCapable)
                    {
                        continue;   // STEP must be on a DMA-capable pin
                    }
                    chosen.Add(candidates[i]);
                }
                if (chosen.Count < need) continue;

                slot.Pins.Clear();
                for (int i = 0; i < chosen.Count; i++)
                {
                    PwmOutputInfo info = _outputs[chosen[i]];
                    slot.Pins.Add(new MotorPin
                    {
                        OutputIndex = chosen[i],
                        Timer = info.Timer,
                        Channel = info.Channel,
                        PinName = info.PinName,
                        Info = info,
                        Role = RoleName(slot, i)
                    });
                }
                if (!_slots.Contains(slot)) _slots.Add(slot);
                return result;
            }

            // the honest refusal, naming what was missing
            if (slot.Kind == MotorKind.Stepper && slot.Wiring == StepperWiring.DriverStepDir)
            {
                bool anyPatternFree = false;
                for (int i = 0; i < _outputs.Count; i++)
                {
                    if (!_outputs[i].PatternCapable) continue;
                    if (IsClaimed(i, slot)) continue;
                    if (!TimerHasPattern(_outputs[i].Timer, slot)) { anyPatternFree = true; break; }
                }
                result.Refusal = anyPatternFree
                    ? "the STEP pin needs " + need + " free outputs on ONE timer "
                      + "(the board's frequency is per timer) — finish or release another motor first."
                    : "no timer has a free DMA pattern for the STEP pin "
                      + "(one pattern per timer in this firmware) — a driver-mode stepper "
                      + "needs its own timer, or the next firmware phase (per-channel tables).";
                return result;
            }
            result.Refusal = "not enough free outputs: this motor needs " + need
                + " on one timer, the board has " + _outputs.Count + " in total and "
                + FreeOutputs(slot).Count + " are free.";
            return result;
        }

        private static string RoleName(MotorSlot slot, int index)
        {
            if (slot.Kind == MotorKind.Servo) return "PWM";
            if (slot.Kind == MotorKind.Dc) return index == 0 ? "PWM" : "DIR";
            if (slot.Wiring == StepperWiring.DriverStepDir)
            {
                return index == 0 ? "STEP" : "DIR";
            }
            return index == 0 ? "A+" : index == 1 ? "A-" : index == 2 ? "B+" : "B-";
        }

        /// <summary>Release a slot (its outputs become free).</summary>
        public void Release(MotorSlot slot)
        {
            if (slot == null) return;
            slot.Armed = false;
            _slots.Remove(slot);
            slot.Pins.Clear();
        }

        /// <summary>A whole-board summary — what the panel's header says
        /// without the operator counting rows.</summary>
        public string Summary()
        {
            int servos = 0, dc = 0, steppers = 0;
            foreach (MotorSlot slot in _slots)
            {
                if (slot.Kind == MotorKind.Servo) servos++;
                else if (slot.Kind == MotorKind.Dc) dc++;
                else steppers++;
            }
            return servos.ToString(CultureInfo.InvariantCulture) + " servo · "
                + dc.ToString(CultureInfo.InvariantCulture) + " DC · "
                + steppers.ToString(CultureInfo.InvariantCulture) + " stepper · "
                + FreeOutputs().Count.ToString(CultureInfo.InvariantCulture) + " of "
                + _outputs.Count.ToString(CultureInfo.InvariantCulture) + " outputs free";
        }
    }
}
