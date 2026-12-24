using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.Core.PowerLab;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Round-42: the owner's engineer's calculator — a
    /// formula catalog whose placeholders become clickable chips
    /// (click, type a value with an SI suffix, set), a real
    /// expression evaluator (+ − × ÷ ^, functions, π/e, SI
    /// suffixes), engineering-notation output and a p/q fraction
    /// view. Not the Windows toy.</summary>
    public partial class PowerLabCalculatorWindow : Window
    {
        private sealed class Formula
        {
            public string Name;
            public string Expr;
            public string[] Vars;
            public string Hint;
        }

        private static readonly Formula[] Catalog = new Formula[]
        {
            new Formula { Name = "RC cutoff  f = 1/(2πRC)",
                Expr = "1/(2*pi*R*C)", Vars = new[] { "R", "C" },
                Hint = "R in Ω, C in F → cutoff in Hz" },
            new Formula { Name = "RL cutoff  f = R/(2πL)",
                Expr = "R/(2*pi*L)", Vars = new[] { "R", "L" },
                Hint = "R in Ω, L in H → cutoff in Hz" },
            new Formula { Name = "LC resonance  f₀ = 1/(2π√(LC))",
                Expr = "1/(2*pi*sqrt(L*C))", Vars = new[] { "L", "C" },
                Hint = "L in H, C in F → resonance in Hz" },
            new Formula { Name = "Ohm  V = I·R",
                Expr = "I*R", Vars = new[] { "I", "R" },
                Hint = "I in A, R in Ω → V" },
            new Formula { Name = "Ohm  I = V/R",
                Expr = "V/R", Vars = new[] { "V", "R" },
                Hint = "V in V, R in Ω → A" },
            new Formula { Name = "Power  P = V·I",
                Expr = "V*I", Vars = new[] { "V", "I" },
                Hint = "V in V, I in A → W" },
            new Formula { Name = "Power  P = I²R",
                Expr = "I*I*R", Vars = new[] { "I", "R" },
                Hint = "I in A, R in Ω → W" },
            new Formula { Name = "Power  P = V²/R",
                Expr = "V*V/R", Vars = new[] { "V", "R" },
                Hint = "V in V, R in Ω → W" },
            new Formula { Name = "Divider  Vout = Vin·R2/(R1+R2)",
                Expr = "Vin*R2/(R1+R2)",
                Vars = new[] { "Vin", "R1", "R2" },
                Hint = "all in V / Ω → V" },
            new Formula { Name = "LED series R  R = (Vs−Vf)/I",
                Expr = "(Vs-Vf)/I", Vars = new[] { "Vs", "Vf", "I" },
                Hint = "Vs,Vf in V, I in A → Ω" },
            new Formula { Name = "τ RC time constant",
                Expr = "R*C", Vars = new[] { "R", "C" },
                Hint = "R in Ω, C in F → s" },
            new Formula { Name = "τ RL time constant",
                Expr = "L/R", Vars = new[] { "L", "R" },
                Hint = "L in H, R in Ω → s" },
            new Formula { Name = "Cap reactance  Xc = 1/(2πfC)",
                Expr = "1/(2*pi*f*C)", Vars = new[] { "f", "C" },
                Hint = "f in Hz, C in F → Ω" },
            new Formula { Name = "Ind reactance  Xl = 2πfL",
                Expr = "2*pi*f*L", Vars = new[] { "f", "L" },
                Hint = "f in Hz, L in H → Ω" },
            new Formula { Name = "Two parallel  R1∥R2",
                Expr = "R1*R2/(R1+R2)", Vars = new[] { "R1", "R2" },
                Hint = "Ω → Ω" },
            new Formula { Name = "Cap energy  E = ½CV²",
                Expr = "0.5*C*V*V", Vars = new[] { "C", "V" },
                Hint = "C in F, V in V → J" },
            new Formula { Name = "Ind energy  E = ½LI²",
                Expr = "0.5*L*I*I", Vars = new[] { "L", "I" },
                Hint = "L in H, I in A → J" },
            new Formula { Name = "Gain  dB = 20·log10(V1/V2)",
                Expr = "20*log(V1/V2)", Vars = new[] { "V1", "V2" },
                Hint = "same units → dB" },
            new Formula { Name = "Wavelength  λ = c/f",
                Expr = "299792458/f", Vars = new[] { "f" },
                Hint = "f in Hz → m (c = 299792458 m/s)" },
            // Round-43: the RLC set the owner asked for.
            new Formula { Name = "RLC series  Z = √(R²+(Xl−Xc)²)",
                Expr = "sqrt(R*R+(Xl-Xc)*(Xl-Xc))",
                Vars = new[] { "R", "Xl", "Xc" },
                Hint = "R, Xl, Xc in Ω → Ω" },
            new Formula { Name = "RLC series  I = V/Z",
                Expr = "V/Z", Vars = new[] { "V", "Z" },
                Hint = "V in V, Z in Ω → A" },
            new Formula { Name = "RLC Q  Q = (1/R)·√(L/C)",
                Expr = "(1/R)*sqrt(L/C)",
                Vars = new[] { "R", "L", "C" },
                Hint = "R in Ω, L in H, C in F → dimensionless" },
            new Formula { Name = "RLC bandwidth  BW = R/(2πL)",
                Expr = "R/(2*pi*L)", Vars = new[] { "R", "L" },
                Hint = "R in Ω, L in H → Hz (series RLC)" },
            new Formula { Name = "RLC  Xl−Xc at f",
                Expr = "2*pi*f*L-1/(2*pi*f*C)",
                Vars = new[] { "f", "L", "C" },
                Hint = "f in Hz, L in H, C in F → Ω" },
            // Round-64 (the owner's missing F0): the series-RLC
            // resonance and its exact half-power cutoffs in Hz --
            // the catalog carried only omega0 (rad/s) in this set;
            // f1*f2 = f0^2 and f2-f1 = BW = R/(2*pi*L) exactly.
            new Formula { Name = "RLC F0 resonance  f₀ = 1/(2π√(LC))",
                Expr = "1/(2*pi*sqrt(L*C))", Vars = new[] { "L", "C" },
                Hint = "L in H, C in F → f0 in Hz (series RLC centre)" },
            new Formula { Name = "RLC lower cutoff  f1 = f0-BW/2 (exact)",
                Expr = "-R/(4*pi*L)+sqrt((R/(4*pi*L))^2+1/(4*pi*pi*L*C))",
                Vars = new[] { "R", "L", "C" },
                Hint = "R in Ω, L in H, C in F → Hz (lower -3 dB)" },
            new Formula { Name = "RLC upper cutoff  f2 = f0+BW/2 (exact)",
                Expr = "R/(4*pi*L)+sqrt((R/(4*pi*L))^2+1/(4*pi*pi*L*C))",
                Vars = new[] { "R", "L", "C" },
                Hint = "R in Ω, L in H, C in F → Hz (upper -3 dB)" },
            new Formula { Name = "RLC resonance  ω₀ = 1/√(LC)",
                Expr = "1/sqrt(L*C)", Vars = new[] { "L", "C" },
                Hint = "L in H, C in F → rad/s" },
            // Round-62: the AC bench set (the owner's sweep
            // quantities) + charge/series laws the catalog lacked.
            new Formula { Name = "RC low-pass  |H| = 1/√(1+(f/fc)²)",
                Expr = "1/sqrt(1+(f/fc)^2)",
                Vars = new[] { "f", "fc" },
                Hint = "f, fc in Hz → Vout/Vin (RC low-pass)" },
            new Formula { Name = "RC low-pass  φ = −atan(f/fc) [deg]",
                Expr = "-atan(f/fc)*180/pi",
                Vars = new[] { "f", "fc" },
                Hint = "f, fc in Hz → degrees (RC low-pass)" },
            new Formula { Name = "Characteristic Z₀ = √(L/C)",
                Expr = "sqrt(L/C)", Vars = new[] { "L", "C" },
                Hint = "L in H, C in F → Ω (tank / line Z₀)" },
            new Formula { Name = "Parallel RLC Q  Q = Rp·√(C/L)",
                Expr = "Rp*sqrt(C/L)", Vars = new[] { "Rp", "L", "C" },
                Hint = "Rp in Ω, L in H, C in F → dimensionless" },
            new Formula { Name = "Cap charge  Q = C·V",
                Expr = "C*V", Vars = new[] { "C", "V" },
                Hint = "C in F, V in V → coulomb" },
            new Formula { Name = "RC charge time  t = −RC·ln(1−V/Vs)",
                Expr = "-R*C*ln(1-V/Vs)",
                Vars = new[] { "R", "C", "V", "Vs" },
                Hint = "R Ω, C F, V/Vs in V → s to reach V" },
            new Formula { Name = "Power gain  dB = 10·log10(P1/P2)",
                Expr = "10*log(P1/P2)", Vars = new[] { "P1", "P2" },
                Hint = "both in W (or mW) → dB" },
            new Formula { Name = "Series caps  C = C1·C2/(C1+C2)",
                Expr = "C1*C2/(C1+C2)", Vars = new[] { "C1", "C2" },
                Hint = "C1, C2 in F → F" },
        };

        private Formula _active;
        private double _last;
        private bool _hasLast;
        // Round-62: Ans -- the last evaluated result, usable as
        // a name inside any later expression.
        private static double _ansValue;
        private static bool _hasAns;
        private readonly HashSet<string> _done =
            new HashSet<string>();   // round-43: auto-advance

        public PowerLabCalculatorWindow()
        {
            InitializeComponent();
            for (int i = 0; i < Catalog.Length; i++)
                FormulaList.Items.Add(Catalog[i].Name);
            if (FormulaList.Items.Count > 0)
                FormulaList.SelectedIndex = 0;   // loads the first formula
        }

        // ---- formula catalog → chips ----
        private void OnFormulaPicked(object sender,
            SelectionChangedEventArgs e)
        {
            int i = FormulaList.SelectedIndex;
            if (i < 0 || i >= Catalog.Length) return;
            Formula f = Catalog[i];
            _active = f;
            ExpressionBox.Text = f.Expr;
            FormulaHint.Text = f.Hint;
            ResultText.Text = "—";
            EngText.Text = "";
            FracText.Text = "";
            ChipPanel.Children.Clear();
            for (int vi = 0; vi < f.Vars.Length; vi++)
            {
                string v = f.Vars[vi];
                var b = new Button
                {
                    Content = v,
                    Tag = v,
                    Margin = new Thickness(0, 0, 6, 6),
                    Padding = new Thickness(9, 3, 9, 3),
                    MinWidth = 40,
                    FontWeight = FontWeights.SemiBold
                };
                b.Click += OnChipClicked;
                ChipPanel.Children.Add(b);
            }
            _done.Clear();
            if (f.Vars.Length > 0) VarNameText.Text = f.Vars[0];
            VarValueBox.Text = "";
        }

        private void OnChipClicked(object sender, RoutedEventArgs e)
        {
            var b = sender as Button;
            if (b == null) return;
            VarNameText.Text = b.Tag as string ?? "";
            VarValueBox.Focus();
            VarValueBox.SelectAll();
        }

        private void OnSetVar(object sender, RoutedEventArgs e)
        {
            SetVar();
        }

        private void OnVarEnter(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { SetVar(); e.Handled = true; }
        }

        private void SetVar()
        {
            string name = VarNameText.Text;
            if (string.IsNullOrEmpty(name)) return;
            double val;
            if (!TryParseNumber(VarValueBox.Text, out val))
            {
                FormulaHint.Text = "value for " + name
                    + " must be a number — SI suffixes ok (4.7k, 100n, 2u, "
                    + "1meg = mega; bare M = milli, SPICE law)";
                return;
            }
            ExpressionBox.Text = ReplaceToken(ExpressionBox.Text,
                name, val.ToString("R", CultureInfo.InvariantCulture));
            foreach (UIElement el in ChipPanel.Children)
            {
                var b = el as Button;
                if (b != null && string.Equals(b.Tag as string, name,
                    StringComparison.Ordinal))
                {
                    b.IsEnabled = false;
                    b.Opacity = 0.35;
                }
            }
            _done.Add(name);
            // Round-43: walk the parameters IN ORDER — after R the
            // cursor lands on C by itself («اتوماتیک بره روی C»).
            string next = null;
            if (_active != null)
            {
                for (int i = 0; i < _active.Vars.Length; i++)
                {
                    if (!_done.Contains(_active.Vars[i]))
                    {
                        next = _active.Vars[i];
                        break;
                    }
                }
            }
            FormulaHint.Text = name + " = "
                + PowerLabGeometry.FormatEngineering(val, "")
                + (next != null ? "   →  now set " + next
                                : "   —   done")
                + (_active != null ? "   (" + _active.Hint + ")" : "");
            VarValueBox.Text = "";
            if (next != null)
            {
                VarNameText.Text = next;
                VarValueBox.Focus();
            }
            else ExpressionBox.Focus();
        }

        private static string ReplaceToken(string expr, string name,
            string num)
        {
            return System.Text.RegularExpressions.Regex.Replace(expr,
                "\\b" + System.Text.RegularExpressions.Regex.Escape(name)
                    + "\\b",
                "(" + num + ")",
                System.Text.RegularExpressions.RegexOptions.None);
        }

        // ---- evaluate ----
        private void OnEval(object sender, RoutedEventArgs e)
        {
            EvaluateNow();
        }

        private void OnExprEnter(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { EvaluateNow(); e.Handled = true; }
        }

        private void EvaluateNow()
        {
            try
            {
                double v = Eval(ExpressionBox.Text);
                if (double.IsNaN(v) || double.IsInfinity(v))
                    throw new EvalException("result is not finite");
                _last = v;
                _hasLast = true;
                _ansValue = v;
                _hasAns = true;
                ResultText.Text = v.ToString("0.###############",
                    CultureInfo.InvariantCulture);
                EngText.Text = PowerLabGeometry.FormatEngineering(v, "");
                FracText.Text = "";
                FormulaHint.Text = "ok — p/q shows the fraction form";
            }
            catch (EvalException ex)
            {
                ResultText.Text = "—";
                EngText.Text = "";
                FormulaHint.Text = ex.Message;
            }
            catch (Exception ex)
            {
                ResultText.Text = "—";
                EngText.Text = "";
                FormulaHint.Text = ex.Message;
            }
        }

        // ---- fraction view (continued fractions) ----
        private void OnFraction(object sender, RoutedEventArgs e)
        {
            if (!_hasLast) { FracText.Text = "evaluate first"; return; }
            long p, q;
            if (ApproxRatio(_last, out p, out q))
                FracText.Text = "≈ " + p.ToString(CultureInfo.InvariantCulture)
                    + "/" + q.ToString(CultureInfo.InvariantCulture);
            else
                FracText.Text = "no small fraction";
        }

        private static bool ApproxRatio(double x, out long p, out long q)
        {
            p = 0; q = 1;
            if (double.IsNaN(x) || double.IsInfinity(x)) return false;
            if (x == 0.0) return true;
            long h0 = 0, h1 = 1, k0 = 1, k1 = 0;
            double b = Math.Abs(x);
            double sign = x < 0 ? -1 : 1;
            for (int it = 0; it < 40; it++)
            {
                double a = Math.Floor(b);
                long ai = (long)a;
                long h2 = ai * h1 + h0;
                long k2 = ai * k1 + k0;
                h0 = h1; h1 = h2;
                k0 = k1; k1 = k2;
                if (k1 > 10000 || k1 <= 0) return false;
                double diff = Math.Abs(Math.Abs(x)
                    - (double)h1 / (double)k1);
                if (diff <= Math.Abs(x) * 1e-12 + 1e-15)
                {
                    p = sign < 0.0 ? -h1 : h1; q = k1;   // long, not double*long
                    return true;
                }
                double frac = b - a;
                if (frac < 1e-15) break;
                b = 1.0 / frac;
            }
            return false;
        }

        /// <summary>Round-62: optional bench hook -- the Power Lab
        /// window registers its selected-part writer here, so a
        /// computed value lands straight in the part's Value box
        /// (null when the calculator is opened standalone).</summary>
        public Func<double, string> SendToPartHandler;

        private void OnSendToPart(object sender, RoutedEventArgs e)
        {
            if (!_hasLast) { FormulaHint.Text = "evaluate first -- "
                + "the last result is what gets sent"; return; }
            if (SendToPartHandler == null)
            {
                FormulaHint.Text = "open the calculator from the "
                    + "Power Lab bench to send values to a part";
                return;
            }
            try
            {
                FormulaHint.Text = SendToPartHandler(_last);
            }
            catch (Exception ex)
            {
                FormulaHint.Text = "send failed: " + ex.Message;
            }
        }

        // ---- keypad ----
        private void OnKey(object sender, RoutedEventArgs e)
        {
            var b = sender as Button;
            string t = b == null ? null : b.Tag as string;
            if (t == null) return;
            if (t == "C") { ExpressionBox.Text = ""; ExpressionBox.Focus(); return; }
            if (t == "BS")
            {
                int s = ExpressionBox.SelectionStart;
                if (s > 0 && ExpressionBox.Text.Length > 0)
                {
                    ExpressionBox.Text = ExpressionBox.Text.Remove(s - 1, 1);
                    ExpressionBox.SelectionStart = s - 1;
                }
                ExpressionBox.Focus();
                return;
            }
            int c = ExpressionBox.SelectionStart;
            ExpressionBox.Text = ExpressionBox.Text.Insert(c, t);
            ExpressionBox.SelectionStart = c + t.Length;
            ExpressionBox.Focus();
        }

        // ---- the evaluator: recursive descent, SI suffixes ----
        private sealed class EvalException : Exception
        {
            public EvalException(string m) : base(m) { }
        }

        private static double Eval(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new EvalException("expression is empty");
            string s = text.Replace('\u00b5', 'u')
                .Replace('\u03bc', 'u');
            int i = 0;
            double v = ParseExpr(s, ref i);
            Skip(s, ref i);
            if (i < s.Length)
                throw new EvalException("unexpected '"
                    + s.Substring(i) + "'");
            return v;
        }

        private static void Skip(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static double ParseExpr(string s, ref int i)
        {
            double v = ParseTerm(s, ref i);
            for (;;)
            {
                Skip(s, ref i);
                if (i < s.Length && (s[i] == '+' || s[i] == '-'))
                {
                    char op = s[i++];
                    double r = ParseTerm(s, ref i);
                    v = op == '+' ? v + r : v - r;
                }
                else return v;
            }
        }

        private static double ParseTerm(string s, ref int i)
        {
            double v = ParseUnary(s, ref i);
            for (;;)
            {
                Skip(s, ref i);
                if (i < s.Length && (s[i] == '*' || s[i] == '/'))
                {
                    char op = s[i++];
                    double r = ParseUnary(s, ref i);
                    if (op == '/')
                    {
                        if (r == 0.0) throw new EvalException("divide by zero");
                        v /= r;
                    }
                    else v *= r;
                }
                else return v;
            }
        }

        private static double ParseUnary(string s, ref int i)
        {
            Skip(s, ref i);
            if (i < s.Length && s[i] == '-') { i++; return -ParseUnary(s, ref i); }
            if (i < s.Length && s[i] == '+') { i++; return ParseUnary(s, ref i); }
            return ParsePower(s, ref i);
        }

        private static double ParsePower(string s, ref int i)
        {
            double b = ParsePrimary(s, ref i);
            Skip(s, ref i);
            if (i < s.Length && s[i] == '^')
            {
                i++;
                double ex = ParseUnary(s, ref i);   // right-assoc
                return Math.Pow(b, ex);
            }
            return b;
        }

        private static double ParsePrimary(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) throw new EvalException("unexpected end");
            char c = s[i];
            if (c == '(')
            {
                i++;
                double v = ParseExpr(s, ref i);
                Skip(s, ref i);
                if (i >= s.Length || s[i] != ')')
                    throw new EvalException("missing ')'");
                i++;
                return v;
            }
            if (char.IsDigit(c) || c == '.')
            {
                double v;
                if (!ReadNumber(s, ref i, out v))
                    throw new EvalException("bad number near '"
                        + s.Substring(i) + "'");
                return v;
            }
            if (char.IsLetter(c) || c == '_')
            {
                int st = i;
                while (i < s.Length
                    && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                string id = s.Substring(st, i - st);
                string lower = id.ToLowerInvariant();
                Skip(s, ref i);
                if (i < s.Length && s[i] == '(')
                {
                    i++;
                    var args = new List<double>();
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == ')') i++;
                    else
                    {
                        for (;;)
                        {
                            args.Add(ParseExpr(s, ref i));
                            Skip(s, ref i);
                            if (i < s.Length && s[i] == ',') { i++; continue; }
                            if (i < s.Length && s[i] == ')') { i++; break; }
                            throw new EvalException(
                                "bad argument list in " + id + "()");
                        }
                    }
                    return Call(lower, args);
                }
                if (lower == "pi") return Math.PI;
                if (lower == "e") return Math.E;
                if (lower == "ans")
                {
                    if (!_hasAns)
                        throw new EvalException("Ans is empty -- "
                            + "evaluate something first");
                    return _ansValue;
                }
                throw new EvalException("unknown name \"" + id
                    + "\" — click its chip and set a value first");
            }
            throw new EvalException("unexpected '" + c + "'");
        }

        private static double Call(string fn, List<double> a)
        {
            double x = a.Count > 0 ? a[0] : 0.0;
            switch (fn)
            {
                case "sin": return Math.Sin(x);
                case "cos": return Math.Cos(x);
                case "tan": return Math.Tan(x);
                case "asin": case "arcsin": return Math.Asin(x);
                case "acos": case "arccos": return Math.Acos(x);
                case "atan": case "arctan": return Math.Atan(x);
                case "sinh": return Math.Sinh(x);
                case "cosh": return Math.Cosh(x);
                case "tanh": return Math.Tanh(x);
                case "ln": return Math.Log(x);
                case "log": case "log10": return Math.Log10(x);
                case "sqrt": return Math.Sqrt(x);
                case "cbrt":
                    return x < 0 ? -Math.Pow(-x, 1.0 / 3.0)
                                 : Math.Pow(x, 1.0 / 3.0);
                case "abs": return Math.Abs(x);
                case "exp": return Math.Exp(x);
                case "min": return a.Count > 1 ? Math.Min(a[0], a[1]) : x;
                case "max": return a.Count > 1 ? Math.Max(a[0], a[1]) : x;
                case "pow": return a.Count > 1 ? Math.Pow(a[0], a[1]) : x;
            }
            throw new EvalException("unknown function " + fn + "()");
        }

        /// <summary>Number with an optional SPICE-style SI suffix
        /// (4.7k, 100n, 2u, 1e-3, 3.3Meg).</summary>
        private static bool TryParseNumber(string text, out double v)
        {
            v = 0.0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim().Replace('\u00b5', 'u')
                .Replace('\u03bc', 'u');
            int i = 0;
            if (!ReadNumber(s, ref i, out v)) return false;
            Skip(s, ref i);
            return i == s.Length;
        }

        private static bool ReadNumber(string s, ref int i, out double v)
        {
            v = 0.0;
            int st = i;
            bool digits = false;
            while (i < s.Length && char.IsDigit(s[i])) { i++; digits = true; }
            if (i < s.Length && s[i] == '.')
            {
                i++;
                while (i < s.Length && char.IsDigit(s[i])) { i++; digits = true; }
            }
            if (!digits) { i = st; return false; }
            // exponent: e/E followed by digits or a sign+digits
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                int save = i;
                i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                if (i < s.Length && char.IsDigit(s[i]))
                {
                    while (i < s.Length && char.IsDigit(s[i])) i++;
                }
                else i = save;
            }
            if (!double.TryParse(s.Substring(st, i - st),
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out v))
            {
                i = st;
                return false;
            }
            // One SI suffix -- the SAME law as the bench parser
            // (ParseSpiceValue): "meg" is mega, a bare m/M is
            // MILLI (type 1meg, never 1M, for a megohm), and the
            // unit tails F/H/ohm/ohm-sign after a suffix are
            // consumed ("100nF", "10mH", "4.7kohm" all parse).
            // Round-62 parity fix: this block used to stop at
            // the first suffix letter, so "1meg" failed outright
            // and "100nF" errored mid-expression.
            if (i < s.Length)
            {
                double m = 0.0;
                if (i + 2 < s.Length
                    && (s[i] == 'm' || s[i] == 'M')
                    && (s[i + 1] == 'e' || s[i + 1] == 'E')
                    && (s[i + 2] == 'g' || s[i + 2] == 'G'))
                {
                    m = 1e6; i += 3;
                }
                else if (i + 1 < s.Length
                    && (s[i + 1] == 'F' || s[i + 1] == 'f')
                    && "uUnNpPmMkKgGtT".IndexOf(s[i]) >= 0)
                {
                    switch (s[i])
                    {
                        case 't': case 'T': m = 1e12; break;
                        case 'g': case 'G': m = 1e9; break;
                        case 'k': case 'K': m = 1e3; break;
                        case 'm': case 'M': m = 1e-3; break;
                        case 'u': case 'U': m = 1e-6; break;
                        case 'n': case 'N': m = 1e-9; break;
                        case 'p': case 'P': m = 1e-12; break;
                    }
                    i += 2;
                }
                else
                {
                    switch (s[i])
                    {
                        case 't': case 'T': m = 1e12; break;
                        case 'g': case 'G': m = 1e9; break;
                        case 'k': case 'K': m = 1e3; break;
                        case 'm': case 'M': m = 1e-3; break;
                        case 'u': case 'U': m = 1e-6; break;
                        case 'n': case 'N': m = 1e-9; break;
                        case 'p': case 'P': m = 1e-12; break;
                        case 'f': case 'F': m = 1e-15; break;
                        default: m = 0.0; break;
                    }
                    if (m != 0.0) i++;
                }
                if (m != 0.0) v *= m;
                if (i < s.Length && (s[i] == 'H' || s[i] == 'h'
                    || s[i] == '\u03a9'))
                    i++;
                else if (i + 2 < s.Length
                    && (s[i] == 'o' || s[i] == 'O')
                    && (s[i + 1] == 'h' || s[i + 1] == 'H')
                    && (s[i + 2] == 'm' || s[i + 2] == 'M'))
                    i += 3;
            }
            return true;
        }
    }
}
