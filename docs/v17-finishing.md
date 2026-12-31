# StudioPlus 1.7 finishing tools

Use `studio_capabilities()` first. Check the live `adapterCompatible` flags for MaterialEditor, MoreAccessories, KK_FKIK and NodesConstraints. A DLL on disk alone cannot confirm that the corresponding Studio controller is ready.

## Characters and outfits

1. Call `list_character_cards` with a relative folder, optional path search and a page size of 1–200. The sex filter uses the top directory. Check `character_card_info` for the actual card identity. `character_card_preview` returns a path and dimensions only.
2. Save a `scene_checkpoint` before replacing a character. Finish pending motion control first. `character_replace` requires matching sex and defaults to reapplying transforms, matching FK and IK guides, hand poses and the native clip. A false flag leaves the corresponding native result untouched. Inspect warnings and compare `character_info` before and after replacement.
3. Use `accessory_catalog` to find numeric category and item IDs. Slots and color channels are zero-based. Adding to an occupied slot fails. Use `accessory_replace` to replace it. Slots above 19 require MoreAccessories. Save to a new name using `coordinate_save`. Loading an outfit replaces the active coordinate.
4. Inspect `physics_get` again after outfit, pose or animation changes. `physics_set` affects selected groups only. `physics_reset` resets particles and restores the original switches recorded for live components, respecting FK. `physics_settle` waits for Unity frames and cannot force paused dynamics to run.

## Materials and constraints

Use `item_properties_get` to check supported native channels. `item_material_set` accepts RGB or RGBA arrays in [0,1], nonnegative power and width, and a panel PNG under `UserData/bg`.

For MaterialEditor, copy both names from `material_list`. Check `material_properties` for recognized properties and loaded shader names. `material_set` accepts numbers for Float, RGB(A) for Color and four numbers for Vector. Edits require a uniquely named material across the target hierarchy. Check the property list again after `material_shader_set`.

Use `constraint_list` to refresh IDs after a scene change. `constraint_update` toggles position, rotation and scale independently and retains existing offsets. At least one channel must remain enabled. A newly enabled channel can move the target.

## Reusable batches

Pass the following arguments to `scene_template_save` to create a session template.

```json
{
  "name": "place_actor",
  "operations": [
    {"tool": "add_character", "ref": "actor", "args": {"path": "{{card}}", "sex": "{{sex}}"}},
    {"tool": "update_transform", "args": {"objectId": "$actor.objectId", "position": "{{point}}"}},
    {"tool": "character_info", "args": {"characterId": "$actor.objectId"}}
  ]
}
```

Call `scene_template_apply` with the absolute path returned by the catalog and a matching sex. Replace the illustrative path below.

```json
{
  "template": "place_actor",
  "bindings": {"card": "C:/Game/UserData/chara/female/actor.png", "sex": "female", "point": [0, 0, 1]}
}
```

A binding replaces a whole JSON value. A result reference reads a previous step. Application validates arguments first, then executes the normal stop-on-error batch. Earlier edits can remain if a later step fails. Templates are kept in memory until plugin shutdown.

## History and recovery

Studio shares one undo stack with the UI. Inspect `history_status` before calling `undo` or `redo`. Each call processes up to 100 entries, stopping at the end of the stack.

| Operations | Native history |
| --- | --- |
| `add_item`, `add_light` | Studio's own creation commands, including in batches. |
| `update_transform`, `update_color`, `hierarchy_attach`, `hierarchy_detach` | Direct calls push reversible edits after success. Batch and template steps skip these pushes. |
| Other direct edits, including cards, outfits, physics, constraints, shader edits, deletion and imports | No added undo entry. Studio and other plugins can make their own changes to the stacks. |
| `route_create`, Studio scene initialization | Native calls can clear history. |

Atomic batch rollback remains limited to transforms. Missing objects or destroyed parent nodes can prevent a native entry from replaying. Use checkpoints for multi-step work and changes outside the stacks. Keep the returned `checkpointId`. Restoring it replaces the current scene after a recovery backup and requires user confirmation. An import merges an existing scene file, defaults to a recovery backup, and accepts `expectedSceneRevision`. Refresh the tree, revisions and transient IDs after either operation.
