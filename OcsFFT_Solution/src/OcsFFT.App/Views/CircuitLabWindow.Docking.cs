using System;
using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private Window _floatingWorkspaceDock;
        private bool _workspaceDockVisible;
        private bool _workspaceDockWide;
        private static void DetachWorkspaceElement(FrameworkElement element)
        {
            var panel=element.Parent as Panel; if(panel!=null) { panel.Children.Remove(element); return; }
            var border=element.Parent as Border; if(border!=null) { border.Child=null; return; }
            var content=element.Parent as ContentControl; if(content!=null) content.Content=null;
        }
        private void ShowWorkspaceDock(string title,FrameworkElement element)
        {
            if(WorkspaceDockContent.Content!=element)
            {
                WorkspaceDockContent.Content=null; DetachWorkspaceElement(element); WorkspaceDockContent.Content=element;
            }
            element.Visibility=Visibility.Visible; element.Margin=new Thickness(0);
            element.Width=double.NaN; element.HorizontalAlignment=HorizontalAlignment.Stretch;
            element.VerticalAlignment=VerticalAlignment.Stretch;
            WorkspaceDockTitle.Text=title.ToUpperInvariant(); _workspaceDockVisible=true;
            if(element==ScopePanel||element==GeneratorEditorPanel)
            {
                _workspaceDockWide=true;
                RightDockHost.Width=Math.Max(430,Math.Min(700,LabViewport.ActualWidth-80));
                if(_floatingWorkspaceDock!=null&&_floatingWorkspaceDock.WindowState==WindowState.Normal)
                    _floatingWorkspaceDock.Width=Math.Max(720,_floatingWorkspaceDock.Width);
            }
            RightDockHost.Visibility=_floatingWorkspaceDock==null?Visibility.Visible:Visibility.Collapsed;
            if(_floatingWorkspaceDock!=null) { _floatingWorkspaceDock.Title=title+" · Circuit Laboratory"; _floatingWorkspaceDock.Show(); _floatingWorkspaceDock.Activate(); }
        }
        private void OnOpenWorkspaceDock(object sender,RoutedEventArgs e)
        { LabLogOperation();
            string id=((Button)sender).Tag as string;
            if(id=="scope") { OnOpenScope(sender,e); return; }
            if(id=="generator") { OnOpenGeneratorEditor(sender,e); return; }
            if(id=="supply") { OnOpenSupplyEditor(sender,e); return; }
            if(id=="studio") { OnToggleWorkbenchAppearance(sender,e); return; }
            ScopePanel.Visibility=Visibility.Collapsed; SupplyEditorPanel.Visibility=Visibility.Collapsed;
            GeneratorEditorPanel.Visibility=Visibility.Collapsed; HideStudioPanel();
            if(id=="diagnostics") { _labDiagnosticVersion=-1; RefreshLabDiagnostics(); ShowWorkspaceDock("Diagnostic log",LabDiagnosticsHost); return; }
            if(id=="analysis"||id=="report")
            {
                var plot=(FrameworkElement)AnalysisResultsHost.Children[0]; var report=(FrameworkElement)AnalysisResultsHost.Children[1];
                plot.Visibility=id=="analysis"?Visibility.Visible:Visibility.Collapsed;
                report.Visibility=id=="report"?Visibility.Visible:Visibility.Collapsed;
                Grid.SetColumn(plot,0); Grid.SetColumnSpan(plot,3); Grid.SetColumn(report,0); Grid.SetColumnSpan(report,3);
                ShowWorkspaceDock(id=="analysis"?"Analysis output":"Simulation report",AnalysisResultsHost); return;
            }
            RestoreWireInspectorCard();
            foreach(UIElement child in InspectorCards.Children)
            {
                var card=child as Border; var stack=card==null?null:card.Child as StackPanel;
                var heading=stack!=null&&stack.Children.Count>0?stack.Children[0] as TextBlock:null;
                bool library=heading!=null&&heading.Text=="COMPONENT LIBRARY";
                child.Visibility=(id=="runtime"?card==RuntimeSettingsCard:id=="library"?library:!library&&card!=RuntimeSettingsCard)?Visibility.Visible:Visibility.Collapsed;
            }
            ShowWorkspaceDock(id=="runtime"?"Run settings / accepted results":id=="library"?"Component library":"Properties / physical models",InspectorTools);
        }
        private void OnHideWorkspaceDock(object sender,RoutedEventArgs e)
        { LabLogOperation();
            _workspaceDockVisible=false;
            var content=WorkspaceDockContent.Content as FrameworkElement; if(content!=null) content.Visibility=Visibility.Collapsed;
            if(_floatingWorkspaceDock!=null) _floatingWorkspaceDock.Close();
            RightDockHost.Visibility=Visibility.Collapsed;
        }
        private void OnMaximizeWorkspaceDock(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_floatingWorkspaceDock!=null)
            { _floatingWorkspaceDock.WindowState=_floatingWorkspaceDock.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized; return; }
            _workspaceDockWide=!_workspaceDockWide;
            RightDockHost.Width=_workspaceDockWide?Math.Max(430,Math.Min(780,LabViewport.ActualWidth-80)):430;
        }
        private void OnFloatWorkspaceDock(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_floatingWorkspaceDock!=null) { _floatingWorkspaceDock.Close(); return; }
            RightDockHost.Child=null; RightDockHost.Visibility=Visibility.Collapsed;
            var window=new Window {Owner=this,Title=WorkspaceDockTitle.Text+" · Circuit Laboratory",Width=WorkspaceDockContent.Content==ScopePanel||WorkspaceDockContent.Content==GeneratorEditorPanel?760:540,Height=800,
                MinWidth=400,MinHeight=340,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=WorkspaceDockFrame};
            _floatingWorkspaceDock=window;
            window.Closed+=(s,args)=>
            {
                window.Content=null; RightDockHost.Child=WorkspaceDockFrame; _floatingWorkspaceDock=null;
                RightDockHost.Visibility=_workspaceDockVisible?Visibility.Visible:Visibility.Collapsed;
            };
            window.Show();
        }
    }
}
