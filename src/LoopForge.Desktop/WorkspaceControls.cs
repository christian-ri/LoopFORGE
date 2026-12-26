using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    static IBrush B(string color) => Brush.Parse(color);
    static TextBlock T(string? text,double font=14,string color=Ink,bool bold=false) => new()
    {
        Text=text,FontSize=font,Foreground=B(color),FontWeight=bold ? FontWeight.SemiBold : FontWeight.Normal,
        VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis
    };
    static TextBlock Note(string? text,string color=Muted)
    {
        var t=T(text,13,color); t.TextWrapping=TextWrapping.Wrap; t.TextTrimming=TextTrimming.None; return t;
    }
    static StackPanel Stack(double gap,params Control[] controls)
    {
        var s=new StackPanel {Spacing=gap};
        foreach (var c in controls) s.Children.Add(c);
        return s;
    }
    static StackPanel Row(params Control[] controls)
    {
        var s=Stack(10,controls); s.Orientation=Orientation.Horizontal; return s;
    }
    static Grid GridOf(string columns,params Control[] items)
    {
        var g=new Grid {ColumnDefinitions=new ColumnDefinitions(columns)};
        for(int i=0;i<items.Length;i++){ Grid.SetColumn(items[i],i);g.Children.Add(items[i]); }
        return g;
    }
    static Border Box(Control c,string bg="#FFFFFF",int pad=18,bool outlined=true) => new()
    {
        Child=c,Background=B(bg),Padding=new Thickness(pad),CornerRadius=new CornerRadius(9),
        BorderBrush=B(Line),BorderThickness=new Thickness(outlined ? 1 : 0)
    };
    static Button ButtonFor(string label,Action? action=null,bool primary=false)
    {
        var button=new Button { Content=label,Foreground=primary?Brushes.White:B(Ink),Background=B(primary ? Accent : "#FFFFFF"),
            BorderBrush=B(primary ? Accent : Line),FontSize=13,FontWeight=FontWeight.SemiBold,CornerRadius=new(6),
            Padding=new(14,9),VerticalContentAlignment=VerticalAlignment.Center };
        button.Resources["ButtonBackgroundPointerOver"]=B(primary?"#00675D":"#E8F3F6");
        button.Resources["ButtonBackgroundPressed"]=B(primary?"#005B53":"#DAE9EF");
        if(action!=null)button.Click+=(_,_)=>action();
        return button;
    }

    static Control IconFor(string path,string color=Ink,double size=17)=>new Avalonia.Controls.Shapes.Path {
        Data=Geometry.Parse(path),Stroke=B(color),StrokeThickness=1.65,Width=size,Height=size,
        VerticalAlignment=VerticalAlignment.Center,Stretch=Stretch.Uniform};
    static Button IconButton(string path,string tip,Action action,string text="",bool primary=false)
    {
        var b=ButtonFor("",action,primary);
        var icon=IconFor(path,primary?"White":Ink,16);
        b.Content=text.Length==0?icon:Row(icon,T(text,13,primary?"White":Ink,true));
        b.Padding=new(10,8);
        ToolTip.SetTip(b,tip);
        Avalonia.Automation.AutomationProperties.SetName(b,tip);
        return b;
    }
    static Grid Vertical(string heights,params Control[] children)
    {
        var g=new Grid {RowDefinitions=new RowDefinitions(heights)};
        for(int i=0;i<children.Length;i++){ Grid.SetRow(children[i],i);g.Children.Add(children[i]); }
        return g;
    }
    static Control Logo(double size)
    {
        using var image=Resource("Mark.png");
        return new Image {Source=new Bitmap(image),Width=size,Height=size};
    }
}
