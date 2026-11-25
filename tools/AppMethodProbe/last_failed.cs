
using SG = Enf.OcsFFT.Core.Signals;
using System;using System.Collections.Generic;using System.Globalization;using System.IO;
using TriggerCoupling = Enf.OcsFFT.Core.Signals.TriggerCoupling;
using MaskEventLog = Enf.OcsFFT.Core.Signals.MaskEventLog;
using MaskSegment = Enf.OcsFFT.Core.Signals.MaskSegment;
using ChannelUnits = Enf.OcsFFT.Core.Units.ChannelUnits;
using ChannelQuantity = Enf.OcsFFT.Core.Units.ChannelQuantity;
using AcquisitionStats = Enf.OcsFFT.Core.Signals.AcquisitionStats;
using TriggeredCaptureResult = Enf.OcsFFT.Core.Signals.TriggeredCaptureResult;

class Label{public string Text="";public object Foreground;}
class Check{public bool? IsChecked=true;public bool IsEnabled=true;}
class Button{public object Content;public bool IsEnabled=true;}
class TextBox{public string Text="";}
class Combo{public int SelectedIndex;public object SelectedItem;}
class ItemsHolder{public object ItemsSource;}
class RoutedEventArgs{}
static class Brushes{public static object IndianRed=null,Gray=null;}
static class KnobFormat{public static string Engineering(double v,string u){return v.ToString("0.###")+u;}}

class FakeChart {
  double[] _regionStarts,_regionEnds; string[] _regionLabels; string _regionOwner="";
  public double[] guideYs; public bool GuideVisible; public double GuideX; public string GuideLabel="";
  public double[] regionStarts{get{return _regionStarts;}}
  public string regionOwner{get{return _regionOwner;}}
  public void ClearAll(){ _regionStarts=_regionEnds=null; }
  public void ClearHorizontalGuides(){ guideYs=null; }
  public void InvalidateOverlays(){}
  public void ClearRegionMarkers(){ _regionStarts=_regionEnds=null; _regionLabels=null; _regionOwner=""; }
  public void ClearRegionMarkers(string owner){ if(_regionOwner!=owner) return; ClearRegionMarkers(); }
  public void SetRegionMarkers(double[] s,double[] e,string[] l){ _regionStarts=s;_regionEnds=e;_regionLabels=l;_regionOwner=""; }
#if !BASELINE
  // the ancestor chart has ONE unnamed region family, so the owner overloads
  // are not there and PRELUDE supplies no-owner shims instead.
  public void SetRegionMarkers(string owner,double[] s,double[] e,string[] l){ SetRegionMarkers(s,e,l); }
  public void ClearRegionMarkers(string owner){ ClearRegionMarkers(); }
#endif
  public void SetRegionMarkers(string owner,double[] s,double[] e,string[] l){ _regionStarts=s;_regionEnds=e;_regionLabels=l;_regionOwner=owner??""; }
  public void SetHorizontalGuides(double[] y,string[] l,bool[] a){ guideYs=y; }
  public void SetTriggerTimeGuide(bool v,double x,string l){ GuideVisible=v;GuideX=x;GuideLabel=l??""; }
  public void SetParametricData(int line,double[] x,double[] y){}
  public void ClearPointMarkers(string owner){}
  public void ClearLine(int maskOverlayLine){}
  public bool TryGetVisibleYRange(out double lo,out double hi){ lo=-4;hi=4;return true; }
}
class Measure{public int Resets;public void Reset(){Resets++;}
             public void Add(double[] w){} public void Add(double a,double b){}}

class TrendStub{public void ClearAll(){}} class Ring{public int Cleared;public void Clear(){Cleared++;}}
class MaskPolicy{public int TotalVerdicts,FailVerdicts;public void Reset(){TotalVerdicts=0;FailVerdicts=0;}}
class CaptureStub{public double SampleRateHz=1000;public double[] Samples={1.0,2.0};}
class HistoryEntry{public int Id=1;public string Label="h";public double SampleRateHz=1000;
                   public double[][] Channels={ new double[4] };}

