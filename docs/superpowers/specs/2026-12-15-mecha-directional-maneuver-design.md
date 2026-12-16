# 机娘空战机动全向化设计（8 向 Dash / 4 向 Sprint / 4 向 Brake）

- 日期：2026-12-15
- 范围：子项目 B（16 条 Charakuru 空战动画批量导入与烘焙、`MechaIntent.Facing` 扩展、`MechaDirectionalResolver`、8 向 Dash / 4 向 2D 混合 Sprint / 4 向 Brake 状态机改造、测试与 PlayMode 实机验收）

## 1. 背景与目标

- Charakuru 侧已定稿并导出 16 条纯骨骼 FBX（82 骨，30 fps）：
  - 8 条 Dash：`Mecha_Dash_{F,FL,L,BL,B,BR,R,FR}.fbx`（20 帧 / `0.633 s`，非循环，`Speed = 1.0` 原速播放，尾帧稳停在高速滑行态衔接 Sprint / Brake）
  - 4 条 Sprint：`Mecha_Sprint_{F,B,L,R}.fbx`（31 帧 / `1.00 s`，无缝循环）
  - 4 条 Brake：`Mecha_Brake_{F,B,L,R}.fbx`（20 帧 / `0.633 s`，非循环，3.0 m C1 单调减速）
- 现有 `MechaDashState`、`MechaSprintState`、`MechaManeuverStoppingState` 均只播单条前向占位动画，且入场/持续期间强制将机身朝向对齐位移方向。
- 本次目标：将 16 条动画导入 `ARPG-mecha` 并完成状态机全向化，同时严格遵守 `AGENTS.md` 中的架构不变量（运动层不碰相机、`MechaThruster` 唯一速度写入点、`MechaMovementState` 唯一 `MoveRotation` 写入点、`MechaEnemy` 同构复用）。

## 2. 动画资产目录与导入规范

```text
Assets/Animations/Characters/Mecha/
├── MechaUpperBody.mask   （已有）
├── Dash/                 Mecha_Dash_{F,FL,L,BL,B,BR,R,FR}.fbx
├── Sprint/               Mecha_Sprint_{F,B,L,R}.fbx
└── Brake/                Mecha_Brake_{F,B,L,R}.fbx
```

- 通过 Editor 工具脚本批量导入并配置 `ModelImporter`：
  - `animationType = ModelImporterAnimationType.Human`、`avatarSetup = CreateFromThisModel`，使凛音、`Cian`、`Enemy_YBot` 等 Humanoid 角色均可自动重定向复用；
  - `Sprint` 4 条设置 `loopTime = true`；`Dash` 8 条与 `Brake` 4 条设置 `loopTime = false`；
  - `Brake` 4 条通过项目既有 `AnimationMotionBaker` 烘焙速度曲线生成 4 份 `AnimationMotionData` 写入 `Mecha.asset`。

## 3. 核心架构与数据流

### 3.1 `MechaIntent.Facing`（决策层与执行层解耦）
- 在 `MechaIntent` 末尾新增 `public Vector3 Facing { get; }`（构造参数 `Vector3 facing = default`，不破坏任何既有调用点）。
- 语义：世界空间水平归一化期望朝向；`Vector3.zero` 表示「不指定独立朝向，身体跟随移动方向」。
- **玩家侧（`MechaInputReader` 统一组装，`MechaPlayer.Update()` 零改动）**：
  - `MechaInputReader` 构造时增加 `Transform selfTransform` 与 `MechaLockOnDriver lockOnDriver` 参数（空值抛 `ArgumentNullException`），`Read()` 保持无参，内部读取 `lockOnDriver.LockOnController.IsLockedOn ? lockOnDriver.LockOnController.CurrentTarget : null` 并通过 `ResolveFacing` 完成水平投影，一次性构造完整 `MechaIntent`；
  - `MechaPlayer.Update()` 一行不改，仅在 `Awake()` 多传入 `transform` 与 `LockOnDriver`；
  - 软锁与无目标时 `Intent.Facing = Vector3.zero`，两者移动行为完全一致（自由顺向移动，播 `F`）。
- **敌人侧（`EnemyBrain`）**：可按需填入朝向目标的水平方向或保持默认 `Vector3.zero`，无需修改状态机。

### 3.2 纯函数方向解析（`Utilities/Motion/MechaDirectionalResolver.cs`）
无状态纯 C# 静态类，不依赖相机或 `MonoBehaviour`：
- `enum MechaOctant { F, FR, R, BR, B, BL, L, FL }`
- `enum MechaQuadrant { F, R, B, L }`
- `ResolveOctant(Vector3 facing, Vector3 moveDir)`：计算 `SignedAngle(facing, moveDir, Vector3.up)`，以 45° 为一扇区映射至 8 向（`[-22.5°, 22.5°)` → `F`、`[22.5°, 67.5°)` → `FR` 等）；`facing` 或 `moveDir` 零向量时返回 `F`。
- `ResolveQuadrant(Vector3 facing, Vector3 moveDir)`：以 90° 为一扇区映射至 4 向（`[-45°, 45°)` → `F`、`[45°, 135°)` → `R`、`[-135°, -45°)` → `L`，其余 `B`）；零向量时返回 `F`。
- `ResolveLocalPlanarDirection(Vector3 facing, Vector3 moveDir)`：返回 `Vector2(Vector3.Dot(right, moveDir), Vector3.Dot(facing, moveDir))` 供 Sprint 2D 混合树消费。

