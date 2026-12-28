using System.Net.Http;
using LoopForge.Application;

namespace LoopForge.Desktop;

// Catalog originals are outside project folders. Do not fetch anything on startup.
internal static class FloorCatalog
{
    internal static readonly string Folder=Path.Combine(OperatingSystem.IsMacOS()
        ?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Library","Application Support")
        :Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LoopFORGE","artifacts","catalog","ufh-g1");
    const int MaxBytes=32*1024*1024;
    static readonly HttpClient Client=new(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(50),MaxResponseContentBufferSize=MaxBytes};

    internal static async Task<(FloorProduct[] Products,string[] Errors)> Load(bool download=false,string? directory=null)
    {
        var products=new List<FloorProduct>();
        var errors=new List<string>();
        foreach(var source in SurfaceTables.Sources)
        {
            string path=Path.Combine(directory??Folder,source.FileName);
            try
            {
                bool exists=File.Exists(path);
                if(!exists&&!download)continue;
                if(exists&&new FileInfo(path).Length>MaxBytes)throw new InvalidDataException("Datei zu groß.");
                byte[] bytes=exists?await File.ReadAllBytesAsync(path).ConfigureAwait(false)
                    :await Client.GetByteArrayAsync(source.Url).ConfigureAwait(false);
                var parsed=await Task.Run(()=>SurfaceTables.Read(source,bytes,PdfPlan.ReadPage)).ConfigureAwait(false);
                if(!exists)
                {
                    Directory.CreateDirectory(directory??Folder);
                    string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try
                    {
                        await File.WriteAllBytesAsync(temp,bytes).ConfigureAwait(false);
                        File.Move(temp,path);
                    }
                    finally { File.Delete(temp); }
                }
                products.AddRange(parsed);
            }
            catch(Exception e)
            {
                errors.Add(source.Supplier+" · "+e.Message);
            }
        }
        return ([..products],[..errors]);
    }
}
