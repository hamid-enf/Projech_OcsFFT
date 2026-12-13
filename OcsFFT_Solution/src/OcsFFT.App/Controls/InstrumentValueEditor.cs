using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    /// <summary>A normalized slider plus an exact invariant-culture entry.
    /// Invalid/out-of-range typed values remain visible for the domain validator;
    /// moving a slider never applies a circuit change by itself.</summary>
    public sealed class InstrumentValueEditor : Grid
    {
        public static readonly RoutedEvent ValueEditedEvent=EventManager.RegisterRoutedEvent(nameof(ValueEdited),RoutingStrategy.Bubble,typeof(RoutedEventHandler),typeof(InstrumentValueEditor));
        public event RoutedEventHandler ValueEdited { add { AddHandler(ValueEditedEvent,value); } remove { RemoveHandler(ValueEditedEvent,value); } }
        public static readonly DependencyProperty TextProperty=DependencyProperty.Register(nameof(Text),typeof(string),typeof(InstrumentValueEditor),
            new FrameworkPropertyMetadata("0",FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,OnEditorPropertyChanged));
        public static readonly DependencyProperty MinimumProperty=DependencyProperty.Register(nameof(Minimum),typeof(double),typeof(InstrumentValueEditor),new PropertyMetadata(0.0,OnEditorPropertyChanged));
        public static readonly DependencyProperty MaximumProperty=DependencyProperty.Register(nameof(Maximum),typeof(double),typeof(InstrumentValueEditor),new PropertyMetadata(1.0,OnEditorPropertyChanged));
        public static readonly DependencyProperty IsLogarithmicProperty=DependencyProperty.Register(nameof(IsLogarithmic),typeof(bool),typeof(InstrumentValueEditor),new PropertyMetadata(false,OnEditorPropertyChanged));
        public static readonly DependencyProperty IsSymmetricLogarithmicProperty=DependencyProperty.Register(nameof(IsSymmetricLogarithmic),typeof(bool),typeof(InstrumentValueEditor),new PropertyMetadata(false,OnEditorPropertyChanged));
        public static readonly DependencyProperty SymmetricKneeProperty=DependencyProperty.Register(nameof(SymmetricKnee),typeof(double),typeof(InstrumentValueEditor),new PropertyMetadata(.01,OnEditorPropertyChanged));
        public static readonly DependencyProperty AllowZeroProperty=DependencyProperty.Register(nameof(AllowZero),typeof(bool),typeof(InstrumentValueEditor),new PropertyMetadata(false,OnEditorPropertyChanged));
        public static readonly DependencyProperty IsIntegerProperty=DependencyProperty.Register(nameof(IsInteger),typeof(bool),typeof(InstrumentValueEditor),new PropertyMetadata(false,OnEditorPropertyChanged));
        public static readonly DependencyProperty UnitProperty=DependencyProperty.Register(nameof(Unit),typeof(string),typeof(InstrumentValueEditor),new PropertyMetadata("",OnEditorPropertyChanged));
        public string Text { get { return (string)GetValue(TextProperty); } set { SetValue(TextProperty,value); } }
        public double Minimum { get { return (double)GetValue(MinimumProperty); } set { SetValue(MinimumProperty,value); } }
        public double Maximum { get { return (double)GetValue(MaximumProperty); } set { SetValue(MaximumProperty,value); } }
        public bool IsLogarithmic { get { return (bool)GetValue(IsLogarithmicProperty); } set { SetValue(IsLogarithmicProperty,value); } }
        public bool IsSymmetricLogarithmic { get { return (bool)GetValue(IsSymmetricLogarithmicProperty); } set { SetValue(IsSymmetricLogarithmicProperty,value); } }
        public double SymmetricKnee { get { return (double)GetValue(SymmetricKneeProperty); } set { SetValue(SymmetricKneeProperty,value); } }
        public bool AllowZero { get { return (bool)GetValue(AllowZeroProperty); } set { SetValue(AllowZeroProperty,value); } }
        public bool IsInteger { get { return (bool)GetValue(IsIntegerProperty); } set { SetValue(IsIntegerProperty,value); } }
        public string Unit { get { return (string)GetValue(UnitProperty); } set { SetValue(UnitProperty,value); } }
        private readonly Slider _slider;
        private readonly TextBox _entry;
        private readonly TextBlock _range;
        private bool _updating;
        public InstrumentValueEditor()
        {
            ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(100)});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            MinWidth=180;
            _slider=new Slider {Minimum=0,Maximum=1,SmallChange=.01,LargeChange=.1,MinHeight=30,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};
            _entry=new TextBox {MinHeight=30,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6,3,6,3)};
            _range=new TextBlock {FontSize=10,Foreground=new SolidColorBrush(Color.FromRgb(137,164,185)),Margin=new Thickness(0,2,0,4)};
            SetColumn(_entry,1); SetRow(_range,1); SetColumnSpan(_range,2);
            Children.Add(_slider); Children.Add(_entry); Children.Add(_range);
            _slider.ValueChanged+=OnSliderChanged;
            _entry.TextChanged+=OnTextChanged;
            Loaded+=(s,e)=>RefreshEditor();
            RefreshEditor();
        }
        private static void OnEditorPropertyChanged(DependencyObject sender,DependencyPropertyChangedEventArgs e)
        { ((InstrumentValueEditor)sender).RefreshEditor(); }
        private bool ValidRange { get { return double.IsFinite(Minimum)&&double.IsFinite(Maximum)&&Maximum>Minimum&&(!IsLogarithmic||Minimum>0)
            &&(!IsSymmetricLogarithmic||(!IsLogarithmic&&!AllowZero&&Minimum<0&&Maximum>0&&double.IsFinite(SymmetricKnee)&&SymmetricKnee>0)); } }
        private double ToSlider(double value)
        {
            if(IsSymmetricLogarithmic)
            {
                double limit=value<0?-Minimum:Maximum;
                double offset=.5*Math.Log(1+Math.Abs(value)/SymmetricKnee)/Math.Log(1+limit/SymmetricKnee);
                return .5+(value<0?-offset:offset);
            }
            if(AllowZero&&value==0) return 0;
            double fraction=IsLogarithmic?(Math.Log(value)-Math.Log(Minimum))/(Math.Log(Maximum)-Math.Log(Minimum)):(value-Minimum)/(Maximum-Minimum);
            return AllowZero ? .03+.97*fraction : fraction;
        }
        private double FromSlider(double position)
        {
            if(IsSymmetricLogarithmic)
            {
                double signed=2*position-1;
                double limit=signed<0?-Minimum:Maximum;
                return Math.Sign(signed)*SymmetricKnee*(Math.Exp(Math.Abs(signed)*Math.Log(1+limit/SymmetricKnee))-1);
            }
            if(AllowZero&&position<.03) return 0;
            double fraction=AllowZero?(position-.03)/.97:position;
            double value=IsLogarithmic?Math.Exp(Math.Log(Minimum)+fraction*(Math.Log(Maximum)-Math.Log(Minimum))):Minimum+fraction*(Maximum-Minimum);
            return IsInteger?Math.Round(value,MidpointRounding.AwayFromZero):value;
        }
        private void RefreshEditor()
        {
            if(_entry==null||_updating) return;
            _updating=true;
            try
            {
                if(_entry.Text!=Text) _entry.Text=Text??"";
                _slider.IsEnabled=ValidRange;
                bool valid=double.TryParse(Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)&&double.IsFinite(value)
                    &&((value>=Minimum&&value<=Maximum)||(AllowZero&&value==0))&&(!IsInteger||value==Math.Truncate(value));
                if(ValidRange&&valid) _slider.Value=Math.Clamp(ToSlider(value),0,1);
                _range.Text=(AllowZero?"0 / ":"")+Minimum.ToString("G3",CultureInfo.InvariantCulture)+" — "+Maximum.ToString("G3",CultureInfo.InvariantCulture)+" "+Unit
                    +(IsSymmetricLogarithmic?" · signed log":IsLogarithmic?" · log":"")+(valid?"":" · exact entry outside slider range; Apply validates");
                _entry.ToolTip="Exact value (decimal point / scientific notation). Apply commits the setting.";
                _slider.ToolTip="Drag or use arrow keys. Range "+_range.Text;
                AutomationProperties.SetName(_entry,"Exact value "+Unit);
                AutomationProperties.SetName(_slider,"Adjust value "+Unit);
            }
            finally { _updating=false; }
        }
        private void OnTextChanged(object sender,TextChangedEventArgs e)
        {
            if(_updating) return;
            SetCurrentValue(TextProperty,_entry.Text);
            RaiseEvent(new RoutedEventArgs(ValueEditedEvent,this));
        }
        private void OnSliderChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
        {
            if(_updating||!ValidRange) return;
            SetCurrentValue(TextProperty,FromSlider(e.NewValue).ToString(IsInteger?"0":"G9",CultureInfo.InvariantCulture));
            RaiseEvent(new RoutedEventArgs(ValueEditedEvent,this));
        }
    }
}
