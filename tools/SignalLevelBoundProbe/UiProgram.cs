// Tests actual extracted UpdateOutputLevelText with fake fields; no WPF.
using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.App.Views;
internal static class Program
{
    private static int passed, failed;
    private static void Check(string n, Func<bool> f)
    { bool ok=false; try { ok=f(); } catch(Exception e) { Console.WriteLine("  " + e.GetType().Name + ": " + e.Message); } Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n); if(ok)passed++;else failed++; }
    private static SignalRecipe Tone(double amp, double dc=0)
    { var r=new SignalRecipe { Kind=SignalRecipeKind.Tones, SampleRateHz=10000, DcOffset=dc }; r.Tones.Add(new ToneRecipe { FrequencyHz=100, Amplitude=amp }); return r; }
    private static SignalRecipe Mod(SignalRecipeKind kind, double carrier, double mod, double control)
    { return new SignalRecipe { Kind=kind, SampleRateHz=10000, CarrierHz=1000, CarrierAmplitude=carrier,
        Depth=control, SumWeight=control, Modulator=Tone(mod) }; }
    private static string Run(SignalRecipe r, int load=0, string custom="")
    { var w=new SignalLabWindow { Recipe=r }; w.OutputLoadCombo.SelectedIndex=load; w.OutputLoadOhmsBox.Text=custom; return w.Run(); }
    private static bool Bound(string text, string value)
    { return text.Contains(value+" V") && text.Contains("panel") && text.Contains("bound, rounded, not measured"); }
    private static int Main()
    {
        Check("AM displays conservative effective envelope bound", () => Bound(Run(Mod(SignalRecipeKind.Am,3,1,.5)),"4.5"));
        Check("Vpp bound is labelled rounded rather than measured", () => {string s=Run(Mod(SignalRecipeKind.Am,3,1,.5));return s.Contains("Vpp bound ≈ 9 Vpp") && s.Contains("rounded");});
        Check("panel bound explicitly excludes layers and routing", () => {string s=Run(Tone(1));return s.Contains("excludes layers") && s.Contains("routing");});
        Check("DSB uses modulator magnitude not carrier alone", () => Bound(Run(Mod(SignalRecipeKind.DsbSc,2,3,0)),"6"));
        Check("sum includes weighted modulator", () => Bound(Run(Mod(SignalRecipeKind.Sum,1,3,2)),"7"));
        Check("negative carrier is treated by absolute magnitude", () => Bound(Run(Mod(SignalRecipeKind.Am,-2,1,.5)),"3"));
        Check("tone DC and signed components use a bound", () => {var r=Tone(-2,.5);r.Tones.Add(new ToneRecipe{FrequencyHz=200,Amplitude=1});return Bound(Run(r),"3.5");});
        Check("finite arbitrary table gives a bound", () => Bound(Run(new SignalRecipe {Kind=SignalRecipeKind.Arbitrary,SampleRateHz=10000,Table=new double[]{2,-3}}),"3"));
        Check("nonfinite modulator is reported unknown", () => {var r=Mod(SignalRecipeKind.Am,1,double.NaN,.5);return Run(r).Contains("unknown");});
        Check("noise is reported unknown", () => {var r=Mod(SignalRecipeKind.Am,1,1,.5);r.Modulator.NoiseRms=.2;return Run(r).Contains("unknown");});
        Check("additional layers are not claimed by panel bound", () => {var r=Tone(1);r.Layers.Add(new SignalLayerRecipe { Recipe=Tone(10), Gain=1, Enabled=true });return Run(r).Contains("unknown");});
        Check("declared-load power comes from computed RMS, never the peak bound", () => {string s=Run(Mod(SignalRecipeKind.Am,3,1,.5),1);return s.Contains("50 Ω") && s.Contains("effective RMS") && s.Contains("dBm into the declared load (computed, not measured)") && s.Contains("not measured");});
        Check("computed RMS is labelled computed, not measured", () => {string s=Run(Mod(SignalRecipeKind.Am,3,1,.5));return s.Contains("effective RMS") && s.Contains("2.25 V") && s.Contains("computed from the recipe, not measured");});
        Check("Hi-Z never invents a power", () => {string s=Run(Mod(SignalRecipeKind.Am,3,1,.5));return s.Contains("dBm needs a declared load") && !s.Contains("dBm into the declared load");});
        Check("unknown panels keep the honest RMS/dBm unknown", () => {var r=Mod(SignalRecipeKind.Am,3,1,.5);r.Modulator.Tones[0].Shape=WaveShape.Square;string s=Run(r);return s.Contains("bound") && s.Contains("RMS/dBm unknown") && !s.Contains("effective RMS");});
        Check("infinite custom load is refused", () => {string s=Run(Tone(1),2,"Infinity");return s.Contains("finite") && s.Contains("load");});
        Check("custom finite load remains selectable", () => {string s=Run(Tone(1),2,"75");return s.Contains("75 Ω") && s.Contains("effective RMS") && s.Contains("dBm into the declared load (computed, not measured)");});
        Check("small custom load is not displayed as zero", () => {string s=Run(Tone(1),2,"0.000000001");return s.Contains("1 nΩ") && !s.Contains("0 Ω");});
        Check("above range is possible not certain clipping", () => {string s=Run(Mod(SignalRecipeKind.Am,8,1,1));return s.Contains("16 V") && s.Contains("may") && !s.Contains("will clip");});
        Check("zero carrier gives zero bound", () => Bound(Run(Mod(SignalRecipeKind.Am,0,1,.5)),"0"));
        Check("invalid carrier is diagnosed before a bound", () => {var r=Mod(SignalRecipeKind.Am,1,1,.5);r.CarrierHz=5000;return Run(r).Contains("fix the definition");});
        Check("parse error is still visible", () => {var w=new SignalLabWindow {Recipe=Tone(1),DefinitionError="bad value"};return w.Run().Contains("bad value");});
        Console.WriteLine("SIGNAL LEVEL FAKE UI: "+passed+" passed / "+failed+" failed; not WPF"); return failed==0?0:1;
    }
}
