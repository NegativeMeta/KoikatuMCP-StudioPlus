# Versión 1.3 — Cámara y composición

Revisión del 30 de diciembre de 2026 sobre `a6c33d4`. El inventario MCP contiene **73 herramientas únicas**. Se conservan los 58 nombres de la sección 2.1 de `astra_gap_plan.md` y se añaden 15. La revisión del diff y de los archivos nuevos cubrió la sección 8 para 1.3, P0.1, P0.3, las correcciones de P0.4 y la captura sincronizada de P1.7.

**El ejecutable nuevo está en `dist-studioplus/obj/check/KoikatuMCP.exe`.** El de la raíz de `dist-studioplus` sigue siendo el anterior porque Windows lo encontró en uso.

## Contratos nuevos

En las firmas, `?` indica un parámetro opcional y `vec3` equivale a tres números finitos XYZ. Los ángulos y el FOV vertical se expresan en grados. Los identificadores son enteros del árbol de Studio.

### Cámara · 7

```text
camera_get_state()
camera_set_orbit(target: vec3, rotation: vec3, distance: float, fov?: float)
camera_set_world(position: vec3, lookAt?: vec3, rotation?: vec3, fov?: float, roll?: float)
camera_object_get(cameraId: int)
camera_object_set(cameraId: int, position?: vec3, rotation?: vec3, fov?: float)
camera_frame_character(characterId: int, framing: string, angle?: string = "front", fov?: float, margin?: float = 0.1)
camera_over_shoulder(foregroundId: int, targetId: int, shoulder: string, offset?: vec3, fov?: float, targetBone?: string = "head")
```

`CameraCommandHandler` recibe el tipo `camera` y el nombre sin el prefijo `camera_`. Se corrigió la obligatoriedad de `framing`, `targetId` y `shoulder`. El cambio de cámara objeto requiere al menos una propiedad.

### Consultas espaciales · 7

```text
object_get(objectId: int, include?: string[] = ["world"])
get_world_transform(objectId: int)
get_bone_transform(characterId: int, bone: string, space?: string = "world")
get_character_landmarks(characterId: int, landmarks?: string[])
get_bounds(objectId: int, includeChildren?: bool = true)
world_to_screen(positions: vec3[], cameraId?: int)
measure_distance(from: TargetRef, to: TargetRef)
```

`SpatialCommandHandler` agrupa las siete consultas bajo el tipo `spatial`, con el mismo nombre que en MCP. Así se distingue `spatial/object_get` de `camera/object_get`. El plugin encola estas consultas en el hilo principal. `include` admite `world`, `local`, `bounds` y `children`. Una lista vacía devuelve solo metadatos. El espacio local es relativo al padre de Unity.

### Captura · 1

```text
capture_frame(width?: int = 854, height?: int = 480, waitFrames?: int = 1, hideUI?: bool = true, mark?: bool = false)
```

`ScreenshotCommandHandler` espera de 0 a 300 fotogramas adicionales y después `WaitForEndOfFrame`, incluso con cero. Comprueba la revisión de escena y rechaza capturas simultáneas. Con UI oculta usa `CreatePngScreen`. Con UI visible lee la pantalla y remuestrea la imagen al tamaño solicitado. La marca opcional usa el elemento `imageCap` de Studio y restaura su estado al terminar. El resultado MCP es una imagen PNG.

## Contratos anteriores revisados

```text
update_color(objectId: int, color?: float[], colorIndex?: int = 0, alpha?: float)
update_light(objectId: int, intensity?: float, range?: float, spotAngle?: float, enable?: bool, color?: float[])
screenshot(width?: int = 854, height?: int = 480, transparency?: bool = false, mark?: bool = true)
camera_setview(position?: vec3, rotation?: vec3, fov?: float)
camera_getview()
camera_switch(cameraId: int)
camera_free()
```

