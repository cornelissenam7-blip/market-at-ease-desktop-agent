using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace MarketAtEase.Desktop
{
    internal static class FolderCommands
    {
        public static bool TryParse(string text, out string query)
        {
            var match = Regex.Match(SpokenCommand.Normalize(text), @"^(?:open|zoek|toon|find|show|browse|ga naar|go to)(?:\s+(?:de|het|the))?\s+(?:map|folder|directory)\s+(.+)$", RegexOptions.IgnoreCase);
            query = match.Success ? match.Groups[1].Value.Trim().Trim('"') : null;
            if (match.Success) return true;
            match = Regex.Match(SpokenCommand.Normalize(text), @"^(?:open|zoek|find|show)\s+(.+?)\s+(?:map|folder|directory)$", RegexOptions.IgnoreCase);
            if(match.Success){query=match.Groups[1].Value.Trim();return true;}
            match = Regex.Match(SpokenCommand.Normalize(text), @"^(?:open|ga naar)\s+(?:mijn |my )?(bureaublad|desktop|documenten|documents|downloads?|afbeeldingen|pictures|muziek|music|videos|video's|codex|[a-z]:\\.*)$", RegexOptions.IgnoreCase);
            if (!match.Success) return false;
            query = match.Groups[1].Value;
            return true;
        }

        public static string KnownPath(string query)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            switch (query.ToLowerInvariant())
            {
                case "bureaublad": case "desktop": return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                case "documenten": case "documents": return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                case "download": case "downloads": return Path.Combine(home, "Downloads");
                case "afbeeldingen": case "pictures": return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                case "muziek": case "music": return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
                case "videos": case "video's": return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                case "codex":
                    for(var dir=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);dir!=null;dir=dir.Parent)
                        if(String.Equals(dir.Name,"Codex",StringComparison.OrdinalIgnoreCase))return dir.FullName;
                    return Path.Combine(home, "Documents", "Codex");
            }
            return Path.IsPathRooted(query) ? query : null;
        }

        public static List<string> Find(string query, IEnumerable<string> roots, CancellationToken token)
        {
            var matches = new List<string>();
            var partial = new List<string>();
            var pending = new Stack<string>(roots.Reverse());
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string directory = pending.Pop();
                string name = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar));
                if (String.Equals(name, query, StringComparison.OrdinalIgnoreCase)) matches.Add(directory);
                else if (name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) partial.Add(directory);
                try
                {
                    foreach (string child in Directory.EnumerateDirectories(directory))
                    {
                        token.ThrowIfCancellationRequested();
                        try { if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) pending.Push(child); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return (matches.Count > 0 ? matches : partial).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p.Length).ThenBy(p => p).ToList();
        }

        public static List<string> Find(string query, CancellationToken token)
        {
            string known = KnownPath(query);
            if (known != null && Directory.Exists(known)) return new List<string> { known };
            if (Path.IsPathRooted(query)) return new List<string>();
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var results = Find(query, new[] { home }, token);
            if (results.Count > 0) return results;
            return Find(query, DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed).Select(d => d.RootDirectory.FullName), token);
        }

        public static IEnumerable<string> IndexRoots()
        {
            var paths=new List<string>{KnownPath("Codex"),KnownPath("Documents"),KnownPath("Downloads"),KnownPath("Desktop"),KnownPath("Pictures"),KnownPath("Music"),KnownPath("Videos"),Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)};
            paths.AddRange(DriveInfo.GetDrives().Where(d=>d.IsReady&&d.DriveType==DriveType.Fixed).Select(d=>d.RootDirectory.FullName));
            return paths.Where(p=>!String.IsNullOrWhiteSpace(p)&&Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase);
        }
        public static void Open(string path)
        {
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Map bestaat niet meer.");
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
    }
}
