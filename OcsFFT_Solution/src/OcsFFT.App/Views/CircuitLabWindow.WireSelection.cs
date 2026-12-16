using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ScrollViewer _wireEditorHost;
        private void ShowInstrumentLeadSelection(string identity)
        {
            if(WorkspaceDockPin.IsChecked!=true) OnHideWorkspaceDock(this,new RoutedEventArgs());
            _selectedJumperId=null;
            InlineWireEditor.Visibility=Visibility.Collapsed;
            CompactWireSelection.Visibility=Visibility.Collapsed;
            SelectionLine.Text="Selected lead "+identity+" · choose a free breadboard hole; Esc or empty space cancels without unplugging.";
        }
        private void DismissWorkbenchPanels()
        {
            CancelScopeAttachment(); CancelGeneratorAttachment(); CancelSupplyAttachment();
            if(WorkspaceDockPin.IsChecked!=true) OnHideWorkspaceDock(this,new RoutedEventArgs());
            if(WorkspaceDockPin.IsChecked!=true) HideStudioPanel();
            InlineWireEditor.Visibility=Visibility.Collapsed;
            CompactWireSelection.Visibility=Visibility.Collapsed;
            _selectedJumperId=null; _selectedBenchInstrument=null;
            _lastPicked=default(Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId);
            _lastPin=default(Enf.OcsFFT.Core.Lab.Domain.PinId);
            RefreshElectricalSelectionReadout();
            SelectionLine.Text=WorkspaceDockPin.IsChecked==true?"No selection · pinned panel retained.":"No selection · panels minimized. Select an instrument body to reopen its controls.";
            LabViewport.Focus();
        }
        private void OnEditSelectedWire(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            if(string.IsNullOrEmpty(_selectedJumperId)) return;
            if(InlineWireEditor.Visibility==Visibility.Visible)
            {
                RestoreWireInspectorCard();
                return;
            }
            if(_wireEditorHost==null)
                _wireEditorHost=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            DetachWorkspaceElement(JumperInspectorCard);
            _wireEditorHost.Content=JumperInspectorCard;
            JumperInspectorCard.Visibility=Visibility.Visible;
            if(InlineWireEditor.Content==null) InlineWireEditor.Content=_wireEditorHost;
            InlineWireEditor.Visibility=Visibility.Visible;
            CompactWireSelection.Visibility=Visibility.Visible;
        }
        private void OnCompactDeleteWire(object sender,RoutedEventArgs e)
        {
            LabLogOperation(); DeleteSelectedJumper(); CompactWireSelection.Visibility=Visibility.Collapsed;
        }
        private void RestoreWireInspectorCard()
        {
            InlineWireEditor.Visibility=Visibility.Collapsed;
            if(_wireEditorHost?.Content==JumperInspectorCard)
            {
                _wireEditorHost.Content=null;
                InspectorCards.Children.Add(JumperInspectorCard);
                JumperInspectorCard.Visibility=Visibility.Visible;
            }
        }
        private void OnDismissWireSelection(object sender,RoutedEventArgs e)
        { RestoreWireInspectorCard(); CompactWireSelection.Visibility=Visibility.Collapsed; }
    }
}
