using Avalonia.Controls;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        static readonly HttpClient ClimateHttp=new(new HttpClientHandler { AllowAutoRedirect=false })
        {
            Timeout=TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize=65536
        };

        async Task EditSite()
        {
            const string temperatureLabel="Auslegungs-Außentemperatur · °C";
            var fields=Stack(10);
            var prior=model.Site;
            var town=Entry(fields,"Ort",prior?.Municipality);
            var code=Entry(fields,"Postleitzahl",prior?.PostalCode);
            var country=Entry(fields,"Land",prior?.Country??"Deutschland");
            var status=Note("");
            var climate=prior?.Bwp;
            var local=prior?.Local;
            var token=Environment.GetEnvironmentVariable("LOOPFORGE_BWP_TOKEN")?.Trim();
            using var lookupLifetime=new CancellationTokenSource();
            var tokenForLookup=lookupLifetime.Token;
            bool lookingUp=false;
            var offline=ButtonFor("Klimawert offline suchen",primary:true);
            var lookup=ButtonFor("BWP online abrufen");
            lookup.IsVisible=!string.IsNullOrEmpty(token);
            fields.Children.Add(WrapPanelFor(offline,lookup));
            fields.Children.Add(status);
            var temp=Entry(fields,temperatureLabel,prior==null?null:model.OutsideC.ToString("R"));
            var source=Entry(fields,"Quelle oder Begründung",prior?.Reference);
            var assumed=new CheckBox { Content="Vorläufiger Klimawert",IsChecked=prior?.Assumed??true };
            fields.Children.Add(assumed);
            var manual=ButtonFor("Klimawert manuell bearbeiten");
            fields.Children.Add(manual);
            fields.Children.Add(ButtonFor("BWP-Klimakarte öffnen",async()=>
            {
                if(!await owner.Launcher.LaunchUriAsync(new Uri("https://www.waermepumpe.de/werkzeuge/klimakarte/")))
                    status.Text="Die Klimakarte konnte nicht geöffnet werden.";
            }));

            string? boundCode=prior?.PostalCode;
            string? boundCountry=prior?.Country;
            void ApplyLookup(ClimateLocation found)
            {
                climate=found.Bwp;local=found.Local;
                boundCode=found.PostalCode;boundCountry=found.Country;
                town.Text=found.Municipality;
                temp.Text=(climate?.DesignOutsideC??local!.DesignOutsideC).ToString("R");
                source.Text=found.Reference;
                assumed.IsChecked=found.Assumed;
                RefreshFields();
            }
            void RefreshLookup()
            {
                bool exactCode=country.Text?.Trim()=="Deutschland" && GermanClimate.IsPostalCode(code.Text?.Trim()??"");
                offline.IsEnabled=!lookingUp && exactCode;
                lookup.IsEnabled=!lookingUp && exactCode && !string.IsNullOrEmpty(token);
            }
            void RefreshFields()
            {
                bool fromCatalog=climate!=null || local!=null;
                town.IsReadOnly=temp.IsReadOnly=source.IsReadOnly=fromCatalog;
                assumed.IsEnabled=!fromCatalog;
                manual.IsVisible=fromCatalog;
                status.Text=local!=null
                    ? $"Lokaler Schätzwert · Datensatz {local.Version} · Jahresmittel {local.AnnualMeanC:N1} °C · Bezugshöhe {local.ReferenceAltitudeM:N0} m"
                    : climate!=null
                        ? $"BWP-Datensatz für {climate.PostalCode} · abgerufen am {climate.RetrievedAt.LocalDateTime:d}"
                        : "Die Offline-Suche nutzt abgeleitete Auslegungswerte. Für einen Tabellenwert die Quelle prüfen und manuell übernehmen.";
                RefreshLookup();
            }
            void AddressChanged()
            {
                if(boundCountry!=null && (boundCode!=code.Text?.Trim() || boundCountry!=country.Text?.Trim()))
                {
                    climate=null;local=null;boundCode=boundCountry=null;
                    town.Text=temp.Text=source.Text="";
                    assumed.IsChecked=true;
                }
                RefreshFields();
            }
            offline.Click+=(_,_)=>{
                var found=LocalClimate.Find(code.Text?.Trim()??"");
                if(found==null)status.Text="Keine exakte PLZ im lokalen Datensatz. Bitte eine dokumentierte Quelle verwenden.";
                else ApplyLookup(found);
            };
            lookup.Click+=async(_,_)=>{
                string requested=code.Text?.Trim()??"";
                lookingUp=true;
                RefreshLookup();
                status.Text="BWP-Klimadaten werden abgerufen …";
                try
                {
                    var found=await new GermanClimate(ClimateHttp).LookupAsync(requested,token!,tokenForLookup);
                    if(tokenForLookup.IsCancellationRequested)return;
                    if(requested!=code.Text?.Trim() || country.Text?.Trim()!="Deutschland")
                    {
                        status.Text="Standort geändert. Bitte die aktuelle PLZ abrufen.";
                        return;
                    }
                    ApplyLookup(found);
                }
                catch(OperationCanceledException) when(tokenForLookup.IsCancellationRequested) { }
                catch(ClimateLookupException e)
                {
                    status.Text=e.Error switch {
                        ClimateLookupError.Access=>"Der BWP-Zugang dieser Installation wurde abgelehnt.",
                        ClimateLookupError.Rejected=>"BWP konnte diese PLZ nicht auflösen oder hat die Anfrage abgelehnt.",
                        ClimateLookupError.InvalidResponse=>"Die BWP-Antwort enthält keinen passenden gültigen Klimawert.",
                        _=>"BWP ist gerade nicht erreichbar."
                    }+" Bitte erneut versuchen oder den Wert aus einer dokumentierten Quelle eingeben.";
                }
                finally
                {
                    lookingUp=false;
                    if(!tokenForLookup.IsCancellationRequested)RefreshLookup();
                }
            };
            manual.Click+=(_,_)=>{
                climate=null;local=null;
                source.Text="";
                assumed.IsChecked=true;
                RefreshFields();
                temp.Focus();
            };
            code.TextChanged+=(_,_)=>AddressChanged();
            country.TextChanged+=(_,_)=>AddressChanged();
            RefreshFields();

            await Form("Standort und Auslegungsklima",fields,()=>{
                string postal=code.Text?.Trim()??"";
                string nation=country.Text?.Trim()??"";
                if(nation=="Deutschland" && (postal.Length!=0 || assumed.IsChecked!=true) && !GermanClimate.IsPostalCode(postal))
                    throw new InvalidDataException("Für Deutschland eine fünfstellige Postleitzahl eingeben.");
                double outside=ParseNumber(temp.Text,temperatureLabel);
                var site=new ClimateLocation(town.Text?.Trim()??"",postal,nation,source.Text?.Trim()??"",assumed.IsChecked==true)
                    {Bwp=climate,Local=local};
                Change(model with {OutsideC=outside,Site=site});
                return Task.FromResult(true);
            });
            await lookupLifetime.CancelAsync();
        }

        static string ClimateSource(ClimateLocation site) => site.Local is {} local
            ? $"{site.Reference} · {local.Version} · Jahresmittel {local.AnnualMeanC:N1} °C · Bezugshöhe {local.ReferenceAltitudeM:N0} m"
            : site.Bwp is {} snapshot
            ? $"{site.Reference} · {snapshot.RetrievedAt.LocalDateTime:d}" +
                (snapshot.AnnualMeanC is double mean?$" · Jahresmittel {mean:N1} °C":"") +
                (snapshot.ReferenceAltitudeM is double altitude?$" · Bezugshöhe {altitude:N0} m":"")
            : site.Reference+(site.Assumed?" · Vorläufig":" · Manuell erfasst");
    }
}
