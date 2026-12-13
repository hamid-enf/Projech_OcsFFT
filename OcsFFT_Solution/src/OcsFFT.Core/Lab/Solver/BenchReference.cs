using System;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Choose a voltage datum, not a conductive earth bond. The user
    /// graph is untouched; independent outputs are never merged or shunted.</summary>
    public static class BenchReference
    {
        public static CircuitGraph Prepare(CircuitGraph graph,DcPowerSupply supply,SignalGenerator generator,out string description)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            bool automatic=graph.Ground==null;
            NetId reference=automatic?default(NetId):graph.Ground.Id;
            description=reference.IsEmpty?"No connected instrument return or explicit reference":"Explicit circuit reference: "+reference;
            if(reference.IsEmpty&&supply!=null)
                foreach(var channel in supply.Channels) if(channel.Connected)
                {
                    var candidate=DcSupplyNetwork.Terminal(channel.Number,false);
                    if(graph.Net(candidate)==null) continue;
                    reference=candidate; description="Automatic 0 V datum: DC supply CH "+channel.Number+" negative (not an earth bond)"; break;
                }
            if(reference.IsEmpty&&generator!=null)
                foreach(var channel in generator.Channels) if(channel.Connected)
                {
                    var candidate=GeneratorNetwork.Terminal(channel.Number,false);
                    if(graph.Net(candidate)==null) continue;
                    reference=candidate; description="Automatic 0 V datum: generator CH "+channel.Number+" return (not an earth bond)"; break;
                }
            var result=new CircuitGraph();
            foreach(var net in graph.Nets) result.AddNet(net.Id,automatic?(!reference.IsEmpty&&net.Id==reference):net.IsGround);
            return result;
        }
    }
}
