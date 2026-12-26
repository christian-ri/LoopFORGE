using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Revit2027;

internal sealed partial class EmitterWindow:Window
{
    internal FloorBuilding Project {get;private set;}
    readonly TreeView tree=new(){BorderThickness=new(0),Padding=new(4)};
    readonly StackPanel details=new(){Margin=new(20,0,0,0)};
    readonly TextBlock notice=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,8)};
    readonly TextBox flow=new(),ret=new(),share=new(),margin=new();
    readonly TextBox bridge=new(),pickup=new(),basis=new();
    readonly ComboBox mode=new(){ItemsSource=new[]{"Nur Fußboden","Nur Heizkörper","Gemischt","FBH zuerst · Rest automatisch"},Padding=new(5)};
    readonly Brush petrol=new SolidColorBrush(Color.FromRgb(9,99,117));
    readonly Grid layout=new(){Margin=new(18),Background=Brushes.White};
    BuildingFloorResult? study;
    int index;
    bool updating,busy;
    FloorRoom Current=>Project.Rooms[index];
    RoomFloor? Result=>study?.Rooms.Single(x=>x.Input.Id==Current.Id);
    static TextBlock Text(string text,double size=13,bool bold=false)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,
        FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Margin=new(0,3,0,3)};
    Button Action(string title,Func<Task> action,bool primary=false)
    {
        var b=new Button{Content=title,Padding=new(11,6,11,6),Margin=new(0,4,8,4)};
        if(primary){b.Background=petrol;b.Foreground=Brushes.White;}
        b.Click+=async(_,_)=>await Run(action);return b;
    }
    static StackPanel Field(string title,Control field,double width)
    {
        var stack=new StackPanel{Width=width,Margin=new(0,0,12,0)};
        if(field.Parent is StackPanel previous)previous.Children.Remove(field);
        stack.Children.Add(Text(title,12));field.Padding=new(5);stack.Children.Add(field);return stack;
    }
    internal EmitterWindow(FloorBuilding project,BuildingFloorResult? result)
    {
        Project=project;study=result is {DesignAttempted:true}?result:null;
        Title="LoopFORGE · Heizsysteme je Raum";
        Width=Math.Min(1180,SystemParameters.WorkArea.Width);Height=Math.Min(765,SystemParameters.WorkArea.Height);
        MinWidth=800;MinHeight=485;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Content=layout;
        layout.ColumnDefinitions.Add(new(){Width=new(36,GridUnitType.Star)});
        layout.ColumnDefinitions.Add(new(){Width=new(64,GridUnitType.Star)});
        foreach(var height in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto})
            layout.RowDefinitions.Add(new(){Height=height});
        void Add(UIElement control,int row,int column,int span=1)
        {Grid.SetRow(control,row);Grid.SetColumn(control,column);Grid.SetColumnSpan(control,span);layout.Children.Add(control);}
        var top=new StackPanel();
        Add(top,0,0,2);
        var settings=new WrapPanel();
        top.Children.Add(Text("Heizflächen und Leistungsbedarf",20,true));top.Children.Add(settings);
        var climate=Text(project.Site==null?"Standort fehlt":$"{project.Site.Municipality}  ·  {project.OutsideC:G} °C außen",14,true);
        climate.Margin=new(0,24,24,0);climate.Foreground=petrol;
        settings.Children.Add(climate);
        flow.Text=project.FlowC.ToString("R");ret.Text=project.ReturnC.ToString("R");
        settings.Children.Add(Field("Vorlauf °C",flow,88));settings.Children.Add(Field("Rücklauf °C",ret,88));
        var refresh=Action("Auslegung aktualisieren",Recalculate,true);refresh.Margin=new(6,20,0,0);
        settings.Children.Add(refresh);
        var review=Action("Kennlinien prüfen",async()=>{
            Commit();
            var update=PanelLibrary.ReviewDrafts(Project);
            if(update.Changes==0){notice.Text="Keine unveränderten, passenden Katalogentwürfe vorhanden.";return;}
            if(MessageBox.Show(this,$"{update.Changes} Katalogpositionen mit der logarithmischen Herstellerumrechnung verknüpfen? "+
                "Nur belegte Temperaturpunkte werden angerechnet.","Kennlinien prüfen",MessageBoxButton.YesNo,
                MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            Project=update.Candidate;study=null;ShowRoom();await Recalculate();
        });
        review.Margin=new(8,20,0,0);
        settings.Children.Add(review);top.Children.Add(notice);
        Add(new Border{Background=Brushes.White,BorderThickness=new(1),BorderBrush=Brushes.LightGray,Child=tree},1,0);
        Add(new ScrollViewer{Content=details,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},1,1);
        var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,9,0,0)};
        footer.Children.Add(new Button{Content="Abbrechen",IsCancel=true,Padding=new(10,6,10,6),Margin=new(0,4,8,4)});
        footer.Children.Add(Action("Übernehmen",()=>{Commit();DialogResult=true;return Task.CompletedTask;},true));
        Add(footer,2,0,2);
        foreach(var t in new[]{flow,ret,share,margin,bridge,pickup,basis})t.TextChanged+=(_,_)=>InvalidateStudy();
        mode.SelectionChanged+=(_,_)=>{
            share.IsEnabled=mode.SelectedIndex==2;
            if(updating)return;
            if(mode.SelectedIndex==0 && Current.Heating?.Groups().Length>0)
            {
                mode.SelectedIndex=3;
                notice.Foreground=Brushes.SaddleBrown;
                notice.Text="Für reinen Fußbodenbetrieb zuerst die Heizkörperpositionen entfernen.";
                return;
            }
            if(!share.IsEnabled)share.Text=mode.SelectedIndex==1?"0":"100";
            else if(share.Text is "0" or "100")share.Text="";
            InvalidateStudy();
        };
        Closing+=(_,e)=>{if(busy && DialogResult!=true)e.Cancel=true;};
        ShowRoom();
        ContentRendered+=async(_,_)=>await Run(Recalculate);
    }

    async Task Run(Func<Task> action)
    {
        if(busy)return;
        busy=true;layout.IsEnabled=false;
        try{await action();}
        catch(Exception ex){notice.Foreground=Brushes.Firebrick;notice.Text=ex.Message;}
        finally{layout.IsEnabled=true;busy=false;}
    }

    void InvalidateStudy()
    {
        if(updating)return;
        bool hadValues=study!=null;
        study=null;
        if(hadValues){BuildTree();ShowResults();}
        notice.Foreground=Brushes.SaddleBrown;notice.Text="Eingaben geändert · Auslegung aktualisieren, um Leistungswerte neu zu bestimmen.";
    }

    void Commit()
    {
        double Read(TextBox t)=>double.Parse(t.Text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
        var fraction=Read(share)/100;
        if(mode.SelectedIndex==2 && !(fraction>0 && fraction<1))throw new FormatException("Für Mischbetrieb einen Bodenanteil zwischen 0 und 100 % angeben.");
        var groups=Current.Heating?.Groups()??[];
        if(mode.SelectedIndex==0 && groups.Length>0)
            throw new InvalidOperationException("Vor „Nur Fußboden“ Heizkörper entfernen oder „FBH zuerst“ wählen.");
        var plan=RoomHeating.Compose(fraction,Read(margin)/100,groups);
        double? Optional(TextBox t)=>string.IsNullOrWhiteSpace(t.Text)?null:Read(t);
        var inputs=new RoomLoadInputs(Optional(bridge),Optional(pickup),basis.Text.Trim(),Current.LoadInputs?.Air);
        bool empty=inputs is {BridgeWK:null,PickupW:null,Air:null};
        if(!empty)inputs.Validate(Current.Name);
        var edited=Current with {
            Heating=Current.Heating==null && plan==new RoomHeating(1,null)?null:plan,
            LoadInputs=empty?null:inputs
        };
        var next=Project with {FlowC=Read(flow),ReturnC=Read(ret),Rooms=Project.Rooms.Select((r,i)=>
            i==index?edited:r).ToArray()};
        BuildingFloor.Preview(next);
        Project=next;
    }

    async Task Recalculate()
    {
        Commit();
        notice.Text="Fußbodenheizung und Heizkörper werden ausgelegt …";
        study=null;
        try
        {
            var snapshot=Project;
            study=await Task.Run(()=>BuildingCalculation.Design(BuildingCalculation.Calculate(snapshot),null));
            notice.Foreground=petrol;
            notice.Text=BuildingCalculation.StatusLabel(study)+" · Vorplanung. Ohne Systemkennlinie bleibt die Bodenleistung offen.";
        }
        catch(Exception ex){notice.Foreground=Brushes.SaddleBrown;notice.Text=ex.Message+" Ohne Auslegung keine Leistungsprognose.";}
        ShowRoom();
    }

    FrameworkElement RoomInputs()
    {
        var content=new StackPanel();
        var choices=RoomDefaults.Presets.ToList();
        var selected=choices.FindIndex(p=>p.Id==Current.RoomTypeId);
        if(selected<0 && RoomDefaults.Suggest(Current.Name) is {} suggestion)selected=choices.IndexOf(suggestion);
        var types=new ComboBox{ItemsSource=choices.Select(p=>p.Display).ToArray(),SelectedIndex=selected};
        content.Children.Add(Text("Vorlage aus dem Bungalow · keine Normwerte. Ersetzt Solltemperatur, einfachen Luftwechsel und Bodengrenze. Getrennte Luftströme bleiben erhalten.",12));
        content.Children.Add(types);
        var apply=Action("Beispielwerte übernehmen",async()=>{
            Commit();
            var changed=choices[types.SelectedIndex].Apply(Current);
            var next=Project with {Rooms=Project.Rooms.Select((r,i)=>i==index?changed:r).ToArray()};
            BuildingFloor.Preview(next);
            Project=next;
            study=null;
            ShowRoom();
            await Recalculate();
        });
        apply.IsEnabled=selected>=0;
        types.SelectionChanged+=(_,_)=>apply.IsEnabled=types.SelectedIndex>=0;
        content.Children.Add(apply);
        var extras=new WrapPanel();
        bridge.Text=Current.LoadInputs?.BridgeWK?.ToString("R")??"";
        pickup.Text=Current.LoadInputs?.PickupW?.ToString("R")??"";
        basis.Text=Current.LoadInputs?.Reference??"";
        extras.Children.Add(Field("Wärmebrücken W/K",bridge,135));
        extras.Children.Add(Field("Aufheizen W",pickup,105));
        extras.Children.Add(Field("Quelle / Begründung",basis,220));
        content.Children.Add(extras);
        content.Children.Add(Text("Leere Felder bleiben offen und gehen nicht in die Schätzung ein. Auch für Null eine Begründung angeben.",12));
        var missing=RoomDefaults.Missing(Current);
        return new Expander{Header=Text(RoomDefaults.Origin(Current)+(missing.Length>0?" · "+missing:" · Raumwerte"),13,true),
            Content=content,IsExpanded=false};
    }

    void ShowRoom()
    {
        updating=true;
        var h=Current.Heating;
        mode.SelectedIndex=h?.FloorShare switch {0=>1,<1=>2,_=>h?.Groups().Length>0?3:0};
        share.Text=((h?.FloorShare??1)*100).ToString("G15");share.IsEnabled=mode.SelectedIndex==2;
        margin.Text=((h?.ReserveFraction??0)*100).ToString("G15");
        details.Children.Clear();
        details.Children.Add(Text($"{Current.Name}    ·    {Current.SetpointC:G} °C",19,true));
        var fields=new WrapPanel{Margin=new(0,6,0,8)};
        fields.Children.Add(Field("Heizsystem",mode,215));
        fields.Children.Add(Field("FBH-Anteil %",share,100));
        fields.Children.Add(Field("Zuschlag %",margin,100));
        details.Children.Add(fields);
        details.Children.Add(Text("Der Zuschlag erhöht das Auslegungsziel. Der FBH-Anteil begrenzt die Anrechnung der geplanten Kreise.",12));
        details.Children.Add(RoomInputs());
        details.Children.Add(results);
        BuildTree();ShowResults();
        updating=false;
    }

    readonly StackPanel results=new();

    void Replace(RadiatorGroup[] groups)
    {
        var h=Current.Heating??new RoomHeating(1,null);
        var plan=RoomHeating.Compose(h.FloorShare,h.ReserveFraction,groups);
        Project=Project with {Rooms=Project.Rooms.Select((r,i)=>i==index?r with {Heating=plan}:r).ToArray()};
        study=null;ShowRoom();
    }

    async Task Edit(RadiatorGroup? group)
    {
        if(study==null)await Recalculate();else Commit();
        var window=new RadiatorWindow(Project,Current,group?.Input,Result is {} value?RadiatorChoices.Required(value,group?.Id):null){Owner=this};
        if(window.ShowDialog()!=true || window.Value is not {} choice)return;
        var list=Current.Heating?.Groups().ToList()??[];
        if(group==null)list.Add(new(RoomHeating.NextId(list),choice));
        else list[list.FindIndex(x=>x.Id==group.Id)]=group with {Input=choice};
        Replace([..list]);await Recalculate();
    }
}
