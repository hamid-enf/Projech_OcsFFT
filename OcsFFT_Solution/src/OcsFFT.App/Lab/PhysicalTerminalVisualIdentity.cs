using System;
using System.Runtime.CompilerServices;
using System.Windows.Media.Media3D;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>Preserves actual exposed pad/lead identity, not just its hidden tip sphere.</summary>
    internal static class PhysicalTerminalVisualIdentity
    {
        private sealed class Terminal
        {
            internal readonly string Pin;
            internal Terminal(string pin) { Pin=pin; }
        }
        private static readonly ConditionalWeakTable<Model3D,Terminal> Identities=new ConditionalWeakTable<Model3D,Terminal>();
        internal static void Bind(Model3D model,string pin)
        {
            if(model==null||string.IsNullOrWhiteSpace(pin)) throw new ArgumentException("Actual terminal mesh and name required.");
            Identities.Add(model,new Terminal(pin));
        }
        internal static string Pin(Model3D model)
            =>Identities.TryGetValue(model,out var terminal)?terminal.Pin:null;
    }
}
