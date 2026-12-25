using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    const string StudioTint="#E2F2EF", StudioAccent="#00786E";

    static Button StudioAction(string title,Action action,bool primary=false)
    {
        var b=ButtonFor(title,action);
        if(primary)
        {
            b.Background=B(StudioAccent);b.BorderBrush=B(StudioAccent);b.Foreground=Brushes.White;
            b.Resources["ButtonBackgroundPointerOver"]=B("#00675D");
            b.Resources["ButtonBackgroundPressed"]=B("#005B53");
        }
        return b;
    }

    Button StudioItem(string label,string icon,Action select,bool active)
    {
        var b=StudioAction("",select);
        string color=active?StudioAccent:Ink;
        b.Content=studioCollapsed?IconFor(icon,color,17):GridOf("25,*",IconFor(icon,color,17),T(label,13,color,active));
        b.HorizontalAlignment=HorizontalAlignment.Stretch;
        b.HorizontalContentAlignment=studioCollapsed?HorizontalAlignment.Center:HorizontalAlignment.Left;
        b.Background=active?B(StudioTint):Brushes.Transparent;b.BorderThickness=new(0);b.Padding=new(9,8);
        ToolTip.SetTip(b,label);Avalonia.Automation.AutomationProperties.SetName(b,label);
        return b;
    }

    bool studioCollapsed, inspectorHidden;
    double inspectorWidth=340;
    int studioGeometryMode;

    void SaveStudioPreferences()
    {
        try {files.StoreStudio(new(studioCollapsed,inspectorHidden,inspectorWidth){GeometryMode=studioGeometryMode});}
        catch(IOException){Tell("Ansichtseinstellungen konnten nicht gespeichert werden.",true);}
        catch(UnauthorizedAccessException){Tell("Ansichtseinstellungen konnten nicht gespeichert werden.",true);}
    }

    Control StudioFrame(Control header,Control work,Control[] sections,Control[] links,Action refresh)
    {
        var sidebar=new DockPanel{Margin=new(8,10)};
        var fold=StudioItem(studioCollapsed?"Navigation aufklappen":"Navigation einklappen","M3 5H21M3 12H21M3 19H21",()=>{
            studioCollapsed=!studioCollapsed;SaveStudioPreferences();refresh();
        },false);
        var end=Stack(4,[..links,fold]);
        DockPanel.SetDock(end,Dock.Bottom);sidebar.Children.Add(end);
        sidebar.Children.Add(new ScrollViewer{Content=Stack(3,sections),HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        var left=new Border {Child=sidebar,Background=B("#F2F6F7"),BorderBrush=B(Line),BorderThickness=new(0,0,1,0)};
        var top=new Border {Child=header,Background=Brushes.White,Padding=new(15,9),BorderBrush=B(Line),BorderThickness=new(0,0,0,1)};
        var shell=Vertical("Auto,*",top,GridOf(studioCollapsed?"54,*":"190,*",left,work));
        shell.Background=B(Paper);
        return shell;
    }

    Control StudioBrand()=>Row(Logo(29),T("LoopFORGE",16,Ink,true));

    internal sealed partial class FloorStudyWindow
    {
        int hydraulicView;
        Control WithInspector(Control work,Control inspector)
        {
            if(owner.inspectorHidden)return work;
            var grid=GridOf($"*,5,{owner.inspectorWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)}",work,
                new GridSplitter{Background=B(Line),ResizeDirection=GridResizeDirection.Columns,HorizontalAlignment=HorizontalAlignment.Stretch},
                new Border {Background=Brushes.White,Child=new ScrollViewer{Content=Pad(Stack(8,T("Eigenschaften",13,Ink,true),inspector))}});
            grid.ColumnDefinitions[0].MinWidth=320;
            var side=grid.ColumnDefinitions[2];side.MinWidth=260;side.MaxWidth=470;
            ((GridSplitter)grid.Children[1]).DragCompleted+=(_,_)=>{
                owner.inspectorWidth=side.ActualWidth;owner.SaveStudioPreferences();
            };
            return grid;
        }

        Control BuildStudio()
        {
            var undoButton=IconButton("M9 4L2 11L9 18M2 11H15Q22 11 22 19","Rückgängig",()=>Restore(false));
            var redoButton=IconButton("M15 4L22 11L15 18M22 11H9Q2 11 2 19","Wiederholen",()=>Restore(true));
            undoButton.IsEnabled=history.CanUndo;redoButton.IsEnabled=history.CanRedo;
            var exportButton=StudioAction("Exportieren",()=>_=Try(ExportStudy));
            exportButton.IsEnabled=CanExport;
            var actions=Row(undoButton,redoButton,StudioAction("Öffnen",()=>_=owner.Guard(owner.Open)),
                StudioAction("Speichern",()=>_=Try(SaveStudy),true),exportButton);
            if(view is PlanView or LoadsView or GraphView or SurfacesView or RoomView)
                actions.Children.Add(StudioAction(owner.inspectorHidden?"Inspektor zeigen":"Inspektor ausblenden",()=>{
                    owner.inspectorHidden=!owner.inspectorHidden;owner.SaveStudioPreferences();Rebuild();
                }));
            actions.Spacing=5;
            var projectStatus=T(location==null?"Entwurf":dirty?"Ungespeichert":"Gespeichert",12,dirty?"#8D501C":StudioAccent,true);
            projectStatus.Margin=new(8,0,10,0);
            var heading=GridOf("148,*,Auto",owner.StudioBrand(),T(project.Name,15,Ink,true),projectStatus);
            var labels=new (string,string,int)[]{
                ("Projektübersicht",HomeIcon,OverviewView),("Gebäude",Icons[3],PlanView),("Standort & Klima",FolderIcon,InputView),
                ("Heizlast","M10 14V4A2 2 0 0 1 14 4V14A5 5 0 1 1 10 14Z",LoadsView),
                ("Heizflächen",Icons[2],SurfacesView),("Rohrnetz & Hydraulik",Icons[0],GraphView),
                ("Abgleich & Varianten",Icons[1],OptimizeView),("Prüfung & Ausgabe",Icons[4],ReviewView)};
            var sections=labels.Select(item=>owner.StudioItem(item.Item1,item.Item2,()=>Navigate(item.Item3),view==item.Item3)).ToArray();
            var title=labels.FirstOrDefault(x=>x.Item3==view).Item1??"Raumdetails";
            Control work=view switch
            {
                InputView=>Settings(),
                PlanView or SurfacesView=>DrawingWorkspace(),
                LoadsView=>LoadWorkspace(),
                RoomView=>Overview(),
                GraphView=>HydraulicWorkspace(),
                OptimizeView=>new ScrollViewer{Content=Stack(12,Note("Die Varianten nutzen dieselbe Geschossgeometrie und dieselben Verlegezonen."),
                    StudioAction("Varianten vergleichen",()=>_=Try(CompareCircuits),true),RoomOverview())},
                ReviewView=>new ScrollViewer{Content=Stack(12,Note("Berechnungsumfang und verwendete Annahmen vor der Ausgabe prüfen."),RoomOverview(),
                    !CanExport?Note("Für einen Bericht zuerst Heizlast oder Heizflächen berechnen."):
                        StudioAction(routed?"Geschossauslegung exportieren":"Heizlastbericht exportieren",()=>_=Try(ExportStudy),true))},
                _=>Dashboard()
            };
            var context=Row(T(CalculationLabel,12,calculationError!=null?"#A63D20":Muted,true),T(ActiveLevel.Name,13,Muted));
            if(view==LoadsView)context.Children.Add(StudioAction("Heizlast berechnen",()=>_=Try(()=>Calculate(false)),true));
            if(view==SurfacesView)context.Children.Add(StudioAction("Kreise auslegen",()=>_=Try(()=>Calculate(true)),true));
            var titleRow=GridOf("*,Auto",T(title,23,Ink,true),context);
            titleRow.Margin=new(0,0,0,10);
            var area=Vertical("Auto,*",titleRow,work);area.Margin=new(15,12,15,10);
            return owner.StudioFrame(GridOf("*,Auto",heading,actions),area,sections,
                [owner.StudioItem("Zu den Projekten",FolderIcon,()=>_=owner.Guard(async()=>{if(await LeaveStudy())owner.Home();}),false)],Rebuild);
        }

        Control Dashboard()
        {
            var levels=Layout.Levels.Select(level=>Layout.Project(project,level.Id)).ToArray();
            var rooms=levels.SelectMany(level=>level.Rooms).ToArray();
            var geometry=new BuildingView(project,levelId,buildingCamera,false){Height=290};
            string next=project.Site==null?"Standort festlegen":rooms.Length==0?"Grundriss erfassen":
                heatLoads==null?"Heizlast berechnen":storeyDesigns.Count==0?"Heizflächen auslegen":"Prüfung & Ausgabe";
            int target=project.Site==null?InputView:rooms.Length==0?PlanView:
                heatLoads==null?LoadsView:storeyDesigns.Count==0?SurfacesView:ReviewView;
            Control Metric(string label,string value)=>Stack(4,T(value,19,Ink,true),T(label,12,Muted));
            var overview=Stack(12,
                Box(GridOf("*,*,*,*",Metric("Geschosse",levels.Length.ToString()),Metric("Räume",rooms.Length.ToString()),
                    Metric("Raumfläche",$"{rooms.Sum(r=>r.FloorAreaM2):N1} m²"),Metric("Raumvolumen",$"{rooms.Sum(r=>r.FloorAreaM2*r.HeightM):N1} m³")),pad:12),
                Box(geometry,pad:0));
            var advice=Stack(11,T("Planungsstand",17,Ink,true),
                Note(project.Site is {} site?$"{site.Municipality} · {project.OutsideC:N1} °C\n{ClimateSource(site)}":"Standort und Auslegungstemperatur offen."),
                Note(heatLoads==null?"Heizlast offen.":$"Summe der Raumziele · {heatLoads.RoomTargetsW/1000:N2} kW"),
                Note(storeyDesigns.Count==0?"Heizflächen offen.":$"Kreisentwürfe auf {storeyDesigns.Count} Geschossen"),
                Note($"Vorlauf / Rücklauf · {project.FlowC:N1} / {project.ReturnC:N1} °C"),
                StudioAction(next,()=>Navigate(target),true));
            return new ScrollViewer{Content=GridOf("*,295",overview,Pad(advice))};
        }

        Control HydraulicWorkspace()
        {
            Button Mode(string description,int target)=>StudioAction(description,()=>{
                hydraulicView=target;Rebuild();
            },hydraulicView==target);
            var options=Row(Mode("Plan und Schema",0),Mode("Schema",1),Mode("Plan",2));
            Control content;
            if(hydraulicView==1)content=Graph();
            else if(hydraulicView==2)content=GeometryPane();
            else
            {
                var resize=new GridSplitter{Background=B(Line),ResizeDirection=GridResizeDirection.Rows,
                    HorizontalAlignment=HorizontalAlignment.Stretch,Height=5};
                var split=Vertical("*,5,205",GeometryPane(),resize,Graph());
                split.RowDefinitions[0].MinHeight=180;split.RowDefinitions[2].MinHeight=110;
                content=split;
            }
            return Vertical("Auto,*",options,WithInspector(content,Details()));

        }

        async Task EditCircuitBoundary()
        {
            var existing=ActiveLevel.CircuitBoundary;
            var fields=Stack(8,Note("Widerstand vom Heizwasser bis zum unteren Bereich belegen. Bei beheizten Nachbarräumen gilt deren Solltemperatur."));
            var temperature=Entry(fields,"Temperatur unter der Heizfläche · °C",existing?.TemperatureC.ToString("G10"));
            var resistance=Entry(fields,"Widerstand ab Heizwasser · m²K/W",existing?.ResistanceM2KW.ToString("G10"));
            var source=Entry(fields,"Quelle oder dokumentierte Annahme",existing?.Source);
            var confirmed=new CheckBox { Content="Bezug Heizwasser bestätigt · Leitungs- und Seitenverluste vernachlässigbar",
                IsChecked=existing?.WaterReferencedWithInsulatedLeads==true };
            fields.Children.Add(confirmed);
            await Form("Einbaubedingungen für "+ActiveLevel.Name,fields,()=>{
                var boundary=new CircuitDownwardBoundary(ParseNumber(temperature.Text,"Temperatur"),
                    ParseNumber(resistance.Text,"Wärmewiderstand"),source.Text?.Trim()??""){WaterReferencedWithInsulatedLeads=confirmed.IsChecked==true};
                var layout=Layout with {Levels=Layout.Levels.Select(l=>l.Id==levelId?l with {CircuitBoundary=boundary}:l).ToArray()};
                Change(model with {Layout=layout});
                return Task.FromResult(true);
            });
        }

        async Task EditSurfaceCharacteristic(FloorRoom room, SurfaceCharacteristic? existing = null)
        {
            var fields = Stack(8, Note("Kennwerte aus einer dokumentierten Systemkennlinie übernehmen. Die Geschossauslegung verwendet aktuell Rohre 16 × 2 mm. Verlegeabstand und Belagswiderstand müssen zum Raum passen."));
            var source = Entry(fields, "Quelle mit Ausgabe oder Prüfbericht", existing?.Source);
            var assembly = Entry(fields, "System und Aufbau ab Heizrohrebene", existing?.Assembly);
            var pitch = Entry(fields, "Verlegeabstand · mm", existing is {} saved ? (saved.PitchM * 1000).ToString("G10") : null);
            var cover = NumberEntry(fields, "Belagswiderstand der Kennlinie · m²K/W", existing?.CoverM2KW ?? room.FinishM2KW);
            var reference = Entry(fields, "Referenz-Übertemperatur (log. Mittel) · K", existing?.ReferenceExcessK.ToString("G10"));
            var flux = Entry(fields, "Wärmestromdichte nach oben am Referenzpunkt · W/m²", existing?.ReferenceFluxWM2.ToString("G10"));
            var exponent = Entry(fields, "Exponent", existing?.Exponent.ToString("G10"));
            var min = Entry(fields, "Kleinste gültige Übertemperatur · K", existing?.MinExcessK.ToString("G10"));
            var max = Entry(fields, "Größte gültige Übertemperatur · K", existing?.MaxExcessK.ToString("G10"));
            fields.Children.Add(Note("Oberfläche · gilt für alle Kennlinien dieses Raums. Ohne feste Rücklauftemperatur folgt jeder Kreis seinem Anteil am Wärmebedarf."));
            var exchange=room.Exchange;
            var coefficient=Entry(fields,"Konvektion · W/(m² K)",exchange?.ConvectionWM2K.ToString("G10"));
            var emissivity=Entry(fields,"Emissionsgrad · 0 bis 1",exchange?.Emissivity.ToString("G10"));
            var radiant=Entry(fields,"Effektive Strahlungstemperatur · °C",(exchange?.RadiantK-273.15)?.ToString("G10"));
            var evidence=Entry(fields,"Quelle der Oberflächenwerte",exchange?.Source);
            var fixedReturn=new CheckBox{Content="Kapazität bei festem Projektrücklauf untersuchen",IsChecked=exchange?.FixedReturn==true};
            fields.Children.Add(fixedReturn);
            var remove = new CheckBox { Content = "Diese Kennlinie entfernen" };
            if (existing != null) fields.Children.Add(remove);
            await Form("Systemkennlinie · " + room.Name, fields, () =>
            {
                var other = (room.SurfaceCharacteristics ?? []).Where(c => c != existing).ToList();
                if (remove.IsChecked != true)
                    other.Add(new(source.Text?.Trim() ?? "", assembly.Text?.Trim() ?? "",
                        ParseNumber(pitch.Text, "Verlegeabstand") / 1000, .012, .016, cover(),
                        ParseNumber(reference.Text, "Referenz-Übertemperatur"), ParseNumber(flux.Text, "Wärmestromdichte"),
                        ParseNumber(exponent.Text, "Exponent"), ParseNumber(min.Text, "Kleinste gültige Übertemperatur"),
                        ParseNumber(max.Text, "Größte gültige Übertemperatur")));
                var transfer=remove.IsChecked==true?exchange:new FloorExchange(evidence.Text?.Trim()??"",
                    ParseNumber(coefficient.Text,"Konvektion"),ParseNumber(emissivity.Text,"Emissionsgrad"),
                    ParseNumber(radiant.Text,"Strahlungstemperatur")+273.15,fixedReturn.IsChecked==true);
                ReplaceRoom(room with { Exchange=transfer,SurfaceCharacteristics = other.Count == 0 ? null : other.OrderBy(c => c.PitchM).ToArray() });
                return Task.FromResult(true);
            });
        }
    }
}
