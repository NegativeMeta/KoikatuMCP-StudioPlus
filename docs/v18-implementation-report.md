# Versión 1.8 — P3 Automatización avanzada

Base de trabajo en `main`, revisión `7abebe6`. Se implementaron los nueve bloques A–I con **13 herramientas nuevas**. El inventario pasa de 188 a **201 herramientas** y de 169 a **181 rutas de batch**. Se mantienen las firmas anteriores. La compilación y los contratos pasaron sin ejecutar Studio ni el servidor. La aceptación visual de §9 sigue pendiente.

La [guía de uso](v18-automation.md) incluye ejemplos para sentar a los interlocutores, componer los dos planos, mover una cámara y exportar ocho segundos.

## Contratos nuevos

Los vectores son arrays XYZ en coordenadas mundiales y los ángulos se expresan en grados. El sufijo `?` indica un parámetro opcional. Las operaciones rápidas usan el dispatcher de Unity y se admiten en `batch_execute` y plantillas. La reproducción comienza al ejecutar el paso. El lote puede seguir antes de que termine. `render_sequence` queda fuera de batch.

```text
camera_shot_reverse_shot(actorA: int, actorB: int, options?: ShotSettings)
camera_path_create(points: ([x,y,z] | {position: vec3})[], duration: float, easing?: string, lookAt?: TargetRef, fov?: float, loop?: bool, cameraName?: string)
camera_path_play(pathId?: string, speed?: float)
camera_path_stop()
camera_path_status()
camera_path_delete(pathId?: string)
snap_to_ground(objectId: int, offset?: float, maxDistance?: float, dryRun?: bool)
arrange_characters(ids: int[], layout: string = "line", spacing?: float, radius?: float, center?: vec3, rotation?: float, faceCenter?: bool)
character_sit(characterId: int, seat: SeatSettings)
scene_validate(checks?: string[])
render_sequence(outputDir: string, start: float, end: float, fps: int, width?: int, height?: int, source: string = "timeline", prefix?: string, expectedSceneRevision?: int)
scene_dependencies(fileName: string)
character_navigate(characterId: int, destination: vec3, options?: NavigationSettings)
```

### A. Plano y contraplano

`ShotSettings` acepta `shotSize` (closeUp, bust por defecto, medium o wide), `shoulder` (left o right por defecto), `fov`, `height` como Y mundial, `createCameras=true`, `switchCamera=false` y `targetBone="head"`.

Se resuelven ambos personajes y sus landmarks antes de editar. El eje horizontal va de la cabeza de A a la de B. El hombro elegido en B determina el signo de la perpendicular común. El segundo plano usa el hombro de A del mismo lado. La anchura de hombros estima la escala del encuadre. Se informan posibles recortes y campos demasiado amplios. Los dos personajes deben ser distintos y tener separación en XZ.

Se crean o actualizan las cámaras de nombre único `SHOT_A` y `SHOT_B`. Un nombre duplicado o reservado por una trayectoria produce conflicto. El resultado incluye `cameraIds`, `shotA`, `shotB`, posiciones, rotaciones, FOV, puntos de mira, hombros, cabezas, eje y lado. Con `createCameras=false` solo se calcula la geometría y los IDs son nulos. `switchCamera=true` selecciona A y exige creación. El FOV explícito requiere el adaptador de KK_SaveCameraObjectFov al escribir. Si falta el adaptador y se omite FOV se usa el heredado con aviso.

### B. Trayectorias

Se admiten 2–256 puntos y duración positiva en segundos. La cámara se crea parada y devuelve `pathId` y `cameraId`. Play vuelve al comienzo, selecciona la cámara y sustituye la reproducción anterior. La velocidad predeterminada es 1. Stop mantiene la pose. Delete comprueba la identidad de la cámara y exige separar los hijos antes de borrarla. Al cambiar de escena se descartan referencias y estado. Las cámaras objeto que Studio guarde pueden reaparecer como cámaras estáticas. Las splines son de sesión.

