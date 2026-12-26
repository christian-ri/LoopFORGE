using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using LoopForge.Core;
using Point = LoopForge.Core.Point;
using Path = System.IO.Path;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task OpenUnderlay()
        {
            var list=await owner.StorageProvider.OpenFilePickerAsync(new(){Title="Grundrissunterlage wählen",
                FileTypeFilter=[new FilePickerFileType("Grundrissunterlage"){Patterns=["*.pdf","*.dxf","*.dwg","*.jpg","*.jpeg","*.png"]}]});
            if(list.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
            if(new FileInfo(path).Length>25_000_000)throw new IOException("Unterlage auf höchstens 25 MB verkleinern.");
            var extension=Path.GetExtension(path).ToLowerInvariant();
            string digest=await Task.Run(()=>{
                using var file=File.OpenRead(path);
                return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file));
            });
            PlanUnderlay underlay;
            string[] warnings=[];
            if(extension is ".dxf" or ".dwg")
            {
                LoopForge.Exchange.Drawing drawing;
                try { drawing=await Task.Run(()=>LoopForge.Exchange.Drawing.Open(path)); }
                catch(InvalidDataException e) when(e.Message.Contains("$INSUNITS",StringComparison.Ordinal))
                {
                    LoopForge.Exchange.Drawing? scaled=null;
                    var fields=Stack(10,Note("Die Zeichnung hat keine unterstützte Längeneinheit. Bei einheitenlosen Dateien den Umrechnungsfaktor angeben."));
                    var factor=NumberEntry(fields,"Meter pro Zeichnungseinheit",.001);
                    if(!await Form("CAD-Maßstab",fields,async()=>{
                        double value=factor();
                        if(!(value is > 0 and <= 100))throw new InvalidDataException("CAD-Maßstab prüfen.");
                        scaled=await Task.Run(()=>LoopForge.Exchange.Drawing.Open(path,value));
                        return true;
                    }))return;
                    drawing=scaled!;
                }
                var vertices=drawing.Lines.SelectMany(line=>line.Points).ToArray();
                if(vertices.Length>25000)throw new InvalidDataException("Bitte die CAD-Unterlage auf relevante Kurven und höchstens 25.000 Punkte reduzieren.");
                double left=vertices.Min(p=>p.X),top=vertices.Max(p=>p.Y);
                double width=vertices.Max(p=>p.X)-left,height=top-vertices.Min(p=>p.Y);
                underlay=new(Path.GetFileName(path),null,digest,new(0,0),Math.Max(.01,width),Math.Max(.01,height),1,true){
                    Curves=drawing.Lines.Select(line=>line.Points.Select(p=>new Point(p.X-left,top-p.Y)).ToArray()).ToArray()
                };
                warnings=drawing.Warnings;
            }
            else
            {
                int? page=null;
                Bitmap bitmap;
                if(extension==".pdf")
                {
                    byte[] content=await File.ReadAllBytesAsync(path);
                    int count=await Task.Run(()=>PdfPlan.Count(content));
                    if(count<1)throw new InvalidDataException("PDF enthält keine Grundrissseite.");
                    if(count==1)page=1;
                    else
                    {
                        var fields=Stack(10);
                        var number=NumberEntry(fields,$"Seite · 1 bis {count}",1);
                        if(!await Form("Grundrissseite auswählen",fields,()=>{
                            double value=number();
                            if(value<1 || value>count || value!=Math.Truncate(value))
                                throw new InvalidDataException("Gültige Seitennummer eingeben.");
                            page=(int)value;return Task.FromResult(true);
                        }))return;
                    }
                    bitmap=await Task.Run(()=>PdfPlan.Render(content,page!.Value-1));
                }
                else
                {
                    using var file=File.OpenRead(path);
                    bitmap=Bitmap.DecodeToWidth(file,1800);
                }
                using(bitmap)
                using(var data=new MemoryStream())
                {
                    bitmap.Save(data,80);
                    if(data.Length>1_500_000)throw new InvalidDataException("Die Bildunterlage ist zu groß. Bitte die relevante Fläche zuschneiden.");
                    underlay=new(Path.GetFileName(path),page,digest,new(0,0),
                        bitmap.PixelSize.Width,bitmap.PixelSize.Height,14.0/bitmap.PixelSize.Width,false){Image=data.ToArray()};
                }
            }
            Change(model with {Underlay=underlay});
            viewport.Fit();
            if(!underlay.Calibrated)StartDraw("scale");
            else SetNote(warnings.Length==0?"CAD-Unterlage in Metern geladen. Maßstab im Grundriss prüfen.":
                "CAD-Unterlage geladen. Einige Elemente wurden ausgelassen. "+string.Join(" ",warnings),warnings.Length!=0);
        }
    }
}
