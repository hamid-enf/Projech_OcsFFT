// =====================================================================
// ENF OcsFFT — Core / Signals / ExpressionEvaluator.cs
// ---------------------------------------------------------------------------
// Stage 3.7: the math-expression composer for arbitrary waveforms — a SAFE
// evaluator (tokenizer + recursive-descent parser + AST walk, NO dynamic
// compile, no Reflection.Emit, nothing from the Expression* namespaces).
// Every operation is an explicit branch; every error is a plain-language
// FormatException with the 1-based character position.
//
// Grammar (precedence low -> high):
//   expr   := term  (('+' | '-') term)*
//   term   := unary (('*' | '/' | '%') unary)*
//   unary  := '-' unary | power
//   power  := atom ('^' unary)?          // RIGHT-associative; exponent may
//                                        // carry its own unary minus (2^-3)
//   atom   := number | identifier | identifier '(' args ')' | '(' expr ')'
//
// Semantics (documented + test-verified against the Python mirror):
//   * '^' binds TIGHTER than unary minus: -3^2 = -9 (math convention).
//   * '%' is the C# remainder (sign of the dividend): -7%3 = -1.
//   * '/' follows IEEE rules INSIDE the evaluator: 1/0 = +Infinity,
//     0/0 = NaN. SampleChannels defaults to hold-last for display, with
//     a strict rejection option. Sample for authored tables rejects any
//     non-finite value, naming the sample rather than inventing data.
//   * round() is banker's rounding (Math.Round default): round(2.5) = 2.
//   * sinc is the UNNORMALIZED form sin(x)/x with sinc(0) = 1.
// Variables: t (seconds), n (sample index), fs (sample rate).
// Constants: pi, e.   Functions: sin cos tan asin acos atan atan2 abs sign
// sqrt exp ln log10 pow floor ceil round min max clamp square sinc.
// R100 (Epoch 1.3): CHANNEL variables — a Parser may carry a channel-name
// set; an identifier naming a channel (CH1, CH2, ...) resolves to that
// channel's value at the current sample (MathEngine's formula engine).
// Without a channel set the old behaviour stands: a channel name is the
// documented "unknown identifier" error. The reserved names t/n/fs/pi/e
// always win over a channel of the same name (MathEngine rejects such
// channel names up front).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Safe arithmetic expression evaluator over the sample variables
    /// (t = seconds, n = sample index, fs = sample rate). No dynamic
    /// compilation — a hand-written parser walking a small AST.
    /// </summary>
    public static class ExpressionEvaluator
    {
        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------
        /// <summary>Parsed once, evaluated without tokenization or per-sample
        /// allocations. The AST's function buffers are reused: an instance
        /// must only be evaluated by one thread at a time.</summary>
        public sealed class CompiledExpression
        {
            private readonly Node _root;
            private readonly int _variableCount;
            internal CompiledExpression(Node root, int variableCount)
            {
                _root = root; _variableCount = variableCount;
            }
            public double Evaluate(double t, double n, double fs, double[] variables)
            {
                if (_variableCount != (variables == null ? 0 : variables.Length))
                    throw new ArgumentException("Formula variable values do not match the compiled variable names.");
                return _root.Evaluate(t, n, fs, variables);
            }
        }

        /// <summary>Compile a bounded authored formula once. Optional variable
        /// names (such as p and a for a closed XY orbit) are bound at parse
        /// time; evaluate the resulting object only on one thread at a time.</summary>
        public static CompiledExpression Compile(string expression, params string[] variableNames)
        {
            if (variableNames == null) throw new ArgumentNullException("variableNames");
            Node root = ParseChecked(expression, (string[])variableNames.Clone());
            return new CompiledExpression(root, variableNames.Length);
        }

        /// <summary>R719 (F-17): THE ONE GATE. The 512-character / 256-token
        /// caps used to live only in Compile (and Sample, which calls it).
        /// Evaluate and the two channel-aware samplers tokenised and parsed
        /// whatever they were handed, so the authoring surface accepted a
        /// 40 000-token formula that the XY-orbit path refused — and then
        /// evaluated it. Every public parse now comes through here.
        ///
        /// ORDER MATTERS, and the first version of this fix got it wrong: it
        /// checked the length BEFORE parsing, so a 2 001-character bomb of
        /// 1 000 nested '(' died on "Formula exceeds 512 characters" and the
        /// R107 depth cap — the thing that keeps a hostile formula from a
        /// StackOverflow — was never reached. The caps bound WORK; the depth
        /// gate bounds STACK. A long flat formula is cheap and a short deep
        /// one is not, so the parse runs first (it trips the depth cap at 64
        /// frames) and the caps are applied to what it produced.</summary>
        private static Node ParseChecked(string expression, string[] variableNames)
        {
            if (expression == null) throw new FormatException("Expression is null.");
            List<Token> tokens = Tokenize(expression);
            Node root = variableNames == null
                ? new Parser(tokens).ParseRoot()
                : new Parser(tokens, variableNames).ParseRoot();
            if (expression.Length > 512) throw new FormatException("Formula exceeds 512 characters.");
            if (tokens.Count > 256) throw new FormatException("Formula exceeds 255 tokens.");
            return root;
        }

        /// <summary>Evaluate one expression at one sample point.</summary>
        /// <exception cref="FormatException">Any syntax or name error; the message carries the 1-based position.</exception>
        public static double Evaluate(string expression, double t, double n, double fs)
        {
            Node root = ParseChecked(expression, null);
            return root.Evaluate(t, n, fs, null);
        }

        /// <summary>Non-throwing variant: false + a plain-language error on failure.</summary>
        public static bool TryEvaluate(string expression, double t, double n, double fs,
            out double result, out string error)
        {
            try
            {
                result = Evaluate(expression, t, n, fs);
                error = null;
                return true;
            }
            catch (FormatException ex)
            {
                result = 0.0;
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// R100 (Epoch 1.3): evaluate with CHANNEL variables — an identifier
        /// naming a channel resolves to channelValues[index] (the sample the
        /// caller is standing on). Parse once per call.
        /// </summary>
        public static double Evaluate(string expression, double t, double n, double fs,
            string[] channelNames, double[] channelValues)
        {
            if (expression == null) throw new FormatException("Expression is null.");
            if (channelNames == null || channelValues == null
                || channelNames.Length != channelValues.Length)
            {
                throw new ArgumentException("Channel names and values must be parallel non-null arrays.");
            }
            Node root = ParseChecked(expression, channelNames);
            return root.Evaluate(t, n, fs, channelValues);
        }

        /// <summary>
        /// R100: sample an expression over channel DATA — entry i evaluates
        /// with every channel's i-th sample, t = i/fs, n = i. Every row must
        /// hold exactly 'count' samples (no silent zero-fill — a short row is
        /// an error). Parse once, evaluate per sample.
        /// </summary>
        public static double[] SampleChannels(string expression, string[] channelNames,
            double[][] channelData, double sampleRateHz, int count)
        {
            return SampleChannels(expression, channelNames, channelData, sampleRateHz, count, false);
        }

        /// <summary>Strict callers can reject non-finite formula results
        /// instead of using the legacy hold-last display behavior.</summary>
        public static double[] SampleChannels(string expression, string[] channelNames,
            double[][] channelData, double sampleRateHz, int count, bool rejectNonFinite)
        {
            return SampleChannelsAt(expression, channelNames, channelData, sampleRateHz,
                count, rejectNonFinite, 0, 0.0);
        }

        /// <summary>Evaluate a uniform segment at its caller-supplied sample
        /// ordinal and time origin. Existing sampling APIs remain zero-based.
        /// The caller owns proof that the segment belongs to a single rate
        /// epoch and that the origin represents the intended time domain.</summary>
        public static double[] SampleChannelsAt(string expression, string[] channelNames,
            double[][] channelData, double sampleRateHz, int count, bool rejectNonFinite,
            long firstSampleIndex, double firstTimeSeconds)
        {
            if (expression == null) throw new FormatException("Expression is null.");
            if (channelNames == null || channelData == null
                || channelNames.Length != channelData.Length)
            {
                throw new ArgumentException("Channel names and data must be parallel non-null arrays.");
            }
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (double.IsNaN(firstTimeSeconds) || double.IsInfinity(firstTimeSeconds))
                throw new ArgumentOutOfRangeException("firstTimeSeconds");
            if (count > 0 && firstSampleIndex > long.MaxValue - (count - 1L))
                throw new ArgumentOutOfRangeException("firstSampleIndex");
            foreach (double[] row in channelData)
            {
                if (row == null || row.Length != count)
                {
                    throw new ArgumentException("Every channel row must hold exactly "
                        + count.ToString(CultureInfo.InvariantCulture) + " samples.");
                }
            }
            Node root = ParseChecked(expression, channelNames);
            var values = new double[channelData.Length];
            var table = new double[count];
            double lastGood = 0.0;   // R282at-B53 (his finite-data law): the hold-last memory — no Infinity/NaN leaves the evaluator
            for (int i = 0; i < count; i++)
            {
                for (int c = 0; c < channelData.Length; c++)
                {
                    values[c] = channelData[c][i];
                }
                double v = root.Evaluate(firstTimeSeconds + i / sampleRateHz,
                    firstSampleIndex + i, sampleRateHz, values);
                // R282at-B53: the finite law at the SOURCE — a division by
                // zero (CH2/CH1 before CH1 has data), a log of a negative,
                // an overflow: the sample takes the PREVIOUS good value
                // (his recipe, verbatim) instead of entering the arrays as
                // an Infinity — the class of his «خط بی‌نهایت».
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    if (rejectNonFinite)
                        throw new ArgumentException("Math output is non-finite at sample " + i.ToString(CultureInfo.InvariantCulture) + ".");
                    v = lastGood;
                }
                else
                {
                    lastGood = v;
                }
                table[i] = v;
            }
            return table;
        }

        /// <summary>
        /// Sample an expression into a table: entry i is the expression with
        /// t = i/fs and n = i. Sample rate must be positive; count >= 0.
        /// Rejects non-finite results with the first offending sample index;
        /// no partial table is returned or silently repaired.
        /// </summary>
        public static double[] Sample(string expression, double sampleRateHz, int count)
        {
            if (expression == null) throw new FormatException("Expression is null.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0) throw new ArgumentException("Sample rate must be positive and finite.");
            if (count < 0) throw new ArgumentOutOfRangeException("count");

            CompiledExpression compiled = Compile(expression);
            var table = new double[count];
            for (int i = 0; i < count; i++)
            {
                double value = compiled.Evaluate(i / sampleRateHz, i, sampleRateHz, null);
                if (double.IsNaN(value) || double.IsInfinity(value))
                    throw new ArgumentException("Expression output is non-finite at sample "
                        + i.ToString(CultureInfo.InvariantCulture) + ".");
                table[i] = value;
            }
            return table;
        }

        // ------------------------------------------------------------------
        // Tokens
        // ------------------------------------------------------------------
        private sealed class Token
        {
            public const int Number = 0;
            public const int Identifier = 1;
            public const int Op = 2;
            public const int End = 3;

            public int Kind;
            public string Text;
            public double Value;
            public int Pos;
        }

        private static List<Token> Tokenize(string text)
        {
            var tokens = new List<Token>();
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }

                if (char.IsDigit(c) || c == '.')
                {
                    int start = i;
                    bool digits = false;
                    while (i < text.Length && char.IsDigit(text[i])) { i++; digits = true; }
                    if (i < text.Length && text[i] == '.')
                    {
                        i++;
                        while (i < text.Length && char.IsDigit(text[i])) { i++; digits = true; }
                    }
                    if (!digits)
                    {
                        throw new FormatException("Malformed number at position " + (start + 1) + ".");
                    }
                    // Optional exponent — only when well-formed (digit or +/- digit).
                    if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
                    {
                        int save = i;
                        i++;
                        if (i < text.Length && (text[i] == '+' || text[i] == '-')) i++;
                        if (i < text.Length && char.IsDigit(text[i]))
                        {
                            while (i < text.Length && char.IsDigit(text[i])) i++;
                        }
                        else
                        {
                            i = save;   // 'e' belongs to an identifier like 'e' — but a
                                        // number is already complete, so this is malformed.
                            throw new FormatException("Malformed number exponent at position " + (save + 1) + ".");
                        }
                    }
                    string literal = text.Substring(start, i - start);
                    double value;
                    if (!double.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    {
                        throw new FormatException("Malformed number '" + literal + "' at position " + (start + 1) + ".");
                    }
                    tokens.Add(new Token { Kind = Token.Number, Text = literal, Value = value, Pos = start });
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    tokens.Add(new Token
                    {
                        Kind = Token.Identifier,
                        Text = text.Substring(start, i - start),
                        Pos = start
                    });
                    continue;
                }

                if (c == '+' || c == '-' || c == '*' || c == '/' || c == '%' || c == '^'
                    || c == '(' || c == ')' || c == ',')
                {
                    tokens.Add(new Token { Kind = Token.Op, Text = c.ToString(CultureInfo.InvariantCulture), Pos = i });
                    i++;
                    continue;
                }

                throw new FormatException("Unexpected character '" + c + "' at position " + (i + 1) + ".");
            }
            tokens.Add(new Token { Kind = Token.End, Text = "", Pos = text.Length });
            return tokens;
        }

        // ------------------------------------------------------------------
        // AST
        // ------------------------------------------------------------------
        internal abstract class Node
        {
            public abstract double Evaluate(double t, double n, double fs, double[] channels);
        }

        private sealed class NumberNode : Node
        {
            private readonly double _value;
            public NumberNode(double value) { _value = value; }
            public override double Evaluate(double t, double n, double fs, double[] channels)
            {
                return _value;
            }
        }

        private sealed class VarNode : Node
        {
            private readonly int _kind;   // 0 = t, 1 = n, 2 = fs
            public VarNode(int kind) { _kind = kind; }
            public override double Evaluate(double t, double n, double fs, double[] channels)
            {
                switch (_kind)
                {
                    case 0: return t;
                    case 1: return n;
                    default: return fs;
                }
            }
        }

        private sealed class ChannelNode : Node
        {
            private readonly int _index;
            public ChannelNode(int index) { _index = index; }
            public override double Evaluate(double t, double n, double fs, double[] channels)
            {
                if (channels == null || _index >= channels.Length)
                {
                    // Unreachable through the public API (the parser only
                    // builds this node when a channel set was supplied);
                    // defensive: never a silent zero.
                    throw new FormatException("Unknown channel index "
                        + _index.ToString(CultureInfo.InvariantCulture) + ".");
                }
                return channels[_index];
            }
        }

        private sealed class NegNode : Node
        {
            private readonly Node _child;
            public NegNode(Node child) { _child = child; }
            public override double Evaluate(double t, double n, double fs, double[] channels)
            {
                return -_child.Evaluate(t, n, fs, channels);
            }
        }

        private sealed class BinaryNode : Node
        {
            private readonly char _op;
            private readonly Node _left;
            private readonly Node _right;
            public BinaryNode(char op, Node left, Node right) { _op = op; _left = left; _right = right; }
            public override double Evaluate(double t, double n, double fs, double[] channels)
            {
                double a = _left.Evaluate(t, n, fs, channels);
                double b = _right.Evaluate(t, n, fs, channels);
                switch (_op)
                {
                    case '+': return a + b;
                    case '-': return a - b;
                    case '*': return a * b;
                    case '/': return a / b;      // IEEE: /0 -> Infinity/NaN, honest
                    case '%': return a % b;      // remainder, sign of the dividend
                    default: return Math.Pow(a, b);
                }
            }
        }

        private sealed class CallNode : Node
        {
            private readonly string _name;
            private readonly Node[] _args;
            // R107 (S17c-04, his V2 audit): ONE reusable buffer per call
            // NODE — the old shape allocated new double[args] per call per
            // SAMPLE (three calls in a formula at 1 MS/s = ~3M allocations
            // per second). The walk is single-threaded and nested calls
            // own their own buffers, so a per-instance buffer is the whole
            // law: zero allocation in the steady state.
            private readonly double[] _values;
            public CallNode(string name, Node[] args)
            {
                _name = name;
                _args = args;
                _values = new double[args.Length];
            }
            public override double Evaluate(double t, double n, double fs, double[] channels)
            {
                // Arity was validated at parse time; evaluate once per arg.
                double[] values = _values;
                for (int i = 0; i < _args.Length; i++)
                {
                    values[i] = _args[i].Evaluate(t, n, fs, channels);
                }
                switch (_name)
                {
                    case "sin": return Math.Sin(values[0]);
                    case "cos": return Math.Cos(values[0]);
                    case "tan": return Math.Tan(values[0]);
                    case "asin": return Math.Asin(values[0]);
                    case "acos": return Math.Acos(values[0]);
                    case "atan": return Math.Atan(values[0]);
                    case "atan2": return Math.Atan2(values[0], values[1]);
                    case "abs": return Math.Abs(values[0]);
                    // R107 (S17c-04, his V2 audit): Math.Sign(NaN) throws
                    // ArithmeticException — TryEvaluate only catches
                    // FormatException, so sign(sqrt(-1)) killed the whole
                    // math channel. NaN propagates like every other IEEE
                    // op here; the channel-level finite-hold law does the
                    // rest.
                    case "sign": return double.IsNaN(values[0]) ? values[0] : Math.Sign(values[0]);
                    case "sqrt": return Math.Sqrt(values[0]);
                    case "exp": return Math.Exp(values[0]);
                    case "ln": return Math.Log(values[0]);
                    case "log10": return Math.Log10(values[0]);
                    case "pow": return Math.Pow(values[0], values[1]);
                    case "floor": return Math.Floor(values[0]);
                    case "ceil": return Math.Ceiling(values[0]);
                    case "round": return Math.Round(values[0]);      // banker's
                    case "min":
                        {
                            double best = values[0];
                            for (int i = 1; i < values.Length; i++) if (values[i] < best) best = values[i];
                            return best;
                        }
                    case "max":
                        {
                            double best = values[0];
                            for (int i = 1; i < values.Length; i++) if (values[i] > best) best = values[i];
                            return best;
                        }
                    case "clamp":
                        {
                            double lo = values[1], hi = values[2];
                            if (lo > hi)
                            {
                                double tmp = lo; lo = hi; hi = tmp;   // tolerant swap
                            }
                            double v = values[0];
                            if (v < lo) return lo;
                            if (v > hi) return hi;
                            return v;
                        }
                    case "square": return values[0] * values[0];
                    case "sinc":
                        {
                            // UNNORMALIZED sin(x)/x with the exact 0/0 -> 1 case.
                            if (values[0] == 0.0) return 1.0;
                            return Math.Sin(values[0]) / values[0];
                        }
                    default:
                        throw new FormatException("Unknown function '" + _name + "'.");
                }
            }
        }

        // ------------------------------------------------------------------
        // Parser (recursive descent)
        // ------------------------------------------------------------------
        private sealed class Parser
        {
            private readonly List<Token> _tokens;
            private int _pos;
            private readonly string[] _channels;   // R100: null = no channel variables
            // R107 (S17c-04, his V2 audit): THE DEPTH CAP — ParseUnary/
            // ParseAtom recursion was unbounded and a formula with
            // thousands of '(' or '-' broke the stack (an uncatchable
            // StackOverflow, the S17a2-07 family). Every atom entered is
            // one frame; past 64 the parse is a plain FormatException
            // (TryEvaluate catches it) — honest formulas sit far under 64.
            private int _depth;
            private const int MaxDepth = 64;

            public Parser(List<Token> tokens) { _tokens = tokens; _channels = null; }

            public Parser(List<Token> tokens, string[] channelNames)
            {
                _tokens = tokens;
                _channels = channelNames;
            }

            private Token Current { get { return _tokens[_pos]; } }

            public Node ParseRoot()
            {
                if (Current.Kind == Token.End)
                {
                    throw new FormatException("Expression is empty.");
                }
                Node node = ParseExpr();
                if (Current.Kind != Token.End)
                {
                    throw new FormatException("Unexpected '" + Current.Text + "' at position "
                        + (Current.Pos + 1) + ".");
                }
                return node;
            }

            private Node ParseExpr()
            {
                Node node = ParseTerm();
                while (Current.Kind == Token.Op && (Current.Text == "+" || Current.Text == "-"))
                {
                    char op = Current.Text[0];
                    _pos++;
                    node = new BinaryNode(op, node, ParseTerm());
                }
                return node;
            }

            private Node ParseTerm()
            {
                Node node = ParseUnary();
                while (Current.Kind == Token.Op &&
                       (Current.Text == "*" || Current.Text == "/" || Current.Text == "%"))
                {
                    char op = Current.Text[0];
                    _pos++;
                    node = new BinaryNode(op, node, ParseUnary());
                }
                return node;
            }

            private Node ParseUnary()
            {
                // R107 (S17c-04): the unary chain is a frame too — a
                // formula of thousands of '-' recurses through ParseUnary
                // without ever reaching ParseAtom; the cap must see it.
                _depth++;
                try
                {
                    if (_depth > MaxDepth)
                    {
                        throw new FormatException("Expression nests deeper than "
                            + MaxDepth + " levels at position " + (Current.Pos + 1) + ".");
                    }
                    if (Current.Kind == Token.Op && Current.Text == "-")
                    {
                        _pos++;
                        return new NegNode(ParseUnary());
                    }
                    // A leading '+' is accepted and ignored (documented tolerance).
                    if (Current.Kind == Token.Op && Current.Text == "+")
                    {
                        _pos++;
                        return ParseUnary();
                    }
                    return ParsePower();
                }
                finally
                {
                    _depth--;
                }
            }

            private Node ParsePower()
            {
                Node atom = ParseAtom();
                if (Current.Kind == Token.Op && Current.Text == "^")
                {
                    _pos++;
                    // Right-associative; the exponent may carry a unary minus.
                    return new BinaryNode('^', atom, ParseUnary());
                }
                return atom;
            }

            private Node ParseAtom()
            {
                // R115 (his bench — the R107 card's position-33 tell): the
                // atom carries NO frame of its own. The old SECOND
                // increment here made every nesting level cost two frames
                // (ParseUnary + ParseAtom) — the honest 64-level cap was
                // really 32, and the card's 40-deep formula refused at the
                // 33rd paren. One counter, one level: every paren body and
                // every unary chain re-enters through ParseUnary exactly
                // once, so that counter alone sees the true depth.
                return ParseAtomBody();
            }

            private Node ParseAtomBody()
            {
                if (Current.Kind == Token.Number)
                {
                    double value = Current.Value;
                    _pos++;
                    return new NumberNode(value);
                }

                if (Current.Kind == Token.Identifier)
                {
                    string name = Current.Text;
                    int pos = Current.Pos;
                    _pos++;

                    if (Current.Kind == Token.Op && Current.Text == "(")
                    {
                        return ParseCall(name, pos);
                    }

                    switch (name)
                    {
                        case "t": return new VarNode(0);
                        case "n": return new VarNode(1);
                        case "fs": return new VarNode(2);
                        case "pi": return new NumberNode(Math.PI);
                        case "e": return new NumberNode(Math.E);
                        default:
                            if (_channels != null)
                            {
                                for (int c = 0; c < _channels.Length; c++)
                                {
                                    if (_channels[c] == name) return new ChannelNode(c);
                                }
                            }
                            throw new FormatException("Unknown identifier '" + name + "' at position "
                                + (pos + 1) + ".");
                    }
                }

                if (Current.Kind == Token.Op && Current.Text == "(")
                {
                    _pos++;
                    Node inner = ParseExpr();
                    if (Current.Kind != Token.Op || Current.Text != ")")
                    {
                        throw new FormatException("Missing ')' at position " + (Current.Pos + 1) + ".");
                    }
                    _pos++;
                    return inner;
                }

                throw new FormatException("Unexpected '" + (Current.Kind == Token.End ? "end of expression"
                    : Current.Text) + "' at position " + (Current.Pos + 1) + ".");
            }

            private Node ParseCall(string name, int namePos)
            {
                int arity = FunctionArity(name);
                if (arity == 0)
                {
                    throw new FormatException("Unknown function '" + name + "' at position "
                        + (namePos + 1) + ".");
                }

                _pos++;   // consume '('
                var args = new List<Node>();
                if (!(Current.Kind == Token.Op && Current.Text == ")"))
                {
                    args.Add(ParseExpr());
                    while (Current.Kind == Token.Op && Current.Text == ",")
                    {
                        _pos++;
                        args.Add(ParseExpr());
                    }
                }
                if (Current.Kind != Token.Op || Current.Text != ")")
                {
                    throw new FormatException("Missing ')' after the arguments of '" + name
                        + "' at position " + (Current.Pos + 1) + ".");
                }
                _pos++;

                // Arity: min/max take 2 or more; everything else is exact.
                bool arityOk = arity < 0 ? args.Count >= 2 : args.Count == arity;
                if (!arityOk)
                {
                    throw new FormatException("Function '" + name + "' at position " + (namePos + 1)
                        + " expects " + (arity < 0 ? "2 or more" : arity.ToString(CultureInfo.InvariantCulture))
                        + " argument" + (arity == 1 ? "" : "s") + ", got "
                        + args.Count.ToString(CultureInfo.InvariantCulture) + ".");
                }
                return new CallNode(name, args.ToArray());
            }

            private static int FunctionArity(string name)
            {
                switch (name)
                {
                    case "sin":
                    case "cos":
                    case "tan":
                    case "asin":
                    case "acos":
                    case "atan":
                    case "abs":
                    case "sign":
                    case "sqrt":
                    case "exp":
                    case "ln":
                    case "log10":
                    case "floor":
                    case "ceil":
                    case "round":
                    case "square":
                    case "sinc":
                        return 1;
                    case "atan2":
                    case "pow":
                        return 2;
                    case "min":
                    case "max":
                        return -1;   // 2 or more
                    case "clamp":
                        return 3;
                    default:
                        return 0;    // unknown
                }
            }
        }
    }
}
