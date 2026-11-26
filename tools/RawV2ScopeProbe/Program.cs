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
    static bool Exercise(byte width,bool tcp=false,int channels=2)
    {
        TcpListener listener=null;Thread peer=null;Exception peerError=null;long sent=0;
        if(tcp) {
            listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var local=listener;
            peer=new Thread(()=>{try {sent=SyntheticTcpPeer.ServeOne(local,20,null);}catch(Exception e){peerError=e;}});peer.IsBackground=true;peer.Start();
        }
        int port=tcp?((IPEndPoint)listener.LocalEndpoint).Port:0;
        var create=typeof(RawV2ScopeWindow).GetMethod("Create",BindingFlags.NonPublic|BindingFlags.Static);
        object state=create.Invoke(null,new object[]{tcp,tcp?IPAddress.Loopback:null,port,100000UL,width,channels,null,false,false,null,false});
        var type=state.GetType();
        var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
        var reduced=(RawReducedStoreV2)type.GetField("Reduced").GetValue(state);
        var display=(RawReducedDisplayV2)type.GetField("Display").GetValue(state);
        var synth=(PacedPeriodicFrameSourceV2)type.GetField("Synthetic").GetValue(state);
        var reducerWorker=(RawDetachedConsumerV2)type.GetField("ReducerWorker").GetValue(state);
        bool ready=reducerWorker.UsesOwnedBufferTransfer && SpinWait.SpinUntil(()=>reduced.ReducedFrames>=2,3000);FrameV2 f;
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
        if(!tcp && channels==3 && ready && reduced.TryGetLatest(out f)) {
            var raw3=new RawSampleWindowV2(acq.Store,acq.Descriptor,7,64);
            rawOk=raw3.TryRead(f.Sequence,f.Sequence,f.FirstSample,f.FirstSample+64);
            for(int ch=0;ch<3 && rawOk;ch++)for(int i=0;i<64;i++) {
                var plane=raw3.GetPlane(ch);short code=width==1?unchecked((sbyte)plane[i]):System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(plane.Slice(i*2,2));
                if(code!=PacedPeriodicFrameSourceV2.ExpectedCode(f.FirstSample+(ulong)i,ch,width)){rawOk=false;break;}
            }
        }
        var window=new RawV2ScopeWindow();var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,state);
        ((System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_fftEnable",flags).GetValue(window)).IsChecked=true;
        ((System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_cycleEnable",flags).GetValue(window)).IsChecked=true;
        var chart=(NativeScopeChart)typeof(RawV2ScopeWindow).GetField("_chart",flags).GetValue(window);
        typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool painted=SpinWait.SpinUntil(()=>Volatile.Read(ref chart.ApplyCalls)>0,3000) && chart.LastCount>0 && chart.LastDiv==(width==1?32.0:8192.0) && chart.LastChannels==channels;
        bool renderFinished=SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
        bool thirdVisible=chart.Ch2Visible==(channels==3);
        var text=(System.Windows.Controls.TextBlock)typeof(RawV2ScopeWindow).GetField("_status",flags).GetValue(window);
        var fftChart=(NativeFftChart)typeof(RawV2ScopeWindow).GetField("_fftChart",flags).GetValue(window);
        bool fftVisible=text.Text.Contains("FFT CH0 peak") && text.Text.Contains("CH0 zero-cross") && fftChart.SetCalls>0 && fftChart.LastData.Length==513;
        typeof(RawV2ScopeWindow).GetMethod("OnCopyReducerRanges",flags).Invoke(window,new object[]{null,new System.Windows.RoutedEventArgs()});
        string copied=System.Windows.Clipboard.LastText;
        bool observability=text.Text.Contains("reducer grid conserved yes") && text.Text.Contains("unavailable ranges") && copied!=null && copied.Contains("older journal records overwritten:") && copied.Contains("Source tail unknown");
        bool recorderStatus=true;
        if(!tcp)
        {
            using(var memory=new System.IO.MemoryStream()) using(var rec=new RawRecorderV2(memory,acq.Descriptor,2))
            {
                var sourceForRecord=new SyntheticFrameSourceV2(1,0,0,4,4,channels==3?7u:3u,width,100000,1);FrameV2 rf;ReadOnlyMemory<byte> rp;
                bool sample=sourceForRecord.ReadNext(out rf,out rp);if(sample)rec.Consume(rf,default(FrameContinuityResult),0,0,rp.Span);
                typeof(RawV2ScopeWindow).GetNestedType("Session",BindingFlags.NonPublic).GetField("Recorder").SetValue(state,rec);
                typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
                recorderStatus=sample && SpinWait.SpinUntil(()=>text.Text.Contains("recorder observed grid conserved yes") && text.Text.Contains("recorder enqueued owned/copied frames") && text.Text.Contains("not disk durability"),3000) &&
                    SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
                typeof(RawV2ScopeWindow).GetNestedType("Session",BindingFlags.NonPublic).GetField("Recorder").SetValue(state,null);rec.Finish();
            }
        }
        var phase=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_phaseEnable",flags).GetValue(window);
        var cursors=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_cursorEnable",flags).GetValue(window);
        phase.IsChecked=true;cursors.IsChecked=true;
        var math=(System.Windows.Controls.ComboBox)typeof(RawV2ScopeWindow).GetField("_math",flags).GetValue(window);math.SelectedIndex=1;
        ((System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_cursorA",flags).GetValue(window)).Text="900";
        ((System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_cursorB",flags).GetValue(window)).Text="950";
        typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool extras=SpinWait.SpinUntil(()=>text.Text.Contains("numeric cursors G") && text.Text.Contains("zero-edge phase") && text.Text.Contains("math CH0+CH1") && chart.MathCalls>0 && chart.MathVisible,3000) &&
            SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
        phase.IsChecked=false;cursors.IsChecked=false;
        math.SelectedIndex=2;int mathBefore=chart.MathCalls;
        typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool mathMinus=SpinWait.SpinUntil(()=>chart.MathCalls>mathBefore && text.Text.Contains("math CH0-CH1"),3000) &&
            SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
        cursors.IsChecked=true;
        ((System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_cursorA",flags).GetValue(window)).Text="990";
        typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool invalidCursor=text.Text.Contains("Numeric cursor positions must be ordered") && !chart.MathVisible && !chart.Ch2Visible;
        cursors.IsChecked=false;
        var xy=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_xyEnable",flags).GetValue(window);
        xy.IsChecked=true;typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool xyDrawn=SpinWait.SpinUntil(()=>Volatile.Read(ref chart.XyCalls)>0,3000) &&
            SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000) && text.Text.Contains("XY CH0/CH1") && text.Text.Contains("math hidden in XY mode") && !chart.MathVisible && !chart.Ch2Visible;
        xy.IsChecked=false;math.SelectedIndex=0;
        var history=(System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_history",flags).GetValue(window);
        var span=(System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_span",flags).GetValue(window);
        bool triggerOk=true;
        if(!tcp)
        {
            bool enough=SpinWait.SpinUntil(()=>{FrameV2 latest;return reduced.TryGetLatest(out latest) && latest.FirstSample>=20000;},5000);
            var trigger=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_triggerEnable",flags).GetValue(window);
            trigger.IsChecked=true;span.Text="50";int oldCalls=chart.ApplyCalls;
            typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
            bool placed=SpinWait.SpinUntil(()=>Volatile.Read(ref chart.ApplyCalls)>oldCalls && text.Text.Contains("software trigger CH0 rising level 0 ±0 codes, G"),3000) &&
                SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
            ulong edge=chart.LastAnchor+(ulong)chart.LastSpan/2;
            bool isEdge=chart.TriggerVisible && Math.Abs(chart.TriggerTime-(edge-chart.LastAnchor)/100000.0)<1e-15 && chart.TriggerLabel=="T CH0 ↑" && edge>0 && PacedPeriodicFrameSourceV2.ExpectedCode(edge-1,0,width)<0 && PacedPeriodicFrameSourceV2.ExpectedCode(edge,0,width)>=0;
            var trigCh=(System.Windows.Controls.ComboBox)typeof(RawV2ScopeWindow).GetField("_triggerChannel",flags).GetValue(window);
            var trigDir=(System.Windows.Controls.ComboBox)typeof(RawV2ScopeWindow).GetField("_triggerDirection",flags).GetValue(window);
            var trigSearch=(System.Windows.Controls.ComboBox)typeof(RawV2ScopeWindow).GetField("_triggerSearch",flags).GetValue(window);
            var trigLevel=(System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_triggerLevel",flags).GetValue(window);
            var trigHyst=(System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_triggerHysteresis",flags).GetValue(window);
            var trigPos=(System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_triggerPosition",flags).GetValue(window);
            int channel=channels==3?2:1;trigCh.SelectedIndex=channel;trigDir.SelectedIndex=1;trigSearch.SelectedIndex=1;
            trigHyst.Text=width==1?"10":"2000";trigPos.Text="70";span.Text="100";oldCalls=chart.ApplyCalls;
            typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
            bool configured=SpinWait.SpinUntil(()=>Volatile.Read(ref chart.ApplyCalls)>oldCalls && text.Text.Contains("software trigger CH"+channel+" falling level 0") && text.Text.Contains("at 70% (search 4096 samples"),3000) &&
                SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
            ulong falling=chart.LastAnchor+(ulong)chart.LastSpan*70/100;
            configured &= chart.TriggerVisible && chart.TriggerLabel=="T CH"+channel+" ↓" && Math.Abs(chart.TriggerTime-(falling-chart.LastAnchor)/100000.0)<1e-15 && falling>0 && PacedPeriodicFrameSourceV2.ExpectedCode(falling-1,channel,width)>0 && PacedPeriodicFrameSourceV2.ExpectedCode(falling,channel,width)<=0;
            object metadataGate=typeof(RawReducedStoreV2).GetField("_gate",flags).GetValue(reduced);
            System.Threading.Monitor.Enter(metadataGate);
            try {
                typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
                trigLevel.Text="1";
            }
            finally {System.Threading.Monitor.Exit(metadataGate);}
            bool staleRejected=SpinWait.SpinUntil(()=>text.Text.Contains("Trigger settings changed") && !(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000) && !chart.TriggerVisible;
            trigLevel.Text=width==1?"127":"32767";trigHyst.Text="1";int invalidClears=chart.ClearCalls;
            typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
            bool rejected=text.Text.Contains("Invalid software trigger") && chart.ClearCalls>invalidClears && !chart.TriggerVisible;
            trigLevel.Text="0";trigHyst.Text="0";trigPos.Text="50";trigCh.SelectedIndex=0;trigDir.SelectedIndex=0;trigSearch.SelectedIndex=0;
            span.Text="10";int clears=chart.ClearCalls;
            typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
            bool closed=SpinWait.SpinUntil(()=>text.Text.Contains("trigger unavailable") && chart.ClearCalls>clears,3000) &&
                SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
            trigger.IsChecked=false;triggerOk=enough && placed && isEdge && configured && staleRejected && rejected && closed && !chart.TriggerVisible;
            if(!triggerOk)Console.WriteLine("trigger debug width="+width+" enough="+enough+" placed="+placed+" edge="+isEdge+" configured="+configured+" stale="+staleRejected+" rejected="+rejected+" closed="+closed+" visible="+chart.TriggerVisible+" time="+chart.TriggerTime+" label="+chart.TriggerLabel+" status="+text.Text);
        }
        span.Text="10";int beforeCalls=chart.ApplyCalls;
        typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool zoomed=SpinWait.SpinUntil(()=>Volatile.Read(ref chart.ApplyCalls)>beforeCalls,3000) &&
            SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000) && chart.LastSpan<=1000 && chart.Ch2Visible==(channels==3);
        history.Text="86400000";typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool unavailable=SpinWait.SpinUntil(()=>text.Text.Contains("requested history no longer retained"),3000) && chart.ClearCalls>=2 && fftChart.LastData==null;
        bool historyDone=SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
        history.Text="bad";typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
        bool invalid=text.Text.Contains("History offset must");
        typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,null);
        bool stopped=acq.StopAndDrain(3000);bool safe=stopped || acq.Abort(3000);acq.Dispose();reduced.Dispose();if(synth!=null)synth.Dispose();
        bool peerDone=true;if(tcp){peerDone=peer.Join(7000) && peerError==null && sent>0;listener.Stop();}
        return built && rawOk && painted && renderFinished && thirdVisible && fftVisible && observability && recorderStatus && extras && mathMinus && invalidCursor && triggerOk && xyDrawn && zoomed && unavailable && historyDone && invalid && safe && peerDone && reduced.UnavailableGridSamples==0;
    }
    static bool ExerciseLoad(ulong target,int channels=2)
    {
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var create=typeof(RawV2ScopeWindow).GetMethod("Create",BindingFlags.NonPublic|BindingFlags.Static);
        object state=create.Invoke(null,new object[]{false,null,0,target,(byte)1,channels,null,false,false,null,false});var type=state.GetType();
        var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
        var reduced=(RawReducedStoreV2)type.GetField("Reduced").GetValue(state);
        var source=(PacedPeriodicFrameSourceV2)type.GetField("Synthetic").GetValue(state);
        var worker=(RawDetachedConsumerV2)type.GetField("ReducerWorker").GetValue(state);
        var window=new RawV2ScopeWindow();typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,state);
        var chart=(NativeScopeChart)typeof(RawV2ScopeWindow).GetField("_chart",flags).GetValue(window);
        var tick=typeof(RawV2ScopeWindow).GetMethod("OnTick",flags);
        bool ready=SpinWait.SpinUntil(()=>reduced.ReducedFrames>1,3000);Thread.Sleep(1000);
        RawLedgerSnapshotV2 before,after;bool snap=acq.LiveLedger.TryRead(out before);var watch=System.Diagnostics.Stopwatch.StartNew();
        ulong maxLag=0;int lagSamples=0;
        long measureMilliseconds=channels==3?10000:3000;
        while(watch.ElapsedMilliseconds<measureMilliseconds)
        {
            tick.Invoke(window,new object[]{null,EventArgs.Empty});Thread.Sleep(100);
            RawLedgerSnapshotV2 now;
            if(Volatile.Read(ref chart.ApplyCalls)>0 && chart.LastSpan>0 && acq.LiveLedger.TryRead(out now)) {
                ulong end=chart.LastAnchor+(ulong)chart.LastSpan;
                if(now.Next>=end) {ulong lag=now.Next-end;if(lag>maxLag)maxLag=lag;lagSamples++;}
            }
        }
        double seconds=watch.Elapsed.TotalSeconds;snap=acq.LiveLedger.TryRead(out after)&&snap;
        bool rendered=SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000) && chart.ApplyCalls>0 && chart.LastChannels==channels;
        var status=(System.Windows.Controls.TextBlock)typeof(RawV2ScopeWindow).GetField("_status",flags).GetValue(window);
        bool metrics=status.Text.Contains("measured ingest") && status.Text.Contains("WPF plot") && status.Text.Contains("synthetic pacing debt") && status.Text.Contains("reducer lag") &&
            status.Text.Contains("raw handoff→plot callback end mean/max unavailable (0 callbacks") && status.Text.Contains("not GPU presentation") && status.Text.Contains("PYRAMID_MICRO") && status.Text.Contains("end_to_end=unverified") && status.Text.Contains("Runtime:") && status.Text.Contains("logical processors:") && status.Text.Contains("CPU identifier:") && status.Text.Contains("reducer grid conserved yes") && status.Text.Contains("unavailable ranges") && status.Text.Contains("owned buffer exchange") && (channels==2 || status.Text.Contains("CH2 mean")) && (target<10000000000UL || status.Text.Contains("requested window capped"));
        foreach(string line in status.Text.Split('\n'))if(line.StartsWith("PYRAMID_MICRO",StringComparison.Ordinal))Console.WriteLine(line);
        double debt=source.PaceDebtSamples;
        typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,null);
        bool stopped=acq.StopAndDrain(5000),safe=stopped || acq.Abort(5000);acq.Dispose();reduced.Dispose();source.Dispose();
        double msps=snap?(after.Data-before.Data)/seconds/1000000.0:0;
        Console.WriteLine("LOAD channels="+channels+" target="+target+" samples/s/ch; window="+seconds.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" s; measured="+msps.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" MS/s/ch; unavailable="+reduced.UnavailableGridSamples+"; pacing debt="+debt.ToString("F0",System.Globalization.CultureInfo.InvariantCulture)+" samples; fake-WPF handoffs="+chart.ApplyCalls+
            "; max ingest-to-fake-chart grid lag proxy="+(1000.0*maxLag/target).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" ms ("+lagSamples+" observations); actual WPF render UNMEASURED");
        return ready && snap && after.GridConserved && rendered && metrics && lagSamples>0 && safe && acq.Failure==null && worker.Failure==null;
    }
    static bool ReplayRealFile(byte width,bool seek=false)
    {
        string path=System.IO.Path.GetTempFileName();object state=null;
        try
        {
            var request=new FrameRequestV2(7,width,8192,100000,1);var descriptor=new FrameSessionDescriptorV2(request,1,0,0,0);
            using(var output=new System.IO.FileStream(path,System.IO.FileMode.Truncate,System.IO.FileAccess.Write))
            using(var recorder=new RawRecorderV2(output,descriptor,8))
            {
                var source=new SyntheticFrameSourceV2(1,0,0,2048,512,7,width,100000,1);
                FrameV2 f;ReadOnlyMemory<byte> payload;ulong next=0;
                while(source.ReadNext(out f,out payload)){recorder.Consume(f,default(FrameContinuityResult),next,0,payload.Span);next+=f.Count;}
                recorder.Finish();
            }
            byte[] original=System.IO.File.ReadAllBytes(path);
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;
            var scan=new RawRecordingScanProgressV2();
            var mt=typeof(RawV2ScopeWindow).GetNestedType("MonitorSettings",BindingFlags.NonPublic);var config=Activator.CreateInstance(mt);
            mt.GetField("Channel").SetValue(config,2);mt.GetField("Direction").SetValue(config,RawTriggerDirectionV2.Rising);
            state=typeof(RawV2ScopeWindow).GetMethod("CreateReplay",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{path,true,seek?(ulong?)777:null,CancellationToken.None,scan,config,true});
            var type=state.GetType();var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
            var playback=(RawRecordingPlaybackV2)type.GetField("Playback").GetValue(state);
            var reduced=(RawReducedStoreV2)type.GetField("Reduced").GetValue(state);
            bool ended=SpinWait.SpinUntil(()=>acq.State!=RawSessionStateV2.Running,3000);
            var monitor=(RawStreamingTriggerV2)type.GetField("TriggerMonitor").GetValue(state);
            var monitorWorker=(RawDetachedConsumerV2)type.GetField("TriggerMonitorWorker").GetValue(state);
            var liveFft=(RawStreamingFftV2)type.GetField("LiveFft").GetValue(state);
            var fftWorker=(RawDetachedConsumerV2)type.GetField("LiveFftWorker").GetValue(state);
            var bins=new double[513];RawStreamingFftSnapshotV2 fs=default(RawStreamingFftSnapshotV2);
            bool monitored=SpinWait.SpinUntil(()=>monitor.GetSnapshot().Observed==(seek?1536UL:2048UL) && liveFft.TryCopy(bins,out fs) && fs.LastEnd==2048,3000) && monitorWorker.Failure==null && monitor.GetSnapshot().Unavailable==0 &&
                fftWorker.Failure==null && fs.Ready && fs.First>= (seek?512UL:0UL) && fs.End<=2048 && fs.GridConserved;
            var shadow=(RawShadowVerifierV2)type.GetField("Shadow").GetValue(state);
            bool checkedRaw=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Matched>0,5000) && shadow.GetSnapshot().Mismatched==0;
            var window=new RawV2ScopeWindow();typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,state);
            var chart=(NativeScopeChart)typeof(RawV2ScopeWindow).GetField("_chart",flags).GetValue(window);
            ((System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_fftEnable",flags).GetValue(window)).IsChecked=true;
            typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
            var text=(System.Windows.Controls.TextBlock)typeof(RawV2ScopeWindow).GetField("_status",flags).GetValue(window);
            var fftChart=(NativeFftChart)typeof(RawV2ScopeWindow).GetField("_fftChart",flags).GetValue(window);
            bool painted=SpinWait.SpinUntil(()=>Volatile.Read(ref chart.ApplyCalls)>0 && fftChart.SetCalls>0 && fftChart.LastData!=null && fftChart.LastData.Length==513 && text.Text.Contains("ENFRAW3 read-only replay") && text.Text.Contains("file footer read") && text.Text.Contains("sampled raw/reducer checks matched/mismatch/unavailable") && text.Text.Contains("independent stream monitor CH2 Rising") && text.Text.Contains("independent live FFT CH0 (not view/freeze)") && text.Text.Contains("observed grid conserved yes") && (!seek || text.Text.Contains("linear start requested G 777, frame [512, 1024) seq 1")),3000);
            bool tickDone=SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(window),3000);
            var snapshot=playback.GetSnapshot();
            var raw=new RawSampleWindowV2(acq.Store,acq.Descriptor,7,64);
            ulong first=seek?512UL:0UL,firstSeq=seek?1UL:0UL;
            bool codes=raw.TryRead(firstSeq,3,first,first+64);
            for(int ch=0;ch<3 && codes;ch++)for(int i=0;i<64;i++)
            {
                var plane=raw.GetPlane(ch);short code=width==1?unchecked((sbyte)plane[i]):System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(plane.Slice(i*2,2));
                if(code!=SyntheticFrameSourceV2.ExpectedCode(first+(ulong)i,ch,width)){codes=false;break;}
            }
            bool valid=ended && acq.State==RawSessionStateV2.SourceEnded && acq.Failure==null && reduced.UnavailableGridSamples==0 && snapshot.FooterRead && snapshot.Unavailable==0 && chart.LastChannels==3 && codes &&
                acq.Descriptor.FirstSample==first && acq.Descriptor.FirstSequence==firstSeq && acq.Ledger.DataSamples==(seek?1536UL:2048UL) && acq.Ledger.ImplicitGapSamples==0 &&
                (!seek || (playback.SeekInfo.HasValue && playback.SeekInfo.Value.RequestedG==777 && playback.SeekInfo.Value.EarlierFrames==1 && scan.GetSnapshot().HasFrame && scan.GetSnapshot().Frames==2 && scan.GetSnapshot().LastEnd==1024));
            var stop=(System.Threading.Tasks.Task)typeof(RawV2ScopeWindow).GetMethod("StopAndMaybeClose",flags).Invoke(window,null);
            bool stopped=stop.Wait(5000) && typeof(RawV2ScopeWindow).GetField("_session",flags).GetValue(window)==null;
            if(stopped)state=null;byte[] after=System.IO.File.ReadAllBytes(path);
            return ended && monitored && checkedRaw && painted && tickDone && valid && stopped && original.AsSpan().SequenceEqual(after);
        }
        finally
        {
            if(state!=null)
            {
                var type=state.GetType();var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
                var shadow=(RawShadowVerifierV2)type.GetField("Shadow").GetValue(state);if(shadow!=null)shadow.Dispose();
                if(acq.Abort(5000))
                {
                    acq.Dispose();((RawReducedStoreV2)type.GetField("Reduced").GetValue(state)).Dispose();
                    ((RawRecordingPlaybackV2)type.GetField("Playback").GetValue(state)).Dispose();
                    ((System.IO.FileStream)type.GetField("ReplayFile").GetValue(state)).Dispose();
                }
            }
            System.IO.File.Delete(path);
        }
    }
    static bool ProtectedRecordingFile()
    {
        string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"scope-protected-"+Guid.NewGuid().ToString("N")+".enfraw3");
        object state=null;
        try {
            var create=typeof(RawV2ScopeWindow).GetMethod("Create",BindingFlags.NonPublic|BindingFlags.Static);
            state=create.Invoke(null,new object[]{false,null,0,100000UL,(byte)2,3,path,true,true,null,false});
            var type=state.GetType();var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
            var rec=(RawRecorderV2)type.GetField("Recorder").GetValue(state);
            bool ready=SpinWait.SpinUntil(()=>rec.GetSnapshot().WrittenFrames>=3,5000);
            var shadow=(RawShadowVerifierV2)type.GetField("Shadow").GetValue(state);
            bool checkedRaw=SpinWait.SpinUntil(()=>shadow.GetSnapshot().Matched>0,5000) && shadow.GetSnapshot().Mismatched==0;
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;var window=new RawV2ScopeWindow();
            typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,state);
            typeof(RawV2ScopeWindow).GetMethod("OnTick",flags).Invoke(window,new object[]{null,EventArgs.Empty});
            var text=(System.Windows.Controls.TextBlock)typeof(RawV2ScopeWindow).GetField("_status",flags).GetValue(window);
            bool telemetry=SpinWait.SpinUntil(()=>text.Text.Contains("protected host retention; source may lose upstream") && text.Text.Contains("queue waits") && text.Text.Contains("retention retries") && text.Text.Contains("sampled raw/reducer checks matched/mismatch/unavailable") && text.Text.Contains("not full-run integrity"),5000);
            var stop=(System.Threading.Tasks.Task)typeof(RawV2ScopeWindow).GetMethod("StopAndMaybeClose",flags).Invoke(window,null);
            bool done=stop.Wait(10000) && typeof(RawV2ScopeWindow).GetField("_session",flags).GetValue(window)==null;
            state=null;
            using(var input=System.IO.File.OpenRead(path)) {
                var reader=new RawRecordingReaderV2(input,1048576+FrameV2.HeaderSize);FrameV2 f;ReadOnlyMemory<byte> p;RawRecordingMissingV2 m;int frames=0;bool valid=true;
                while(reader.ReadNext(out f,out p,out m)) {valid &= f.Sequence==(ulong)frames && m.Start==m.End && f.BytesPerSample==2 && f.ChannelMask==7;frames++;}
                return ready && checkedRaw && telemetry && done && valid && frames>=3 && reader.Ended && reader.Tail.Start==reader.Tail.End;
            }
        }
        finally {
            if(state!=null) {
                var type=state.GetType();var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
                var shadow=(RawShadowVerifierV2)type.GetField("Shadow").GetValue(state);if(shadow!=null)shadow.Dispose();
                if(acq.Abort(5000)) {try {acq.Dispose();}catch(System.IO.IOException){} ((RawReducedStoreV2)type.GetField("Reduced").GetValue(state)).Dispose();((PacedPeriodicFrameSourceV2)type.GetField("Synthetic").GetValue(state)).Dispose();((System.IO.FileStream)type.GetField("File").GetValue(state)).Dispose();}
            }
            System.IO.File.Delete(path);
        }
    }
    static bool ViewControls()
    {
        string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"scope-view-"+Guid.NewGuid().ToString("N")+".enfraw3");
        object state=null;
        try {
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;
            state=typeof(RawV2ScopeWindow).GetMethod("Create",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{false,null,0,100000UL,(byte)1,3,path,false,false,null,false});
            var type=state.GetType();var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
            var reduced=(RawReducedStoreV2)type.GetField("Reduced").GetValue(state);var rec=(RawRecorderV2)type.GetField("Recorder").GetValue(state);
            bool ready=SpinWait.SpinUntil(()=>reduced.ReducedFrames>=6,5000);
            var win=new RawV2ScopeWindow();typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(win,state);
            var chart=(NativeScopeChart)typeof(RawV2ScopeWindow).GetField("_chart",flags).GetValue(win);
            var status=(System.Windows.Controls.TextBlock)typeof(RawV2ScopeWindow).GetField("_status",flags).GetValue(win);
            var span=(System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_span",flags).GetValue(win);
            var unit=(System.Windows.Controls.ComboBox)typeof(RawV2ScopeWindow).GetField("_spanUnit",flags).GetValue(win);
            var freeze=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_freeze",flags).GetValue(win);
            var scales=(System.Windows.Controls.TextBox[])typeof(RawV2ScopeWindow).GetField("_channelScale",flags).GetValue(win);
            var pos=(System.Windows.Controls.TextBox[])typeof(RawV2ScopeWindow).GetField("_channelPosition",flags).GetValue(win);
            var visible=(System.Windows.Controls.CheckBox[])typeof(RawV2ScopeWindow).GetField("_channelVisible",flags).GetValue(win);
            var xy=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_xyEnable",flags).GetValue(win);
            var tick=typeof(RawV2ScopeWindow).GetMethod("OnTick",flags);
            Func<bool> render=()=>{tick.Invoke(win,new object[]{null,EventArgs.Empty});return SpinWait.SpinUntil(()=>!(bool)typeof(RawV2ScopeWindow).GetField("_rendering",flags).GetValue(win),3000);};
            unit.SelectedIndex=2;span.Text="100000";bool shortWindow=render() && chart.LastSpan==10 && chart.LastCount==10;
            span.Text="1";bool rounded=render() && chart.LastSpan==1 && status.Text.Contains("window rounded to one sample");
            unit.SelectedIndex=0;span.Text="50";
            scales[0].Text="2";scales[1].Text="0.5";scales[2].Text="4";
            pos[0].Text="1.5";pos[1].Text="-2";pos[2].Text="0.25";visible[0].IsChecked=false;visible[2].IsChecked=false;
            freeze.IsChecked=true;bool captured=render() && chart.LastSpan==5000 && !chart.Ch0Visible && chart.Ch1Visible && !chart.Ch2Visible &&
                chart.LastDivs[0]==64 && chart.LastDivs[1]==16 && chart.LastDivs[2]==128 && chart.LastPositions[0]==-96 && chart.LastPositions[1]==32 && chart.LastPositions[2]==-32 && status.Text.Contains("FROZEN VIEW");
            ulong anchor=chart.LastAnchor;long frames=reduced.ReducedFrames;ulong written=rec.WrittenFrames;
            bool progressed=SpinWait.SpinUntil(()=>reduced.ReducedFrames>=frames+3 && rec.WrittenFrames>written,3000);
            bool stable=render() && chart.LastAnchor==anchor && chart.LastSpan==5000 && status.Text.Contains("FROZEN VIEW");
            xy.IsChecked=true;bool xyOk=render() && chart.LastXyX!=null && chart.Ch0Visible && !chart.Ch1Visible && !chart.Ch2Visible;
            ulong xyStart=anchor+5000-1024;
            xyOk &= chart.LastXyX[0]==PacedPeriodicFrameSourceV2.ExpectedCode(xyStart,0,1)/64.0+1.5 && chart.LastXyY[0]==PacedPeriodicFrameSourceV2.ExpectedCode(xyStart,1,1)/16.0-2;
            xy.IsChecked=false;
            scales[1].Text="NaN";bool invalid=render() && status.Text.Contains("Channel scale must");scales[1].Text="0.5";
            bool expired=SpinWait.SpinUntil(()=>{FrameV2 f;ulong seq,first,end;return reduced.TryGetLatestWindow(int.MaxValue,out f,out seq,out first,out end) && first>anchor;},4000);
            bool refuses=render() && status.Text.Contains("frozen history expired");
            freeze.IsChecked=false;bool live=render() && chart.LastAnchor>anchor && status.Text.Contains("live view");
            freeze.IsChecked=true;bool refrozen=render() && chart.LastAnchor>anchor && status.Text.Contains("FROZEN VIEW");
            var stop=(System.Threading.Tasks.Task)typeof(RawV2ScopeWindow).GetMethod("StopAndMaybeClose",flags).Invoke(win,null);
            bool stopped=stop.Wait(10000) && typeof(RawV2ScopeWindow).GetField("_session",flags).GetValue(win)==null;
            if(stopped)state=null;
            return ready && shortWindow && rounded && captured && progressed && stable && xyOk && invalid && expired && refuses && live && refrozen && stopped;
        }
        finally {
            if(state!=null) {
                var type=state.GetType();var acq=(RawAcquisitionSessionV2)type.GetField("Acquisition").GetValue(state);
                if(acq.Abort(5000)) {try {acq.Dispose();}catch(System.IO.IOException){} ((RawReducedStoreV2)type.GetField("Reduced").GetValue(state)).Dispose();((PacedPeriodicFrameSourceV2)type.GetField("Synthetic").GetValue(state)).Dispose();((System.IO.FileStream)type.GetField("File").GetValue(state)).Dispose();}
            }
            System.IO.File.Delete(path);
        }
    }
    static bool CancelOpenScan()
    {
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;var window=new RawV2ScopeWindow();
        var connecting=typeof(RawV2ScopeWindow).GetField("_connecting",flags);var tokenField=typeof(RawV2ScopeWindow).GetField("_scanCancellation",flags);
        var status=(System.Windows.Controls.TextBlock)typeof(RawV2ScopeWindow).GetField("_status",flags).GetValue(window);
        using(var cts=new CancellationTokenSource()) {
            connecting.SetValue(window,true);tokenField.SetValue(window,cts);
            typeof(RawV2ScopeWindow).GetMethod("OnStop",flags).Invoke(window,new object[]{null,new System.Windows.RoutedEventArgs()});
            if(!cts.IsCancellationRequested || !status.Text.Contains("Cancelling replay scan"))return false;
        }
        using(var cts=new CancellationTokenSource()) {
            tokenField.SetValue(window,cts);var e=new System.ComponentModel.CancelEventArgs();
            typeof(RawV2ScopeWindow).GetMethod("OnClosing",flags).Invoke(window,new object[]{null,e});
            return e.Cancel && cts.IsCancellationRequested && (bool)typeof(RawV2ScopeWindow).GetField("_closeRequested",flags).GetValue(window);
        }
    }
    static bool StreamMonitorStart()
    {
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;var win=new RawV2ScopeWindow();var t=typeof(RawV2ScopeWindow);
        var enabled=(System.Windows.Controls.CheckBox)t.GetField("_triggerMonitorEnable",flags).GetValue(win);
        var liveEnabled=(System.Windows.Controls.CheckBox)t.GetField("_liveFftEnable",flags).GetValue(win);
        var fftEnabled=(System.Windows.Controls.CheckBox)t.GetField("_fftEnable",flags).GetValue(win);
        var freeze=(System.Windows.Controls.CheckBox)t.GetField("_freeze",flags).GetValue(win);
        var hold=(System.Windows.Controls.TextBox)t.GetField("_monitorHoldoff",flags).GetValue(win);
        var rate=(System.Windows.Controls.TextBox)t.GetField("_rate",flags).GetValue(win);
        var level=(System.Windows.Controls.TextBox)t.GetField("_triggerLevel",flags).GetValue(win);
        var hysteresis=(System.Windows.Controls.TextBox)t.GetField("_triggerHysteresis",flags).GetValue(win);
        var channel=(System.Windows.Controls.ComboBox)t.GetField("_triggerChannel",flags).GetValue(win);
        var direction=(System.Windows.Controls.ComboBox)t.GetField("_triggerDirection",flags).GetValue(win);
        var status=(System.Windows.Controls.TextBlock)t.GetField("_status",flags).GetValue(win);
        enabled.IsChecked=true;liveEnabled.IsChecked=true;fftEnabled.IsChecked=true;hold.Text="-1";t.GetMethod("OnStart",flags).Invoke(win,new object[]{null,new System.Windows.RoutedEventArgs()});
        bool invalid=status.Text.Contains("Invalid stream monitor") && t.GetField("_session",flags).GetValue(win)==null;
        hold.Text="40";rate.Text="100000";level.Text="17";hysteresis.Text="2";channel.SelectedIndex=1;direction.SelectedIndex=1;
        t.GetMethod("OnStart",flags).Invoke(win,new object[]{null,new System.Windows.RoutedEventArgs()});
        bool started=SpinWait.SpinUntil(()=>t.GetField("_session",flags).GetValue(win)!=null && !(bool)t.GetField("_connecting",flags).GetValue(win),15000);
        if(!started)return false;
        object state=t.GetField("_session",flags).GetValue(win);var st=state.GetType();
        var monitor=(RawStreamingTriggerV2)st.GetField("TriggerMonitor").GetValue(state);
        var worker=(RawDetachedConsumerV2)st.GetField("TriggerMonitorWorker").GetValue(state);
        var liveFft=(RawStreamingFftV2)st.GetField("LiveFft").GetValue(state);
        var fftWorker=(RawDetachedConsumerV2)st.GetField("LiveFftWorker").GetValue(state);
        var bins=new double[513];RawStreamingFftSnapshotV2 fs=default(RawStreamingFftSnapshotV2);
        bool frozen=!enabled.IsEnabled && !hold.IsEnabled && !liveEnabled.IsEnabled;
        bool seen=SpinWait.SpinUntil(()=>monitor.GetSnapshot().Events>0 && liveFft.TryCopy(bins,out fs) && fs.Ready,4000);
        freeze.IsChecked=true;
        level.Text="-50";channel.SelectedIndex=0;direction.SelectedIndex=0;
        t.GetMethod("OnTick",flags).Invoke(win,new object[]{null,EventArgs.Empty});
        var chart=(NativeFftChart)t.GetField("_fftChart",flags).GetValue(win);
        bool shown=SpinWait.SpinUntil(()=>status.Text.Contains("independent stream monitor CH1 Falling level 17 ±2 holdoff 40") && status.Text.Contains("budget skipped") && status.Text.Contains("not a capture trigger") && status.Text.Contains("independent live FFT CH0 (not view/freeze)") && status.Text.Contains("live FFT chart enabled") && status.Text.Contains("observed grid conserved yes"),4000) && chart.LastData!=null;
        bool finished=SpinWait.SpinUntil(()=>!(bool)t.GetField("_rendering",flags).GetValue(win),4000);
        object gate=typeof(RawStreamingFftV2).GetField("_gate",flags).GetValue(liveFft);bool busy=false;
        using(var entered=new ManualResetEvent(false)) using(var release=new ManualResetEvent(false)) {
            var blocker=System.Threading.Tasks.Task.Run(()=>{lock(gate){entered.Set();release.WaitOne();}});
            bool locked=entered.WaitOne(4000);
            try {
                t.GetMethod("OnTick",flags).Invoke(win,new object[]{null,EventArgs.Empty});
                busy=locked && SpinWait.SpinUntil(()=>status.Text.Contains("independent live FFT snapshot busy"),4000) && chart.LastData==null;
            } finally {release.Set();}
            blocker.Wait(4000);
        }
        var stop=(System.Threading.Tasks.Task)t.GetMethod("StopAndMaybeClose",flags).Invoke(win,null);
        bool stopped=stop.Wait(10000) && t.GetField("_session",flags).GetValue(win)==null;
        return invalid && started && frozen && seen && shown && finished && busy && stopped && worker.Failure==null && fftWorker.Failure==null && fs.GridConserved && enabled.IsEnabled && hold.IsEnabled && liveEnabled.IsEnabled;
    }
    static bool StopWaitsForQuery()
    {
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var create=typeof(RawV2ScopeWindow).GetMethod("Create",BindingFlags.NonPublic|BindingFlags.Static);
        object state=create.Invoke(null,new object[]{false,null,0,100000UL,(byte)1,2,null,false,false,null,false});
        var window=new RawV2ScopeWindow();typeof(RawV2ScopeWindow).GetField("_session",flags).SetValue(window,state);
        var config=typeof(RawV2ScopeWindow).GetMethod("SetConfigurationEnabled",flags);
        var channelsBox=(System.Windows.Controls.ComboBox)typeof(RawV2ScopeWindow).GetField("_channels",flags).GetValue(window);
        var formatBox=(System.Windows.Controls.ComboBox)typeof(RawV2ScopeWindow).GetField("_format",flags).GetValue(window);
        var recordBox=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_record",flags).GetValue(window);
        var protectBox=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_protectRecord",flags).GetValue(window);
        var replayStart=(System.Windows.Controls.TextBox)typeof(RawV2ScopeWindow).GetField("_replayStartG",flags).GetValue(window);
        var shadowBox=(System.Windows.Controls.CheckBox)typeof(RawV2ScopeWindow).GetField("_shadowEnable",flags).GetValue(window);
        config.Invoke(window,new object[]{false});bool disabled=!channelsBox.IsEnabled && !formatBox.IsEnabled && !recordBox.IsEnabled && !protectBox.IsEnabled && !shadowBox.IsEnabled && !replayStart.IsEnabled;
        var frameType=typeof(RawV2ScopeWindow).GetNestedType("FrameResult",BindingFlags.NonPublic);
        var tcsType=typeof(System.Threading.Tasks.TaskCompletionSource<>).MakeGenericType(frameType);
        var gate=Activator.CreateInstance(tcsType);
        var pending=tcsType.GetProperty("Task").GetValue(gate);
        typeof(RawV2ScopeWindow).GetField("_queryTask",flags).SetValue(window,pending);
        var stop=(System.Threading.Tasks.Task)typeof(RawV2ScopeWindow).GetMethod("StopAndMaybeClose",flags).Invoke(window,null);
        bool waited=!stop.IsCompleted;
        tcsType.GetMethod("SetResult").Invoke(gate,new object[]{null});
        bool finished=stop.Wait(10000) && typeof(RawV2ScopeWindow).GetField("_session",flags).GetValue(window)==null;
        return waited && finished && disabled && channelsBox.IsEnabled && formatBox.IsEnabled && recordBox.IsEnabled && protectBox.IsEnabled && shadowBox.IsEnabled && replayStart.IsEnabled;
    }
    static int Main(string[] args)
    {
        if(args.Length==1 && args[0]=="--quick")
        {
            bool ok=StopWaitsForQuery() && Exercise(1,false,3) && Exercise(2,false,3);
            bool streamMonitor=StreamMonitorStart();
            Console.WriteLine((streamMonitor?"PASS":"FAIL")+" independent configured stream trigger and live FFT, frozen view, status and start/stop (fake WPF)");
            bool replay=ReplayRealFile(1) && ReplayRealFile(2);
            bool seek=ReplayRealFile(1,true) && ReplayRealFile(2,true) && CancelOpenScan();
            Console.WriteLine((seek?"PASS":"FAIL")+" replay from selected G, frame-boundary status and cancellation (fake WPF; temporary files)");
            bool protectedFile=ProtectedRecordingFile();
            bool view=ViewControls();
            Console.WriteLine((view?"PASS":"FAIL")+" fine timebase, channel scaling/XY and retention-aware frozen view (fake WPF, synthetic recording)");
            Console.WriteLine((protectedFile?"PASS":"FAIL")+" protected scope recording and sampled shadow check to temporary disk file (fake WPF, synthetic)");
            Console.WriteLine((ok?"PASS":"FAIL")+" scope recorder, configurable trigger and guide lifecycle (fake WPF, low-rate synthetic)");
            Console.WriteLine((replay?"PASS":"FAIL")+" read-only ENFRAW3 disk replay and shadow check (fake WPF; temporary file, not hardware)");
            return ok&&replay&&seek&&protectedFile&&view&&streamMonitor?0:1;
        }
        bool stopSafe=StopWaitsForQuery();
        Console.WriteLine((stopSafe?"PASS":"FAIL")+" stop waits for an in-flight display query before disposing stores");
        bool eight=Exercise(1),sixteen=Exercise(2),three8=Exercise(1,false,3),three16=Exercise(2,false,3),tcp8=Exercise(1,true),tcp16=Exercise(2,true);
        bool load3x100=ExerciseLoad(100000000,3);
        bool load10=ExerciseLoad(10000000),load50=ExerciseLoad(50000000),load100=ExerciseLoad(100000000),load200=ExerciseLoad(200000000),load1000=ExerciseLoad(1000000000),load10000=ExerciseLoad(10000000000UL);
        Console.WriteLine((eight&&sixteen&&three8&&three16?"PASS":"FAIL")+" actual scope composition 2/3 channel int8/int16 synthetic → store → reducer → pixel output (fake WPF, no files)");
        Console.WriteLine((tcp8&&tcp16?"PASS":"FAIL")+" TCP synthetic EN2N peer → actual scope session → raw store and display (loopback, fake WPF)");
        return stopSafe&&eight&&sixteen&&three8&&three16&&tcp8&&tcp16&&load3x100&&load10&&load50&&load100&&load200&&load1000&&load10000?0:1;
    }
}
