# Versión 1.4 — Persistencia y automatización fiable

Implementación del 30 de diciembre de 2026 sobre `b0499a8`. Se conservan las 73 herramientas de v1.3 y se añaden 15, para un total de **88**. La única ampliación de firma existente es el parámetro opcional final de `save_scene`.

**El servidor 1.4 está en `dist-studioplus/obj/check/KoikatuMCP.exe`.** Windows mantuvo bloqueado el EXE anterior de la raíz. El plugin se compiló en `dist-studioplus/game-plugin/KK_KKStudioSocket.dll`. No se desplegó al juego, no se ejecutaron el servidor MCP ni CharaStudio y no se detuvieron procesos. Los cambios quedan sin commit ni push.

## Contratos

El signo `?` indica un parámetro opcional. Los identificadores son los del árbol de Studio. Las herramientas nuevas entregan texto JSON y conservan el campo `type` del protocolo.

```text
animation_control_status(characterId?: int)
character_animation_commit(characterId: int, mmddPolicy?: string = "disable")
character_animation_set_time(characterId: int, normalizedTime: float, speed?: float)
animation_commit_all(characterIds?: int[], mmddPolicy?: string = "disable")
mmdd_project_status()
mmdd_project_save()
mmdd_project_load()
mmdd_bake_pose(characterId: int, frame: int)

studio_status()
studio_capabilities()
scene_inspect(include?: string[], depth?: int)
batch_execute(operations: BatchOperation[], expectedSceneRevision?: int,
              mode?: string = "stop_on_error", dryRun?: bool = false,
              expectedMutationRevision?: int)
operation_status(operationId: string)
operation_cancel(operationId: string)
wait_for_idle(timeoutMs?: int = 30000)

save_scene(fileName?: string, overwrite?: bool = false, expectedSceneRevision?: int,
           ignoreAnimationControl?: bool = false, animationPolicy?: string = "reject")
```

## Animaciones y guardado

`animation_control_status` usa el guard existente sin adquirir control. Devuelve `available`, `vngeReady`, `known`, `error`, `active`, `snapshots`, `pendingLoads`, `enabledMotionControllers`, `mmddPlaying`, `mmddInitialized`, `characterIds` y `snapshotIds`. Filtra por personaje y descarta snapshots de instancias reemplazadas aunque se haya reutilizado el ID. La reproducción MMDD es global. Los contadores a cero con `known=false` indican información insuficiente.

El flujo de edición comienza con `character_animation_control(mode="builtin")`. El bridge de VNGE 42.9 ya gestiona los snapshots y la evaluación diferida de `OCIChar.LoadAnime`. Se conserva ese propietario de la sesión. Tras `character_animation_set`, se puede fijar un tiempo normalizado finito y no negativo, incluidos ciclos completos. Se usa `Animator.Play` con el hash del estado, seguido de `Update(0)` y lectura del tiempo efectivo. La velocidad opcional admite 0 a 3. Para mantener el fotograma durante una captura se usa 0. A velocidad positiva el reloj seguirá avanzando hasta el guardado.

**Commit de animación.** Requiere un snapshot adquirido y listo, MMDD pausado, FK/IK desactivados, el slot instalado y el clip nativo activo. Un controlador reactivado provoca `CONTROL_CONFLICT`. Se llama a `OCIChar.OnSavePreprocessing()` para actualizar el tiempo de `OICharInfo`, se leen animación, velocidad y tiempo, y se libera el snapshot. El personaje conserva la animación elegida y el modo nativo. Studio vuelve a ejecutar el preprocesado al escribir el PNG. El commit por sí solo deja el cambio en memoria.

| Política MMDD | Efecto |
|---|---|
| `disable` | Mantiene deshabilitadas las pistas de movimiento del personaje y conserva su asociación. |
| `reject` | Rechaza cualquier pista de movimiento vinculada, incluso deshabilitada. |
| `detach` | Llama a `deleteMotionController`. La implementación local elimina también el morph vinculado. Esta acción puede perder ediciones de pistas. |

`animation_commit_all` toma todos los snapshots vigentes al omitir la lista. Valida primero la selección completa y elimina los snapshots al terminar. Una excepción en operaciones de terceros puede dejar cambios parciales, en particular al separar pistas.

### Políticas de save_scene

| Política | Comportamiento |
|---|---|
| `reject` | Conserva el bloqueo `ANIMATION_CONTROL_ACTIVE` por snapshot, carga pendiente o controlador habilitado. Se mantiene el bypass anterior con `ignoreAnimationControl=true`. Si el guard falla, conserva la compatibilidad anterior y registra una advertencia. |
| `commit_builtin` | Confirma todos los snapshots con `disable` antes de guardar. Rechaza controladores activos independientes. |
| `restore` | Restaura los snapshots en orden y espera la verificación diferida de cada Animator. Si esa restauración reactiva pistas MMDD, prepara también sus datos extendidos. Rechaza controladores que ya estuvieran habilitados antes de empezar. |
| `preserve_mmdd` | Permite controladores de movimiento habilitados con MMDD pausado y sin snapshots. Prepara el proyecto antes de escribir el archivo de escena. |
| `bake_pose` | Devuelve `BAKE_POSE_UNSUPPORTED` sin escribir el archivo. |