- `update_color` expone el índice 0–7 y la opacidad global independiente del componente A. `update_light` añade el color al final para preservar los parámetros previos. Ambos validan RGB o RGBA en [0, 1]. La intensidad sigue limitada por el handler a 0,1–2. El rango se limita a 0,5–100 para focos y 0,1–100 para otras luces. El ángulo de 1–179 solo se aplica a focos.
- `screenshot` sigue siendo inmediata. Se documentaron los valores efectivos del plugin, incluidos 854 × 480 y la marca activada.
- `camera_setview` conserva la distancia y usa el pivote relativo a la base. `camera_getview` distingue ese pivote de la posición mundial de renderizado. `camera_switch` y `camera_free` utilizan el selector nativo y comprueban la selección final.
- Las nuevas consultas y operaciones de cámara devuelven texto JSON con `type` y `data`. Los errores de las herramientas revisadas conservan `type="error"`, `code` y `message`, incluidos los fallos de transporte. Los éxitos anteriores conservan texto o imagen. El formato general de revisiones y tiempos de la sección 7.4 queda para 1.4.

## Decisiones de implementación

**Órbita y posición mundial.** Se contrastó el código con el IL local de `CameraControl.Export`, `Import` y `CameraUpdate`. La órbita guarda el pivote en `data.pos`, la rotación en `data.rotate` y el desplazamiento en `(0, 0, -distance)`. La distancia es positiva. Se convierte el pivote y la rotación a la base de Studio cuando existe `transBase`. Se respetan los límites activos de Studio y se valida FOV entre 1 y 179. El estado lee la posición y rotación efectivas de `mainCmaera`, junto con pivote, rotación orbital, distancia, desplazamiento, FOV, plano cercano, proyección, modo e ID activo.

`camera_set_world` calcula el pivote sumando a la posición el vector frontal por la distancia. Con `lookAt` deduce orientación y distancia. Sin él conserva la distancia orbital, con respaldo de una unidad si es cero, y acepta una rotación explícita. Se excluye combinar `lookAt` y `rotation`. El giro `roll` se suma sobre el eje óptico. Las nuevas operaciones de órbita requieren cámara libre y devuelven `CAMERA_OBJECT_ACTIVE` si hay una cámara objeto activa.

**FOV por cámara objeto.** La pose mundial se aplica mediante la guía de Studio. El adaptador busca el diccionario de `KK_SaveCameraObjectFov` en cada operación para tolerar recargas. El FOV activo se lee del render. Para una cámara inactiva se informa si es almacenado o heredado. Las escrituras de FOV y la lectura de cámaras inactivas necesitan el plugin compatible. Se puede consultar la pose sola con `get_world_transform`. El selector se usa antes de recurrir a `ChangeCamera` para que el plugin detecte la cámara anterior. Se verificaron estáticamente el identificador del plugin, sus métodos y el selector.

**Landmarks y encuadre.** Se indexan huesos FK, referencias de personaje y transformaciones del esqueleto por consulta. Se aceptan nombres reales y alias sin distinguir mayúsculas. La consulta colectiva informa de los ausentes en `missing`. El encuadre deriva la orientación de los hombros y ajusta la distancia según profundidad, aspecto, FOV, plano cercano y margen por borde en [0, 0,5). Los planos `face`, `bust` y `waist` usan puntos anatómicos y estimaciones. `full` usa las ocho esquinas de los límites de renderizadores habilitados, excluyendo otros objetos anidados. Los ángulos son `front`, `side` y `back`. El plano sobre el hombro usa `left` o `right`, un desplazamiento en ejes del torso y el hueso del segundo personaje.

**Referencias y proyección.** `TargetRef` exige `objectId` y admite `bone` y `offset`. Por ejemplo, `{"objectId":12,"bone":"cf_j_head","offset":[0,0.05,0]}`. Se transforma el desplazamiento desde el espacio local del hueso o raíz mediante `TransformPoint` y se mide la distancia euclídea mundial. La proyección devuelve píxeles desde abajo a la izquierda, profundidad y pertenencia al encuadre, sin comprobar oclusiones. Una cámara alternativa se simula con su pose y FOV sin cambiar la selección.

