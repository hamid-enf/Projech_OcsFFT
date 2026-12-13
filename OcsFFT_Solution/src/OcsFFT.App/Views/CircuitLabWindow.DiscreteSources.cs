using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private readonly DiscreteSourceShelf _discreteSourceShelf=new DiscreteSourceShelf();
        private void OnDiscreteSourceAudit(object sender,RoutedEventArgs e) { ShowDiscreteSourceAudit(); }
        private void ShowDiscreteSourceAudit()
        {
            try
            {
                var project=SnapshotBenchDocument();
                var audit=DiscreteSourceAudit.Inspect(project);
                var window=new Window
                {
                    Owner=this,Title="Placed discrete identities · source and placement audit",
                    Width=1000,Height=760,MinWidth=700,MinHeight=500,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner
                };
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                var root=new DockPanel {Margin=new Thickness(12)};
                var actions=new WrapPanel();
                var import=new Button {Content="Adopt project assertions into session shelf",Margin=new Thickness(4)};
                var csv=new Button {Content="Export identity / placement CSV",Margin=new Thickness(4)};
                var save=new Button {Content="Export full source audit",Margin=new Thickness(4)};
                var close=new Button {Content="Close",Margin=new Thickness(4),IsCancel=true};
                var status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
                actions.Children.Add(import);
                actions.Children.Add(csv);
                actions.Children.Add(save);
                actions.Children.Add(close);
                DockPanel.SetDock(actions,Dock.Top);
                root.Children.Add(actions);
                DockPanel.SetDock(status,Dock.Bottom);
                root.Children.Add(status);
                root.Children.Add(new TextBox
                {
                    Text=audit.Describe(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)
                });
                import.Click+=(s,e)=>
                {
                    try { status.Text="Adopted "+_discreteSourceShelf.ImportProject(project)+" new source assertions. Document checks are not inherited from saved projects."; }
                    catch(ArgumentException ex) { status.Text=ex.Message; }
                };
                csv.Click+=(s,e)=>SaveDiscreteAudit(window,audit.Csv(),true,status);
                save.Click+=(s,e)=>SaveDiscreteAudit(window,audit.Describe(),false,status);
                close.Click+=(s,e)=>window.Close();
                window.Content=root;
                window.ShowDialog();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                ResultBox.Text="Discrete source audit rejected: "+ex.Message;
            }
        }
        private static void SaveDiscreteAudit(Window owner,string text,bool csv,TextBlock status)
        {
            var dialog=new SaveFileDialog
            {
                Title="Export discrete source assertion audit",
                Filter=csv?"CSV table (*.csv)|*.csv":"Text audit (*.txt)|*.txt",
                FileName=csv?"discrete-source-identities.csv":"discrete-source-audit.txt"
            };
            if(dialog.ShowDialog(owner)!=true) return;
            try
            {
                File.WriteAllText(dialog.FileName,text,new UTF8Encoding(false));
                status.Text="Audit exported; it makes no manufacturer qualification or simulation-readiness claim.";
            }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException)
            {
                status.Text="Export failed: "+ex.Message;
            }
        }
    }
}
