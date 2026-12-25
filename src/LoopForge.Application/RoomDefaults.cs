using LoopForge.Core;

namespace LoopForge.Application;

// LOAD-10. Explicit planning assumptions from the synthetic bungalow fixture.
// Profiles never alter geometry, supplied air streams, bridge data or external loads.
public sealed record RoomPreset(string Id,string Label,double SetpointC,double AirChangesPerHour,double SurfaceLimitC)
{
    public string Display=>$"{Label} · {SetpointC:G} °C · {AirChangesPerHour:G} 1/h · Boden ≤ {SurfaceLimitC:G} °C";
    public FloorRoom Apply(FloorRoom room)=>Apply(room,room.LoadInputs?.Air!=null);
    public FloorRoom Apply(FloorRoom room,bool explicitStreams)=>room with {
        RoomTypeId=Id,SetpointC=SetpointC,SurfaceLimitC=SurfaceLimitC,
        AirChangesPerHour=explicitStreams?room.AirChangesPerHour:AirChangesPerHour
    };
}

public static class RoomDefaults
{
    public static IReadOnlyList<RoomPreset> Presets {get;}=Array.AsReadOnly(new RoomPreset[]{
        new("bungalow-v1/W","Wohnen / Essen / Küche",21,.5,29),
        new("bungalow-v1/SZ","Schlafen",19,.5,29),
        new("bungalow-v1/N","Nebenraum",20,.5,29),
        new("bungalow-v1/AR","Abstellraum",18,.35,29),
        new("bungalow-v1/F","Flur",20,.5,29),
        new("bungalow-v1/H","Hauswirtschaft",18,.4,29),
        new("bungalow-v1/BAD","Bad",24,.75,33)
    });

    public static RoomPreset? Suggest(string name)
    {
        string? key=name.Trim().ToLowerInvariant() switch
        {
            "wohnen" or "wohnzimmer" or "essen" or "küche" or "wohnen / essen / küche"=>"W",
            "schlafen" or "schlafzimmer"=>"SZ",
            "nebenraum" or "nebenraum nord"=>"N",
            "abstellraum" or "abstellnische"=>"AR",
            "flur" or "diele" or "flur / eingang"=>"F",
            "hauswirtschaft" or "hauswirtschaftsraum" or "hwr"=>"H",
            "bad" or "badezimmer"=>"BAD",
            _=>null
        };
        return key==null?null:Presets.Single(p=>p.Id=="bungalow-v1/"+key);
    }

    public static string Origin(FloorRoom room)
    {
        if(room.RoomTypeId==null)return "Individuelle Raumwerte";
        var preset=Presets.SingleOrDefault(p=>p.Id==room.RoomTypeId);
        if(preset==null)return "Unbekannte Vorlage · Werte prüfen";
        return $"Beispielannahme · {preset.Label}"+(preset.Apply(room)!=room?" · angepasst":"");
    }

    public static string Missing(FloorRoom room)=>(room.LoadInputs?.BridgeWK,room.LoadInputs?.PickupW) switch
    {
        (null,null)=>"Wärmebrücken und Aufheizleistung offen",
        (null,_)=>"Wärmebrücken offen",
        (_,null)=>"Aufheizleistung offen",
        _=>""
    };
}
