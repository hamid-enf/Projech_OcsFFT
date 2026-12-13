using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Compiler-authored ownership, not a renderer guessing private
    /// primitive names. The zero-current readout is deliberately excluded.</summary>
    public sealed class PassiveTerminalBinding
    {
        public ComponentInstanceId Owner { get; }
        public NetId TerminalA { get; }
        public NetId TerminalB { get; }
        public IReadOnlyList<ComponentInstanceId> Primitives { get; }
        internal PassiveTerminalBinding(ComponentInstanceId owner,NetId a,NetId b,IEnumerable<ComponentInstanceId> primitives)
        {
            Owner=owner;
            TerminalA=a;
            TerminalB=b;
            var ids=new List<ComponentInstanceId>(primitives);
            if(ids.Count==0||new HashSet<ComponentInstanceId>(ids).Count!=ids.Count)
                throw new ArgumentException("A passive terminal binding requires unique physical primitives.");
            Primitives=Array.AsReadOnly(ids.ToArray());
        }
        public double? CurrentIntoA(IReadOnlyDictionary<ComponentInstanceId,TransientBranchState> states)
        {
            return SumAt(TerminalA,states);
        }
        public double? CurrentIntoB(IReadOnlyDictionary<ComponentInstanceId,TransientBranchState> states)
        {
            return SumAt(TerminalB,states);
        }
        public double? TerminalCurrentResidual(IReadOnlyDictionary<ComponentInstanceId,TransientBranchState> states)
        {
            var a=CurrentIntoA(states);
            var b=CurrentIntoB(states);
            if(!a.HasValue||!b.HasValue) return null;
            var residual=new TransientBalanceSum();
            residual.Add(a.Value);
            residual.Add(b.Value);
            return residual.Sum;
        }
        private double? SumAt(NetId terminal,IReadOnlyDictionary<ComponentInstanceId,TransientBranchState> states)
        {
            if(states==null) throw new ArgumentNullException(nameof(states));
            var sum=new TransientBalanceSum();
            int terminals=0;
            foreach(var id in Primitives)
            {
                if(!states.TryGetValue(id,out var state)) return null;
                bool a=state.TerminalA==terminal,b=state.TerminalB==terminal;
                if(!a&&!b) continue;
                if(!state.IsCurrentDetermined) return null;
                if(a) sum.Add(state.CurrentAtoBAmps);
                if(b) sum.Add(-state.CurrentAtoBAmps);
                terminals++;
            }
            return terminals==0?(double?)null:sum.Sum;
        }
    }
}
