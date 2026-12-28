using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace LoopForge.Desktop;

internal static class PdfPlan
{
    static readonly object Sync = new();
    const string Library = "pdfium";

    internal static int Count(byte[] content) => Open(content, GetPageCount);

    internal static string ReadPage(byte[] content,int number)=>Open(content,document=>
    {
        var page=LoadPage(document,number-1);
        if(page==IntPtr.Zero)throw new InvalidDataException("PDF-Seite fehlt.");
        try
        {
            var text=LoadTextPage(page);
            if(text==IntPtr.Zero)throw new InvalidDataException("PDF-Text fehlt.");
            try
            {
                int count=CountChars(text);
                if(count is <1 or >500000)throw new InvalidDataException("PDF-Textlänge prüfen.");
                var buffer=new ushort[count+1];
                int actual=GetText(text,0,count,buffer);
                if(actual<=1||actual>buffer.Length)throw new InvalidDataException("PDF-Text unlesbar.");
                return new string(buffer.Take(actual-1).Select(c=>(char)c).ToArray());
            }
            finally { CloseTextPage(text); }
        }
        finally { ClosePage(page); }
    });

    [DllImport(Library, EntryPoint = "FPDFText_LoadPage", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr LoadTextPage(IntPtr page);
    [DllImport(Library, EntryPoint = "FPDFText_ClosePage", CallingConvention = CallingConvention.Cdecl)]
    static extern void CloseTextPage(IntPtr text);
    [DllImport(Library, EntryPoint = "FPDFText_CountChars", CallingConvention = CallingConvention.Cdecl)]
    static extern int CountChars(IntPtr text);
    [DllImport(Library, EntryPoint = "FPDFText_GetText", CallingConvention = CallingConvention.Cdecl)]
    static extern int GetText(IntPtr text,int first,int count,[Out] ushort[] buffer);

    internal static Bitmap Render(byte[] content, int pageIndex) => Open(content, document =>
    {
        var page = LoadPage(document, pageIndex);
        if (page == IntPtr.Zero) throw new InvalidDataException("PDF-Seite konnte nicht geladen werden.");
        try
        {
            double width = GetPageWidth(page), height = GetPageHeight(page);
            if (!(width > 0 && height > 0 && width <= 20000 && height <= 20000))
                throw new InvalidDataException("PDF-Seitengröße liegt außerhalb des unterstützten Bereichs.");
            double factor = Math.Min(3, 2200 / Math.Max(width, height));
            int w = Math.Max(1, (int)Math.Ceiling(width * factor));
            int h = Math.Max(1, (int)Math.Ceiling(height * factor));
            var image = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            try
            {
                using var buffer = image.Lock();
                var bitmap = CreateBitmap(w, h, 4, buffer.Address, buffer.RowBytes);
                if (bitmap == IntPtr.Zero) throw new InvalidDataException("PDF-Bildpuffer konnte nicht angelegt werden.");
                try
                {
                    Fill(bitmap, 0, 0, w, h, 0xFFFFFFFF);
                    RenderBitmap(bitmap, page, 0, 0, w, h, 0, 1);
                }
                finally { DestroyBitmap(bitmap); }
                return image;
            }
            catch { image.Dispose(); throw; }
        }
        finally { ClosePage(page); }
    });

    static T Open<T>(byte[] bytes, Func<IntPtr, T> action)
    {
        lock (Sync)
        {
            Init();
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var document = LoadDocument(pinned.AddrOfPinnedObject(), bytes.Length, IntPtr.Zero);
                if (document == IntPtr.Zero) throw new InvalidDataException("PDF ist ungültig oder passwortgeschützt.");
                try { return action(document); }
                finally { CloseDocument(document); }
            }
            finally
            {
                pinned.Free();
                Destroy();
            }
        }
    }

    [DllImport(Library, EntryPoint = "FPDF_InitLibrary", CallingConvention = CallingConvention.Cdecl)]
    static extern void Init();
    [DllImport(Library, EntryPoint = "FPDF_DestroyLibrary", CallingConvention = CallingConvention.Cdecl)]
    static extern void Destroy();
    [DllImport(Library, EntryPoint = "FPDF_LoadMemDocument", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr LoadDocument(IntPtr bytes, int length, IntPtr password);
    [DllImport(Library, EntryPoint = "FPDF_CloseDocument", CallingConvention = CallingConvention.Cdecl)]
    static extern void CloseDocument(IntPtr document);
    [DllImport(Library, EntryPoint = "FPDF_GetPageCount", CallingConvention = CallingConvention.Cdecl)]
    static extern int GetPageCount(IntPtr document);
    [DllImport(Library, EntryPoint = "FPDF_LoadPage", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr LoadPage(IntPtr document, int index);
    [DllImport(Library, EntryPoint = "FPDF_ClosePage", CallingConvention = CallingConvention.Cdecl)]
    static extern void ClosePage(IntPtr page);
    [DllImport(Library, EntryPoint = "FPDF_GetPageWidth", CallingConvention = CallingConvention.Cdecl)]
    static extern double GetPageWidth(IntPtr page);
    [DllImport(Library, EntryPoint = "FPDF_GetPageHeight", CallingConvention = CallingConvention.Cdecl)]
    static extern double GetPageHeight(IntPtr page);
    [DllImport(Library, EntryPoint = "FPDFBitmap_CreateEx", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr CreateBitmap(int width, int height, int format, IntPtr scanStart, int stride);
    [DllImport(Library, EntryPoint = "FPDFBitmap_Destroy", CallingConvention = CallingConvention.Cdecl)]
    static extern void DestroyBitmap(IntPtr bitmap);
    [DllImport(Library, EntryPoint = "FPDFBitmap_FillRect", CallingConvention = CallingConvention.Cdecl)]
    static extern int Fill(IntPtr bitmap, int left, int top, int width, int height, uint color);
    [DllImport(Library, EntryPoint = "FPDF_RenderPageBitmap", CallingConvention = CallingConvention.Cdecl)]
    static extern void RenderBitmap(IntPtr bitmap, IntPtr page, int left, int top, int width, int height, int rotation, int flags);
}
