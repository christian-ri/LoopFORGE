using System.IO;
using System.Windows;
using System.Windows.Controls;
using LoopForge.Application;
using LoopForge.Core;
using Microsoft.Win32;

namespace LoopForge.Revit2027;

internal sealed partial class HeatingWindow
{
    async Task Desktop()
    {
        if(path==null || Dirty){await Save();if(path==null || Dirty)return;}
        CheckFile();
        if(desktopExe==null)
        {
            var dir=Path.GetDirectoryName(typeof(HeatingWindow).Assembly.Location)!;
            var local=Path.GetFullPath(Path.Combine(dir,"../../../artifacts/desktop/catalog/LoopFORGE.Desktop.exe"));
            if(!File.Exists(local))local=Path.GetFullPath(Path.Combine(dir,"../../../src/LoopForge.Desktop/bin/Release/net10.0/LoopFORGE.Desktop.exe"));
            if(File.Exists(local) && MessageBox.Show(this,"Diese Desktop-Anwendung öffnen?\n"+local,"LoopFORGE",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)desktopExe=local;
        }
        if(desktopExe==null || !File.Exists(desktopExe))
        {
            var choose=new OpenFileDialog{Title="Einmalig die lokale LoopFORGE Desktop-Anwendung wählen",
                Filter="LoopFORGE Desktop|LoopFORGE.Desktop.exe",FileName="LoopFORGE.Desktop.exe"};
            if(choose.ShowDialog(this)!=true)return;
            desktopExe=choose.FileName;
        }
        var start=new System.Diagnostics.ProcessStartInfo(desktopExe){UseShellExecute=false};
        start.ArgumentList.Add(path);
        System.Diagnostics.Process.Start(start);
        notice.Text="Im Desktop speichern, dann hier „Synchronisieren“ wählen · "+path;
    }

    void CheckFile()
    {
        try
        {
            ModelNotices.Local.Check(project);
            if(path!=null && !Engine.Read(path).SequenceEqual(lastFile!))
                throw new InvalidDataException("Datei extern geändert. Erst synchronisieren oder eigenen Stand separat speichern.");
        }
        catch
        {
            result=null;loadReport=null;export.IsEnabled=false;rooms.ItemsSource=null;
            throw;
        }
    }

    Task Save()
    {
        var picker=new SaveFileDialog { Filter="LoopFORGE|*.lpfg",DefaultExt=".lpfg",AddExtension=true,
            Title="Neuen Projektstand speichern · bisherigen Stand behalten",
            FileName=path==null?"Gebäude.lpfg":Path.GetFileNameWithoutExtension(path)+"-neu.lpfg" };
        if(picker.ShowDialog(this)==true)
        {
            if(File.Exists(picker.FileName))throw new InvalidDataException("Datei existiert bereits. Neuen Dateinamen wählen.");
            var text=Snapshot();
            Engine.WriteNew(picker.FileName,text);
            path=picker.FileName;lastInput=text;lastFile=Engine.Read(path);
            Title="LoopFORGE · "+Path.GetFileName(path);
            notice.Text="Gespeichert · "+path;
        }
        return Task.CompletedTask;
    }

    bool Open(bool refresh=false)
    {
        var picker=new OpenFileDialog{Filter="LoopFORGE|*.lpfg"};
        if(Dirty)throw new InvalidDataException("Vor dem Wechsel die eigenen Eingaben als neue Datei speichern.");
        string file;
        if(refresh && path!=null)file=path;
        else {if(picker.ShowDialog(this)!=true)return false;file=picker.FileName;}
        var bytes=Engine.Read(file);
        var incoming=Engine.Parse<FloorBuilding>(bytes);
        bool migration=false;
        try {BuildingReview.MatchSnapshot(captured,incoming);}
        catch(InvalidDataException)
        {
            result=null;loadReport=null;export.IsEnabled=false;rooms.ItemsSource=null;
            notice.Text="Modell geändert · bisherige Ergebnisse veraltet.";
            var update=ModelSync.Propose(captured,incoming);
            string prompt="Betroffene Räume · "+string.Join(", ",update.AffectedRooms)+"\n\n"+
                string.Join("\n",update.Changes)+"\n\nAktuelle Revit-Geometrie als neue Arbeitskopie übernehmen?";
            if(MessageBox.Show(this,prompt,"Synchronisation prüfen",MessageBoxButton.YesNo,
                MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
            if(!Engine.Read(file).SequenceEqual(bytes))throw new InvalidDataException("Datei während der Vorschau geändert.");
            incoming=update.Candidate;
            BuildingReview.MatchSnapshot(captured,incoming);
            migration=true;
        }
        if(incoming.Layout?.Levels.Length>1)throw new InvalidDataException("Revit unterstützt eine Geschossauswahl pro Projekt.");
        BuildingFloor.Preview(incoming);
        ModelEnvelopeAnalysis.Analyze(incoming);
        project=incoming;result=null;ShowProject();
        try {CheckZones();OnVerified?.Invoke(project);} catch(Exception e){
            ModelNotices.Local.Mark(ModelSync.Revision(project),project.Rooms.Select(x=>x.Id));
            notice.Text=e.Message;notice.Foreground=System.Windows.Media.Brushes.SaddleBrown;}
        path=file;lastInput=migration?"":Snapshot();lastFile=bytes;Title="LoopFORGE · "+Path.GetFileName(path);
        if(migration)notice.Text="Arbeitskopie mit aktueller Revit-Geometrie · Hülle, Anbindungen und Zonen prüfen. Separat speichern.";
        return true;
    }
}
