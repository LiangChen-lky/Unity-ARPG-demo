> 本文件是 `AGENTS.md` 中「Legacy Player Composition / Combat / Weapons and Projectiles / Animation Motion」章节的原文副本。拆出原因：桌面端 `<project_context>` 只注入 AGENTS.md 前 8000 字符，其后内容读不到，在这里补齐。改动 `AGENTS.md` 后请同步本文件（原文起始锚点：`### Legacy Player Composition`）。

### Legacy Player Composition

- `Assets/Scrips/Characters/Player/Player.cs` is the legacy composition root.
- The Player GameObject owns the single `PlayerInput` instance.
- `Player` exposes the configured weapon through `IWeaponController`; weapon
  implementations do not subscribe to input independently.
- Player settings are stored in ScriptableObjects under
  `Assets/ScriptableObjects/Characters/Player/`.

### Combat

The hit contract (`Hit/HitContract.cs`) is shared infrastructure: both the
mecha's projectiles and the legacy `CombatExecutor` resolve hits through
`IHitReceiver`. `CombatExecutor` itself is still constructed by
`PlayerMovementStateMachine` only. The mecha has no hit receiver or health of
its own yet, so bullets aimed at the player do nothing.

- `PlayerAttackState` orchestrates combo timing, animation transitions, and
  state changes only.
- `CombatExecutor` owns target acquisition, hit-box queries, combat event
  cursors, and attacker effects.
- Targets implement `IHitReceiver` and receive an immutable `HitContext`
  instead of attacker-owned configuration objects.
- `HitContext` carries only confirmed-hit facts (source position, forward,
  `AttackForce`, damage). Do not add hit-animation, weapon, or movement fields
  to it or to `ComboInteractionConfig` — those are receiver-owned.
- **Receivers own their own reaction.** `EnemyHitReceiver` implements
  `IHitReceiver` directly and only turns damage into `EnemyStats`. There is no
  shared receiver base and no receiver-side hit effect: the impact effect
  belongs to the ammunition (see "Weapons and Projectiles"). A future stun,
  knockback or hit animation lands in `EnemyHitReceiver`, not in `HitContext`.
- `CombatEffectSpawner` is stateless and injected into `CombatExecutor`.
  Direct prefab instantiation remains the future object-pooling boundary.
- `ComboConfig.Validate` throws on inconsistent authoring. Extend that
  validation rather than adding silent runtime fallbacks.
- Do not add a global singleton, event bus, or second input owner without a
  concrete cross-system requirement. The old `Singleton`/`MonoSingleton`
  infrastructure was removed; do not reintroduce it.

### Weapons and Projectiles

Weapons are **prefab assets, instantiated at runtime** — never scene objects. A
weapon prefab roots on a component implementing `IFirearm`; `MechaWeaponMount`
(required by `MechaPlayer`) finds the model's socket by name, instantiates the
prefab under it, and exposes `IFirearm` to the firing state. The mount is the
only bridge: nothing else in the mecha stack knows what a weapon is.

- **Character to weapon is a direct call, not an event.** `MechaFireShootingState`
  fires at `MechaFiringData.ShootTime` by calling
  `WeaponMount.Weapon.Fire(FiringAim.AimPoint)`. A single producer to single
  consumer control path stays a compile-time reference; an event bus here would
  turn "gun not wired" into "nothing happens, silently".
- **Socket convention:** every character prefab carries an empty node named
  `WeaponSocket` (under `Right wrist` for the mecha). `Firearm.SocketName`
  matches it by string; renames must be applied to the prefab, not just the scene
  instance.
- **Projectile data lives on the projectile prefab** (speed, sweep radius, range,
  damage, force, impact effect). A character's `MechaFiringData` carries only
  `ShootTime`; swapping ammunition is swapping a prefab reference.
- **Visual is a child of the projectile prefab**, not a field: swapping the look
  means swapping a nested prefab under the projectile root. Particle systems on
  it emit by distance (`rateOverTime = 0` + `rateOverDistance`), so they need only
  the projectile's own `transform.position` movement — no Rigidbody, no mover
  script.
- **The impact effect belongs to the ammunition and plays on every hit**, enemy
  or environment, at `hit.point` facing `hit.normal`. It is the projectile's own
  prefab field, so swapping ammo swaps the impact look.
- **Hit filtering is geometry, not layers.** `Projectile.TryFindHit` sweeps with
  `Physics.SphereCastAll`, takes the nearest hit, and skips anything whose
  transform is the shooter's scene root or a child of it. Any collider stops a
  bullet: enemies decide the reaction through `IHitReceiver`, props just stop it.
  Do not add a bullet layer mask.

### Animation Motion

Horizontal movement for stop, attack and one-shot mecha actions is baked from
Root Motion offline and replayed at runtime. The only interface between the
editor and runtime halves is the serialized `AnimationMotionData`.

- `Player/Data/Animation/AnimationMotionData.cs` is the serialized payload
  (`SpeedCurve`, `RotationCurve`, `BakedDuration`), read-only at runtime.
- `Player/Editor/AnimationMotionBaker/` is the bake pipeline: scanner →
  sampler → validator → writer, driven by `AnimationMotionBakerWindow`
  (menu: Tools → Animation → Animation Motion Baker). Settings persist to
  `ProjectSettings/AnimationMotionBakerSettings.asset`.
- `Player/Utilities/Motion/MotionDriver.cs` replays a baked curve onto the
  Rigidbody in two modes: `Begin(data, direction)` locks one horizontal
  direction (SpeedCurve only, vertical velocity preserved), while
  `Begin(data)` follows the current forward each physics step and replays
  `RotationCurve` as incremental yaw (rotation + velocity single write).
  `Stop()` intentionally does not zero velocity.
- `MechaPlayer/Utilities/Motion/MechaCurveSampler.cs` is the mecha twin: same
  sampling contract, but it never touches the Rigidbody. `MechaMovementState`
  samples it once per physics step and hands the velocity to `MechaThruster`
  while applying the yaw itself.
- Runtime code must not author `AnimationMotionData`, and bake code must not
  touch scene or runtime objects.
