using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LoopForge.Core;

namespace LoopForge.Application;

// UFH-002/010/019. Import only reviewed revisions. Changes to a table require a new mapping.
public record FloorProduct(string Supplier,string Name,CoilSize Tube,SurfaceCharacteristic[] Curves)
{
    public string Digest {get;init;}="";
    public double[] Covers=>Curves.Select(c=>c.CoverM2KW).Distinct().Order().ToArray();
    public SurfaceCharacteristic[] At(double cover)=>Curves.Where(c=>c.CoverM2KW==cover).OrderBy(c=>c.PitchM).ToArray();
}

public sealed record SurfaceSource(string Supplier,string FileName,string Url,string Sha256);
public static class SurfaceTables
{
    public static IReadOnlyList<SurfaceSource> Sources {get;}=[
        new("Roth","roth-tacker.pdf","https://www.roth-werke.de/fileadmin/user_upload/pdf/TI_FHS_Original_Tacker-System_2_.pdf",
            "EB91EA918BDE6B5939359D736C1BF704E8EF8D4E099205571C8AA329CDAD3513"),
        new("EMPUR","empur-optimal.pdf","https://empur.com/dl/empur-optimal-ii-trockenbausystem-2.pdf",
            "13A75DEC022332179B052727C2A9E3FECD02DE4309B62D4AC1E90B9E2EFE9123"),
        new("Uponor","uponor-18.zip","https://www.uponor.com/getmedia/40080b98-df2b-4cff-8dd1-b15e43f46578/PART18-Uponor-DE-DEU-201309-20230515-KATALOG.zip?sitename=Germany",
            "C190D4CF3478859C84AA4399646B9D50D29C8D60C33EE474331D9053A9333BE9")];

    public static FloorProduct[] Read(SurfaceSource source,byte[] content,Func<byte[],int,string> page)
    {
        if(!Sources.Contains(source)||Convert.ToHexString(SHA256.HashData(content))!=source.Sha256)
            throw new InvalidDataException("Unbekannte Dateiversion · "+source.Supplier+". Vorhandene Daten bleiben erhalten.");
        string Page(int n)=>page(content,n).Replace("\r","").Trim();
        string Origin(string part)=>$"{source.Supplier} · {part} · {source.Url} · SHA256 {source.Sha256}";
        FloorProduct[] products=source.Supplier switch {
            "Roth"=>Roth(Page,Origin),"EMPUR"=>Empur(Page,Origin),"Uponor"=>Uponor(content,Origin),
            _=>throw Invalid()};
        foreach(var p in products)
        {
            p.Tube.Validate();
            if(p.Curves.Length==0||p.Curves.DistinctBy(c=>(c.CoverM2KW,c.PitchM)).Count()!=p.Curves.Length)
                throw Invalid();
        }
        // GEO-005. Reviewed hand-bending envelope for these mappings only, see docs/ufh-catalog.md.
        return products.Select(p=>p with {Digest=source.Sha256,Curves=p.Curves.Select(c=>c with {MinBendRadiusM=5*p.Tube.OuterM}).ToArray()}).ToArray();
    }

    static InvalidDataException Invalid()=>new("Heiztabelle unvollständig oder abweichend. Quelle prüfen.");
    static double Number(string s)=>double.TryParse(s.Replace(',','.'),NumberStyles.AllowDecimalPoint,
        CultureInfo.InvariantCulture,out double x)&&double.IsFinite(x)?x:throw Invalid();

    // Limit both published axes. Rounded q and delta can differ slightly from the slope.
    public static SurfaceCharacteristic Linear(string source,string name,CoilSize tube,double pitchM,double cover,
        double slope,double mainK,double mainFlux,double edgeK,double edgeFlux,double? supplyLimit=null)
    {
        tube.Validate();
        double upper=Math.Min(mainK,mainFlux/slope),edge=Math.Min(edgeK,edgeFlux/slope);
        if(!(pitchM is >=.12 and <=.35 && cover is >=0 and <=5 && slope>0 && upper>.01 &&
            edge>=upper && edge<=120 && upper*slope<=2000))throw Invalid();
        // The published straight line starts at zero. Use the existing solver floor of 0.01 K.
        return new(source,name,pitchM,tube.Bore(),tube.OuterM,cover,upper,slope*upper,1,.01,upper)
            {PerimeterMaxExcessK=edge,SupplyLimitC=supplyLimit};
    }

