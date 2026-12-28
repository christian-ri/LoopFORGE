using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task EditRoomHeating(RadiatorGroup? group)
        {
            if(Room is not {} room)return;
            var groups=room.Heating?.Groups().ToList()??[];
            var standard=model.Equipment?.Radiator??new RadiatorSize();
            var old=group?.Input??EmitterInput.From(null) with {
                WidthM=standard.WidthM,HeightM=standard.HeightM,DepthM=standard.DepthM,Ports=standard.Ports};
            var catalog=old.Catalog;
            var fields=Stack(10);
            fields.Children.Add(Note("0 % bedeutet Heizkörper. Bei 100 % mit Heizkörper wird nur die Restlast zugeordnet."));
            var share=NumberEntry(fields,"Heizlastanteil Fußbodenheizung · %",(room.Heating?.FloorShare??1)*100);
            var reserve=NumberEntry(fields,"Zuschlag auf die Raumheizlast · %",(room.Heating?.ReserveFraction??0)*100);
            var remove=new CheckBox{Content="Diese Heizkörperposition entfernen"};
            if(group!=null)fields.Children.Add(remove);
            var computed=routed?result?.Rooms.SingleOrDefault(r=>r.Input.Id==room.Id):null;
            double? need=computed==null?null:RadiatorChoices.Required(computed,group?.Id);
            if(need!=null)fields.Children.Add(Note($"Letzte Auslegung · ohne diese Position {need:N0} W offen. Nach Änderungen neu auslegen."));
            var only=new CheckBox{Content="Passend zur letzten Auslegung · je Stück",IsEnabled=need is >0};
            fields.Children.Add(only);
            var query=Entry(fields,"Katalog durchsuchen · z. B. KERMI Profil-K 22 1000 600",null);
            var options=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch};
            fields.Children.Add(options);
            var count=NumberEntry(fields,"Anzahl gleicher Heizkörper",old.Count);
            var header=new CheckBox{Content="An Heizkörperverteiler anschließen",IsChecked=old.ViaHeader};
            fields.Children.Add(header);
            var id=Entry(fields,"Heizkörpermodell oder Produkt-ID",old.Product);
            var evidence=Entry(fields,"Hersteller und Quellenreferenz",old.Source);
            TextBox Number(string label,double? value)=>Entry(fields,label,value?.ToString("R"));
            var width=Number("Breite je Heizkörper · mm",old.WidthM*1000);
            var height=Number("Höhe · mm",old.HeightM*1000);
            var depth=Number("Tiefe · mm",old.DepthM*1000);
            var geometry=new SizeForm("Anschlüsse");
            var connection=geometry.Connection(old.Ports??new());
            var connectionFields=Stack(8,Note(EquipmentEditor.PortHelp));
            SizeFields(connectionFields,geometry);
            fields.Children.Add(new Expander{Header="Anschlusslage und Montage",Content=connectionFields,
                HorizontalAlignment=HorizontalAlignment.Stretch});
            var watts=Number("Bezugsleistung · W",old.Watts);
            var excess=Number("Mittlere Übertemperatur am Bezugspunkt · K",old.Excess);
            var exponent=Number("Kennlinienexponent",old.Exponent);
            var minimum=Number("Kleinste gültige mittlere Übertemperatur · K",old.Minimum);
            var maximum=Number("Größte gültige mittlere Übertemperatur · K",old.Maximum);
            var resistance=Number("Hydraulischer Widerstand · Pa·s²/m⁶ (optional)",old.Resistance);
            fields.Children.Add(Note("Bei gleichem Vorlauf und Raum-Sollwert gilt der kleinste ausreichende belegte Katalogpunkt bis zum Projektrücklauf. Keine Interpolation. Min. und Max. nur für manuelle arithmetische Kennlinien eintragen."));
            fields.Children.Add(ButtonFor("Herstellerdaten durchsuchen",async()=>await Try(async()=>{
                var docs=CatalogDocuments.List();
                var list=new ComboBox{ItemsSource=docs.Select(d=>d.Title).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
                var pane=Stack(8,list);
                var term=Entry(pane,"Artikelnummer oder Suchtext",null);
                var output=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true};
                list.SelectionChanged+=(_,_)=>output.Text="";
                pane.Children.Add(ButtonFor("Suchen",async()=>await Try(async()=>{
                    if(list.SelectedIndex<0)return;
                    var doc=docs[list.SelectedIndex];
                    var search=term.Text??"";
                    list.IsEnabled=term.IsEnabled=false;
                    try {output.Text=await Task.Run(()=>CatalogDocuments.Search(doc,search));}
                    finally {list.IsEnabled=term.IsEnabled=true;}
                })));
                pane.Children.Add(Note("Originalfelder · bis zu 100 Treffer · keine automatische Übernahme."));
                pane.Children.Add(output);
                await Form("Herstellerdaten",pane,()=>Task.FromResult(true),"Schließen");
            })));
            RadiatorChoices.Choice[] matches=[];
            void Search()
            {
                options.SelectedIndex=-1;
                try
                {
                    matches=RadiatorChoices.Options(model,room,query.Text??"",1,need,only.IsChecked==true).Take(100).ToArray();
                    options.ItemsSource=matches.Select(p=>p.Text).ToArray();
                    options.PlaceholderText=matches.Length>0?"Auswahl · bis zu 100 Treffer":"Keine Treffer im lokalen Katalog";
                }
                catch(Exception e){options.PlaceholderText=e.Message;}
            }
            options.SelectionChanged+=(_,_)=>{
                if(options.SelectedIndex<0 || options.SelectedIndex>=matches.Length)return;
                var choice=matches[options.SelectedIndex].Input;
                catalog=choice.Catalog;
                id.Text=choice.Product;evidence.Text=choice.Source;
                watts.Text=choice.Watts?.ToString("R");excess.Text=choice.Excess?.ToString("R");
                exponent.Text=choice.Exponent?.ToString("R");
                width.Text=(choice.WidthM*1000)?.ToString("G10");height.Text=(choice.HeightM*1000)?.ToString("G10");
                depth.Text=(choice.DepthM*1000)?.ToString("G10");
                minimum.Text=choice.Minimum?.ToString("R");maximum.Text=choice.Maximum?.ToString("R");
                resistance.Text=choice.Resistance?.ToString("R");
            };
            only.IsCheckedChanged+=(_,_)=>Search();
            query.TextChanged+=(_,_)=>Search();
            Search();
            double? Read(TextBox field)=>string.IsNullOrWhiteSpace(field.Text)?null:ParseNumber(field.Text,"Heizkörperwert");
            await Form("Heizflächen je Raum",fields,()=>{
                var quantity=count();
                if(quantity!=Math.Truncate(quantity) || quantity is <1 or >40)throw new InvalidDataException("Ganze Anzahl von 1 bis 40 angeben.");
                double floor=share()/100;
                var entry=new EmitterInput(id.Text,evidence.Text,Read(watts),Read(excess),Read(exponent),Read(minimum),
                    Read(maximum),Read(resistance),(int)quantity,header.IsChecked==true,Read(width)/1000,Read(height)/1000,Read(depth)/1000,catalog){Ports=connection()};
                var updated=groups.ToList();
                if(group!=null)
                {
                    if(remove.IsChecked==true)updated.Remove(group);
                    else updated[groups.IndexOf(group)]=group with {Input=entry};
                }
                else if(!string.IsNullOrWhiteSpace(id.Text)||!string.IsNullOrWhiteSpace(evidence.Text)||entry.Watts!=null)
                    updated.Add(new(RoomHeating.NextId(updated),entry));
                var heating=RoomHeating.Compose(floor,reserve()/100,updated);
                ReplaceRoom(room with {Heating=heating});
                return Task.FromResult(true);
            });
        }
    }
}
