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
            if(InlineWireEditor.Content==null) InlineWireEditor.Content=_wireEditorHost;
            InlineWireEditor.Visibility=InlineWireEditor.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            CompactWireSelection.Visibility=Visibility.Visible;
        }
        private void OnCompactDeleteWire(object sender,RoutedEventArgs e)
        {
            LabLogOperation(); DeleteSelectedJumper(); CompactWireSelection.Visibility=Visibility.Collapsed;
        }
        private void OnDismissWireSelection(object sender,RoutedEventArgs e)
        { InlineWireEditor.Visibility=Visibility.Collapsed; CompactWireSelection.Visibility=Visibility.Collapsed; }
    }
}
