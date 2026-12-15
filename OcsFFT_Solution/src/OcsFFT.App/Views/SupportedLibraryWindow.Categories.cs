using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class SupportedLibraryWindow
    {
        private readonly TreeView _categories = new TreeView { Margin = new Thickness(0,0,10,0) };
        private string _selectedFamily;
        private string _selectedSubgroup;
        private bool _rebuildingCategories;
        private LibraryDiscoveryScope SelectedDiscoveryScope
        {
            get
            {
                switch(_scope.SelectedIndex)
                {
                    case 1: return LibraryDiscoveryScope.Generic;
                    case 2: return LibraryDiscoveryScope.ExactIdentity;
                    case 3: return LibraryDiscoveryScope.Passives;
                    case 4: return LibraryDiscoveryScope.Semiconductors;
                    default: return LibraryDiscoveryScope.All;
                }
            }
        }

        private FrameworkElement BuildCategoryBrowser()
        {
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(235)});
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            _categories.SetResourceReference(Control.BackgroundProperty,"Brush.Surface");
            _categories.SetResourceReference(Control.ForegroundProperty,"Brush.Text");
            _categories.SetResourceReference(Control.BorderBrushProperty,"Brush.Border");
            AutomationProperties.SetName(_categories,"Analog component families and subgroups");
            _categories.SelectedItemChanged+=(s,e)=>
            {
                if(_rebuildingCategories) return;
                var tag=(_categories.SelectedItem as TreeViewItem)?.Tag as Tuple<string,string>;
                _selectedFamily=tag?.Item1;
                _selectedSubgroup=tag?.Item2;
                Refresh();
            };
            grid.Children.Add(_categories);
            Grid.SetColumn(_grid,1);
            grid.Children.Add(_grid);
            return grid;
        }

        private void RebuildCategories()
        {
            _rebuildingCategories=true;
            try
            {
                _categories.Items.Clear();
                var all=CategoryNode("All analog components",null,null);
                all.IsSelected=true;
                _categories.Items.Add(all);
                _selectedFamily=null;
                _selectedSubgroup=null;
                foreach(var family in _snapshot.Records.GroupBy(row=>row.Family).OrderBy(group=>group.Key,StringComparer.Ordinal))
                {
                    var node=CategoryNode(family.Key+" ("+family.Count()+")",family.Key,null);
                    node.IsExpanded=true;
                    foreach(var subgroup in family.GroupBy(row=>row.Subgroup).OrderBy(group=>group.Key,StringComparer.Ordinal))
                        node.Items.Add(CategoryNode(subgroup.Key+" ("+subgroup.Count()+")",family.Key,subgroup.Key));
                    _categories.Items.Add(node);
                }
            }
            finally { _rebuildingCategories=false; }
        }

        private static TreeViewItem CategoryNode(string title,string family,string subgroup)
        {
            var item=new TreeViewItem {Header=title,Tag=Tuple.Create(family,subgroup),Margin=new Thickness(0,2,0,2)};
            item.SetResourceReference(Control.ForegroundProperty,"Brush.Text");
            return item;
        }

        private bool CategoryMatches(SupportedLibraryRecord record)
        {
            return (_selectedFamily==null||record.Family==_selectedFamily)
                &&(_selectedSubgroup==null||record.Subgroup==_selectedSubgroup);
        }

        private void ClearCategoryFilter()
        {
            _selectedFamily=null;
            _selectedSubgroup=null;
            if(_categories.Items.Count>0) ((TreeViewItem)_categories.Items[0]).IsSelected=true;
        }
    }
}
