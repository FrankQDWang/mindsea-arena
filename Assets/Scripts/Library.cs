using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Mindsea.Game
{
    public enum PartKind { Weapon, Body, Spell, Talisman, Field }

    /// <summary>One technique file, usable in any build.</summary>
    public sealed class Part
    {
        public const string FieldOnSelf = "field.self.mind", FieldAlongAim = "field.aim.mind";
        public PartKind Kind;
        public string Source, File, Text, Note;
        public string Material;     // weapons only
        public int Target;          // talismans only, see Talisman.Target
        public int Cost;
        public string Look;         // the name of a look in docs/art.md, or null
        public string Error;        // why the engine refuses it, or null
        public string Id => Source + "/" + File;

        public string Title
        {
            get
            {
                switch (Kind)
                {
                    case PartKind.Weapon: return Source + " · " + (Material == "light" ? "轻剑" : Material == "heavy" ? "重剑" : "石块");
                    case PartKind.Body: return Source + " · 功法";
                    case PartKind.Spell: return Source + " · 法术";
                    case PartKind.Field: return Source + (File == FieldOnSelf ? " · 场（放在身边）" : " · 场（放向准星）");
                    default: return Source + " · 符";
                }
            }
        }

        /// <summary>A body technique that never reads the stick moves on its own.</summary>
        public bool IgnoresStick => Kind == PartKind.Body && !Uses("stick");

        /// <summary>A weapon that reads neither button acts on its own.</summary>
        public bool TakesKeys => Uses("held") || Uses("alt");

        /// <summary>What the author says each key does, by the key names in KeyGuide.</summary>
        public readonly Dictionary<string, string> Keys = new Dictionary<string, string>();

        public bool Uses(string input) => Regex.IsMatch(Regex.Replace(Text, "#.*", ""), @"\b" + input + @"\b");
    }

    /// <summary>A folder of techniques, used as a whole or taken apart.</summary>
    public sealed class Kit
    {
        public string Name, Note = "";
        /// <summary>How to play this kit as a whole, line by line: CardLines names the lines there can be.</summary>
        public readonly Dictionary<string, string> Card = new Dictionary<string, string>();
        /// <summary>What happens by itself, the one choice, when it comes, what missing it costs, and what a program measured.</summary>
        public static readonly string[] CardLines = { "平时", "选择", "摸索", "时机", "错过", "实测", Detail };
        /// <summary>The numbers behind the line before it. Shown only when asked for.</summary>
        public const string Detail = "详情";
        public readonly List<Part> Parts = new List<Part>();
        public bool Complete => Parts.Any(p => p.Kind == PartKind.Weapon);
    }

    /// <summary>
    /// All techniques on this computer: the ones shipped with the game, and the ones the player and
    /// their agent made, which live outside the game so that new ones need no rebuild.
    /// </summary>
    public static class Library
    {
        public static string BuiltIn => Path.Combine(Application.streamingAssetsPath, "Loadouts");
        public static string Own => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "MindSea", "Loadouts");

        public static List<Kit> Kits { get; private set; } = new List<Kit>();
        // Only for the drill and the trial, so they are not offered for a fight.
        static List<Kit> hidden = new List<Kit>();

        /// <summary>
        /// Own kits first, newest first. An own kit replaces a shipped one of the same name, unless it is only an
        /// unchanged copy of what an earlier version of the game shipped.
        /// </summary>
        public static void Scan()
        {
            Kits = Folders(Own).Where(d => !Outdated(d)).OrderByDescending(d => d.LastWriteTimeUtc)
                .Concat(Folders(BuiltIn).OrderBy(d => d.Name, StringComparer.Ordinal))
                .GroupBy(d => d.Name.Normalize()).Select(g => Read(g.First())).Where(k => k.Parts.Count > 0).ToList();
            hidden = new[] { "Drill", "Trial" }.SelectMany(f => Folders(Path.Combine(Application.streamingAssetsPath, f))).Select(Read).ToList();
        }

        static bool Outdated(DirectoryInfo own)
        {
            string name = own.Name.Normalize(), list = Path.Combine(Application.streamingAssetsPath, "Earlier.txt");
            try { return Folders(BuiltIn).Any(d => d.Name.Normalize() == name) && File.Exists(list) && File.ReadLines(list).Contains(name + " " + Fingerprint(own)); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // The same as in Tools/earlier.py, which writes the list.
        static string Fingerprint(DirectoryInfo folder)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var whole = new MemoryStream())
            {
                foreach (FileInfo file in folder.GetFiles("*.mind").Where(f => f.Length <= 65536).OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    byte[] name = System.Text.Encoding.UTF8.GetBytes(file.Name), text = File.ReadAllBytes(file.FullName);
                    whole.Write(name, 0, name.Length);
                    whole.WriteByte(0);
                    whole.Write(text, 0, text.Length);
                    whole.WriteByte(0);
                }
                return BitConverter.ToString(sha.ComputeHash(whole.ToArray())).Replace("-", "").ToLowerInvariant();
            }
        }

        public static Part Find(string id) => string.IsNullOrEmpty(id) ? null : Kits.Concat(hidden).SelectMany(k => k.Parts).FirstOrDefault(p => p.Id == id);
        public static Kit FindKit(string name) => Kits.Concat(hidden).FirstOrDefault(k => k.Name == name);

        static IEnumerable<DirectoryInfo> Folders(string root)
        {
            var folder = new DirectoryInfo(root);
            return folder.Exists ? folder.GetDirectories().Where(d => !d.Name.StartsWith(".")) : Enumerable.Empty<DirectoryInfo>();
        }

        // looks.txt: "<part> <look>" per line, parts named like the .mind files without the rest.
        static Dictionary<string, string> ReadLooks(DirectoryInfo folder)
        {
            var looks = new Dictionary<string, string>();
            string path = Path.Combine(folder.FullName, "looks.txt");
            if (!File.Exists(path)) return looks;
            foreach (string line in File.ReadLines(path))
            {
                string[] words = line.Split((char[])null, 2, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 2 && words[1].IndexOfAny(new[] { '/', '\\', '.' }) < 0) looks[words[0]] = words[1].Trim().Normalize();
            }
            return looks;
        }

        static Kit Read(DirectoryInfo folder)
        {
            var kit = new Kit { Name = folder.Name.Normalize() };
            Dictionary<string, string> looks;
            try { looks = ReadLooks(folder); }
            catch (IOException) { looks = new Dictionary<string, string>(); }
            foreach (FileInfo file in folder.GetFiles().OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                try
                {
                    if (file.Name == "note.md")
                        kit.Note = string.Join("", File.ReadLines(file.FullName).Where(l => !l.StartsWith("#")).Select(l => l.Trim()));
                    else if (file.Name == "card.txt" && file.Length <= 4096)
                        ReadCard(kit, file);
                    else if (file.Extension == ".mind" && file.Length <= 65536)
                        AddPart(kit, file, looks);
                }
                catch (IOException) { }                     // it was moved away while we were reading
                catch (UnauthorizedAccessException) { }
            }
            // Said by the field, which is the one of the two that goes into a build.
            if (kit.Parts.Count(p => p.Kind == PartKind.Spell || p.Kind == PartKind.Field) > 1)
                foreach (Part field in kit.Parts.Where(p => p.Kind == PartKind.Field)) field.Error = field.Error ?? "灵团和场共用施法键，一套只能带一样";
            return kit;
        }

        // card.txt: "名称：内容" per line. Lines with other names are notes between the tools that write cards.
        static void ReadCard(Kit kit, FileInfo file)
        {
            foreach (string line in File.ReadLines(file.FullName))
            {
                string[] halves = line.Normalize().Split(new[] { '：' }, 2);
                if (halves.Length == 2 && Kit.CardLines.Contains(halves[0].Trim()) && halves[1].Trim() != "") kit.Card[halves[0].Trim()] = halves[1].Trim();
            }
        }

        static void AddPart(Kit kit, FileInfo file, Dictionary<string, string> looks)
        {
            string[] name = file.Name.Split('.');
            var part = new Part { Source = kit.Name, File = file.Name };
            looks.TryGetValue(name[0], out part.Look);
            if (file.Name == "body.mind") part.Kind = PartKind.Body;
            else if (file.Name == "spell.mind") part.Kind = PartKind.Spell;
            else if (file.Name == Part.FieldOnSelf || file.Name == Part.FieldAlongAim) part.Kind = PartKind.Field;
            else if (name.Length == 3 && (name[0] == "talisman1" || name[0] == "talisman2") && ReadTarget(name[1], out part.Target)) part.Kind = PartKind.Talisman;
            else if (name.Length == 3 && int.TryParse(name[0], out _))
            {
                part.Kind = PartKind.Weapon;
                part.Material = name[1];
            }
            else return;
            part.Text = File.ReadAllText(file.FullName);
            part.Note = "";
            foreach (string line in part.Text.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("#")))
            {
                KeyValuePair<string, string>? key = KeyGuide.Read(line);
                if (key != null) part.Keys[key.Value.Key] = key.Value.Value;
                else if (part.Note == "") part.Note = line.TrimStart('#', ' ');
            }
            try
            {
                if (part.Kind == PartKind.Weapon) Mindsea.Material.Find(part.Material);
                Mind mind = Mind.Compile(part.Text);
                part.Cost = mind.Cost;
                if (mind.IsTalisman != (part.Kind == PartKind.Talisman)) part.Error = "语言版本不对";
                if (part.Kind == PartKind.Field && mind.NotForFields != null) part.Error = "场里不能用 " + mind.NotForFields;
            }
            catch (FormatException e) { part.Error = "写法有误：" + e.Message; }
            kit.Parts.Add(part);
        }

        static bool ReadTarget(string text, out int target)
        {
            target = text == "self" ? Talisman.Self : Talisman.Spell;
            return text == "self" || text == "spell" || int.TryParse(text, out target) && target > 0;
        }
    }
}
