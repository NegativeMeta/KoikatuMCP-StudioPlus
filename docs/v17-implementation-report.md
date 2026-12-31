# Versión 1.7 — Acabado avanzado

Base de trabajo en `main`, revisión `4387a9f`. Se añadieron **33 herramientas**, de 155 a **188**, sin cambiar las firmas anteriores. El catálogo de batch admite **169 rutas**, incluidas 29 nuevas. Se completaron los seis bloques de la solicitud con los límites descritos abajo.

**El EXE de prueba se publicó en `dist-studioplus/obj/check/KoikatuMCP.exe`** porque el EXE de la raíz de `dist-studioplus` está en uso. El plugin quedó en `dist-studioplus/game-plugin/KK_KKStudioSocket.dll`. No se instaló ni desplegó nada en el juego. No se inició el servidor MCP ni CharaStudio, no se detuvieron procesos y no se hizo commit ni push.

## Contratos incorporados

Los argumentos con `?` son opcionales. Los que muestran un valor predeterminado también se pueden omitir. Los identificadores, índices, límites y fotogramas son enteros. Las rutas y nombres son cadenas. Los colores usan tres o cuatro números en [0,1]. La [guía de uso en inglés](v17-finishing.md) incluye un ejemplo de plantilla.

### A. Cards y personajes · 6

```text
list_character_cards(search?, folder?, sex?, offset=0, limit=50)
character_card_info(path)
character_card_preview(path)
character_replace(characterId, path, preserveTransform=true, preservePose=true, preserveAnimation=true)
character_info(characterId)
character_height_get(characterId)
```

- El escaneo recursivo de `UserData/chara` se ejecuta en el grupo de hilos de .NET. El resultado vuelve a la cola principal. Se cachean nombres por directorio con invalidación por fecha de modificación. El tamaño y la fecha de cada PNG se leen de nuevo al servir la página. Se omiten enlaces y uniones. La búsqueda compara la ruta relativa sin distinguir mayúsculas. Se admite un límite de 1 a 200.
- `sex` clasifica por carpeta superior en `female`, `male` y `other`. El listado puede incluir PNG que no sean cards válidas. `character_card_info` carga un `ChaFileControl` separado y consulta la identidad real. **La vista previa solo devuelve metadatos y ruta** con `metadataOnly=true`, sin imagen.
- `character_replace` comprueba el sexo y el control externo antes de llamar a `OCIChar.ChangeChara`. Reaplica por defecto el transform local, los grupos FK/IK, las rotaciones por ID de hueso, los objetivos IK coincidentes, las manos y el clip nativo con tiempo normalizado, patrón y velocidad. Un indicador falso deja el resultado nativo en ese canal. Se informan los recuentos de guías restauradas y advertencias. El modo simultáneo requiere KK_FKIK. No se transfieren pistas externas, expresiones ni enlaces a huesos destruidos.
- La altura incluye el control corporal 0, la categoría nativa y la altura de los límites mundiales de renderizado cuando existen. Esta última depende de postura, ropa y escala. No representa una medida anatómica en centímetros.

### B. Física · 4

```text
physics_get(characterId)
physics_set(characterId, hair?, skirt?, bustLeft?, bustRight?)
physics_reset(characterId)
physics_settle(characterIds?, frames=30)
```

Se consultan exclusivamente `hairDynamic`, `skirtDynamic` y los dos componentes de busto de `ChaControl`. Se distinguen los estados efectivos de los indicadores `dynamicBust`. Antes de modificar el personaje se validan todos los canales solicitados. La activación de un grupo bajo FK devuelve `CONTROL_CONFLICT`. El primer cambio de cada componente guarda su estado para el reinicio. Se identifican la instancia y sus componentes para evitar reutilizar datos de otra card.

`physics_reset` restaura los interruptores registrados donde lo permite FK y reinicia las partículas. `physics_settle` espera de 1 a 300 fotogramas de Unity, comprueba la revisión y los personajes y comunica la escala de tiempo. Afecta al tiempo transcurrido de toda la escena. Una simulación pausada puede no avanzar. Studio puede modificar la física al cambiar de pose, ropa o animación. El plugin no fuerza los estados cada frame.

### C. Materiales · 6

