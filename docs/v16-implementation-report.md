# Versión 1.6 — Movimiento y vídeo

Estado: implementación de Astra (Codex) completada en el árbol de trabajo; la sesión de Codex se cortó por **créditos agotados del workspace** justo durante la compilación final, así que la compilación, publicación, despliegue, pruebas en vivo y este informe se cerraron desde Hermes.

## Tools nuevas (33) → 155 en total

### Rutas y caminar (`KoikatuMovementTools.cs`)
- `route_create(name, points=[{position, speed?, easing?}], loop?, orient?)` → `routeId` (OCIRoute).
- `route_get(routeId)`, `route_update_point(routeId, index, position?, speed?, easing?)`, `route_attach(routeId, objectId, keepWorld?)`, `route_play(routeId)`, `route_stop(routeId)`.
- `character_walk_to(characterId, destination, speed?, animation?, faceDirection?, endAnimation?)`.
- `character_follow_path(characterId, points, speed?, loop?)`.
- `camera_follow(target: TargetRef, offset?, smoothing?, enabled?)`.

### Timeline (`KoikatuTimelineTools.cs`, `TimelineAdapter.cs`)
- `timeline_status()`, `timeline_tracks()`, `timeline_create_track(target, property)`, `timeline_set_keyframe(trackId, time, value, interpolation?)`, `timeline_set_keyframes(trackId, keys)`, `timeline_seek(time)`, `timeline_play(start?, end?, loop?)`, `timeline_pause()`, `timeline_delete_keyframe(trackId, time)`.
- Edición de keyframes soportada vía reflexión sobre Timeline 1.6 (`editingSupported: true`).

### MMDD por personaje (`KoikatuMmddTools.cs`, `mmdd_mcp_bridge.py`)
- `mmdd_load_motion(characterId, path, replace?, enabled?)`, `mmdd_load_morph(characterId, path)`, `mmdd_motion_list()`, `mmdd_motion_set(characterId, enabled?, speed?, delay?)`, `mmdd_remove_motion(characterId)`, `mmdd_set_range(startFrame, endFrame)`, `mmdd_load_audio(...)`.
- Requieren MMD Director abierto (`MMDD_NOT_INITIALIZED` si no).

### Vídeo (`KoikatuVideoTools.cs`, `VideoExportAdapter.cs`, `FrameSynchronizationService.cs`)
- `capture_at_time(source="timeline|mmdd", time?, frame?, width?, height?)` → PNG.
- `video_export(outputPath, source, start, end, fps, width, height)` → `operationId`; exportación asíncrona con `OperationRegistry`.
- `video_status()`, `video_cancel()`.

### Audio (`KoikatuAudioTools.cs`)
- `audio_catalog()` (BGM, ambientes, etc.), `sound_source_create(name, path, position?)`, `sound_source_set(objectId, volume?, loop?)`, `audio_play(objectId)`.
- Si la API nativa de SoundSource no está disponible en HF4.2, devuelve `CAPABILITY_UNAVAILABLE` (documentado en el código).

## Pruebas en vivo (CharaStudio, `[COM3D] Town` + Korone)

| Prueba | Resultado |
|---|---|
| `tools/list` | 155 tools; las 122 previas siguen |
| `route_create` / `route_get` / `route_update_point` | OK (`routeId 129`, 3 puntos, speed/easing leídos) |
| `route_attach(129, 0)` → `route_play` → `route_stop` | OK; el árbol muestra el personaje como hijo de la ruta; `playing: true` mientras corre |
| `character_walk_to(0, [0.4,0,0.3], speed=1.0, animation=Walking 1)` | OK (`moving: true`) |
| `camera_follow(target={0, "head"}, offset=[0,0.9,2.6], smoothing=0.25)` y `enabled=false` | OK |
| `timeline_status` | `editingSupported: true`, `duration: 10.0` |
| `timeline_create_track(0, "position")` | OK → `trackId 63a6…`, `model: guideObjectPos` |
| `timeline_set_keyframe(trackId falso)` | `TRACK_NOT_FOUND` (validación correcta) |
| `timeline_seek(0.5)` / `timeline_play` / `timeline_pause` | OK (`isPlaying` alterna, `time` avanza) |
| `capture_at_time(source="timeline", time=0, 640x360)` | PNG devuelto (`v16_capture_at_time.png`) |
| `video_export("…/v16_test.mp4", source="timeline", 0→1 s, 24 fps, 640x360)` | OK en 1.8 s → archivo real: `h264 640x360 24 fps 24 frames 1.0 s 140,506 B` |
| `audio_catalog` | OK (lista de BGM con ids/nombres) |
| `mmdd_motion_list` / `mmdd_set_range` | `MMDD_NOT_INITIALIZED` (esperado sin MMD Director) |

## Compilación y tests
- Plugin Release: 0 errores / 0 advertencias (`KK_KKStudioSocket.dll` 552,448 B, sha256 `B6860705C4565709ED07C11B5BB759EEF98B9811D6C55D74B37BF8274FB1D136`).
- `dotnet publish` win-x64 single-file a `dist-studioplus` OK.
- `tests/ToolContracts`: "Found 155 unique tools. All MCP contract checks passed." (incluye simulación de vídeo de 150 frames, rutas/walk/follow, Timeline, MMDD, batch, etc.).

## Observaciones y pendientes
- En `route_create` el punto 0 volvió con la posición del objeto ruta (`(-0.0, 1.236, -0.025)`) en lugar de la posición enviada; el resto de puntos sí tomó las enviadas. Revisar si el punto 0 es el origen de la ruta o si conviene moverlo con `route_update_point(0, …)`.
- Los avisos y la naturaleza temporal de `camera_follow` (no persiste) están documentados en la tool.
- MMDD (motions/morphs/range/audio) quedó sin validar en runtime por no haber abierto MMD Director; la lógica reutiliza el bridge existente y los chequeos de contrato.
- `audio_play`/`sound_source_*` solo se validó el catálogo en vivo (no se probó reproducción con archivo).