class Card {
  public FakeChart ScopeChart=new FakeChart(); public TrendStub ScopeTrendChart=new TrendStub();
  public Label MaskStatusText=new Label(),StatsReadoutText=new Label(),ConfigHint=new Label(),
               DeepMeasureSummary=new Label(),SearchStatusText=new Label();
  public Check MaskCheck=new Check();
  public Button RefAButton=new Button(),RefButton=new Button();
  public TextBox MaskSegmentsBox=new TextBox();
  public Combo MaskChannelCombo=new Combo(),TrigTypeCombo=new Combo(),TrigChannelCombo=new Combo();
  public ItemsHolder DeepMeasureList=new ItemsHolder();
  public double[] _vdiv={.5,.5},_position={0,0};
  public int[] _chanCfgIndex={0,1};
  public bool _uiReady=true,_triggerMode=true,_displayHold=false,_running=false,_deepWindowFullRate;
  public double _trigLevel=.5,_trigBand=0,_trigLower=.1,_trigUpper=.9;
  public int _trigType=0,_trigChannel=0,_shDataChannel=1,_nthEdgeCount=2,_deepGeneration,_searchGeneration;
  public double _shDataLevel=.5,_cmbLevelA=.5,_cmbLevelB=.5;
  public bool _trigMarkerOn,_deepResultOwned; public string _trigLevelTraceNote;
  public double xpos,centre;
  public List<SG.MaskSegment> _maskSegments=new List<SG.MaskSegment>();
  public bool _maskValid; public string _maskParseError="";
  public string _maskOverlaySignature="";
  public Queue<string> _maskSaveQueueR67=new Queue<string>();
  public object _maskSaveGateR67=new object(); public bool _maskSaveWorkerRunningR67;
  public const int MaskOverlayLine=2;
  public const string MaskRegionOwner="scope.mask";
  public static readonly double[] NoGuideValues=new double[0];
  public static readonly string[] NoGuideLabels=new string[0];
  public static readonly bool[] NoGuideAbove=new bool[0];
  public SG.ScopeChannel[] _chanCfg={new SG.ScopeChannel(),new SG.ScopeChannel()};
  public SG.MaskEventLog _maskEvents=new SG.MaskEventLog();
  public TriggerCoupling _trigCoupling; public int DisplayMode;
  public AcquisitionStats[] _acqStats={new AcquisitionStats(),new AcquisitionStats()};
  public Ring[] _trendRing={new Ring(),new Ring()};

  public MaskPolicy _maskPolicy=new MaskPolicy();
  public Measure[] _measurements={new Measure(),new Measure()};
  public object _historySidecarGate=new object();
  public Dictionary<int,int[]> _historyChannelMap=new Dictionary<int,int[]>();
  public Dictionary<int,int> _historyTriggerOffsets=new Dictionary<int,int>();
  public Dictionary<int,double> _historyGroupCenters=new Dictionary<int,double>();
  public string[] _sources={"a","b"};
  public double _activeSampleRate=1000,_displayGroupCenterSeconds=0;
  public string _runAcqCensusToken="",_lastTriggerStatus="",_rollingFrozenTraceNote;
  public CaptureStub _loadedCapture;
  public double[][] _deepWindow={null,null},_frozenRecord={null,null};
  public int[] _frozenDrawnStart={0,0}; public long _deepWindowFileStart=-1;
  public double[] _deepWindowFileSamples; public double _deepWindowFileRate;
  public bool _maskHasTriggerOrigin,_liveSearchActive,_searchHasDisplayedResult;
  public string _searchCriteria;
  public double[] _refA; public int _refAState; public bool _refAExpired,_refSparseProtected;
  public int _refSparseHiddenBuckets,_refSparseEdgeBreakBuckets;
  public double[] _refSamples; public long[] _refIndices; public int[] _refSeams;
  public double _refFs; public string _refName,_refTriggerNote,_refDisplayNote;
  public string _fileTraceNote,_zoomTraceNote,_mathTraceNote,_loadedFileName,_loadedBigPath;
  public long _loadedBigCount; public object _loadedBigHeader;
  public double[] _regionStarts,_regionEnds; public string[] _regionLabels; public string _regionOwner="";
  public void InvalidateOverlays(){}
  public bool IsLazyFileCapture{get{return false;}}
  public void ValidateFileMathWindow(CaptureStub owner,double[] win,double[] src,long start,double rate,bool lazy){}
  public void InvalidateSearchForNewWindow(){} public void RetireDeepMeasureForNewOwner(){}
  public void UpdateSearchLiveBadge(){} public void UpdateTraceNotices(){}
  public void UpdateMaskRunStats(){} public void UpdateMaskActionFeed(){}
  public void Stop(string r){} public void ResetDisplayBuffers(){}

  public void RetireFileViewJobs(){} public void RetireReferenceRead(){} public void BeginLiveView(){}
  public void ShowHistoryChannels(double[][] w){} public void ShowGoControls(bool v){}
  public void DisplayTriggered(TriggeredCaptureResult r,bool requireRunning,object producer,object fe,long epoch){}
  public void UpdateStatus(){} public string FormatFrequency(double f){return "1 k";}
  public double VdivOf(int ch){return _vdiv[ch];} public double PositionOf(int ch){return _position[ch];}
  public double XPosSeconds(int ch){return xpos;} public double GraticuleHalfDivisions=4.0;
  public bool AutoScaleY;
  public double MaskScreenOffset(int ch){return xpos+centre;}
  public void SetReadout(Label l,string t){} public bool TryReadTriggerText(int t,out double v){v=0;return false;}
  public void DrawMaskBandsPublic(){DrawMaskBands();}
  public void OnClear(){
            
            _liveSearchActive = false;
            
            _searchHasDisplayedResult = false;
            _searchCriteria = null;
            ScopeChart.ClearAll();
            _maskOverlaySignature = ""; // ClearAll also retires the mask geometry.
            // R667: ClearAll retires traces, points and regions — NOT the
            // panel's own guides. The trigger level guide, its hysteresis
            // pair and the "TRIG 0s" line are chart state owned here, and
            // an empty graticule wearing a 2.5 V threshold and a trigger
            // origin is the panel claiming a capture it no longer has.
            ScopeChart.ClearHorizontalGuides();
            ScopeChart.SetTriggerTimeGuide(false, 0.0, string.Empty);
            _trigMarkerOn = false;
            _trigLevelTraceNote = null;
            
            
            ResetAcquisitionMeters();
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].Reset();
            }
            // R667: An empty graticule has no mask episodes, no logged
            // verdicts and no acquisition population. They belonged to the
            // capture Clear just discarded; the next run starts its own
            // bookkeeping (the same three resets Run installs).
            _maskPolicy.Reset();
            _maskEvents = new MaskEventLog();
            
            
            // Clear retires both reference owners, not only the file-backed
            // line. Otherwise a later capture can resurrect an old Ref A.
            _refA = null;
            _refAState = 0;
            _refAExpired = false;
            if (RefAButton != null) RefAButton.Content = "Ref A";
            }

