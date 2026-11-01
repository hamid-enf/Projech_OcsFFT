// Simulates the documented Microsoft .NET Framework JavaScriptSerializer
// primitive-number selection, then runs the actual product exports. The real
// Windows framework and WPF are not executed in this Linux fixture.
using System;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Fft;
internal static class FftJsonPrecisionProbe
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) pass++; else fail++; }
    private static double FrameworkNumberModel(string token)
    {
        // Reference behavior: exponent -> Double.TryParse; otherwise prefer
        // int, long, decimal; product NormalizeNumbers casts decimal to double.
        if (token.IndexOf('E') < 0 && token.IndexOf('e') < 0)
        {
            int i; long l; decimal d;
            if (token.IndexOf('.') < 0 && int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) return i;
            if (token.IndexOf('.') < 0 && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
            if (decimal.TryParse(token, NumberStyles.Number, CultureInfo.InvariantCulture, out d)) return (double)d;
        }
        return double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
    public static int Main()
    {
        const int n=256; var x=new double[1000];
        for (int i=0;i<x.Length;i++) x[i]=.7*Math.Sin(2*Math.PI*32*i/n)+.3*Math.Sin(2*Math.PI*96*i/n);
        var st=StftAnalyzer.Analyze(x,n,WindowKind.Hann,n,64);
        string export=SpectrumExport.StftToJson(st,"demo","two-tone",null);
        string token;
        using (var doc=JsonDocument.Parse(export)) token=doc.RootElement.GetProperty("measurements").GetProperty("maxDb").GetRawText();
        double interpreted=FrameworkNumberModel(token);
        Check("historical STFT fixture round-trips through Framework number-selection model", interpreted==st.MaxDb,
            "source="+st.MaxDb.ToString("G17",CultureInfo.InvariantCulture)+" token="+token+" read="+interpreted.ToString("G17",CultureInfo.InvariantCulture));
        var method=typeof(SpectrumExport).GetMethod("JN",BindingFlags.NonPublic|BindingFlags.Static);
        if (method==null) throw new Exception("missing product JSON numeric formatter");
        var r=new Random(435); int mismatches=0; string first="";
        for (int i=0;i<50000;i++)
        {
            double v=(r.NextDouble()*2-1)*100;
            string s=(string)method.Invoke(null,new object[]{v});
            using (var json=JsonDocument.Parse(s))
            {
                if (json.RootElement.ValueKind!=JsonValueKind.Number || json.RootElement.GetDouble()!=v || FrameworkNumberModel(s)!=v)
                { if(mismatches++==0) first="v="+v.ToString("G17",CultureInfo.InvariantCulture)+" token="+s; }
            }
        }
        Check("50,000 finite export values retain double identity in strict and Framework models", mismatches==0,
            "mismatches="+mismatches+" "+first);
        r=new Random(436); mismatches=0; first="";
        for (int i=0;i<50000;i++)
        {
            double v=(r.NextDouble()*2-1)*100;
            string s=Json.Write(v).Trim();
            using (var json=JsonDocument.Parse(s))
            {
                if (json.RootElement.ValueKind!=JsonValueKind.Number || json.RootElement.GetDouble()!=v || FrameworkNumberModel(s)!=v)
                { if(mismatches++==0) first="v="+v.ToString("G17",CultureInfo.InvariantCulture)+" token="+s; }
            }
        }
        Check("50,000 general JSON-written doubles retain identity in both reader models",mismatches==0,
            "mismatches="+mismatches+" "+first);
        var wide = new[] { double.Epsilon, -double.Epsilon, double.MaxValue, -double.MaxValue,
            1e-300, -1e-120, 1e-4, -1e-4, Math.PI, -Math.PI, 1e15, 1e20 };
        bool wideOk = true;
        foreach (double v in wide)
        {
            string s = Json.Write(v).Trim();
            using (var j = JsonDocument.Parse(s)) wideOk &= j.RootElement.GetDouble() == v && FrameworkNumberModel(s) == v;
        }
        Check("tiny, huge, exponent and ordinary double values remain valid numeric tokens", wideOk);
        string quoted = "number 3.5, quote \" and slash \\";
        var objectValue = new System.Collections.Generic.Dictionary<string, object> {
            { "text", quoted }, { "value", -3.0980391997148518 }, { "whole", 48000 } };
        string tree = Json.Write(objectValue);
        using (var j = JsonDocument.Parse(tree))
            Check("nested strings are not rewritten and integer fields stay integer-shaped",
                j.RootElement.GetProperty("text").GetString() == quoted
                && j.RootElement.GetProperty("whole").GetRawText() == "48000"
                && FrameworkNumberModel(j.RootElement.GetProperty("value").GetRawText()) == -3.0980391997148518);
        bool nonfinite=true;
        foreach (double v in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity})
        {
            string s=(string)method.Invoke(null,new object[]{v});
            using (var doc=JsonDocument.Parse(s)) nonfinite &= doc.RootElement.ValueKind==JsonValueKind.Null;
        }
        Check("non-finite values remain valid JSON null",nonfinite);
        string csv=SpectrumExport.StftToCsv(st);
        Check("STFT CSV stays independent of JSON number selection",csv.StartsWith("time_s,") && csv.Contains("\r\n"));
        Console.WriteLine("FFT JSON PRECISION: "+pass+" passed / "+fail+" failed (modeled Framework reader; no Windows)");
        return fail==0?0:1;
    }
}
