using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KKStudioSocket.Integrations;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Studio;
using Category = ChaListDefine.CategoryNo;

namespace KKStudioSocket.Commands
{
    internal sealed class AccessoryCommandHandler : SceneEditHandler
    {
        internal AccessoryCommandHandler(Action<string> reply) : base(reply) { }

        private static readonly Category[] Categories = Enum.GetValues(typeof(Category)).Cast<Category>()
            .Where(c => c != Category.ao_none && c.ToString().StartsWith("ao_", StringComparison.Ordinal)).ToArray();

        private static object Catalog(AccessoryCommand cmd)
        {
            int offset = cmd.offset ?? 0, limit = cmd.limit ?? 50;
            UserFiles.Page(offset, limit);
            if (cmd.category.HasValue && !Categories.Contains((Category)cmd.category.Value))
                throw Invalid("Unknown accessory category.");
            var lists = Manager.Character.Instance.chaListCtrl;
            var matches = (from c in Categories
                           where !cmd.category.HasValue || (int)c == cmd.category
                           let entries = lists.GetCategoryInfo(c)
                           where entries != null
                           from item in entries
                           where item.Value != null && (item.Value.Name ?? "").IndexOf(cmd.search ?? "", StringComparison.OrdinalIgnoreCase) >= 0
                           orderby (int)c, item.Key
                           select new { category = (int)c, categoryName = c.ToString(), itemId = item.Key, name = item.Value.Name }).ToArray();
            return new { items = matches.Skip(offset).Take(limit).ToArray(), total = matches.Length, offset, limit };
        }

        internal void Handle(AccessoryCommand cmd) => Run(() =>
        {
            if (cmd.command == "accessory_catalog") return Catalog(cmd);
            var actor = Actor(cmd.characterId, cmd.command == "coordinate_load");
            var cha = actor.charInfo;
            if (cmd.command == "coordinate_load" || cmd.command == "coordinate_save") return Coordinate(actor, cmd);
            var parts = cha.nowCoordinate.accessory.parts;
            bool add = cmd.command == "accessory_add", replace = cmd.command == "accessory_replace";
            bool remove = cmd.command == "accessory_remove", color = cmd.command == "accessory_color_set";
            if (!add && !replace && !remove && !color) throw Invalid("Unknown accessory command.");
            int slot = cmd.slot ?? (add ? Array.FindIndex(parts, p => p.type == (int)Category.ao_none) : -1);
            if (add && !cmd.slot.HasValue && slot == -1) slot = parts.Length;
            if (slot < 0 || (slot >= parts.Length && (!add || slot >= 256)))
                throw new CommandException("INVALID_SLOT", "Choose an existing slot or add a slot below 256.");
            bool occupied = slot < parts.Length && parts[slot].type != (int)Category.ao_none;
            if (occupied == add)
                throw new CommandException(add ? "ACCESSORY_SLOT_OCCUPIED" : "ACCESSORY_SLOT_EMPTY",
                    add ? "Use accessory_replace for occupied slots." : "Select a populated slot.");
            var category = cmd.category ?? -1;
            var itemId = cmd.itemId ?? -1;
            var parent = cmd.parent;
            if (add || replace)
            {
                if (!Categories.Contains((Category)category) || itemId < 0 ||
                    cha.lstCtrl.GetListInfo((Category)category, itemId) == null)
                    throw Invalid("Use a category and itemId from accessory_catalog.");
                if (string.IsNullOrEmpty(parent) || parent == "default")
                    parent = cha.GetAccessoryDefaultParentStr(category, itemId);
                else if (parent != "none" && !Enum.IsDefined(typeof(ChaReference.RefObjKey), parent))
                    throw Invalid("Use a recognized parent key, none or default.");
            }
            if (slot >= 20) MoreAccessoriesAdapter.EnsureSlot(cha, slot, () => Editing = true);
            var part = cha.nowCoordinate.accessory.parts[slot];
            if (color)
            {
                int index = cmd.colorIndex ?? -1;
                if (cmd.color == null || index < 0 || index >= part.color.Length) throw Invalid("Invalid accessory color channel.");
                var value = ColorValue(cmd.color, part.color[index]);
                Editing = true;
                part.color[index] = value;
                if (!cha.ChangeAccessoryColor(slot))
                    throw new CommandException("ACCESSORY_COLOR_FAILED", "Studio rejected the color change.");
            }
            else
            {
                Editing = true;
                cha.ChangeAccessory(slot, remove ? (int)Category.ao_none : category,
                    remove ? 0 : itemId, remove ? "" : parent, true);
                part = cha.nowCoordinate.accessory.parts[slot];
                if (remove ? part.type != (int)Category.ao_none || cha.objAccessory[slot] != null :
                    part.type != category || part.id != itemId || cha.objAccessory[slot] == null)
                    throw new CommandException("ACCESSORY_CHANGE_FAILED", "Studio did not apply the requested slot change.");
                if (!remove)
                {
                    cha.SetAccessoryDefaultColor(slot);
                    cha.ChangeAccessoryColor(slot);
                    actor.ShowAccessory(slot, true);
                }
            }
            if (!cha.AssignCoordinate((ChaFileDefine.CoordinateType)actor.charFileStatus.coordinateType))
                throw new CommandException("COORDINATE_SYNC_FAILED", "Could not persist the current accessory changes.");
            if (add && !string.IsNullOrEmpty(cmd.parent) && cmd.parent != "default" && part.parentKey != parent)
                throw new CommandException("ACCESSORY_PARENT_INVALID", "Accessory added but Studio rejected the parent.");
            return new { cmd.characterId, slot, removed = remove, category = part.type, itemId = part.id,
                parent = part.parentKey, cmd.colorIndex, cmd.color };
        });

