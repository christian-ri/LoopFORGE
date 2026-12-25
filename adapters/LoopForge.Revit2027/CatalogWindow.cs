using System.Windows;
using System.Windows.Controls;
using LoopForge.Application;

namespace LoopForge.Revit2027;

internal sealed class CatalogWindow : Window
{
    internal CatalogWindow()
    {
        Title="LoopFORGE · Herstellerdaten durchsuchen";
        Width=850;Height=585;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new DockPanel{Margin=new(18)};
        Content=panel;
        void Add(UIElement c){DockPanel.SetDock(c,Dock.Top);panel.Children.Add(c);}
        var select=new ComboBox{ItemsSource=CatalogDocuments.List(),DisplayMemberPath="Title",SelectedIndex=0,Padding=new(6)};
        Add(select);
        Add(new TextBlock{Text="Originalfelder · bis zu 100 Treffer · reine Ansicht ohne Übernahme in die Berechnung",Margin=new(0,10,0,6)});
        var query=new TextBox{Padding=new(6)};
        Add(query);
        var button=new Button{Content="Suchen",IsDefault=true,Margin=new(0,6,0,10),Padding=new(6)};
        Add(button);
        var results=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        panel.Children.Add(results);
        select.SelectionChanged+=(_,_)=>results.Clear();
        button.Click+=async(_,_)=>{
            if(select.SelectedItem is not CatalogDocuments.Document doc)return;
            var search=query.Text;
            select.IsEnabled=query.IsEnabled=button.IsEnabled=false;
            try {results.Text=await Task.Run(()=>CatalogDocuments.Search(doc,search));}
            catch(Exception ex){results.Text=ex.Message;}
            finally {select.IsEnabled=query.IsEnabled=button.IsEnabled=true;}
        };
    }
}
