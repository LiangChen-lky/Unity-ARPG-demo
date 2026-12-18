# AGENTS.md

This file provides guidance to coding agents working in this repository.

## Project Overview

This is a Unity 6.5.3f1 (6000.5.3f1) action RPG demo in which the character is a
mecha that fights on the ground and in the air.

**`MechaPlayer` is the target character stack and the final form.** New character
work goes there. The older `Player` stack (humanoid ARPG movement + combo combat)
is legacy: it is still live in `SampleScene`, and several of its subsystems are
shared infrastructure the mecha depends on, but it receives no new features. See
"Character Stacks" below.

`AGENTS.md` is the tracked source of truth for architecture. `/CLAUDE.md` is
git-ignored and local-only; do not rely on it as a second copy to keep in sync.

Note: the scripts folder is `Assets/Scrips` (no 't'). This spelling is
intentional and used throughout the project.

Code identifiers are English; inline comments are written in Chinese. Match the
surrounding comment language when editing.

## Architecture

### Character Stacks

| Stack | Root | Live in | Status |
|---|---|---|---|
| Mecha (final) | `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs` | `Assets/Scenes/MechaSandbox.unity` | Target; all new character work |
| ARPG humanoid (legacy) | `Assets/Scrips/Characters/Player/Player.cs` | `Assets/Scenes/SampleScene.unity`, `Assets/Prefabs/Player.prefab` | Kept working, no new features |

The mecha depends on infrastructure that still lives under `Characters/Player/`,
so that directory is shared character infrastructure plus the legacy player, not a
mecha-owned module:

- `Player/Utilities/Input/PlayerInput.cs` — the single input owner. It exposes
  both the `Player` and `Mecha` action maps from one `PlayerInputAction`
  instance; do not create a second input owner.
- `Player/Data/Animation/AnimationMotionData.cs` and
  `Player/Editor/AnimationMotionBaker/` — the baked motion payload and the bake
  pipeline, shared by both stacks.
- `Hit/`, `Targeting/`, `Weapons/`, `Characters/Enemy/` — hit contract, targeting,
  projectiles and enemies. `Hit/` and `Targeting/` are domain directories at the
  same tier as `Weapons/`: contracts between an attacker and a solver, not owned
  by any character stack. `CombatExecutor` still lives under
  `Characters/Player/AttackSystem/` and is constructed by the legacy state machine,
  which is frozen — do not modify `Characters/Player/`.

### State Machine

- `Assets/Scrips/StateMachine/StateMachine.cs` contains the shared state machine
  implementation, used by both stacks.
- `MechaMovementStateMachine` and `PlayerMovementStateMachine` own their concrete
  states; neither reimplements transitions.
- `IMechaAgent`（`MechaPlayer/IMechaAgent.cs`）是状态机与共享武器/导弹挂载对宿主的全部要求：
  `Data` / `Rigidbody` / `Animancer` / `Thruster` / `CurveSampler` /
  `MovementStateMachine` / `RuntimeData` / `AttackTarget` / `Weapon` /
  `AttackTargetPosition`。两棵状态机只依赖该接口，`MechaPlayer` 与 `MechaEnemy`
  各自实现（旧 `Enemy.cs` 保留给 `SampleScene` 遗留受击靶不动）。
- **每棵角色栈各有一棵速度权威树**：`MechaThruster` 是唯一 `linearVelocity`
  写入点，`MechaMovementState` 是唯一 `MoveRotation` 调用点。`MechaEnemy` 复用同一套
  状态机与推力器，规则自动成立；`MechaArchitectureTests` 同时扫描两个角色目录。
- **决策层与执行层分离**：`EnemyBrain` 只写 `RuntimeData.Intent`（含 `Facing`
  驱动 4 向环绕/后撤），不碰 `Rigidbody`；数据流严格单向：`EnemyPerception`（视野
  锥 + 近身 360° + 受击事件 + 小队警报 + 战斗记忆）每帧产出只读
  `EnemyPerceptionSnapshot` → `EnemyBrain` 统一触发小队警报、调用 `EnemySteering`
  （距离带 + 8 向 Context Steering 避障/避同伴）与导弹 Token 裁决 → 写入
  `MechaIntent`。`EnemyCombatCoordinator` 由场景组件 `EnemySquadHost`（懒加载）
  持有，不设全局单例；`MechaEnemy` 仅作薄组合根接线。枪械与导弹挂载
  （`MechaWeaponMount` / `MechaMissileMount`）敌我共用，导弹由组合根 `Update`
  显式调用 `Tick()` 消费边沿。
