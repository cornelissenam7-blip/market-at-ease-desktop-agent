using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MarketAtEase.Desktop
{
    internal sealed class PdfSearchWorker : IDisposable
    {
        private readonly JavaScriptSerializer json=new JavaScriptSerializer();
        private Process worker;
        private bool unavailable;

        private static string FindWorker()
        {
            string configured=Environment.GetEnvironmentVariable("MAE_PDF_WORKER");
            if(!String.IsNullOrWhiteSpace(configured)&&File.Exists(configured))return configured;
            foreach(string root in new[]{AppDomain.CurrentDomain.BaseDirectory,Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."))})
            {
                string file=Path.Combine(root,"portable","pdf-extract.mjs");
                if(File.Exists(file))return file;
            }
            return null;
        }

        private bool Start()
        {
            if(unavailable)return false;
            if(worker!=null&&!worker.HasExited)return true;
            DisposeWorker();
            string script=FindWorker();
            string node=(Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator)
                .Where(p=>!String.IsNullOrWhiteSpace(p))
                .Select(p=>Path.Combine(p.Trim((char)34),"node.exe")).FirstOrDefault(File.Exists);
            if(script==null||node==null){unavailable=true;return false;}
            try
            {
                worker=Process.Start(new ProcessStartInfo{FileName=node,Arguments=((char)34)+script+((char)34),UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8});
                worker.ErrorDataReceived+=(sender,eventArgs)=>{};
                worker.BeginErrorReadLine();
                return true;
            }
            catch(System.ComponentModel.Win32Exception){unavailable=true;return false;}
        }

        public bool TryContains(string file,string query,CancellationToken token,out bool matched)
        {
            matched=false;
            if(!Start())return false;
            try
            {
                // Encode non-ASCII characters as JSON escapes to avoid Windows console encoding differences.
                string request=json.Serialize(new Dictionary<string,string>{{"path",file},{"query",query}});
                var ascii=new StringBuilder();
                foreach(char character in request)if(character>127)ascii.Append("\\u"+((int)character).ToString("x4"));else ascii.Append(character);
                worker.StandardInput.WriteLine(ascii.ToString());
                worker.StandardInput.Flush();
                Task<string> pending=worker.StandardOutput.ReadLineAsync();
                var elapsed=Stopwatch.StartNew();
                while(!pending.Wait(100))
                {
                    token.ThrowIfCancellationRequested();
                    if(elapsed.Elapsed.TotalSeconds>180){DisposeWorker();return false;}
                }
                string reply=pending.Result;
                if(reply==null){DisposeWorker();return false;}
                var result=json.Deserialize<Dictionary<string,object>>(reply);
                if(result.ContainsKey("error"))return false;
                matched=result.ContainsKey("matched")&&Boolean.Equals(result["matched"],true);
                return true;
            }
            catch(OperationCanceledException){DisposeWorker();throw;}
            catch(Exception error)
            {
                if(error is IOException||error is InvalidOperationException||error is AggregateException||error is ArgumentException){DisposeWorker();return false;}
                throw;
            }
        }

        private void DisposeWorker()
        {
            if(worker==null)return;
            try{if(!worker.HasExited){worker.StandardInput.Close();if(!worker.WaitForExit(500))worker.Kill();}}
            catch(InvalidOperationException){}
            catch(IOException){}
            finally{worker.Dispose();worker=null;}
        }
        public void Dispose(){DisposeWorker();}
    }
}
