using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;

namespace MarketAtEase.Desktop
{
    // Uses the Windows-installed document filter, when one is available.
    internal static class WindowsDocumentFilter
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PropertySpec { public uint Kind; public IntPtr Value; }
        [StructLayout(LayoutKind.Sequential)]
        private struct FullPropertySpec { public Guid PropertySet; public PropertySpec Property; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Chunk
        {
            public uint Id, BreakType, Flags, Locale;
            public FullPropertySpec Attribute;
            public uint SourceId, SourceStart, SourceLength;
        }
        [ComImport,Guid("89BCB740-6119-101A-BCB7-00DD010655AF"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFilter
        {
            [PreserveSig] int Init(uint flags,uint count,IntPtr attributes,out uint resultFlags);
            [PreserveSig] int GetChunk(out Chunk chunk);
            [PreserveSig] int GetText(ref uint count,[Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text);
            [PreserveSig] int GetValue(out IntPtr value);
            [PreserveSig] int BindRegion(IntPtr region,ref Guid iid,out IntPtr result);
        }
        [DllImport("query.dll",CharSet=CharSet.Unicode)]
        private static extern int LoadIFilter(string path,IntPtr outer,out IFilter filter);

        public static bool Contains(string path,string query,CancellationToken token)
        {
            if(FilterContains(path,query,token))return true;
            if(!Path.GetExtension(path).Equals(".pdf",StringComparison.OrdinalIgnoreCase))return false;
            return PdfTextContains(path,query,token);
        }
        private static bool PdfTextContains(string path,string query,CancellationToken token)
        {
            try
            {
                var executable=(Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator).Select(dir=>Path.Combine(dir.Trim((char)34),"pdftotext.exe")).FirstOrDefault(File.Exists);
                if(executable==null)return false;
                var start=new ProcessStartInfo {FileName=executable,Arguments="-q -enc UTF-8 "+(char)34+path+(char)34+" -",UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
                using(var process=Process.Start(start))
                {
                    var output=process.StandardOutput.ReadToEndAsync();var errors=process.StandardError.ReadToEndAsync();
                    var timeout=Stopwatch.StartNew();
                    while(!process.WaitForExit(100))if(token.IsCancellationRequested||timeout.Elapsed.TotalSeconds>15){try{process.Kill();}catch(InvalidOperationException){}token.ThrowIfCancellationRequested();return false;}
                    return process.ExitCode==0&&output.GetAwaiter().GetResult().IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
                }
            }
            catch(Win32Exception){return false;}
        }
        private static bool FilterContains(string path,string query,CancellationToken token)
        {
            IFilter filter=null;
            try
            {
                if(LoadIFilter(path,IntPtr.Zero,out filter)<0||filter==null)return false;
                uint flags;
                // Canonical paragraphs, spaces, hyphens and line breaks.
                if(filter.Init(1|2|4|8,0,IntPtr.Zero,out flags)<0)return false;
                Chunk chunk;
                string tail="";
                while(filter.GetChunk(out chunk)==0)
                {
                    token.ThrowIfCancellationRequested();
                    if((chunk.Flags&1)==0)continue;
                    while(true)
                    {
                        token.ThrowIfCancellationRequested();
                        uint length=4096;
                        var buffer=new StringBuilder((int)length);
                        int code=filter.GetText(ref length,buffer);
                        if(code<0||length==0)break;
                        string text=tail+buffer.ToString();
                        if(text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)return true;
                        tail=text.Substring(Math.Max(0,text.Length-query.Length+1));
                        if(code!=0)break;
                    }
                    tail+=" ";
                }
                return false;
            }
            catch(COMException){return false;}
            catch(DllNotFoundException){return false;}
            finally{if(filter!=null)Marshal.ReleaseComObject(filter);}
        }
    }
}
