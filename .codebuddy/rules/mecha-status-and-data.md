> 本文件是 `AGENTS.md` 中「Mecha Work In Progress / Data」章节的原文副本。拆出原因：桌面端 `<project_context>` 只注入 AGENTS.md 前 8000 字符，其后内容读不到，在这里补齐。改动 `AGENTS.md` 后请同步本文件（原文起始锚点：`### Mecha Work In Progress`）。

### Mecha Work In Progress

- P0 (ground <-> air loop: `VerticalPolicy`, Flight, Fall) and P1a (`Dash` /
  `Sprint` / `DashGate`) are implemented. The per-module audit
  (`docs/superpowers/plans/2026-10-14-mecha-motion-module-audit.md`) took over the
  old P1 plan's Task 3 and is finished; what is left is its numbers pass plus the
  old plan's Task 4 (P1b: LightLand / HardLand) and Task 5 wrap-up, in
  `docs/superpowers/plans/2026-09-17-mecha-p1-dash-sprint-land.md`.
- Airborne states play no animation yet. Dash takes its speed from a time profile
  (`PeakSpeed` / `AccelDuration` / `DecelDuration` in `MechaDashData`): it starts at
  the entry speed, ramps to the peak, then falls back to the sprint speed for the
  hand-off, with the clip's timeline as the clock. It has no consecutive-dash limit:
  the clip's EndTime is the only pacing knob, and a dash can only be re-entered after
  the state has handed off. All four stop motions are baked and animation-driven: the stop skeleton plays
  the clip and feeds its `NormalizedTime` to the curve, so displacement and animation
  cannot drift apart — a stop with no clip throws. Every stop is interruptible on any
  frame (ARPG parity): a throttle edge re-dashes, movement input returns to locomotion.
- The legacy player deceleration-to-baked-curve migration is finished: no `TODO`
  markers and no `[Obsolete]` members remain.

### Data

- Mecha parameter assets: `Assets/ScriptableObjects/Characters/Mecha/`. `MechaSO`
  holds `InputData`, `RotationData`, `GroundedData`, `AirborneData`,
  `ManeuverData`, `StopData` and `VerticalData`; each state's own data classes
  live under `Data/States/`, mirroring the state tree. `Mecha.asset` carries the
  live values.
- Collision-shape parameters stay on the component, matching the legacy player:
  `MechaPlayer.GroundingData` (probe layer/distance, float force, and the capsule
  default height / centre / radius plus `StepHeightPercentage`) is serialized per
  instance and drives the `CapsuleCollider` through `MechaCapsuleSizing`. Do not
  move it back into `MechaSO`: a shared asset cannot reach the scene objects that
  reference it, which is what forced the removed `ApplyToPlayersUsing` scene scan.
- Legacy player data: `Assets/Scrips/Characters/Player/Data/` (`Animation/`,
  `States/`, `Layers/`, `Colliders/`).
- Combo assets: `Assets/ScriptableObjects/Characters/Player/CombatSO/`
