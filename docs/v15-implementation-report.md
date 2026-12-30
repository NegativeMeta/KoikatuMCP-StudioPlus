# Versión 1.5 — Iluminación y dirección de personajes

Implementación del 30 de diciembre de 2026 sobre `main` en `2472d75`. Se conservan las 88 herramientas anteriores y se añaden 34. El inventario verificado tiene **122 herramientas únicas**. La única firma anterior ampliada es `update_light`.

**El ejecutable 1.5 está en `dist-studioplus/obj/check/KoikatuMCP.exe`.** Windows bloqueó la sustitución de `dist-studioplus/KoikatuMCP.exe`, que sigue en 1.4.0.0. El plugin nuevo está en `dist-studioplus/game-plugin/KK_KKStudioSocket.dll`. No hubo despliegue, instalación, ejecución de CharaStudio o del servidor MCP, cierre de procesos, commit ni push.

## Contratos y decisiones

`?` indica un parámetro opcional. Las posiciones, los desplazamientos y las rotaciones son vectores XYZ de números finitos, con los ángulos en grados. La luz de personajes usa solo dos ángulos. Los colores admiten RGB o RGBA en [0, 1]. `TargetRef` conserva el esquema de v1.3 con `objectId` obligatorio y `bone` y `offset` opcionales. El desplazamiento se interpreta en el espacio local de la raíz o el hueso.

### Iluminación, fondos y efectos

```text
update_light(objectId: int, intensity?: float, range?: float, spotAngle?: float, enable?: bool, color?: float[], shadow?: bool, drawTarget?: bool)
list_light_types()
get_light(objectId: int)
light_aim_at(lightId: int, target: TargetRef)
lighting_get()
character_light_set(color?: float[], intensity?: float, rotation?: float[], shadow?: bool)
map_lighting_set(sunType?: int, mapLightType?: int)
list_map_lighting_presets()
list_backgrounds()
set_background(fileName?: string, visible?: bool)
set_frame(fileName?: string, visible?: bool)
lighting_apply_preset(preset: string)
skybox_get()
skybox_set(preset?: string, rotation?: float, exposure?: float)
effects_get()
effects_set(bloom?: BloomSettings, fog?: FogSettings, dof?: DofSettings, ambientOcclusion?: AmbientOcclusionSettings, vignette?: VignetteSettings, sunShafts?: SunShaftsSettings, colorCorrection?: ColorCorrectionSettings)
camera_focus(target: TargetRef, aperture?: float, focalSize?: float, follow?: bool = false)
```

- `list_light_types` consulta `Info.dicLightLoadInfo`. El ID de catálogo se usa para crear la luz. `light_aim_at` recibe el ID del objeto de escena y apunta una sola vez. Rechaza las luces puntuales y los objetivos coincidentes. `update_light` conserva su respuesta y sus límites anteriores, incluida la intensidad de 0,1 a 2. Es un límite del handler. Los nuevos parámetros llaman a `SetShadow` y `SetDrawTarget`.
- `lighting_get` lee la luz de personajes, el mapa, las sombras y la visibilidad de las imágenes. La edición de personajes admite intensidad de 0 a 2 y llama a `CameraLightCtrl.Reflect`. Los presets `portrait`, `studio`, `sunset` y `night` son combinaciones del plugin de color, intensidad, giro, sombras y bloom. No crean objetos ni cambian el mapa.
- El catálogo solar sale de `Map.sunLightInfo.infos`. Solo se aplican los valores presentes mediante `Map.sunType`. En el IL de HF4.2, `mapLight.type` tiene almacenamiento en escena, pero no se encontró un controlador de render que lo consuma. Solicitar `mapLightType` produce `CAPABILITY_UNAVAILABLE` antes de cambiar el sol.
- Las imágenes se eligen por nombre PNG de los catálogos `UserData/bg` y `UserData/frame`. Studio carga el archivo con `BackgroundCtrl.Load` o `FrameCtrl.Load`. Ocultar el marco libera la textura y conserva el nombre para volver a cargarla. La visibilidad es temporal y una recarga puede volver a mostrar la imagen.
- `skybox_get` inspecciona `RenderSettings.skybox`, la cámara y el shader. La edición requiere las propiedades correspondientes en el material activo. Usa una copia temporal para giro y exposición de 0 a 8. No se implementó un catálogo seguro de materiales. `preset` y las propiedades ausentes devuelven `CAPABILITY_UNAVAILABLE`. Una cámara que no dibuja el cielo puede ocultar los cambios.

