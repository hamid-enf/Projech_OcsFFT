// Test-only Signal Lab Core doubles. They deliberately return supplied arrays;
// they are not the real SignalFactory, planner, device, or a numerical oracle.
using System;

namespace Enf.OcsFFT.Core
{
    public static class Format
    {
        public static string Points(int points) { return points.ToString(); }
    }
}

namespace Enf.OcsFFT.Core.Signals
{
    public enum SignalLabMathOp { Sum, Subtract, Multiply, AmModulate, EnvelopeMax, SoftClipSum }
    public sealed class SignalRecipe
    {
        public double SampleRateHz = 4;
        public double[] Data;
        public SignalRecipe ChannelB;
        public bool ChannelBSumEnabled;
        public bool IntentionalStep;
        public bool ThrowGenerate;
        public string ValidationError;
        public string Label = "fake recipe";
        public string Validate() { return ValidationError; }
        public string Describe() { return Label; }
    }
    public interface ISampleSource { double[] Generate(int count); }
    public sealed class DualChannelSource
    {
        private readonly SignalRecipe _recipe;
        public DualChannelSource(SignalRecipe recipe) { _recipe = recipe; }
        public double[][] GeneratePair(int count)
        {
            if (_recipe.ThrowGenerate) throw new InvalidOperationException("fake generation failure");
            return new[] { (double[])_recipe.Data.Clone(), (double[])_recipe.ChannelB.Data.Clone() };
        }
    }
    public static class SignalFactory
    {
        private sealed class Source : ISampleSource
        {
            private readonly SignalRecipe _recipe;
            public Source(SignalRecipe recipe) { _recipe = recipe; }
            public double[] Generate(int count)
            {
                if (_recipe.ThrowGenerate) throw new InvalidOperationException("fake generation failure");
                return (double[])_recipe.Data.Clone();
            }
        }
        public static ISampleSource Create(SignalRecipe recipe) { return new Source(recipe); }
        public static DualChannelSource CreatePair(SignalRecipe recipe) { return new DualChannelSource(recipe); }
    }
    public static class SignalLabDacPlanner
    {
        public static bool IsIntentionallyDiscontinuous(SignalRecipe recipe) { return recipe.IntentionalStep; }
        public static double[] EnforcePeriodicContinuity(double[] values, double fs, double loop, bool ignored)
        {
            var copy = (double[])values.Clone();
            for (int i = 0; i < copy.Length; i++)
                if (!double.IsNaN(copy[i]) && !double.IsInfinity(copy[i])) copy[i] += 0.125;
            return copy;
        }
        public static double[] ComputeMath(double[] a, double[] b, SignalLabMathOp op)
        {
            var result = new double[a.Length];
            for (int i = 0; i < result.Length; i++)
                result[i] = op == SignalLabMathOp.Multiply ? a[i] * b[i]
                    : (op == SignalLabMathOp.Subtract ? a[i] - b[i] : a[i] + b[i]);
            return result;
        }
    }
}
