using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace MarketAtEase.Desktop
{
    internal sealed class FileSearchRequest
    {
        public string Query;
        public bool Content;
        public string Extension;
    }

    internal sealed class FileSearchResult
    {
        public readonly List<string> Matches=new List<string>();
        public int Examined;
        public int Skipped;
        public bool Limited;
    }

    internal static class FileSearch
    {
        private static readonly HashSet<string> TextExtensions=new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {".txt",".csv",".tsv",".md",".log",".json",".xml",".html",".htm",".rtf",".ini",".yaml",".yml",".cs",".py",".js"};
        private static readonly HashSet<string> OfficeExtensions=new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {".docx",".xlsx",".pptx",".odt",".ods",".odp"};
        private const long MaxContentBytes=20L*1024*1024;
        private const int MaxResults=200;

        public static bool TryParse(string command,out FileSearchRequest request)
        {
            request=null;
            string text=SpokenCommand.Normalize(command);
            bool pdf=Regex.IsMatch(text,@"^(?:zoek|vind|find|search(?: for)?|toon|show)\s+(?:het |de |the )?pdf(?:-?bestand(?:en)?|\s+bestand(?:en)?|\s+files?|s)?\b",RegexOptions.IgnoreCase);
            if(pdf)text=Regex.Replace(text,@"^(zoek|vind|find|search(?: for)?|toon|show)\s+(?:het |de |the )?pdf(?:-?bestand(?:en)?|\s+bestand(?:en)?|\s+files?|s)?\b","$1 bestanden",RegexOptions.IgnoreCase);
            Match match=Regex.Match(text,@"^(?:zoek|vind|find|search(?: for)?|toon|show)\s+(?:het |de |the )?(?:bestand(?:en)?|document(?:en)?|files?|documents?)\s+(?:met (?:de )?(?:inhoud|tekst)|met (?!naam\b)|waarin|containing|with (?:the )?(?:text|content)|by content)\s+(.+)$",RegexOptions.IgnoreCase);
            if(match.Success){request=new FileSearchRequest{Query=Clean(match.Groups[1].Value),Content=true,Extension=pdf?".pdf":null};return request.Query.Length>0;}
            match=Regex.Match(text,@"^(?:zoek|vind|find|search(?: for)?|toon|show)\s+(?:het |de |the )?(?:bestand(?:en)?|document(?:en)?|files?|documents?)\s+(?:(?:op naam|met naam|genaamd|named|called|by name)\s+)?(.+)$",RegexOptions.IgnoreCase);
            if(match.Success){request=new FileSearchRequest{Query=Clean(match.Groups[1].Value),Content=false,Extension=pdf?".pdf":null};return request.Query.Length>0;}
            return false;
        }

        private static string Clean(string text){return text.Trim().Trim('"','\'').Trim();}
        private static bool Contains(string text,string query){return text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;}

        public static FileSearchResult Find(FileSearchRequest request,IEnumerable<string> roots,CancellationToken token,Action<int> progress=null)
        {
            var result=new FileSearchResult();
            var directories=new Stack<string>(roots.Where(Directory.Exists).Reverse());
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(var pdfWorker=new PdfSearchWorker())
            while(directories.Count>0)
            {
                token.ThrowIfCancellationRequested();
                string directory=directories.Pop();
                if(!visited.Add(directory))continue;
                try
                {
                    foreach(string file in Directory.EnumerateFiles(directory))
                    {
                        token.ThrowIfCancellationRequested();
                        if(request.Extension!=null&&!Path.GetExtension(file).Equals(request.Extension,StringComparison.OrdinalIgnoreCase))continue;
                        result.Examined++;
                        if(progress!=null && result.Examined%200==0)progress(result.Examined);
                        bool match=false;
                        try{match=request.Content?ContentMatches(file,request.Query,token,pdfWorker):Contains(Path.GetFileName(file),request.Query);}
                        catch(IOException){result.Skipped++;}
                        catch(UnauthorizedAccessException){result.Skipped++;}
                        catch(InvalidDataException){result.Skipped++;}
                        catch(XmlException){result.Skipped++;}
                        if(match&&found.Add(file))
                        {
                            result.Matches.Add(file);
                            if(result.Matches.Count>=MaxResults){result.Limited=true;return result;}
                        }
                    }
                    foreach(string child in Directory.EnumerateDirectories(directory))
                    {
                        token.ThrowIfCancellationRequested();
                        try{if((File.GetAttributes(child)&FileAttributes.ReparsePoint)==0)directories.Push(child);}
                        catch(IOException){result.Skipped++;}catch(UnauthorizedAccessException){result.Skipped++;}
                    }
                }
                catch(IOException){result.Skipped++;}
                catch(UnauthorizedAccessException){result.Skipped++;}
                catch(System.Security.SecurityException){result.Skipped++;}
            }
            result.Matches.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        private static bool ContentMatches(string path,string query,CancellationToken token,PdfSearchWorker pdfWorker)
        {
            string extension=Path.GetExtension(path);
            bool pdf=extension.Equals(".pdf",StringComparison.OrdinalIgnoreCase); if(!pdf&&!TextExtensions.Contains(extension)&&!OfficeExtensions.Contains(extension))return false;
            var info=new FileInfo(path);
            if(info.Length>MaxContentBytes || (info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)return false;
            if(pdf){bool matched;return pdfWorker.TryContains(path,query,token,out matched)?matched:WindowsDocumentFilter.Contains(path,query,token);}
            if(TextExtensions.Contains(extension))
            {
                using(var reader=new StreamReader(path,true))
                {
                    char[] block=new char[8192];
                    string tail="";
                    int count;
                    while((count=reader.Read(block,0,block.Length))>0)
                    {
                        token.ThrowIfCancellationRequested();
                        string text=tail+new String(block,0,count);
                        if(Contains(text,query))return true;
                        tail=text.Substring(Math.Max(0,text.Length-query.Length+1));
                    }
                }
                return false;
            }
            using(var archive=ZipFile.OpenRead(path))
            {
                long total=0;
                foreach(var entry in archive.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    string name=entry.FullName;
                    if(!(name=="content.xml"||name=="word/document.xml"||name.StartsWith("word/header",StringComparison.Ordinal)||name.StartsWith("word/footer",StringComparison.Ordinal)||name=="xl/sharedStrings.xml"||name.StartsWith("xl/worksheets/sheet",StringComparison.Ordinal)||name.StartsWith("ppt/slides/slide",StringComparison.Ordinal)))continue;
                    if(!name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)||entry.Length>MaxContentBytes-total)continue;
                    total+=entry.Length;
                    using(var reader=XmlReader.Create(entry.Open(),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxContentBytes}))
                    {
                        var text=new System.Text.StringBuilder();
                        while(reader.Read())
                        {
                            token.ThrowIfCancellationRequested();
                            if(reader.NodeType==XmlNodeType.Text||reader.NodeType==XmlNodeType.CDATA)text.Append(reader.Value);
                            if(reader.NodeType==XmlNodeType.EndElement&&(reader.LocalName=="p"||reader.LocalName=="row"||reader.LocalName=="si"))text.Append(' ');
                        }
                        if(Contains(text.ToString(),query))return true;
                    }
                }
            }
            return false;
        }
    }
}
