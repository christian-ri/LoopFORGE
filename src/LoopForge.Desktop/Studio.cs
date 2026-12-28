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

    bool studioCollapsed, inspectorHidden, preferGuide;
    double inspectorWidth=340;
    int studioGeometryMode;

    void SaveStudioPreferences()
    {
        try {files.StoreStudio(new(studioCollapsed,inspectorHidden,inspectorWidth){GeometryMode=studioGeometryMode,Guided=preferGuide});}
        catch(IOException){Tell("Ansichtseinstellungen konnten nicht gespeichert werden.",true);}
        catch(UnauthorizedAccessException){Tell("Ansichtseinstellungen konnten nicht gespeichert werden.",true);}
    }

    Control StudioFrame(Control header,Control work,Control[] sections,Control[] links,Action refresh)
    {
        var sidebar=new DockPanel{Margin=new(8,10)};
        var fold=StudioItem(studioCollapsed?"Menü aufklappen":"Menü einklappen","M3 5H21M3 12H21M3 19H21",()=>{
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
            var assistant=owner.StudioItem("Planungsassistent","M4 5H20M4 12H20M4 19H20M8 3V7M15 10V14M10 17V21",()=>SetGuide(true),view==GuideView);
            var title=view==GuideView?"Planungsassistent":labels.FirstOrDefault(x=>x.Item3==view).Item1??"Raumdetails";
            Control work=view switch
            {
                GuideView=>GuideWorkspace(),
                InputView=>Settings(),
                PlanView or SurfacesView=>DrawingWorkspace(),
                LoadsView=>LoadWorkspace(),
                RoomView=>Overview(),
                GraphView=>HydraulicWorkspace(),
                OptimizeView=>new ScrollViewer{Content=Stack(12,TemperaturePanel(),BalanceSchedule(),Note("Die Varianten nutzen dieselbe Geschossgeometrie und dieselben Verlegezonen."),
                    StudioAction("Varianten vergleichen",()=>_=Try(CompareCircuits),true),RoomOverview())},
                ReviewView=>new ScrollViewer{Content=Stack(12,EvidencePanel(),
                    !CanExport?Note("Für einen Bericht zuerst Heizlast oder Heizflächen berechnen."):
                        StudioAction(routed?"Geschossauslegung exportieren":"Heizlastbericht exportieren",()=>_=Try(ExportStudy),true),RoomOverview())},
                _=>Dashboard()
            };
            var context=Row(T(CalculationLabel,12,calculationError!=null?"#A63D20":Muted,true),T(ActiveLevel.Name,13,Muted));
            if(view==LoadsView)context.Children.Add(StudioAction("Heizlast berechnen",()=>_=Try(()=>Calculate(false)),true));
            if(view==SurfacesView)context.Children.Add(StudioAction("Kreise auslegen",()=>_=Try(DesignWithSystem),true));
            if(view==GuideView)
            {
                context=Row(Note(scheduled!=null?"Wird berechnet …":CanExport?CalculationLabel:"Eingaben offen"),
                    LevelSelector(),StudioAction("Fachansicht",()=>SetGuide(false)));
            }
            else if(owner.preferGuide)context.Children.Add(StudioAction("Zum Assistenten",()=>SetGuide(true)));
            var titleRow=GridOf("*,Auto",T(title,23,Ink,true),context);
            titleRow.Margin=new(0,0,0,10);
            var area=Vertical("Auto,*",titleRow,work);area.Margin=new(15,12,15,10);
            return owner.StudioFrame(GridOf("*,Auto",heading,actions),area,[assistant,..sections],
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
                if(existing is {GroundLayerEstimate:true} && boundary.Source==existing.Source)
                {
                    if(resistance.Text==existing.ResistanceM2KW.ToString("G10") && temperature.Text==existing.TemperatureC.ToString("G10")
                        && confirmed.IsChecked==true)boundary=existing;
                    else throw new InvalidDataException("Bei eigenen Werten eine eigene Quelle oder Annahme dokumentieren.");
                }
                var layout=Layout with {Levels=Layout.Levels.Select(l=>l.Id==levelId?l with {CircuitBoundary=boundary}:l).ToArray()};
                Change(model with {Layout=layout});
                return Task.FromResult(true);
            });
        }

        async Task EditSurfaceCharacteristic(FloorRoom room, SurfaceCharacteristic? existing = null)
        {
            var fields = Stack(8, Note("Kennwerte aus einer dokumentierten Systemkennlinie übernehmen. Das Rohrmaß muss zur Bauteilbibliothek passen. Verlegeabstand und Belagswiderstand müssen zum Raum passen."));
            bool local=existing!=null && room.FloorSystem?.Bound?.Contains(existing)==true;
            if(local)fields.Children.Add(Note("Änderungen lösen diese Kennlinie vom Katalog und speichern sie als eigene Eingabe im Projekt. Nutzungsrechte beachten.","#945017"));
            var source = Entry(fields, "Quelle mit Ausgabe oder Prüfbericht", existing?.Source);
            var assembly = Entry(fields, "System und Aufbau ab Heizrohrebene", existing?.Assembly);
            var pitch = Entry(fields, "Verlegeabstand · mm", existing is {} saved ? (saved.PitchM * 1000).ToString("G10") : null);
            var outside=NumberEntry(fields,"Rohraußendurchmesser · mm",(existing?.PipeOutsideM??model.CoilSize.OuterM)*1000);
            var wall=NumberEntry(fields,"Rohrwand · mm",existing==null?model.CoilSize.WallM*1000:(existing.PipeOutsideM-existing.PipeInsideM)*500);
            var cover = NumberEntry(fields, "Belagswiderstand der Kennlinie · m²K/W", existing?.CoverM2KW ?? room.FinishM2KW);
            var reference = Entry(fields, "Referenz-Übertemperatur (log. Mittel) · K", existing?.ReferenceExcessK.ToString("R"));
            var flux = Entry(fields, "Wärmestromdichte nach oben am Referenzpunkt · W/m²", existing?.ReferenceFluxWM2.ToString("R"));
            var exponent = Entry(fields, "Exponent", existing?.Exponent.ToString("R"));
            var min = Entry(fields, "Kleinste gültige Übertemperatur · K", existing?.MinExcessK.ToString("R"));
            var max = Entry(fields, "Größte gültige Übertemperatur · K", existing?.MaxExcessK.ToString("R"));
            var use=new ComboBox{ItemsSource=new[]{"Haupt- und Randzone","Nur Hauptzone","Nur Randzone"},
                SelectedIndex=(int)(existing?.Use??FieldUse.Both)};
            fields.Children.Add(use);
            var perimeter=Entry(fields,"Übertemperatur bis · Randzone in K (optional)",existing?.PerimeterMaxExcessK?.ToString("R"));
            var supply=Entry(fields,"Maximaler Vorlauf · °C (optional)",existing?.SupplyLimitC?.ToString("R"));
            var radius=Entry(fields,"Minimaler Biegeradius · mm (optional)",(existing?.MinBendRadiusM*1000)?.ToString("R"));
            fields.Children.Add(Note("Oberfläche · gilt für alle Kennlinien dieses Raums. Ohne feste Rücklauftemperatur folgt jeder Kreis seinem Anteil am Wärmebedarf."));
            var exchange=room.Exchange;
            var mean=new CheckBox{Content="Mittlere Bodenkennlinie für Vorplanung",IsChecked=exchange==null||exchange.MeanFloorCurve};
            fields.Children.Add(mean);
            var custom=Stack(6);
            fields.Children.Add(custom);
            void UpdateCustom()=>custom.IsVisible=mean.IsChecked!=true;
            mean.IsCheckedChanged+=(_,_)=>UpdateCustom();
            UpdateCustom();
            var coefficient=Entry(custom,"Konvektion · W/(m² K)",exchange?.ConvectionWM2K.ToString("G10"));
            var emissivity=Entry(custom,"Emissionsgrad · 0 bis 1",exchange?.Emissivity.ToString("G10"));
            var radiant=Entry(custom,"Effektive Strahlungstemperatur · °C",(exchange?.RadiantK-273.15)?.ToString("G10"));
            var evidence=Entry(custom,"Quelle der Oberflächenwerte",exchange?.Source);
            var fixedReturn=new CheckBox{Content="Kapazität bei festem Projektrücklauf untersuchen",IsChecked=exchange?.FixedReturn==true};
            fields.Children.Add(fixedReturn);
            var remove = new CheckBox { Content = "Diese Kennlinie entfernen" };
            if (existing != null) fields.Children.Add(remove);
            await Form("Systemkennlinie · " + room.Name, fields, () =>
            {
                var other = (room.SurfaceCharacteristics ?? []).Where(c => c != existing).ToList();
                if (remove.IsChecked != true)
                    other.Add(new(source.Text?.Trim() ?? "", assembly.Text?.Trim() ?? "",
                        ParseNumber(pitch.Text, "Verlegeabstand") / 1000, (outside()-2*wall())/1000, outside()/1000, cover(),
                        ParseNumber(reference.Text, "Referenz-Übertemperatur"), ParseNumber(flux.Text, "Wärmestromdichte"),
                        ParseNumber(exponent.Text, "Exponent"), ParseNumber(min.Text, "Kleinste gültige Übertemperatur"),
                        ParseNumber(max.Text, "Größte gültige Übertemperatur"))
                    {
                        PerimeterMaxExcessK=string.IsNullOrWhiteSpace(perimeter.Text)?null:ParseNumber(perimeter.Text,"Randzone"),
                        Use=(FieldUse)use.SelectedIndex,
                        SupplyLimitC=string.IsNullOrWhiteSpace(supply.Text)?null:ParseNumber(supply.Text,"Vorlauf"),
                        MinBendRadiusM=string.IsNullOrWhiteSpace(radius.Text)?null:ParseNumber(radius.Text,"Biegeradius")/1000
                    });
                if(existing!=null && remove.IsChecked!=true && outside()==existing.PipeOutsideM*1000 &&
                    wall()==(existing.PipeOutsideM-existing.PipeInsideM)*500)
                    other[^1]=other[^1] with {PipeInsideM=existing.PipeInsideM,PipeOutsideM=existing.PipeOutsideM};
                if(existing!=null && remove.IsChecked!=true && other[^1]!=existing && other[^1].Source==existing.Source)
                    other[^1]=other[^1] with {Source="Manuell geändert · Referenz "+existing.Source};
                var transfer=remove.IsChecked==true?exchange:mean.IsChecked==true?
                    FloorExchange.Screening(room.SetpointC,fixedReturn.IsChecked==true):new FloorExchange(evidence.Text?.Trim()??"",
                    ParseNumber(coefficient.Text,"Konvektion"),ParseNumber(emissivity.Text,"Emissionsgrad"),
                    ParseNumber(radiant.Text,"Strahlungstemperatur")+273.15,fixedReturn.IsChecked==true);
                var link=room.FloorSystem;
                if(link!=null && existing!=null && link.Bound?.Contains(existing)==true)
                {
                    if(remove.IsChecked!=true && other[^1]==existing)other.RemoveAt(other.Count-1);
                    else
                    {
                        var remaining=link.Pitches.Where(p=>p.PitchM!=existing.PitchM).ToArray();
                        link=remaining.Length==0?null:link with {Pitches=remaining,Bound=link.Bound.Where(c=>c!=existing).ToArray()};
                    }
                }
                if(link is {Bound:null})throw new InvalidDataException("Fehlendes System zuerst unter FBH-System wählen erneut laden.");
                var updated=room with {FloorSystem=link,Exchange=transfer,
                    SurfaceCharacteristics=other.Count==0?null:other.OrderBy(c=>c.PitchM).ToArray()};
                var pitches=model.PitchM;
                if(remove.IsChecked!=true)
                {
                    double step=ParseNumber(pitch.Text,"Verlegeabstand")/1000;
                    if(step is not (>=.12 and <=.35))throw new InvalidDataException("Im Grundriss sind Abstände von 120 bis 350 mm möglich.");
                    if(!pitches.Contains(step))pitches=[..pitches,step];
                    if(pitches.Length>10)throw new InvalidDataException("Maximal zehn Verlegeabstände im Projekt.");
                    if(Math.Abs(cover()-room.FinishM2KW)>1e-9)throw new InvalidDataException("Belagswiderstand zuerst unter Weitere Raumwerte anpassen.");
                    if(Math.Abs(outside()/1000-model.CoilSize.OuterM)>1e-9||Math.Abs(wall()/1000-model.CoilSize.WallM)>1e-9)
                        throw new InvalidDataException("Rohrmaß zuerst in der Bauteilbibliothek anpassen.");
                }
                Change(model with {Rooms=model.Rooms.Select(r=>r.Id==room.Id?updated:r).ToArray(),PitchM=pitches});
                return Task.FromResult(true);
            });
        }
    }
}
