using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private DispatcherTimer _navigationTimer;
        private readonly Stopwatch _navigationClock=new Stopwatch();
        private double _navigationLastSeconds,_navigationX,_navigationY;
        private void InitializeWorkbenchNavigation()
        {
            _navigationTimer=new DispatcherTimer(DispatcherPriority.Input) { Interval=TimeSpan.FromMilliseconds(16) };
            _navigationTimer.Tick+=OnWorkbenchNavigationTick;
            Deactivated+=(s,e)=>
            {
                StopWorkbenchNavigation();
                if(_movingInstrument!=null) FinishInstrumentMove(true);
                if(!_componentDragOwner.IsEmpty) CancelComponentDrag();
                CancelBoardDrag();
            };
            Closed+=(s,e)=>StopWorkbenchNavigation();
        }
        private void StartWorkbenchNavigation()
        {
            if(!_componentDragOwner.IsEmpty||_movingInstrument!=null||_boardDrag!=null) return;
            if(_navigationTimer==null||_navigationTimer.IsEnabled) return;
            _navigationLastSeconds=0; _navigationX=0; _navigationY=0;
            _navigationClock.Restart();
            _navigationTimer.Start();
            AdvanceWorkbenchNavigation(1.0/60);
        }
        private void StopWorkbenchNavigation()
        {
            _navigationTimer?.Stop(); _navigationClock.Stop();
            _navigationX=0; _navigationY=0;
        }
        private void OnWorkbenchNavigationFocusLost(object sender,KeyboardFocusChangedEventArgs e)
        { StopWorkbenchNavigation(); }
        private void OnWorkbenchNavigationTick(object sender,EventArgs e)
        {
            if(!_componentDragOwner.IsEmpty||_movingInstrument!=null||_boardDrag!=null
                ||!IsActive||!LabViewport.IsKeyboardFocusWithin||(Keyboard.Modifiers&ModifierKeys.Control)!=0)
            { StopWorkbenchNavigation(); return; }
            double seconds=_navigationClock.Elapsed.TotalSeconds;
            double elapsed=Math.Clamp(seconds-_navigationLastSeconds,0,.05); _navigationLastSeconds=seconds;
            AdvanceWorkbenchNavigation(elapsed);
        }
        private void AdvanceWorkbenchNavigation(double elapsed)
        {
            double x=(Keyboard.IsKeyDown(Key.Right)||Keyboard.IsKeyDown(Key.D)?1:0)-(Keyboard.IsKeyDown(Key.Left)||Keyboard.IsKeyDown(Key.A)?1:0);
            double y=(Keyboard.IsKeyDown(Key.Up)||Keyboard.IsKeyDown(Key.W)?1:0)-(Keyboard.IsKeyDown(Key.Down)||Keyboard.IsKeyDown(Key.S)?1:0);
            double length=Math.Sqrt(x*x+y*y);
            if(length>0) { x/=length; y/=length; }
            double blend=1-Math.Exp(-elapsed/.045);
            _navigationX+=(x-_navigationX)*blend; _navigationY+=(y-_navigationY)*blend;
            if(length==0&&Math.Abs(_navigationX)+Math.Abs(_navigationY)<.01) { StopWorkbenchNavigation(); return; }
            double speed=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?3:1;
            _scene.NavigateWorkbench(_navigationX,_navigationY,speed*elapsed*18);
        }
    }
}
