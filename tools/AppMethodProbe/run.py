#!/usr/bin/env python3
"""Compile-and-run the REAL panel methods against synthetic controls.

This is the Linux stand-in for "does the App project still compile?" for the
handful of window methods this round touched.  It cannot replace a WPF build:
there is no PresentationFramework metadata in this sandbox, so the window,
the chart, the controls and the history store are hand-written stubs.  What
IS real is the source text under test, extracted straight out of
`OscilloscopeWindow.xaml.cs` / `NativeScopeChart.cs` at run time -- so a type
or syntax error inside those methods is a genuine error, and the assertions
below exercise their actual logic.

Every stub says what it stands for; nothing here claims to test WPF.
"""
import json, os, re, shutil, subprocess, sys, tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402

WINDOW = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
CHART = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs'

WINDOW_SIG = {
    'clear': 'private void OnClear(',
    'resetmeters': 'private void ResetAcquisitionMeters(',
    'clrmask': 'private void ClearMaskOverlay(',
    'bands': 'private void DrawMaskBands(',
    'guide': 'private void UpdateTriggerLevelMarker(',
    'retire': 'private int RetireMaskSaveQueueR667(',
    'pmask': 'private void ParseMaskSegments(',
    'chanunit': 'private string ChannelUnit(',
    'displayunit': 'private string DisplayDataUnit(',
    'engparse': 'private static bool TryParseEngineering(',
    'hist': 'private void LoadHistoryEntry(',
    'file': 'private void SetFileMeasurementWindow(',
}
CHART_SIG = {
    'regset': 'public void SetRegionMarkers(double[] starts',
    'regclr': 'public void ClearRegionMarkers()',
    'regseto': 'public void SetRegionMarkers(string owner',
    'regclro': 'public void ClearRegionMarkers(string owner)',
}


BASE = 'HEAD'


def read(path, baseline):
    if baseline:
        return subprocess.check_output(['git', 'show', BASE + ':' + str(path.relative_to(ROOT))],
                                       cwd=str(ROOT)).decode('utf-8-sig')
    return path.read_text(encoding='utf-8-sig')


def load(path, sigs, baseline=False):
    src = read(path, baseline)
    out = {}
    for key, sig in sigs.items():
        try:
            text = extract_method(src, sig)
        except ValueError:
            if baseline:
                continue   # this round's member does not exist in the ancestor
            raise
        # the harness sits in the same class, so only visibility blocks the call
        out[key] = re.sub(r'^(\s*)private ', r'\1public ', text, count=1)
    return out


BASELINE = '--baseline' in sys.argv
body = load(WINDOW, WINDOW_SIG, BASELINE)
body.update(load(CHART, CHART_SIG, BASELINE))
if BASELINE:
    # Members this round introduced have no ancestor text; the baseline card
    # gets the smallest stand-ins that reproduce the OLD shape.
    body.setdefault('retire', 'public int RetireMaskSaveQueueR667() { return 0; }')

# OnClear is written against the whole window.  The probe keeps the real
# statements under test and replaces the resets that belong to other owners.
clear = body['clear']
clear = clear[clear.index('{'):]
for stub in ('Stop(null);', 'UpdateSearchLiveBadge();', 'UpdateTraceNotices();',
             'ResetDisplayBuffers();',
             'RetireFileViewJobs();',
             'RetireReferenceRead();', 'UpdateStatus();', 'ShowGoControls(false);',
             'UpdateMaskRunStats();', 'UpdateMaskActionFeed();'):
    clear = clear.replace(stub, '')
clear = 'public void OnClear()' + clear
clear = clear[:clear.index('_loadedCapture = null;')] + '}\n'
body['clear_core'] = clear

# ---------------------------------------------------------------- stubs
STUBS = r'''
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
  public void SetRegionMarkers(double[] s,double[] e,string[] l){ _regionStarts=s;_regionEnds=e;_regionLabels=l;_regionOwner=""; }
#if BASELINE
  // The ancestor chart has ONE unnamed region family, so the owner overloads
  // do not exist; these shims let the extracted baseline call sites compile,
  // and they reproduce the ancestor's behaviour (every family is the one).
  public void SetRegionMarkers(string owner,double[] s,double[] e,string[] l){ SetRegionMarkers(s,e,l); }
  public void ClearRegionMarkers(string owner){ ClearRegionMarkers(); }
#else
  public void ClearRegionMarkers(string owner){ if(_regionOwner!=owner) return; ClearRegionMarkers(); }
  public void SetRegionMarkers(string owner,double[] s,double[] e,string[] l){ _regionStarts=s;_regionEnds=e;_regionLabels=l;_regionOwner=owner??""; }
#endif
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
'''

# ---------------------------------------------------------------- the card
CARD = r'''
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
  BODIES
}
'''

HARNESS = r'''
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
'''

PRELUDE = r'''
using SG = Enf.OcsFFT.Core.Signals;
using System;using System.Collections.Generic;using System.Globalization;using System.IO;
using TriggerCoupling = Enf.OcsFFT.Core.Signals.TriggerCoupling;
using MaskEventLog = Enf.OcsFFT.Core.Signals.MaskEventLog;
using MaskSegment = Enf.OcsFFT.Core.Signals.MaskSegment;
using ChannelUnits = Enf.OcsFFT.Core.Units.ChannelUnits;
using ChannelQuantity = Enf.OcsFFT.Core.Units.ChannelQuantity;
using AcquisitionStats = Enf.OcsFFT.Core.Signals.AcquisitionStats;
using TriggeredCaptureResult = Enf.OcsFFT.Core.Signals.TriggeredCaptureResult;
'''

