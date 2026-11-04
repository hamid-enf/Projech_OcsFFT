// Actual ModulatedSignal and SignalRecipe with synthetic inputs, no DAC/board.
using System;
using Enf.OcsFFT.Core.Signals;

internal static class Program
{
    private static int passed, failed;
    private static readonly double[] Bad = { double.NaN, double.PositiveInfinity, double.NegativeInfinity };
    private static void Check(string name, Func<bool> test)
    {
        bool ok = false;
        try { ok = test(); } catch (Exception e) { Console.WriteLine("  " + e.GetType().Name + ": " + e.Message); }
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) passed++; else failed++;
    }
    private static ISampleSource Mod() { return new ArbitrarySignal(new double[] { 0.0, 1.0, -1.0 }, 10000, true); }
    private static bool Refuses(Action act, string parameter)
    {
        try { act(); }
        catch (ArgumentOutOfRangeException e) { return e.ParamName == parameter; }
        return false;
    }
    private static ModulatedSignal Make(ModulationMode mode, double amplitude, double dev)
    {
        switch (mode)
        {
            case ModulationMode.Amplitude: return ModulatedSignal.Am(10000, 1000, amplitude, Mod(), dev);
            case ModulationMode.Frequency: return ModulatedSignal.Fm(10000, 1000, amplitude, Mod(), dev);
            case ModulationMode.Phase: return ModulatedSignal.Pm(10000, 1000, amplitude, Mod(), dev);
            case ModulationMode.Fsk: return ModulatedSignal.Fsk(10000, 1000, 1500, amplitude, Mod());
            case ModulationMode.Bpsk: return ModulatedSignal.Bpsk(10000, 1000, amplitude, Mod());
            case ModulationMode.Ask: return ModulatedSignal.Ask(10000, 1000, amplitude, Mod(), dev);
            case ModulationMode.DsbSc: return ModulatedSignal.DsbSc(10000, 1000, amplitude, Mod());
            case ModulationMode.MultiFsk: return ModulatedSignal.MultiFsk(10000, new double[] { 1000, 1500, 2000 }, amplitude, Mod());
            case ModulationMode.Qpsk: return ModulatedSignal.Qpsk(10000, 1000, amplitude, Mod());
            default: throw new Exception("unexpected test mode");
        }
    }
    private static bool AllAmplitudesRefused(ModulationMode mode)
    {
        foreach (double x in Bad) if (!Refuses(() => Make(mode, x, .5), "amplitude")) return false;
        return true;
    }
    private static bool DeviationsRefused(ModulationMode mode)
    {
        foreach (double x in Bad) if (!Refuses(() => Make(mode, 1, x), "depthOrDeviation")) return false;
        return true;
    }
    private static bool FskMarkRefused()
    {
        foreach (double x in Bad)
            if (!Refuses(() => ModulatedSignal.Fsk(10000, 1000, x, 1, Mod()), "markHz")) return false;
        return true;
    }
    private static bool MultiTonesRefused()
    {
        foreach (double x in Bad)
            if (!Refuses(() => ModulatedSignal.MultiFsk(10000, new double[] { 1000, x, 2000 }, 1, Mod()), "fskTones")) return false;
        return true;
    }
    private static bool ToneLength(int n)
    { return Refuses(() => ModulatedSignal.MultiFsk(10000, new double[n], 1, Mod()), "tonesHz"); }
    private static SignalRecipe Recipe(SignalRecipeKind kind)
    {
        return new SignalRecipe { Kind=kind, SampleRateHz=10000, CarrierHz=1000, CarrierAmplitude=1,
            MarkHz=1500, Depth=.5, DeviationHz=100, PhaseDeviationDeg=30, SumWeight=.5,
            FskTonesHz=new double[] { 1000, 1500 },
            Modulator=new SignalRecipe { Kind=SignalRecipeKind.Tones, SampleRateHz=10000, DcOffset=0 } };
    }
    private static bool RecipeRefuses(SignalRecipe r)
    {
        if (r.Validate() == null) return false;
        try { SignalFactory.Create(r); } catch (InvalidOperationException) { return true; }
        return false;
    }
    private static bool RecipeBadCarrier(SignalRecipeKind kind)
    { foreach (double x in Bad) { var r=Recipe(kind); r.CarrierHz=x; if (!RecipeRefuses(r)) return false; } return true; }
    private static bool RecipeBadAmplitude(SignalRecipeKind kind)
    { foreach (double x in Bad) { var r=Recipe(kind); r.CarrierAmplitude=x; if (!RecipeRefuses(r)) return false; } return true; }
    private static bool RecipeBadParameter(SignalRecipeKind kind)
    {
        foreach (double x in Bad) {
            var r=Recipe(kind);
            if (kind==SignalRecipeKind.Am || kind==SignalRecipeKind.Ask) r.Depth=x;
            else if (kind==SignalRecipeKind.Fm) r.DeviationHz=x;
            else if (kind==SignalRecipeKind.Pm) r.PhaseDeviationDeg=x;
            else if (kind==SignalRecipeKind.Fsk) r.MarkHz=x;
            else if (kind==SignalRecipeKind.Sum) r.SumWeight=x;
            else if (kind==SignalRecipeKind.MultiFsk) r.FskTonesHz[1]=x;
            else return false;
            if (!RecipeRefuses(r)) return false;
        }
        return true;
    }
    private static bool ValidAndChunkContinuous(ModulationMode mode)
    {
        var a=Make(mode, 1.25, .5); var b=Make(mode, 1.25, .5);
        double[] expected=a.Generate(33), first=b.Generate(11), rest=b.Generate(22);
        if (expected.Length!=33 || first.Length!=11 || rest.Length!=22 || b.SamplesEmitted!=33) return false;
        for (int i=0; i<33; i++) if (double.IsNaN(expected[i]) || expected[i] != (i<11?first[i]:rest[i-11])) return false;
        b.Reset(); double[] again=b.Generate(33);
        for (int i=0; i<33; i++) if (again[i]!=expected[i]) return false;
        return true;
    }
    private static bool FiniteNegativeAndZeroRemainValid()
    {
        var am=ModulatedSignal.Am(10000, 1000, -2, Mod(), -1);
        var fm=ModulatedSignal.Fm(10000, 1000, 0, Mod(), -10);
        return am.Generate(3).Length==3 && fm.Generate(3).Length==3;
    }
    private static bool MultiSnapshot()
    {
        double[] tones={1000,1500,2000}; var a=ModulatedSignal.MultiFsk(10000,tones,1,Mod());
        var b=ModulatedSignal.MultiFsk(10000,new double[] {1000,1500,2000},1,Mod());
        tones[0]=double.NaN; tones[1]=double.NaN;
        double[] x=a.Generate(15), y=b.Generate(15);
        for(int i=0;i<x.Length;i++) if(x[i]!=y[i]) return false;
        return true;
    }
    private static SignalRecipe SidebandRecipe(double carrier,double modHz,double depth=0.5)
    {
        var r=new SignalRecipe{Kind=SignalRecipeKind.Am,SampleRateHz=10000,CarrierHz=carrier,CarrierAmplitude=2,Depth=depth};
        r.Modulator=new SignalRecipe{Kind=SignalRecipeKind.Tones,SampleRateHz=10000};
        r.Modulator.Tones.Add(new ToneRecipe{FrequencyHz=modHz,Amplitude=1});
        return r;
    }
    private static bool SidebandRule()
    {
        var inside=SidebandRecipe(1500,1000); if(inside.Validate()!=null)return false;
        var beyond=SidebandRecipe(4500,1000); string e=beyond.Validate();
        if(e==null||e.IndexOf("sideband",StringComparison.OrdinalIgnoreCase)<0||e.IndexOf("Nyquist")<0)return false;
        // exactly at Nyquist already folds onto the band edge
        var edge=SidebandRecipe(4000,1000); if(edge.Validate()==null)return false;
        var dsb=SidebandRecipe(4500,1000); dsb.Kind=SignalRecipeKind.DsbSc; if(dsb.Validate()==null)return false;
        // a two-tone modulator has no single known fm: stay silent, do not guess
        var two=SidebandRecipe(4500,1000); two.Modulator.Tones.Add(new ToneRecipe{FrequencyHz=10,Amplitude=1});
        if(two.Validate()!=null)return false;
        return true;
    }
    private static double Goertzel(double[] x,double hz)
    { double w=2*Math.PI*hz/10000.0,c=2*Math.Cos(w),s1=0,s2=0;
      foreach(double v in x){double s0=v+c*s1-s2;s2=s1;s1=s0;}
      return 2.0*Math.Sqrt(s1*s1+s2*s2-c*s1*s2)/x.Length; }
    private static bool AliasIsReal()
    {
        // fc=3000, fm=2500, fs=10000: the upper sideband (5500) folds to 4500.
        // Built through ModulatedSignal directly because SignalFactory (rightly)
        // refuses this recipe now; the point is that the refusal is not cosmetic.
        var mod=new ArbitrarySignal(new double[]{0.0,1.0,0.0,-1.0},10000,true);
        double[] x=ModulatedSignal.Am(10000,3000,2.0,mod,0.5).Generate(10000);
        double carrier=Goertzel(x,3000),lower=Goertzel(x,500),image=Goertzel(x,4500),clean=Goertzel(x,5500);
        Console.WriteLine("  carrier "+carrier.ToString("F3")+" lower "+lower.ToString("F3")
            +" image@4500 "+image.ToString("F3")+" @5500 "+clean.ToString("F3"));
        return Math.Abs(carrier-2.0)<0.05&&Math.Abs(lower-0.5)<0.05&&Math.Abs(image-0.5)<0.05&&clean<0.02;
    }
    private static int Main()
    {
        foreach (ModulationMode mode in Enum.GetValues(typeof(ModulationMode)))
        {
            ModulationMode m=mode;
            Check("constructor rejects nonfinite amplitude " + m, () => AllAmplitudesRefused(m));
            Check("valid modulation remains chunk-continuous " + m, () => ValidAndChunkContinuous(m));
        }
        foreach (ModulationMode mode in new[] {ModulationMode.Amplitude,ModulationMode.Frequency,ModulationMode.Phase,ModulationMode.Ask})
        { ModulationMode m=mode; Check("constructor rejects nonfinite deviation " + m, () => DeviationsRefused(m)); }
        Check("constructor rejects nonfinite FSK mark", FskMarkRefused);
        Check("constructor rejects nonfinite later Multi-FSK tone", MultiTonesRefused);
        Check("empty Multi-FSK table has named range error", () => ToneLength(0));
        Check("single Multi-FSK tone has named range error", () => ToneLength(1));
        Check("Multi-FSK owns its tone snapshot", MultiSnapshot);
        Check("finite signed amplitude and modulation remain supported", FiniteNegativeAndZeroRemainValid);
        foreach (SignalRecipeKind kind in new[] {SignalRecipeKind.Am,SignalRecipeKind.Fm,SignalRecipeKind.Pm,SignalRecipeKind.Fsk,SignalRecipeKind.Sum})
        { SignalRecipeKind k=kind; Check("recipe rejects nonfinite carrier " + k, () => RecipeBadCarrier(k)); }
        foreach (SignalRecipeKind kind in new[] {SignalRecipeKind.Am,SignalRecipeKind.Fm,SignalRecipeKind.Pm,SignalRecipeKind.Fsk,SignalRecipeKind.Ask,SignalRecipeKind.Sum,SignalRecipeKind.MultiFsk})
        { SignalRecipeKind k=kind; Check("recipe rejects nonfinite amplitude " + k, () => RecipeBadAmplitude(k)); }
        foreach (SignalRecipeKind kind in new[] {SignalRecipeKind.Am,SignalRecipeKind.Fm,SignalRecipeKind.Pm,SignalRecipeKind.Fsk,SignalRecipeKind.Ask,SignalRecipeKind.Sum,SignalRecipeKind.MultiFsk})
        { SignalRecipeKind k=kind; Check("recipe rejects nonfinite control " + k, () => RecipeBadParameter(k)); }
        Check("recipe refuses an AM upper sideband at or beyond Nyquist", SidebandRule);
        Check("the refused sideband really folds onto an in-band image", AliasIsReal);
        Console.WriteLine("MODULATION PARAMETER PROBE: " + passed + " passed / " + failed + " failed; synthetic only");
        return failed==0 ? 0 : 1;
    }
}
