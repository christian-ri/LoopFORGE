using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        static void SizeFields(StackPanel body,SizeForm form,Action? changed=null)
        {
            foreach(var field in form.Fields)
            {
                if(field.Choices is {} choices)
                {
                    var pick=new ComboBox{ItemsSource=choices,SelectedItem=field.Value,HorizontalAlignment=HorizontalAlignment.Stretch};
                    pick.SelectionChanged+=(_,_)=>{if(pick.SelectedItem is string choice){field.Value=choice;changed?.Invoke();}};
                    body.Children.Add(Stack(4,T(field.Label,12,Muted),pick));
                }
                else
                {
                    var input=Entry(body,field.Label,field.Value);
                    input.TextChanged+=(_,_)=>{field.Value=input.Text??"";changed?.Invoke();};
                }
            }
        }

        async Task EditEquipment()
        {
            var editor=new EquipmentEditor(model,result);
            var window=new Window{Title="LoopFORGE · Bauteilbibliothek",Width=980,Height=720,MinWidth=740,MinHeight=540,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,Background=B(Paper)};
            var menu=new ComboBox{ItemsSource=editor.Forms.Values.Select(f=>f.Title).ToArray(),
                SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            var fields=Stack(10);var scroll=new ScrollViewer{Content=fields};
            var hint=Note("");var alert=Note("","#9A3B18");var info=T("",14,Ink,true);
            var image=new Image{Stretch=Avalonia.Media.Stretch.Uniform};
            var show=new CheckBox{Content="Anschlüsse",IsChecked=true};
            var group=SizeGroup.Pump;
            using var bitmap=new WriteableBitmap(new(880,760),new(96,96),PixelFormat.Bgra8888,AlphaFormat.Opaque);
            image.Source=bitmap;
            double az=-.53,el=.32,zoom=1;
            EquipmentSymbol? symbol=null;
            void Draw()
            {
                if(symbol==null)return;
                var pixels=EquipmentPreview.Render(symbol,880,760,az,el,zoom,show.IsChecked==true);
                using(var data=bitmap.Lock())
                {
                    for(int i=0;i<760;i++)Marshal.Copy(pixels,880*i,data.Address+data.RowBytes*i,880);
                }
                image.InvalidateVisual();
            }
            void Refresh()
            {
                try
                {
                    var previous=symbol?.Kind;
                    symbol=editor.Preview(group);
                    if(previous!=symbol.Kind)Home();
                    hint.Text=editor.Guidance(group);
                    info.Text=EquipmentEditor.Description(symbol);
                    alert.Text="";
                    image.IsVisible=true;Draw();
                }
                catch(InvalidDataException ex){symbol=null;image.IsVisible=false;info.Text="Eingaben prüfen";alert.Text=ex.Message;}
            }
            void Home(){(az,el)=EquipmentEditor.View(symbol?.Kind??EquipmentKind.Circulator);zoom=1;}
            Button? reset=null;
            void Select()
            {
                if(menu.SelectedIndex<0)return;
                group=editor.Forms.Keys.ElementAt(menu.SelectedIndex);
                fields.Children.Clear();scroll.Offset=default;
                hint.Text=EquipmentEditor.Hint(group);
                if(reset!=null)reset.IsVisible=group!=SizeGroup.Project;
                SizeFields(fields,editor.Forms[group],Refresh);
                symbol=null;Refresh();
            }
            menu.SelectionChanged+=(_,_)=>Select();
            show.IsCheckedChanged+=(_,_)=>Draw();
            Avalonia.Point? start=null;
            image.PointerPressed+=(_,e)=>{start=e.GetPosition(image);e.Pointer.Capture(image);};
            image.PointerReleased+=(_,e)=>{e.Pointer.Capture(null);start=null;};
            image.PointerCaptureLost+=(_,_)=>start=null;
            image.PointerMoved+=(_,e)=>{
                if(start is not {} p)return;
                var q=e.GetPosition(image);az+=(q.X-p.X)*.009;el+=(q.Y-p.Y)*.009;start=q;Draw();
            };
            image.PointerWheelChanged+=(_,e)=>{zoom=Math.Clamp(zoom*Math.Exp(e.Delta.Y*.12),.3,4);Draw();e.Handled=true;};
            var controls=WrapPanelFor(ButtonFor("Isometrie",()=>{Home();Draw();}),
                ButtonFor("Front",()=>{az=el=0;zoom=1;Draw();}),
                ButtonFor("Oben",()=>{az=0;el=Math.PI/2;zoom=1;Draw();}),show);
            var buttons=Row(ButtonFor("Abbrechen",()=>window.Close(false)),ButtonFor("Übernehmen",()=>{
                try
                {
                    if(editor.Changed)Change(editor.Apply());
                    window.Close(true);
                }
                catch(Exception e){alert.Text=Describe(e);}
            },true));
            reset=ButtonFor("Vorlage zurücksetzen",()=>{
                if(group==SizeGroup.Project){Home();Draw();return;}
                var defaults=new EquipmentEditor(null).Forms[group];
                foreach(var (f,fresh) in editor.Forms[group].Fields.Zip(defaults.Fields))f.Value=fresh.Value;
                Select();
            });
            var left=Vertical("Auto,*,Auto",menu,scroll,reset);
            var right=Vertical("Auto,*,Auto",controls,image,Stack(6,info,
                Note("Drehen durch Ziehen · Mausrad zum Zoomen · Orange Vorlauf · Blau Rücklauf"),hint));
            var frame=Vertical("Auto,*,Auto",Stack(6,T("Bauteilbibliothek",22,Ink,true),
                Note("Generische Vorplanung  ·  Projektmaße in Millimetern  ·  LF-G2")),
                GridOf("330,12,*",Box(left),new Panel(),Box(right)),GridOf("*,Auto",alert,buttons));
            frame.Margin=new Thickness(20);frame.RowSpacing=12;left.RowSpacing=10;right.RowSpacing=10;
            window.Content=frame;Select();
            await window.ShowDialog<bool>(owner);
        }
    }
}
