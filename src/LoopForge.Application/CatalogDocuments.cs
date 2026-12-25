using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace LoopForge.Application;

// Search positional source records without loading the complete interchange archive into memory.
public static class CatalogDocuments
{
    static string DirectoryPath=>Path.GetDirectoryName(Path.GetFullPath(
        Environment.GetEnvironmentVariable("LOOPFORGE_PANEL_CATALOG")??
        Path.Combine(PanelLibrary.Workspace??AppContext.BaseDirectory,"artifacts","catalog","panels.json.gz")))!;
    public record Document(string Title,string File);
    public static Document[] List()
    {
        var path=Path.Combine(DirectoryPath,"index.json");
        if(!File.Exists(path))return [];
        using var index=JsonDocument.Parse(Engine.Read(path));
        return index.RootElement.GetProperty("documents").EnumerateArray().Select(d=>{
            string Value(string key)=>d.GetProperty(key).GetString()!;
            var name=Value("format")=="VDI3805" ?
                $"VDI 3805/{Value("part")} · {Value("revision")} · {Value("edition")}":
                $"{Value("format")} · {Value("archive")} · {Value("member")}";
            return new Document($"{Value("brand")} · {name}",Value("file"));
        }).ToArray();
    }

    public static string Search(Document document,string query)
    {
        if(!System.Text.RegularExpressions.Regex.IsMatch(document.File,@"\Arecords-[0-9]+\.jsonl\.gz\z"))
            throw new InvalidDataException("Ungültiger Index.");
        using var input=File.OpenRead(Path.Combine(DirectoryPath,document.File));
        using var reader=new StreamReader(new GZipStream(input,CompressionMode.Decompress));
        var result=new StringBuilder();
        var terms=query.Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        int found=0;
        while(reader.ReadLine() is {} line)
        {
            if(!terms.All(t=>line.Contains(t,StringComparison.OrdinalIgnoreCase)))continue;
            using var json=JsonDocument.Parse(line);
            var row=json.RootElement;
            var text=string.Join(";",row.GetProperty("fields").EnumerateArray().Select(x=>x.GetString()));
            if(!terms.All(t=>text.Contains(t,StringComparison.OrdinalIgnoreCase)))continue;
            result.Append(row.GetProperty("row").GetInt32()).Append("  ·  ").AppendLine(text);
            if(++found==100)break;
        }
        return found==0?"Keine Treffer.":result.ToString();
    }
}
