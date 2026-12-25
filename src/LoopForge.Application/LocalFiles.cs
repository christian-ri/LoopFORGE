namespace LoopForge.Application;

public static class LocalFiles
{
    // Windows sync clients can briefly hold files and staging directories during publication.
    static void RetrySharingViolation(Action publish)
    {
        for(int attempt=0;;attempt++)
        {
            try { publish(); return; }
            catch(Exception ex) when(OperatingSystem.IsWindows() && attempt<5 &&
                ex is IOException or UnauthorizedAccessException && (ex.HResult & 0xffff) is 5 or 32 or 33)
            {
                Thread.Sleep(30 << attempt);
            }
        }
    }

    public static void PublishDirectory(string staging,string output) =>
        RetrySharingViolation(()=>Directory.Move(staging,output));

    public static void PublishFile(string temp,string path,bool overwrite,Action checkRevision) =>
        RetrySharingViolation(()=>{
            checkRevision();
            File.Move(temp,path,overwrite);
        });
}
