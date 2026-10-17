// =====================================================================
// ENF OcsFFT — Core / Automation / YamlScalar.cs
// ---------------------------------------------------------------------
// R79 (S17a2-02, his V2 audit — his own design): a numeric scalar
// keeps BOTH truths. The old YamlSubset typed every numeric token as
// a bare double and the text consumers re-rendered it ("R"):
// send: text: 007 put "7" on the wire (an amputated address),
// expect: contains: 3.30 hunted "3.3" (a false PASS against
// "V=3.35"), FW 3.10 read as 3.1. Text consumers read Text; numeric
// consumers read Number. One node, two views, neither lies.
// =====================================================================

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>A numeric scalar from the YAML subset: the SOURCE
    /// TEXT (what the author wrote, byte for byte) and the NUMBER
    /// (what it parses to). Exists only for tokens that parsed as
    /// numbers — strings, bools and null keep their plain shapes in
    /// the tree.</summary>
    public sealed class YamlScalar
    {
        /// <summary>The exact source text of the scalar (trimmed) —
        /// what the author wrote, byte for byte.</summary>
        public readonly string Text;

        /// <summary>The parsed number. Always set for the nodes the
        /// parser produces (NaN and Infinity included — the R78
        /// guards refuse those where they matter).</summary>
        public readonly double? Number;

        public YamlScalar(string text, double? number)
        {
            Text = text;
            Number = number;
        }
    }
}
