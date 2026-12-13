using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Enf.OcsFFT.App.Lab;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private bool _studioClosed;
        private void HideStudioPanel()
        {
            WorkbenchAppearancePanel.Visibility=Visibility.Collapsed;
            WorkbenchAppearancePanel.BeginAnimation(UIElement.OpacityProperty,null);
            WorkbenchAppearanceButton.Content="Studio";
        }
        private void InitializeStudioControls()
        {
            var settings=CurrentWorkbenchAppearanceSettings; settings.RepairStudio();
            StudioLightingCombo.SelectedIndex=settings.StudioLightingId=="warm"?1:settings.StudioLightingId=="night"?2:settings.StudioLightingId=="gallery"?3:0;
            StudioExposureSlider.Value=settings.StudioExposure; StudioAccentSlider.Value=settings.StudioAccent;
            StudioMotionCheck.IsChecked=settings.StudioMotion; StudioDetailsCheck.IsChecked=settings.StudioDetails;
            Loaded+=(s,e)=>UpdateStudioMotion();
            IsVisibleChanged+=(s,e)=>UpdateStudioMotion();
            StateChanged+=(s,e)=>UpdateStudioMotion();
            SystemParameters.StaticPropertyChanged+=OnStudioSystemPreferenceChanged;
            Closed+=(s,e)=>
            {
                _studioClosed=true; SystemParameters.StaticPropertyChanged-=OnStudioSystemPreferenceChanged;
                UpdateStudioMotion();
            };
        }
        private void OnStudioSystemPreferenceChanged(object sender,PropertyChangedEventArgs e)
        {
            if(e.PropertyName=="ClientAreaAnimation") Dispatcher.InvokeAsync(new Action(UpdateStudioMotion));
        }
        private void OnApplyStudioLighting(object sender,RoutedEventArgs e)
        { LabLogOperation();
            var settings=CurrentWorkbenchAppearanceSettings;
            settings.StudioLightingId=StudioLightingCombo.SelectedIndex==1?"warm":StudioLightingCombo.SelectedIndex==2?"night":StudioLightingCombo.SelectedIndex==3?"gallery":"precision";
            settings.StudioExposure=StudioExposureSlider.Value; settings.StudioAccent=StudioAccentSlider.Value;
            settings.StudioMotion=StudioMotionCheck.IsChecked==true; settings.StudioDetails=StudioDetailsCheck.IsChecked==true;
            settings.RepairStudio(); ApplyWorkbenchAppearance();
            PersistWorkbenchAppearance("Studio updated. Circuit, instrument positions and captured samples unchanged.");
        }
        private void UpdateStudioMotion()
        {
            bool active=!_studioClosed&&IsLoaded&&IsVisible&&WindowState!=WindowState.Minimized
                &&CurrentWorkbenchAppearanceSettings.StudioMotion&&CurrentWorkbenchAppearanceSettings.StudioDetails&&SystemParameters.ClientAreaAnimation;
            var first=(TranslateTransform)StudioHalo.RenderTransform; var second=(TranslateTransform)StudioWarmHalo.RenderTransform;
            first.BeginAnimation(TranslateTransform.XProperty,null); second.BeginAnimation(TranslateTransform.YProperty,null);
            if(active)
            {
                var drift=new DoubleAnimation(-16,16,TimeSpan.FromSeconds(24)) {AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase {EasingMode=EasingMode.EaseInOut}};
                Timeline.SetDesiredFrameRate(drift,20); first.BeginAnimation(TranslateTransform.XProperty,drift);
                var lift=new DoubleAnimation(-10,10,TimeSpan.FromSeconds(29)) {AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase {EasingMode=EasingMode.EaseInOut}};
                Timeline.SetDesiredFrameRate(lift,20); second.BeginAnimation(TranslateTransform.YProperty,lift);
            }
            _scene.SetStudioMotion(active);
            RefreshElectricalVisualPolicy();
            StudioMotionStatus.Text=active?"AMBIENT · subtle visual motion only":"STILL · precise workspace / reduced motion";
        }
        private void ApplyStudioBackdrop(WorkbenchBackgroundPreset background)
        {
            bool details=CurrentWorkbenchAppearanceSettings.StudioDetails;
            StudioArchitecture.Visibility=details?Visibility.Visible:Visibility.Collapsed;
            StudioHalo.Visibility=details?Visibility.Visible:Visibility.Collapsed;
            StudioWarmHalo.Visibility=details?Visibility.Visible:Visibility.Collapsed;
            Color glow=background.Grid;
            StudioHalo.Fill=StudioHaloBrush(glow);
            StudioWarmHalo.Fill=StudioHaloBrush(CurrentWorkbenchAppearanceSettings.StudioLightingId=="warm"?Color.FromRgb(226,161,103):Color.FromRgb(113,141,188));
            StudioArchitecture.Background=CreateStudioArchitecture(glow);
            // The architectural perspective replaces the old wallpaper square grid.
            WorkbenchGridOverlay.Opacity=details?.10:.18;
            UpdateStudioMotion();
        }
        private static Brush StudioHaloBrush(Color color)
        {
            var brush=new RadialGradientBrush();
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(150,color.R,color.G,color.B),0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(45,color.R,color.G,color.B),.5));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0,color.R,color.G,color.B),1));
            brush.Freeze(); return brush;
        }
        private static Brush CreateStudioArchitecture(Color color)
        {
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open())
            {
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,1600,1000));
                var line=new Pen(new SolidColorBrush(Color.FromArgb(27,color.R,color.G,color.B)),1);
                // Recessed wall panels and a softly defined floor horizon; no
                // fake moving signal data, selectable props or hidden devices.
                for(int i=0;i<7;i++)
                {
                    double x=i*280-40;
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(6,color.R,color.G,color.B)),line,new Rect(x,40,230,465),9,9);
                    dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(38,color.R,color.G,color.B)),2),new Point(x+20,63),new Point(x+210,63));
                }
                for(int i=-6;i<=6;i++) dc.DrawLine(line,new Point(800+i*39,520),new Point(800+i*270,1000));
                for(int i=1;i<9;i++)
                {
                    double y=520+Math.Pow(i/8.0,2)*480; dc.DrawLine(line,new Point(0,y),new Point(1600,y));
                }
                var vignette=new RadialGradientBrush();
                vignette.GradientStops.Add(new GradientStop(Colors.Transparent,.25));
                vignette.GradientStops.Add(new GradientStop(Color.FromArgb(95,4,9,16),1));
                dc.DrawRectangle(vignette,null,new Rect(0,0,1600,1000));
            }
            var brush=new DrawingBrush(drawing) {Stretch=Stretch.UniformToFill}; brush.Freeze(); return brush;
        }
    }
}