    static FloorProduct[] Roth(Func<int,string> page,Func<string,string> source)
    {
        var tubes=Regex.Matches(page(4),@"(?m)^(\d+) \[(\d+,\d+)\]").Take(2).ToArray();
        if(tubes.Length!=2)throw Invalid();
        var result=new List<FloorProduct>();
        foreach(var (first,i) in new[]{(12,0),(16,1)})
        {
            var tube=new CoilSize(Number(tubes[i].Groups[1].Value)/1000,Number(tubes[i].Groups[2].Value)/1000);
            string name=FormattableString.Invariant($"Original-Tacker · DUOPEX S5 · {tube.OuterM*1000:G4} × {tube.WallM*1000:G4} mm · Überdeckung 45 mm");
            var records=new List<SurfaceCharacteristic>();
            foreach(int n in new[]{first,first+1})
            {
                double cover=-1;
                foreach(var line in page(n).Split('\n'))
                {
                    var r=Regex.Match(line,@"^R.B = ([0-9,]+)");
                    if(r.Success)cover=Number(r.Groups[1].Value);
                    var m=Regex.Match(line,@"^VA (\d+) ([\d,]+) (\d+) (\d+) (\d+) (\d+)\s*$");
                    if(!m.Success)continue;
                    double C(int index)=>Number(m.Groups[index].Value);
                    if(C(1)<12)continue;
                    records.Add(Linear(source($"S. {n} · VA {C(1)}"),name,tube,C(1)/100,cover,
                        C(2),C(4),C(3),C(6),C(5)));
                }
            }
            if(records.Count!=(i==0?12:16))throw Invalid();
            result.Add(new("Roth",name,tube,[..records]));
        }
        return [..result];
    }

    static FloorProduct[] Empur(Func<int,string> page,Func<string,string> source)
    {
        var products=new List<FloorProduct>();
        double tubeLimit=Number(Regex.Match(page(28),@"Dauerbetriebstemperatur \+ (\d+) °C").Groups[1].Value);
        foreach(int n in new[]{32,34,37,39})
        {
            var text=page(n);
            var dimensions=Regex.Match(text,@"PE-RT/AL/PE-RT (\d+) x ([\d,]+)");
            var tube=new CoilSize(Number(dimensions.Groups[1].Value)/1000,Number(dimensions.Groups[2].Value)/1000);
            string name="OPTIMAL II · "+(text.Contains("Aluminium")?"Alu":"Stahl")+" · "+
                (text.Contains("Trockenestrichplatte")?"Trockenestrich 20 mm":"Heizestrich 35 mm")+" · KLIMAPEX 16 × 2 mm";
            double[][] Rows(string prefix)=>text.Split('\n').Where(l=>Regex.IsMatch(l,"^"+prefix))
                .Select(l=>Regex.Matches(l,@"\d+,\d+").Select(m=>Number(m.Value)).ToArray()).ToArray();
            var covers=Rows("Bodenbelagswiderstand");
            var slopes=Rows(@"0,\d+ m ");
            var limits=Rows(@"(9|15) Grenzheizmittel");
            var flux=Rows("K Grenzwärme");
            if(covers.Length!=1||covers[0].Length!=4||slopes.Length!=2||slopes.Any(r=>r.Length!=5)||
                limits.Length!=4||flux.Length!=4||limits.Concat(flux).Any(r=>r.Length!=4))throw Invalid();
            var records=new List<SurfaceCharacteristic>();
            for(int i=0;i<2;i++)
            for(int j=0;j<4;j++)
                records.Add(Linear(source($"S. {n} · Rohrgrenze S. 28"),name,tube,slopes[i][0],covers[0][j],
                    slopes[i][1+j],limits[2*i][j],flux[2*i][j],limits[2*i+1][j],flux[2*i+1][j],tubeLimit));
            products.Add(new("EMPUR",name,tube,[..records]));
        }
        return [..products];
    }

    // Only the heating rows and uncovered test configuration cross-checked against 7F278-F.
    static FloorProduct[] Uponor(byte[] content,Func<string,string> source)
    {
        using var zip=new ZipArchive(new MemoryStream(content),ZipArchiveMode.Read);
        var entry=zip.Entries.Single(e=>e.Name.EndsWith(".vdi",StringComparison.OrdinalIgnoreCase));
        if(entry.Length>1024*1024)throw Invalid();
        using var reader=new StreamReader(entry.Open(),Encoding.Latin1);
        var rows=reader.ReadToEnd().Split('\n').SkipWhile(l=>!l.StartsWith("110;16;;Uponor Tacker;"))
            .Skip(1).TakeWhile(l=>!l.StartsWith("110;")).Select(l=>l.Split(';')).ToArray();
        var pipe=rows.Single(row=>row[0]=="710.01"&&row[8].Contains("MLCP RED"));
        var tube=new CoilSize(Number(pipe[2])/1000,Number(pipe[3])/1000);
        string name="Tacker · MLCP RED · 16 × 2 mm · Zementestrich 45 mm";
        var records=new List<SurfaceCharacteristic>();
        double pitch=0;
        foreach(var row in rows)
        {
            if(row[0]=="710.02")pitch=Number(row[3])/1000;
            if(row[0]!="710.21"||row[2]!="1"||pitch is not (.15 or .20))continue;
            double flux=Number(row[3]),limit=Number(row[9]);
            records.Add(Linear(source("VDI 3805/18 · 20230515 · 7F278-F · ohne Belag, Hauptgrenze auch am Rand"),
                name,tube,pitch,0,Number(row[4]),limit,flux,limit,flux));
        }
        if(records.Count!=2)throw Invalid();
        return [new("Uponor",name,tube,[..records])];
    }
}