        private object Coordinate(OCIChar actor, AccessoryCommand cmd)
        {
            var root = Path.Combine(UserData.Path, "coordinate");
            if (cmd.command == "coordinate_load")
            {
                var source = UserFiles.Resolve(root, cmd.path);
                var outfit = new ChaFileCoordinate();
                if (!outfit.LoadFile(source))
                    throw new CommandException("INVALID_COORDINATE", "Studio rejected the outfit file.");
                if (outfit.accessory.parts.Length > 20 && !MoreAccessoriesAdapter.Available())
                    throw Missing("MoreAccessories for this extended outfit");
                Editing = true;
                CharacterPhysicsService.Forget(actor);
                actor.LoadClothesFile(source);
                if (!actor.charInfo.loadEnd || actor.charInfo.nowCoordinate.coordinateFileName != Path.GetFileName(source))
                    throw new CommandException("COORDINATE_LOAD_FAILED", "Studio did not finish applying the outfit.");
                actor.skirtDynamic = AddObjectFemale.GetSkirtDynamic(actor.charInfo.objClothes);
                return new { cmd.characterId, path = source, actor.charFileStatus.coordinateType };
            }
            var name = cmd.fileName ?? "";
            if (name.Length > 120 || name.Length == 0 || name != Path.GetFileName(name) ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.StartsWith(".") ||
                Regex.IsMatch(name, @"^(CON|AUX|PRN|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase))
                throw Invalid("Supply a simple coordinate file name.");
            if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) name += ".png";
            var path = UserFiles.Resolve(root, name, false, true);
            if (File.Exists(path)) throw new CommandException("FILE_EXISTS", "Choose a new coordinate file name.");
            var coordinate = actor.charInfo.nowCoordinate;
            // SaveFile assigns the leaf name to the live coordinate. Stage under that same leaf.
            var staging = Path.Combine(root, ".mcp_" + Guid.NewGuid().ToString("N"));
            var temp = Path.Combine(staging, name);
            var png = coordinate.pngData;
            try
            {
                // Studio outfits without a Maker thumbnail still need a PNG prefix.
                if (png == null || png.Length == 0)
                    coordinate.pngData = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
                coordinate.SaveFile(temp);
                var saved = new ChaFileCoordinate();
                if (!saved.LoadFile(temp))
                    throw new CommandException("COORDINATE_SAVE_FAILED", "Saved outfit failed validation.");
                File.Move(temp, path);
            }
            finally
            {
                coordinate.pngData = png;
                if (File.Exists(temp)) File.Delete(temp);
                if (Directory.Exists(staging)) Directory.Delete(staging);
            }
            return new { cmd.characterId, fileName = name, path, placeholderPreview = png == null || png.Length == 0 };
        }
    }
}
