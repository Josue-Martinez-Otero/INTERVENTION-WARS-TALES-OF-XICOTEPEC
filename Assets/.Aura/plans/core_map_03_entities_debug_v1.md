# Rama core-gameplay-map · Plan 3/3 — Entidades y Panel Debug

## Objective
Crear los 9 prefabs del GDD §05 (modelos IA riggeados, armas en la mano, estadísticas y habilidades prototipo) y el `MapDebugPanel` (F1), validando toda la rama en Play Mode.

## Changes
- `Assets/Models/Characters/` - (create) modelos generados y riggeados (face_limit 10000, T-pose): `ValeriaCerbero`, `DiegoGaleon`, `DonRamiro`, `DraSofia`, `SkeletonSoldier`, `BlazonGuardian`, `AscendedPraetorian`; `DronChispas` sin rig (cuadricóptero)
- `Assets/Models/Weapons/` - (create) `Rifle_C14`, `Cannon_ARC8`, `SMG_Sombra`, `BoltRifle_Machete`, `Pistol_9mm`, `PlasmaCarbine`, `Staff_Destructor`, `AntimatterCannon`
- `Assets/Data/Units/` - (create) 9 `UnitDefinition` con los valores exactos del GDD (ej. Mateo HP 650 / 4.5 m/s / 18 m / 28 Balístico; Pretoriano HP 2400 / escudo 800 / 4.3 / 75)
- `Assets/Animations/Characters/AC_Hero.controller`, `Animations/Enemies/AC_Enemy.controller` - (create) estados Idle / Locomotion (blend `Speed`) / Attack / Die
- `Assets/Prefabs/Heroes/` (3), `Prefabs/Allies/` (3), `Prefabs/Enemies/` (3) - (create) modelo + arma emparentada al hueso `RightHand` + `CapsuleCollider` + `Rigidbody` cinemático + `NavMeshAgent` + `UnitStats`/`UnitCombat`/`UnitAbilityCaster`/`UnitAnimationDriver` + `HealthBar`; enemigos con `EnemyPatrol`
- `Scripts/Debug/MapDebugPanel.cs` - (create) Canvas generado en código, F1: cargar 3 niveles, teletransporte a `TacticalPoint`s de la escena, toggle niebla + gizmos runtime de radios de sigilo/conos, spawn de héroes/aliados/enemigos en el cursor
- `Assets/Prefabs/UI/Debug/MapDebugPanel.prefab` - (create) colocado en las 4 escenas junto a un escuadrón de héroes en `TacticalPoint` Base y enemigos en sus posiciones

## Relevant Assets and Quirks
- Depende de Planes 1 y 2 (scripts, escenas, TacticalPoints, capas, agent `Boat`).
- Mateo ya existe (`Models/Characters/MateoGris`, Humanoid tras Plan 1) → no se regenera; su prefab usa ese FBX + clips `Walking`/`Running`.
- `rig_model_from_mesh` solo funciona con modelos generados por Aura (sidecar `_metadata.json`); se usa `rig_model=true` al generar. Si un rig falla, se informa y ese prefab queda con el modelo estático (no se reintenta automáticamente).
- **Animaciones**: solo existen `Walking`, `Running`, `rest`. Los modelos riggeados se configuran Humanoid para reutilizar esos clips; Idle/Attack/Die se crean como clips simples (`create_animation_clip` + curvas: retroceso de arma, caída) — prototipo, no animación final.
- Nombre del hueso de la mano varía (`RightHand`, `mixamorig:RightHand`, `Hand_R`): se resuelve con `Animator.GetBoneTransform(HumanBodyBones.RightHand)` en `execute_script`.
- Las habilidades del GDD (Muro Aegis, Artillería, Salto Gravitatorio, etc.) se implementan como entradas de `UnitAbilityCaster` con efectos prototipo + logs, no con VFX finales.
- Generación: 7 personajes + 8 armas + 1 dron = 16 modelos (consume créditos; fallos se reportan sin reintento).
- Panel UGUI requiere `EventSystem` con `InputSystemUIInputModule`.

## Steps
- [x] 1. Generar y riggear los 8 personajes y el dron (`generate_model_from_text`, `rig_model=true`), moverlos a `Models/Characters/` y set Humanoid [depends: Planes 1,2]
  - Nota: los 7 personajes se generaron con `rig_model=true` pero el servicio devolvió `.glb` (importador GLTFast, sin opción Humanoid). Se construyeron Avatars humanoides con `AvatarBuilder` (`<Nombre>_Avatar.asset`): los 7 son `isHuman=True`, `isValid=True`. Mateo sí se pasó a Humanoid vía `ModelImporter`.
- [x] 2. Generar las 8 armas (`generate_model_from_text`) en `Models/Weapons/` [depends: none]
- [x] 3. Crear 9 `UnitDefinition` y los 2 Animator Controllers con clips prototipo (`execute_script`, `create_animator_controller`, `modify_animator_controller`) [depends: 1]
  - Nota: `AC_Hero`/`AC_Enemy` tienen Idle (clip `rest`) + Locomotion (blend 1D por `Speed` con `Walking`/`Running`). Attack y Die NO tienen estado/clip (no existe clip humanoide de ataque/muerte): `UnitAnimationDriver` los resuelve en código (retroceso del arma y caída).
- [x] 4. Construir los 9 prefabs con arma en `RightHand` y componentes (`execute_script`, `create_prefab`) [depends: 2,3]
  - Nota: los scripts de Plan 1 (`UnitStats`, `UnitCombat`, `UnitAbilityCaster`, `UnitAnimationDriver`, `EnemyPatrol`, `HealthBar`, `HighGroundModifier`) no existían en el proyecto; se escribieron aquí con la especificación de Plan 1 para que los prefabs pudieran formarse.
- [x] 5. Escribir `MapDebugPanel.cs`, crear su prefab y colocarlo con escuadrón + enemigos en las 4 escenas (`write_file`, `execute_script`, `save_scene`) [depends: 4]
  - Nota: Plan 2 no se ejecutó, así que `Level1_FogForest`, `Level2_HydroDam` y `Level3_CrestBastion` **no existen**. El panel quedó colocado en `Assets/Scenes/Sandbox_TestMap.unity` (escena nueva creada como host: terreno 200×200 con colina, NavMesh horneado, 3 héroes, 3 aliados, 3 enemigos, 2 `TacticalPoint` y una `FogAndStealthZone`). Sus botones de nivel avisan con `LogWarning` mientras esas escenas no estén en Build Settings.
- [x] 6. Validación final con `unity_verification_agent` según el DoD §6.1 [depends: 5]
  - Resultado: `claim=pass`, `VERDICT: working`. Sin errores de consola. No verificable todavía: cambio de escenario a Level1/2/3 y lanchas del Nivel 2 (esas escenas no existen).

## Verify
- 9 prefabs en `Prefabs/Heroes|Allies|Enemies` con stats del GDD y arma visible en la mano.
- Play Mode: F1 abre el panel; cambia de nivel, teletransporta, alterna niebla/radios, spawnea unidades que navegan por pendientes (y lanchas por agua en L2) y combaten; cero errores en consola.
