namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Frequency measurements must use the clock of their samples,
    /// not the current (possibly re-dialled) acquisition setpoint.</summary>
    public static class ScopeMeasurementClock
    {
        /// <summary>Resolve the rate of a retained stopped view. A loaded
        /// capture owns its clock even if a previous live run left an acquired
        /// rate behind; otherwise the last acquired stream owns the reading.</summary>
        public static double Retained(bool fileOwned, double fileRateHz,
            double acquiredRateHz, double activeRateHz)
        {
            if (fileOwned && fileRateHz > 0) return fileRateHz;
            return acquiredRateHz > 0 ? acquiredRateHz : activeRateHz;
        }
    }
}
