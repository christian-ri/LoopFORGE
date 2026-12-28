using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task DesignWithSystem()
        {
            var missing=model.Rooms.Where(r=>r.Heating is not {FloorShare:0} &&
                (r.Exchange==null || r.EffectiveCurves==null ||
                 ActiveLevel.CircuitBoundary is not {WaterReferencedWithInsulatedLeads:true})).ToArray();
            if(missing.Length>0)
            {
                if(!await EditFloorSystem(missing[0],missing.Length>1))return;
            }
            await Calculate(true);
        }

        async Task<bool> EditFloorSystem(FloorRoom? current=null,bool all=false)
        {
            var eligible=model.Rooms.Where(r=>r.Heating is not {FloorShare:0}).ToArray();
            if(eligible.Length==0)throw new InvalidDataException("Zuerst einen Raum mit Fußbodenheizung anlegen.");
            var room=eligible.FirstOrDefault(r=>r.Id==(current??Room)?.Id)??eligible[0];
            var prior=ActiveLevel.CircuitBoundary;
            var estimate=CircuitDownwardBoundary.FromLayers(model,levelId);
            var (products,errors)=await FloorCatalog.Load();
            bool loading=false,manual=false,refreshing=false;
            static ComboBox Pick(string name)=>new(){Name=name,HorizontalAlignment=HorizontalAlignment.Stretch};
            var system=Pick("FloorSystem");
            var cover=Pick("FloorFinish");
            cover.PlaceholderText="Tabellenwert für den Bodenbelag wählen";
            var finishInfo=Note("");
            var evidence=Note("");
            static string Matrix(SurfaceCharacteristic c)=>$"{c.PitchM*1000:G4} mm · kH {c.ReferenceFluxWM2/c.ReferenceExcessK:G5} W/(m² K) · max. ΔT log Hauptzone {c.MaxExcessK:G4} K / Randzone {c.ForField(true).MaxExcessK:G4} K";
            var main=Pick("MainPitch");
            var edge=Pick("EdgePitch");
            main.Margin=new(0,0,6,0);
            edge.Margin=new(6,0,0,0);
            var scope=Pick("FloorScope");
            scope.ItemsSource=eligible.Select(r=>r.Name+" · "+r.Id)
                .Append($"Gesamtes Geschoss · {ActiveLevel.Name} · {eligible.Length} Räume mit FBH").ToArray();
            scope.SelectedIndex=all?eligible.Length:Array.IndexOf(eligible,room);
            FloorRoom[] Selected()=>scope.SelectedIndex==eligible.Length?eligible:[eligible[scope.SelectedIndex]];
            var status=Note("");
            var source=Note("");
            var changes=Note("","#945017");
            var overwrite=Note("Eigene Oberflächenwerte werden ersetzt.","#945017");
            var consent=new CheckBox{Name="ConfirmSystem",Content="Angezeigte Änderungen übernehmen"};
            var align=new CheckBox{Content="Abstand bestehender Randzonen anpassen"};
            var mean=new CheckBox{Content="Mittlere Bodentemperatur schätzen · Vorplanung",
                IsChecked=room.Exchange==null||room.Exchange.MeanFloorCurve};
            var manualInfo=Note("Für eigene Werte einen Raum wählen. Im nächsten Schritt die Kennlinie und das Oberflächenmodell eingeben. Einbaubedingungen gelten je Geschoss.");
            var boundary=Pick("DownwardPath");
            var ways=new List<string>();
            if(prior is {WaterReferencedWithInsulatedLeads:true} && (!prior.GroundLayerEstimate||estimate==prior))ways.Add("Bestehende Einbaubedingungen behalten");
            if(estimate!=null)ways.Add("Vorplanung mit Bodenschichten des Projekts");
            ways.Add("Eigene Werte eingeben");
            boundary.ItemsSource=ways;
            boundary.SelectedIndex=0;
            var details=Note("");
            var confirmed=new CheckBox{Name="ConfirmBoundary",Content="Annahmen für dieses Geschoss bestätigen"};
            var custom=Stack(6,Note("Verlustweg ab Heizwasser. Nur bei vernachlässigbaren Seiten- und Zuleitungsverlusten verwenden."));
            var temperature=Entry(custom,"Temperatur unter der Heizfläche · °C",prior?.TemperatureC.ToString("G10"));
            var resistance=Entry(custom,"Widerstand ab Heizwasser · m²K/W",prior?.ResistanceM2KW.ToString("G10"));
            var proof=Entry(custom,"Quelle oder dokumentierte Annahme",prior?.Source);
            bool Own()=>boundary.SelectedIndex==ways.Count-1;
            bool Layers()=>!Own()&&boundary.SelectedIndex==ways.Count-2&&estimate!=null;
            void UpdateBoundary()
            {
                custom.IsVisible=Own();
                confirmed.IsVisible=Own()||Layers();
                confirmed.IsChecked=false;
                string floorName=model.Ground.Name=="Ground floor over insulation"?"Bodenplatte mit Dämmung":model.Ground.Name;
                details.Text=Own()?"":Layers()
                    ?$"{floorName} · {estimate!.TemperatureC:G4} °C · R {estimate.ResistanceM2KW:N3} m²K/W\n"+
                        "Annahme für die Vorplanung · Sämtliche Bodenschichten liegen unter dem Rohr. Heizwasser und Rohrebene sind gleich warm. Übergangs-, Seiten- und Zuleitungsverluste sind vernachlässigbar.\n"+
                        string.Join(" · ",model.Ground.Layers.Select(l=>$"{(l.Name=="Concrete"?"Beton":l.Name)} {l.ThicknessM*1000:G4} mm · λ {l.ConductivityWMK:G4} W/(m K)"))
                    :$"{prior!.TemperatureC:G4} °C · R {prior.ResistanceM2KW:N3} m²K/W · {prior.Source}";
            }
            boundary.SelectionChanged+=(_,_)=>UpdateBoundary();
            UpdateBoundary();
            var fields=Stack(6,T("Belagswiderstand · m²K/W",12,Muted),cover,finishInfo,
                GridOf("*,*",Stack(4,T("Hauptzone",12,Muted),main),Stack(4,T("Randzone",12,Muted),edge)),
                source,new Expander{Header="Kennwerte und Herkunft",Content=evidence},align,mean,
                Note("Die mittlere Bodentemperatur gibt keine Auskunft über lokale Spitzen."),
                T("Wärmeabgabe nach unten · "+ActiveLevel.Name,14,Ink,true),boundary,details,custom,confirmed,overwrite,changes);
            FloorProduct? Product()=>system.SelectedIndex>=0 && system.SelectedIndex<products.Length?products[system.SelectedIndex]:null;
            SurfaceCharacteristic[] choices=[];
            void UpdatePitch()
            {
                if(Product() is not {} p)return;
                choices=[];
                evidence.Text="Noch keine Kennlinie gewählt.";
                consent.IsChecked=false;
                align.IsChecked=false;
                if(cover.SelectedIndex<0)
                {
                    main.ItemsSource=edge.ItemsSource=Array.Empty<string>();
                    changes.Text="Erst den Belagswert wählen. Zwischenwerte werden nicht interpoliert.";
                    source.Text="";
                    return;
                }
                double selected=p.Covers[cover.SelectedIndex];
                choices=FloorSystems.Choices(model,p,selected);
                var pitches=choices.Select(c=>$"{c.PitchM*1000:G4} mm").ToArray();
                main.ItemsSource=new[]{"Automatisch"}.Concat(pitches).ToArray();
                main.SelectedIndex=0;
                edge.ItemsSource=pitches;
                edge.SelectedIndex=pitches.Length>0?0:-1;
                if(Selected().Length==1 && Selected()[0].FloorSystem is {} previous &&
                   previous.Assembly==p.Name && previous.Digest==p.Digest && previous.CoverM2KW==selected)
                {
                    var requested=previous.Pitches.FirstOrDefault(x=>x.Use!=FieldUse.Main);
                    int match=Array.FindIndex(choices,c=>c.PitchM==requested?.PitchM);
                    if(match>=0)edge.SelectedIndex=match;
                    var primary=previous.Pitches.Where(x=>x.Use!=FieldUse.Perimeter).ToArray();
                    if(primary.Length==1)main.SelectedIndex=1+Array.FindIndex(choices,c=>c.PitchM==primary[0].PitchM);
                }
                if(choices.Length>0)evidence.Text=string.Join("\n",choices.Select(Matrix))+"\n"+
                    string.Join("\n",choices.Select(c=>c.Source).Distinct());
                var curve=p.At(selected)[0];
                source.Text=$"{p.Supplier} · Rohr {p.Tube.OuterM*1000:G4} × {p.Tube.WallM*1000:G4} mm · Innen {p.Tube.Bore()*1000:G4} mm\n"+
                    $"Biegeradius ab {Math.Max(curve.MinBendRadiusM??0,model.Installation?.CoilBendRadiusM??0)*1000:G4} mm · Montage und Temperaturgrenzen prüfen."+
                    (p.Supplier=="Uponor"?" Ohne Belag. Hauptgrenze gilt auch am Rand.":"")+
                    (choices.Length==0?" Kein passender Abstand. Montagevorgaben und Vorlauf prüfen.":"");
                var rooms=Selected();
                align.IsVisible=model.Plan?.Zones.Any(z=>z.Kind==FloorZoneKind.Perimeter && rooms.Any(r=>r.Id==z.RoomId))==true;
                int overrides=rooms.Count(r=>r.FinishM2KW!=selected);
                int sets=rooms.Count(r=>r.FloorSystem!=null || r.SurfaceCharacteristics!=null);
                changes.Text=(sets==0?"":$"Vorhandene Kennliniensätze ersetzen · {sets}. ")+
                    (overrides==0?"":$"Belagswiderstand in {overrides} {(overrides==1?"Raum":"Räumen")} auf {selected:G4} m²K/W ändern. ")+
                    (model.CoilSize!=p.Tube?"Das Rohrmaß ändert sich projektweit. ":"")+
                    "Blindflächen und Trassen bleiben erhalten.";
            }
            void UpdateOverwrite()
            {
                overwrite.IsVisible=mean.IsChecked==true&&Selected().Any(r=>r.Exchange is {MeanFloorCurve:false});
                consent.IsChecked=false;
            }
            void UpdateSystem()
            {
                manualInfo.IsVisible=Product()==null;
                consent.IsVisible=fields.IsVisible=!manualInfo.IsVisible;
                if(Product() is not {} p)return;
                var rooms=Selected();
                refreshing=true;
                mean.IsChecked=rooms.Any(r=>r.Exchange==null)||rooms.All(r=>r.Exchange?.MeanFloorCurve==true);
                UpdateOverwrite();
                cover.ItemsSource=p.Covers.Select(c=>c==0?"0 · ohne Belag":c.ToString("G4")).ToArray();
                int index=rooms.All(r=>r.FinishM2KW==rooms[0].FinishM2KW)?Array.IndexOf(p.Covers,rooms[0].FinishM2KW):-1;
                finishInfo.Text=rooms.Length==1?$"Bisher · {(rooms[0].Finish=="Tile"?"Fliese":rooms[0].Finish)} · {rooms[0].FinishM2KW:G4} m²K/W":
                    "Bisher · "+string.Join(" / ",rooms.Select(r=>r.FinishM2KW).Distinct().Order().Select(r=>r.ToString("G4")))+" m²K/W";
                if(index<0&&rooms.All(r=>r.FinishM2KW==rooms[0].FinishM2KW))
                {
                    index=Array.FindIndex(p.Covers,c=>c>rooms[0].FinishM2KW);
                    if(index>=0)finishInfo.Text+=$"\nVorschlag für die Vorplanung · nächsthöherer Tabellenwert {p.Covers[index]:G4} m²K/W. Aufbau vor Übernahme prüfen.";
                }
                cover.SelectedIndex=index;
                refreshing=false;
                UpdatePitch();
            }
            void Refresh()
            {
                refreshing=true;
                system.ItemsSource=products.Select(p=>p.Supplier+" · "+p.Name).Append("Eigene Kennlinie eingeben …").ToArray();
                int index=Array.FindIndex(products,p=>room.EffectiveCurves?.FirstOrDefault()?.Assembly==p.Name);
                if(index<0)index=Array.FindIndex(products,p=>p.Tube==model.CoilSize);
                system.SelectedIndex=index<0?0:index;
                status.Text=$"{products.Length} Aufbauten lokal verfügbar · Roth, EMPUR und Uponor"+
                    (errors.Length==0?"":"\n"+string.Join("\n",errors)+"\n"+FloorCatalog.Folder);
                refreshing=false;
                UpdateSystem();
            }
            mean.IsCheckedChanged+=(_,_)=>{if(!refreshing)UpdateOverwrite();};
            system.SelectionChanged+=(_,_)=>{if(!refreshing)UpdateSystem();};
            scope.SelectionChanged+=(_,_)=>{if(scope.SelectedIndex>=0)UpdateSystem();};
            cover.SelectionChanged+=(_,_)=>{if(!refreshing)UpdatePitch();};
            var local=new Expander{Header="Lokale Herstellerdaten",IsExpanded=products.Length==0||errors.Length>0};
            var download=ButtonFor("Fehlende Herstellerdaten lokal laden",async()=>{
                if(loading)return;
                loading=true;
                try
                {
                    status.Text="Originaldateien werden geladen und geprüft …";
                    (products,errors)=await FloorCatalog.Load(true);
                    Refresh();
                    local.IsExpanded=products.Length==0||errors.Length>0;
                }
                finally{loading=false;}
            },true);
            local.Content=Stack(6,status,download,Note("Abruf direkt beim Hersteller, ohne Projektdaten. Nutzungsbedingungen beachten. Die Originaldateien bleiben auf diesem Gerät."));
            Refresh();
            var pane=Stack(6,T("Anwenden auf",12,Muted),scope,T("Hersteller und Aufbau",12,Muted),system,manualInfo,fields);
            pane.Children.Insert(local.IsExpanded?0:pane.Children.Count,local);
            bool ok=await Form("FBH-System wählen",pane,()=>{
                if(loading)throw new InvalidDataException("Abruf läuft noch.");
                var rooms=Selected();
                if(Product() is not {} p)
                {
                    if(rooms.Length!=1)throw new InvalidDataException("Für eigene Werte einen einzelnen Raum auswählen.");
                    manual=true;
                    return Task.FromResult(true);
                }
                if(cover.SelectedIndex<0)throw new InvalidDataException("Den zum Aufbau passenden Belagswiderstand wählen.");
                if(choices.Length==0 || edge.SelectedIndex<0 || main.SelectedIndex<0)
                    throw new InvalidDataException("Kein gültiger Abstand gewählt.");
                if(confirmed.IsVisible && confirmed.IsChecked!=true)
                    throw new InvalidDataException("Annahmen zur Wärmeabgabe nach unten prüfen und bestätigen.");
                if(consent.IsChecked!=true)throw new InvalidDataException("Änderungen an den Raumwerten bestätigen.");
                CircuitDownwardBoundary path=Own()?new(ParseNumber(temperature.Text,"Temperatur"),ParseNumber(resistance.Text,"Widerstand"),
                    proof.Text?.Trim()??""){WaterReferencedWithInsulatedLeads=true}:Layers()?estimate!:prior!;
                var next=FloorSystems.Apply(project,levelId,rooms.Select(r=>r.Id).ToArray(),p,p.Covers[cover.SelectedIndex],
                    main.SelectedIndex==0?null:choices[main.SelectedIndex-1].PitchM,choices[edge.SelectedIndex].PitchM,
                    path,true,align.IsVisible&&align.IsChecked==true,mean.IsChecked==true);
                Change(next);
                return Task.FromResult(true);
            },"Weiter",680,760,consent);
            if(ok&&manual)await EditSurfaceCharacteristic(Selected()[0]);
            return ok&&!manual;
        }
    }
}
