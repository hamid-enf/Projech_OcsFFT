// SequenceAdvanceMode is defined in the much larger SignalRecipe.cs. This
// probe-only enum mirrors its two values so SequenceSource itself can be
// compiled in isolation. run_linux.py verifies it against the production enum.
namespace Enf.OcsFFT.Core.Signals
{
    public enum SequenceAdvanceMode { Auto, Trigger }
}