## Archivos tocados

| Directorio | Archivos |
|---|---|
| `src/Tools` | `KoikatuCameraTools.cs`, `KoikatuSpatialTools.cs` (nuevo), `KoikatuScreenshotTools.cs`, `KoikatuStudioTools.cs` |
| `src/Models` y `src/Services` | `Requests.cs`, `Responses.cs`, `WebSocketService.cs` |
| `extensions/KKStudioSocket/src/KKStudioSocket.Core` | `AssemblyInfo.cs`, `KKStudioSocketPlugin.cs`, `KKStudioSocket.Core.projitems` |
| `Core/Commands` | `BaseCommandHandler.cs`, `CameraCommandHandler.cs`, `SpatialCommandHandler.cs` (nuevo), `ScreenshotCommandHandler.cs`, `UpdateCommandHandler.cs` |
| `Core/Models` | `Requests.cs`, `Responses.cs` |
| `Core/Services` y `Core/Integrations` | Nuevos `CameraStateService.cs`, `CameraFramingService.cs`, `TransformResolver.cs` y `CameraFovAdapter.cs` |
| `tests/ToolContracts` | Nuevos `Program.cs` y `ToolContracts.csproj` |
| `docs` | `v13-implementation-report.md` |

En la tabla, `Core` abrevia el directorio `KKStudioSocket.Core`.

## Compilación y pruebas

Se usó el SDK .NET 8.0.428 de `%USERPROFILE%\.dotnet` en Release.

| Verificación | Resultado |
|---|---|
| Plugin local con referencias de Koikatsu HF4.2 y `nuget.local.config` | 0 errores y 0 advertencias. `dist-studioplus/game-plugin/KK_KKStudioSocket.dll` y `dist-studioplus/obj/preflight/KK_KKStudioSocket.dll` tienen el mismo SHA-256. |
| Publicación MCP win-x64 autocontenida con `PublishSingleFile=true` | La compilación terminó. `GenerateBundle` falló con MSB4018 al sobrescribir el EXE en uso. Se repitió con `--no-restore -o ./dist-studioplus/obj/check` y se publicó correctamente el EXE de 97 385 691 bytes. NU1900 indica que NuGet no pudo consultar vulnerabilidades. |
| `dotnet run --project tests/ToolContracts/ToolContracts.csproj -c Release --no-restore` | Pasó. Se inspeccionaron los esquemas con el SDK MCP, los 58 nombres originales, 73 nombres únicos, parámetros y obligatoriedad de 22 firmas, valores de captura y deserialización de `TargetRef`. Sin host ni conexiones. |
| `python.exe -B -m unittest discover -s tests -v` | 3 de 3 pruebas del catálogo de animaciones pasaron. |
| `git diff --check` | Sin errores de espacios en el diff de archivos rastreados. |

## Pendiente en ejecución

1. Medir la posición real tras varios fotogramas con distancias cortas, base transformada, límites activos y posibles controladores externos como MMDD.
2. Alternar dos cámaras con FOV distintos, volver a cámara libre, guardar y recargar la escena. Comprobar también la pose de cámaras con padre.
3. Contrastar landmarks, proyecciones y márgenes con personajes modificados, poses inclinadas y distintas relaciones de aspecto. Revisar visualmente ambos hombros y posibles oclusiones.
4. Comprobar colores, opacidad y luces en materiales reales. Comparar PNG tras cambios de cámara o animación con esperas de 0 y 1, con y sin UI, marca y cambio de escena durante la espera.

La captura sincroniza el final del fotograma. La evaluación por tiempo de Timeline/MMDD, VideoExport y las funciones ampliadas de iluminación quedan fuera del alcance de 1.3. No se inició el servidor MCP ni CharaStudio, no se desplegó al juego y no se hizo commit ni push.