Los objetos de `effects_set` aceptan parches parciales. Todos sus campos son opcionales y se exige algún valor por objeto suministrado.

| Objeto | Campos |
|---|---|
| `bloom` | `enabled`, `intensity`, `blur`, `threshold` |
| `fog` | `enabled`, `color`, `height`, `startDistance` |
| `dof` | `enabled`, `aperture`, `focalSize` |
| `ambientOcclusion` | `enabled`, `color`, `radius` |
| `vignette` | `enabled` |
| `sunShafts` | `enabled`, `color`, `thresholdColor`, `caster` |
| `colorCorrection` | `no`, `blend` |

`effects_get` informa de la disponibilidad de los componentes y de los filtros válidos. `blend` admite 0 a 1. Para `caster` se usa el ID de un ítem o −1 para quitarlo. Se rechaza cambiarlo cuando lo controla el mapa. Se valida el parche antes de escribir `SceneInfo`. Para evitar refrescar efectos ajenos se invoca por reflexión el `UpdateInfo` de cada sección de `SystemButtonCtrl`. El refresco general es un respaldo si están disponibles los componentes de color y rayos solares.

`camera_focus` activa DOF y utiliza la profundidad Z en cámara y el campo `focalLength` de `DepthOfField`. `focalSize` controla la extensión de la zona enfocada. Se rechazan objetivos fuera del intervalo de recorte. El seguimiento en `LateUpdate` termina si pierde el objetivo o este sale del intervalo. Desactivar DOF mediante la herramienta o cambiar de escena libera el control temporal. No se serializa el vínculo.

### Cinemática, manos y mirada

```text
kinematics_get(characterId: int)
kinematics_set(characterId: int, mode: string)
list_ik_targets(characterId: int)
set_ik_target(characterId: int, target: string, position?: float[], rotation?: float[], space?: string = "world", enabled?: bool)
list_hand_poses()
set_hand_pose(characterId: int, side: string, poseId: int)
look_at(characterId: int, target: TargetRef, mode?: string = "both", follow?: bool = false)
look_at_reset(characterId: int)
```

Los modos son `animation`, `fk`, `ik` y `fkik`. Se utiliza `ActiveKinematicMode` para los nativos y la firma pública estática `KK_Plugins.FKIK.EnableFKIK(OCIChar)` para el combinado. `studio_capabilities` comprueba el adaptador cargado. Un controlador MMDD o un snapshot activo detectado por el guard bloquea la edición de cinemática, manos y poses de destino.

Los nombres IK de `OICharInfo.IKTargetEN` se vinculan por identidad a `listIKTarget`. Las escrituras requieren IK activo. `space` acepta `world` o `local`. La rotación requiere una guía compatible y `enabled` opera sobre todo el grupo mediante `ActiveIK`. Los presets de mano se validan por lado en `dicHandAnime` con `left` en el índice 0 y `right` en el 1. Los dedos individuales mantienen las herramientas FK anteriores.

La mirada usa el punto nativo compartido, el patrón ocular 4 y el patrón de cuello 1 con el objetivo redirigido. `mode` acepta `eyes`, `neck` o `both`. El seguimiento actualiza el punto y se libera al cambiar de escena o mapa. El reset devuelve ambos patrones a 0 y libera la redirección del cuello. El seguimiento y la redirección son temporales.

### Anclajes y restricciones