```text
item_properties_get(objectId)
item_material_set(objectId, emissionColor?, emissionPower?, lineColor?, lineWidth?, texturePath?)
material_list(objectId)
material_properties(objectId, renderer, material)
material_set(objectId, renderer, material, property, value)
material_shader_set(objectId, renderer, material, shader)
```

Las operaciones de ítems usan `OCIItem` y verifican los canales admitidos antes de editar. La textura principal requiere un panel y un PNG bajo `UserData/bg`. El listado de materiales se puede consultar sin MaterialEditor. Se excluyen los subárboles de otros objetos de Studio.

El adaptador detecta `MaterialEditorAPI`, sus metadatos de shaders y el controlador de escena de KK_MaterialEditor. Los cambios se hacen mediante los setters de ese controlador para integrarse con el guardado extendido. Se exige un nombre de material único en la jerarquía, porque el mod selecciona por nombre. Se usan instancias del renderer y se comprueba la lectura posterior. Se admiten ítems y personajes.

`material_properties` informa propiedades reconocidas y shaders cargados. `material_set` admite Float, Color RGB(A) y Vector de cuatro componentes finitos. No escribe texturas arbitrarias, palabras clave ni cubemaps. Cuando falta la API compatible se devuelve `CAPABILITY_UNAVAILABLE`. Los controles básicos del ítem siguen disponibles según el modelo.

### D. Accesorios y coordenadas · 7

```text
accessory_catalog(category?, search?, offset=0, limit=50)
accessory_add(characterId, category, itemId, slot?, parent?)
accessory_replace(characterId, slot, category, itemId)
accessory_remove(characterId, slot)
accessory_color_set(characterId, slot, colorIndex, color)
coordinate_load(characterId, path)
coordinate_save(characterId, fileName)
```

El catálogo consulta las categorías nativas `ao_*` excepto `ao_none`, con IDs numéricos y páginas de 1 a 200. Slots y canales de color empiezan en cero. Añadir selecciona el primer hueco libre y rechaza sobrescribir un slot ocupado. Sustituir utiliza el parent y los colores por defecto del accesorio nuevo. Las ediciones se copian a la coordenada activa mediante `AssignCoordinate`.

Desde el slot 20 se comprueba MoreAccessories. Para ampliar el array se crean partes vacías y se llama a `ArraySync(ChaControl)`. La expansión por esta vía se limita al índice 255. Si el mod o su API no están disponibles, se devuelve `CAPABILITY_UNAVAILABLE`.

La carga valida el archivo en una coordenada temporal antes de `OCIChar.LoadClothesFile` y actualiza la referencia a la física de la falda. El guardado exige un nombre simple en `UserData/coordinate`, valida el archivo temporal y lo publica sin sobrescribir. Si falta la miniatura se usa un PNG de 1 × 1 y se señala con `placeholderPreview`.

### E. Historial, checkpoints e importación · 6

```text
history_status()
undo(steps=1)
redo(steps=1)
scene_checkpoint(name?)
scene_restore_checkpoint(checkpointId)
import_scene(fileName, expectedSceneRevision?, backupCurrent=true)
```

`history_status` expone `CanUndo` y `CanRedo`. Las operaciones consumen de 1 a 100 entradas del historial global, incluidas las ediciones manuales. Informan cuántas entradas procesó Studio. Una pila inicialmente vacía devuelve `HISTORY_EMPTY`. El control activo de animación impide deshacer o rehacer desde MCP.

| Operación | Cobertura del historial nativo |
| --- | --- |
| `add_item`, `add_light` | Sus fábricas `AddObjectItem.Add` y `AddObjectLight.Add` ya llaman a `UndoRedoManager.Do`. Esto también ocurre dentro de batch. |
| `update_transform`, `update_color`, `hierarchy_attach`, `hierarchy_detach` | Las llamadas individuales registran el estado anterior y posterior mediante `UndoRedoManager.Push` después del cambio. La jerarquía conserva el nodo padre y el transform local. |
| Esas cuatro ediciones dentro de batch o plantillas | Se omiten los registros adicionales. El modo atómico mantiene su reversión propia limitada a `update_transform`. |
| Altas de personajes, carpetas y cámaras, duplicación, borrado, cambio de card, física, ropa, accesorios, materiales, constraints, poses, cámaras, luces y demás setters directos | El fork no añade entradas para estas operaciones. Los callbacks de Studio o de otros mods pueden producir efectos propios. |
| `route_create` e inicialización nativa de escena | Se observó `UndoRedoManager.Clear` en `Studio.AddRoute` y `Studio.InitScene`. |
| Guardado, checkpoint, restauración e importación | No generan una transacción reversible del fork. Para recuperar el estado se utiliza el PNG de escena. |

