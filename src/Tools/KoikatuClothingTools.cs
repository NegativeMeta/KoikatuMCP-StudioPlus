using System.ComponentModel;
using System.Text.Json;
using KoikatuMCP.Services;
using KKStudioSocket.Models.Requests;
using ModelContextProtocol.Server;

namespace KoikatuMCP.Tools;

[McpServerToolType]
public static class KoikatuClothingTools
{
    [McpServerTool, Description("Read a character's clothing: 9 physical categories (top, bottom, bra, panties, gloves, pantyhose, socks, shoes_inner, shoes_outer) with present/state/supportedStates, plus accessories and shoesType. objectId is the character ID from the Studio scene tree.")]
    public static Task<string> GetClothing(
        WebSocketService webSocketService,
        int objectId,
        [Description("Also list accessory slots with present/visible (default true)")] bool includeAccessories = true) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "get",
            objectId = objectId,
            includeAccessories = includeAccessories
        }, 10000);

    [McpServerTool, Description("Change one clothing category's state on a character. category: top|bottom|bra|panties|gloves|pantyhose|socks|shoes|shoes_inner|shoes_outer (shoes = the active shoes type). state: wear|half|half2|off (only states listed in supportedStates are accepted). Flags categories changed indirectly by the game.")]
    public static Task<string> SetClothingState(
        WebSocketService webSocketService,
        int objectId,
        [Description("Category: top, bottom, bra, panties, gloves, pantyhose, socks, shoes, shoes_inner, shoes_outer")] string category,
        [Description("State: wear, half, half2, off")] string state,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "set",
            objectId = objectId,
            category = category,
            state = state,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    [McpServerTool, Description("Set all clothing categories on a character to wear or off. Optionally apply the same state to all accessories.")]
    public static Task<string> SetClothingAll(
        WebSocketService webSocketService,
        int objectId,
        [Description("wear or off")] string state,
        [Description("Also show/hide all accessories (default false)")] bool includeAccessories = false,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "set_all",
            objectId = objectId,
            state = state,
            includeAccessories = includeAccessories,
            expectedSceneRevision = expectedSceneRevision
        }, 15000);

    [McpServerTool, Description("Show or hide an accessory slot on a character (slot number), or all occupied accessory slots with all=true. slot and all are mutually exclusive.")]
    public static Task<string> SetAccessoryVisibility(
        WebSocketService webSocketService,
        int objectId,
        [Description("Accessory slot index (0-based); omit when using all=true")] int? slot = null,
        [Description("Apply to every occupied accessory slot")] bool? all = null,
        [Description("true to show, false to hide (default true)")] bool visible = true,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "accessory",
            objectId = objectId,
            slot = slot,
            all = all,
            visible = visible,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    [McpServerTool, Description("Apply a clothing preset to a character in one call: preset 'dressed' | 'nude' | 'underwear' | 'topless' | 'bottomless' | 'half', or a custom states map {category: state} (e.g. {\"top\":\"off\",\"panties\":\"half\"}). Unsupported or missing categories are skipped and reported. Returns applied {category: state}, skipped [{category, reason}] and changedCategories.")]
    public static Task<string> SetClothingPreset(
        WebSocketService webSocketService,
        int objectId,
        [Description("Preset name: dressed, nude, underwear, topless, bottomless, half")] string? preset = null,
        [Description("Custom map {category: state} (overrides preset)")] Dictionary<string, string>? states = null,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "preset",
            objectId = objectId,
            preset = preset,
            states = states,
            expectedSceneRevision = expectedSceneRevision
        }, 15000);

    [McpServerTool, Description("List the character's 7 outfit coordinates (0 School01, 1 School02, 2 Gym, 3 Swim, 4 Club, 5 Plain, 6 Pajamas) with custom coordinateName and which one is active.")]
    public static Task<string> ListCoordinates(
        WebSocketService webSocketService,
        int objectId) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "coordinates",
            objectId = objectId
        }, 10000);

    [McpServerTool, Description("Switch the character's outfit coordinate (via Studio's native SetCoordinateInfo: ChangeCoordinateType + Reload). coordinate = name (School01, School02, Gym, Swim, Club, Plain, Pajamas; also accepts 'school'/'gym'/'swim'/'club'/'plain'/'pajamas' case-insensitively where exact) or index 0-6. Optional resetClothes=true sets all clothing states to wear afterwards. Returns previous/current coordinate, changed, clothesReset and warnings.")]
    public static Task<string> SetCoordinate(
        WebSocketService webSocketService,
        int objectId,
        [Description("Coordinate name (School01, School02, Gym, Swim, Club, Plain, Pajamas) or index 0-6")] string coordinate,
        [Description("Force the change even if already active (default false)")] bool force = false,
        [Description("After switching, set all clothes to wear (default false)")] bool resetClothes = false,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "coordinate",
            objectId = objectId,
            coordinate = coordinate,
            force = force,
            resetClothes = resetClothes,
            expectedSceneRevision = expectedSceneRevision
        }, 20000);

    [McpServerTool, Description("List the character's accessory slots in detail (20 vanilla slots plus extended slots added by MoreAccessories when the card uses them). Per slot: present, visible, extended, type/id, item name, parentKey, defaultParentKey, noShake, partsOfHead, hideCategory, stored transform (move/rotation/scale in the game's maker units for correct-set 0) and the live transform of the accessory object. Empty slots are omitted unless includeEmpty=true.")]
    public static Task<string> ListAccessories(
        WebSocketService webSocketService,
        int objectId,
        [Description("Include empty slots too (default false: only present accessories)")] bool includeEmpty = false) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "accessories",
            objectId = objectId,
            includeEmpty = includeEmpty
        }, 10000);

    [McpServerTool, Description("Change an accessory's attach parent via ChaControl.ChangeAccessoryParent(slot, parentKey). parentKey is one of the accessory-parent keys reported by list_accessories (parentKey/defaultParentKey, e.g. 'a_n_headside', 'a_n_neck', 'a_n_hair_pin', 'a_n_hair_twin_R'), 'none' to attach to the root, or 'default' for the item's own default parent. The plugin reads the parent back and returns ACCESSORY_PARENT_INVALID when the item does not accept that key. Edits are synced into the coordinate so they persist in saved scenes.")]
    public static Task<string> SetAccessoryParent(
        WebSocketService webSocketService,
        int objectId,
        [Description("Accessory slot index")] int slot,
        [Description("Parent key (bone name), 'none' for root, or 'default'")] string parentKey,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "accessory_parent",
            objectId = objectId,
            slot = slot,
            parentKey = parentKey,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    [McpServerTool, Description("Move, rotate or scale an accessory. Units match the game's accessory panel and are stored in the card parts (addMove[0, pos/rot/scl]): move -100..100 (localPosition = move*0.01, clamped by the game), rotation in degrees (0..360), scale 0.01..100 (1.0 = original size; the game clamps above 100). Pass only the vectors you want to change, each [x,y,z]. Resets a vector by sending its identity values (move [0,0,0], rotation [0,0,0], scale [1,1,1]). Edits are synced with AssignCoordinate so they persist in saved scenes; returns stored values, the live transform, persistedToCoordinate and warnings.")]
    public static Task<string> SetAccessoryTransform(
        WebSocketService webSocketService,
        int objectId,
        [Description("Accessory slot index")] int slot,
        [Description("Optional [x,y,z] move in maker units (-100..100)")] float[]? move = null,
        [Description("Optional [x,y,z] rotation in degrees")] float[]? rotation = null,
        [Description("Optional [x,y,z] scale (100 = original size)")] float[]? scale = null,
        [Description("Optional: refuse to change if the scene revision differs from this value")] int? expectedSceneRevision = null) =>
        Send(webSocketService, new ClothingCommand
        {
            type = "clothing",
            command = "accessory_transform",
            objectId = objectId,
            slot = slot,
            move = move,
            rotation = rotation,
            scale = scale,
            expectedSceneRevision = expectedSceneRevision
        }, 10000);

    private static async Task<string> Send(WebSocketService service, ClothingCommand request, int timeoutMs)
    {
        try
        {
            return await service.SendRequestAsync<ClothingCommand, string>(request, timeoutMs)
                ?? JsonSerializer.Serialize(new { type = "error", message = "Empty clothing response." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { type = "error", message = ex.Message });
        }
    }
}
