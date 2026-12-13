using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnShowPhotodiodeEndpoint(object sender,RoutedEventArgs e)
        {
            if(_runtimeBusy||_runtimeSession!=null&&!_runtimePaused)
            {
                StatusLine.Text="Pause at an accepted electrical publication before inspecting photodiode evidence.";
                return;
            }
            var component=_graph.Component(_lastPicked);
            var template=component==null?null:PartLibrary.Resolve(component,_values);
            if(component==null||!_values.TryGet(_lastPicked,out var value)||value.Junction?.Illumination==null)
            {
                StatusLine.Text="Select a photodiode with explicitly reviewed spectral illumination.";
                return;
            }
            try
            {
                var endpoint=PhotodiodeEndpoint.Create(component.Id,template,value,_diodes,_runtimeLastPublished);
                var window=new PhotodiodeEndpointWindow(endpoint) {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                window.ShowDialog();
            }
            catch(ArgumentException ex) { StatusLine.Text="Photodiode evidence withheld: "+ex.Message; }
            catch(InvalidOperationException ex) { StatusLine.Text="Photodiode model boundary: "+ex.Message; }
        }
    }
    internal sealed class PhotodiodeEndpointWindow : Window
    {
        private readonly PhotodiodeEndpoint _endpoint;
        private readonly TextBlock _status=new TextBlock();
        public PhotodiodeEndpointWindow(PhotodiodeEndpoint endpoint)
        {
            _endpoint=endpoint??throw new ArgumentNullException(nameof(endpoint));
            Title="Photodiode · accepted electrical endpoint / prescribed optical input";
            Width=1000;
            Height=760;
            MinWidth=780;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var report=new Button {Content="Export evidence report",Margin=new Thickness(5)};
            var csv=new Button {Content="Export accepted endpoint CSV",Margin=new Thickness(5)};
            actions.Children.Add(report);
            actions.Children.Add(csv);
            actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(5)});
            footer.Children.Add(actions);
            _status.TextWrapping=TextWrapping.Wrap;
            _status.Margin=new Thickness(5);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            root.Children.Add(new TextBox
            {
                Text=endpoint.Describe(),
                IsReadOnly=true,
                AcceptsReturn=true,
                TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto
            });
            Content=root;
            report.Click+=(s,e)=>Save(false);
            csv.Click+=(s,e)=>Save(true);
        }
        private void Save(bool csv)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Filter=csv?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt",
                FileName=csv?"photodiode-accepted-endpoint.csv":"photodiode-accepted-endpoint.txt"
            };
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                File.WriteAllText(dialog.FileName,csv?_endpoint.ToCsv():_endpoint.Describe(),new UTF8Encoding(false));
                _status.Text="Accepted electrical endpoint exported with prescribed optical input labeled separately.";
            }
            catch(IOException ex) { _status.Text="Export failed: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Export denied: "+ex.Message; }
        }
    }
}