Los comandos de creación nativos reconstruyen el controlador al rehacer. `NativeEdit` reconoce su nodo mediante los campos privados `undo` y `tno` de esta versión. Si la identidad ya no coincide, no aplica la edición a un ID reciclado. Un objeto o padre desaparecido puede impedir la reproducción aunque Studio consuma la entrada. La cobertura no garantiza revertir toda una escena.

Los checkpoints se guardan como archivos únicos `mcp_checkpoint_…png` en el directorio de escenas. El nombre opcional admite 1–60 letras, dígitos, espacios, guiones y guiones bajos. El identificador corresponde al archivo. Restaurar **sustituye la escena**, exige confirmación del usuario según la descripción MCP y hace una copia previa. El comando proporciona la confirmación al cargador interno. Se excluye de batch.

La importación comparte la validación del archivo, el control de revisión, el bloqueo y la copia de recuperación del cargador. Llama a `Studio.ImportScene`, devuelve los IDs añadidos y la copia, y avanza la revisión incluso ante un fallo nativo potencialmente parcial. Se invalidan los enlaces temporales de escena. Conviene volver a consultar el árbol y los IDs de constraints.

### F. Plantillas y constraints · 4

```text
scene_template_list()
scene_template_save(name, operations)
scene_template_apply(template, bindings)
constraint_update(constraintId, position?, rotation?, scale?)
```

Se conservan hasta 100 plantillas en memoria durante la sesión del plugin, con nombres únicos y de 1 a 100 operaciones por plantilla. `{{clave}}` sustituye un valor JSON completo por el valor tipado de `bindings`. Las referencias `$actor.objectId` usan los resultados anteriores. La aplicación comprueba los argumentos, las referencias y los bindings antes de ejecutar un batch `stop_on_error`. Un fallo posterior puede dejar ediciones previas aplicadas. No hay persistencia de plantillas entre reinicios. Se excluyen los reemplazos de escena y los lotes anidados.

`constraint_update` modifica los canales de posición, rotación y escala en el enlace existente. Conserva sus offsets, comprueba ciclos y escalas invertibles y exige al menos un canal. Se mantienen `constraint_create`, `constraint_list` y `constraint_delete`. Quedan fuera los bloqueos por eje, amortiguación y edición explícita de offsets.

## Herramientas existentes con cambios internos

```text
studio_capabilities()
batch_execute(operations, expectedSceneRevision?, mode="stop_on_error", dryRun=false, expectedMutationRevision?)
update_transform(objectId, position?, rotation?, scale?)
update_color(objectId, color?, colorIndex?, alpha?)
hierarchy_attach(childId, parentId)
hierarchy_detach(childId)
kinematics_set(characterId, mode)
```

El plugin sigue encolando las llamadas WebSocket en `KKStudioSocketPlugin` y delega en `CommandDispatcher`. Las rutas nuevas usan los DTO de ambos proyectos y los errores estructurados del fork. Los comandos de plantillas y la restauración de checkpoints son las cuatro altas externas a batch. `studio_capabilities` añade comprobaciones nativas y de compatibilidad de MaterialEditor y MoreAccessories. La integración FKIK existente se trasladó a un adaptador compartido.

## Archivos tocados

La raíz del plugin en esta tabla es `extensions/KKStudioSocket/src/KKStudioSocket.Core/`.