### 3.3 状态机改造（保持单一 `MoveRotation` 与单一速度写入权威）

1. **`MechaMovementState` 基类**：
   - 将 `Rotate()` 中的目标朝向解析抽为 `protected virtual Vector3 ResolveRotationDirection()`，默认返回 `stateMachine.ReusableData.Intent.Move`；各状态直接读取 `stateMachine.ReusableData.Intent.Facing != Vector3.zero` 判断是否具备独立朝向（不新增冗余派生辅助方法）。

2. **`MechaDashState`（离散 8 向 Dash）**：
   - 位移方向 `dashDirection = HasMovementInput() ? Intent.Move : GetNoseDirection()` 入场锁定不变（不中途转向）。
   - 若 `Intent.Facing != Vector3.zero`：入场 `SnapRotationToDirection(Intent.Facing)`，按 `ResolveOctant(Intent.Facing, dashDirection)` 播放对应 8 向 `ClipTransition`；
   - 否则：保持现状 `SnapRotationToDirection(dashDirection)`，播放 `DashData.Animation`（即 `F`）。
   - 速度剖面（`PeakSpeed` / `AccelDuration` / `DecelDuration` / `ResolveRampDurations`）保持不变。

3. **`MechaSprintState`（4 向 2D 混合树 Sprint）**：
   - 覆写 `ResolveRotationDirection()`：`Intent.Facing != Vector3.zero` 时返回 `Intent.Facing`（机身持续阻尼面向锁定目标），否则回退 `base.ResolveRotationDirection()`（自由顺向）。
   - 播放 `SprintData.DirectionalMixer`（Animancer `MixerTransition2D`，`Type = Directional`，含 `F(0,1)` / `B(0,-1)` / `L(-1,0)` / `R(1,0)` 4 条循环 clip）：
     - 有独立朝向时，每帧将 `ResolveLocalPlanarDirection(GetNoseDirection(), Intent.Move)` 平滑写入混合树 `Parameter`；
     - 无独立朝向时，参数设为 `(0, 1)`（纯 `Sprint_F`）。

4. **`MechaManeuverStoppingState`（离散 4 向 Brake）**：
   - 滑行方向保持 `entryDir = GetEntryDirection()`（沿当前速度惯性刹停，曲线驱动速度衰减）。
   - `Enter()` 时按 `Intent.Facing != Vector3.zero` 选择 `AnimationMotionData`：
     - 有独立朝向：`SnapRotationToDirection(Intent.Facing)` 并按 `ResolveQuadrant(Intent.Facing, entryDir)` 从 `StopData.GetManeuverMotion(quadrant)` 选对应 4 向 `AnimationMotionData`；
     - 否则：选 `StopData.ManeuverMotion`（即 `Brake_F`）。

### 3.4 数据结构与兼容性
- `MechaDashData`：保留原有 `Animation`（作为 `F` 方向，兼容既有 `MechaDashSpeedProfileTests`），补充 7 个方向 `ClipTransition` 字段（`ForwardLeft / Left / BackLeft / Back / BackRight / Right / ForwardRight`）与 `GetAnimation(MechaOctant)`；全部 8 条 `Speed = 1.0f`。
- `MechaSprintData`：保留 `Speed`、`ExitInputGrace` 与 `Animation`（作为 `F` 兜底/兼容），新增 `DirectionalMixer`（`DirectionalMixerTransition2D`）。
- `MechaStopData`：保留 `ManeuverMotion`（作为 `F`），新增 `ManeuverMotionBack`、`ManeuverMotionLeft`、`ManeuverMotionRight` 与 `GetManeuverMotion(MechaQuadrant)`。

## 4. 测试与验收标准

1. **纯逻辑单测（`MechaDirectionalResolverTests.cs`）**：覆盖 8 扇区中心角与 ±22.5° 边界角、4 扇区中心角与 ±45°/±135°/180° 边界角、局部 2D 投影正交性、零向量兜底。
2. **资产护栏测试（`MechaDirectionalAnimationAssetTests.cs`）**：校验 `Mecha.asset` 上 8 条 Dash、4 条 Sprint（含 `loopTime=true`）、4 条 Brake（含烘焙曲线）均已正确配置且非空，8 条 Dash 时长均能容纳 `AccelDuration + DecelDuration`。
3. **既有回归全绿**：`MechaDashCurveTests`、`MechaDashSpeedProfileTests`、`MechaArchitectureTests`、`RinneCharacterAssetTests`、`MissileAssetTests` 全绿。
4. **PlayMode 实机验收**：
   - 无锁与软锁下按 WASD + Dash / Sprint / Brake 均为顺向前冲；
   - 中键硬锁敌人后按 8 个方向触发对应 8 向 Dash、绕敌连续换向丝滑触发 4 向 2D 混合 Sprint、松手触发对应 4 向 Brake；
   - Console 零报错，测完退出 PlayMode 并回读 `is_playing=false`。