Catmull-Rom usa segmentos de igual duración, extremos repetidos en trayectorias abiertas y vecinos circulares en bucle. El parámetro es lineal, cúbico o smoothstep para `linear`, `cubic` y `easeInOut`. La velocidad espacial depende de las distancias entre puntos. Se mira hacia la tangente o hacia la transformación y offset local de `lookAt`. En LateUpdate se actualizan la guía y la cámara. El IL de Studio confirmó que la cámara activa también copia la pose mediante EveryLateUpdate.

Durante captura sincronizada, el reloj de una trayectoria en reproducción usa segundos absolutos de la fuente por velocidad, con límite o bucle. Cada seek evalúa la fuente y la cámara. LateUpdate vuelve a orientar hacia el objetivo sin sumar deltaTime durante la captura. Se reanuda el reloj normal al terminar. Conviene iniciar play justo antes de la exportación, evitar pistas competidoras y comprobar el primer frame. `timeline_seek` por separado no controla la spline.

### C–F. Colocación, pose e inspección

- **Suelo.** Se lanza un rayo vertical desde el centro de los bounds, con alcance predeterminado de 100 unidades por debajo de su base. Se ordenan los impactos y se excluyen triggers y jerarquía propia. El primero puede ser mobiliario. Se mueve la raíz solo en Y y se conserva su rotación. La respuesta da `from`, `to`, `hit`, `normal`, `collider` y distancia desde el origen del rayo. Sin impacto o en vista previa devuelve `snapped:false` y motivo. Sin renderizadores se devuelve `NO_BOUNDS`.
- **Grupos.** Se validan 1–128 personajes distintos sin anidamiento mutuo. Los diseños son line, arc de 90°, semicircle, circle, triangle y grid. Se usa la huella horizontal conservadora más grande para calcular una separación mínima. Un radio explícito manda en curvas y se avisa por cada par con posible solapamiento. El centro predeterminado es el origen. La rotación es yaw y `faceCenter` orienta hacia el centro. Se devuelven `placements` y `warnings`. Reubicar un personaje cancela su caminata anterior.
- **Sentado aproximado.** `SeatSettings` exige `objectId` o `position`. Admite `rotation` XYZ de la que se usa yaw, `height` como Y absoluta y destinos mundiales opcionales `leftHand` y `rightHand`. La altura usa por defecto el máximo Y de los bounds o la Y proporcionada. Con respaldo alto conviene indicar la superficie manualmente. Se rechazan snapshots, cargas pendientes, controladores MMDD activos, reproducción MMDD y estado desconocido del guard. Se intenta la primera pose .dat o .png con sit o sitting como palabra en el nombre de archivo. Si falta o Studio la rechaza, se intentan muslos y rodillas FK. La pelvis define el desplazamiento de raíz. Se reutilizan los modos y targets IK existentes, con KK_FKIK cuando está disponible. IK nativo puede sustituir la preparación FK. Los pies se sitúan delante y usan Y=0 con aviso si falta colisión. Se informan `applied`, `skipped`, `feet` y avisos. El resultado requiere ajuste fino tras estabilizar la pose y el solver.
- **Validación de solo lectura.** Los checks predeterminados son `framing`, `ground`, `overlap`, `camera` y `visibility`. Se comprueban el frustum, las ocho esquinas con margen del 3 %, raíces o bounds por debajo de Y=0, intersecciones entre personajes, cámara dentro de bounds y posibles oclusores delante del centro del personaje. La respuesta contiene `issues[]` con código, severidad, IDs y mensaje, y `summary.ok/counts`. Los avisos también hacen que summary.ok sea falso. Los recortes intencionales y los volúmenes vacíos dentro de las cajas pueden producir avisos.

### G–I. Secuencias, dependencias y navegación