- Concrete states follow the `[Character][StateName]State` naming convention
  (`MechaFlightState`, `PlayerAttackState`).

### Mecha Character

`MechaPlayer` is a thin composition root: component lookup, state machine
construction, Unity lifecycle forwarding. No movement rules live there. The
movement model this stack implements is
`docs/superpowers/specs/2026-10-14-mecha-motion-model.md` — that document is the
authority and wins over any plan or spec.

- `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs` disables PhysX gravity
  (`useGravity = false`); vertical motion is owned by the thruster.
- Movement HFSM: `MechaMovementState` is the root state. Each physics step it
  runs exactly one of two mutually exclusive segments: the **curve segment**
  (while `MechaCurveSampler.IsActive`, so a one-shot action drives displacement
  and yaw) or the **input segment** (damping toward the input direction plus a
  tier-speed candidate).
  `MechaGroundedState` adds the ground-only states (`MechaIdlingState` and
  `MechaLocomotionState` -> `MechaWalkingState` / `MechaRunningState`) and owns
  `Ascend -> Flight` plus "probe lost -> Fall". `MechaAirborneState` is its
  airborne peer: it owns the throttle-edge dash and the landing rule (movement
  input at touchdown -> `Sprint`, held until input clears). Each airborne state
  decides when to look: Fall classifies soft / hard from the height it snapshots
  in `Enter`, Flight never classifies and always lands soft. The stop family
  lives in `State/Stopping/` (`MechaStoppingState` skeleton + walk / run / maneuver
  stops; all three may be interrupted on any frame), a peer of `Grounded/`,
  `Airborne/` and `Maneuver/`. Flight and Fall
  are airborne states and do **not** inherit `MechaGroundedState`; Dash and
  Sprint are ground-and-air and must not either.
- `MechaRuntimeData` survives state changes. Rotation-damping state must live
  there, never in a field of a state — swapping states would reset the damping
  and visibly stutter.
- Dash locks its direction on entry (`MechaDashState`): the direction is taken
  once (movement input, else nose) and handed to `SnapRotationToDirection`, so
  displacement and facing share one source and cannot disagree; a dash cannot be
  steered while it runs. **Steering a dash was tried twice and rejected both
  times** — a lateral `TurnAccel` on the displacement only (17° over a whole
  dash, body never turns, reads as drift not steer), and reusing the normal
  `Rotate()` (87° of sideslip at 0.37 s, "turns too fast"). The temptation is to
  copy AC6's `boostMoveSub*AccelMPSS`, but those belong to Boost, not Quick
  Boost: none of the 18 `quickBoost*` fields is a steering term, and QB has no
  `Sub` member at all. Leave the lock alone unless the body-turn rate question
  is answered first, and `MovementAcTypeParam` has no body-facing field to
  answer it with.
- **The movement layer does not know what a camera is.** `MechaIntent.Move` is a
  world-space horizontal `Vector3` (`y = 0`, normalized, zero when there is no
  input), not a stick vector. The stick-to-world projection happens once, in
  `MechaInputReader`, which takes the basis `Transform` as a constructor
  argument. So `MechaMovementState` reads a direction that is already resolved
  and `MainCameraTransform` appears nowhere under `StateMachine/`.
  A non-player character reuses the whole movement state machine by constructing
  a `MechaIntent` — it does not need a camera, an `Animator` rig, or the player
  input owner.
- Firing is a peer state machine, not a movement state: `MechaFiringStateMachine`
  lives in `StateMachine/Firing/`, a sibling of `StateMachine/Movement/`, and
  owns Animancer layer 1 with `MechaFiringData.UpperBodyMask` and does nothing
  else. `MechaFireIdlingState.Enter` fades that layer to zero and subscribes
  `Fire.started`; `Exit` unsubscribes. `MechaFireShootingState.Exit` unbinds
  `OnEnd` and fades the layer out. There is no cooldown timer: being in
  `ShootingState` *is* the cooldown. Fire gating blocks only `MechaDashState` /
  `MechaStoppingState`, read from `MechaMovementStateMachine.CurrentState`.

