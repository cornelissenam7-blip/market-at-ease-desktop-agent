using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MarketAtEase.Desktop
{
    internal sealed class FolderIndex : IDisposable
    {
        private readonly object gate = new object();
        private readonly string cachePath;
        private readonly Func<IEnumerable<string>> roots;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly Dictionary<string,List<string>> byName = new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
        private Task refresh;
        private int count;
        private bool complete;

        public FolderIndex(string cachePath, Func<IEnumerable<string>> roots)
        {
            this.cachePath=cachePath;
            this.roots=roots;
        }

        public int Count { get { lock(gate)return count; } }
        public bool Complete { get { lock(gate)return complete; } }

        public void Start()
        {
            lock(gate)
            {
                if(lifetime.IsCancellationRequested || (refresh!=null&&!refresh.IsCompleted))return;
                refresh=Task.Run(()=>Build(lifetime.Token));
            }
        }

        private void Build(CancellationToken token)
        {
            var fresh = new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                // Persisted paths are useful immediately while a fresh scan runs.
                if(Count==0 && File.Exists(cachePath))
                {
                    foreach(string path in File.ReadLines(cachePath))
                    {
                        token.ThrowIfCancellationRequested();
                        if(Path.IsPathRooted(path))lock(gate)if(Add(byName,path))count++;
                    }

                }
                var pending=new Stack<string>(roots().Where(p=>!String.IsNullOrWhiteSpace(p)).Reverse());
                while(pending.Count>0)
                {
                    token.ThrowIfCancellationRequested();
                    string path=pending.Pop();
                    if(!seen.Add(path))continue;
                    Add(fresh,path);
                    lock(gate)if(Add(byName,path))count++;
                    try
                    {
                        foreach(string child in Directory.EnumerateDirectories(path))
                        {
                            token.ThrowIfCancellationRequested();
                            try{if((File.GetAttributes(child)&FileAttributes.ReparsePoint)==0)pending.Push(child);}
                            catch(IOException){}catch(UnauthorizedAccessException){}
                        }
                    }
                    catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
                }
                lock(gate)
                {
                    byName.Clear();
                    foreach(var entry in fresh)byName.Add(entry.Key,entry.Value);
                    count=seen.Count;
                    complete=true;
                }
                Save(seen,token);
            }
            catch(OperationCanceledException){}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }

        private static bool Add(Dictionary<string,List<string>> index,string path)
        {
            string name=Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
            List<string> paths;
            if(!index.TryGetValue(name,out paths)){paths=new List<string>();index.Add(name,paths);}
            if(paths.Contains(path,StringComparer.OrdinalIgnoreCase))return false;
            paths.Add(path);
            return true;
        }

        private void Save(HashSet<string> paths,CancellationToken token)
        {
            string temporary=cachePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllLines(temporary,paths);
                token.ThrowIfCancellationRequested();
                if(File.Exists(cachePath))File.Replace(temporary,cachePath,null);
                else File.Move(temporary,cachePath);
            }
            finally{if(File.Exists(temporary))File.Delete(temporary);}
        }

        public List<string> Find(string query,CancellationToken token)
        {
            Start();
            var exact=Lookup(query,true);
            if(exact.Count>0)return exact;
            Task running;
            lock(gate)running=refresh;
            if(running!=null && !Complete)running.Wait(token);
            exact=Lookup(query,true);
            return exact.Count>0?exact:Lookup(query,false);
        }

        private List<string> Lookup(string query,bool exact)
        {
            List<string> paths;
            lock(gate)
            {
                if(exact)
                {
                    List<string> found;
                    paths=byName.TryGetValue(query,out found)?new List<string>(found):new List<string>();
                }
                else paths=byName.Where(item=>item.Key.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).SelectMany(item=>item.Value).ToList();
            }
            return paths.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p=>p.Length).ThenBy(p=>p).ToList();
        }

        public void Dispose(){lifetime.Cancel();}
    }
}
