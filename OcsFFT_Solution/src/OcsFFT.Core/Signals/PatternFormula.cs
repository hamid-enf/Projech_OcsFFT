// =====================================================================
// ENF OcsFFT — Core / Signals / PatternFormula.cs
// ---------------------------------------------------------------------------
// R152 (his ask: «یه پترن دلخواه هم می‌خوام — با چه مکانیزمی؟»): the
// custom-shape mechanism is a FORMULA. The user writes one expression
// in the table's own variables and the app bakes it into a duty table
// the board's DMA loops like any other pattern:
//
//   x   — the loop phase: i/n, 0 <= x < 1 (wrap-friendly: a formula
//         periodic in x loops seamlessly, e.g. 0.5+0.5*sin(2*pi*x)).
//   u   — the ramp position: i/(n-1), 0..1 with exact ends (ramps).
//   i   — the point index (0..n-1).   n — the point count.
//   pi, tau (2*pi), e — the constants.
//
//   + - * / % and ^ (power, right-associative), parentheses, and
//   sin cos tan sqrt abs exp log floor ceil round · min(a,b)
//   max(a,b) pow(a,b).
//
// The result is the NORMALIZED shape: each point's value is clamped
// into 0..1 (non-finite results — division by zero, sqrt of a
// negative — read as 0), then the caller maps it through the same
// min/max duty window as every built-in shape. A tiny recursive-
// descent parser builds an AST once and evaluates it per point;
// parse errors name the position and the problem (PatternFormula-
// Exception) so the UI can show exactly what is wrong.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A formula the parser refused — the message names the
    /// problem; Position is the 0-based character offset.</summary>
    public sealed class PatternFormulaException : Exception
    {
        public PatternFormulaException(string message, int position)
            : base(message)
        {
            Position = position;
        }

        public int Position { get; private set; }
    }

    public static class PatternFormula
    {
        // Also bounds left-associative AST depth during evaluation.
        public const int MaxExpressionLength = 512;

        /// <summary>Bake a formula into a normalized table (each value
        /// clamped to 0..1; map through min/max like the built-in
        /// shapes). points: 1..PwmPatterns.MaxPoints.</summary>
        public static double[] Evaluate(string expression, int points)
        {
            if (expression == null) throw new ArgumentNullException("expression");
            if (expression.Length > MaxExpressionLength)
                throw new PatternFormulaException("the formula is too long (maximum "
                    + MaxExpressionLength + " characters)", MaxExpressionLength);
            if (points < 1 || points > PwmPatterns.MaxPoints)
            {
                throw new ArgumentOutOfRangeException("points",
                    "A pattern table holds 1.." + PwmPatterns.MaxPoints
                    + " points, got " + points + ".");
            }
            Node root = new Parser(expression).ParseAll();
            var table = new double[points];
            for (int i = 0; i < points; i++)
            {
                double x = (double)i / points;
                double u = points > 1 ? (double)i / (points - 1) : 0.0;
                double v = root.Eval(x, u, i, points);
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
                if (v < 0.0) v = 0.0;
                if (v > 1.0) v = 1.0;
                table[i] = v;
            }
            return table;
        }

        // --------------------------------------------------------------
        // The AST
        // --------------------------------------------------------------
        private abstract class Node
        {
            public abstract double Eval(double x, double u, double i, double n);
        }

        private sealed class ConstNode : Node
        {
            private readonly double _v;
            public ConstNode(double v) { _v = v; }
            public override double Eval(double x, double u, double i, double n) { return _v; }
        }

        private sealed class VarNode : Node
        {
            private readonly char _which;   // 'x' | 'u' | 'i' | 'n'
            public VarNode(char which) { _which = which; }
            public override double Eval(double x, double u, double i, double n)
            {
                if (_which == 'x') return x;
                if (_which == 'u') return u;
                if (_which == 'i') return i;
                return n;
            }
        }

        private sealed class NegNode : Node
        {
            private readonly Node _inner;
            public NegNode(Node inner) { _inner = inner; }
            public override double Eval(double x, double u, double i, double n)
            {
                return -_inner.Eval(x, u, i, n);
            }
        }

        private sealed class BinaryNode : Node
        {
            private readonly char _op;
            private readonly Node _left;
            private readonly Node _right;
            public BinaryNode(char op, Node left, Node right)
            {
                _op = op;
                _left = left;
                _right = right;
            }
            public override double Eval(double x, double u, double i, double n)
            {
                double a = _left.Eval(x, u, i, n);
                double b = _right.Eval(x, u, i, n);
                if (_op == '+') return a + b;
                if (_op == '-') return a - b;
                if (_op == '*') return a * b;
                if (_op == '/') return a / b;
                if (_op == '%') return a % b;
                return Math.Pow(a, b);   // '^'
            }
        }

        private sealed class FuncNode : Node
        {
            private readonly string _name;
            private readonly Node[] _args;
            public FuncNode(string name, Node[] args)
            {
                _name = name;
                _args = args;
            }
            public override double Eval(double x, double u, double i, double n)
            {
                double a = _args[0].Eval(x, u, i, n);
                if (_name == "sin") return Math.Sin(a);
                if (_name == "cos") return Math.Cos(a);
                if (_name == "tan") return Math.Tan(a);
                if (_name == "sqrt") return Math.Sqrt(a);
                if (_name == "abs") return Math.Abs(a);
                if (_name == "exp") return Math.Exp(a);
                if (_name == "log") return Math.Log(a);
                if (_name == "floor") return Math.Floor(a);
                if (_name == "ceil") return Math.Ceiling(a);
                if (_name == "round") return Math.Round(a);
                double b = _args[1].Eval(x, u, i, n);
                if (_name == "min") return Math.Min(a, b);
                if (_name == "max") return Math.Max(a, b);
                return Math.Pow(a, b);   // "pow"
            }
        }

        // --------------------------------------------------------------
        // The parser (recursive descent; positions ride every error)
        // --------------------------------------------------------------
        private sealed class Parser
        {
            // A formula is typed by hand; a few hundred nesting levels is
            // already absurd. Without a cap, "((((...))))" or "-----x"
            // recurses until the stack overflows (an uncatchable crash).
            private const int MaxDepth = 128;

            private readonly string _s;
            private int _pos;
            private int _depth;

            public Parser(string s)
            {
                _s = s;
                _pos = 0;
            }

            private void Enter()
            {
                _depth++;
                if (_depth > MaxDepth)
                {
                    throw new PatternFormulaException(
                        "the formula nests too deeply (over " + MaxDepth
                        + " levels) — simplify it", _pos);
                }
            }

            private void Leave()
            {
                _depth--;
            }

            public Node ParseAll()
            {
                Node root = ParseExpr();
                SkipSpaces();
                if (_pos < _s.Length)
                {
                    throw new PatternFormulaException(
                        "unexpected '" + _s[_pos] + "' — the formula should end here", _pos);
                }
                return root;
            }

            private Node ParseExpr()
            {
                Node left = ParseTerm();
                for (;;)
                {
                    SkipSpaces();
                    if (Eat('+')) left = new BinaryNode('+', left, ParseTerm());
                    else if (Eat('-')) left = new BinaryNode('-', left, ParseTerm());
                    else return left;
                }
            }

            private Node ParseTerm()
            {
                Node left = ParseFactor();
                for (;;)
                {
                    SkipSpaces();
                    if (Eat('*')) left = new BinaryNode('*', left, ParseFactor());
                    else if (Eat('/')) left = new BinaryNode('/', left, ParseFactor());
                    else if (Eat('%')) left = new BinaryNode('%', left, ParseFactor());
                    else return left;
                }
            }

            // factor := ('-'|'+') factor | power
            // power  := primary ('^' factor)?    (right-associative)
            private Node ParseFactor()
            {
                Enter();
                try
                {
                    SkipSpaces();
                    if (Eat('-')) return new NegNode(ParseFactor());
                    if (Eat('+')) return ParseFactor();
                    Node baseNode = ParsePrimary();
                    SkipSpaces();
                    if (Eat('^')) return new BinaryNode('^', baseNode, ParseFactor());
                    return baseNode;
                }
                finally
                {
                    Leave();
                }
            }

            private Node ParsePrimary()
            {
                SkipSpaces();
                if (_pos >= _s.Length)
                {
                    throw new PatternFormulaException(
                        "the formula ends where a number or name is missing", _pos);
                }
                char c = _s[_pos];
                if (c == '(')
                {
                    _pos++;
                    Enter();
                    try
                    {
                        Node inner = ParseExpr();
                        SkipSpaces();
                        if (!Eat(')'))
                        {
                            throw new PatternFormulaException("missing ')'", _pos);
                        }
                        return inner;
                    }
                    finally
                    {
                        Leave();
                    }
                }
                if ((c >= '0' && c <= '9') || c == '.') return ParseNumber();
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) return ParseName();
                throw new PatternFormulaException(
                    "unexpected character '" + c + "'", _pos);
            }

            private Node ParseNumber()
            {
                int start = _pos;
                bool dot = false;
                while (_pos < _s.Length)
                {
                    char c = _s[_pos];
                    if (c >= '0' && c <= '9') { _pos++; continue; }
                    if (c == '.' && !dot) { dot = true; _pos++; continue; }
                    break;
                }
                if (_pos < _s.Length && (_s[_pos] == 'e' || _s[_pos] == 'E'))
                {
                    int probe = _pos + 1;
                    if (probe < _s.Length && (_s[probe] == '+' || _s[probe] == '-')) probe++;
                    if (probe < _s.Length && _s[probe] >= '0' && _s[probe] <= '9')
                    {
                        _pos = probe;
                        while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                    }
                }
                string text = _s.Substring(start, _pos - start);
                double value;
                if (!double.TryParse(text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out value))
                {
                    throw new PatternFormulaException(
                        "the number '" + text + "' does not read", start);
                }
                return new ConstNode(value);
            }

            private Node ParseName()
            {
                int start = _pos;
                while (_pos < _s.Length)
                {
                    char c = _s[_pos];
                    if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                        || (c >= '0' && c <= '9'))
                    {
                        _pos++;
                        continue;
                    }
                    break;
                }
                string name = _s.Substring(start, _pos - start).ToLowerInvariant();
                if (name == "x" || name == "t") return new VarNode('x');
                if (name == "u") return new VarNode('u');
                if (name == "i") return new VarNode('i');
                if (name == "n") return new VarNode('n');
                if (name == "pi") return new ConstNode(Math.PI);
                if (name == "tau") return new ConstNode(2.0 * Math.PI);
                if (name == "e") return new ConstNode(Math.E);
                int arity = ArityOf(name);
                if (arity == 0)
                {
                    throw new PatternFormulaException(
                        "unknown name '" + name + "' (variables: x u i n · pi tau e · "
                        + "functions: sin cos tan sqrt abs exp log floor ceil round min max pow)",
                        start);
                }
                SkipSpaces();
                if (!Eat('('))
                {
                    throw new PatternFormulaException(
                        "the function '" + name + "' needs '(...)'", _pos);
                }
                var args = new List<Node>();
                args.Add(ParseExpr());
                for (;;)
                {
                    SkipSpaces();
                    if (Eat(',')) { args.Add(ParseExpr()); continue; }
                    break;
                }
                SkipSpaces();
                if (!Eat(')'))
                {
                    throw new PatternFormulaException("missing ')'", _pos);
                }
                if (args.Count != arity)
                {
                    throw new PatternFormulaException(
                        "the function '" + name + "' takes " + arity
                        + " value(s), got " + args.Count, start);
                }
                return new FuncNode(name, args.ToArray());
            }

            private static int ArityOf(string name)
            {
                if (name == "sin" || name == "cos" || name == "tan"
                    || name == "sqrt" || name == "abs" || name == "exp"
                    || name == "log" || name == "floor" || name == "ceil"
                    || name == "round") return 1;
                if (name == "min" || name == "max" || name == "pow") return 2;
                return 0;
            }

            private void SkipSpaces()
            {
                while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos])) _pos++;
            }

            private bool Eat(char c)
            {
                if (_pos < _s.Length && _s[_pos] == c)
                {
                    _pos++;
                    return true;
                }
                return false;
            }
        }
    }
}