**Lock-on (AC6-style light lock).** Three pieces in `Utilities/LockOn/`, split so
each answers exactly one question:

- `MechaLockOnController` picks / switches / drops the target and never touches
  the camera. **Selection runs every frame**, so it also runs while the lock mode
  is off (soft lock): `IsLockedOn` is only the mode bit the middle mouse button
  toggles, and it says nothing about whether a target exists. Target lost
  (unavailable, beyond `MaximumDistance`, or out of the rect) only replaces the
  target — it never clears the mode.
- `MechaCameraController` reads the look input and writes `CinemachinePOV`. It
  never sees the target list. While `IsPlayerDriving` it writes nothing at all,
  so the mouse always wins; `FollowResumeDelay` of stillness hands control back.
  It also owns the **body-follow rate**: `ApplyPivotRate` maps horizontal speed
  onto the three `FramingTransposer` damping values, so the camera lags further
  the faster you go. That call sits at the top of `Update`, **before** the four
  early returns (`target == null`, `IsPlayerDriving`, look-angle failure,
  pulling), because body-follow is a property of the camera rig and has nothing
  to do with whether anything is locked. Putting it at the end would silently
  confine it to hard-lock frames. Do not move it into `MechaLockOnDriver`
  either — that instance is a three-line wiring site on purpose.
- `MechaLockOnDriver` (same GameObject as `MechaPlayer`, requires it) is the only
  place that wires the two: `HandleInput -> LockOnController.Update ->
  CameraController.Update`, three lines, one site.

**`CurrentTarget` is the single public outlet.** It is non-null only while the
target is inside the centre viewport rect (`ViewportSize`, default 0.6x0.5), so
the crosshair, the aim solver and the camera all read the same value and a
target you cannot see can never be aimed at. Consumers reach it as
`mecha.LockOnDriver.LockOnController.CurrentTarget`; `MechaPlayer` exposes only
the `VirtualCamera` field and the `LockOnDriver` property.

**There is no AC6-style `crossing` suppression, deliberately.** AC6 lowers the
lock chase rate to 0.01 for 0.5 s when you flash past a target
(`crossingLockRotChaseRate` / `crossingLastTime` / the distance and relative
velocity thresholds), because its lock survives the target leaving the view and
needs an explicit release. Here the rect already does the releasing: a target
past roughly 31.6° off-centre leaves the 0.6×0.5 rect, `IsTargetUsable` fails,
and the camera gets `null` on the same frame. Adding a rate cut on top would
make the camera give up **earlier** than it already does — the target would still
be inside the rect while the camera stopped tracking it. Do not port those four
fields without replacing the rect-based loss rule first. (If that rule is ever
replaced, note the shipped speed threshold would scale by *speed ratio*, not by
body length: AC6 uses 50 of a 100 m/s peak, so the equivalent here is ~15 m/s,
not 50 × 0.167.)

Soft lock is that same query with the mode bit off: `CurrentTarget` is non-null
whenever a target sits inside the rect, press or no press. Soft and hard lock
share one set of rules (`ViewportSize`, `MaximumDistance`, the same
`FindBestTargetInRect`), so a soft target always satisfies the hard-lock
conditions and the middle button only sets the mode — it never re-picks. The
camera is the one consumer that must tell the two apart, so `MechaLockOnDriver`
filters at the call site (`IsLockedOn ? CurrentTarget : null`) instead of gaining
a second accessor; `MechaCameraController` never reads `IsLockedOn` and decides
purely on `target == null`.

`[DefaultExecutionOrder(-100)]` puts the whole driver ahead of
`MechaPlayer.Update`, so firing in that frame already sees this frame's target.
Construction therefore waits for `Start`: `Data` / `Input` / the main camera are
assigned in `MechaPlayer.Awake`, which runs after a -100 driver's own `Awake`.

`MechaCrosshair` uses `+100` for the opposite reason. These are the only two
execution-order declarations in the project and they point in opposite
directions, so do not merge them: the driver wants to run **before** its
consumers, while the crosshair must run **after** its producer —
`CinemachineBrain` declares no execution order at all (so it is 0) and only
writes the camera transform in its own `LateUpdate`, which is why the crosshair
projects in `LateUpdate` at order +100 instead of in `Update`.

