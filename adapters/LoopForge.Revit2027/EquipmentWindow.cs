using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Revit2027;

// Only edits the portable snapshot. All Autodesk calls stay in placement callbacks.
internal sealed class EquipmentWindow:Window
{
    internal FloorBuilding? Value {get;private set;}
    internal static void Bind(StackPanel fields,SizeForm form,Action? changed=null)
    {
        foreach(var f in form.Fields)
        {
            var row=new DockPanel{Margin=new(0,6,0,4)};
            row.Children.Add(new TextBlock{Text=f.Label,Width=210,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
            if(f.Choices is {} choices)
            {
                var pick=new ComboBox{ItemsSource=choices,SelectedItem=f.Value};
                pick.SelectionChanged+=(_,_)=>{if(pick.SelectedItem is string s){f.Value=s;changed?.Invoke();}};
                row.Children.Add(pick);
            }
            else
            {
                var input=new TextBox{Text=f.Value,Padding=new(4)};
                input.TextChanged+=(_,_)=>{f.Value=input.Text;changed?.Invoke();};
                row.Children.Add(input);
            }
            fields.Children.Add(row);
        }
    }

    internal EquipmentWindow(FloorBuilding project,BuildingFloorResult? study)
    {
        Title="LoopFORGE · 3D-Bauteilbibliothek";
        Width=Math.Min(990,SystemParameters.WorkArea.Width);Height=Math.Min(690,SystemParameters.WorkArea.Height);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var editor=new EquipmentEditor(project,study);
        var root=new DockPanel{Margin=new(18)};Content=root;
        var footer=new DockPanel{Margin=new(0,12,0,0)};
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var accept=new Button{Content="Übernehmen",Padding=new(12,6,12,6)};
        var cancel=new Button{Content="Abbrechen",IsCancel=true,Padding=new(12,6,12,6),Margin=new(0,0,8,0)};
        foreach(var b in new[]{accept,cancel}){DockPanel.SetDock(b,Dock.Right);footer.Children.Add(b);}
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Firebrick};footer.Children.Add(status);
        var left=new DockPanel{Width=375,Margin=new(0,0,16,0)};
        root.Children.Add(left);
        var menu=new ComboBox{ItemsSource=editor.Forms.Values.Select(x=>x.Title).ToArray(),Padding=new(6)};
        DockPanel.SetDock(menu,Dock.Top);left.Children.Add(menu);
        var fields=new StackPanel();
        var scroll=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};left.Children.Add(scroll);
        var right=new DockPanel();root.Children.Add(right);
        var help=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(0,10,0,0)};
        DockPanel.SetDock(help,Dock.Bottom);right.Children.Add(help);
        var summary=new TextBlock{FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
        DockPanel.SetDock(summary,Dock.Top);right.Children.Add(summary);
        var image=new Image();right.Children.Add(image);
        SizeGroup group=SizeGroup.Pump;
        double az=-.53,el=.32,zoom=1;
        EquipmentKind? last=null;
        void Draw()
        {
            try
            {
                var symbol=editor.Preview(group);
                if(last!=symbol.Kind){(az,el)=EquipmentEditor.View(symbol.Kind);zoom=1;last=symbol.Kind;}
                help.Text="Ziehen zum Drehen · Mausrad zum Zoomen · Orange Vorlauf · Blau Rücklauf\n\n"+editor.Guidance(group);
                var pixels=EquipmentPreview.Render(symbol,880,760,az,el,zoom);
                image.Source=BitmapSource.Create(880,760,96,96,PixelFormats.Bgra32,null,pixels,880*4);
                summary.Text=EquipmentEditor.Description(symbol);status.Text="";
            }
            catch(InvalidDataException ex){image.Source=null;summary.Text="Eingaben prüfen";status.Text=ex.Message;}
        }
        System.Windows.Point? drag=null;
        image.MouseLeftButtonDown+=(_,e)=>{drag=e.GetPosition(image);image.CaptureMouse();};
        image.MouseLeftButtonUp+=(_,_)=>{drag=null;image.ReleaseMouseCapture();};
        image.LostMouseCapture+=(_,_)=>drag=null;
        image.MouseMove+=(_,e)=>{
            if(drag is not {} p)return;
            var q=e.GetPosition(image);az+=(q.X-p.X)*.009;el+=(q.Y-p.Y)*.009;drag=q;Draw();
        };
        image.MouseWheel+=(_,e)=>{zoom=Math.Clamp(zoom*Math.Exp(e.Delta*.001),.3,4);Draw();};
        menu.SelectionChanged+=(_,_)=>{
            if(menu.SelectedIndex<0)return;
            group=editor.Forms.Keys.ElementAt(menu.SelectedIndex);
            scroll.ScrollToHome();fields.Children.Clear();Bind(fields,editor.Forms[group],Draw);
            help.Text="Ziehen zum Drehen · Mausrad zum Zoomen · Orange Vorlauf · Blau Rücklauf\n\n"+EquipmentEditor.Hint(group);
            last=null;Draw();
        };
        menu.SelectedIndex=0;
        accept.Click+=(_,_)=>{
            try
            {
                if(editor.Changed)Value=editor.Apply();
                DialogResult=true;
            }
            catch(Exception e){status.Text=e.Message;}
        };
    }
}
