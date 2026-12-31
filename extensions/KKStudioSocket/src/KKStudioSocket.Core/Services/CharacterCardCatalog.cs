using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KKStudioSocket.Commands;
using KKStudioSocket.Models.Requests;

namespace KKStudioSocket.Services
{
    internal static class UserFiles
    {
        internal static string Resolve(string root, string path, bool directory = false, bool create = false)
        {
            root = Path.GetFullPath(root).TrimEnd('\\', '/');
            if (path == null || (!directory && path.Trim().Length == 0) ||
                path.Replace('\\', '/').Split('/').Any(p => p == ".." || p.EndsWith(" ") || p.EndsWith(".") && p != "."))
                throw new CommandException("INVALID_PATH", "Supply a path within the requested UserData directory.");
            var full = Path.GetFullPath(Path.Combine(root, path)).TrimEnd('\\', '/');
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                !(directory && string.Equals(full, root, StringComparison.OrdinalIgnoreCase)))
                throw new CommandException("INVALID_PATH", "Path is outside the requested UserData directory.");
            if (full.Substring(root.Length).Contains(":") ||
                (!directory && !full.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
                throw new CommandException("INVALID_PATH", "Only PNG files are supported.");
            for (var p = full; p != null && p.Length >= root.Length; p = Path.GetDirectoryName(p))
                if ((Directory.Exists(p) || File.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new CommandException("INVALID_PATH", "Links and junctions are unsupported.");
            if (!create && !(directory ? Directory.Exists(full) : File.Exists(full)))
                throw new CommandException("FILE_NOT_FOUND", "Cannot find " + full);
            return full;
        }

        internal static void Page(int offset, int limit)
        {
            if (offset < 0 || limit < 1 || limit > 200)
                throw new CommandException("INVALID_ARGUMENT", "Use offset >= 0 and limit 1-200.");
        }
    }

    // The worker caches names only. In-place file edits need not change a directory timestamp,
    // so file size and modification time are always read fresh for the requested page.
    internal static class CharacterCardCatalog
    {
        private sealed class Listing
        {
            internal DateTime Modified;
            internal string[] Files, Folders;
        }

        private static readonly Dictionary<string, Listing> Cache =
            new Dictionary<string, Listing>(StringComparer.OrdinalIgnoreCase);

        private static IEnumerable<string> Scan(string path)
        {
            var dir = new DirectoryInfo(path);
            if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0) yield break;
            Listing listing;
            lock (Cache)
            {
                if (!Cache.TryGetValue(path, out listing) || listing.Modified != dir.LastWriteTimeUtc)
                {
                    var files = new List<string>();
                    var folders = new List<string>();
                    foreach (var entry in dir.GetFileSystemInfos())
                    {
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (entry is DirectoryInfo) folders.Add(entry.FullName);
                        else if (entry.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase)) files.Add(entry.FullName);
                    }
                    listing = new Listing { Modified = dir.LastWriteTimeUtc, Files = files.ToArray(), Folders = folders.ToArray() };
                    if (Cache.Count >= 8192) Cache.Clear();
                    Cache[path] = listing;
                }
            }
            foreach (var file in listing.Files) yield return file;
            foreach (var folder in listing.Folders)
                foreach (var file in Scan(folder)) yield return file;
        }

        internal static object List(string root, CharacterCommand cmd)
        {
            int offset = cmd.offset ?? 0, limit = cmd.limit ?? 50;
            UserFiles.Page(offset, limit);
            root = Path.GetFullPath(root).TrimEnd('\\', '/');
            var folder = UserFiles.Resolve(root, cmd.folder ?? "", true);
            var sex = (cmd.sex ?? "").Trim().ToLowerInvariant();
            if (sex != "" && sex != "female" && sex != "male" && sex != "other")
                throw new CommandException("INVALID_ARGUMENT", "Use female, male or other.");
            var matches = Scan(folder).Select(path =>
            {
                var relativePath = path.Substring(root.Length + 1).Replace('\\', '/');
                var top = relativePath.Split('/')[0].ToLowerInvariant();
                return new { path, relativePath, sex = top == "male" || top == "female" ? top : "other" };
            }).Where(f => (sex == "" || f.sex == sex) &&
                f.relativePath.IndexOf(cmd.search ?? "", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(f => f.relativePath, StringComparer.OrdinalIgnoreCase).ToArray();
            var cards = matches.Skip(offset).Take(limit).Select(f =>
            {
                var file = new FileInfo(UserFiles.Resolve(root, f.path));
                return new { f.path, f.relativePath, f.sex, name = file.Name,
                    sizeBytes = file.Length, modifiedUtc = file.LastWriteTimeUtc.ToString("o") };
            }).ToArray();
            return new { cards, total = matches.Length, offset, limit, sexSource = "folder" };
        }

        internal static object Preview(string path)
        {
            var file = new FileInfo(path);
            using (var reader = new BinaryReader(file.OpenRead()))
            {
                if (!reader.ReadBytes(16).SequenceEqual(new byte[] { 137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82 }))
                    throw new CommandException("INVALID_CARD", "Missing PNG header.");
                var width = System.Net.IPAddress.NetworkToHostOrder(reader.ReadInt32());
                var height = System.Net.IPAddress.NetworkToHostOrder(reader.ReadInt32());
                return new { path, width, height, sizeBytes = file.Length,
                    modifiedUtc = file.LastWriteTimeUtc.ToString("o"), metadataOnly = true };
            }
        }
    }
}