Lock-on changes the camera only — never the body's facing. `MechaMovementState`
stays the single `MoveRotation` writer, and because movement takes its direction
from the camera forward, "locked means walk toward the target" falls out of the
existing chain instead of being a new rule.

Switching targets pulls the camera with an under-damped spring
(`x'' + 2*zeta*omega*x' + omega^2*x = 0`, semi-implicit Euler) rather than
snapping; `SwitchPullSmoothTime` is the period, `SwitchPullDamping` the ratio.
This integration is stable only while `omega * dt < 2`, i.e. above 10 fps at the
shipped `SwitchPullSmoothTime` of 0.1 — a frame hitch longer than that makes the
gap oscillate instead of decay.

- Aiming is Fire-only and self-contained: `MechaFiringAim` (`Utilities/Firing/`)
  builds a runtime rig at `MechaPlayer.Start` — Spine `MultiAimConstraint` plus a
  right-arm `TwoBoneIKConstraint` over RightUpperArm/RightLowerArm/RightHand.
  `ComputeAimYaw` projects character forward and aim direction onto the horizontal
  plane first, so elevation never leaks into waist yaw. `AimYawState` advances and
  reanchors the target yaw before clamping to `MechaFiringData.TwistLimits`;
  `Update(float deltaTime)` slews applied twist toward the clamped target at 720°/s
  with a 24° per-call cap so reanchor or a long hitch cannot snap the waist. Only
  `Snap` bypasses slew for explicit initialization, and stopping fire resets it.
  `ResolveAxis(spine, root.forward)`
  is only a startup dominant-axis approximation, and `worldUpType=None` means
  `upAxis` is not used for correction; runtime acceptance must measure the
  constrained Spine direction. The spine weight follows `AnimancerLayer.Weight`.
  Right-arm reach is `HandReachRatio` (default 0.90) times the measured upper+lower
  arm length. Its target weight is the larger of the yaw residual and vertical
  offset ramps, smoothed toward target with `deltaTime/0.08` and multiplied once
  by the firing layer weight; `targetPositionWeight=1`, `targetRotationWeight=0`,
  `hintWeight=0.6`. `Update(float deltaTime)` accepts an explicit frame step for
  deterministic probes; the parameterless overload uses `Time.deltaTime`.
  Front-reachable poses let the v5 right-arm animation play without IK; large yaw
  residual or elevation engages IK. `ElbowHintState` parallel-transports its pole
  along the frame-to-frame hand direction, with a vertical/zero-direction fallback
  only for the first sample or a near-antipodal jump; hint offsets stay scaled by
  arm length. This avoids a fixed pole reference's singularity near vertical aim.
  WeaponSocket rotations (and 七实's offset)
  are calibrated on Y Bot/Enemy_YBot, 七实, and 洁塔薇 so the actual
  `Firearm.Muzzle` points forward at the firing frame; Rinne/Cian were already
  within tolerance and stay untouched. `Firearm.Fire` still aims from actual
  `Muzzle.position` to the aim point, so visual muzzle direction and projectile
  direction are verified separately. Movement and the input layer are never touched.

**Crosshair** (`Assets/Scrips/UI/MechaCrosshair.cs`) is two parts, not one:

- The centre cross (`Parts`) is the muzzle direction as a fact — with no target
  the shot still leaves along `cameraTransform.forward` — so it stays put and
  never changes colour. Tinting it on lock would imply the bullet bends.
- `Marker` is four corner brackets, not a box outline: each corner is a
  `RectTransform` pinned to one corner of the marker with two `Image` arms (one
  horizontal, one vertical), so the outline only exists near the corners and the
  middle of each side is empty. Each arm stretches along one axis via anchors and
  keeps a fixed `thickness` on the other, which is why resizing is a single
  `sizeDelta` write on the marker root. `MechaCrosshair` caches the eight images
  once in `Awake` (`GetComponentsInChildren<Image>`) instead of walking
  `childCount` per frame, so depth can change without touching the update loop.
  It follows `CurrentTarget` through three states:

| State | On screen | Colour | Scale |
|---|---|---|---|
| no target | centre | `IdleColor` black `0/0/0/0.6` | 1.0 |
| soft lock | on the target | `SoftColor` white `1/1/1/0.5` | 1.0 |
| hard lock | on the target | `LockedColor` amber `1/0.8/0.2/0.9` | `MarkerLockedScale` 1.15 |

Two visual rules exist because the marker is a projection, not a lookup:
`SmoothDamp` with `MarkerSmoothTime` runs every frame so the bracket set trails
rather than snaps, and a target that leaves the rect parks it for
`MarkerHoldTime` before it flies back — `CurrentTarget` itself goes null the same
frame, only the motion is deferred. Without the hold, an edge-hugging target
makes the brackets sweep the half-width of the rect every few frames.

The projection unit is the canvas unit, not the pixel: `anchoredPosition` is
measured in the scaled canvas, so the viewport offset is multiplied by
`((RectTransform)rootCanvas.transform).rect`, never by `Canvas.pixelRect`.
The two differ whenever `CanvasScaler` scales (here 1920x934.27 against
1418x690, a ratio of 1.35), and because the error scales with the distance from
screen centre it is invisible on a centred target and grows to ~96 px at 0.76
viewport — the symptom is "the marker drifts off the target while the mecha
moves". The pass criterion is the distance between
`RectTransformUtility.WorldToScreenPoint(null, Marker.position)` and
`camera.WorldToScreenPoint(target.LockPoint.position)`, which is 0.00 px at
every target position once the unit is right.

**Input intent.** `MechaInputReader` (`Utilities/Input/`) is the only code that
touches `MechaActions`, and the only code that knows the device. It translates
input into an immutable `MechaIntent` (`Move`, `Gear`, `ThrottleHeld`,
`Vertical`, `FireHeld`, `Missile`); states switch on the result and never on
the device.

- `MechaIntent` carries levels, never edges. Input is sampled once per dynamic
  frame and consumed by 0..N physics steps, so a "just pressed this frame" flag
  would be dropped or double-consumed. Consumers that need an edge compare the
  level against the previous frame themselves.
- `MoveGear` / `VerticalIntent` are enums so impossible combinations (ascend and
  descend together) cannot be expressed; the conflict rule exists in exactly one
  place (`MechaInputReader.ResolveVertical`).
- The walk/run tier is decided once in the reader. Movement states must not
  re-compare speed thresholds.
- The reader owns the **stick-to-world projection**: it takes the basis
  `Transform` as a constructor argument and turns the stick vector into a world
  horizontal direction before `MechaIntent` is built. A null basis throws
  `ArgumentNullException` rather than silently falling back. This is why
  `MainCameraTransform` appears nowhere under `StateMachine/` and why a
  non-player character can drive the same state machine.

**Vertical policy.** States set a `MechaVerticalPolicy` (`GroundFloat`,
`FlightControl`, `Ballistic`, `DashGate`) on `MechaRuntimeData`;
`MechaThruster.PhysicsUpdate` is the only place that turns a policy into
vertical velocity. States must not write `linearVelocity.y` themselves.

**Single velocity composition point.** `MechaThruster` is the one place per
physics step that composes and writes velocity. "Single" means states never
touch `linearVelocity` and the composition happens once per step — not that
literally one method assigns it: `MechaGrounding.ApplyFloatForce` writes the
vertical component on behalf of the thruster and must only be reached through
`MechaThruster` (`GroundFloat`, or the grounded non-ascending branch of
`DashGate`). States only *submit* a horizontal candidate
(`SetHorizontalVelocity`); a step with no submission keeps its inertia. The
thruster writes last, in `MechaPlayer.FixedUpdate`, after
`MovementStateMachine.PhysicsUpdate()`.

**Grounding.** `MechaGrounding.CheckGround()` is the single grounding
decision: the thruster calls it once per physics step, plus once from the
`MechaGrounding` constructor. The constructor probe means an instance that has
never probed cannot exist: `IsGrounded` is a plain `bool` whose default
`false` already means "airborne", so "not probed yet" would otherwise be
silently read as airborne by the state readers in `Update`. `ApplyFloatForce`
only consumes that result instead of re-deciding. It deliberately does not
compare the body against the float height — a body that has settled below the
target would then be judged airborne, the float branch would never run again,
and the mecha would hover in place.

**Single rotation writer.** `MechaMovementState` is the only caller of
`Rigidbody.MoveRotation`: continuous movement damps toward a target yaw, and a
curve-driven one-shot action applies the incremental yaw from the curve there.
While `MechaCurveSampler.IsActive`, damping stands down — the switch is the curve
being *active*, not whether the current step produced a sample, so the first
physics step of an action cannot be rotated twice. Every production curve
action uses the locked-direction overload, so the curve supplies speed only; the
curve-driven overload (incremental yaw) is kept as the `MotionDriver` twin and is
covered by `MechaCurveSamplerTests`.

**Motion curves.** `MechaCurveSampler` (`Utilities/Motion/`) samples a baked
`AnimationMotionData` into a `MechaCurveSample` and never touches the
Rigidbody. Its `Begin` overloads mirror the legacy `MotionDriver`'s two modes, but take the
starting normalized progress as well: an active curve always has progress, so the
illegal "active without progress" state cannot be constructed. The split between
sampling and writing is deliberate — do not merge the two classes without
deciding whether the mecha keeps its one-write-per-step discipline.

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
  Same-faction targets (`Targetable.Faction` != `None` matching the shooter) neither
  block the sweep nor take damage; environment colliders without `Targetable` block
  every faction.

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

### Mecha Work In Progress

- P0 (ground <-> air loop: `VerticalPolicy`, Flight, Fall) and P1a (`Dash` /
  `Sprint` / `DashGate`) are implemented. The per-module audit
  (`docs/superpowers/plans/2026-10-14-mecha-motion-module-audit.md`) took over the
  old P1 plan's Task 3 and is finished; what is left is its numbers pass plus the
  old plan's Task 4 (P1b: LightLand / HardLand) and Task 5 wrap-up, in
  `docs/superpowers/plans/2026-09-17-mecha-p1-dash-sprint-land.md`.
- Airborne states play their own loops (`MechaFlightData.Animation` /
  `MechaFallData.Animation`). Dash takes its speed from a time profile
  (`PeakSpeed` / `AccelDuration` / `DecelDuration` in `MechaDashData`): it starts at
  the entry speed, ramps to the peak, then falls back to the sprint speed for the
  hand-off, with the clip's timeline as the clock. Both ramp durations are
  floored at `2 * Time.fixedDeltaTime` in `ResolveRampDurations`: a value below
  one physics step makes the ramp unsampleable, which is exactly how the original
  `AccelDuration = 0.01` silently turned the whole ramp into a one-step jump to
  the peak. Shipped values are 30 / 0.10 / 0.12 — the ramp is 5 steps at
  170 m/s², the plateau 41% of the clip, and the displacement 9.11 m (1.89× the
  sprint's same-duration travel). It has no consecutive-dash limit:
  the clip's EndTime is the only pacing knob, and a dash can only be re-entered after
  the state has handed off. All four stop motions are baked and animation-driven: the
  stop skeleton plays the clip and feeds its `NormalizedTime` to the curve, so
  displacement and animation cannot drift apart — a stop with no clip throws. Every
  stop is interruptible on any frame (ARPG parity): a throttle edge re-dashes,
  movement input returns to locomotion.
- The legacy player deceleration-to-baked-curve migration is finished: no `TODO`
  markers and no `[Obsolete]` members remain.

### Data

- Mecha parameter assets: `Assets/ScriptableObjects/Characters/Mecha/`. `MechaSO`
  holds `InputData`, `RotationData`, `GroundedData`, `AirborneData`,
  `ManeuverData`, `StopData`, `VerticalData` and `FiringData`; each state machine's
  own data classes live under `Data/States/{Movement,Firing}/`, mirroring
  `StateMachine/{Movement,Firing}/`. `Mecha.asset` carries the live values.
- Collision-shape parameters stay on the component, matching the legacy player:
  `MechaPlayer.GroundingData` (probe layer/distance, float force, and the capsule
  default height / centre / radius plus `StepHeightPercentage`) is serialized per
  instance and drives the `CapsuleCollider` through `MechaCapsuleSizing`. Do not
  move it back into `MechaSO`: a shared asset cannot reach the scene objects that
  reference it, which is what forced the removed `ApplyToPlayersUsing` scene scan.
- `Characters/MechaPlayer/Editor/CharacterModelSwitcher/` (Tools -> Characters ->
  Character Model Switcher) is the mecha-only character swap tool: it replaces the
  prefab instance under `Player`, rebinds `_Animator` and `MechaSO`, and writes
  `GroundingData`'s default capsule numbers plus `CameraLookAt.localPosition.y`.
  It looks up `MechaPlayer`, so it does nothing in the legacy scene; the
  `CapsuleCollider` is left to `MechaCapsuleSizing`, and weapons are not involved.
- Legacy player data: `Assets/Scrips/Characters/Player/Data/` (`Animation/`,
  `States/`, `Layers/`, `Colliders/`).
- Combo assets: `Assets/ScriptableObjects/Characters/Player/CombatSO/`

## Development

### Unity Editor

- Use Unity 6.5.3f1 (6000.5.3f1).
- Scenes: `Assets/Scenes/MechaSandbox.unity` for mecha work;
  `Assets/Scenes/SampleScene.unity` for the legacy stack.
- Default target platform: Windows.

### Build Check

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

Unity generates the `.csproj` files. Refresh or regenerate them after adding
or removing scripts.

### Tests

EditMode tests live in `Assets/Tests/Editor/` and run from the Unity Test
Runner in EditMode:

- `CombatArchitectureTests.cs` guards the combat contract, attack-state
  boundary, single input owner, scene serialization cleanup, and removal of
  obsolete infrastructure.
- `AnimationMotionDataTests.cs`, `AnimationMotionBakerTests.cs`, and
  `MotionDriverTests.cs` cover the motion bake pipeline and the legacy runtime
  driver.
- Mecha coverage: `MechaCurveSamplerTests.cs`, `MechaThrusterHorizontalTests.cs`,
  `MechaThrusterVerticalTests.cs`, `MechaCapsuleSizingTests.cs` are pure
  computation tests.
- `MechaArchitectureTests.cs` guards the mecha authority split by scanning the
  mecha scripts: only `MechaThruster` / `MechaGrounding` assign `linearVelocity`,
  only `MechaMovementState` calls `MoveRotation` or samples the motion curve,
  and `AddForce` is absent. The state transition table is deliberately not
  covered yet — it is expected to churn until P1 lands.
- `Unity6MigrationBehaviorTests.cs` and `ForwardPlusToonShaderTests.cs` cover
  the Unity 6 migration (`Unity6Migration` category).

To run a single test or class from the CLI:

```powershell
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter MotionDriverTests -logFile -
```

These are architectural guardrails, not behavior tests. Run them after touching
combat, input, motion, or scene structure.

### Input

- Input actions are under `Assets/InputActions/`. One asset holds two maps:
  `Player` (legacy stack) and `Mecha` (`Movement`, `WalkToggle`, `Throttle`,
  `Ascend`, `Descend`, `Look`, `LockOn`).
- Regenerate the C# class from Unity after changing an `.inputactions` asset.
- Input actions must be enabled and disabled in matching lifecycle methods.
- **Two inputs bypass `MechaIntent` on purpose, and only these two:**
  - `MechaCameraController` reads `MechaActions.Look` directly. Camera input
    belongs to the camera, at the same tier as `CameraZoom` reading
    `CinemachineInputProvider`; routing it through the intent would make the
    movement layer the owner of camera look.
  - `MechaLockOnController` subscribes `MechaActions.LockOn.started`. It is an
    event (a mode toggle), while `MechaIntent` carries levels only — a level
    would re-toggle every frame.
- Other event-style inputs are subscribed by their consumer the same way:
  `MechaFireIdlingState` subscribes `Fire.started` in its `Enter` and
  unsubscribes in `Exit`; `PlayerLockOnController` subscribes
  `LockOn.started` on the legacy stack.

## Conventions

- Data classes follow the `[Character][Feature]Data` naming convention.
  - State/config containers held long-term take the `...Data` suffix, whether
    serialized (`MechaVerticalData`, `PlayerRotationData`) or a plain runtime
    container (`MechaRuntimeData`).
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
