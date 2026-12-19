using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hxls.Player
{
    // Only this sidecar is rewritten when organizing maps. A folder name never becomes a path.
    internal sealed class MapFolders
    {
        internal sealed class Node
        {
            public readonly string Id, Parent, Name;
            public Node(string id, string parent, string name)
            {
                Id = id;
                Parent = parent;
                Name = name;
            }
        }

        internal const string IndexName = "folders.hxls";
        private const int Limit = 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly DraftLibrary library;
        private readonly string path;
        private string revision;
        private List<Node> nodes = new List<Node>();
        private Dictionary<string,string> maps = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

        public MapFolders(DraftLibrary library)
        {
            this.library = library;
            library.EnsureFolder();
            path = Path.Combine(library.Folder, IndexName);
            revision = Read();
            if (revision == null) return;
            try
            {
                using var json = new JsonTextReader(new StringReader(revision)) { DateParseHandling = DateParseHandling.None };
                var data = JObject.Load(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (json.Read()) throw new InvalidDataException();
                if (data["version"]?.Type != JTokenType.Integer || data["version"].ToString() != "1" ||
                    !(data["folders"] is JArray list) || !(data["maps"] is JObject entries))
                    throw new InvalidDataException();
                foreach (var token in list)
                {
                    if (!(token is JObject f) || f["name"]?.Type != JTokenType.String ||
                        f["parent"]?.Type != JTokenType.String || f["id"]?.Type != JTokenType.String)
                        throw new InvalidDataException();
                    nodes.Add(new Node((string)f["id"], (string)f["parent"], (string)f["name"]));
                }
                foreach (var pair in entries.Properties())
                {
                    if (pair.Value.Type != JTokenType.String) throw new InvalidDataException();
                    maps.Add(pair.Name, (string)pair.Value);
                }
                Validate(nodes, maps);
            }
            catch (JsonException e) { throw new InvalidDataException("Invalid map directory.", e); }
        }

        private string Read()
        {
            if (!File.Exists(path)) return null;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
            using var stream = File.OpenRead(path);
            if (stream.Length > Limit) throw new InvalidDataException();
            using var reader = new StreamReader(stream, Utf8, false);
            return reader.ReadToEnd();
        }

        public Node Find(string id) => nodes.Find(f => f.Id == id);
        public IEnumerable<Node> Children(string id) => nodes.Where(f => f.Parent == id);
        public string Location(string name) => maps.TryGetValue(name, out var id) ? id : "";
        public bool Within(string id, string ancestor)
        {
            while (id != "")
            {
                if (id == ancestor) return true;
                id = Find(id).Parent;
            }
            return ancestor == "";
        }

        public IEnumerable<Node> Ordered(string parent = "")
        {
            foreach (var node in Children(parent))
            {
                yield return node;
                foreach (var item in Ordered(node.Id)) yield return item;
            }
        }

        public string Breadcrumb(string id)
        {
            var f = Find(id);
            if (f == null) return "";
            return f.Parent == "" ? f.Name : Breadcrumb(f.Parent) + " / " + f.Name;
        }

        private static void Validate(List<Node> list, Dictionary<string,string> files)
        {
            var ids = new Dictionary<string,Node>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var node in list)
            {
                if (!Guid.TryParseExact(node.Id, "N", out _) || ids.ContainsKey(node.Id) ||
                    string.IsNullOrWhiteSpace(node.Name) || node.Name.Length > 40 || node.Name != node.Name.Trim() ||
                    node.Name.Contains("/") || node.Name.Contains("\\") || node.Name.Any(char.IsControl) ||
                    !names.Add(node.Parent + "/" + node.Name)) throw new InvalidDataException();
                ids.Add(node.Id, node);
            }
            foreach (var node in list)
            {
                int depth = 1;
                for (string p = node.Parent; p != ""; p = ids[p].Parent)
                    if (!ids.ContainsKey(p) || ++depth > 32) throw new InvalidDataException();
            }
            foreach (var pair in files)
                if (!ids.ContainsKey(pair.Value) || !pair.Key.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                    pair.Key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new InvalidDataException();
        }

        // Work on copies. A failed validation or write must leave the visible tree intact.
        private void Change(Action<List<Node>, Dictionary<string,string>> edit)
        {
            var list = new List<Node>(nodes);
            var files = new Dictionary<string,string>(maps, maps.Comparer);
            edit(list, files);
            Validate(list, files);
            var data = new JObject {
                ["version"] = 1,
                ["folders"] = new JArray(list.Select(f => new JObject {
                    ["id"] = f.Id, ["parent"] = f.Parent, ["name"] = f.Name })),
                ["maps"] = new JObject(files.Select(p => new JProperty(p.Key, p.Value)))
            };
            string json = data.ToString(Formatting.Indented);
            if (Utf8.GetByteCount(json) > Limit) throw new InvalidDataException();
            library.EnsureFolder();
            var temp = Path.Combine(library.Folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, json, Utf8);
                if (Read() != revision) throw new DraftConflictException();
                if (revision == null) File.Move(temp, path);
                else File.Replace(temp, path, null);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            nodes = list;
            maps = files;
            revision = json;
        }

        public string Create(string parent, string name)
        {
            var id = Guid.NewGuid().ToString("N");
            Change((list, _) => list.Add(new Node(id, parent, name.Trim())));
            return id;
        }

        // Anchor is a sibling for edge drops. Center drops append to the target folder.
        public void Move(string id, string parent, string name, string anchor = null, bool after = false)
        {
            var item = Find(id) ?? throw new InvalidDataException();
            Change((list, _) =>
            {
                int pos = list.IndexOf(item);
                list.Remove(item);
                if (anchor != null)
                {
                    pos = list.FindIndex(n => n.Id == anchor && n.Parent == parent);
                    if (pos < 0) throw new InvalidDataException();
                    if (after) pos++;
                }
                else if (parent != item.Parent) pos = list.Count;
                list.Insert(pos, new Node(id, parent, name.Trim()));
            });
        }

        public void Assign(string file, string parent)
        {
            if (Location(file) == parent) return;
            Change((_, files) =>
            {
                if (parent == "") files.Remove(file);
                else files[file] = parent;
            });
        }

        public bool Empty(string id) => !Children(id).Any() && !library.Files().Any(f => Location(f.Name) == id);

        public void Remove(string id)
        {
            if (!Empty(id)) throw new InvalidDataException();
            Change((list, files) =>
            {
                if (!list.Remove(Find(id))) throw new InvalidDataException();
                foreach (string key in files.Keys.Where(k => files[k] == id).ToList()) files.Remove(key);
            });
        }
    }
}