- **PNG.** Se inicia una operación `render_sequence` cancelable. Se valida la revisión opcional antes de crear el directorio absoluto. Se usan 854 × 480 por defecto, hasta 8192 o el límite de Unity, 1–240 fps y entre 1 y 1 000 000 frames. Como en vídeo se redondea la duración por fps al entero más próximo. El muestreo parte de start y avanza en pasos de 1/fps. Cada frame hace seek, espera fin de frame y captura sin UI ni marca. La respuesta da `operationId`, `frames`, `outputDir` y `pattern` con prefijo predeterminado `frame_` y seis cifras desde cero. Se crea cada archivo sin sobrescribir. Cancelar o cambiar de escena detiene el trabajo y conserva los frames escritos. El PNG y la escritura de cada archivo ocurren en el hilo principal y pueden reducir el ritmo de Studio. El socket recibe el ID al iniciar. MMDD necesita Director inicializado.
- **Dependencias.** Se inspeccionó el IL local de SceneInfo y ExtensibleSaveFormat. Se reutiliza la validación de archivo de escena y se lee el diccionario MessagePack al final del bloque KKEx v3, acotando bytes, elementos y profundidad. Se omiten los valores sin ejecutar hooks ni cargar la escena. Se comparan claves con el registro BepInEx y se reconocen propietarios de Timeline, NodesConstraints, MaterialEditor y SaveCameraObjectFov. `missing` significa propietario conocido ausente del registro, sin distinguir una instalación desactivada. Las demás claves sin coincidencia van a `unknowns`. Un bloque ilegible, incompatible o fuera de la ventana final de 32 MiB devuelve `CAPABILITY_UNAVAILABLE`. La cobertura excluye el inventario de zipmods y cards incrustadas.
- **Navegación.** `NavigationSettings` admite `speed=1`, `cellSize=0.25`, `clearance=0.05` y `faceDirection=true`. Se aplica A* de cuatro vecinos en XZ con heurística Manhattan, hasta 192 pasos de separación directa y margen de 32 celdas. Se expanden los bounds estáticos de ítems y personajes por la huella del actor. Se conservan los giros y se envían los puntos al servicio de movimiento de 1.6. Se rechazan desniveles, extremos bloqueados y rutas imposibles. Quedan fuera los muros propios del mapa, escaleras, replanteo dinámico y obstáculos móviles.

## Herramientas existentes con cambios internos

| Firma conservada | Cambio |
| --- | --- |
| `batch_execute(operations, expectedSceneRevision?, mode="stop_on_error", dryRun=false, expectedMutationRevision?)` | 12 rutas adicionales, argumentos anidados, puntos de dos formas y referencias. El modo atómico sigue limitado a update_transform. |
| `studio_capabilities()` | Añade cameraPaths, pngCapture y el formato sceneMetadata. |
| `operation_status(operationId)`, `operation_cancel(operationId)` | Progreso de secuencia y cancelación cooperativa. |
| `capture_at_time(source, time?, frame?, width?, height?)`, `video_export(outputPath, source, start, end, fps, width, height)` | El muestreo sincroniza la trayectoria activa. Se comparte la captura nativa de PNG. |

## Archivos tocados

La raíz Core de la tabla corresponde a `extensions/KKStudioSocket/src/KKStudioSocket.Core`.

| Área | Archivos |
| --- | --- |
| Servidor | `src/KoikatuMCP.csproj`, `src/Models/Requests.cs`, `src/Tools/KoikatuAutomationTools.cs`, `src/Tools/KoikatuBatchTools.cs` |
| Core | `AssemblyInfo.cs`, `KKStudioSocket.Core.projitems`, `KKStudioSocketPlugin.cs`, `Models/Requests.cs` |
| Core/Commands nuevos | `CinemaCommandHandler.cs`, `StagingCommandHandler.cs`, `SequenceCommandHandler.cs`, `NavigationCommandHandler.cs` |
| Core/Commands existentes | `IKCommandHandler.cs`, `PoseCommandHandler.cs`, `SceneCommandHandler.cs`, `ScreenshotCommandHandler.cs`, `StudioCommandHandler.cs` |
| Core/Services nuevos | `CameraPathService.cs`, `CinemaGeometry.cs`, `SeatingService.cs`, `SceneValidationService.cs`, `SceneDependencyService.cs`, `SceneMetadata.cs`, `GridPlanner.cs` |
| Core/Services existentes | `BatchCatalog.cs`, `CommandDispatcher.cs`, `FrameSynchronizationService.cs`, `OperationRegistry.cs` |
| tests/ToolContracts | `Program.cs`, `Plugin/Plugin.csproj`, `Plugin/BatchChecks.cs`, `Plugin/AutomationChecks.cs` |
| docs | `v18-automation.md`, `v18-implementation-report.md` |

