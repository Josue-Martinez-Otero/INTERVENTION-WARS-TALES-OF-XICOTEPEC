# Rama core-gameplay-map · Plan 1/3 — Estructura, sistemas core y Sandbox

## Objective
Dejar la estructura de carpetas del GDD, la configuración de navegación/capas y todos los scripts core (cámara RTS, selección, unidades, combate, niebla, altura) funcionando en `Sandbox_TestMap`.

## Changes
- `Assets/` - (create) carpetas faltantes del GDD §02: `Audio/{Music,SFX,Voice}`, `Materials/{Terrain,Units,Environment}`, `Models/{Characters,Weapons,Environment,Vehicles}`, `Prefabs/{Heroes,Allies,Environment}`, `Scripts/{Units,Environment,Debug,Editor}`, `Textures/Heightmaps`, `UI/Debug`
- `Assets/Models/Characters/MateoGris/` - (move) los 4 FBX de Mateo + `BakedMaterial.mat`; rig cambiado a Humanoid
- `Scripts/Camera/RTSCameraController.cs` - (create) WASD/flechas, arrastre botón central, touch drag + pinch, zoom 12–45 m, Q/E rotación, pitch 45–55°, `mapBounds`
- `Scripts/Controllers/UnitSelectionAndMovement.cs` - (create) clic/caja de selección (ratón y táctil), clic derecho → `NavMeshAgent.SetDestination` + marcador en suelo, formación simple
- `Scripts/Units/UnitDefinition.cs` - (create) ScriptableObject: nombre, facción, HP, escudo, velocidad, rango, daño, tipo de daño, curación/s, sigilo, vuela, lista de habilidades
- `Scripts/Units/UnitStats.cs`, `UnitCombat.cs`, `UnitAbilityCaster.cs`, `UnitAnimationDriver.cs`, `EnemyPatrol.cs`, `HealthBar.cs` - (create) vida/escudo/muerte, auto-ataque a rango, habilidades prototipo (AreaDamage/AreaHeal/AreaBuff/Reveal/Stun con cooldown), parámetro `Speed` + triggers `Attack`/`Die`, patrulla por waypoints con `VisionCone` y alerta, barra de vida world-space
- `Scripts/Environment/FogAndStealthZone.cs`, `HighGroundModifier.cs`, `DualNavMeshSystem.cs`, `LevelAtmosphere.cs`, `TacticalPoint.cs` - (create) mecánicas §04 + niebla/luz por escena + puntos de teletransporte con nombre
- `Assets/Scenes/Sandbox_TestMap.unity` - (create) terreno plano 200×200 m con una colina de +6 m, una zona de niebla, NavMesh horneado, cámara RTS y `EventSystem`

## Relevant Assets and Quirks
- Unity **6000.6.7f1**, URP **17.6.0** (`Assets/Settings/PC_RPAsset`, `Mobile_RPAsset`).
- `activeInputHandler: 1` → **solo Input System 1.20.1**. Prohibido `UnityEngine.Input`; usar `Mouse.current`, `Keyboard.current`, `EnhancedTouch` y `InputSystemUIInputModule` en el EventSystem. `InputSystem_Actions.inputactions` (mapas Player/UI) no se modifica; la cámara lee dispositivos directamente.
- `com.unity.ai.navigation` **2.0.17** ya instalado → `Unity.AI.Navigation.NavMeshSurface`, `NavMeshModifier(Volume)`.
- NavMesh dual: añadir área `Navigable_Water` y agent type `Boat` vía `execute_script` sobre `Unsupported.GetSerializedAssetInterfaceSingleton("NavMeshProjectSettings")`; `Walkable_Ground` = área Walkable con `agentSlope 45`.
- Capas actuales: solo `Water`(4). Crear `Ground`, `Units`, `Enemies`, `StealthZone`; tags `Hero`, `Ally`, `Enemy`.
- Mateo: FBX con `animationType: 2` (Generic); clips disponibles `Walking`, `Running`, `rest` (no hay Idle/Attack/Die propios). Cambiar a Humanoid con ModelImporter.
- `Assets/Sounds/{Music,SFX,Voice}` están vacías → se mueven a `Assets/Audio/` (el GDD pide `Audio`). Carpetas existentes `Prefabs/{Buildings,Units}` y `Scripts/{Combat,Managers,UI}` se conservan.
- Tu cuenta de Meshy no hace falta conectarla: Aura genera modelos, rig e imágenes con sus propias herramientas (Plan 2 y 3). La ventana `Assets/ai.meshy/MeshyBridgeWindow` es opcional.
- Todos los scripts registran con `Debug.Log("[Sistema] ...")` (selección, órdenes, detección, sigilo, bonus de altura, muertes).

## Steps
- [ ] 1. Crear carpetas, mover Mateo a `Models/Characters/MateoGris` y `Sounds/*` a `Audio/`, set Humanoid (`execute_script` + `rename_asset`/AssetDatabase.MoveAsset) [depends: none]
- [ ] 2. Crear capas/tags (`set_layer`/`execute_script`) y área `Navigable_Water` + agent `Boat` en NavMeshProjectSettings (`execute_script`) [depends: none]
- [ ] 3. Escribir scripts de `Scripts/Units/` y `Scripts/Environment/` (`write_file`) y `check_compile_errors` [depends: 1]
- [ ] 4. Escribir `RTSCameraController.cs` y `UnitSelectionAndMovement.cs` (`write_file`) y `check_compile_errors` [depends: 3]
- [ ] 5. Crear `Sandbox_TestMap.unity` (`create_scene`, `create_terrain`, `execute_script` para colina, NavMeshSurface bake, cámara, EventSystem, 2 cápsulas de prueba aliado/enemigo) [depends: 2,4]
- [ ] 6. Verificar con `unity_verification_agent` [depends: 5]

## Verify
- Compilación limpia; en Play Mode de `Sandbox_TestMap`: WASD/zoom/Q-E mueven la cámara sin salir de `mapBounds`.
- Selección por clic y por caja; clic derecho mueve la cápsula sobre la colina; el log muestra el bonus de altura al atacar desde arriba y `isHiddenInFog=true` al entrar en la zona de niebla.