public void ClearMaskOverlay(string note)
        {
            if (ScopeChart != null)
            {
                ScopeChart.ClearLine(MaskOverlayLine);
                ScopeChart.ClearPointMarkers("scope.mask-fail");
                ScopeChart.ClearRegionMarkers(MaskRegionOwner);
            }
            _maskOverlaySignature = "";
            if (MaskStatusText != null)
            {
                MaskStatusText.Text = note;
                MaskStatusText.Foreground = Brushes.Gray;
            }
        }
public void DrawMaskBands()
        {
            if (ScopeChart == null || _maskSegments.Count == 0) return;
            var starts = new double[_maskSegments.Count];
            var ends = new double[_maskSegments.Count];
            var labels = new string[_maskSegments.Count];
            int ch = MaskChannelCombo != null ? Math.Max(0, MaskChannelCombo.SelectedIndex) : 0;
            double maskX = MaskScreenOffset(ch);
            for (int i = 0; i < _maskSegments.Count; i++)
            {
                starts[i] = _maskSegments[i].StartSeconds + maskX;
                ends[i] = _maskSegments[i].EndSeconds + maskX;
                labels[i] = "mask " + (i + 1);
            }
            // R667: the mask's bands are the MASK's regions. The old call
            // was the chart's unnamed set, so this window's band family and
            // any other region family shared one slot — and the clear path
            // below used ClearRegionMarkers(), which drops whatever was
            // there whoever set it. The family is owned by name now.
            ScopeChart.SetRegionMarkers(MaskRegionOwner, starts, ends, labels);
        }