## Compilación y pruebas

Se usó el SDK 8.0.428 de `%USERPROFILE%\.dotnet`. El PATH inicial solo encontraba el runtime. Se usaron paquetes en caché, auditoría NuGet desactivada y temporales dentro del repo. Se corrigió el uso de un delegado con demasiados parámetros para .NET 3.5.

```powershell
dotnet build ./extensions/KKStudioSocket/KKStudioSocket.Local.csproj -c Release "-p:GameDir=E:\Users\johin\Code_Library_Old\Koikatsu HF4.2" --configfile ./extensions/KKStudioSocket/nuget.local.config -o ./dist-studioplus/game-plugin
dotnet publish ./src/KoikatuMCP.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./dist-studioplus/obj/check
dotnet run --project tests/ToolContracts/ToolContracts.csproj -c Release --no-restore
```

| Comprobación final | Resultado |
| --- | --- |
| Build Release del plugin | Salida 0, cero errores y cero advertencias. `dist-studioplus/game-plugin/KK_KKStudioSocket.dll`, versión 1.8.0.0. |
| Publish win-x64 autocontenido | Salida 0. `dist-studioplus/obj/check/KoikatuMCP.exe`, versión 1.8.0.0. Se conservó intacto el EXE en uso de `dist-studioplus`. |
| ToolContracts | Salida 0. `Found 201 unique tools. All MCP contract checks passed.` |
| `git diff --check` | Salida 0. |

Se verificaron firmas, defaults, DTO, referencias de batch, exclusiones, geometría de ambos lados del eje, puntos de la spline y bucle, desvío y bloqueo A*, claves KKEx sintéticas y rechazo de datos truncados. La prueba del handler de secuencia usa un doble de captura que escribe el tiempo muestreado. Comprobó 150 archivos, tiempos, numeración, revisión obsoleta, cambio de escena durante la espera, cancelación y protección contra sobrescritura. También pasaron las pruebas anteriores, incluida la exportación de vídeo simulada.

## Aceptación §9 pendiente en CharaStudio

1. Preparar una cafetería con tres personajes, colocar dos en sillas distintas, fijar una taza y comprobar pelvis, rodillas, manos, pies y miradas tras varios frames. Probar suelo sin colliders y asientos con respaldo.
2. Hacer entrar al tercero entre mesas. Comparar el recorrido con obstáculos visibles y registrar en Timeline los movimientos que deban repetirse por tiempo.
3. Contrastar plano general, ambos hombros y primer plano con DOF y luz cálida. Confirmar continuidad de eje, ausencia de vibración, FOV por cámara y encuadre a la resolución de salida. Los cambios en batch son inmediatos y no generan cortes temporizados en Timeline.
4. Guardar, reabrir y comparar poses, cámaras, animación, constraints y dependencias con una escena de referencia. Probar también un PNG de propietario conocido ausente y otro sin bloque compatible.
5. Exportar ocho segundos a 30 fps y comparar los 240 PNG con capturas y vídeo real. Comprobar frames repetidos, desfases de cámara, cancelación y la ruta MMDD cuando Director esté inicializado. La física y la caminata libre siguen el reloj de Unity.

No se iniciaron CharaStudio ni el servidor MCP y no se terminaron procesos. La instalación del juego solo se usó para leer DLLs. No hubo despliegue, instalación, commit ni push.
