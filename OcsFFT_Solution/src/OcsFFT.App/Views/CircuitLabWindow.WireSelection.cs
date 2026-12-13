using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ScrollViewer _wireEditorHost;
        private void OnEditSelectedWire(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            if(string.IsNullOrEmpty(_selectedJumperId)) return;
            if(_wireEditorHost==null)
            {
                DetachWorkspaceElement(JumperInspectorCard);
                _wireEditorHost=new ScrollViewer {Content=JumperInspectorCard,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            }
            CompactWireSelection.Visibility=Visibility.Collapsed;
            ShowWorkspaceDock("Wire settings",_wireEditorHost);
            _workspaceDockWide=false; RightDockHost.Width=360;
        }
        private void OnCompactDeleteWire(object sender,RoutedEventArgs e)
        {
            LabLogOperation(); DeleteSelectedJumper(); CompactWireSelection.Visibility=Visibility.Collapsed;
        }
        private void OnDismissWireSelection(object sender,RoutedEventArgs e)
        { CompactWireSelection.Visibility=Visibility.Collapsed; }
    }
}
