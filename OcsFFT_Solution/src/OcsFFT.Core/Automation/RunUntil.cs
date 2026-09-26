using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>The run-until stop policy.</summary>
    public enum RunUntilMode
    {
        /// <summary>Stop when the TOTAL passes reach N.</summary>
        PassCount = 0,
        /// <summary>Stop when the TOTAL fails reach N.</summary>
        FailCount = 1,
        /// <summary>Stop at N consecutive passes.</summary>
        ConsecutivePass = 2,
        /// <summary>Stop at N consecutive fails.</summary>
        ConsecutiveFail = 3
    }

    /// <summary>The campaign configuration: the mode, the target N and
    /// the hard budget (every mode — a streak hunt cannot run
    /// forever). The budget must sit at or above the target.</summary>
    public sealed class RunUntilConfig
    {
        public readonly RunUntilMode Mode;
        public readonly int N;
        public readonly int MaxRuns;

        public RunUntilConfig(RunUntilMode mode, int n, int maxRuns)
        {
            if ((int)mode < 0 || (int)mode > 3)
            {
                throw new ArgumentException(
                    "The run-until mode is not one of the four.");
            }
            if (n < 1)
            {
                throw new ArgumentException(
                    "The target must be at least one run.");
            }
            if (maxRuns < 1)
            {
                throw new ArgumentException(
                    "The run budget must be at least one run.");
            }
            if (maxRuns < n)
            {
                throw new ArgumentException(
                    "The run budget must be at least the target.");
            }
            Mode = mode;
            N = n;
            MaxRuns = maxRuns;
        }
    }

    /// <summary>The R206 run-until campaign engine (the automation
    /// epoch's first piece): the production-line RUN-UNTIL policy over
    /// sequence verdicts — the SoundCheck "run until pass" face. The
    /// engine is PURE POLICY — it judges verdicts, it never owns an
    /// acquisition (the app feeds one verdict per sequence run; the
    /// R197 honesty rule: a run-until needs the automation epoch, and
    /// this IS that epoch's core). The GOAL beats the BUDGET when both
    /// complete on the same run (the goal was met on the last allowed
    /// run — that is a pass, not a budget-out). A verdict recorded
    /// after the stop is refused: a late verdict would corrupt the
    /// stats of a finished campaign.</summary>
    public sealed class RunUntilCampaign
    {
        private readonly RunUntilConfig _config;

        public RunUntilCampaign(RunUntilConfig config)
        {
            if (config == null)
            {
                throw new ArgumentException(
                    "The campaign configuration must not be null.");
            }
            _config = config;
        }

        /// <summary>The runs recorded so far.</summary>
        public int RunsTotal;
        /// <summary>The passing runs.</summary>
        public int Passes;
        /// <summary>The failing runs.</summary>
        public int Fails;
        /// <summary>True once the campaign has stopped.</summary>
        public bool Stopped;
        /// <summary>The stop reason (empty while running).</summary>
        public string Reason = "";

        private string _streakKind;
        private int _streakLen;
        private int _bestPassStreak;
        private int _bestFailStreak;

        /// <summary>Record one run's verdict. Returns true when the
        /// campaign STOPPED on this verdict (the goal met, or the
        /// budget reached).</summary>
        public bool Record(bool passed)
        {
            if (Stopped)
            {
                throw new ArgumentException(
                    "The campaign is finished - no more verdicts.");
            }
            RunsTotal++;
            if (passed)
            {
                Passes++;
            }
            else
            {
                Fails++;
            }
            string kind = passed ? "pass" : "fail";
            if (_streakKind == kind)
            {
                _streakLen++;
            }
            else
            {
                _streakKind = kind;
                _streakLen = 1;
            }
            if (passed)
            {
                if (_streakLen > _bestPassStreak)
                {
                    _bestPassStreak = _streakLen;
                }
            }
            else
            {
                if (_streakLen > _bestFailStreak)
                {
                    _bestFailStreak = _streakLen;
                }
            }

            if (GoalMet(passed))
            {
                Stopped = true;
                return true;
            }
            if (RunsTotal >= _config.MaxRuns)
            {
                Stopped = true;
                Reason = "budget reached: " + _config.MaxRuns.ToString(
                    CultureInfo.InvariantCulture) + " runs - the goal "
                    + "unmet (" + BudgetTail() + ").";
                return true;
            }
            return false;
        }

        private bool GoalMet(bool passed)
        {
            if (_config.Mode == RunUntilMode.PassCount && Passes >= _config.N)
            {
                Reason = "goal met: " + _config.N.ToString(
                    CultureInfo.InvariantCulture) + " "
                    + (_config.N == 1 ? "passing run" : "passing runs")
                    + ".";
                return true;
            }
            if (_config.Mode == RunUntilMode.FailCount && Fails >= _config.N)
            {
                Reason = "goal met: " + _config.N.ToString(
                    CultureInfo.InvariantCulture) + " "
                    + (_config.N == 1 ? "failing run" : "failing runs")
                    + ".";
                return true;
            }
            if (_config.Mode == RunUntilMode.ConsecutivePass && passed
                && _streakLen >= _config.N)
            {
                Reason = "goal met: " + _config.N.ToString(
                    CultureInfo.InvariantCulture) + " consecutive passes "
                    + "(runs " + (RunsTotal - _config.N + 1).ToString(
                        CultureInfo.InvariantCulture) + "-" + RunsTotal
                    .ToString(CultureInfo.InvariantCulture) + ").";
                return true;
            }
            if (_config.Mode == RunUntilMode.ConsecutiveFail && !passed
                && _streakLen >= _config.N)
            {
                Reason = "goal met: " + _config.N.ToString(
                    CultureInfo.InvariantCulture) + " consecutive fails "
                    + "(runs " + (RunsTotal - _config.N + 1).ToString(
                        CultureInfo.InvariantCulture) + "-" + RunsTotal
                    .ToString(CultureInfo.InvariantCulture) + ").";
                return true;
            }
            return false;
        }

        private string BudgetTail()
        {
            if (_config.Mode == RunUntilMode.PassCount)
            {
                return Passes.ToString(CultureInfo.InvariantCulture)
                    + " of " + _config.N.ToString(
                        CultureInfo.InvariantCulture) + " passes";
            }
            if (_config.Mode == RunUntilMode.FailCount)
            {
                return Fails.ToString(CultureInfo.InvariantCulture)
                    + " of " + _config.N.ToString(
                        CultureInfo.InvariantCulture) + " fails";
            }
            if (_config.Mode == RunUntilMode.ConsecutivePass)
            {
                return "best streak " + _bestPassStreak.ToString(
                    CultureInfo.InvariantCulture) + " of "
                    + _config.N.ToString(CultureInfo.InvariantCulture);
            }
            return "best fail streak " + _bestFailStreak.ToString(
                CultureInfo.InvariantCulture) + " of " + _config.N
                .ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The one-line campaign state.</summary>
        public string StatusLine()
        {
            string streak = _streakKind == null
                ? "0 -"
                : _streakLen.ToString(CultureInfo.InvariantCulture)
                    + " " + _streakKind;
            return "run " + RunsTotal.ToString(CultureInfo.InvariantCulture)
                + " \u00b7 " + Passes.ToString(CultureInfo.InvariantCulture)
                + " pass \u00b7 " + Fails.ToString(
                    CultureInfo.InvariantCulture) + " fail \u00b7 streak "
                + streak + " \u00b7 " + (Stopped ? "stopped" : "running");
        }
    }
}
