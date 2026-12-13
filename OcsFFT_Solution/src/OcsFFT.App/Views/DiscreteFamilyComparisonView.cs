using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DiscreteFamilyComparisonView : UserControl
    {
        private readonly DataGrid _grid=new DataGrid
        {
            IsReadOnly=true,AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,
            CanUserReorderColumns=true,CanUserSortColumns=true,HeadersVisibility=DataGridHeadersVisibility.Column,
            MinHeight=220,EnableRowVirtualization=true,GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,
            SelectionMode=DataGridSelectionMode.Single,RowHeaderWidth=0,Margin=new Thickness(4)
        };
        private readonly TextBox _frequency=new TextBox {Text="1000",MaxLength=40,Width=95,Margin=new Thickness(4)};
        private readonly TextBox _primary=new TextBox {Text="0.0000001",MaxLength=40,Width=110,Margin=new Thickness(4)};
        private readonly CheckBox _normalize=new CheckBox {Content="مقدار اصلی مشترک",Margin=new Thickness(4),VerticalAlignment=VerticalAlignment.Center};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue,FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(6)};
        private PartTemplate _selected;
        public DiscreteFamilyComparisonView()
        {
            var root=new DockPanel();
            var top=new StackPanel();
            top.Children.Add(new TextBlock {Text="مقایسهٔ پارامترهای مدل‌های همین خانواده",FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Brushes.Turquoise,FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(6)});
            var inputs=new WrapPanel();
            inputs.Children.Add(new TextBlock {Text="Hz",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)});
            inputs.Children.Add(_frequency);
            inputs.Children.Add(_normalize); inputs.Children.Add(_primary);
            var compare=new Button {Content="مقایسه",Margin=new Thickness(4)};
            inputs.Children.Add(compare); top.Children.Add(inputs);
            DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
            DockPanel.SetDock(_status,Dock.Bottom); root.Children.Add(_status);
            root.Children.Add(_grid); Content=root;
            Column("مدل","Technology",210);
            Column("پکیج","Package",180);
            Column("مقدار اصلی SI","Primary",120);
            Column("فاصلهٔ پایه","Pitch",100);
            Column("سری Ω","SeriesResistance",90);
            Column("سری H","SeriesInductance",95);
            Column("موازی F","ShuntCapacitance",95);
            Column("موازی Ω","ShuntResistance",105);
            Column("|Z| Ω","ImpedanceMagnitude",100);
            Column("فاز °","ImpedancePhase",85);
            Column("توضیح","Status",300);
            compare.Click+=(s,e)=>Compare();
            _frequency.TextChanged+=(s,e)=>Invalidate();
            _primary.TextChanged+=(s,e)=>Invalidate();
            _normalize.Checked+=(s,e)=>Invalidate();
            _normalize.Unchecked+=(s,e)=>Invalidate();
            SetTemplate(null);
        }
        private void Column(string header,string property,double width)
        {
            _grid.Columns.Add(new DataGridTextColumn {Header=header,Binding=new Binding(property),Width=new DataGridLength(width)});
        }
        public void SetTemplate(PartTemplate template)
        {
            _selected=template;
            bool passive=template!=null&&!template.IsDiode;
            _normalize.IsEnabled=passive;
            _primary.IsEnabled=passive;
            if(!passive) _normalize.IsChecked=false;
            if(passive) _primary.Text=template.Default.Typ.ToString("G17",CultureInfo.InvariantCulture);
            Invalidate();
        }
        private void Invalidate()
        {
            _grid.ItemsSource=null;
            _status.Text=_selected==null?"ابتدا یک مدل انتخاب کنید.":"ورودی یا مدل تغییر کرد؛ برای جلوگیری از نمایش جدول قدیمی، مقایسه را دوباره بزنید.";
        }
        private void Compare()
        {
            _grid.ItemsSource=null;
            try
            {
                if(_selected==null) throw new ArgumentException("یک مدل از خانوادهٔ موردنظر انتخاب کنید.");
                if(!double.TryParse(_frequency.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double frequency))
                    throw new ArgumentException("فرکانس عددی با واحد هرتز وارد کنید.");
                double? primary=null;
                if(_normalize.IsChecked==true)
                {
                    if(!double.TryParse(_primary.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double number))
                        throw new ArgumentException("مقدار اصلی مشترک باید عددی با واحد استاندارد همان خانواده باشد.");
                    primary=number;
                }
                var comparison=DiscreteFamilyComparison.AtFrequency(DiscretePartSelection.FamilyOf(_selected),frequency,primary,_selected.Definition.Value);
                _grid.ItemsSource=comparison.Rows;
                _status.Text=comparison.Disclaimer;
            }
            catch(ArgumentException ex) { _status.Text=ex.Message; }
        }
    }
}
