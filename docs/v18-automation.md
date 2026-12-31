# StudioPlus 1.8.1 automation

Start with `studio_capabilities`, `studio_status` and a checkpoint. Use live Studio IDs in place of the example IDs. Positions are world XYZ and rotations are Euler degrees. Creation, motion and pose changes have no combined undo entry. Check `partialMutation` on failure.

## Block a café conversation

1. Inspect the map and characters. Try `arrange_characters` with `{"ids":[7,8,9],"layout":"semicircle","center":[0,0,0],"faceCenter":true}`. A line, arc (90°), semicircle, circle, triangle or grid uses a spacing derived from horizontal bounds. A supplied spacing is a minimum. A supplied radius takes precedence on curved layouts. Check overlap warnings.
2. Preview a chair drop with `snap_to_ground` and `{"objectId":20,"dryRun":true,"fallbackToPlane":true,"planeY":0}`. The downward ray starts at the bounds center and ignores triggers, the object's own hierarchy, characters and Studio guides. The default range extends 100 units below the bounds. The first external solid wins, including furniture. On a miss the default reference plane is world Y=0. The plane can raise or lower the object independently of ray range. In either case the bottom of the bounds ends at surface Y plus `offset`. Set `fallbackToPlane:false` to leave a miss in place. Preview returns `to`, `snapped:false` and `wouldUseFallback`. Omit dryRun to apply. Plane placement returns `fallbackUsed:true`, null hit and collider, and a warning.
3. Finish any animation snapshot and pause MMDD. Use `character_sit` with `{"characterId":7,"seat":{"objectId":20,"height":0.52}}`. Height is absolute world Y. Without an override the highest point of a chair may be its back. A measured surface such as `{"position":[0,0.52,1],"rotation":[0,180,0]}` gives direct control over the pelvis and yaw. Optional leftHand and rightHand are world XYZ targets. Check applied and skipped channels. Inspect the actual pose after IK settles and refine with `set_ik_target`. Repeat for the second actor.
4. Use `character_navigate` with `{"characterId":9,"destination":[2,0,1],"options":{"speed":1,"cellSize":0.25,"clearance":0.05,"stepHeight":0.2}}`. The planner ignores boxes ending at or below the actor's bounds minimum Y plus `stepHeight` (default 0.2, range 0–2). This filter keeps the walk level. Higher values can hide low props. `PATH_BLOCKED` lists the IDs and names of all expanded obstacles covering the start or destination cell. The destination stays exact. Map walls, stairs and moving obstacles require manual review. Cancel with `character_follow_path` and an empty points array. Group placement, seating and an applied snap cancel previous root walks for affected characters.

## Compose and check the shots

Pass this argument object to `batch_execute`. Substitute the actual character IDs. Both actors should be facing each other.

```json
{
  "operations": [
    {
      "tool": "camera_shot_reverse_shot",
      "ref": "pair",
      "args": {"actorA":7,"actorB":8,"options":{"shotSize":"bust","shoulder":"right"}}
    },
    {"tool":"camera_switch","args":{"cameraId":"$pair.cameraIds.0"}},
    {"tool":"scene_validate","args":{"checks":["framing","camera","visibility"]}},
    {"tool":"camera_switch","args":{"cameraId":"$pair.cameraIds.1"}},
    {"tool":"scene_validate","args":{}}
  ]
}
```

The first camera frames A over B. The second frames B using A's shoulder on the same side of the axis. Preview with `createCameras:false` before updating uniquely named SHOT_A and SHOT_B. `switchCamera:true` selects A after creation. Choose `closeUp`, `bust` (default), `medium` or `wide`. Automatic distance and vertical FOV use head and shoulder landmarks, actor spacing and render aspect. Optional `height` fixes world camera Y and `fov` fixes vertical degrees. Writing a forced FOV requires KK_SaveCameraObjectFov. Without the adapter creation uses inherited FOV with a warning. Preview can still compute the automatic lens.

Inspect `shotA` and `shotB`. Each reports estimated fractions of the frame. `headroom` measures space above the crown (target 0.15), `subjectHeadCoverage` measures head height, `foregroundCoverage` estimates width from the foreground edge, and `shoulderHeight` measures the shoulder rim from the bottom (target 0.30). Check `warnings` for clipping, face overlap or foreground above 0.35. Hair, costumes, accessories and custom target bones can change the visible result.

Validation uses renderer boxes, a 3% framing margin, world Y=0 and the nearest foreground box on the ray to each character center. Expect partial frames in intentional close-ups. Use `capture_frame` for visual confirmation. Check `data.summary.ok` separately from command success.

## Camera travel and capture

Create a stopped path with `camera_path_create`.

```json
{
  "points": [[0,1.6,-5], {"position":[1,1.5,-3]}, [0.7,1.4,-2]],
  "duration":8,
  "easing":"easeInOut",
  "lookAt":{"objectId":7,"bone":"head"},
  "cameraName":"CAFE_MOVE"
}
```

Use the returned pathId in `camera_path_play`. Playback restarts at zero, selects the generated camera and advances in LateUpdate. Linear advances the spline parameter uniformly, cubic uses t³ and easeInOut uses smoothstep. Segment lengths affect travel speed. A loop closes through the last and first points. Without lookAt the camera follows the tangent. Use `camera_path_status`, `camera_path_stop` and `camera_path_delete`. Stop holds the pose. Delete removes the generated camera and requires detached children. Path handles expire on scene changes. Saved camera objects have no saved spline controller.

For reproducible sampling, start the path immediately before capture and keep it playing. Each synchronized seek evaluates the active path at absolute source seconds times playback speed, wrapping or clamping to its duration. Normal playback resumes after sampling. A standalone `timeline_seek` does not drive the path. Avoid competing tracks on the same camera. Walks, physics and unscripted motion still depend on Unity frames. Key the walk in Timeline for repeatable exports.

For an eight-second sequence, verify Timeline duration, choose an unused output prefix and call `render_sequence`.

```json
{"outputDir":"C:/Shots/Cafe","start":0,"end":8,"fps":30,"width":1280,"height":720,"source":"timeline","prefix":"cafe_"}
```

Watch `operation_status` with the returned operationId. A complete run writes cafe_000000.png through cafe_000239.png. `operation_cancel` stops between steps. Existing files are protected and completed frames remain. MMDD requires an initialized Director and samples its native clock. For MP4 use `video_export` separately. Camera switches in a batch happen on execution. They do not create timed cuts. For hard cuts render separate ranges with the desired camera selected.

After saving, `scene_dependencies` accepts a simple scene PNG filename. It reads a supported scene KKEx v3 dictionary and compares known owners with the BepInEx registry. Unknown keys may be custom identifiers. This check cannot establish zipmod or embedded card completeness.
