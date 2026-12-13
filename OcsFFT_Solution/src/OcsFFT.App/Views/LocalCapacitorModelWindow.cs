using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class LocalCapacitorModelWindow : Window
    {
        private LocalCapacitorModel _source;
        private readonly ComboBox _models=new ComboBox {Margin=new Thickness(0,4,0,8)};
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBox _review=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _accept=new Button {Content="Use this reviewed numeric equivalent",IsEnabled=false,Margin=new Thickness(4)};
        private readonly CheckBox _permission=new CheckBox {Content="I may use this local model under its source license; generic package geometry is NOT verified by importing it.",Margin=new Thickness(0,8,0,8)};
        private PartValue _staged;
        public PartValue ImportedValue { get; private set; }

        public LocalCapacitorModelWindow()
        {
            Title="Local capacitor numeric model · explicit source and topology";
            Width=1040; Height=780; MinWidth=850; MinHeight=600;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var open=new Button {Content="Open local numeric .lib file…",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(4)};
            root.Children.Add(open);
            var body=new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(340)});
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel {Margin=new Thickness(0,0,12,0)};
            form.Children.Add(new TextBlock {Text="Explicit native two-terminal subcircuit identity",TextWrapping=TextWrapping.Wrap});
            form.Children.Add(_models);
            Add(form,"publisher","Claimed source publisher",160);
            Add(form,"url","Source HTTPS URL (metadata only)",1000);
            Add(form,"revision","Source revision",100);
            Add(form,"permission","License / permission basis",300);
            form.Children.Add(_permission);
            form.Children.Add(new TextBlock {Text="Supported: literal Rser/Lser/C1/Rpar network only. No SPICE execution, expressions, PDF extraction, source URL fetch or automatic manufacturer authentication. Source identity and all imported coefficients are retained in project parameter provenance; original source bytes are not embedded.",TextWrapping=TextWrapping.Wrap});
            body.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Grid.SetColumn(_review,1); body.Children.Add(_review);
            Grid.SetRow(body,1); root.Children.Add(body);
            var actions=new WrapPanel();
            var stage=new Button {Content="Extract / review literal model",Margin=new Thickness(4)};
            var cancel=new Button {Content="Cancel · no changes",IsCancel=true,Margin=new Thickness(4)};
            actions.Children.Add(stage); actions.Children.Add(_accept); actions.Children.Add(cancel);
            Grid.SetRow(actions,2); root.Children.Add(actions);
            Grid.SetRow(_status,3); root.Children.Add(_status);
            Content=root;
            open.Click+=(s,e)=>Open();
            stage.Click+=(s,e)=>Stage();
            _accept.Click+=(s,e)=>
            {
                if(_staged==null||_permission.IsChecked!=true) return;
                ImportedValue=_staged;
                DialogResult=true;
            };
            _models.SelectionChanged+=(s,e)=>Invalidate();
            _permission.Checked+=(s,e)=>Invalidate();
            _permission.Unchecked+=(s,e)=>Invalidate();
            foreach(var field in _fields.Values) field.TextChanged+=(s,e)=>Invalidate();
            _status.Text="Nothing loaded. Source licensing is separate from the application license. Importing numbers never verifies the selected package or complete part identity.";
        }
        private void Add(StackPanel form,string key,string caption,int length)
        {
            form.Children.Add(new TextBlock {Text=caption,Margin=new Thickness(0,5,0,0)});
            var box=new TextBox {MaxLength=length,Margin=new Thickness(0,3,0,7)};
            _fields.Add(key,box); form.Children.Add(box);
        }
        private void Invalidate()
        {
            _staged=null;
            _accept.IsEnabled=false;
            _review.Clear();
            _status.Text="Inputs changed; extract and review again before using this model.";
        }
        private void Open()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {Title="Open local capacitor model library",Filter="SPICE model library (*.lib)|*.lib|All files (*.*)|*.*",Multiselect=false};
            if(dialog.ShowDialog(this)!=true) return;
            Invalidate();
            _source=null;
            _models.ItemsSource=null;
            try
            {
                byte[] bytes=PartReferenceImportWindow.ReadBounded(dialog.FileName,LocalCapacitorModel.MaximumBytes);
                _source=LocalCapacitorModel.Parse(bytes);
                _models.ItemsSource=_source.Choices;
                _models.SelectedIndex=-1;
                _status.Text="Local source loaded read-only; SHA-256 "+_source.SourceSha256+". Choose exact subcircuit and declare source/permission explicitly.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                _status.Text="Local model refused: "+ex.Message;
            }
        }
        private void Stage()
        {
            Invalidate();
            try
            {
                if(_permission.IsChecked!=true) throw new ArgumentException("Explicitly confirm source-use permission and unverified generic package boundary.");
                if(_source==null||!(_models.SelectedItem is string model)) throw new ArgumentException("Open local source and explicitly select one native subcircuit.");
                var value=_source.Extract(model,_fields["publisher"].Text,_fields["url"].Text,_fields["revision"].Text,_fields["permission"].Text);
                var text=new StringBuilder("LOCAL NUMERIC EQUIVALENT — OWNER-SUPPLIED, NOT MANUFACTURER AUTHENTICATED\n");
                text.Append("Native selected model: ").AppendLine(model);
                text.Append("Original source bytes SHA-256: ").AppendLine(_source.SourceSha256);
                text.Append("Capacitance: ").Append(value.Primary.Typ.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" F");
                foreach(var coefficient in value.Passive.Parameters)
                    text.Append(coefficient.Name).Append(" = ").Append(coefficient.Typ.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').AppendLine(coefficient.Unit);
                text.AppendLine("Leakage remains across the primary capacitor, not external terminals. Series R/L ordering is commuted only as an equivalent two-terminal linear network. No source internal-node observation identity is preserved.");
                text.AppendLine("All provenance remains UserDefined with explicit original source receipt; no manufacturer verification granted. Unsupported temperature/bias, ratings, tolerance, aging and physical geometry remain absent. The selected generic package is NOT relabeled as this manufacturer ordering code.");
                _review.Text=text.ToString();
                _staged=value;
                _accept.IsEnabled=true;
                _status.Text="Review the literal extracted network. Accept returns values to the passive editor only; normal placement/apply remains a separate explicit transaction.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                _status.Text="Source model extraction refused: "+ex.Message+". No approximated or fallback network installed.";
            }
        }
    }
}
