using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DiscretePartDetailsView : UserControl
    {
        private static readonly Brush Surface=Paint(24,38,53);
        private static readonly Brush Edge=Paint(54,77,96);
        private static readonly Brush ForegroundText=Paint(220,233,242);
        private static readonly Brush Muted=Paint(158,184,202);
        private static readonly Brush Accent=Paint(87,201,214);
        private static readonly Brush Amber=Paint(245,193,103);
        private readonly StackPanel _body=new StackPanel();
        private readonly TextBox _filter=new TextBox {Margin=new Thickness(0,6,0,8),MaxLength=160,ToolTip="جست‌وجو در نام و مقدار مشخصات همین قطعه"};
        private readonly TextBlock _count=new TextBlock {Foreground=Muted,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly StackPanel _sections=new StackPanel();
        private DiscretePartCard _card;
        public DiscretePartDetailsView()
        {
            Background=Surface;
            Foreground=ForegroundText;
            var root=new DockPanel {Margin=new Thickness(8),Background=Surface};
            var search=new StackPanel();
            search.Children.Add(new TextBlock {Text="مشخصات قطعه",FontSize=15,FontWeight=FontWeights.Bold,Foreground=ForegroundText,FlowDirection=FlowDirection.RightToLeft});
            search.Children.Add(_filter);
            search.Children.Add(_count);
            DockPanel.SetDock(search,Dock.Top);
            root.Children.Add(search);
            var scroll=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=_body};
            root.Children.Add(scroll);
            Content=root;
            _filter.TextChanged+=(s,e)=>RenderSections();
            Show(null);
        }
        private static SolidColorBrush Paint(byte r,byte g,byte b)
        {
            var brush=new SolidColorBrush(Color.FromRgb(r,g,b));
            brush.Freeze(); return brush;
        }
        public void Show(DiscretePartCard card)
        {
            _card=card;
            _filter.Text="";
            _body.Children.Clear();
            if(card==null)
            {
                _body.Children.Add(new TextBlock
                {
                    Text="یک مدل را از فهرست انتخاب کنید.\nابعاد، پارامترهای قابل حل و محدودیت‌ها در جدول‌های جدا نشان داده می‌شوند.",
                    Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(20),FontSize=14,
                    FlowDirection=FlowDirection.RightToLeft
                });
                _count.Text="هنوز مدلی انتخاب نشده است.";
                return;
            }
            var heading=new StackPanel();
            heading.Children.Add(new TextBlock {Text=card.Title,FontSize=18,FontWeight=FontWeights.SemiBold,Foreground=ForegroundText,TextWrapping=TextWrapping.Wrap});
            var badges=new WrapPanel {Margin=new Thickness(0,8,0,8)};
            badges.Children.Add(Badge(card.FamilyTitle,Accent));
            badges.Children.Add(Badge(card.EvidenceTitle,card.Modified?Amber:Muted));
            heading.Children.Add(badges);
            heading.Children.Add(new TextBlock {Text=card.Summary,Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,8)});
            heading.Children.Add(new TextBlock {Text=card.Polarity,Foreground=Accent,FlowDirection=FlowDirection.RightToLeft,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
            _body.Children.Add(Card(heading));
            var contract=new TextBlock
            {
                Text=card.ModelContract,Foreground=ForegroundText,TextWrapping=TextWrapping.Wrap,
                FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(2),FontSize=12
            };
            _body.Children.Add(Card(contract));
            var legend=new WrapPanel {Margin=new Thickness(2,4,2,10)};
            legend.Children.Add(Badge("مدل‌شده",Accent));
            legend.Children.Add(Badge("اعلام‌شده",Muted));
            legend.Children.Add(Badge("ثبت‌نشده / نیازمند منبع",Amber));
            _body.Children.Add(legend);
            _body.Children.Add(_sections);
            RenderSections();
        }
        private static Border Badge(string text,Brush color)
        {
            return new Border
            {
                Background=Surface,BorderBrush=color,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),
                Margin=new Thickness(0,0,6,4),Padding=new Thickness(8,3,8,3),
                Child=new TextBlock {Text=text,Foreground=color,FontSize=11,TextWrapping=TextWrapping.Wrap}
            };
        }
        private static Border Card(UIElement child)
        {
            return new Border
            {
                Background=Surface,BorderBrush=Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),
                Margin=new Thickness(0,0,0,10),Padding=new Thickness(12),Child=child
            };
        }
        private void RenderSections()
        {
            _sections.Children.Clear();
            if(_card==null) return;
            string query=(_filter.Text??"").Trim();
            int count=0;
            foreach(var section in _card.Sections)
            {
                var panel=new StackPanel();
                panel.Children.Add(new TextBlock
                {
                    Text=section.Title,Foreground=Accent,FontWeight=FontWeights.SemiBold,FontSize=13,
                    Margin=new Thickness(0,0,0,8),FlowDirection=FlowDirection.RightToLeft
                });
                var grid=new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1.1,GridUnitType.Star)});
                grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1.7,GridUnitType.Star)});
                grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(.55,GridUnitType.Star)});
                AddCell(grid,0,0,"مشخصه",Muted,true);
                AddCell(grid,0,1,"مقدار",Muted,true);
                AddCell(grid,0,2,"واحد",Muted,true);
                int row=1;
                foreach(var property in section.Rows)
                {
                    if(!Matches(property,query)&&section.Title.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0) continue;
                    grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
                    var color=property.State==DiscretePropertyState.Modelled?Accent:property.State==DiscretePropertyState.Declared?ForegroundText:Amber;
                    AddCell(grid,row,0,property.Name,ForegroundText,false);
                    var value=AddCell(grid,row,1,property.Value,color,false);
                    value.ToolTip=property.Note;
                    value.Cursor=Cursors.Help;
                    AddCell(grid,row,2,property.Unit,Muted,false);
                    row++;
                    if(!string.IsNullOrWhiteSpace(property.Note))
                    {
                        grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
                        var note=new TextBlock
                        {
                            Text=property.Note,Foreground=Muted,FontSize=10,TextWrapping=TextWrapping.Wrap,
                            Margin=new Thickness(8,0,8,8),FlowDirection=FlowDirection.RightToLeft
                        };
                        Grid.SetRow(note,row); Grid.SetColumnSpan(note,3); grid.Children.Add(note); row++;
                    }
                    count++;
                }
                if(row==1) continue;
                panel.Children.Add(grid);
                _sections.Children.Add(Card(panel));
            }
            _count.Text=count.ToString(CultureInfo.InvariantCulture)+" مشخصه؛ مقادیر ثبت‌نشده به‌جای حدس‌زدن مشخص شده‌اند.";
            if(count==0) _sections.Children.Add(new TextBlock {Text="مشخصه‌ای با این جست‌وجو پیدا نشد.",Foreground=Amber,FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(10)});
        }
        private static bool Matches(DiscretePropertyRow row,string query)
        {
            if(query.Length==0) return true;
            return (row.Name??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0
                ||(row.Value??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0
                ||(row.Unit??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0
                ||(row.Note??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
        }
        private static Border AddCell(Grid grid,int row,int column,string text,Brush color,bool header)
        {
            while(grid.RowDefinitions.Count<=row) grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var border=new Border
            {
                BorderBrush=Edge,BorderThickness=new Thickness(0,0,0,header?1:0),Padding=new Thickness(8,6,8,6),
                Child=new TextBlock
                {
                    Text=text??"",Foreground=color,TextWrapping=TextWrapping.Wrap,FontSize=header?11:12,
                    FontWeight=header?FontWeights.SemiBold:FontWeights.Normal,
                    FlowDirection=column==0?FlowDirection.RightToLeft:FlowDirection.LeftToRight
                }
            };
            Grid.SetRow(border,row); Grid.SetColumn(border,column); grid.Children.Add(border);
            return border;
        }
    }
}
