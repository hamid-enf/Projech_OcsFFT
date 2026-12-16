using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>
    /// Associates authored assertions with the exact image pose they tested.
    /// The self-test host intentionally counts failed checks without throwing;
    /// an image must therefore not lose those failures just because WPF could
    /// still save a PNG. This scope does not replace the host's result tally.
    /// </summary>
    internal sealed class PackagePoseChecks : IDisposable
    {
        private static readonly AsyncLocal<PackagePoseChecks> Active=new AsyncLocal<PackagePoseChecks>();
        private readonly PackagePoseChecks _parent;
        private readonly List<string> _failures=new List<string>();
        private bool _disposed;
        internal string Label { get; }
        internal int Step { get; }
        internal int Checked { get; private set; }
        internal int Failed { get; private set; }
        internal IReadOnlyList<string> Failures=>_failures.AsReadOnly();
        private PackagePoseChecks(string label,int step)
        {
            if(string.IsNullOrWhiteSpace(label)) throw new ArgumentException("An explicit package evidence label is required.");
            if(step<0||step>7) throw new ArgumentOutOfRangeException(nameof(step));
            Label=label;
            Step=step;
            _parent=Active.Value;
            Active.Value=this;
        }
        internal static PackagePoseChecks Begin(string label,int step)=>new PackagePoseChecks(label,step);
        internal static void Record(bool passed,string description)
        {
            var scope=Active.Value;
            if(scope==null) return;
            if(scope._disposed) throw new InvalidOperationException("Cannot append checks to a closed pose.");
            scope.Checked++;
            if(passed) return;
            scope.Failed++;
            // Bound evidence size without turning truncation into success.
            // Failed retains the full count even after diagnostic storage fills.
            if(scope._failures.Count<64)
                scope._failures.Add(description??"Unnamed failed package check");
        }
        internal static PackagePoseChecks Current(string label,int step)
        {
            var scope=Active.Value;
            if(scope==null) return null;
            if(scope._disposed||scope.Label!=label||scope.Step!=step)
                throw new InvalidOperationException("Pose evidence cannot borrow assertions from another package or heading.");
            return scope;
        }
        public void Dispose()
        {
            if(_disposed) return;
            if(!ReferenceEquals(Active.Value,this))
                throw new InvalidOperationException("Package evidence scopes must close in nesting order.");
            Active.Value=_parent;
            _disposed=true;
        }
    }
}