Las políticas explícitas de preparación comprueban la disponibilidad, las cargas pendientes y la reproducción. Tienen prioridad sobre el alias. Se valida el destino antes de editar, se vuelve a verificar tras la preparación y se conserva la publicación mediante PNG temporal. Un fallo de escritura posterior puede dejar los cambios en memoria. `load_scene` y `new_scene` mantienen sus firmas, guard, confirmaciones y copias de recuperación.

### MMDD

La inspección del código local de `mmddirector.py` y `vmdlib.py` confirmó el uso de `saveToScene("save")` en el hook de guardado. La versión instalada usa `saveToPNG("mmddirectorData", ...)` con formato 2. La ruta anterior de formato 1 llama a `saveExtData` por separado. Se sigue la ruta del formato actual. `mmdd_project_save` prepara el contenido extendido de la escena en memoria. Para publicarlo se usa `save_scene(animationPolicy="preserve_mmdd")`.

`mmdd_project_status` informa de los hooks automáticos, soporte de datos de escena, frame, cámaras y asociaciones de movimiento. `mmdd_project_load` requiere una escena de confianza, comprueba que exista el bloque antes de limpiar el proyecto y llama a `cleanup()` y `loadFromScene("save")`. Sustituye el proyecto, incluidas ediciones sin guardar. Un fallo durante la importación se marca con `partialMutation`. Las herramientas de proyecto devuelven `MMDD_NOT_INITIALIZED` si falta el director y no lo arrancan ni reintentan la operación.

**Límite de horneado.** MMDD aplica rotaciones y posiciones sobre huesos auxiliares, con ajustes de ejes y evaluación posterior del controlador. Copiar las rotaciones directamente a las guías FK de Studio puede cambiar la pose y perder desplazamientos. Falta una conversión comprobada entre espacios y una lectura sincronizada tras IK. Con MMDD inicializado, `mmdd_bake_pose` devuelve `BAKE_POSE_UNSUPPORTED` sin buscar el frame ni cambiar el control.

## Estado, lotes y revisiones

`studio_status` incluye ambas versiones, revisiones, conteos, mapa, cámara, guard y operación activa. `studio_capabilities` consulta archivos de plugins, assemblies cargados, instancias BepInEx y el motor VNGE. Para el FOV prueba el almacén del adaptador. Para MMDD comprueba la interfaz de proyecto. Un valor nulo de `adapterCompatible` indica que no hay comprobación específica. Una instancia cargada no garantiza que una pista controle una propiedad. La exclusión de propietarios implementada aquí cubre el cuerpo nativo, FK/IK y movimiento MMDD. La propiedad por pista de Timeline y constraints queda pendiente.

`scene_inspect` admite `objects`, `characters`, `animations` y `camera`. Sin filtro incluye los cuatro. Las raíces están en profundidad 0. Las transformaciones corresponden a los valores de edición de Studio. El guard adjunto a las animaciones resume toda la escena.

El plugin encola las llamadas WebSocket en Unity y comparte `CommandDispatcher` con el lote. Añade `ok`, `sceneRevision`, `mutationRevision`, `elapsedMs` y advertencias a las respuestas normales y mantiene los campos históricos. Los errores incluyen `code` y `message`. Se conserva la presentación anterior de las herramientas MCP de texto e imagen.

- `sceneRevision` cambia al sustituir escena o mapa y ante los eventos externos de escena detectados por KKAPI. `mutationRevision` también avanza por comando de edición exitoso, preparación, recuperación de transformaciones y determinados fallos parciales. Es monotónica incluso si el estado se restaura. Los cambios manuales y de terceros sin evento pueden pasar inadvertidos.
- El lote comprueba ambas precondiciones antes de comenzar, admite 1 a 100 pasos y comparte una operación exterior. Espera los callbacks de escena, mapa y animación. Tras `add_character` espera hasta 30 segundos por la disponibilidad del personaje.
- Cada entrada tiene `tool`, `args` opcional y `ref` opcional único. Se aceptan rutas como `$actorA.objectId`, campos dentro de `data` e índices de arrays. Solo se resuelven resultados previos correctos. Cargar o crear una escena invalida las referencias anteriores. Se exige `confirmReplace=true` literal y la misma autorización de reemplazo que en las llamadas individuales.
- Se admiten 82 comandos. Se excluyen lotes anidados, las dos capturas, espera y gestión de operaciones. `dryRun` valida nombres, tipos, formas, referencias anteriores y comprobaciones locales como existencia de cards y destinos de transformación literales. Los campos producidos por una operación futura y las validaciones internas del handler requieren ejecución.
- `stop_on_error` interrumpe la secuencia. `continue` conserva los fallos y sigue. `atomic` admite exclusivamente `update_transform`, en un solo ciclo de Unity. Recupera posición, rotación y escala en orden inverso y comunica errores de reversión. Los resultados usan índices desde cero, `data.results[].result`, `skipped`, `rolledBack` y `rollbackErrors`.