```text
list_attachment_points(characterId: int)
attach_to_bone(objectId: int, characterId: int, bone: string, keepWorld?: bool = true, localPosition?: float[], localRotation?: float[])
constraint_create(source: TargetRef, target: TargetRef, position?: bool = true, rotation?: bool = true, scale?: bool = false, keepOffset?: bool = true)
constraint_list()
constraint_delete(constraintId: int)
```

El catálogo cruza `dicAccessPoint`, `dicAccessoryPoint`, `dicAccessoryPointInfo` y las referencias disponibles del personaje. `bone` acepta clave, nombre único o ID convertido a texto. `TreeNodeCtrl.SetParent` activa la ruta nativa de `OnAttach`. Se comprueban los padres del árbol, del controlador y de Unity. Las coordenadas locales explícitas tienen prioridad sobre `keepWorld`. Con `false`, los canales omitidos se ponen a cero.

Para huesos arbitrarios se usa `constraint_create`. `source` dirige a `target`. Se admiten raíces y huesos sin `TargetRef.offset`. `keepOffset` calcula el desplazamiento actual. El adaptador comprueba la instancia BepInEx y las firmas privadas de `AddConstraint` de diez argumentos, `RemoveConstraintAt(int)` y la lista y campos necesarios. La ausencia o incompatibilidad da `CAPABILITY_UNAVAILABLE`. Se comprueban ciclos y escalas singulares. Los IDs son de sesión y siguen la identidad del vínculo aunque cambie el orden. Se invalidan al cambiar de escena o mapa. El listado incluye vínculos externos y la eliminación delega en el plugin, que puede restablecer canales del objeto.

### Duplicación y transferencia

```text
duplicate_object(objectId: int, count?: int = 1, offset?: float[], includeChildren?: bool = true)
rename_object(objectId: int, name: string)
copy_transform(sourceId: int, targetIds: int[], position?: bool = true, rotation?: bool = true, scale?: bool = true, space?: string = "local")
copy_pose(sourceCharacterId: int, targetCharacterIds: int[], includeFK?: bool = true, includeIK?: bool = true, includeHands?: bool = true, includeExpression?: bool = false)
mirror_pose(characterId: int, direction?: string = "swap")
```

- `duplicate_object` admite de 1 a 20 copias con desplazamiento local acumulativo. Aísla temporalmente la selección que lee `Studio.Duplicate()`, identifica las raíces nuevas mediante `dicChangeKey` y restaura la selección en `finally`. Con `includeChildren=false` elimina solo hijos recién importados de cada copia mediante el árbol nativo. Devuelve `objectId` de la primera raíz, `objectIds` y `characterIds`.
- El nombre de carpetas y cámaras se escribe también en sus datos nativos. Otros nombres son etiquetas del árbol y devuelven `persistent=false`.
- `copy_transform` aplica canales locales o mundiales a destinos distintos, primero a los padres. El cálculo de escala mundial supone que no hay cizallamiento.
- `copy_pose` transfiere rotaciones FK por ID común, objetivos IK locales por nombre, manos y opcionalmente patrones y apertura facial, rubor, parpadeo, lágrimas, lengua, temblor y brillo ocular. Conserva la mirada, el modo y los grupos activos de destino. No compensa diferencias anatómicas. `mirror_pose` admite `left_to_right`, `right_to_left` y `swap`. Refleja pares FK con marcadores `_L` y `_R`, pares IK y manos respecto al eje X local. Omite huesos centrales y sin pareja.

## Despacho, archivos y pruebas

Las 34 herramientas usan la cola de Unity de `KKStudioSocketPlugin`, el dispatcher compartido y respuestas JSON con errores estructurados. Un fallo tras comenzar una edición se marca con `partialMutation`. No se garantiza reversión de operaciones nativas. `batch_execute` admite **116 rutas** y espera hasta 30 segundos por personajes duplicados. Se mantienen las seis exclusiones anteriores y el modo atómico exclusivo de `update_transform`.

En la tabla, Core abrevia `extensions/KKStudioSocket/src/KKStudioSocket.Core`.

