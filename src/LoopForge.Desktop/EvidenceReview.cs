using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    static string FactStatus(InputFact f)=>f.Value==null?"Fehlt":f.Outdated?"Veraltet":
        f.Status switch {EvidenceStatus.Sourced=>"Mit Quelle",EvidenceStatus.Reviewed=>"Geprüft",_=>"Annahme"};

    static string FactTitle(InputFact f)=>f.Path.Split('/').Last() switch
    {
        "flowC"=>"Vorlauf [°C]","returnC"=>"Rücklauf [°C]","outsideC"=>"Außentemperatur [°C]",
        "setpointC"=>"Raumtemperatur [°C]","groundC"=>"Erdreich [°C]","heightM"=>"Höhe [m]",
        "bridgeWK"=>"Wärmebrücken [W/K]","pickupW"=>"Aufheizung [W]","airChangesPerHour"=>"Luftwechsel [1/h]",
        "conductivityWMK"=>"Wärmeleitfähigkeit [W/(m·K)]","thicknessM"=>"Dicke [m]",
        "fillPressureBar"=>"Fülldruck [bar]","shutoffPa"=>"Pumpendruck [Pa]","supplyM"=>"Vorlauflänge [m]",
        "returnM"=>"Rücklauflänge [m]","densityKgM3"=>"Dichte [kg/m³]","watts"=>"Leistung [W]",
        "maxDropKPa"=>"Druckverlustgrenze [kPa]","maxLengthM"=>"Längengrenze [m]",
        "finishM2KW"=>"Belagswiderstand [m²K/W]","surfaceLimitC"=>"Oberflächengrenze [°C]",
        _=>f.Path.Split('/').Last()
    };

    static async Task<EvidenceMark[]?> ReviewInputs(Window owner,InputFact[] facts,Func<InputFact[]> refresh)
    {
        var w=new Window{Title="Eingabebelege",Width=940,Height=640,MinWidth=740,MinHeight=450,
            Background=B(Paper),ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var search=new TextBox{Name="EvidenceSearch",Watermark="Wert, Raum, Pfad oder Quelle suchen",Margin=new(0,0,10,0)};
        var filter=new ComboBox{ItemsSource=new[]{"Alle","Annahme","Mit Quelle","Geprüft","Fehlt","Veraltet"},SelectedIndex=0,Width=142};
        var count=Note("");
        var names=facts.Where(x=>x.Path.EndsWith("/name",StringComparison.Ordinal)).ToDictionary(x=>x.Path[..^5],x=>x.Value);
        string Context(InputFact f)
        {
            string key=f.Path;
            while(key.LastIndexOf('/') is int i && i>0)
            {
                key=key[..i];
                if(names.TryGetValue(key,out var name))return name+" · ";
            }
            return "";
        }
        var values=new ListBox{SelectionMode=SelectionMode.Multiple,Background=B("#ffffff"),
            ItemTemplate=new FuncDataTemplate<InputFact>((x,_)=>x==null?null:Stack(3,
                GridOf("*,98",T(Context(x)+FactTitle(x)+"  ·  "+(x.Value??"offen"),13,Ink,true),
                    T(FactStatus(x),12,x.Value==null || x.Outdated?"#A44121":Accent,true)),
                T(x.Path,11,Muted)))};
        var selected=Note("Wert auswählen.");
        var state=new ComboBox{Name="EvidenceStatus",ItemsSource=new[]{"Annahme","Mit Quelle","Geprüft"},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var source=new TextBox{Name="EvidenceSource",Watermark="Dokument, Stand und Seite",TextWrapping=Avalonia.Media.TextWrapping.Wrap,MaxHeight=108};
        var reviewer=new TextBox{Watermark="Name der prüfenden Person"};
        var error=Note("","#A44121");
        var save=ButtonFor("Übernehmen",null,true);
        InputFact[] Selection()=>values.SelectedItems?.Cast<InputFact>().ToArray()??[];
        values.SelectionChanged+=(_,_)=>{
            var rows=Selection();
            save.IsEnabled=rows.Length>0 && rows.All(x=>!string.IsNullOrWhiteSpace(x.Value));
            var one=rows.Length==1?rows[0]:null;
            selected.Text=one!=null?$"{one.Path}\n{one.Value??"Wert zuerst ergänzen"}\n{one.RecordedAt?.ToLocalTime():g}":
                $"{rows.Length} Werte ausgewählt";
            state.SelectedIndex=(int)(one?.Status??EvidenceStatus.Assumed);
            source.Text=one?.Source;reviewer.Text=one?.Reviewer;error.Text="";
        };
        state.SelectionChanged+=(_,_)=>reviewer.IsEnabled=state.SelectedIndex==2;
        void Filter()
        {
            string term=search.Text?.Trim()??"";
            var rows=facts.Where(f=>(filter.SelectedIndex==0 || FactStatus(f)==filter.SelectedItem?.ToString()) &&
                $"{Context(f)} {FactTitle(f)} {f.Path} {f.Value} {f.Source}".Contains(term,StringComparison.OrdinalIgnoreCase)).ToArray();
            values.SelectedItems?.Clear();
            values.ItemsSource=rows;
            count.Text=$"{rows.Length} von {facts.Length} Eingaben · Mehrfachauswahl mit Strg oder ⌘";
            if(rows.Length>0)values.SelectedIndex=0;
            else save.IsEnabled=false;
        }
        search.TextChanged+=(_,_)=>Filter();filter.SelectionChanged+=(_,_)=>Filter();
        save.Click+=(_,_)=>{
            try {w.Close(InputEvidence.Update(refresh(),Selection(),(EvidenceStatus)state.SelectedIndex,source.Text,reviewer.Text));}
            catch(Exception e){error.Text=Describe(e);}
        };
        var detail=Stack(9,T("Auswahl",16,Ink,true),selected,T("Status",12,Muted),state,
            T("Quelle oder Begründung",12,Muted),source,T("Geprüft von",12,Muted),reviewer,
            Note("Ein Prüfvermerk gilt nur für die gewählten Werte. Eine Prüfung ist keine Normfreigabe."),error);
        var side=Vertical("*,Auto",new ScrollViewer{Content=detail},Row(ButtonFor("Abbrechen",()=>w.Close()),save));
        side.Margin=new(16,0,0,0);
        var select=ButtonFor("Treffer auswählen",()=>{
            values.SelectedItems?.Clear();
            foreach(var value in values.Items.OfType<InputFact>().Where(f=>!string.IsNullOrWhiteSpace(f.Value)))
                values.SelectedItems?.Add(value);
        });
        var toolbar=Stack(10,T("Eingabebelege",20,Ink,true),GridOf("*,Auto",search,filter),GridOf("*,Auto",count,select));
        toolbar.Margin=new(0,0,0,10);
        var body=Vertical("Auto,*",toolbar,GridOf("*,300",values,side));
        body.Background=B(Paper);body.Margin=new(20);w.Content=body;
        Filter();reviewer.IsEnabled=state.SelectedIndex==2;
        return await w.ShowDialog<EvidenceMark[]?>(owner);
    }

    async Task ReviewNetworkInputs()
    {
        var marks=await ReviewInputs(this,InputEvidence.Inspect(Model),()=>InputEvidence.Inspect(Model));
        if(marks!=null)await Apply(Model with {Evidence=marks},4,run.Inspection?.Input);
    }

    internal sealed partial class FloorStudyWindow
    {
        Control EvidencePanel()
        {
            var facts=InputEvidence.Inspect(project);
            int Count(string name)=>facts.Count(x=>FactStatus(x)==name);
            return Box(Stack(10,T("Hydraulischer Abgleich · Verfahren B",17,Ink,true),
                Note("Entwurf für den Fachbetrieb · Deutsches Normprofil noch nicht validiert.","#984311"),
                Note($"{Count("Annahme")} Annahmen   ·   {Count("Mit Quelle")} mit Quelle   ·   {Count("Geprüft")} geprüft   ·   "+
                     $"{Count("Fehlt")} offene Felder   ·   {Count("Veraltet")} veraltet"),
                Row(StudioAction("Eingaben prüfen",()=>_=Try(EditEvidence)),StudioAction("VdZ-Angaben",()=>_=Try(EditForm))),
                result switch {
                    null or {DistributionStudy:null}=>Note("Für Pumpendaten und Ventilvorschläge ist eine berechnete Geschossauslegung nötig."),
                    {CalculationState:"Calculated"}=>
                        Note("Der Export enthält Pumpenbetriebspunkt, Raumlasten und Ventilvorschläge für das aktive Geschoss."),
                    _=>Note("Auslegung unvollständig. Der Export enthält Diagnosewerte. Ventilvorschläge sind gesperrt.","#984311")
                }));
        }

        // Metadata changes do not change heat or water flow. Keep all projections on the same ledger.
        void Annotate(EvidenceMark[]? marks,ProcedureBInputs? form)
        {
            FloorBuilding Apply(FloorBuilding p)=>p with {Evidence=marks,ProcedureB=form};
            BuildingFloorResult Stamp(BuildingFloorResult r)=>r with {Input=Apply(r.Input)};
            var snapshot=Apply(project);
            if(JsonSerializer.SerializeToUtf8Bytes(snapshot,Engine.Json).Length>4_194_304)
                throw new InvalidDataException("Projekt über 4 MiB. Referenzgeometrie vereinfachen.");
            history.Record(project);
            project=snapshot;model=Apply(model);dirty=true;
            foreach(string key in storeyDesigns.Keys.ToArray())storeyDesigns[key]=Stamp(storeyDesigns[key]);
            if(heatLoads!=null)heatLoads=heatLoads with {Input=project,
                Storeys=heatLoads.Storeys.Select(l=>l with {Study=Stamp(l.Study)}).ToArray()};
            if(result!=null)result=Stamp(result);
            owner.SaveRecovery(project,null,location,savedHash);
            note="Angaben aktualisiert · Projekt speichern.";Rebuild();
        }

        async Task EditEvidence()
        {
            var marks=await ReviewInputs(owner,InputEvidence.Inspect(project),()=>InputEvidence.Inspect(project));
            if(marks!=null)Annotate(marks,project.ProcedureB);
        }

        async Task EditForm()
        {
            var old=project.ProcedureB??new();
            var fields=Stack(8,Note("Nur Angaben aus dem Auftrag und der Vor-Ort-Prüfung eintragen. Leere Felder bleiben offen. Personenbezogene Angaben werden in Projekt und Bericht gespeichert."));
            ComboBox Choice(string title,string[] choices,int index)
            {
                var field=new ComboBox{ItemsSource=choices,SelectedIndex=index,HorizontalAlignment=HorizontalAlignment.Stretch};
                fields.Children.Add(Stack(4,T(title,12,Muted),field));return field;
            }
            var variant=Choice("VdZ-Formular",["Offen","Einzelmaßnahme","Effizienzhaus · Neubau","Effizienzhaus · Sanierung"],
                old.Form==null?0:1+(int)old.Form);
            var applicant=Entry(fields,"Antragsteller",old.Applicant);
            var address=Entry(fields,"Anschrift · Straße, PLZ, Ort",old.Address);
            var site=Entry(fields,"Objektanschrift",old.SiteAddress);
            var contractor=Entry(fields,"Fachbetrieb",old.Contractor);
            var vessel=Choice("Ausdehnungsgefäß geprüft",["Offen","Ja","Nein"],old.VesselChecked switch{true=>1,false=>2,_=>0});
            var pressure=Entry(fields,"Gemessener Fülldruck [bar]",old.FillPressureBar?.ToString("R"));
            var controller=Choice("Differenzdruckregler vorhanden",["Offen","Ja","Nein"],old.DifferentialController switch{true=>1,false=>2,_=>0});
            var details=Entry(fields,"Regler · Zuordnung und Einstellwerte",old.ControllerDetails);
            var notes=Entry(fields,"Bemerkungen",old.Notes);
            static bool? Answer(ComboBox box)=>box.SelectedIndex switch{1=>true,2=>false,_=>null};
            static string? Value(TextBox t)=>string.IsNullOrWhiteSpace(t.Text)?null:t.Text.Trim();
            await Form("Angaben für den Verfahren-B-Entwurf",fields,()=>{
                double? fill=Value(pressure)==null?null:ParseNumber(pressure.Text,"Fülldruck");
                if(fill is double p && (!double.IsFinite(p) || p<0))throw new InvalidDataException("Fülldruck prüfen.");
                var data=new ProcedureBInputs(variant.SelectedIndex==0?null:(ResidentialForm)(variant.SelectedIndex-1),
                    Value(applicant),Value(address),Value(site),Value(contractor),Answer(vessel),fill,Answer(controller),Value(details),Value(notes));
                if(old!=data)Annotate(project.Evidence,data);
                return Task.FromResult(true);
            });
        }
    }
}
