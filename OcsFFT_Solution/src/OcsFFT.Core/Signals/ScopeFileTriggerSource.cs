namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Source identity for single-channel .enfcap trigger scans.
    /// A mono file or reference has CH1 samples only; a CH2 setting cannot
    /// silently reinterpret those samples as CH2 just because the trigger
    /// comparator itself accepts a scalar stream.</summary>
    public static class ScopeFileTriggerSource
    {
        /// <summary>Null when the chosen source is the file's CH1; otherwise
        /// the refusal shown beside the unaligned file/reference preview.</summary>
        public static string Refusal(int selectedChannelIndex)
        {
            return selectedChannelIndex == 0 ? null
                : "Single-channel .enfcap/reference contains CH1 only; select CH1 as the trigger source before aligning this file.";
        }
    }
}