| Área | Archivos |
| --- | --- |
| Servidor | `src/KoikatuMCP.csproj`, `src/Models/Requests.cs`, `src/Tools/KoikatuFinishingTools.cs`, `src/Tools/KoikatuBatchTools.cs` |
| Plugin | `AssemblyInfo.cs`, `KKStudioSocketPlugin.cs`, `KKStudioSocket.Core.projitems`, `Models/Requests.cs` |
| Plugin, Commands nuevos | `CharacterCommandHandler.cs`, `PhysicsCommandHandler.cs`, `MaterialCommandHandler.cs`, `AccessoryCommandHandler.cs`, `HistoryCommandHandler.cs`, `TemplateCommandHandler.cs` |
| Plugin, Commands existentes | `AttachmentCommandHandler.cs`, `BatchCommandHandler.cs`, `HierarchyCommandHandler.cs`, `IKCommandHandler.cs`, `SceneCommandHandler.cs`, `StudioCommandHandler.cs`, `UpdateCommandHandler.cs` |
| Plugin, Services | `CharacterCardCatalog.cs`, `CharacterPhysicsService.cs`, `NativeEdit.cs`, `BatchCatalog.cs`, `CommandDispatcher.cs` |
| Plugin, Integrations | `FKIKAdapter.cs`, `MaterialEditorAdapter.cs`, `MoreAccessoriesAdapter.cs`, `NodesConstraintsAdapter.cs` |
| tests/ToolContracts | `Program.cs`, `Plugin/Plugin.csproj`, `Plugin/BatchChecks.cs`, `Plugin/FinishingChecks.cs`, `Plugin/StudioEditChecks.cs` |
| docs | `v17-finishing.md`, `v17-implementation-report.md` |

## Compilación y pruebas

Se usó el SDK .NET 8.0.428 de `%USERPROFILE%\.dotnet`. El ejecutable del PATH inicial solo encontraba el runtime. Se usaron paquetes de caché, con auditoría NuGet desactivada y temporales de compilación dentro del repo.

```powershell
dotnet build ./extensions/KKStudioSocket/KKStudioSocket.Local.csproj -c Release "-p:GameDir=E:\Users\johin\Code_Library_Old\Koikatsu HF4.2" --configfile ./extensions/KKStudioSocket/nuget.local.config -o ./dist-studioplus/game-plugin
dotnet publish ./src/KoikatuMCP.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./dist-studioplus/obj/check
dotnet run --project ./tests/ToolContracts/ToolContracts.csproj -c Release --no-restore
```

| Comprobación | Resultado observado |
| --- | --- |
| Plugin Release, net35 | Salida 0, cero advertencias y cero errores. DLL de 657 920 bytes. |
| Publicación MCP autocontenida win-x64 | Salida 0. EXE de 97 430 747 bytes en `dist-studioplus/obj/check`. |
| ToolContracts Release | Salida 0. `Found 188 unique tools. All MCP contract checks passed.` |
| Inspección con Mono.Cecil | Se contaron 188 métodos MCP en la DLL del build de publicación y seis llamadas a los handlers nuevos en el dispatcher compilado. |
| `git diff --check` | Sin errores. |

ToolContracts verifica las 33 firmas y los parámetros obligatorios, valores por defecto, coincidencia del inventario batch, DTO, referencias, validaciones y errores. Se probaron el catálogo con archivos sintéticos, invalidación en subdirectorios, filtros, paginación y rutas, y la aplicación repetida de plantillas con distintos bindings. Con dobles de Studio se ejercitaron los servicios reales de reinicio físico, conflicto FK y reproducción de una edición después de recrear un ítem o reciclar un ID. También pasaron las pruebas anteriores de vídeo simulado, movimiento, Timeline, MMDD, animación y batch.

## Pendiente de validar en ejecución

Se inspeccionaron en modo de solo lectura las DLL de HF4.2. Están presentes `MoreAccessories.dll` 2.0.21.1, `KK_Plugins/KK_MaterialEditor.dll` 5.0 y `NodesConstraints.dll` 1.7.1.0. La presencia y las firmas no acreditan que los plugins estén inicializados. No se consultó el servidor activo.

1. Probar cards reales, latencia con catálogos grandes y sustitución manteniendo cámara, pose, FKIK y fotograma tras la evaluación diferida del Animator.
2. Contrastar los interruptores y el reinicio tras alternar animación, FK y distintas faldas. Comprobar la estabilización visual con el reloj en marcha.
3. Duplicar ítems, editar materiales y shaders y comprobar aislamiento y persistencia en ítems y personajes tras guardar y recargar.
4. Añadir un accesorio en el slot 20 o superior, editar color y parent, guardar, cambiar de outfit y recargar. Validar los parches de MoreAccessories y datos extendidos.
5. Repetir creación, transformación, color y parentado con cuatro undo y cuatro redo desde Studio y MCP. Probar también el historial manual, la recuperación desde checkpoint y la importación con mods ausentes.
6. Revisar constraints tras cambiar canales, plantillas con distintas cards y la interacción con Timeline, VNGE y MMDD en una escena real.
