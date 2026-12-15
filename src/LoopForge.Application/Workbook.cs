using System.IO.Compression;
using System.Xml.Linq;
using LoopForge.Core;

namespace LoopForge.Application;

internal static class Workbook
{
    // Literal strings are inline cells. User-entered IDs and product names are never Excel formulas.
    internal static void Write(Run run,string path)
    {
        using var zip=ZipFile.Open(path,ZipArchiveMode.Create);
        void Part(string name,XElement xml)
        {
            var entry=zip.CreateEntry(name);
            entry.LastWriteTime=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
            using var s=entry.Open();
            xml.Save(s,SaveOptions.DisableFormatting);
        }
        XNamespace main="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace rel="http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace reference="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace types="http://schemas.openxmlformats.org/package/2006/content-types";
        XElement Ref(string id,string type,string target)=>new(rel+"Relationship",new XAttribute("Id",id),
            new XAttribute("Type",reference.NamespaceName+"/"+type),new XAttribute("Target",target));
        XElement Content(string file,string type)=>new(types+"Override",new XAttribute("PartName","/xl/"+file),
            new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml."+type+"+xml"));
        var content=new XElement(types+"Types",
            new XElement(types+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(types+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),
            Content("workbook.xml","sheet.main"));
        var sheets=new XElement(main+"sheets");
        var relationships=new XElement(rel+"Relationships");
        int count=0;
        void Sheet(string name,object[] headings,IEnumerable<object?[]> values)
        {
            string file="worksheets/sheet"+(++count)+".xml",id="rId"+count;
            content.Add(Content(file,"worksheet"));
            sheets.Add(new XElement(main+"sheet",new XAttribute("name",name),new XAttribute("sheetId",count),new XAttribute(reference+"id",id)));
            relationships.Add(Ref(id,"worksheet",file));
            XElement Cell(object? value)=>value switch
            {
                null=>new(main+"c"),
                double or int=>new(main+"c",new XElement(main+"v",value)),
                _=>new(main+"c",new XAttribute("t","inlineStr"),new XElement(main+"is",new XElement(main+"t",value.ToString())))
            };
            var data=new XElement(main+"sheetData");
            data.Add(new XElement(main+"row",headings.Select(Cell)));
            foreach(var row in values)data.Add(new XElement(main+"row",row.Select(Cell)));
            var columns=new XElement(main+"cols",Enumerable.Range(1,headings.Length).Select(i=>
                new XElement(main+"col",new XAttribute("min",i),new XAttribute("max",i),
                    new XAttribute("width",name=="Review" && i==2 ? 110:22),new XAttribute("customWidth",1))));
            var pane=new XElement(main+"pane",new XAttribute("ySplit",1),new XAttribute("topLeftCell","A2"),
                new XAttribute("activePane","bottomLeft"),new XAttribute("state","frozen"));
            Part("xl/"+file,new XElement(main+"worksheet",new XElement(main+"sheetViews",
                new XElement(main+"sheetView",new XAttribute("workbookViewId",0),pane)),columns,data,
                new XElement(main+"autoFilter",new XAttribute("ref","A1:"+(char)('A'+headings.Length-1)+data.Elements().Count()))));
        }
        List<object?[]> review=[["Project",run.Input.Name],["Origin",run.Input.Origin],
            ["Design SHA-256",run.DesignSha256],["Version",run.Version],["Overall",run.Status],["Release",run.EngineeringApproval]];
        review.AddRange(run.Blockers.Select(reason=>new object?[]{"Hold",reason}));
        Sheet("Review",["Field","Value"],review);
        Sheet("Network",["ID","From","To","Flow (m³/s)","Drop (Pa)","Setting","Length (m)","Bore (m)","Overall","Release"],
            run.Hydraulic.Result.Links.Select(f=>
            {
                var edge=run.Input.Links.Single(e=>e.Id==f.Id);var pipe=edge as Pipe;
                return new object?[]{f.Id,edge.From,edge.To,f.FlowM3S,f.DropPa,f.Setting,pipe?.LengthM,pipe?.DiameterM,run.Status,run.EngineeringApproval};
            }));
        Sheet("Heat",["Emitter","Room","Product","Requested (W)","Available (W)","Unmet (W)","Coverage","Overall","Release"],
            run.Coverage.Select(c=>new object?[]{c.Emitter,c.Room,c.Product,c.RequestedW,c.AvailableW,c.UnmetW,c.Status,run.Status,run.EngineeringApproval}));
        if(run.Work!=null)Sheet("Work",["Stage","ID","Task","Depends on","Inspection","Overall","Release"],
            run.Work.Items.Select(w=>new object?[]{w.Stage,w.Definition.Id,w.Definition.Title,string.Join(", ",w.Definition.Requires),
                w.Inspection,run.Status,run.EngineeringApproval}));
        Part("xl/workbook.xml",new XElement(main+"workbook",sheets));
        Part("_rels/.rels",new XElement(rel+"Relationships",Ref("rId1","officeDocument","xl/workbook.xml")));
        Part("xl/_rels/workbook.xml.rels",relationships);
        Part("[Content_Types].xml",content);
    }
}
