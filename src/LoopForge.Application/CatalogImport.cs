using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using LoopForge.Core;
using Microsoft.VisualBasic.FileIO;

namespace LoopForge.Application;

public record Quarantine(int Record,string Reason);
public record CatalogBatch(int SchemaVersion,string SourceSha256,Radiator[] Products,Quarantine[] Rejected);

public static class CatalogImport
{
    // One invariant SI schema shared by CSV and flat XML. The authorization is supplied separately.
    static readonly string[] Fields=["id","model","manufacturer","revision","origin","license","familyKey","widthM",
        "heightM","ratedW","ratedExcessK","exponent","minExcessK","maxExcessK","resistancePaS2M6","connection"];

    static IEnumerable<string[]> Records(byte[] bytes,string extension)
    {
        using var stream=new MemoryStream(bytes);
        if(extension==".xml")
        {
            using var reader=XmlReader.Create(stream,new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,
                XmlResolver=null,MaxCharactersInDocument=4194304});
            var root=XDocument.Load(reader).Root;
            if(root?.Name!="radiators" || root.Attribute("schemaVersion")?.Value!="1" ||
                root.Elements().Any(x=>x.Name!="radiator" || x.HasElements || x.Attributes().Any(a=>!Fields.Contains(a.Name.ToString()))))
                throw new InvalidDataException("Expected radiators schema 1 with flat radiator attributes.");
            foreach(var item in root.Elements())yield return Fields.Select(x=>item.Attribute(x)?.Value??"").ToArray();
        }
        else if(extension==".csv")
        {
            using var input=new TextFieldParser(stream,new UTF8Encoding(false,true)){HasFieldsEnclosedInQuotes=true};
            input.SetDelimiters(",");
            if(input.ReadFields() is not {} header || !header.SequenceEqual(Fields))throw new InvalidDataException("Wrong CSV header.");
            while(!input.EndOfData)yield return input.ReadFields()??[];
        }
        else throw new InvalidDataException("Use .csv or .xml.");
    }

    public static CatalogBatch Stage(string path,ProductEvidence evidence,DateOnly date)
    {
        var bytes=Engine.Read(path);
        string digest=Convert.ToHexString(SHA256.HashData(bytes));
        if(!string.Equals(digest,evidence.SourceSha256,StringComparison.OrdinalIgnoreCase) || evidence.Revoked || !evidence.UseAuthorized)
            throw new InvalidDataException("Content digest or use permission does not match.");
        var rejected=new List<Quarantine>();
        var candidates=new List<(int Row,Radiator Item)>();
        int row=0;
        foreach(var fields in Records(bytes,Path.GetExtension(path).ToLowerInvariant()))
        {
            row++;
            try
            {
                if(fields.Length!=Fields.Length || fields.Take(6).Any(string.IsNullOrWhiteSpace) ||
                    fields[0].Length>64 || fields[0].Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
                    throw new FormatException("Check columns, identifiers or provenance.");
                double Value(int i)=>double.TryParse(fields[i],System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,out double v) && double.IsFinite(v) && v>0
                    ? v : throw new FormatException("Invalid "+Fields[i]);
                string? Optional(int i)=>string.IsNullOrWhiteSpace(fields[i])?null:fields[i];
                var item=new Radiator(fields[0],fields[1],fields[2],fields[3],fields[4],fields[5],"user",Optional(6),
                    Value(7),Value(8),Value(9),Value(10),Value(11),Value(12),Value(13),evidence,
                    Optional(14)==null?null:Value(14),Optional(15));
                if(item.RatedExcessK<item.MinExcessK || item.RatedExcessK>item.MaxExcessK)
                    throw new FormatException("Rated point outside valid range.");
                Products.Check(item,date);
                candidates.Add((row,item));
            }
            catch(Exception e) when (e is FormatException or EngineeringException) {rejected.Add(new(row,e.Message));}
        }
        var unique=new List<Radiator>();
        foreach(var g in candidates.GroupBy(x=>x.Item.Id))
            if(g.Count()==1)unique.Add(g.Single().Item);
            else foreach(var x in g)rejected.Add(new(x.Row,"Duplicate ID "+g.Key));
        if(row==0)throw new InvalidDataException("No product rows.");
        return new(1,digest,[..unique],[..rejected.OrderBy(r=>r.Record)]);
    }
}