Ejemplo de argumentos para `batch_execute` con una referencia entre pasos

```json
{
  "operations": [
    {"tool":"add_folder","ref":"groupA","args":{"name":"Group A"}},
    {"tool":"update_transform","args":{"objectId":"$groupA.objectId","position":[1,0,0]}}
  ]
}
```

El ID está en `studio_status` mientras la operación está activa y en la respuesta final de los comandos registrados. El historial conserva 64 operaciones. `operation_cancel` solicita detener el lote entre pasos. Una operación nativa en curso termina primero. Las cargas nativas individuales devuelven `NOT_CANCELLABLE`. `wait_for_idle` usa una corrutina y admite 0 a 300000 ms. Un timeout del cliente no cancela una mutación.

## Archivos tocados

En la tabla, Core corresponde a `extensions/KKStudioSocket/src/KKStudioSocket.Core`.

| Ubicación | Archivos |
|---|---|
| `src` | `KoikatuMCP.csproj`, `Models/Requests.cs`, `Services/WebSocketService.cs` |
| `src/Tools` | `KoikatuBatchTools.cs`, `KoikatuCharacterAnimationTools.cs`, `KoikatuMmddTools.cs`, `KoikatuSceneTools.cs` |
| Core | `AssemblyInfo.cs`, `KKStudioSocket.Core.projitems`, `KKStudioSocketPlugin.cs`, `Models/Requests.cs` |
| Core/Bridge | `character_animation_mcp_bridge.py`, `mmdd_mcp_bridge.py` |
| Core/Commands | `BatchCommandHandler.cs`, `StudioCommandHandler.cs`, `MmddCommandHandler.cs`, `SceneCommandHandler.cs`, `TreeCommandHandler.cs` |
| Core/Services | `AnimationControlGuard.cs`, `AnimationSessionService.cs`, `BatchCatalog.cs`, `CommandDispatcher.cs`, `OperationRegistry.cs`, `StudioOperationCoordinator.cs` |
| `extensions/KKStudioSocket/tests` | `test_character_animation_bridge.py`, `test_mmdd_bridge.py` |
| `tests/ToolContracts` | `Program.cs`, `ToolContracts.csproj`, `Plugin/Plugin.csproj`, `Plugin/AnimationChecks.cs`, `Plugin/BatchChecks.cs` |
| `docs` | `v14-implementation-report.md` |

## Compilación y pruebas

Se utilizó el SDK .NET 8.0.428 en Release. NU1900 indicó que NuGet no pudo consultar vulnerabilidades.

| Comprobación | Resultado observado |
|---|---|
| Plugin local con las referencias HF4.2 y `nuget.local.config` | 0 errores, 2 avisos NU1900. DLL 1.4.0.0 de 359 424 bytes. |
| Publicación autocontenida win-x64 con `PublishSingleFile=true` | MSB4018 en `GenerateBundle` por el EXE bloqueado. La publicación a `dist-studioplus/obj/check` terminó correctamente. Tras restaurar las pruebas se repitió con restauración para recuperar el destino win-x64. EXE 1.4.0.0 de 97 393 883 bytes. |
| `dotnet run --project tests/ToolContracts/ToolContracts.csproj -c Release --no-restore` | Pasó tras compilar las dependencias. 88 herramientas, firmas, valores por defecto, serialización, catálogo de 82 rutas, referencias, revisiones, cancelación y secuencia de guardado. |
| Handler de lotes enlazado con dobles de Studio y del dispatcher | Con 50 operaciones y fallo en la número 25, el primer modo dejó el valor 24, el segundo llegó a 50 y el atómico recuperó el inicial. |
| `python.exe -B -m unittest discover -s tests -b` | 3 de 3 pruebas del catálogo. |
| `python.exe -B -m unittest discover -s extensions/KKStudioSocket/tests -b` | 30 de 30 pruebas de los bridges. |
| IronPython instalado, sin juego | Ambos scripts compilaron. Con objetos simulados, el bridge de animación embebido en la DLL adquirió control, cambió al clip 3, fijó el tiempo en 0,5 con velocidad 0 y confirmó el cambio sin snapshot. |
| `git diff --check` | Sin errores de espacios. Git avisó sobre normalización LF/CRLF. |

## Pendiente en ejecución real

1. Guardar y reabrir después de un reinicio completo una escena mixta con animación nativa, pose FK y pista MMDD. Comparar slots, velocidad, tiempo, cinemática, IDs, asociaciones y una captura conocida.
2. Comprobar que los datos extendidos sobreviven a `SceneInfo.Save`, al PNG temporal y al reemplazo. Verificar hooks automáticos activados y desactivados, dependencias externas, morph y reactivación diferida de controladores.
3. Verificar detección de plugins y contención entre clientes con cargas reales, desconexiones, timeout, cancelación y cambios externos de escena. Contrastar la reversión de transformaciones con guías y padres reales de Unity.