public void UpdateTriggerLevelMarker()
        {
            if (!_uiReady || ScopeChart == null || _vdiv == null || _position == null || _chanCfg == null) return;   // during InitializeComponent
            if (_running && _displayHold) return;   // AUTO fit or a knob change must not move a frozen guide
            bool wanted = _triggerMode && DisplayMode == 0;
            if (!wanted)
            {
                if (_trigMarkerOn)
                {
                    ScopeChart.SetHorizontalGuides(NoGuideValues, NoGuideLabels, NoGuideAbove);
                    ScopeChart.SetTriggerTimeGuide(false, 0.0, string.Empty);
                    _trigMarkerOn = false;
                }
                if (_trigLevelTraceNote != null)
                {
                    _trigLevelTraceNote = null;
                    UpdateTraceNotices();
                }
                return;
            }
            int ch = Math.Max(0, Math.Min(_vdiv.Length - 1, _trigChannel));
            double vdiv = VdivOf(ch);
            if (!(vdiv > 0)) return;
            string trigUnit = ChannelUnit(ch);
            double posCh = PositionOf(ch);
            double visYMin = -GraticuleHalfDivisions;
            double visYMax = GraticuleHalfDivisions;
            if (AutoScaleY)
            {
                double autoLo, autoHi;
                if (ScopeChart.TryGetVisibleYRange(out autoLo, out autoHi) && autoHi > autoLo)
                {
                    visYMin = autoLo;
                    visYMax = autoHi;
                }
                else
                {
                    visYMin = -1e6;
                    visYMax = 1e6;
                }
            }

            var guideYs = new List<double>(4);
            var guideLabels = new List<string>(4);
            var guideAbove = new List<bool>(4);
            var offScreenMsgs = new List<string>(2);

            Action<double, string, int> addLevelGuide = delegate(double volts, string prefix, int targetCh)
            {
                double vd = VdivOf(targetCh);
                if (!(vd > 0)) return;
                double lDiv = (volts - PositionOf(targetCh)) / vd;
                string u = ChannelUnit(targetCh);
                if (lDiv >= visYMin && lDiv <= visYMax)
                {
                    guideYs.Add(lDiv);
                    guideLabels.Add(prefix + " " + KnobFormat.Engineering(volts, u));
                    guideAbove.Add(lDiv <= 0.5 * (visYMin + visYMax));
                }
                else
                {
                    offScreenMsgs.Add(prefix + " (" + KnobFormat.Engineering(volts, u)
                        + " at " + lDiv.ToString("0.0", CultureInfo.InvariantCulture) + " div on CH"
                        + (targetCh + 1).ToString(CultureInfo.InvariantCulture) + ")");
                }
            };

            switch (_trigType)
            {
                case 0: // Edge
                    addLevelGuide(_trigLevel, "TRIG CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    if (_trigCoupling == TriggerCoupling.NoiseReject && _trigBand > 0)
                    {
                        double hiDiv = (_trigLevel + _trigBand - posCh) / vdiv;
                        double loDiv = (_trigLevel - _trigBand - posCh) / vdiv;
                        if (Math.Abs(hiDiv) <= GraticuleHalfDivisions)
                        {
                            guideYs.Add(hiDiv);
                            guideLabels.Add("+HYST " + KnobFormat.Engineering(_trigLevel + _trigBand, trigUnit));
                            guideAbove.Add(true);
                        }
                        if (Math.Abs(loDiv) <= GraticuleHalfDivisions)
                        {
                            guideYs.Add(loDiv);
                            guideLabels.Add("-HYST " + KnobFormat.Engineering(_trigLevel - _trigBand, trigUnit));
                            guideAbove.Add(false);
                        }
                    }
                    break;
                case 1: // Pulse width
                    addLevelGuide(_trigLevel, "PULSE CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 2: // Window
                    addLevelGuide(_trigLower, "WIN LOW CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    addLevelGuide(_trigUpper, "WIN HIGH CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 3: // Runt
                    addLevelGuide(_trigLower, "RUNT LOW CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    addLevelGuide(_trigUpper, "RUNT HIGH CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 4: // Glitch
                    addLevelGuide(_trigLevel, "GLITCH CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 5: // Timeout
                    addLevelGuide(_trigLevel, "TIMEOUT CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 6: // Nth edge
                    addLevelGuide(_trigLevel, "Nth(" + _nthEdgeCount.ToString(CultureInfo.InvariantCulture)
                        + ") CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 7: // Rise time
                    addLevelGuide(_trigLower, "RISE LOW CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    addLevelGuide(_trigUpper, "RISE HIGH CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 8: // Fall time
                    addLevelGuide(_trigLower, "FALL LOW CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    addLevelGuide(_trigUpper, "FALL HIGH CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 9: // A->B (time)
                case 10: // A->NxB (events)
                    addLevelGuide(_cmbLevelA, "TRIG A CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    addLevelGuide(_cmbLevelB, "TRIG B CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    break;
                case 11: // Setup & hold
                {
                    addLevelGuide(_trigLevel, "CLK CH" + (ch + 1).ToString(CultureInfo.InvariantCulture), ch);
                    int dCh = Math.Max(0, Math.Min(_vdiv.Length - 1, _shDataChannel));
                    addLevelGuide(_shDataLevel, "DATA CH" + (dCh + 1).ToString(CultureInfo.InvariantCulture), dCh);
                    break;
                }
            }

            if (guideYs.Count > 0)
            {
                ScopeChart.SetHorizontalGuides(guideYs.ToArray(), guideLabels.ToArray(), guideAbove.ToArray());
                _trigMarkerOn = true;
            }
            else if (_trigMarkerOn)
            {
                ScopeChart.SetHorizontalGuides(NoGuideValues, NoGuideLabels, NoGuideAbove);
                _trigMarkerOn = false;
            }
            // R667: THE GUIDE NAMED A TIME IT DID NOT KNOW. It was pinned
            // to 0 s with the label "TRIG 0s" while DisplayTriggered builds
            // the trace's origin as -pre/fs + XPos + the decimation group's
            // centre: the trigger instant is XPos + groupCentre, not 0. An
            // X-position knob at 25 ms therefore slid the trace 25 ms right
            // and left the trigger line behind, labelling a sample that is
            // no longer the trigger. The line now rides the same origin the
            // trace does, and says the number it draws.
            double trigGuideSeconds = XPosSeconds(ch) + _displayGroupCenterSeconds;
            if (double.IsNaN(trigGuideSeconds) || double.IsInfinity(trigGuideSeconds))
                trigGuideSeconds = 0.0;
            ScopeChart.SetTriggerTimeGuide(true, trigGuideSeconds,
                Math.Abs(trigGuideSeconds) < 1e-15
                    ? "TRIG 0s"
                    : "TRIG " + KnobFormat.Engineering(trigGuideSeconds, "s"));
            _trigMarkerOn = true;

            string note = offScreenMsgs.Count == 0 ? null
                : "Trigger threshold OFF ±" + GraticuleHalfDivisions.ToString(CultureInfo.InvariantCulture)
                    + " div screen: " + string.Join("; ", offScreenMsgs.ToArray()) + ".";
            if (note != _trigLevelTraceNote)
            {
                _trigLevelTraceNote = note;
                UpdateTraceNotices();
            }
        }
public int RetireMaskSaveQueueR667()
        {
            int dropped = 0;
            lock (_maskSaveGateR67)
            {
                if (_maskSaveQueueR67 != null)
                {
                    dropped = _maskSaveQueueR67.Count;
                    _maskSaveQueueR67.Clear();
                }
                _maskSaveWorkerRunningR67 = false;   // no new job may start a worker after close
            }
            return dropped;
        }
public void ParseMaskSegments()
        {
            _maskSegments.Clear();
            _maskValid = true;
            if (MaskSegmentsBox == null)
            {
                _maskValid = false;
                return;
            }
            int lineNumber = 0;
            foreach (string rawLine in MaskSegmentsBox.Text.Replace("\r\n", "\n").Split('\n'))
            {
                lineNumber++;
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] fields = line.Split(',');
                double start, end, min, max;
                if (fields.Length != 4
                    || !TryParseEngineering(fields[0], out start)
                    || !TryParseEngineering(fields[1], out end)
                    || !TryParseEngineering(fields[2], out min)
                    || !TryParseEngineering(fields[3], out max))
                {
                    _maskValid = false;
                    _maskParseError = "line " + lineNumber
                        + ": expected 'start, end, min, max' — four comma-separated numbers (u/m/k suffixes ok).";
                    return;
                }
                if (!(start < end) || !(min <= max))
                {
                    _maskValid = false;
                    _maskParseError = "line " + lineNumber + ": start must be < end and min <= max.";
                    return;
                }
                // R667: A BAND NO SAMPLE CAN WEAR IS NOT A MASK. The
                // constructor checks finiteness and ORDER only, so
                // "1e308, 1e308+1e300, ..." or a band narrower than the
                // smallest representable gap at that time passed as VALID
                // and then judged every sample outside — a green PASS over
                // an empty band, which is the vacuous-verdict failure the
                // mask is supposed to refuse. The editor's own units run
                // 1e-9..1e9; a segment outside that, or a span whose two
                // ends are the same double, cannot be reached by a trace.
                if (Math.Abs(start) > 1e9 || Math.Abs(end) > 1e9
                    || Math.Abs(min) > 1e12 || Math.Abs(max) > 1e12
                    || !(end - start > 0) || !(max - min >= 0))
                {
                    _maskValid = false;
                    _maskParseError = "line " + lineNumber
                        + ": bounds are outside the representable range (|t| <= 1e9 s, |v| <= 1e12) or collapse to a zero-width span — no sample could be judged.";
                    return;
                }
                if (_maskSegments.Count > 0 && start < _maskSegments[_maskSegments.Count - 1].EndSeconds)
                {
                    _maskValid = false;
                    _maskParseError = "line " + lineNumber + ": segments must be ordered and must not overlap.";
                    return;
                }
                _maskSegments.Add(new MaskSegment
                {
                    StartSeconds = start, EndSeconds = end, MinValue = min, MaxValue = max
                });
            }
            if (_maskSegments.Count == 0)
            {
                _maskValid = false;
                _maskParseError = "define at least one segment.";
            }
        }
public string ChannelUnit(int ch)
        {
            if (_chanCfg != null && ch >= 0 && ch < _chanCfg.Length && _chanCfg[ch] != null)
            {
                return ChannelUnits.Normalize(_chanCfg[ch].Unit);
            }
            return "V";
        }
public string DisplayDataUnit(int ch)
        {
            return !_running && _loadedCapture != null ? "V" : ChannelUnit(ch);
        }
public void LoadHistoryEntry(HistoryEntry entry)
        {
            if (_displayHold)
            {
                ConfigHint.Text = "Release HOLD before loading history.";
                return;
            }
            if (_running)
            {
                ConfigHint.Text = "Stop the acquisition to load history entries.";
                return;
            }
            // R665 (audit row "Capture history ring + load"): THE REPLAY
            // TAKES THE SCREEN, SO IT MUST TAKE THE OWNERSHIP TOO. A live
            // start retires the file owner (BeginLiveView, from Run and
            // from Single); a history replay did not, so with a .enfcap
            // still open the screen showed the replayed capture while
            // every owner-keyed consumer still answered about the FILE:
            //   * Export data took CollectExportChannels' first branch
            //     (!_running && _loadedCapture != null) and wrote the
            //     whole file to disk, labelled "file (payload checksum
            //     verified when loaded) <name>" — the operator exported
            //     something that was not on the screen;
            //   * Mark all took the file branch and computed its seams
            //     from the FILE's gap table against the replayed window,
            //     resetting the trigger at sample positions that mean
            //     nothing in that window (or refusing outright);
            //   * Deep measure and Go kept indexing the file.
            // The replay is a new data owner exactly like a live start.
            BeginLiveView();
            var windows = new double[_sources.Length][];
            int[] map;
            int offset;
            double savedCentre;
            lock (_historySidecarGate)
            {
                if (!_historyChannelMap.TryGetValue(entry.Id, out map)) map = new int[0];
                if (!_historyTriggerOffsets.TryGetValue(entry.Id, out offset)) offset = -1;
                if (!_historyGroupCenters.TryGetValue(entry.Id, out savedCentre)) savedCentre = 0;
            }
            for (int i = 0; i < entry.Channels.Length && i < map.Length; i++)
            {
                int ch = map[i];
                if (ch >= 0 && ch < windows.Length) windows[ch] = entry.Channels[i];
            }
            ShowHistoryChannels(windows); // saved channels win over the last run's hidden lines
            _displayGroupCenterSeconds = savedCentre; // older entry: do not borrow last live D
            _activeSampleRate = entry.SampleRateHz;
            _runAcqCensusToken = "";   // R282am: a replay carries no live acquisition law
            // R667: THE REPLAY IS A NEW EXPERIMENT. BeginLiveView retires
            // the FILE owner, but the run's own meters, statistics strip,
            // trend ring, mask policy counters and logged mask events are
            // per-RUN state and used to survive: after Clear, history load
            // left the previous run's Vpp population in the strip and its
            // mask verdict counters in «run: N windows», so a replay's
            // first verdict continued a run that had ended. Reset them to
            // the same clean slate Run/Clear install.
            ResetAcquisitionMeters();
            _maskPolicy.Reset();
            _maskEvents = new MaskEventLog();
            UpdateMaskRunStats();
            UpdateMaskActionFeed();
            // R665: -1 IS THE CONTAINER'S "NO TRIGGER" SENTINEL, and the
            // replay used to flatten it into a claim. The session writer
            // stores TriggerIndex = -1 for a capture that carries no
            // trigger (OnSaveSession's own fallback), the reader hands
            // that -1 straight back, and this result then declared
            // Triggered = true with TriggerIndexInWindow = -1, which
            // DisplayTriggered clamps to 0. Everything downstream that
            // says "t=0 is the trigger point" — the mask's R256 origin
            // note, the cursors, the frozen record's pre-trigger — was
            // then asserting a trigger the stored capture had explicitly
            // denied having. A replay may not invent provenance.
            bool replayTriggered = offset >= 0;
            var result = new TriggeredCaptureResult
            {
                Windows = windows,
                Triggered = replayTriggered,
                TriggerIndexInWindow = replayTriggered ? offset : 0,
                Examined = entry.Channels[0].Length
            };
            DisplayTriggered(result, false, null, null, -1L);
            _lastTriggerStatus = "HISTORY #" + entry.Id.ToString(CultureInfo.InvariantCulture)
                + " · " + entry.Label + " · " + FormatFrequency(entry.SampleRateHz)
                + (replayTriggered ? "" : " · no trigger recorded (t=0 is the window start)");   // R665
            UpdateStatus();
        }
public void SetFileMeasurementWindow(double[] view, long retainedStart)
        {
            // A file view is a new owner; do not inherit a previous live
            // trigger flag. This format does not prove a trigger origin.
            _maskHasTriggerOrigin = false;
            _rollingFrozenTraceNote = null;
            _displayGroupCenterSeconds = 0; // an .enfcap is not the last live decimation group
            RetireDeepMeasureForNewOwner();
            InvalidateSearchForNewWindow();
            for (int ch = 0; ch < _deepWindow.Length; ch++)
            {
                _deepWindow[ch] = null;
                _frozenRecord[ch] = null;
                _frozenDrawnStart[ch] = 0;   // R665
            }
            _deepWindow[0] = view;
            _deepWindowFullRate = view != null && view.Length > 0;
            _deepWindowFileStart = _deepWindowFullRate ? retainedStart : -1;
            _deepWindowFileSamples = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.Samples : null;
            _deepWindowFileRate = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.SampleRateHz : 0;
            for (int ch = 0; ch < _measurements.Length; ch++) _measurements[ch].Reset();
            // R667: the acquisition strip and the trend ring are per-RUN
            // statistics ("Vpp … since Run"). A file view installed its own
            // meter window but left the previous LIVE run's population and
            // its text strip on screen, so «CH1 Vpp 1.02±0.01 [1.00..1.04]
            // n=240 since Run» sat beside a replay that never ran.
            ResetAcquisitionMeters();
            if (_deepWindowFullRate)
            {
                try
                {
                    ValidateFileMathWindow(_loadedCapture, view, _deepWindowFileSamples,
                        _deepWindowFileStart, _deepWindowFileRate, IsLazyFileCapture);
                    _measurements[0].Add(view);
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
                {
                    // Do not create periods across declared missing file data.
                    // The primary trace notice explains the withheld meter.
                }
            }
        }
public void ResetAcquisitionMeters()
        {
            if (StatsReadoutText != null) StatsReadoutText.Text = "No acquisition statistics yet.";
            if (ScopeTrendChart != null) ScopeTrendChart.ClearAll();
            if (_acqStats != null)
            {
                for (int ch = 0; ch < _acqStats.Length; ch++)
                {
                    _acqStats[ch] = new AcquisitionStats();
                }
            }
            if (_trendRing != null)
            {
                for (int ch = 0; ch < _trendRing.Length; ch++)
                {
                    if (_trendRing[ch] != null) _trendRing[ch].Clear();
                }
            }
        }
public static bool TryParseEngineering(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            string t = text.Trim();
            if (t.Length == 0) return false;
            double scale = 1.0;
            char last = t[t.Length - 1];
            if (last == 'n') { scale = 1e-9; t = t.Substring(0, t.Length - 1); }
            else if (last == 'u') { scale = 1e-6; t = t.Substring(0, t.Length - 1); }
            else if (last == 'm') { scale = 1e-3; t = t.Substring(0, t.Length - 1); }
            else if (last == 'k') { scale = 1e3; t = t.Substring(0, t.Length - 1); }
            if (t.Length == 0) return false;
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
            value *= scale;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
public void SetRegionMarkers(double[] starts, double[] ends, string[] labels)
        {
            _regionStarts = starts != null ? (double[])starts.Clone() : new double[0];
            _regionEnds = ends != null ? (double[])ends.Clone() : new double[0];
            _regionLabels = labels != null ? (string[])labels.Clone() : new string[0];
            _regionOwner = string.Empty;   // R667: an unnamed set is nobody's family
            InvalidateOverlays();
        }
public void ClearRegionMarkers()
        {
            _regionStarts = new double[0];
            _regionEnds = new double[0];
            _regionLabels = new string[0];
            _regionOwner = string.Empty;
            InvalidateOverlays();
        }
public void SetRegionMarkers(string owner, double[] starts, double[] ends, string[] labels)
        {
            SetRegionMarkers(starts, ends, labels);
            _regionOwner = owner ?? string.Empty;
        }
public void ClearRegionMarkers(string owner)
        {
            if (!string.Equals(_regionOwner, owner ?? string.Empty, StringComparison.Ordinal)) return;
            ClearRegionMarkers();
        }
}

class P {
  static void Check(bool b,string m){ if(!b) throw new Exception(m); }
  static int Main(){
    // 100-189: the mask's clear leaves a foreign region family alone.
    var a=new Card();
    a.ScopeChart.SetRegionMarkers("other.window",new[]{0.0},new[]{1.0},new[]{"x"});
    a.ClearMaskOverlay("off");
    int foreign=a.ScopeChart.regionStarts==null?0:a.ScopeChart.regionStarts.Length;
    string owner=a.ScopeChart.regionOwner;
    var b2=new Card();
    b2._maskSegments.Add(new SG.MaskSegment{StartSeconds=0,EndSeconds=1,MinValue=-1,MaxValue=1});
    b2.DrawMaskBandsPublic();
    bool maskOwned=b2.ScopeChart.regionOwner=="scope.mask";
    b2.ClearMaskOverlay("off");
    int ownLeft=b2.ScopeChart.regionStarts==null?0:b2.ScopeChart.regionStarts.Length;

    // 100-190 / 195: Clear retires the panel guides, the mask run, the meters.
    var c=new Card();
    c.ScopeChart.SetTriggerTimeGuide(true,0.0,"TRIG 0s");
    c.ScopeChart.SetHorizontalGuides(new[]{2.0},new[]{"TRIG 2 V"},new[]{true});
    c._trigMarkerOn=true; c._trigLevelTraceNote="note";
    c._maskPolicy.TotalVerdicts=12; c._acqStats[0].Add(1.0);
    c._refA=new[]{1.0}; c._refAState=2;
    c.OnClear();
    bool guidesGone=!c.ScopeChart.GuideVisible&&(c.ScopeChart.guideYs==null||c.ScopeChart.guideYs.Length==0);
    bool flagGone=!c._trigMarkerOn&&c._trigLevelTraceNote==null;
    int verdicts=c._maskPolicy.TotalVerdicts; int acq=(int)c._acqStats[0].Count;
    int refState=c._refAState; bool refGone=c._refA==null;

    // 100-186: the trigger-time guide rides the drawn origin.
    var g=new Card(); g._triggerMode=true; g._uiReady=true; g.xpos=.025; g.centre=0.0;
    g.UpdateTriggerLevelMarker();
    double gx=g.ScopeChart.GuideX; string gl=g.ScopeChart.GuideLabel; bool gvis=g.ScopeChart.GuideVisible;
    var g0=new Card(); g0._triggerMode=true; g0._uiReady=true;
    g0.UpdateTriggerLevelMarker();
    double gx0=g0.ScopeChart.GuideX; string gl0=g0.ScopeChart.GuideLabel;

    // 100-192: close retires the queued mask-fail writes.
    var q=new Card();
    q._maskSaveQueueR67.Enqueue("a"); q._maskSaveQueueR67.Enqueue("b"); q._maskSaveQueueR67.Enqueue("c");
    q._maskSaveWorkerRunningR67=true;
    int dropped=q.RetireMaskSaveQueueR667();
    int left=q._maskSaveQueueR67.Count; bool worker=q._maskSaveWorkerRunningR67;

    // 100-188: the mask editor refuses a band no sample can wear.
    var m=new Card(); m.MaskSegmentsBox.Text="0, 1, -1, 1"; m.ParseMaskSegments();
    bool okNormal=m._maskValid;
    var m2=new Card(); m2.MaskSegmentsBox.Text="0, 1e308, -1, 1"; m2.ParseMaskSegments();
    bool refusedHuge=!m2._maskValid; string why=m2._maskParseError;
    var m3=new Card(); m3.MaskSegmentsBox.Text="0, 1, -1e13, 1"; m3.ParseMaskSegments();
    bool hugeValue=!m3._maskValid;

    // 100-193: a history replay starts the run's meters clean.
    var h=new Card(); h._acqStats[0].Add(1.0); h._maskPolicy.TotalVerdicts=7;
    var eventsBefore=h._maskEvents;
    h.LoadHistoryEntry(new HistoryEntry());
    int histAcq=(int)h._acqStats[0].Count; int histVerdicts=h._maskPolicy.TotalVerdicts;
    bool histEventsFresh=!ReferenceEquals(eventsBefore,h._maskEvents);

    // 100-194: a file view starts the strip clean.
    var f=new Card(); f._acqStats[0].Add(1.0); f._loadedCapture=new CaptureStub();
    f.SetFileMeasurementWindow(new[]{1.0,2.0},0);
    int fileAcq=(int)f._acqStats[0].Count; int fileResets=f._measurements[0].Resets;

    // 100-196: the unit a readout names is the channel's own.
    var u=new Card();
    u._chanCfg[0].ConfigureQuantity(ChannelQuantity.CurrentShunt(0.1,50),1.0,0,false,false);
    u._chanCfg[1].ConfigureQuantity(ChannelQuantity.Voltage(1,0),1.0,0,false,false);
    string ampUnit=u.ChannelUnit(0), voltUnit=u.ChannelUnit(1), missingUnit=u.ChannelUnit(5);
    string liveUnit=u.DisplayDataUnit(0);
    u._loadedCapture=new CaptureStub();
    string fileUnit=u.DisplayDataUnit(0);

    Console.WriteLine("189 foreign={0} owner={1} maskOwned={2} ownLeft={3}",foreign,owner,maskOwned,ownLeft);
    Console.WriteLine("190 guidesGone={0} flagGone={1} verdicts={2} acq={3} refState={4} refGone={5}",
      guidesGone,flagGone,verdicts,acq,refState,refGone);
    Console.WriteLine("186 guideX={0:R} label={1} vis={2} zero={3:R}/{4}",gx,gl,gvis,gx0,gl0);
    Console.WriteLine("192 dropped={0} left={1} worker={2}",dropped,left,worker);
    Console.WriteLine("188 normal={0} huge={1} why={2} hugeValue={3}",okNormal,refusedHuge,why,hugeValue);
    Console.WriteLine("193 histAcq={0} histVerdicts={1} eventsFresh={2}",histAcq,histVerdicts,histEventsFresh);
    Console.WriteLine("194 fileAcq={0} fileResets={1} | 196 amp={2} volt={3} missing={4} live={5} file={6}",
      fileAcq,fileResets,ampUnit,voltUnit,missingUnit,liveUnit,fileUnit);

#if BASELINE
    Check(foreign==0&&owner=="","189 baseline: the mask's clear erased the foreign family");
    Check(maskOwned==false,"189 baseline: the mask's bands were the unnamed family");
    Check(!guidesGone&&!flagGone,"190 baseline: Clear left the guides and their note");
    Check(verdicts==12&&acq==0,"195 baseline: Clear left the mask run's verdicts");
    Check(gvis&&Math.Abs(gx)<1e-15&&gl=="TRIG 0s","186 baseline: the guide was pinned to 0 s whatever the origin");
    Check(dropped==0&&left==3,"192 baseline: close never retired the queued writes");
    Check(okNormal&&!refusedHuge&&!hugeValue,"188 baseline: an unreachable band passed as valid");
    Check(histAcq==1&&histVerdicts==7,"193 baseline: a replay inherited the last run");
    Check(fileAcq==1,"194 baseline: a file view kept the live strip");
    Check(fileUnit=="A","196 baseline: a file readout kept the live coupler's unit");
#else
    Check(foreign==1&&owner=="other.window","189 the foreign family survives the mask clear");
    Check(maskOwned,"189 the mask's bands are its own family");
    Check(ownLeft==0,"189 the mask still clears its own family");
    Check(guidesGone&&flagGone,"190 Clear retires the guides and their note");
    Check(verdicts==0&&acq==0,"195 Clear retires the mask run and the meters");
    Check(refGone&&refState==0,"190 Clear retires Ref A ownership");
    Check(gvis&&Math.Abs(gx-0.025)<1e-12&&gl.Contains("25"),"186 the time guide marks the drawn origin");
    Check(Math.Abs(gx0)<1e-15&&gl0=="TRIG 0s","186 a zero origin keeps TRIG 0s");
    Check(dropped==3&&left==0&&!worker,"192 close abandons the queue and reports it");
    Check(okNormal&&refusedHuge&&hugeValue,"188 an unreachable band is refused, a reachable one accepted");
    Check(histAcq==0&&histVerdicts==0&&histEventsFresh,"193 a replay starts the run clean");
    Check(fileAcq==0&&fileResets==1,"194 a file view starts the strip and its meters clean");
    Check(ampUnit=="A"&&voltUnit=="V"&&missingUnit=="V","196 the readout names the channel's unit");
    Check(liveUnit=="A"&&fileUnit=="V","196 a file readout is volts, not the live coupler");
#endif
    return 0;
  }
}