| Ubicación | Archivos tocados |
|---|---|
| `src` | `KoikatuMCP.csproj`, `Models/Requests.cs` |
| `src/Tools` | `KoikatuStudioTools.cs`, `KoikatuLightingTools.cs`, `KoikatuEffectsTools.cs`, `KoikatuIKTools.cs`, `KoikatuAttachmentTools.cs`, `KoikatuTransferTools.cs` |
| Core | `AssemblyInfo.cs`, `KKStudioSocket.Core.projitems`, `KKStudioSocketPlugin.cs`, `Models/Requests.cs` |
| Core/Commands | `SceneEditHandler.cs`, `LightingCommandHandler.cs`, `EffectsCommandHandler.cs`, `IKCommandHandler.cs`, `AttachmentCommandHandler.cs`, `TransferCommandHandler.cs`, `UpdateCommandHandler.cs`, `StudioCommandHandler.cs`, `BatchCommandHandler.cs` |
| Core/Services | `BatchCatalog.cs`, `CommandDispatcher.cs`, `StudioOperationCoordinator.cs`, `TransformResolver.cs`, `LookAtService.cs`, `PoseTransferService.cs` |
| Core/Integrations | `NodesConstraintsAdapter.cs` |
| `tests/ToolContracts` | `Program.cs`, `Plugin/BatchChecks.cs` |
| `docs` | `v15-implementation-report.md` |

Se usó .NET SDK 8.0.428 en Release. NU1900 indica que NuGet no pudo consultar vulnerabilidades en api.nuget.org.

| Verificación | Resultado observado |
|---|---|
| `dotnet build` de `KKStudioSocket.Local.csproj` con HF4.2 y `nuget.local.config` | 0 errores, 2 avisos NU1900. DLL 1.5.0.0 de 477 184 bytes. |
| `dotnet publish` autocontenido win-x64 con `PublishSingleFile=true` | MSB4018 por el EXE raíz en uso. Publicación correcta en `dist-studioplus/obj/check`, EXE 1.5.0.0 de 97 406 171 bytes. |
| `dotnet run --project tests/ToolContracts/ToolContracts.csproj -c Release --no-restore` | Pasó. 122 herramientas, firmas, campos obligatorios, valores por defecto, DTO anidados, rutas, referencias, argumentos inválidos y pruebas anteriores de recuperación, revisiones y animación. |
| Inspección de metadatos con Mono.Cecil en modo de lectura | Se comprobaron las firmas en las DLL instaladas y los ocho puntos de entrada nuevos del dispatcher compilado. El ensamblado MCP de publicación contiene 122 métodos marcados. |
| `python.exe -B -m unittest discover -s tests -b` | 3 de 3 pasaron. |
| `python.exe -B -m unittest discover -s extensions/KKStudioSocket/tests -b` | 30 de 30 pasaron. |
| `git diff --check` | Sin errores de espacios. Git advierte sobre la normalización LF/CRLF. |

## Pendiente de validar en CharaStudio

1. Comparar render, interfaz y escena recargada para luces, sombras, presets, fondos y filtros. Medir el enfoque con cámara móvil y comprobar las interacciones con shaders y plugins externos.
2. Probar IK de manos y pies en personajes con proporciones distintas, activar y desactivar FKIK y comprobar miradas entre actores en movimiento, borrado del objetivo y reset.
3. Guardar y reabrir objetos anclados, contrastar desplazamientos, seguimiento parcial y eliminación de restricciones, también con Timeline y MMDD.
4. Duplicar subárboles con selección múltiple, cámaras, luces y accesorios. Comprobar independencia de las copias, exclusión de hijos y restauración de la selección. Comparar poses y ambos sentidos del reflejo con esqueletos modificados.

Las pruebas de contrato y la inspección estática no ejecutan los controladores de Unity ni demuestran persistencia visual. Quedan fuera el cambio efectivo de `mapLightType`, la carga de presets de skybox, el seguimiento persistente, la transferencia anatómica entre esqueletos y el control de propiedad de pistas externas por canal.
