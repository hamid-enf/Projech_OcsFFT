using System;
using System.Reflection;
using System.Net;
using System.Net.Sockets;
using Enf.OcsFFT.SyntheticPeer;
using System.Threading;
using Enf.OcsFFT.Core.Acquisition.V2;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.App.Controls;
static class Program
{
    static bool Exercise(byte width,bool tcp=false)
    {
        TcpListener listener=null;Thread peer=null;Exception peerError=null;long sent=0;
        if(tcp) {
            listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var local=listener;
            peer=new Thread(()=>{try {sent=SyntheticTcpPeer.ServeOne(local,20,null);}catch(Exception e){peerError=e;}});peer.IsBackground=true;peer.Start();
        }
        int port=tcp?((IPEndPoint)listener.LocalEndpoint).Port:0;
        var create=typeof(RawV2ScopeWindow).GetMethod("Create",BindingFlags.NonPublic|BindingFlags.Static);
        object state=create.Invoke(null,new object[]{tcp,tcp?IPAddress.Loopback:null,port,100000UL,width,null});
        var type=state.GetType();
        var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
        var reduced=(RawReducedStoreV2)type.GetField("Reduced").GetValue(state);
        var display=(RawReducedDisplayV2)type.GetField("Display").GetValue(state);
        var synth=(PacedSyntheticFrameSourceV2)type.GetField("Synthetic").GetValue(state);
        bool ready=SpinWait.SpinUntil(()=>reduced.ReducedFrames>=2,3000);FrameV2 f;
        bool built=ready && reduced.TryGetLatest(out f) && f.BytesPerSample==width && reduced.TryBuild(display,f.Sequence,f.Sequence,f.FirstSample,f.FirstSample+f.Count,800) && display.Count==800;
        bool rawOk=true;
        if(tcp && ready && reduced.TryGetLatest(out f)) {
            var windowRaw=new RawSampleWindowV2(acq.Store,acq.Descriptor,3,64);
            rawOk=windowRaw.TryRead(f.Sequence,f.Sequence,f.FirstSample,f.FirstSample+64);
            for(int ch=0;ch<2 && rawOk;ch++)for(int i=0;i<64;i++) {
                var plane=windowRaw.GetPlane(ch);short value=width==1?unchecked((sbyte)plane[i]):System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(plane.Slice(i*2,2));
                if(value!=SyntheticFrameSourceV2.ExpectedCode(f.FirstSample+(ulong)i,ch,width)){rawOk=false;break;}
            }
        }
        var window=new RawV2ScopeWindow();var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,state);
        ((System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_fftEnable",flags).GetValue(window)).IsChecked=true;
        var chart=(NativeScopeChart)typeof(RawV2ScopeWindow).GetField("_chart",flags).GetValue(window);
        typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool painted=SpinWait.SpinUntil(()=>Volatile.Read(ref chart.ApplyCalls)>0,3000) && chart.LastCount>0 && chart.LastDiv==(width==1?32.0:8192.0);
        bool renderFinished=SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
        var text=(System.Windows.Controls.TextBlock)typeof(RawV2ScopeWindow).GetField("_status",flags).GetValue(window);
        var fftChart=(NativeFftChart)typeof(RawV2ScopeWindow).GetField("_fftChart",flags).GetValue(window);
        bool fftVisible=text.Text.Contains("FFT CH0 peak") && fftChart.SetCalls>0 && fftChart.LastData.Length==513;
        var history=(System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_history",flags).GetValue(window);
        history.Text="86400000";typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool unavailable=SpinWait.SpinUntil(()=>text.Text.Contains("requested history no longer retained"),3000) && chart.ClearCalls>=2 && fftChart.LastData==null;
        bool historyDone=SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
        history.Text="bad";typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool invalid=text.Text.Contains("History offset must");
        typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,null);
        bool stopped=acq.StopAndDrain(3000);bool safe=stopped || acq.Abort(3000);acq.Dispose();reduced.Dispose();if(synth!=null)synth.Dispose();
        bool peerDone=true;if(tcp){peerDone=peer.Join(7000) && peerError==null && sent>0;listener.Stop();}
        return built && rawOk && painted && renderFinished && fftVisible && unavailable && historyDone && invalid && safe && peerDone && reduced.UnavailableGridSamples==0;
    }
    static int Main()
    {
        bool eight=Exercise(1),sixteen=Exercise(2),tcp8=Exercise(1,true),tcp16=Exercise(2,true);
        Console.WriteLine((eight&&sixteen?"PASS":"FAIL")+" actual scope composition int8/int16 synthetic → store → reducer → pixel output (fake WPF, no files)");
        Console.WriteLine((tcp8&&tcp16?"PASS":"FAIL")+" TCP synthetic EN2N peer → actual scope session → raw store and display (loopback, fake WPF)");
        return eight&&sixteen&&tcp8&&tcp16?0:1;
    }
}