ORDER = ('clear_core', 'clrmask', 'bands', 'guide', 'retire', 'pmask',
         'chanunit', 'displayunit', 'hist', 'file', 'resetmeters', 'engparse',
         'regset', 'regclr', 'regseto', 'regclro')
methods = '\n'.join(body[k] for k in ORDER if k in body)
code = PRELUDE + STUBS + CARD.replace('BODIES', methods) + HARNESS
if BASELINE:
    code = '#define BASELINE\n' + code

def wiring(src_now, src_base):
    """Witnesses for findings whose defect is WHERE a call sits, not what a
    function computes: text assertions on the real file, and the same probe
    run against the ancestor to show the wiring was absent."""
    rows = [
        # id, needle, description
        ('196', 'unitLabels.Add(DisplayDataUnit(ch));', 'exported columns carry each channel unit'),
        ('196', 'string statUnit = DisplayDataUnit(ch);', 'the signal strip names the channel unit'),
        ('196', 'string fitUnit = DisplayDataUnit(ch);', 'the fit summary names the channel unit'),
        ('197', 'if (type != 0)\n            {\n                hyst = Parse(', 'the search parses holdoff only for the families that own it'),
        ('185', 'RefreshTriggerSignalStatsForControls();', 'the panel handler stamps AND refreshes the strip'),
        ('184', 'bool refused = true;', 'a refused scan retires the previous marks'),
        ('186', 'double trigGuideSeconds = XPosSeconds(ch) + _displayGroupCenterSeconds;', 'the trigger guide rides the drawn origin'),
        ('192', 'int maskJobsDroppedR667 = RetireMaskSaveQueueR667();', 'close retires the queued mask writes'),
    ]
    # 194: the statement itself predates this round (the session loader uses
    # it too), so the witness is its presence inside BeginLiveView.
    begin_now = extract_method(src_now, 'private void BeginLiveView(')
    begin_base = extract_method(src_base, 'private void BeginLiveView(')
    rows.append(('194', '_activeSampleRate = SelectedSampleRate();',
                 'a live start takes the live dial rate back'))
    scoped = {'194': (begin_base, begin_now)}

    for rid, needle, what in rows:
        if rid in scoped:
            src_base, src_now = scoped[rid]
        now = needle in src_now
        was = needle in src_base
        print('wiring %s %-58s baseline=%s now=%s' % (rid, what, was, now))
        assert now, 'missing in the tree: ' + what
        assert not was, 'already present at baseline, so not this round: ' + what


DOTNET = '/tmp/scope-dotnet31/dotnetcore2/bin/dotnet'
CSC = '/tmp/scope-csc2/csc.dll'
RT = Path('/tmp/scope-dotnet31/dotnetcore2/bin/shared/Microsoft.NETCore.App/3.1.23')
CORE = Path('/tmp/scope-net472-r667')


def main(argv):
    global CSC, CORE
    if not BASELINE:
        wiring(WINDOW.read_text(encoding='utf-8-sig'),
               subprocess.check_output(['git', 'show', 'HEAD:' + str(WINDOW.relative_to(ROOT))],
                                       cwd=str(ROOT)).decode('utf-8-sig'))
    if '--csc' in argv:
        CSC = argv[argv.index('--csc') + 1]
    if '--core-dir' in argv:
        CORE = Path(argv[argv.index('--core-dir') + 1])
    core = CORE / 'Enf.OcsFFT.Core.dll'
    env = dict(os.environ, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
    env['LD_LIBRARY_PATH'] = '/tmp/scope-openssl:' + env.get('LD_LIBRARY_PATH', '')
    with tempfile.TemporaryDirectory(prefix='appcheck-') as d:
        out = Path(d)
        shutil.copy(core, out / core.name)
        (out / 'P.cs').write_text(code)
        (out / 'probe.runtimeconfig.json').write_text(json.dumps(
            {'runtimeOptions': {'tfm': 'netcoreapp3.1',
                                'framework': {'name': 'Microsoft.NETCore.App', 'version': RT.name}}}))
        cmd = [DOTNET, CSC, '-nologo', '-nowarn:0649,0436', '-nostdlib+', '-target:exe',
               '-out:' + str(out / 'probe.dll'), '-r:' + str(core)]
        cmd += ['-r:' + str(f) for f in RT.glob('*.dll')]
        cmd += [str(out / 'P.cs')]
        r = subprocess.run(cmd, env=env, capture_output=True, text=True)
        if r.returncode != 0:
            (ROOT / 'tools/AppMethodProbe/last_failed.cs').write_text(code)
            sys.stderr.write(r.stdout[-8000:])
            return 1
        run = subprocess.run([DOTNET, str(out / 'probe.dll')], env=env, capture_output=True, text=True)
        sys.stdout.write(run.stdout)
        if run.returncode != 0:
            sys.stderr.write(run.stderr[-4000:])
            if 'Exception' in run.stderr:
                sys.stderr.write('\napp-method probe FAILED\n')
            return 1
    sys.stdout.write('app-method probe passed\n')
    return 0


if __name__ == '__main__':
    raise SystemExit(main(sys.argv[1:]))
