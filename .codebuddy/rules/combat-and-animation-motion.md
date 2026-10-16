> 本文件是 `AGENTS.md` 中「Legacy Player Composition / Combat / Animation Motion」章节的原文副本。拆出原因：桌面端 `<project_context>` 只注入 AGENTS.md 前 8000 字符，其后内容读不到，在这里补齐。改动 `AGENTS.md` 后请同步本文件（原文起始锚点：`### Legacy Player Composition`）。

### Legacy Player Composition

- `Assets/Scrips/Characters/Player/Player.cs` is the legacy composition root.
- The Player GameObject owns the single `PlayerInput` instance.
- `Player` exposes the configured weapon through `IWeaponController`; weapon
  implementations do not subscribe to input independently.
- Player settings are stored in ScriptableObjects under
  `Assets/ScriptableObjects/Characters/Player/`.

### Combat

Combat is wired to the legacy stack only: `CombatExecutor` is constructed by
`PlayerMovementStateMachine`. The mecha has no weapon, hit receiver, or lock-on
integration yet. When it gets one, extract the shared parts instead of copying
the `Player` wiring.

- `PlayerAttackState` orchestrates combo timing, animation transitions, and
  state changes only.
- `CombatExecutor` owns target acquisition, hit-box queries, combat event
  cursors, and attacker effects.
- Targets implement `IHitReceiver` and receive an immutable `HitContext`
  instead of attacker-owned configuration objects.
- `HitReceiverBase` is the default hit-reaction MonoBehaviour (faces the
  attacker, plays a force-indexed effect). It is not an Enemy base class; both
  player and enemy receivers subclass it. `EnemyHitReceiver` is the scene
  implementation `CombatExecutor` resolves via `GetComponentInParent`.
- `HitContext` carries only confirmed-hit facts (source position, forward,
  `AttackForce`, damage). Do not add hit-animation, weapon, or movement fields
  to it or to `ComboInteractionConfig` — those are receiver-owned.
- `CombatEffectSpawner` is stateless and injected into `CombatExecutor`.
  Direct prefab instantiation remains the future object-pooling boundary.
- `ComboConfig.Validate` throws on inconsistent authoring. Extend that
  validation rather than adding silent runtime fallbacks.
- Do not add a global singleton, event bus, or second input owner without a
  concrete cross-system requirement. The old `Singleton`/`MonoSingleton`
  infrastructure was removed; do not reintroduce it.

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
