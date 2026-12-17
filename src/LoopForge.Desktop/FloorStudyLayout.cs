using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        BuildingLayout Layout => model.Layout ?? BuildingLayout.Default();
        BuildingStorey ActiveLevel => Layout.Levels.Single(level => level.Id == levelId);

        Control LevelSelector()
        {
            var levels=Layout.Levels.OrderByDescending(level=>level.BaseM).ToArray();
            var select=new ComboBox { ItemsSource=levels.Select(l=>$"{l.Name} · {l.BaseM:+0.00;-0.00;0.00} m").ToArray(),
                SelectedIndex=Array.FindIndex(levels,l=>l.Id==levelId),MinWidth=185,IsEnabled=levels.Length>1 };
            select.SelectionChanged+=(_,_)=>{
                if(!busy && select.SelectedIndex>=0)SwitchLevel(levels[select.SelectedIndex].Id);
            };
            return select;
        }

        async Task EditLayout()
        {
            var current=Layout;
            var rows=Stack(8);
            var levels=new List<(BuildingStorey Level, Func<BuildingStorey> Read, TextBox Height)>();
            var elevation=Stack(4);
            var chained=new CheckBox { Content="Geschosshöhen automatisch verketten",IsChecked=current.ChainElevations };
            var fields=Stack(12,Note("Das Erdgeschoss bleibt auf ±0,00 m. Folgegeschosse beginnen am oberen Abschluss des vorherigen Geschosses."),
                chained,Box(Stack(5,T("Gebäudeschnitt · Geschosshöhen",14,Ink,true),elevation),pad:10),rows);
            chained.IsCheckedChanged+=(_,_)=>RefreshElevation();

            void RefreshElevation()
            {
                elevation.Children.Clear();
                BuildingLayout layout;
                try
                {
                    layout=(current with {Levels=levels.Select(entry=>entry.Read()).ToArray(),
                        ChainElevations=chained.IsChecked==true}).WithChainedElevations();
                }
                catch(FormatException)
                {
                    elevation.Children.Add(Note("Höhen vervollständigen."));
                    return;
                }
                foreach(var level in layout.Levels.OrderByDescending(l=>l.BaseM))
                {
                    var editor=levels.Single(entry=>entry.Level.Id==level.Id).Height;
                    var bar=ButtonFor($"{level.Name}   ·   {level.BaseM:+0.00;-0.00;0.00} m   ·   {level.HeightM:N2} m",
                        ()=>editor.Focus());
                    bar.Height=Math.Clamp(level.HeightM*14,28,64);
                    bar.HorizontalAlignment=HorizontalAlignment.Stretch;
                    bar.Background=B(level.Kind==StoreyKind.Basement?"#DFE8ED":level.Kind==StoreyKind.Ground?"#D6EDF0":"#E8F2F5");
                    elevation.Children.Add(bar);
                }
            }
            void Add(BuildingStorey existing)
            {
                var panel=Stack(6,T(existing.Kind switch {
                    StoreyKind.Ground=>"Erdgeschoss",StoreyKind.Basement=>"Keller",StoreyKind.Attic=>"Dachgeschoss",_=>"Obergeschoss"
                },14,Ink,true));
                var name=Entry(panel,"Geschossname",existing.Name);
                var manual=Stack(6);
                var baseLevel=NumberEntry(manual,"Fußbodenhöhe relativ zum EG · m",existing.BaseM);
                manual.IsVisible=existing.Kind!=StoreyKind.Ground && chained.IsChecked!=true;
                chained.IsCheckedChanged+=(_,_)=>manual.IsVisible=existing.Kind!=StoreyKind.Ground && chained.IsChecked!=true;
                panel.Children.Add(manual);
                var height=Entry(panel,"Geschosshöhe · m",existing.HeightM.ToString("G10"));
                height.TextChanged+=(_,_)=>RefreshElevation();
                var row=Box(panel,pad:10);
                levels.Add((existing,()=>existing with {Name=name.Text?.Trim()??"",
                    BaseM=existing.Kind==StoreyKind.Ground?0:chained.IsChecked==true?existing.BaseM:baseLevel(),HeightM=ParseNumber(height.Text,"Geschosshöhe")},height));
                if(existing.BaseM>0)rows.Children.Insert(0,row);
                else rows.Children.Add(row);
                if(existing.Kind!=StoreyKind.Ground && existing.Draft is not {Rooms.Length:>0} &&
                    existing.Draft?.Underlay==null && existing.Draft?.Plan is not {Zones.Length:>0})
                    panel.Children.Add(ButtonFor("Leeres Geschoss entfernen",()=>{
                        levels.RemoveAll(entry=>entry.Level.Id==existing.Id);rows.Children.Remove(row);RefreshElevation();
                    }));
            }
            void Insert(StoreyKind kind,string name)
            {
                try
                {
                    var existing=levels.Select(entry=>entry.Read()).ToArray();
                    double elevation=kind==StoreyKind.Basement?existing.Min(l=>l.BaseM)-2.5:existing.Max(l=>l.BaseM+l.HeightM);
                    Add(new("L-"+Guid.NewGuid().ToString("N")[..10],name,kind,elevation,2.5));
                    RefreshElevation();
                }
                catch(FormatException e) { SetNote(e.Message,true); }
            }
            foreach(var level in current.Levels.Where(l=>l.BaseM>0).OrderBy(l=>l.BaseM))Add(level);
            foreach(var level in current.Levels.Where(l=>l.BaseM<=0).OrderByDescending(l=>l.BaseM))Add(level);
            RefreshElevation();
            fields.Children.Add(WrapPanelFor(ButtonFor("Keller hinzufügen",()=>Insert(StoreyKind.Basement,"Keller")),
                ButtonFor("Obergeschoss hinzufügen",()=>Insert(StoreyKind.Upper,"Obergeschoss")),
                ButtonFor("Dachgeschoss hinzufügen",()=>Insert(StoreyKind.Attic,"Dachgeschoss"))));
            var roof=new ComboBox { ItemsSource=new[]{"Flachdach","Satteldach","Walmdach"}, SelectedIndex=(int)current.Roof.Kind };
            fields.Children.Add(Stack(4,T("Dachform",13,Ink,true),roof));
            var pitched=Stack(8);
            var pitch=NumberEntry(pitched,"Dachneigung · °",current.Roof.Kind==RoofKind.Flat?35:current.Roof.PitchDegrees);
            var knee=NumberEntry(pitched,"Kniestockhöhe · m",current.Roof.KneeWallM);
            var dormers=NumberEntry(pitched,"Anzahl Gauben",current.Roof.Dormers);
            pitched.IsVisible=roof.SelectedIndex!=0;
            roof.SelectionChanged+=(_,_)=>pitched.IsVisible=roof.SelectedIndex!=0;
            fields.Children.Add(pitched);
            fields.Children.Add(Note("Flachdach-Geschosse können für eine Heizlastabschätzung ausgewertet werden. Für Dachschrägen fehlen noch die thermischen Dachflächen."));
            await Form("Geschosse und Dach",fields,()=>{
                var kind=(RoofKind)roof.SelectedIndex;
                double count=kind==RoofKind.Flat?0:dormers();
                if(count is < 0 or > 30 || count!=Math.Truncate(count))throw new InvalidDataException("Gültige Gaubenanzahl eingeben.");
                var next=new BuildingLayout(levels.Select(entry=>entry.Read()).ToArray(),
                    new(kind,kind==RoofKind.Flat?0:pitch(),kind==RoofKind.Flat?0:knee(),(int)count))
                    {ChainElevations=chained.IsChecked==true};
                next=next.WithChainedElevations();
                next.Validate();
                if(levelId!=BuildingLayout.GroundId)LoadProjection(project,BuildingLayout.GroundId);
                var adjusted=next.ApplyRoomHeights(model);
                foreach(var level in next.Levels.Where(l=>l.Draft!=null))
                    BuildingFloor.Preview(adjusted.Layout!.Project(adjusted,level.Id));
                Change(adjusted);
                return Task.FromResult(true);
            });
        }

        string ExposureText(PlanWall wall,FloorRoom room)
        {
            if(wall.Terrain is not {} ground)return "";
            var areas=EnvelopeGeometry.SplitWall(BuildingGeometry.Distance(wall.Start,wall.End),
                ActiveLevel.BaseM,room.HeightM,ground);
            return $"Brutto · Außenluft {areas.AirAreaM2:N2} m² · Erdreich {areas.SoilAreaM2:N2} m²";
        }

        async Task EditTerrain(PlanWall wall)
        {
            var plan=PlanData;
            var fields=Stack(10,Note("Geländehöhen an den beiden Wandenden relativ zum Erdgeschoss. Die Höhe dazwischen wird linear interpoliert."));
            var enabled=new CheckBox { Content="Gelände an dieser Außenwand erfassen",IsChecked=wall.Terrain!=null };
            fields.Children.Add(enabled);
            var start=NumberEntry(fields,"Gelände am Wandanfang · m",wall.Terrain?.StartElevationM??0);
            var end=NumberEntry(fields,"Gelände am Wandende · m",wall.Terrain?.EndElevationM??0);
            var buffer=new CheckBox { Content="Ganze Wand zu unbeheiztem Raum statt Außenluft",IsChecked=wall.Unheated!=null };
            fields.Children.Add(buffer);
            var temp=Entry(fields,"Nachbarraum · °C",wall.Unheated?.TemperatureC.ToString("G10"));
            var source=Entry(fields,"Quelle oder Annahme der Temperatur",wall.Unheated?.Reference);
            await Form("Wandgrenze",fields,()=>{
                UnheatedBoundary? space=buffer.IsChecked==true
                    ?new(ParseNumber(temp.Text??"","Nachbarraum"),source.Text?.Trim()??""):null;
                if(space!=null && enabled.IsChecked==true)
                    throw new InvalidDataException("Entweder Gelände oder unbeheizten Raum wählen.");
                var terrain=enabled.IsChecked==true?new WallTerrain(start(),end()):null;
                var walls=plan.Walls.Select(w=>w.Id==wall.Id?w with {Terrain=terrain,Unheated=space}:w).ToArray();
                Change(model with {Plan=plan with {Walls=walls}});
                return Task.FromResult(true);
            });
        }
    }
}
