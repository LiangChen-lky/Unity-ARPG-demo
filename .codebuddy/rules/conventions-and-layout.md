> 本文件是 `AGENTS.md` 中「Conventions / File Organization」章节的原文副本。拆出原因：桌面端 `<project_context>` 只注入 AGENTS.md 前 8000 字符，其后内容读不到，在这里补齐。改动 `AGENTS.md` 后请同步本文件（原文起始锚点：`## Conventions`）。

## Conventions

- Data classes follow the `[Character][Feature]Data` naming convention.
  - State/config containers held long-term take the `...Data` suffix, whether
    serialized (`MechaVerticalData`, `PlayerRotationData`) or a plain runtime
    container (`MechaReusableData`).
  - Immutable values passed across a layer boundary (one-shot, read-only, never
    serialized) are named after their content, without the suffix. The existing
    precedent is `HitContext` (`Hit/HitContract.cs`); `MechaIntent`
    follows that tier rather than `...Data`.
- ScriptableObjects use the existing `ScriptableObject/` menu paths.
- Keep state `Enter`/`Exit` subscriptions paired.
- Preserve serialized field names and script `.meta` files when moving
  Unity-owned resources.
- Set velocity by direct `linearVelocity` assignment, never
  `AddForce(..., ForceMode.VelocityChange)`. `AddForce` defers to the solver,
  so the value is not visible for the rest of the same `FixedUpdate`, and two
  "set" calls in one step sum instead of overwriting each other. The legacy
  `Player` stack still uses the `AddForce` idiom; do not copy it into the
  mecha stack.
- Prefer existing project patterns and keep changes scoped to the subsystem
  being modified.

## File Organization

```text
Assets/
|-- Animations/
|-- InputActions/                       # one asset, Player + Mecha maps
|-- Prefabs/Characters/Players/
|-- Scenes/
|-- Scrips/
|   |-- Hit/                            # HitContract (HitContext + IHitReceiver)
|   |-- Characters/
|   |   |-- Enemy/
|   |   |-- MechaPlayer/                # target stack (final form)
|   |   |   |-- Data/                   # Mecha*Data, States/{Movement,Firing}, ScriptableObject/MechaSO
|   |   |   |-- Editor/                 # CharacterModelSwitcher (character swap tool)
|   |   |   |-- MechaPlayer.cs
|   |   |   |-- StateMachine/
|   |   |   |   |-- Movement/           # State/, State/{Grounded, Airborne, Maneuver, Stopping}
|   |   |   |   `-- Firing/             # State/ (Idling, Shooting)
|   |   |   `-- Utilities/              # Input, Motion, Velocity, Colliders, Effects, Firing, Debug
|   |   `-- Player/                     # legacy stack + shared character infra
|   |       |-- AttackSystem/           # CombatExecutor, CombatEffectSpawner
|   |       |-- Data/                   # Player*Data, Animation/AnimationMotionData
|   |       |-- Editor/                 # AnimationMotionBaker pipeline
|   |       |-- Player.cs
|   |       |-- StateMachine/Movement/
|   |       `-- Utilities/              # Input (PlayerInput), Cameras, Colliders, Motion
|   |-- StateMachine/
|   |-- UI/                             # MechaCrosshair (centre cross + lock marker)
|   `-- Weapons/
|       |-- Data/                       # legacy melee parameters
|       |-- Swords/                     # legacy melee (untouched)
|       `-- Firearms/                   # IFirearm + Firearm + Projectile
|-- ScriptableObjects/
`-- Tests/Editor/
```
