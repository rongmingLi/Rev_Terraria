using System;
using System.Collections.Generic;
using System.IO;
using TerrariaMod.ID;
using TerrariaMod.World;

namespace TerrariaMod.SaveIO
{
    public sealed class SessionEntry<T>
    {
        public string Path;
        public T Data;
        public string Error;
    }

    public sealed class SessionLibrary
    {
        public readonly string Root;
        public string Players => Path.Combine(Root, "Players");
        public string Worlds => Path.Combine(Root, "Worlds");
        public string DevWorlds => Path.Combine(Root, "DevWorlds");

        private static readonly string[] LegacyDevWorldFiles = { "Tutorial.wld", "MinecartTest.wld", "PCVerifyTest.wld" };

        public SessionLibrary(string root)
        {
            Root = root;
            Directory.CreateDirectory(Players);
            Directory.CreateDirectory(Worlds);
            Directory.CreateDirectory(DevWorlds);
        }

        public List<SessionEntry<PlayerSummary>> ListPlayers()
        {
            var entries = ReadEntries(Players, "*.plr", PlayerSaveIO.ReadSummary);
            foreach (var entry in entries)
                if (File.Exists(entry.Path + ".dead")) entry.Error = "这名硬核角色已经死亡";
            entries.Sort((a, b) =>
            {
                bool fa = a.Data?.Metadata?.IsFavorite == true;
                bool fb = b.Data?.Metadata?.IsFavorite == true;
                int cmp = fb.CompareTo(fa);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Path, b.Path);
            });
            return entries;
        }

        public List<SessionEntry<WorldHeaderSummary>> ListWorlds()
        {
            var entries = ReadEntries(Worlds, "*.wld", WorldSaveIO.ReadSummary);
            entries.Sort((a, b) =>
            {
                bool fa = a.Data?.Metadata?.IsFavorite == true;
                bool fb = b.Data?.Metadata?.IsFavorite == true;
                int cmp = fb.CompareTo(fa);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Path, b.Path);
            });
            return entries;
        }

        public void DeletePlayer(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            if (File.Exists(path + ".dead")) File.Delete(path + ".dead");
        }

        public void DeleteWorld(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }

        public bool TogglePlayerFavorite(string path)
        {
            var data = PlayerSaveIO.LoadFullPlayer(path);
            if (data.Metadata == null) data.Metadata = new FileMetadata();
            data.Metadata.IsFavorite = !data.Metadata.IsFavorite;
            PlayerSaveIO.SaveFullPlayer(data, path);
            return data.Metadata.IsFavorite;
        }

        public bool ToggleWorldFavorite(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var reader = new BinaryReader(fs);
            var meta = FileMetadata.Read(reader, SaveFileType.World);
            meta.IsFavorite = !meta.IsFavorite;
            fs.Seek(0, SeekOrigin.Begin);
            using var writer = new BinaryWriter(fs);
            meta.Write(writer);
            return meta.IsFavorite;
        }

        public void RenamePlayer(string path, string newName)
        {
            string valid = ValidateName(newName);
            var data = PlayerSaveIO.LoadFullPlayer(path);
            data.Name = valid;
            PlayerSaveIO.SaveFullPlayer(data, path);
        }

        public void RenameWorld(string path, string newName)
        {
            string valid = ValidateName(newName);
            var world = WorldSaveIO.LoadWorld(path);
            world.WorldName = valid;
            WorldSaveIO.SaveWorld(world, path);
        }

        internal static bool CanEnterWorld(int playerDifficulty, int worldMode) =>
            (playerDifficulty == 3) == (worldMode == 3);

        private static List<SessionEntry<T>> ReadEntries<T>(string folder, string pattern, Func<string, T> read)
        {
            var entries = new List<SessionEntry<T>>();
            foreach (string path in Directory.GetFiles(folder, pattern))
            {
                var entry = new SessionEntry<T> { Path = path };
                try { entry.Data = read(path); }
                catch (Exception e) { entry.Error = e.Message; }
                entries.Add(entry);
            }
            entries.Sort((a, b) => StringComparer.Ordinal.Compare(a.Path, b.Path));
            return entries;
        }

        public void ImportPreviousSession()
        {
            // Move any legacy dev/test worlds out of the player Worlds folder before checking for legacy ActiveWorld.wld.
            foreach (string name in LegacyDevWorldFiles)
            {
                MoveLegacyDevWorld(name);
                MoveLegacyDevWorld(name + ".bak");
            }

            // Fixed destination makes the migration repeatable without overwriting a later save.
            CopyPrevious("ActivePlayer.plr", Path.Combine(Players, "ImportedPlayer.plr"));
            string oldWorld = Path.Combine(Root, "ActiveWorld.wld");
            if (File.Exists(oldWorld) && Directory.GetFiles(Worlds, "*.wld").Length == 0)
                CopyPrevious("ActiveWorld.wld", Path.Combine(Worlds, "ImportedWorld.wld"));
        }

        private void MoveLegacyDevWorld(string fileName)
        {
            string src = Path.Combine(Worlds, fileName);
            string dst = Path.Combine(DevWorlds, fileName);
            if (!File.Exists(src)) return;
            if (!File.Exists(dst)) File.Move(src, dst);
            else File.Delete(src);
        }

        private void CopyPrevious(string sourceName, string destination)
        {
            string source = Path.Combine(Root, sourceName);
            if (File.Exists(source) && !File.Exists(destination)) File.Copy(source, destination);
        }

        public string CreatePlayer(PlayerSaveData player)
        {
            player.Name = ValidateName(player.Name);
            player.FormatVersion = 230;
            player.StatLife = player.StatLifeMax = 100;
            player.StatMana = player.StatManaMax = 20;
            int[] tools = { ItemID.CopperShortsword, ItemID.CopperPickaxe, ItemID.CopperAxe };
            for (int i = 0; i < tools.Length; i++)
                player.Inventory[i] = new SavedItemSlot { ItemId = tools[i], Stack = 1 };
            if (player.Difficulty == 3)
            {
                // Vanilla GUIPlayerCreateMenu.SetupStartingItems (@ 0xde6abc)
                int[] journey =
                {
                    ItemID.IronShortsword,
                    ItemID.IronPickaxe,
                    ItemID.IronAxe,
                    ItemID.IronHammer,
                    ItemID.BabyBirdStaff,
                    ItemID.Torch,
                    ItemID.Rope,
                    ItemID.MagicMirror,
                    ItemID.GrapplingHook
                };
                for (int i = 0; i < journey.Length; i++)
                {
                    int stack = (journey[i] == ItemID.Torch || journey[i] == ItemID.Rope) ? 100 : 1;
                    player.Inventory[i] = new SavedItemSlot { ItemId = journey[i], Stack = stack };
                }
                player.Armor[3] = new SavedItemSlot { ItemId = ItemID.CreativeWings, Stack = 1 };
            }
            string path = Path.Combine(Players, Guid.NewGuid().ToString("N") + ".plr");
            PlayerSaveIO.SaveFullPlayer(player, path);
            return path;
        }

        public string SaveNewWorld(WorldMap world)
        {
            world.WorldName = ValidateName(world.WorldName);
            string path = Path.Combine(Worlds, Guid.NewGuid().ToString("N") + ".wld");
            WorldSaveIO.SaveWorld(world, path);
            return path;
        }

        public static string ValidateName(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 20)
                throw new ArgumentException("名称需要 1–20 个字符");
            foreach (char c in name)
                if (char.IsControl(c)) throw new ArgumentException("名称不能包含控制字符");
            return name;
        }
    }
}
