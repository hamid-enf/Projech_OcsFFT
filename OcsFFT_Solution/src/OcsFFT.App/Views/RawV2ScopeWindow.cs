using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Core.Acquisition.V2;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Experimental ENF2-only workbench. It does not drive the legacy
    /// device control protocol, invent physical G, or silently fall back to
    /// ENFS. An EN2N-compatible TCP peer is required for hardware input.</summary>
    public sealed class RawV2ScopeWindow : Window
    {
        private const int TcpSegmentBytes=65536, TcpSegments=16, SyntheticSegmentBytes=1048576, SyntheticSegments=32, Pixels=800;
        private readonly NativeScopeChart _chart=new NativeScopeChart();
        private readonly NativeFftChart _fftChart=new NativeFftChart();
        private readonly double[] _fftPlot=new double[513],_xyPlotX=new double[1024],_xyPlotY=new double[1024],_mathPlotX=new double[1024],_mathPlotY=new double[1024];
        private readonly int[] _rawLines2={0,1},_rawLines3={0,1,2};
        private readonly double[] _rawSlope2={1,1},_rawSlope3={1,1,1},_rawZero2={0,0},_rawZero3={0,0,0},
            _rawDiv2=new double[2],_rawDiv3=new double[3],_rawPosition2=new double[2],_rawPosition3=new double[3];
        private readonly ComboBox _mode=new ComboBox(),_format=new ComboBox(),_math=new ComboBox(),_channels=new ComboBox(),_spanUnit=new ComboBox(),_triggerChannel=new ComboBox(),_triggerDirection=new ComboBox(),_triggerSearch=new ComboBox();
        private readonly TextBox _address=new TextBox(),_port=new TextBox(),_rate=new TextBox(),_history=new TextBox(),_span=new TextBox(),_cursorA=new TextBox(),_cursorB=new TextBox(),_triggerLevel=new TextBox(),_triggerHysteresis=new TextBox(),_triggerPosition=new TextBox(),_replayStartG=new TextBox(),_monitorHoldoff=new TextBox();
        private readonly CheckBox _record=new CheckBox(),_protectRecord=new CheckBox(),_shadowEnable=new CheckBox(),_freeze=new CheckBox(),_fftEnable=new CheckBox(),_cycleEnable=new CheckBox(),_xyEnable=new CheckBox(),_phaseEnable=new CheckBox(),_cursorEnable=new CheckBox(),_triggerEnable=new CheckBox(),_triggerMonitorEnable=new CheckBox(),_liveFftEnable=new CheckBox();
        private readonly TextBox[] _channelScale={new TextBox(),new TextBox(),new TextBox()},_channelPosition={new TextBox(),new TextBox(),new TextBox()};
        private readonly CheckBox[] _channelVisible={new CheckBox(),new CheckBox(),new CheckBox()};
        private ulong _frozenFirst,_frozenEnd;
        private bool _hasFrozenAnchor;
        private long _viewRevision;
        private readonly Button _start=new Button(),_stop=new Button(),_copy=new Button(),_copyLoss=new Button();
        private readonly TextBlock _status=new TextBlock();
        private readonly DispatcherTimer _timer;
        private Session _session;
        // The UI tick's worker can still be reading either store when Stop is
        // pressed. Dispose only after that in-flight read has completed.
        private Task<FrameResult> _queryTask;
        private bool _connecting,_stopping,_rendering,_closeRequested,_allowClose,_xyAxes;
        private CancellationTokenSource _scanCancellation;
        private RawRecordingScanProgressV2 _scanProgress;
        private sealed class Session
        {
            public RawAcquisitionSessionV2 Acquisition;
            public RawReducedStoreV2 Reduced;
            public RawReducedDisplayV2 Display;
            public RawDetachedConsumerV2 ReducerWorker,TriggerMonitorWorker,LiveFftWorker;
            public RawStreamingFftV2 LiveFft;
            public RawStreamingTriggerV2 TriggerMonitor;
            public MonitorSettings TriggerMonitorSettings;
            public PacedPeriodicFrameSourceV2 Synthetic;
            public Stopwatch MetricsClock;
            public double MetricsAt;
            public ulong MetricsData;
            public string Metrics="measurement warming up";
            public RawRecorderV2 Recorder;
            public RawShadowVerifierV2 Shadow;
            public FileStream File,ReplayFile;
            public RawRecordingPlaybackV2 Playback;
            public string Capacity;
            public byte Width;
            public int Channels;
            public bool Tcp,ProtectedRecording;
            public RawSampleWindowV2 Samples;
            public RawSampleWindowV2[] TriggerSamples;
            public RawFftAnalyzerV2 Fft;
            public double[] XyX=new double[1024],XyY=new double[1024],MathX=new double[1024],MathY=new double[1024];
        }
        private sealed class MonitorSettings
        {
            public int Channel,Level,Hysteresis;
            public RawTriggerDirectionV2 Direction;
            public ulong Holdoff;
        }
        private static void AddTriggerMonitor(Session state,MonitorSettings settings)
        {
            if(settings==null)return;
            state.TriggerMonitorSettings=settings;
            state.TriggerMonitor=new RawStreamingTriggerV2(state.Acquisition.Descriptor,settings.Channel,settings.Level,settings.Hysteresis,settings.Direction,65536,64,settings.Holdoff);
            state.TriggerMonitorWorker=state.Acquisition.AddConsumer(state.TriggerMonitor,RawConsumerModeV2.Sequential);
        }
        private sealed class FrameResult
        {
            public bool Ok,HistoryUnavailable,TriggerUnavailable,TriggerOk,WindowCapped,WindowRounded;
            public ulong TriggerSample;
            public FrameV2 Frame;
            public ulong First,End,LiveEnd;
            public RawDisplayMeasurementV2 Ch0,Ch1,Ch2;
            public bool FftOk,CycleOk,XyOk,PhaseOk,CursorOk,MathOk;
            public double PhaseDegrees;
            public RawCursorResultV2 Cursor;
            public double[] XyX,XyY,MathX,MathY;
            public RawCycleMeasurementV2 Cycle;
            public double PeakHz,PeakCodes;
            public double[] Spectrum;
            public double BinHz,QueryMs;
        }
        public RawV2ScopeWindow()
        {
            Title="ENF2 raw scope — experimental";Width=1100;Height=720;MinWidth=760;MinHeight=440;
            var root=new DockPanel {Margin=new Thickness(10)};Content=root;
            var controls=new WrapPanel {Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(controls,Dock.Top);root.Children.Add(controls);
            _mode.Items.Add("Renderer load: synthetic (no TCP)");_mode.Items.Add("EN2N / TCP peer");_mode.Items.Add("ENFRAW3 file replay (read-only)");_mode.SelectedIndex=0;_mode.Width=220;controls.Children.Add(_mode);
            controls.Children.Add(new TextBlock {Text="  Replay start G (blank = beginning) ",VerticalAlignment=VerticalAlignment.Center});
            _replayStartG.Text="";_replayStartG.Width=120;controls.Children.Add(_replayStartG);
            controls.Children.Add(new TextBlock {Text="  Format ",VerticalAlignment=VerticalAlignment.Center});
            _format.Items.Add("int8");_format.Items.Add("int16");_format.SelectedIndex=0;_format.Width=65;controls.Children.Add(_format);
            controls.Children.Add(new TextBlock {Text="  Channels ",VerticalAlignment=VerticalAlignment.Center});
            _channels.Items.Add("2");_channels.Items.Add("3");_channels.SelectedIndex=0;_channels.Width=45;controls.Children.Add(_channels);
            controls.Children.Add(new TextBlock {Text="  IP ",VerticalAlignment=VerticalAlignment.Center});
            _address.Text="192.168.1.10";_address.Width=120;controls.Children.Add(_address);
            controls.Children.Add(new TextBlock {Text="  Port ",VerticalAlignment=VerticalAlignment.Center});
            _port.Text="50002";_port.Width=55;controls.Children.Add(_port);
            controls.Children.Add(new TextBlock {Text="  Samples/s/ch ",VerticalAlignment=VerticalAlignment.Center});
            _rate.Text="10000000";_rate.Width=90;controls.Children.Add(_rate);
            controls.Children.Add(new TextBlock {Text="  Window ",VerticalAlignment=VerticalAlignment.Center});
            _span.Text="500";_span.Width=65;controls.Children.Add(_span);
            _spanUnit.Items.Add("ms");_spanUnit.Items.Add("µs");_spanUnit.Items.Add("ns");_spanUnit.SelectedIndex=0;_spanUnit.Width=50;controls.Children.Add(_spanUnit);
            controls.Children.Add(new TextBlock {Text="  History offset ms ",VerticalAlignment=VerticalAlignment.Center});
            _history.Text="0";_history.Width=65;controls.Children.Add(_history);
            _freeze.Content="  Freeze view (not capture)";_freeze.VerticalAlignment=VerticalAlignment.Center;
            _freeze.Checked+=OnFreezeChanged;_freeze.Unchecked+=OnFreezeChanged;controls.Children.Add(_freeze);
            for(int ch=0;ch<3;ch++)
            {
                _channelVisible[ch].Content="  CH"+ch;_channelVisible[ch].IsChecked=true;_channelVisible[ch].VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_channelVisible[ch]);
                controls.Children.Add(new TextBlock {Text=" codes/div× ",VerticalAlignment=VerticalAlignment.Center});
                _channelScale[ch].Text="1";_channelScale[ch].Width=38;controls.Children.Add(_channelScale[ch]);
                controls.Children.Add(new TextBlock {Text=" pos div ",VerticalAlignment=VerticalAlignment.Center});
                _channelPosition[ch].Text="0";_channelPosition[ch].Width=38;controls.Children.Add(_channelPosition[ch]);
            }
            _fftEnable.Content="  FFT CH0 (1024)";_fftEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_fftEnable);
            _liveFftEnable.Content="  Independent live FFT (select before Start)";_liveFftEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_liveFftEnable);
            _cycleEnable.Content="  Freq/duty CH0 (zero)";_cycleEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_cycleEnable);
            _xyEnable.Content="  XY CH0/CH1";_xyEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_xyEnable);
            controls.Children.Add(new TextBlock {Text="  Math (last 1024) ",VerticalAlignment=VerticalAlignment.Center});
            _math.Items.Add("Off");_math.Items.Add("CH0 + CH1");_math.Items.Add("CH0 - CH1");_math.SelectedIndex=0;_math.Width=100;controls.Children.Add(_math);
            _triggerEnable.Content="  Software edge trigger";_triggerEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_triggerEnable);
            _triggerChannel.Items.Add("CH0");_triggerChannel.Items.Add("CH1");_triggerChannel.Items.Add("CH2");_triggerChannel.SelectedIndex=0;_triggerChannel.Width=55;controls.Children.Add(_triggerChannel);
            _triggerDirection.Items.Add("Rising");_triggerDirection.Items.Add("Falling");_triggerDirection.SelectedIndex=0;_triggerDirection.Width=70;controls.Children.Add(_triggerDirection);
            controls.Children.Add(new TextBlock {Text=" level codes ",VerticalAlignment=VerticalAlignment.Center});
            _triggerLevel.Text="0";_triggerLevel.Width=55;controls.Children.Add(_triggerLevel);
            controls.Children.Add(new TextBlock {Text=" hysteresis codes ± ",VerticalAlignment=VerticalAlignment.Center});
            _triggerHysteresis.Text="0";_triggerHysteresis.Width=48;controls.Children.Add(_triggerHysteresis);
            controls.Children.Add(new TextBlock {Text=" pretrigger % ",VerticalAlignment=VerticalAlignment.Center});
            _triggerPosition.Text="50";_triggerPosition.Width=36;controls.Children.Add(_triggerPosition);
            controls.Children.Add(new TextBlock {Text=" search samples ",VerticalAlignment=VerticalAlignment.Center});
            foreach(string n in new[]{"1024","4096","16384","65536"})_triggerSearch.Items.Add(n);
            _triggerSearch.SelectedIndex=0;_triggerSearch.Width=65;controls.Children.Add(_triggerSearch);
            _triggerMonitorEnable.Content="  Stream edge monitor (trigger settings at Start)";_triggerMonitorEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_triggerMonitorEnable);
            controls.Children.Add(new TextBlock {Text=" holdoff samples ",VerticalAlignment=VerticalAlignment.Center});
            _monitorHoldoff.Text="0";_monitorHoldoff.Width=60;controls.Children.Add(_monitorHoldoff);
            _phaseEnable.Content="  Phase CH1 vs CH0 (zero edges)";_phaseEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_phaseEnable);
            _cursorEnable.Content="  Numeric cursors A/B (‰)";_cursorEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_cursorEnable);
            _cursorA.Text="250";_cursorA.Width=36;controls.Children.Add(_cursorA);
            _cursorB.Text="750";_cursorB.Width=36;controls.Children.Add(_cursorB);
            _record.Content="  Record raw (choose file)";_record.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_record);
            _protectRecord.Content="  Protect host recording (may stall source)";_protectRecord.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_protectRecord);
            _shadowEnable.Content="  Shadow-check reducer (sampled)";_shadowEnable.VerticalAlignment=VerticalAlignment.Center;controls.Children.Add(_shadowEnable);
            _start.Content="Start";_start.Margin=new Thickness(12,0,0,0);_start.Padding=new Thickness(14,2,14,2);_start.Click+=OnStart;controls.Children.Add(_start);
            _stop.Content="Stop";_stop.Margin=new Thickness(6,0,0,0);_stop.Padding=new Thickness(14,2,14,2);_stop.IsEnabled=false;_stop.Click+=OnStop;controls.Children.Add(_stop);
            _copy.Content="Copy status";_copy.Margin=new Thickness(6,0,0,0);_copy.Padding=new Thickness(8,2,8,2);
            _copy.Click+=delegate {try {Clipboard.SetText(_status.Text ?? "");}catch(Exception ex) {_status.Text+=" · clipboard unavailable: "+ex.Message;}};
            controls.Children.Add(_copy);
            _copyLoss.Content="Copy reducer ranges";_copyLoss.Margin=new Thickness(6,0,0,0);_copyLoss.Padding=new Thickness(8,2,8,2);
            _copyLoss.Click+=OnCopyReducerRanges;controls.Children.Add(_copyLoss);
            _status.TextWrapping=TextWrapping.Wrap;_status.Margin=new Thickness(0,8,0,0);
            _status.Text="Experimental ENF2 only · TCP requires an EN2N peer supporting the selected channel mask; current board firmware does not provide one. No recording unless selected. Raw codes, not volts.";
            DockPanel.SetDock(_status,Dock.Bottom);root.Children.Add(_status);
            _chart.SetYRange(-4.2,4.2);_chart.SetXRange(0,1);
            _chart.SetLineStroke(0,255,211,73,1.0,null);_chart.SetLineStroke(1,71,204,255,1.0,null);_chart.SetLineStroke(2,127,232,146,1.0,null);_chart.SetLineStroke(3,210,130,255,1.0,null);
            for(int i=2;i<NativeScopeChart.LineCount;i++)_chart.SetLineVisible(i,false);
            _fftChart.Height=210;_fftChart.SetLineStroke(0,255,216,90,1.4,null);
            _fftChart.SetAxisStyle("Frequency (Hz)","Peak amplitude (raw codes)",Enf.OcsFFT.Charting.Views.AxisTickStyle.Si,Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain);
            _fftChart.SetAxisAutoRange(true,true);DockPanel.SetDock(_fftChart,Dock.Bottom);root.Children.Add(_fftChart);
            root.Children.Add(_chart);
            _timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(34)};_timer.Tick+=OnTick;
            Closing+=OnClosing;
        }
        private static Session Create(bool tcp, IPAddress address,int port,ulong rate,byte width,int channels,string path,bool protectRecord,bool shadow,MonitorSettings monitor,bool liveFft)
        {
            var state=new Session();
            try
            {
                // Bounded warmup/microbenchmarks on the worker before START.
                // They do not certify TCP, rendering, recorder or the system.
                if(channels!=2 && channels!=3)throw new ArgumentOutOfRangeException("channels");
                state.Width=width;state.Channels=channels;state.Tcp=tcp;
                uint mask=(1u<<channels)-1u;
                int segmentBytes=tcp?TcpSegmentBytes:SyntheticSegmentBytes,segments=tcp?TcpSegments:SyntheticSegments;
                long selectedRawBytes=checked((long)rate*channels*width);
                state.Capacity=RawCapacityBenchmarkV2.Run(segmentBytes,1000,width).Describe(selectedRawBytes)+
                    "\n"+RawPyramidCapacityBenchmarkV2.Run(segmentBytes,1000,width,channels,channels).Describe(selectedRawBytes)+
                    "\nRuntime: "+System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription+" · OS: "+System.Runtime.InteropServices.RuntimeInformation.OSDescription+
                    " · process: "+System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture+" · logical processors: "+Environment.ProcessorCount+
                    " · CPU identifier: "+(Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unavailable");
                var request=new FrameRequestV2(mask,width,(uint)(segmentBytes+FrameV2.HeaderSize),rate,1);
                if(tcp)state.Acquisition=RawAcquisitionSessionV2.ConnectTcp(address,port,request,segments,segmentBytes,5000);
                else
                {
                    var descriptor=new FrameSessionDescriptorV2(request,1,0,0,0);
                    // Repeat a prebuilt waveform; pace to requested rate. The
                    // displayed measured rate is independent of that request.
                    ulong capacity=(ulong)segmentBytes/((uint)channels*width);
                    ulong desired=Math.Max(1UL,Math.Min(capacity,rate/50));
                    uint frameSamples=(uint)(desired<(ulong)PacedPeriodicFrameSourceV2.Period ? desired : desired-(desired%(ulong)PacedPeriodicFrameSourceV2.Period));
                    state.Synthetic=new PacedPeriodicFrameSourceV2(checked(rate*300),frameSamples,width,rate,channels);
                    state.Acquisition=RawAcquisitionSessionV2.FromSource(state.Synthetic,descriptor,segments,segmentBytes,state.Synthetic.Stop);
                }
                state.Reduced=new RawReducedStoreV2(state.Acquisition.Descriptor,segments,segmentBytes,segmentBytes/(channels*width),channels);
                state.Display=new RawReducedDisplayV2(mask,Pixels);
                state.Samples=new RawSampleWindowV2(state.Acquisition.Store,state.Acquisition.Descriptor,3,1024);
                state.TriggerSamples=new RawSampleWindowV2[channels];
                for(int ch=0;ch<channels;ch++)state.TriggerSamples[ch]=new RawSampleWindowV2(state.Acquisition.Store,state.Acquisition.Descriptor,1u<<ch,65536);
                state.Fft=new RawFftAnalyzerV2(1024);
                state.ReducerWorker=state.Acquisition.AddConsumer(state.Reduced,RawConsumerModeV2.Sequential);
                AddTriggerMonitor(state,monitor);
                if(liveFft) {state.LiveFft=new RawStreamingFftV2(state.Acquisition.Descriptor,0,1024,50);state.LiveFftWorker=state.Acquisition.AddConsumer(state.LiveFft,RawConsumerModeV2.Sequential);}
                if(path!=null)
                {
                    state.File=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read,65536,FileOptions.Asynchronous | FileOptions.SequentialScan);
                    state.ProtectedRecording=protectRecord;
                    state.Recorder=state.Acquisition.AddRecorder(state.File,8,protectRecord);
                }
                state.MetricsClock=Stopwatch.StartNew();state.Acquisition.Start();
                if(shadow)state.Shadow=new RawShadowVerifierV2(state.Acquisition.Store,state.Reduced,state.Acquisition.Descriptor);
                return state;
            }
            catch
            {
                try {if(state.Shadow!=null)state.Shadow.Dispose();if(state.Acquisition!=null)state.Acquisition.Dispose();} finally {if(state.Reduced!=null)state.Reduced.Dispose();if(state.Synthetic!=null)state.Synthetic.Dispose();if(state.File!=null)state.File.Dispose();}
                throw;
            }
        }
        private static Session CreateReplay(string path,bool shadow,ulong? startG,CancellationToken cancellation,RawRecordingScanProgressV2 progress,MonitorSettings monitor,bool liveFft)
        {
            var state=new Session();
            try
            {
                // No synthetic source or load benchmark is started for file
                // playback. Open existing data read-only; never overwrite it.
                state.ReplayFile=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan);
                state.Playback=new RawRecordingPlaybackV2(state.ReplayFile,4*1024*1024+FrameV2.HeaderSize,startG,cancellation,progress);
                cancellation.ThrowIfCancellationRequested();
                var d=state.Playback.Descriptor;var request=d.Request;
                int channels=request.ChannelMask==3?2:request.ChannelMask==7?3:0;
                if(channels==0 || request.RateDenominator!=1 || request.RateNumerator>10000000000UL)
                    throw new InvalidDataException("Replay requires two or three contiguous channels and an integer rate up to 10 GS/s/ch.");
                state.Width=request.BytesPerSample;state.Channels=channels;
                int segmentBytes=Math.Max(64,checked((int)request.MaxFrameBytes-FrameV2.HeaderSize));
                const int segments=16;
                state.Capacity="File replay: no synthetic load benchmark; raw file lacks checksum/authentication and does not prove physical source completeness.";
                state.Acquisition=RawAcquisitionSessionV2.FromSource(state.Playback,d,segments,segmentBytes,state.Playback.Stop);
                state.Reduced=new RawReducedStoreV2(d,segments,segmentBytes,segmentBytes/(channels*state.Width),channels);
                state.Display=new RawReducedDisplayV2(request.ChannelMask,Pixels);
                state.Samples=new RawSampleWindowV2(state.Acquisition.Store,d,3,1024);
                state.TriggerSamples=new RawSampleWindowV2[channels];
                for(int ch=0;ch<channels;ch++)state.TriggerSamples[ch]=new RawSampleWindowV2(state.Acquisition.Store,d,1u<<ch,65536);
                state.Fft=new RawFftAnalyzerV2(1024);
                state.ReducerWorker=state.Acquisition.AddConsumer(state.Reduced,RawConsumerModeV2.Sequential);
                AddTriggerMonitor(state,monitor);
                if(liveFft) {state.LiveFft=new RawStreamingFftV2(state.Acquisition.Descriptor,0,1024,50);state.LiveFftWorker=state.Acquisition.AddConsumer(state.LiveFft,RawConsumerModeV2.Sequential);}
                state.Playback.BindConsumer(state.ReducerWorker);
                cancellation.ThrowIfCancellationRequested();
                state.MetricsClock=Stopwatch.StartNew();state.Acquisition.Start();
                if(shadow)state.Shadow=new RawShadowVerifierV2(state.Acquisition.Store,state.Reduced,state.Acquisition.Descriptor);
                return state;
            }
            catch
            {
                try {if(state.Shadow!=null)state.Shadow.Dispose();if(state.Acquisition!=null)state.Acquisition.Dispose();}
                finally {if(state.Reduced!=null)state.Reduced.Dispose();if(state.Playback!=null)state.Playback.Dispose();if(state.ReplayFile!=null)state.ReplayFile.Dispose();}
                throw;
            }
        }
        private void OnCopyReducerRanges(object sender,RoutedEventArgs e)
        {
            Session s=_session;
            if(s==null || _stopping) {_status.Text="No active reducer journal to copy.";return;}
            try
            {
                var ranges=new RawConsumerSkipRangeV2[s.ReducerWorker.Progress.RangeCapacity];
                int count;ulong overwritten,total;
                if(!s.ReducerWorker.Progress.TryCopyRanges(0,ranges,out count,out overwritten,out total))
                { _status.Text="Reducer journal busy; try Copy reducer ranges again.";return; }
                var text=new System.Text.StringBuilder();
                text.AppendLine("ENF2 reducer unavailable ranges on common sample grid (not classified by cause)");
                text.Append("Total ranges: ").Append(total).Append("; older journal records overwritten: ").Append(overwritten).AppendLine();
                for(int i=0;i<count;i++)text.Append('#').Append(ranges[i].Ordinal).Append(" [").Append(ranges[i].First).Append(", ").Append(ranges[i].End).AppendLine(")");
                text.AppendLine("Source tail unknown; this journal does not prove recording or physical acquisition completeness.");
                Clipboard.SetText(text.ToString());
            }
            catch(Exception ex) {_status.Text="Could not copy reducer ranges: "+ex.Message;}
        }
        private void OnFreezeChanged(object sender,RoutedEventArgs e)
        { _hasFrozenAnchor=false;_viewRevision++;_chart.SetTriggerTimeGuide(false,0,null); }
        private static bool TryChannelSetting(string scaleText,string positionText,double baseDiv,out double div,out double position)
        {
            div=position=0;double scale,offset;
            if(!double.TryParse(scaleText,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out scale) ||
                !double.TryParse(positionText,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out offset) ||
                double.IsNaN(scale) || double.IsInfinity(scale) || scale<0.125 || scale>16 ||
                double.IsNaN(offset) || double.IsInfinity(offset) || offset< -8 || offset>8)return false;
            div=baseDiv*scale;position=offset;return true;
        }
        private void SetConfigurationEnabled(bool enabled)
        {
            // Format, negotiated mask and recording cannot change during a
            // session. History and analysis controls remain live-adjustable.
            _mode.IsEnabled=enabled;_format.IsEnabled=enabled;_channels.IsEnabled=enabled;
            _address.IsEnabled=enabled;_port.IsEnabled=enabled;_rate.IsEnabled=enabled;_replayStartG.IsEnabled=enabled;_record.IsEnabled=enabled;_protectRecord.IsEnabled=enabled;_shadowEnable.IsEnabled=enabled;_triggerMonitorEnable.IsEnabled=enabled;_monitorHoldoff.IsEnabled=enabled;_liveFftEnable.IsEnabled=enabled;
        }
        private async void OnStart(object sender,RoutedEventArgs e)
        {
            if(_session!=null || _connecting || _stopping)return;
            ulong rate=0;int port=0;IPAddress address=null;bool tcp=_mode.SelectedIndex==1,replay=_mode.SelectedIndex==2;byte width=_format.SelectedIndex==1 ? (byte)2 : (byte)1;
            int channels=_channels.SelectedIndex==1?3:2;
            if(!replay && (!ulong.TryParse(_rate.Text,out rate) || rate<1 || rate>10000000000UL ||
                (tcp && (!IPAddress.TryParse(_address.Text,out address) || !int.TryParse(_port.Text,out port) || port<1 || port>65535))))
            { _status.Text="Invalid rate or TCP endpoint. Requested rate: 1–10,000,000,000 samples/s/channel (not a capacity guarantee).";return; }
            bool protectRecord=_protectRecord.IsChecked==true,shadow=_shadowEnable.IsChecked==true,liveFft=_liveFftEnable.IsChecked==true;
            MonitorSettings monitor=null;
            if(_triggerMonitorEnable.IsChecked==true)
            {
                int level,hysteresis;ulong holdoff;int channel=_triggerChannel.SelectedIndex,dir=_triggerDirection.SelectedIndex;
                if(channel<0 || channel>2 || dir<0 || dir>1 || !int.TryParse(_triggerLevel.Text,out level) || !int.TryParse(_triggerHysteresis.Text,out hysteresis) ||
                    hysteresis<0 || !ulong.TryParse(_monitorHoldoff.Text,out holdoff))
                {_status.Text="Invalid stream monitor: choose channel/direction, integer level and nonnegative hysteresis and holdoff.";return;}
                monitor=new MonitorSettings {Channel=channel,Direction=(RawTriggerDirectionV2)dir,Level=level,Hysteresis=hysteresis,Holdoff=holdoff};
            }
            string path=null,replayPath=null;ulong? replayStartG=null;
            if(replay)
            {
                string text=(_replayStartG.Text ?? "").Trim();ulong parsedG;
                if(text.Length!=0) {if(!ulong.TryParse(text,out parsedG)) {_status.Text="Replay start G must be an unsigned integer or blank.";return;}replayStartG=parsedG;}
                if(_record.IsChecked==true) {_status.Text="Recording cannot be enabled while replaying a file.";return;}
                var input=new OpenFileDialog {Title="Open existing ENFRAW3 recording (read-only)",Filter="ENF raw recording|*.enfraw3|All files|*.*",CheckFileExists=true};
                if(input.ShowDialog(this)!=true)return;replayPath=input.FileName;
            }
            if(!replay && _record.IsChecked==true)
            {
                var dialog=new SaveFileDialog {Title="Choose a NEW raw recording file",Filter="ENF raw recording|*.enfraw3|All files|*.*",OverwritePrompt=false,AddExtension=true,DefaultExt=".enfraw3"};
                if(dialog.ShowDialog(this)!=true)return;path=dialog.FileName;
            }
            _connecting=true;_start.IsEnabled=false;_stop.IsEnabled=replay;SetConfigurationEnabled(false);
            _scanCancellation=replay?new CancellationTokenSource():null;CancellationToken scanToken=replay?_scanCancellation.Token:CancellationToken.None;bool cancelAfterStart=false;
            _scanProgress=replayStartG.HasValue?new RawRecordingScanProgressV2():null;
            RawRecordingScanProgressV2 scanProgress=_scanProgress;if(scanProgress!=null)_timer.Start();
            _status.Text=replay?"Opening read-only; start G uses a linear scan. Stop cancels between record reads (blocked I/O may delay cancellation).":"Warming up and measuring isolated store, block and parallel-pyramid stages, then preparing ENF2 session…";
            try
            {
                _session=await Task.Run(()=>replay?CreateReplay(replayPath,shadow,replayStartG,scanToken,scanProgress,monitor,liveFft):Create(tcp,address,port,rate,width,channels,path,protectRecord,shadow,monitor,liveFft));
                cancelAfterStart=replay && scanToken.IsCancellationRequested;
                if(replay)
                {
                    _format.SelectedIndex=_session.Width==2?1:0;_channels.SelectedIndex=_session.Channels==3?1:0;
                    _rate.Text=_session.Acquisition.Descriptor.Request.RateNumerator.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                _hasFrozenAnchor=false;_viewRevision++;_chart.ResetRawRenderTiming();_stop.IsEnabled=true;if(!cancelAfterStart)_timer.Start();
            }
            catch(OperationCanceledException) { _timer.Stop();_status.Text="Replay scan cancelled; file was opened read-only.";_stop.IsEnabled=false;_start.IsEnabled=true;SetConfigurationEnabled(true); }
            catch(Exception ex) { _timer.Stop();_status.Text="Start failed: "+ex.Message;_stop.IsEnabled=false;_start.IsEnabled=true;SetConfigurationEnabled(true); }
            finally { _connecting=false;_scanProgress=null;if(_scanCancellation!=null) {_scanCancellation.Dispose();_scanCancellation=null;} }
            if(_closeRequested || cancelAfterStart)await StopAndMaybeClose();
        }
        private async void OnStop(object sender,RoutedEventArgs e)
        {
            if(_connecting && _scanCancellation!=null) {_scanCancellation.Cancel();_stop.IsEnabled=false;_status.Text="Cancelling replay scan between record reads; blocked I/O may delay cancellation.";return;}
            await StopAndMaybeClose();
        }
        private async Task StopAndMaybeClose()
        {
            if(_stopping || _connecting)return;
            _timer.Stop();_stopping=true;_chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);_stop.IsEnabled=false;_start.IsEnabled=false;
            Session s=_session;bool stopped=s==null,drained=false;string failure=null;
            Task<FrameResult> pending=_queryTask;
            if(pending!=null)
            {
                // Tick owns error reporting; a failed query must not prevent a
                // safe stop or mask an independent shutdown error.
                try {await pending;} catch(Exception) { }
            }
            if(s!=null)
            {
                try
                {
                    var outcome=await Task.Run(delegate {
                        if(s.Shadow!=null && !s.Shadow.Stop(5000))
                            return Tuple.Create(false,false,"Shadow verifier is still querying; retry after it finishes.");
                        bool ok=s.Acquisition.StopAndDrain(5000);
                        bool safe=ok || s.Acquisition.Abort(5000);
                        string error=null;
                        if(safe) {
                            try {if(ok)s.Acquisition.FinishRecorders();}
                            catch(Exception ex) {error=ex.Message;}
                            finally {
                                if(s.Shadow!=null)s.Shadow.Dispose();
                                try {s.Acquisition.Dispose();} catch(Exception ex) {if(error==null)error=ex.Message;}
                                s.Reduced.Dispose();if(s.Synthetic!=null)s.Synthetic.Dispose();if(s.Playback!=null)s.Playback.Dispose();if(s.ReplayFile!=null)s.ReplayFile.Dispose();if(s.File!=null)s.File.Dispose();
                            }
                        }
                        return Tuple.Create(safe,ok,error);
                    });
                    stopped=outcome.Item1;drained=outcome.Item2;failure=outcome.Item3;
                }
                catch(Exception ex) {failure=ex.Message;}
            }
            if(stopped)_session=null;
            _status.Text=stopped ? (drained ? "Stopped and drained; source tail remains unverified." : "Stopped; recording, if enabled, is incomplete or aborted.")
                : "Could not stop safely; session remains alive. Unblock its I/O and retry.";
            if(failure!=null)_status.Text+=" "+failure;
            _stopping=false;_stop.IsEnabled=!stopped;_start.IsEnabled=stopped;SetConfigurationEnabled(stopped);
            if(_closeRequested && stopped){_allowClose=true;Close();}
        }
        private void OnClosing(object sender,CancelEventArgs e)
        {
            if(_allowClose || (_session==null && !_connecting && !_stopping))return;
            e.Cancel=true;_closeRequested=true;_timer.Stop();
            if(_connecting && _scanCancellation!=null)_scanCancellation.Cancel();
            if(!_connecting && !_stopping) _=StopAndMaybeClose();
        }
        private async void OnTick(object sender,EventArgs e)
        {
            Session s=_session;
            if(s==null) {
                if(_connecting && _scanProgress!=null && _scanCancellation!=null && !_scanCancellation.IsCancellationRequested) {
                    var scan=_scanProgress.GetSnapshot();
                    _status.Text=scan.HasFrame ? "Scanning read-only: "+scan.Frames+" frames checked; last frame end G "+scan.LastEnd+". Stop cancels between record reads; progress can lag." :
                        "Scanning read-only; waiting for first progress. Stop cancels between record reads; blocked I/O may delay cancellation.";
                }
                return;
            }
            if(_rendering || _stopping)return;
            ulong offsetMs,spanAmount;
            int unit=_spanUnit.SelectedIndex;ulong unitScale=unit==0?1000UL:unit==1?1000000UL:unit==2?1000000000UL:0;
            ulong maxSpan=unit==0?500UL:unit==1?500000UL:unit==2?500000000UL:0;
            if(!ulong.TryParse(_history.Text,out offsetMs) || offsetMs>86400000 || !ulong.TryParse(_span.Text,out spanAmount) || spanAmount<1 || spanAmount>maxSpan)
            { _chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);_chart.ClearLine(0);_chart.ClearLine(1);_chart.ClearLine(2);_chart.SetLineVisible(2,false);_chart.ClearLine(3);_chart.SetLineVisible(3,false);_fftChart.ClearLine(0);_status.Text="History offset must be 0–86400000 ms and window 1 unit–500 ms (ms/µs/ns).";return; }
            double baseDiv=s.Width==1?32:8192,d0,p0,d1,p1,d2=baseDiv,p2=0;
            if(!TryChannelSetting(_channelScale[0].Text,_channelPosition[0].Text,baseDiv,out d0,out p0) ||
                !TryChannelSetting(_channelScale[1].Text,_channelPosition[1].Text,baseDiv,out d1,out p1) ||
                (s.Channels==3 && !TryChannelSetting(_channelScale[2].Text,_channelPosition[2].Text,baseDiv,out d2,out p2)))
            { _chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);_chart.ClearLine(0);_chart.ClearLine(1);_chart.ClearLine(2);_chart.SetLineVisible(2,false);_chart.ClearLine(3);_chart.SetLineVisible(3,false);_fftChart.ClearLine(0);_status.Text="Channel scale must be 0.125–16 and position −8–8 divisions (decimal point).";return; }
            bool show0=_channelVisible[0].IsChecked==true,show1=_channelVisible[1].IsChecked==true,show2=_channelVisible[2].IsChecked==true;
            bool frozen=_freeze.IsChecked==true,hadFrozen=_hasFrozenAnchor;ulong capturedFirst=_frozenFirst,capturedEnd=_frozenEnd;
            long viewRevision=_viewRevision;ulong proposedFirst=0,proposedEnd=0;bool capture=false;
            bool cursorEnabled=_cursorEnable.IsChecked==true;int cursorA=0,cursorB=0;
            if(cursorEnabled && (!int.TryParse(_cursorA.Text,out cursorA) || !int.TryParse(_cursorB.Text,out cursorB) || cursorA<0 || cursorB<cursorA || cursorB>1000))
            { _chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);_chart.ClearLine(0);_chart.ClearLine(1);_chart.ClearLine(2);_chart.SetLineVisible(2,false);_chart.ClearLine(3);_chart.SetLineVisible(3,false);_fftChart.ClearLine(0);_status.Text="Numeric cursor positions must be ordered integers from 0 to 1000 per mille.";return; }
            int mathMode=_math.SelectedIndex;
            bool triggerEnabled=_triggerEnable.IsChecked==true;
            int triggerChannel=_triggerChannel.SelectedIndex,triggerDirection=_triggerDirection.SelectedIndex,triggerSearchIndex=_triggerSearch.SelectedIndex;
            string triggerLevelText=_triggerLevel.Text,triggerHysteresisText=_triggerHysteresis.Text,triggerPositionText=_triggerPosition.Text;
            int triggerLevel=0,triggerHysteresis=0,triggerPosition=0,triggerSearch=triggerSearchIndex==0?1024:triggerSearchIndex==1?4096:triggerSearchIndex==2?16384:triggerSearchIndex==3?65536:0;
            int codeMin=s.Width==1?sbyte.MinValue:short.MinValue,codeMax=s.Width==1?sbyte.MaxValue:short.MaxValue;
            if(triggerEnabled && (triggerChannel<0 || triggerChannel>=s.Channels || triggerDirection<0 || triggerDirection>1 || triggerSearch==0 ||
                !int.TryParse(triggerLevelText,out triggerLevel) || !int.TryParse(triggerHysteresisText,out triggerHysteresis) || !int.TryParse(triggerPositionText,out triggerPosition) ||
                triggerLevel<codeMin || triggerLevel>codeMax || triggerHysteresis<0 || triggerHysteresis>codeMax-codeMin ||
                triggerLevel-triggerHysteresis<codeMin || triggerLevel+triggerHysteresis>codeMax || triggerPosition<1 || triggerPosition>99))
            { _chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);_chart.ClearLine(0);_chart.ClearLine(1);_chart.ClearLine(2);_chart.SetLineVisible(2,false);_chart.ClearLine(3);_chart.SetLineVisible(3,false);_fftChart.ClearLine(0);_status.Text="Invalid software trigger: select an acquired channel, integer level and nonnegative hysteresis within code range, pretrigger 1–99%.";return; }
            _rendering=true;bool fftEnabled=_fftEnable.IsChecked==true,cycleEnabled=_cycleEnable.IsChecked==true,xyEnabled=_xyEnable.IsChecked==true,phaseEnabled=_phaseEnable.IsChecked==true;
            try
            {
                _queryTask=Task.Run(delegate {
                    long queryStart=Stopwatch.GetTimestamp();
                    FrameV2 f;ulong firstSeq,earliest,liveEnd,first,end;
                    // This view requests integer samples/second with denominator 1
                    // and a bounded offset; all G calculations remain integer.
                    ulong rate=s.Acquisition.Descriptor.Request.RateNumerator;
                    ulong requestedWindow=checked(rate*spanAmount)/unitScale;
                    bool windowRounded=requestedWindow==0,windowCapped=requestedWindow>(ulong)int.MaxValue;
                    ulong window=Math.Max(1UL,Math.Min((ulong)int.MaxValue,requestedWindow));
                    ulong offset=checked(rate*offsetMs)/1000;
                    if(!s.Reduced.TryGetLatestWindow(int.MaxValue,out f,out firstSeq,out earliest,out liveEnd))return new FrameResult();
                    if(frozen && !hadFrozen) {proposedFirst=earliest;proposedEnd=liveEnd;capture=true;}
                    ulong anchorFirst=hadFrozen?capturedFirst:earliest,anchorEnd=hadFrozen?capturedEnd:liveEnd;
                    bool selected=frozen ? RawHistoryWindowV2.TrySelectFrozen(anchorFirst,anchorEnd,earliest,liveEnd,offset,window,out first,out end)
                        : RawHistoryWindowV2.TrySelect(earliest,liveEnd,offset,window,out first,out end);
                    if(!selected)return new FrameResult {HistoryUnavailable=true};
                    ulong triggerSample=0;
                    if(triggerEnabled)
                    {
                        ulong length=end-first,pre=length*(ulong)triggerPosition/100,target=first+pre;
                        // Search the configured bounded contiguous raw interval
                        // before the desired anchor. No gaps, stale fallback or
                        // hardware-trigger completeness claim.
                        if(pre<(ulong)triggerSearch || target<(ulong)triggerSearch ||
                            !s.TriggerSamples[triggerChannel].TryRead(firstSeq,f.Sequence,target-(ulong)triggerSearch,target) ||
                            !RawEdgeTriggerV2.TryFindLatest(s.TriggerSamples[triggerChannel],0,triggerLevel,triggerHysteresis,
                                triggerDirection==0?RawTriggerDirectionV2.Rising:RawTriggerDirectionV2.Falling,out triggerSample) ||
                            triggerSample<pre || triggerSample-pre<earliest || (frozen && triggerSample-pre<anchorFirst))
                            return new FrameResult {TriggerUnavailable=true};
                        first=triggerSample-pre;end=first+length;
                    }
                    bool ok=s.Reduced.TryBuild(s.Display,firstSeq,f.Sequence,first,end,Pixels);
                    RawDisplayMeasurementV2 m0=default(RawDisplayMeasurementV2),m1=default(RawDisplayMeasurementV2),m2=default(RawDisplayMeasurementV2);
                    ok=ok && RawDisplayMeasurementsV2.TrySummarize(s.Display,0,out m0) && RawDisplayMeasurementsV2.TrySummarize(s.Display,1,out m1);
                    if(s.Channels==3)ok=ok && RawDisplayMeasurementsV2.TrySummarize(s.Display,2,out m2);
                    int peak=0;double peakHz=double.NaN,peakCodes=double.NaN;
                    bool samplesOk=((fftEnabled && s.LiveFft==null) || cycleEnabled || xyEnabled || phaseEnabled || (mathMode>0 && !xyEnabled)) && end-first>=1024 && end>=s.Acquisition.Descriptor.FirstSample && end-s.Acquisition.Descriptor.FirstSample>=1024 &&
                        s.Samples.TryRead(firstSeq,f.Sequence,end-1024,end);
                    bool fftOk=fftEnabled && s.LiveFft==null && samplesOk && s.Fft.TryAnalyze(s.Samples,0,out peak,out peakHz);
                    RawCycleMeasurementV2 cycle=default(RawCycleMeasurementV2);
                    bool cycleOk=cycleEnabled && samplesOk && RawSignalAnalysisV2.TryMeasure(s.Samples,0,0,out cycle);
                    bool xyOk=xyEnabled && samplesOk && RawXyProjectionV2.TryBuild(s.Samples,0,1,d0,p0,d1,p1,s.XyX,s.XyY);
                    bool mathOk=mathMode>0 && mathMode<=2 && !xyEnabled && samplesOk && RawMathProjectionV2.TryBuild(s.Samples,first,
                        mathMode==1?RawMathOperationV2.Add:RawMathOperationV2.Subtract,s.Width==1?32.0:8192.0,s.MathX,s.MathY);
                    double phase=double.NaN;
                    bool phaseOk=phaseEnabled && samplesOk && RawPhaseAnalysisV2.TryMeasure(s.Samples,0,1,0,out phase);
                    RawCursorResultV2 cursor=default(RawCursorResultV2);
                    ulong a=first+(end-first-1)*(ulong)cursorA/1000, b=first+(end-first-1)*(ulong)cursorB/1000;
                    bool cursorOk=cursorEnabled && RawCursorReadoutV2.TryRead(s.Samples,firstSeq,f.Sequence,a,b,out cursor);
                    if(fftOk)peakCodes=s.Fft.Magnitudes[peak];
                    return new FrameResult {Ok=ok,Frame=f,First=first,End=end,LiveEnd=liveEnd,WindowCapped=windowCapped,WindowRounded=windowRounded,TriggerOk=triggerEnabled,TriggerSample=triggerSample,Ch0=m0,Ch1=m1,Ch2=m2,FftOk=fftOk,CycleOk=cycleOk,Cycle=cycle,PhaseOk=phaseOk,PhaseDegrees=phase,CursorOk=cursorOk,Cursor=cursor,XyOk=xyOk,XyX=xyOk?s.XyX:null,XyY=xyOk?s.XyY:null,MathOk=mathOk,MathX=mathOk?s.MathX:null,MathY=mathOk?s.MathY:null,PeakHz=peakHz,PeakCodes=peakCodes,
                        Spectrum=fftOk?s.Fft.Magnitudes:null,BinHz=(double)s.Acquisition.Descriptor.Request.RateNumerator/(s.Acquisition.Descriptor.Request.RateDenominator*1024.0),
                        QueryMs=1000.0*(Stopwatch.GetTimestamp()-queryStart)/Stopwatch.Frequency};
                });
                var result=await _queryTask;
                if(_session!=s || _stopping || _closeRequested || _viewRevision!=viewRevision)return;
                // Do not publish an old trigger selection if the user changed
                // any of its settings while the raw query was in flight.
                if((_triggerEnable.IsChecked==true)!=triggerEnabled || (triggerEnabled &&
                    (_triggerChannel.SelectedIndex!=triggerChannel || _triggerDirection.SelectedIndex!=triggerDirection || _triggerSearch.SelectedIndex!=triggerSearchIndex ||
                     _triggerLevel.Text!=triggerLevelText || _triggerHysteresis.Text!=triggerHysteresisText || _triggerPosition.Text!=triggerPositionText)))
                {
                    _chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);
                    _chart.ClearLine(0);_chart.ClearLine(1);_chart.ClearLine(2);_chart.SetLineVisible(2,false);_chart.ClearLine(3);_chart.SetLineVisible(3,false);_fftChart.ClearLine(0);
                    _status.Text="Trigger settings changed; waiting for an updated view.";return;
                }
                if(capture) {_frozenFirst=proposedFirst;_frozenEnd=proposedEnd;_hasFrozenAnchor=true;}
                if(_xyAxes!=xyEnabled)
                {
                    _xyAxes=xyEnabled;
                    _chart.SetAxisStyle(xyEnabled?"CH0 (raw divisions)":"Time (s)",xyEnabled?"CH1 (raw divisions)":"Level (div)",
                        xyEnabled?Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain:Enf.OcsFFT.Charting.Views.AxisTickStyle.Si,Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain);
                }
                bool displayed=false;
                if(xyEnabled && result.XyOk)
                {
                    // XY replaces the pending time-domain raw chart handoff.
                    _chart.CancelRawRenderTiming();
                    // WPF retains the arrays: never pass worker-owned buffers.
                    Array.Copy(result.XyX,_xyPlotX,_xyPlotX.Length);Array.Copy(result.XyY,_xyPlotY,_xyPlotY.Length);
                    _chart.SetLiveXyData(0,_xyPlotX,_xyPlotY);_chart.ClearLine(1);_chart.SetXRange(-4.2,4.2);
                }
                else if(!xyEnabled && result.Ok)
                {
                    var f=result.Frame;
                    int[] lines=s.Channels==3?_rawLines3:_rawLines2;
                    double[] slope=s.Channels==3?_rawSlope3:_rawSlope2,zero=s.Channels==3?_rawZero3:_rawZero2;
                    double[] div=s.Channels==3?_rawDiv3:_rawDiv2,position=s.Channels==3?_rawPosition3:_rawPosition2;
                    div[0]=d0;div[1]=d1;position[0]=-p0*d0;position[1]=-p1*d1;
                    if(s.Channels==3) {div[2]=d2;position[2]=-p2*d2;}
                    if(_chart.TryApplyRawDisplayFrame(s.Display,lines,slope,zero,div,position,result.First,0,(double)f.RateDenominator/f.RateNumerator))
                    { displayed=true;_chart.SetXRange(0,(double)(result.End-result.First)*f.RateDenominator/f.RateNumerator); }
                    else { _chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);_chart.ClearLine(0);_chart.ClearLine(1); }
                }
                else { _chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);_chart.ClearLine(0);_chart.ClearLine(1); }
                _chart.SetLineVisible(0,(xyEnabled && result.XyOk) || (displayed && show0));
                _chart.SetLineVisible(1,displayed && show1);
                bool showCh2=displayed && s.Channels==3 && show2;
                if(!showCh2)_chart.ClearLine(2);
                _chart.SetLineVisible(2,showCh2);
                bool showTrigger=displayed && triggerEnabled && result.TriggerOk;
                double triggerSeconds=showTrigger ? (double)(result.TriggerSample-result.First)*result.Frame.RateDenominator/result.Frame.RateNumerator : 0;
                _chart.SetTriggerTimeGuide(showTrigger,triggerSeconds,showTrigger ? "T CH"+triggerChannel+(triggerDirection==0?" ↑":" ↓") : null);
                if(displayed && result.MathOk)
                {
                    Array.Copy(result.MathX,_mathPlotX,_mathPlotX.Length);Array.Copy(result.MathY,_mathPlotY,_mathPlotY.Length);
                    _chart.SetLineVisible(3,true);_chart.SetLiveXyData(3,_mathPlotX,_mathPlotY);
                }
                else { _chart.ClearLine(3);_chart.SetLineVisible(3,false); }
                // The FFT visibility toggle may have changed while the query ran.
                // Never restore a spectrum the user just hid.
                fftEnabled=_fftEnable.IsChecked==true;
                // The analyzer's array is worker-owned and reused; the chart retains
                // this separate UI-owned array after SetLineData returns.
                RawStreamingFftSnapshotV2 liveSpectrum=default(RawStreamingFftSnapshotV2);
                bool liveCopied=s.LiveFft!=null && s.LiveFft.TryCopy(_fftPlot,out liveSpectrum);
                bool liveReady=liveCopied && liveSpectrum.Ready && s.LiveFftWorker.Failure==null;
                if(fftEnabled && liveReady)
                {
                    double binHz=(double)liveSpectrum.RateNumerator/(liveSpectrum.RateDenominator*1024.0);
                    _fftChart.SetLineData(0,_fftPlot,1.0/binHz,_fftPlot.Length);
                }
                else if(fftEnabled && s.LiveFft==null && result.FftOk)
                {
                    Array.Copy(result.Spectrum,_fftPlot,_fftPlot.Length);
                    _fftChart.SetLineData(0,_fftPlot,1.0/result.BinHz,_fftPlot.Length);
                }
                else _fftChart.ClearLine(0);
                string error=s.Acquisition.Failure!=null ? " · ingest error: "+s.Acquisition.Failure.Message : "";
                if(s.ReducerWorker.Failure!=null)error+=" · reducer error: "+s.ReducerWorker.Failure.Message;
                if(s.Recorder!=null && s.Recorder.Failure!=null)error+=" · recorder error: "+s.Recorder.Failure.Message;
                if(s.TriggerMonitorWorker!=null && s.TriggerMonitorWorker.Failure!=null)error+=" · stream trigger monitor error: "+s.TriggerMonitorWorker.Failure.Message;
                if(s.LiveFftWorker!=null && s.LiveFftWorker.Failure!=null)error+=" · live FFT worker error: "+s.LiveFftWorker.Failure.Message;
                RawLedgerSnapshotV2 ledger;string ledgerText=s.Acquisition.LiveLedger.TryRead(out ledger)
                    ? " · ingested data "+ledger.Data+" · observed G gaps "+(ledger.ImplicitGap+ledger.ExplicitGap)+" · missing seq "+ledger.MissingSequences+" · observed grid conserved "+(ledger.GridConserved?"yes":"NO")
                    : " · ledger snapshot busy";
                if(s.Acquisition.LiveLedger.TryRead(out ledger))
                {
                    double now=s.MetricsClock.Elapsed.TotalSeconds,elapsed=now-s.MetricsAt;
                    if(elapsed>=1.0)
                    {
                        double inputRate=(ledger.Data-s.MetricsData)/elapsed;
                        int renders=_chart.TakeRenderCount();double drawMs=_chart.TakeDrawMaxMs();
                        s.Metrics=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "measured ingest {0:F2} MS/s/ch · WPF plot {1:F1} renders/s · plot CPU max {2:F2} ms · build/analysis {3:F2} ms (latest) · frames {4}",
                            inputRate/1000000.0,renders/elapsed,drawMs,result.QueryMs,ledger.PublishedSegments);
                        RawRenderTimingSnapshotV2 timing=_chart.GetRawRenderTiming();
                        string timingDelay=timing.Callbacks>timing.ClockErrors
                            ? string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0:F2}/{1:F2} ms",timing.MeanMs,timing.MaxMs) : "unavailable";
                        s.Metrics+=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            " · raw handoff→plot callback end mean/max {0} ({1} callbacks; {2} accepted; {3} superseded; {4} cancelled; pending {5}; clock errors {6}; conserved {7}; not GPU presentation)",
                            timingDelay,timing.Callbacks,timing.Accepted,timing.Superseded,timing.Cancelled,timing.Pending?"yes":"no",timing.ClockErrors,timing.Conserved?"yes":"NO");
                        if(result.Ok)
                        {
                            ulong reducedEnd=result.Frame.FirstSample+result.Frame.Count;
                            s.Metrics+=" · reducer lag "+(ledger.Next>reducedEnd ? ledger.Next-reducedEnd : 0)+" samples/ch";
                        }
                        if(s.Synthetic!=null)s.Metrics+=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            " · synthetic pacing debt {0:F3} Msamples/ch",s.Synthetic.PaceDebtSamples/1000000.0);
                        s.MetricsData=ledger.Data;s.MetricsAt=now;
                    }
                }
                RawConsumerProgressSnapshotV2 consumer;
                string consumerText;
                if(s.ReducerWorker.Progress.TryRead(out consumer))
                {
                    consumerText=" · reducer transfer "+(s.ReducerWorker.UsesOwnedBufferTransfer?"owned buffer exchange":"payload copy")+" · reducer grid data/ch "+consumer.Data+" / explicit gap "+consumer.ExplicitGap+" / unavailable "+consumer.Unavailable+
                        " · unavailable ranges "+consumer.SkipRanges+" (source gap or eviction/skip) · reducer grid conserved "+(consumer.GridConserved?"yes":"NO");
                    if(consumer.SkipRanges!=0)consumerText+=" · latest unavailable ["+consumer.LastSkip.First+", "+consumer.LastSkip.End+")";
                }
                else consumerText=" · reducer progress snapshot busy";
                string recordText=" · recording off";
                if(s.Recorder!=null)
                {
                    RawRecorderSnapshotV2 r=s.Recorder.GetSnapshot();
                    recordText=" · recorder policy "+(s.ProtectedRecording?"protected host retention; source may lose upstream":"drop on full")+
                        " · queue waits "+r.QueueWaits+" · retention retries "+s.Acquisition.Store.RetentionRefusals+
                        " · recorder stream-written data/gap per ch "+r.WrittenData+"/"+r.WrittenGap+" · queued data/gap "+r.QueuedData+"/"+r.QueuedGap+
                        " · recorder enqueued owned/copied frames "+r.OwnedEnqueued+"/"+r.CopiedEnqueued+
                        " · record dropped data/gap "+r.DroppedData+"/"+r.DroppedGap+" · record unavailable "+r.Unavailable+
                        " · recorder observed grid conserved "+(r.GridConserved?"yes":"NO")+" (not disk durability)";
                }
                string shadowText=" · shadow check off";
                if(s.Shadow!=null)
                {
                    var shadowSnapshot=s.Shadow.GetSnapshot();
                    shadowText=" · sampled raw/reducer checks matched/mismatch/unavailable "+shadowSnapshot.Matched+"/"+shadowSnapshot.Mismatched+"/"+shadowSnapshot.Unavailable+
                        " · shadow stats-matched samples/ch "+shadowSnapshot.MatchedSamplesPerChannel+" · shadow idle polls "+shadowSnapshot.IdlePolls;
                    if(shadowSnapshot.HasAttempt)shadowText+=" · shadow last "+shadowSnapshot.LastResult+" seq "+shadowSnapshot.LastSequence+" G ["+shadowSnapshot.LastFirst+", "+shadowSnapshot.LastEnd+") "+
                        shadowSnapshot.LastSamples+" samples/ch, "+shadowSnapshot.LastMilliseconds.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" ms";
                    if(shadowSnapshot.Mismatched>0)shadowText+=" · FIRST SHADOW MISMATCH seq "+shadowSnapshot.FirstMismatchSequence+" CH"+shadowSnapshot.FirstMismatchChannel+" bucket "+(shadowSnapshot.FirstMismatchBucket==-2?"whole-window aggregate":shadowSnapshot.FirstMismatchBucket.ToString());
                    if(shadowSnapshot.Failure!=null)shadowText+=" · SHADOW ERROR: "+shadowSnapshot.Failure.Message;
                    shadowText+=" (bounded sampled statistics, not full-run integrity)";
                }
                string monitorText=" · stream edge monitor off";
                if(s.TriggerMonitor!=null)
                {
                    RawStreamingTriggerSnapshotV2 t;var cfg=s.TriggerMonitorSettings;
                    monitorText=" · independent stream monitor CH"+cfg.Channel+" "+cfg.Direction+" level "+cfg.Level+" ±"+cfg.Hysteresis+" holdoff "+cfg.Holdoff+" samples (settings captured at Start): ";
                    if(!s.TriggerMonitor.TryGetSnapshot(out t))monitorText+="snapshot busy";
                    else {
                        monitorText+="events "+t.Events+", recent history overwritten "+t.Overwritten+", examined "+t.Observed+", budget skipped "+t.BudgetSkipped+", unavailable "+t.Unavailable+", explicit gap "+t.ExplicitGap;
                        if(t.HasEvent)monitorText+=", latest event G "+t.LastEvent;
                        monitorText+=" (not a capture trigger or full-stream coverage)";
                    }
                }
                string replayText="";
                if(s.Playback!=null)
                {
                    RawPlaybackSnapshotV2 replaySnapshot=s.Playback.GetSnapshot();
                    replayText=" · file replay missing data/gap/unavailable (after start) "+replaySnapshot.DroppedData+"/"+replaySnapshot.DroppedGap+"/"+replaySnapshot.Unavailable+
                        " · file footer "+(replaySnapshot.FooterRead?"read (not source completeness)":"not yet validated");
                    if(replaySnapshot.FooterRead)replayText+=" · file missing tail ["+replaySnapshot.Tail.Start+", "+replaySnapshot.Tail.End+")";
                    var seek=s.Playback.SeekInfo;
                    if(seek.HasValue) {
                        var info=seek.Value;
                        replayText+=" · linear start requested G "+info.RequestedG+", frame ["+info.FrameFirst+", "+info.FrameEnd+") seq "+info.Sequence+
                            (info.SelectedIsGap?" (explicit gap)":"")+" · prior scanned frames "+info.EarlierFrames+"; prior file missing data/gap/unavailable "+
                            info.EarlierDroppedData+"/"+info.EarlierDroppedGap+"/"+info.EarlierUnavailable+" (before replay start)";
                    }
                }
                _status.Text="EXPERIMENTAL · "+(s.Playback!=null?"ENFRAW3 read-only replay (source provenance unverified)":s.Tcp?"TCP peer identity unverified (may be synthetic)":"periodic synthetic render load, not ADC")+" · "+s.Acquisition.State+replayText+ledgerText+" · produced unknown · reduced frames "+s.Reduced.ReducedFrames+
                    " · reducer unavailable grid samples "+s.Reduced.UnavailableGridSamples+" · store evictions "+s.Acquisition.Store.EvictedSegments+
                    consumerText+recordText+shadowText+monitorText+(frozen?" · FROZEN VIEW (acquisition continues; retention can expire)":" · live view")+
                    " · source tail unverified · "+s.Channels+" channels · "+(s.Width==1?"int8":"int16")+" raw codes / "+(s.Width==1?"32":"8192")+" base codes/div (channel scale/position affect display only; math uses base scale)"+
                    (result.Ok ? " · visible G ["+result.First+", "+result.End+") · requested history offset "+offsetMs+" ms · actual offset "+(result.LiveEnd-result.End)+" samples/ch" : (result.HistoryUnavailable ? (frozen?" · frozen history expired or offset outside captured interval":" · requested history no longer retained") : (result.TriggerUnavailable ? " · software trigger unavailable: no confirmed edge or insufficient/evicted/gapped search window" : " · no display window")))+
                    (result.WindowCapped ? " · requested window capped at 2147483647 samples" : "")+
                    (result.WindowRounded ? " · window rounded to one sample" : "")+
                    (result.Ok ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        " · visible CH0 mean {0:F2}, RMS {1:F2}, pk-pk {2}, missing {3}; CH1 mean {4:F2}, RMS {5:F2}, pk-pk {6}, missing {7}",
                        result.Ch0.Mean,result.Ch0.Rms,result.Ch0.Count==0 ? 0 : result.Ch0.Max-result.Ch0.Min,result.Ch0.Missing,
                        result.Ch1.Mean,result.Ch1.Rms,result.Ch1.Count==0 ? 0 : result.Ch1.Max-result.Ch1.Min,result.Ch1.Missing) : "")+
                    (result.Ok && s.Channels==3 ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        " · CH2 mean {0:F2}, RMS {1:F2}, pk-pk {2}, missing {3}",result.Ch2.Mean,result.Ch2.Rms,
                        result.Ch2.Count==0?0:result.Ch2.Max-result.Ch2.Min,result.Ch2.Missing) : "")+
                    (s.LiveFft!=null ? (!liveCopied ? " · independent live FFT snapshot busy" :
                        " · independent live FFT CH0 (not view/freeze): transforms "+liveSpectrum.Transforms+", throttled frames "+liveSpectrum.ThrottledFrames+
                        ", copied CH0 samples "+liveSpectrum.Observed+", skipped frame prefixes "+liveSpectrum.SkippedPrefix+", unavailable "+liveSpectrum.Unavailable+", explicit gap "+liveSpectrum.ExplicitGap+", observed grid conserved "+(liveSpectrum.GridConserved?"yes":"NO")+
                        (liveReady ? " · FFT G ["+liveSpectrum.First+", "+liveSpectrum.End+") latest worker end "+liveSpectrum.LastEnd+
                            (double.IsNaN(liveSpectrum.PeakHz)?"; no non-DC peak":string.Format(System.Globalization.CultureInfo.InvariantCulture,"; peak {0:F2} Hz, {1:F2} raw-code amplitude",liveSpectrum.PeakHz,liveSpectrum.PeakCodes)) : " · no valid live spectrum")+
                        (fftEnabled ? " · live FFT chart enabled" : " · live FFT chart hidden; worker running")) :
                     (fftEnabled ? (result.FftOk ? (double.IsNaN(result.PeakHz) ? " · FFT CH0: no non-DC peak" : string.Format(System.Globalization.CultureInfo.InvariantCulture," · FFT CH0 peak {0:F2} Hz, {1:F2} raw-code amplitude (rectangular)",result.PeakHz,result.PeakCodes)) : " · FFT unavailable: insufficient/evicted/gapped window") : " · FFT off"))+
                    (xyEnabled ? (result.XyOk ? " · XY CH0/CH1: 1024 synchronized raw points (uses channel scale/position; visibility ignored)" : " · XY unavailable: incomplete visible raw window") : "")+
                    (cycleEnabled ? (result.CycleOk ? (result.Cycle.CompleteCycles==0 ? " · CH0: no complete threshold cycles" : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        " · CH0 zero-cross {0:F2} Hz, duty {1:F1}% ({2} complete cycles)",result.Cycle.FrequencyHz,result.Cycle.DutyPercent,result.Cycle.CompleteCycles)) : " · CH0 frequency/duty unavailable: incomplete raw window") : "")+
                    (mathMode>0 ? (xyEnabled ? " · math hidden in XY mode" : (displayed && result.MathOk ? " · math "+(mathMode==1?"CH0+CH1":"CH0-CH1")+": final 1024 raw points only" : " · math unavailable: incomplete raw window")) : "")+
                    (triggerEnabled && result.TriggerOk ? " · software trigger CH"+triggerChannel+" "+(triggerDirection==0?"rising":"falling")+" level "+triggerLevel+" ±"+triggerHysteresis+" codes, G "+result.TriggerSample+
                        " at "+triggerPosition+"% (search "+triggerSearch+" samples; no hardware trigger/holdoff)" : "")+
                    (phaseEnabled ? (result.PhaseOk ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        " · CH1 vs CH0 zero-edge phase {0:F1}° (positive = CH1 later)",result.PhaseDegrees) : " · zero-edge phase unavailable: incomplete window or unstable/mismatched cycles") : "")+
                    (cursorEnabled ? (result.CursorOk ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        " · numeric cursors G {0}/{1}, Δt {2:G6} s; A CH0/CH1 {3}/{4}, B {5}/{6} codes; A sum/diff {7}/{8} codes (intervening gaps unchecked)",
                        result.Cursor.A,result.Cursor.B,result.Cursor.DeltaSeconds,result.Cursor.A0,result.Cursor.A1,result.Cursor.B0,result.Cursor.B1,
                        (int)result.Cursor.A0+result.Cursor.A1,(int)result.Cursor.A0-result.Cursor.A1) : " · numeric cursor endpoint unavailable/evicted/gapped") : "")+
                    error+"\n"+s.Metrics+" · requested "+s.Acquisition.Descriptor.Request.RateNumerator+" samples/s/ch\n"+s.Capacity;
            }
            catch(Exception ex) {if(_session==s && !_stopping) {_chart.CancelRawRenderTiming();_chart.SetTriggerTimeGuide(false,0,null);_chart.ClearLine(0);_chart.ClearLine(1);_chart.ClearLine(2);_chart.SetLineVisible(2,false);_chart.ClearLine(3);_chart.SetLineVisible(3,false);_fftChart.ClearLine(0);_status.Text="Display failed: "+ex.Message;}}
            finally {_queryTask=null;_rendering=false;}
        }
    }
}
