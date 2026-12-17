using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace MarketAtEase.Desktop
{
    internal sealed class DuplicateFile
    {
        public string KeepPath;
        public string DuplicatePath;
        public long Bytes;
        public string Hash;
    }

    internal sealed class DuplicateScan
    {
        public string Root;
        public int Scanned;
        public int Skipped;
        public List<DuplicateFile> Matches = new List<DuplicateFile>();
    }

    internal static class DuplicateFiles
    {
        private const string QuarantineName = "MarketAtEase-Quarantaine";
        private const FileAttributes Excluded = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden;

        public static DuplicateScan Scan(string directory, CancellationToken cancellation)
        {
            string root = Path.GetFullPath(directory);
            CheckDirectory(root);
            var result = new DuplicateScan { Root = root };
            var sizes = new Dictionary<long, List<FileInfo>>();
            var queue = new Stack<string>();
            queue.Push(root);
            while (queue.Count > 0)
            {
                cancellation.ThrowIfCancellationRequested();
                string folder = queue.Pop();
                try
                {
                    CheckDirectory(folder);
                    foreach (string path in Directory.GetFiles(folder))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        try
                        {
                            var file = new FileInfo(path);
                            if ((file.Attributes & Excluded) != 0) { result.Skipped++; continue; }
                            List<FileInfo> sameSize;
                            if (!sizes.TryGetValue(file.Length, out sameSize)) sizes.Add(file.Length, sameSize = new List<FileInfo>());
                            sameSize.Add(file); result.Scanned++;
                        }
                        catch (IOException) { result.Skipped++; }
                        catch (UnauthorizedAccessException) { result.Skipped++; }
                    }
                    foreach (string sub in Directory.GetDirectories(folder))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (String.Equals(Path.GetFileName(sub), QuarantineName, StringComparison.OrdinalIgnoreCase)) continue;
                        try { if ((File.GetAttributes(sub) & Excluded) == 0) queue.Push(sub); else result.Skipped++; }
                        catch (IOException) { result.Skipped++; }
                        catch (UnauthorizedAccessException) { result.Skipped++; }
                    }
                }
                catch (IOException) { result.Skipped++; }
                catch (UnauthorizedAccessException) { result.Skipped++; }
            }
            foreach (var group in sizes.Values.Where(items => items.Count > 1))
            {
                var hashes = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
                foreach (var file in group.OrderBy(item => item.LastWriteTimeUtc).ThenBy(item => item.FullName, StringComparer.OrdinalIgnoreCase))
                {
                    cancellation.ThrowIfCancellationRequested();
                    try
                    {
                        CheckInside(root, file.FullName);
                        string hash = Hash(file.FullName, cancellation);
                        FileInfo original;
                        if (hashes.TryGetValue(hash, out original))
                            result.Matches.Add(new DuplicateFile { KeepPath = original.FullName, DuplicatePath = file.FullName, Bytes = file.Length, Hash = hash });
                        else hashes.Add(hash, file);
                    }
                    catch (IOException) { result.Skipped++; }
                    catch (UnauthorizedAccessException) { result.Skipped++; }
                }
            }
            return result;
        }

        public static List<string> Quarantine(DuplicateScan scan, IEnumerable<DuplicateFile> selected, CancellationToken cancellation)
        {
            var report = new List<string>();
            var entries = selected.ToList();
            if (entries.Count == 0) return report;
            string basePath = Path.Combine(scan.Root, QuarantineName);
            CheckDirectory(scan.Root);
            Directory.CreateDirectory(basePath); CheckDirectory(basePath);
            string destinationRoot = Path.Combine(basePath, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(destinationRoot); CheckDirectory(destinationRoot);
            report.Add("Quarantaine: " + destinationRoot);
            foreach (var entry in entries)
            {
                if (cancellation.IsCancellationRequested) { report.Add("Gestopt. Eerdere verplaatsingen staan in de quarantaine."); break; }
                try
                {
                    CheckInside(scan.Root, entry.KeepPath); CheckInside(scan.Root, entry.DuplicatePath);
                    if (!File.Exists(entry.KeepPath) || !File.Exists(entry.DuplicatePath) || String.Equals(entry.KeepPath, entry.DuplicatePath, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Bestand bestaat niet meer of de bron is ongeldig.");
                    if (Hash(entry.KeepPath, cancellation) != entry.Hash || Hash(entry.DuplicatePath, cancellation) != entry.Hash || !EqualBytes(entry.KeepPath, entry.DuplicatePath, cancellation))
                        throw new IOException("Bestandsinhoud is gewijzigd sinds de scan.");
                    string relative = entry.DuplicatePath.Substring(RootPrefix(scan.Root).Length);
                    string destination = Path.Combine(destinationRoot, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    CheckDestination(destinationRoot, destination);
                    File.Move(entry.DuplicatePath, destination);
                    report.Add("Verplaatst: " + entry.DuplicatePath + " -> " + destination);
                }
                catch (OperationCanceledException) { report.Add("Gestopt. Eerdere verplaatsingen staan in de quarantaine."); break; }
                catch (IOException error) { report.Add("Overgeslagen: " + entry.DuplicatePath + " | " + error.Message); }
                catch (UnauthorizedAccessException error) { report.Add("Overgeslagen: " + entry.DuplicatePath + " | " + error.Message); }
            }
            return report;
        }

        private static string RootPrefix(string path) { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar; }

        private static void CheckInside(string root, string path)
        {
            CheckDestination(root, path);
            if ((File.GetAttributes(path) & Excluded) != 0) throw new IOException("Bestand is verborgen, een systeembestand of een koppeling.");
        }

        private static void CheckDestination(string root, string path)
        {
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(RootPrefix(root), StringComparison.OrdinalIgnoreCase)) throw new IOException("Pad valt buiten de gekozen map.");
            string directory = Path.GetDirectoryName(full);
            while (directory != null && directory.Length >= root.Length)
            {
                CheckDirectory(directory);
                if (String.Equals(RootPrefix(directory), RootPrefix(root), StringComparison.OrdinalIgnoreCase)) break;
                directory = Path.GetDirectoryName(directory);
            }
        }

        private static void CheckDirectory(string path)
        {
            if (!Directory.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Map ontbreekt of is een mapkoppeling: " + path);
        }

        private static string Hash(string path, CancellationToken cancellation)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
            using (var sha = SHA256.Create())
            {
                byte[] buffer = new byte[65536]; int count;
                while ((count = file.Read(buffer, 0, buffer.Length)) > 0)
                { cancellation.ThrowIfCancellationRequested(); sha.TransformBlock(buffer, 0, count, buffer, 0); }
                sha.TransformFinalBlock(buffer, 0, 0);
                return Convert.ToBase64String(sha.Hash);
            }
        }

        private static bool EqualBytes(string first, string second, CancellationToken cancellation)
        {
            using (var a = File.Open(first, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var b = File.Open(second, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (a.Length != b.Length) return false;
                byte[] x = new byte[65536], y = new byte[65536]; int count;
                while ((count = a.Read(x, 0, x.Length)) > 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int read = 0; while (read < count) { int n = b.Read(y, read, count - read); if (n == 0) return false; read += n; }
                    for (int i = 0; i < count; i++) if (x[i] != y[i]) return false;
                }
                return true;
            }
        }
    }
}
