using System;
using System.Collections.Generic;
using System.Linq;
using KKStudioSocket.Models.Requests;
using KKStudioSocket.Services;
using Newtonsoft.Json;

namespace KKStudioSocket.Commands
{
    public class ClothingCommandHandler : BaseCommandHandler
    {
        private static readonly string[] CategoryNames =
        {
            "top", "bottom", "bra", "panties", "gloves", "pantyhose", "socks", "shoes_inner", "shoes_outer"
        };

        private static readonly Dictionary<string, int> CategoryIndex =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "top", 0 }, { "bottom", 1 }, { "bra", 2 }, { "panties", 3 }, { "gloves", 4 },
                { "pantyhose", 5 }, { "socks", 6 }, { "shoes_inner", 7 }, { "shoes_outer", 8 }
            };

        private static readonly Dictionary<string, byte> StateCode =
            new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
            {
                { "wear", 0 }, { "half", 1 }, { "half2", 2 }, { "off", 3 }
            };

        private static readonly Dictionary<byte, string> StateNameByCode =
            new Dictionary<byte, string>
            {
                { 0, "wear" }, { 1, "half" }, { 2, "half2" }, { 3, "off" }
            };

        public ClothingCommandHandler(Action<string> sendCallback) : base(sendCallback) { }

        public void Handle(ClothingCommand cmd)
        {
            try
            {
                var command = (cmd.command ?? "").ToLower();
                if (command != "get" && StudioOperationCoordinator.IsBusy)
                {
                    SendError("STUDIO_BUSY", "Studio is busy with " + StudioOperationCoordinator.StateName + ". Retry when it is idle.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
                    return;
                }

                switch (command)
                {
                    case "get":
                        GetClothing(cmd);
                        break;
                    case "set":
                        SetClothingState(cmd);
                        break;
                    case "set_all":
                        SetClothingAll(cmd);
                        break;
                    case "accessory":
                        SetAccessoryVisibility(cmd);
                        break;
                    case "preset":
                        ApplyPreset(cmd);
                        break;
                    case "coordinates":
                        ListCoordinates(cmd);
                        break;
                    case "coordinate":
                        SetCoordinate(cmd);
                        break;
                    default:
                        SendError("INVALID_COMMAND", "Unsupported clothing command: " + cmd.command);
                        break;
                }
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("Clothing command error: " + ex);
                SendError("CLOTHING_OPERATION_FAILED", ex.Message);
            }
        }

        private void GetClothing(ClothingCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId);
            if (oci == null)
            {
                SendError("OBJECT_NOT_FOUND", "Character with objectId " + cmd.objectId + " was not found.");
                return;
            }

            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            var cha = oci.charInfo;
            var status = oci.charFileStatus;
            var states = status.clothesState ?? new byte[0];
            var coordType = status.coordinateType;

            var clothes = new List<object>();
            for (var i = 0; i < CategoryNames.Length; i++)
            {
                var present = false;
                try { present = cha.IsClothes(i); } catch { present = false; }

                object state = null;
                var stateCode = -1;
                var supported = new List<string>();
                int? itemId = null;

                if (present)
                {
                    if (i < states.Length)
                    {
                        stateCode = states[i];
                        state = StateName(stateCode);
                    }
                    try
                    {
                        var dict = cha.GetClothesStateKind(i);
                        if (dict != null)
                        {
                            supported = dict.Keys.OrderBy(k => k).Select(k => StateName(k)).ToList();
                        }
                    }
                    catch (Exception ex)
                    {
                        KKStudioSocketPlugin.Logger.LogWarning("GetClothesStateKind failed for category " + i + ": " + ex.Message);
                    }
                    try
                    {
                        var file = cha.chaFile;
                        if (file != null && file.coordinate != null && coordType >= 0 && coordType < file.coordinate.Length)
                        {
                            var parts = file.coordinate[coordType].clothes.parts;
                            if (parts != null && i < parts.Length && parts[i] != null)
                            {
                                itemId = parts[i].id;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        KKStudioSocketPlugin.Logger.LogWarning("Could not read item id for category " + i + ": " + ex.Message);
                    }
                }

                clothes.Add(new
                {
                    index = i,
                    category = CategoryNames[i],
                    present = present,
                    itemId = itemId,
                    stateCode = present ? stateCode : -1,
                    state = state,
                    supportedStates = supported
                });
            }

            var accessories = new List<object>();
            if (cmd.includeAccessories != false)
            {
                var showAccessory = status.showAccessory ?? new bool[0];
                var objAccessory = cha.objAccessory;
                for (var i = 0; i < showAccessory.Length; i++)
                {
                    var present = false;
                    try { present = objAccessory != null && i < objAccessory.Length && objAccessory[i] != null; } catch { present = false; }
                    accessories.Add(new
                    {
                        slot = i,
                        present = present,
                        visible = showAccessory[i]
                    });
                }
            }

            var shoesType = status.shoesType;
            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Clothing state retrieved",
                data = new
                {
                    objectId = cmd.objectId,
                    coordinate = new
                    {
                        index = coordType,
                        name = CoordinateName(coordType)
                    },
                    shoesType = shoesType == 0 ? "indoor" : "outdoor",
                    clothes = clothes,
                    accessories = accessories
                }
            }));
        }

        private void SetClothingState(ClothingCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId);
            if (oci == null)
            {
                SendError("OBJECT_NOT_FOUND", "Character with objectId " + cmd.objectId + " was not found.");
                return;
            }

            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            if (string.IsNullOrEmpty(cmd.category))
            {
                SendError("INVALID_ARGUMENTS", "category is required.");
                return;
            }

            if (string.IsNullOrEmpty(cmd.state))
            {
                SendError("INVALID_ARGUMENTS", "state is required.");
                return;
            }

            int index;
            if (!TryResolveCategory(cmd.category, oci, out index))
            {
                SendError("INVALID_CATEGORY", "Unknown clothing category: " + cmd.category + ". Valid: top, bottom, bra, panties, gloves, pantyhose, socks, shoes, shoes_inner, shoes_outer.");
                return;
            }

            byte code;
            if (!StateCode.TryGetValue(cmd.state, out code))
            {
                SendError("INVALID_STATE", "Unknown clothing state: " + cmd.state + ". Valid: wear, half, half2, off.");
                return;
            }

            var cha = oci.charInfo;
            if (!cha.IsClothes(index))
            {
                SendError("CLOTHING_NOT_PRESENT", "The character has no clothing in category " + CategoryNames[index] + ".", new { category = CategoryNames[index] });
                return;
            }

            if (!cha.IsClothesStateType(index, code))
            {
                SendError("UNSUPPORTED_CLOTHING_STATE", "This item does not support state " + cmd.state + ".", new
                {
                    category = CategoryNames[index],
                    supportedStates = SupportedStates(cha, index)
                });
                return;
            }

            var before = SnapStates(oci.charFileStatus);
            oci.SetClothesState(index, code);
            var after = SnapStates(oci.charFileStatus);

            var previous = before.Length > index ? StateName(before[index]) : null;
            var actual = after.Length > index ? StateName(after[index]) : null;
            var changed = NewCategories(before, after);
            var warnings = new List<string>();
            if (actual != StateNameByCode[code])
            {
                warnings.Add("Requested state '" + cmd.state + "' but the effective state is '" + actual + "'.");
            }

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Clothing state updated",
                data = new
                {
                    objectId = cmd.objectId,
                    category = CategoryNames[index],
                    previousState = previous,
                    requestedState = cmd.state,
                    actualState = actual,
                    changedCategories = changed,
                    warnings = warnings
                }
            }));
        }

        private void SetClothingAll(ClothingCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId);
            if (oci == null)
            {
                SendError("OBJECT_NOT_FOUND", "Character with objectId " + cmd.objectId + " was not found.");
                return;
            }

            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            var stateName = (cmd.state ?? "").ToLower();
            if (stateName != "wear" && stateName != "off")
            {
                SendError("INVALID_STATE", "set_all supports only 'wear' or 'off'.");
                return;
            }
            var code = StateCode[stateName];

            var cha = oci.charInfo;
            var before = SnapStates(oci.charFileStatus);
            oci.SetClothesStateAll(code);
            var after = SnapStates(oci.charFileStatus);

            var changed = NewCategories(before, after);
            var skipped = new List<string>();
            for (var i = 0; i < CategoryNames.Length; i++)
            {
                if (!cha.IsClothes(i)) skipped.Add(CategoryNames[i]);
            }

            var accessoriesChanged = 0;
            if (cmd.includeAccessories == true)
            {
                var status = oci.charFileStatus;
                var show = status.showAccessory;
                var obj = cha.objAccessory;
                if (show != null)
                {
                    for (var i = 0; i < show.Length; i++)
                    {
                        if (obj == null || i >= obj.Length || obj[i] == null) continue;
                        var want = stateName == "wear";
                        if (show[i] != want)
                        {
                            oci.ShowAccessory(i, want);
                            accessoriesChanged++;
                        }
                    }
                }
            }

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "All clothing updated",
                data = new
                {
                    objectId = cmd.objectId,
                    requestedState = stateName,
                    changedCategories = changed,
                    skippedCategories = skipped,
                    accessoriesChanged = accessoriesChanged,
                    warnings = new List<string>()
                }
            }));
        }

        private void SetAccessoryVisibility(ClothingCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId);
            if (oci == null)
            {
                SendError("OBJECT_NOT_FOUND", "Character with objectId " + cmd.objectId + " was not found.");
                return;
            }

            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            if (cmd.visible == null)
            {
                SendError("INVALID_ARGUMENTS", "visible (true/false) is required.");
                return;
            }
            var visible = cmd.visible.Value;

            var cha = oci.charInfo;
            var status = oci.charFileStatus;
            var show = status.showAccessory;
            var obj = cha.objAccessory;
            if (show == null)
            {
                SendError("ACCESSORY_UNAVAILABLE", "Accessory list is not available for this character.");
                return;
            }

            if (cmd.all && cmd.slot >= 0)
            {
                SendError("INVALID_ARGUMENTS", "slot and all=true are mutually exclusive.");
                return;
            }

            if (cmd.all)
            {
                var changedSlots = new List<int>();
                for (var i = 0; i < show.Length; i++)
                {
                    if (obj == null || i >= obj.Length || obj[i] == null) continue;
                    if (show[i] != visible)
                    {
                        oci.ShowAccessory(i, visible);
                        changedSlots.Add(i);
                    }
                }
                Send(JsonConvert.SerializeObject(new
                {
                    type = "success",
                    message = "Accessory visibility updated",
                    data = new
                    {
                        objectId = cmd.objectId,
                        visible = visible,
                        changedSlots = changedSlots
                    }
                }));
                return;
            }

            var slot = cmd.slot;
            if (slot < 0 || slot >= show.Length)
            {
                SendError("INVALID_SLOT", "Accessory slot out of range (0-" + (show.Length - 1) + ").");
                return;
            }

            if (obj == null || slot >= obj.Length || obj[slot] == null)
            {
                SendError("ACCESSORY_SLOT_EMPTY", "Accessory slot " + slot + " is empty.", new { slot = slot });
                return;
            }

            oci.ShowAccessory(slot, visible);
            var actual = oci.charFileStatus.showAccessory != null ? oci.charFileStatus.showAccessory[slot] : visible;
            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Accessory visibility updated",
                data = new
                {
                    objectId = cmd.objectId,
                    slot = slot,
                    visible = actual
                }
            }));
        }

        private void ApplyPreset(ClothingCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId);
            if (oci == null)
            {
                SendError("OBJECT_NOT_FOUND", "Character with objectId " + cmd.objectId + " was not found.");
                return;
            }

            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            var plan = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
            {
                { "dressed", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "top", "wear" }, { "bottom", "wear" }, { "bra", "wear" }, { "panties", "wear" }, { "gloves", "wear" }, { "pantyhose", "wear" }, { "socks", "wear" }, { "shoes", "wear" } } },
                { "nude", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "top", "off" }, { "bottom", "off" }, { "bra", "off" }, { "panties", "off" }, { "gloves", "off" }, { "pantyhose", "off" }, { "socks", "off" }, { "shoes", "off" } } },
                { "underwear", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "top", "off" }, { "bottom", "off" }, { "bra", "wear" }, { "panties", "wear" }, { "gloves", "off" }, { "pantyhose", "off" }, { "socks", "off" }, { "shoes", "off" } } },
                { "topless", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "top", "off" } } },
                { "bottomless", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "bottom", "off" }, { "panties", "off" } } },
                { "half", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "top", "half" }, { "bottom", "half" }, { "bra", "half" }, { "panties", "half" } } }
            };

            Dictionary<string, string> statesPlan = null;
            string presetName;
            if (cmd.states != null && cmd.states.Count > 0)
            {
                statesPlan = new Dictionary<string, string>(cmd.states, StringComparer.OrdinalIgnoreCase);
                presetName = "custom";
            }
            else if (!string.IsNullOrEmpty(cmd.preset) && plan.TryGetValue(cmd.preset.Trim(), out statesPlan))
            {
                presetName = cmd.preset.Trim().ToLower();
            }
            else
            {
                SendError("INVALID_PRESET", "Unknown preset. Valid presets: " + string.Join(", ", plan.Keys.Select(k => k.ToLower()).ToArray()) + ", or pass states {category: state}.");
                return;
            }

            var cha = oci.charInfo;
            var before = SnapStates(oci.charFileStatus);
            var applied = new Dictionary<string, string>();
            var skipped = new List<Dictionary<string, string>>();

            foreach (var kv in statesPlan)
            {
                int index;
                if (!TryResolveCategory(kv.Key, oci, out index))
                {
                    skipped.Add(new Dictionary<string, string> { { "category", kv.Key }, { "reason", "INVALID_CATEGORY" } });
                    continue;
                }
                byte code;
                if (kv.Value == null || !StateCode.TryGetValue(kv.Value.Trim(), out code))
                {
                    skipped.Add(new Dictionary<string, string> { { "category", CategoryNames[index] }, { "reason", "INVALID_STATE" } });
                    continue;
                }
                if (!cha.IsClothes(index))
                {
                    skipped.Add(new Dictionary<string, string> { { "category", CategoryNames[index] }, { "reason", "CLOTHING_NOT_PRESENT" } });
                    continue;
                }
                if (!cha.IsClothesStateType(index, code))
                {
                    skipped.Add(new Dictionary<string, string> { { "category", CategoryNames[index] }, { "reason", "UNSUPPORTED_CLOTHING_STATE" } });
                    continue;
                }

                oci.SetClothesState(index, code);
                applied[CategoryNames[index]] = StateNameByCode[code];
            }

            var after = SnapStates(oci.charFileStatus);

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Clothing preset applied",
                data = new
                {
                    objectId = cmd.objectId,
                    preset = presetName,
                    applied = applied,
                    skipped = skipped,
                    changedCategories = NewCategories(before, after),
                    sceneRevision = StudioOperationCoordinator.SceneRevision
                }
            }));
        }

        private void ListCoordinates(ClothingCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId);
            if (oci == null)
            {
                SendError("OBJECT_NOT_FOUND", "Character with objectId " + cmd.objectId + " was not found.");
                return;
            }
            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            var cha = oci.charInfo;
            var status = oci.charFileStatus;
            var current = status.coordinateType;
            var file = cha.chaFile;
            var list = new List<object>();

            foreach (ChaFileDefine.CoordinateType t in Enum.GetValues(typeof(ChaFileDefine.CoordinateType)))
            {
                var idx = (int)t;
                string customName = null;
                try
                {
                    if (file != null && file.coordinate != null && idx < file.coordinate.Length && file.coordinate[idx] != null)
                    {
                        customName = file.coordinate[idx].coordinateName;
                    }
                }
                catch { customName = null; }

                list.Add(new
                {
                    index = idx,
                    name = t.ToString(),
                    coordinateName = customName,
                    active = idx == current
                });
            }

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Coordinates listed",
                data = new
                {
                    objectId = cmd.objectId,
                    activeIndex = current,
                    activeName = CoordinateName(current),
                    sceneRevision = StudioOperationCoordinator.SceneRevision,
                    count = list.Count,
                    coordinates = list
                }
            }));
        }

        private void SetCoordinate(ClothingCommand cmd)
        {
            var oci = FindCharacter(cmd.objectId);
            if (oci == null)
            {
                SendError("OBJECT_NOT_FOUND", "Character with objectId " + cmd.objectId + " was not found.");
                return;
            }
            if (CheckStaleScene(cmd)) return;
            if (!EnsureReady(oci, cmd.objectId)) return;

            ChaFileDefine.CoordinateType type;
            if (!TryResolveCoordinate(cmd.coordinate, out type))
            {
                SendError("INVALID_COORDINATE", "Unknown coordinate '" + cmd.coordinate + "'. Valid: 0 School01, 1 School02, 2 Gym, 3 Swim, 4 Club, 5 Plain, 6 Pajamas (or the name).");
                return;
            }

            var cha = oci.charInfo;
            var status = oci.charFileStatus;
            var previous = status.coordinateType;
            var warnings = new List<string>();

            try
            {
                oci.SetCoordinateInfo(type, true);
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogError("SetCoordinateInfo failed: " + ex);
                SendError("COORDINATE_CHANGE_FAILED", ex.Message);
                return;
            }

            var after = oci.charFileStatus != null ? oci.charFileStatus.coordinateType : -1;
            var applied = after == (int)type;
            if (!applied)
            {
                warnings.Add("Requested coordinate " + type + " but the character reports " + after + ".");
            }

            var clothesReset = false;
            if (applied && cmd.resetClothes)
            {
                try
                {
                    oci.SetClothesStateAll(0);
                    clothesReset = true;
                }
                catch (Exception ex)
                {
                    warnings.Add("resetClothes failed: " + ex.Message);
                }
            }

            string customName = null;
            try
            {
                var file = cha.chaFile;
                if (file != null && file.coordinate != null && after >= 0 && after < file.coordinate.Length && file.coordinate[after] != null)
                {
                    customName = file.coordinate[after].coordinateName;
                }
            }
            catch { customName = null; }

            Send(JsonConvert.SerializeObject(new
            {
                type = "success",
                message = "Coordinate changed",
                data = new
                {
                    objectId = cmd.objectId,
                    previousIndex = previous,
                    previousName = CoordinateName(previous),
                    index = after,
                    name = CoordinateName(after),
                    coordinateName = customName,
                    changed = after != previous,
                    clothesReset = clothesReset,
                    sceneRevision = StudioOperationCoordinator.SceneRevision,
                    warnings = warnings
                }
            }));
        }

        private static bool TryResolveCoordinate(string value, out ChaFileDefine.CoordinateType type)
        {
            type = ChaFileDefine.CoordinateType.School01;
            if (string.IsNullOrEmpty(value)) return false;
            var v = value.Trim();
            int numeric;
            if (int.TryParse(v, out numeric))
            {
                if (Enum.IsDefined(typeof(ChaFileDefine.CoordinateType), numeric))
                {
                    type = (ChaFileDefine.CoordinateType)numeric;
                    return true;
                }
                return false;
            }
            try
            {
                type = (ChaFileDefine.CoordinateType)Enum.Parse(typeof(ChaFileDefine.CoordinateType), v, true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static Studio.OCIChar FindCharacter(int objectId)
        {
            var studio = Studio.Studio.Instance;
            if (studio == null || studio.dicInfo == null) return null;
            var oci = studio.dicInfo.Values.FirstOrDefault(info => info != null && info.objectInfo != null && info.objectInfo.dicKey == objectId);
            return oci as Studio.OCIChar;
        }

        private static bool IsCharacterReady(Studio.OCIChar oci)
        {
            if (oci == null) return false;
            var cha = oci.charInfo;
            if (cha == null) return false;
            if (oci.charFileStatus == null) return false;
            return cha.loadEnd;
        }

        private bool CheckStaleScene(ClothingCommand cmd)
        {
            if (cmd.expectedSceneRevision > 0 && cmd.expectedSceneRevision != StudioOperationCoordinator.SceneRevision)
            {
                SendError("STALE_SCENE_REFERENCE", "The scene has changed since your reference was captured. Refresh the object tree.", new { sceneRevision = StudioOperationCoordinator.SceneRevision });
                return true;
            }
            return false;
        }

        private bool EnsureReady(Studio.OCIChar oci, int objectId)
        {
            if (IsCharacterReady(oci)) return true;
            SendError("CHARACTER_NOT_READY", "Character " + objectId + " is still loading or not accessible yet. Retry shortly.", new { objectId = objectId });
            return false;
        }

        private static bool TryResolveCategory(string category, Studio.OCIChar oci, out int index)
        {
            if (string.Equals(category, "shoes", StringComparison.OrdinalIgnoreCase))
            {
                var shoesType = oci.charFileStatus != null ? oci.charFileStatus.shoesType : (byte)1;
                index = shoesType == 0 ? 7 : 8;
                return true;
            }
            return CategoryIndex.TryGetValue(category, out index);
        }

        private static string StateName(int code)
        {
            string name;
            if (StateNameByCode.TryGetValue((byte)code, out name)) return name;
            return "unknown(" + code + ")";
        }

        private static List<string> SupportedStates(ChaControl cha, int index)
        {
            var result = new List<string>();
            try
            {
                var dict = cha.GetClothesStateKind(index);
                if (dict != null) result = dict.Keys.OrderBy(k => k).Select(k => StateName(k)).ToList();
            }
            catch (Exception ex)
            {
                KKStudioSocketPlugin.Logger.LogWarning("SupportedStates failed: " + ex.Message);
            }
            return result;
        }

        private static byte[] SnapStates(ChaFileStatus status)
        {
            if (status == null || status.clothesState == null) return new byte[0];
            return (byte[])status.clothesState.Clone();
        }

        private static List<string> NewCategories(byte[] before, byte[] after)
        {
            var changed = new List<string>();
            var len = Math.Max(before.Length, after.Length);
            for (var i = 0; i < len && i < CategoryNames.Length; i++)
            {
                var b = i < before.Length ? before[i] : (byte)0;
                var a = i < after.Length ? after[i] : (byte)0;
                if (a != b) changed.Add(CategoryNames[i]);
            }
            return changed;
        }

        private static string CoordinateName(int code)
        {
            switch (code)
            {
                case 0: return "School01";
                case 1: return "School02";
                case 2: return "Gym";
                case 3: return "Swim";
                case 4: return "Club";
                case 5: return "Plain";
                case 6: return "Pajamas";
                default: return "Unknown";
            }
        }

        private void SendError(string code, string message)
        {
            SendError(code, message, null);
        }

        private void SendError(string code, string message, object data)
        {
            var payload = new Dictionary<string, object>();
            payload["type"] = "error";
            payload["code"] = code;
            payload["message"] = message;
            if (data != null) payload["data"] = data;
            Send(JsonConvert.SerializeObject(payload));
        }
    }
}
