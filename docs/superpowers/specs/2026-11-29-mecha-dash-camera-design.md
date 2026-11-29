# 设计：冲刺手感与相机模块（对照 AC6）

日期：2026-11-29
状态：待用户复核（未批准，未落码）
范围：机娘栈（`MechaPlayer` / `MechaSO` / `MechaSandbox`）；**不改** ARPG `Player` 栈

## 0. 前置声明：推翻运动模型的两条

`specs/2026-10-14-mecha-motion-model.md:5` 要求推翻其条款必须显式写明。本文推翻以下两条，理由见 §2、§3：

| 被推翻条款 | 原文位置 | 原文 | 新裁决 | 理由 |
|---|---|---|---|---|
| 冲刺朝向 | `mecha-motion-model.md:36` | 「入场由 `MechaDashState` 锁方向并调基类 `SnapRotationToDirection` 一次性落笔；**冲刺期间不再刷新目标角**」 | 入场仍锁方向，但**允许极小的侧向加速度**把速度矢量掰弯 | 完全锁死使冲刺失去「仍在驾驶」的反馈；AC6 的「直冲感」来自 `R = v²/a_sub` 的平方衰减，不是硬锁 |
| Dash 速度 | `mecha-motion-model.md:53` | 「前 `AccelDuration` 升到 `PeakSpeed`、中段保持、末 `DecelDuration` 回落到 Sprint 速度交棒」 | **形状不变**，但 `AccelDuration` 必须 ≥ 2×`FixedDeltaTime`，且 `PeakSpeed` 按角色尺度重定 | 现值 `AccelDuration=0.01` < `FixedDeltaTime=0.02`，加速段**在物理步里根本不存在**（见 §2.1） |

同时本文**强化** `mecha-motion-model.md:72`「不把战斗 / 锁定 / 相机写进运动层」——§1 把运动层里最后两行相机引用删掉。

---

## 1. 问题与量化证据

用户反馈：「冲刺手感很奇怪，和 AC6 差距很大，镜头跟随有问题，冲刺曲线也有问题。」

三条缺陷，全部带证据。

### 1.1 Dash 加速段在物理步里不存在

`MechaDashState.cs:53`：

```csharp
if (elapsed < accelDuration)   // accelDuration = 0.01
```

`FixedDeltaTime = 0.02`（`ProjectSettings/TimeManager.asset`），首次采样 `elapsed` 已是 0.02，**永远进不去加速分支**。实测曲线（剪辑 `m_StopTime=0.3333`、`_Speed=0.9` → Animancer `Length=0.3704`）：

| t (s) | v (m/s) | 等效加速度 |
|---|---|---|
| 0.000 | entry（0 或 13） | — |
| 0.020 | **40.00** | **1350 m/s²**（entry=13）／**2000 m/s²**（entry=0） |
| 0.040–0.220 | 40.00 恒定 | **0**（零加速度，无推背） |
| 0.240 | 36.47 | −180 m/s² |
| 0.360 | 14.87 | −180 m/s² |

后果：从静止起冲刺与从 13 m/s 续冲刺**感知相同**；位移恒为 12.39 m（entry=13）；「加速」这一信息完全丢失，剩 0.22 s 匀速滑行。

### 1.2 角色尺度下 40 m/s 过量

`MechaGroundingData` 实际胶囊 `defaultHeight=1.673`（场景序列化值），`defaultRadius=0.2`。以「身位/秒」衡量视觉速度：

| 对象 | 身高 (m) | 速度 (m/s) | 身位/秒 |
|---|---|---|---|
| 项目 Sprint | 1.67 | 13.0 | **7.8** |
| 项目 Dash 峰值 | 1.67 | 40.0 | **23.9** |
| AC6 巡航 | ~10 | ~60 | ~6.0 |
| AC6 QB 峰值 | ~10 | ~100 | ~10.0 |

AC6 的「快」建立在大形体上；同等的视觉速度感在本项目对应 **约 17~18 m/s**。当前 40 m/s 相当于把 AC6 QB 的速度套在人类体型上，画面里是闪烁而非冲刺。

相机侧同样失衡：`FramingTransposer.m_CameraDistance=3`、`SoftZone=0.8`，3 m 处画面宽 6.16 m、自由行程 4.93 m——40 m/s 下 **123 ms 跑满软区**，目标长期贴边界，画面上是持续高频摇晃。

### 1.3 相机跟随滞后是 AC6 的 2.5 倍

`MechaCameraController.cs:227` 用 `SmoothDampAngle(FollowSmoothTime=0.12)` 直写 POV 轴。SmoothDamp 稳态滞后 ≈ ω·smoothTime：

| 目标角速度 | 项目 (0.12) | AC6 (`lockRotChaseRate=0.3`/frame@60 → τ=47ms) |
|---|---|---|
| 60°/s | 7.2° | 2.8° |
| 200°/s | **24.0°** | 9.4° |
| 360°/s | 43.2° | 16.9° |

### 1.4 鼠标响应有 0.8 秒斜坡

`PlayerVirtualCinema` 的 `CinemachinePOV`：`m_SpeedMode: 1`（InputValueGain）、`m_AccelTime: 0.8`、`m_DecelTime` X 0.25 / Y 0.05。`AxisState.MaxSpeedUpdate` 走 `Damper.Damp(target−cur, accelTime, dt)`，`k = 4.605/0.8 ≈ 5.76`，**τ ≈ 0.174 s，99% 收敛需 0.8 s**。水平增益 0.16：鼠标 10 px/frame → 1.6°/frame = 96°/s，但起步被这个斜坡吃掉大半。

### 1.5 完全没有「速度感」机制

`FramingTransposer` 阻尼是固定值 `X 0.2 / Y 0.4 / Z 1.0`。`Damper.Damp` 的 `k = 4.605/dampTime`，稳态跟随滞后 = v/k：

| 轴 | dampTime | k (1/s) | 滞后 @13 m/s | 滞后 @40 m/s |
|---|---|---|---|---|
| X | 0.2 | 23.03 | 0.56 m | 1.74 m |
| Y | 0.4 | 11.51 | 1.13 m | 3.47 m |
| Z | 1.0 | 4.61 | 2.82 m | **8.69 m** |

三轴严重不同步（纵向滞后是横向的 5 倍），且**不随速度变化**——所以 13 m/s 与 40 m/s 的画面速度感几乎一致。AC6 的整套 `chrTransChaseRateParam_ChaseRateDecreaseBySpeed*` / `AccelMax*` 就是为这件事存在的，本栈一条都没有。

### 1.6 缺「擦身而过」压制

AC6 `LockCamParam`：`crossingLockRotChaseRate=0.01`、`crossingLastTime=0.5`、`crossingHorizontalDistanceThreshold=20`、`crossingRelativeVelocityThreshold=50`，退出后按 `lockRotChaseRateRecoverRateAfterCrossing=0.1`/frame 爬回。注释原文：「小さいほど自機の運動が直線になる」。本栈无对应实现。

### 1.7 运动层仍引用相机

`MechaMovementState.cs:211-212`：

```csharp
Vector3 forward = stateMachine.MechaPlayer.MainCameraTransform.forward;
Vector3 right   = stateMachine.MechaPlayer.MainCameraTransform.right;
```

这是运动层里仅剩的相机引用，与 `mecha-motion-model.md:72` 冲突，也使 `MechaMovementState` 无法被非玩家角色复用。

---

## 2. 决策

| # | 问题 | 结论 |
|---|---|---|
| 1 | 是否引入 `IMoveBasis` 接口 | **不引入**。耦合面只有一个方法里的两行，为一个实现造接口违反「不为重复两行造抽象」。需要第二个参考系时再抽，是纯机械重构 |
| 2 | 解耦方式 | `MechaIntent.Move` 由 `Vector2`（屏幕空间）改为 `Vector3`（世界方向），解析移到 `MechaInputReader`。幅度在 `ResolveGear` 已用尽，**零信息损失** |
| 3 | 相机模块形态 | 新建 `MechaCameraRig`（普通 C# 类，非 MonoBehaviour），把锁定跟随 + 速度感 + crossing + FOV 收进一处；`MechaCameraController` 并入后删除 |
| 4 | POV 加速度斜坡 | `m_AccelTime` 0.8 → 0.1；X `m_MaxSpeed` 0.16 保持（96°/s @ 10px/frame），Y 0.10 保持 |
| 5 | 锁定跟随曲线 | 弃用 `SmoothDampAngle`，改用 AC6 式指数率 `alpha = 1 − exp(−k·dt)`，`k` 由「每帧率」换算：`k = −ln(1−rate)·60` |
| 6 | 速度感 | 新增机位跟随层，`rate = clamp01(base − |v|/MaxSpeed·decSpeed − |a|/AccelMax·decAccel)`；**率上升才补间、下降瞬时**（照 AC6 `..._LerpRate` 注释） |
| 7 | 擦身而过 | 新增 crossing：`relSpeed > 50 && dist > 20` → 追尾率 × 0.03，持续 0.35 s，再按 recover 率爬回 |
| 8 | `PeakSpeed` | **40 → 18**（对齐 AC6 的 10 身位/秒）。改后位移 **5.98 m**（入场 13 m/s），比现在 12.39 m **少 52%** |
| 9 | `AccelDuration` | **0.01 → 0.12**；实际加速度由入场速度决定：entry=13 时 42 m/s²（4.2 g），entry=0 时 150 m/s²（15.3 g）。加钳制 `Mathf.Max(accelDuration, 2×FixedDeltaTime)` 防再次退化 |
| 10 | `DecelDuration` | 0.15 → 0.10，让三段装进 0.3704 s 且留 0.15 s 平台 |
| 11 | 冲刺转向 | 新增 `TurnAccel = 18 m/s²`（独立取值的侧向加速度，不按冲刺加速度比例推导——18/0.12 的 8% 只有 12）；速度矢量向输入方向掰，**不改`SnapRotationToDirection` 的入场落笔** |
| 12 | 冲刺朝向 | 朝向仍入场锁定（保住「一次落笔」），但位移方向可被 `TurnAccel` 微调 → 需要把 `dashDirection` 从只读改为逐步积分 |
| 13 | FOV | 新增随速度：`fov = base + (speed/MaxSpeed)·delta`，base 60、delta +8 |
| 14 | 是否改成 AC6 的加速度驱动算法 | **不改**。AC6 以 `quickBoostAccelMPSS`（m/s²）为作者量、速度与时长都是上限；本栈以 `AccelDuration`（秒）为作者量、加速度是推导量。在本栈参数下两者位移只差 0.21 m（5.98 vs 6.19 m，entry=13），屏幕上是 35 px，玩家分不出。理由见 §6.5 |

---

## 3. 结构

### 3.1 目标形态

```
MechaPlayer（组合根）
 ├─ MechaInputReader ── 持有参考系 Transform，输出 MechaIntent.Move（世界方向）
 ├─ MechaMovementStateMachine ── 只读 Intent.Move，零相机引用
 │    └─ MechaDashState ── 方向逐步积分（入场锁定 + TurnAccel 掰弯）
 └─ MechaLockOnDriver ── 仍是唯一接线点
      ├─ MechaLockOnController（不变）
      └─ MechaCameraRig（新，吸收 MechaCameraController）
           ├─ POV 输入（玩家驱动时让位）
           ├─ 锁定跟随（指数率 + 死区）
           ├─ 机位速度感（camPivot 平移跟随 + 率降权）
           ├─ 擦身而过（crossing 压制）
           └─ FOV 随速度
```

### 3.2 数据归属

| 参数 | 位置 | 说明 |
|---|---|---|
| `PeakSpeed` / `AccelDuration` / `DecelDuration` / `TurnAccel` | `MechaDashData` | 锁定方向模式属一次性动作，按模型 §4「差异是数值 → 进数据」 |
| 相机跟随率、`MaxChaseSpeed`、`AccelMax`、crossing 阈值、FOV | `MechaLockOnData` | 沿用现有归属，相机不碰运动层 |
| 参考系 Transform | `MechaInputReader` 构造参数 | 由 `MechaPlayer` 传入 `MainCamera.transform` |

---

## 4. Part A：`MechaIntent` 世界方向化

**改动三个文件，净删代码。**

### 4.1 `MechaIntent.cs`

```csharp
// 世界方向，已水平化归一化；无输入时为零向量。
public Vector3 Move { get; }
```

构造签名 `Vector2 move` → `Vector3 move`。

### 4.2 `MechaInputReader.cs`

构造新增 `Transform moveBasis`。`Read()`：

```csharp
Vector2 input = mechaActions.Movement.ReadValue<Vector2>();
Vector3 world = Vector3.zero;
if (input != Vector2.zero)
{
    Vector3 forward = moveBasis.forward;
    Vector3 right = moveBasis.right;
    forward.y = 0f;
    right.y = 0f;
    forward.Normalize();
    right.Normalize();
    world = forward * input.normalized.y + right * input.normalized.x;
}
```

与 `MechaMovementState.cs:208-220` **逐字等价**，只把参考系来源从 `MechaPlayer.MainCameraTransform` 换成构造参数，末尾不加 `.normalized()`。搬运不改行为。

### 4.3 `MechaMovementState.cs`

删除 `GetMovementDirection()`（:208-220）与 `GetDirectionAngle` 的调用方适配；三个调用点（`Move()`:74、`Rotate()`:84、`MechaDashState.Enter`:23）改读 `stateMachine.ReusableData.Intent.Move`。

`HasMovementInput()` 改判 `Intent.Move != Vector3.zero`。

### 4.4 必验行为差异

**只有一条**：解析时机从 `PhysicsUpdate` 挪到 `Update`，参考系采样提前一帧以内。`CinemachineBrain.m_UpdateMethod = 2`（SmartUpdate）会按目标 transform 的更新时钟在 Fixed / Late 间投票，差异可能是半帧或整帧。**必须在 Play 中对比高/低帧率下的转向手感，重点看 `MechaDashState.Enter` 锁定方向那一帧。**

方向**长度**不构成差异：`Intent.Move` 已是 `input.normalized`，扫遍俯仰 −89°~+89° 与任意偏航，合成方向模长恒为 1；数学上的 ±90° 因 `Mathf.Cos(90°)=6.1e-17` 不等于零而仍可归一化，且被 `CinemachinePOV` 垂直轴止于 ±90、`GetMaxSpeed()` 端点减速所挡，实际不可达。

---

## 5. Part B：`MechaCameraRig`

### 5.1 率与时间常数的换算

AC6 的 `Rate`（0..1，每帧残差比例）在 60 fps 下对应 `k = −ln(1−rate)·60`：

| rate/frame | k (1/s) | τ (s) | 用途 |
|---|---|---|---|
| 0.01 | 0.60 | 1.66 | 死区回归、crossing 期间 |
| 0.1 | 6.32 | 0.158 | crossing 恢复、机位基础率降权 |
| 0.3 | 21.4 | 0.047 | 锁定跟随基准 |
| 0.5 | 41.6 | 0.024 | 参数表切换 |

实现：

```csharp
float k = -Mathf.Log(1f - rate) * 60f;
float alpha = 1f - Mathf.Exp(-k * Time.deltaTime);
axis.Value += Mathf.DeltaAngle(axis.Value, target) * alpha;
```

### 5.2 锁定跟随

- 死区：`SoftDeadzone(err, half) = Sign(err) * Max(0, |err| − half)`
- 基准率 `FollowRate = 0.3`（τ≈47 ms，滞后 200°/s 时 9.4°）
- 死区回归率 `FollowReturnRate = 0.01`（极慢，防卡死在死区边界）
- 角速度上限 `MaxTurnSpeed = 180 deg/s`（照 AC6 `rotHiSpeed`）

### 5.3 机位速度感

```csharp
float baseRate = 0.3f;                                  // 照 chrTransChaseRateForNormal*
float speedK = Mathf.Clamp01(speed / maxChaseSpeed);     // maxChaseSpeed ≈ 30 m/s（按角色尺度缩放 AC6 的 250）
float accelK = Mathf.Clamp01(accel / accelMax);          // accelMax ≈ 30 m/s²
float target = Mathf.Clamp01(baseRate - speedK * 0.3f - accelK * 0.2f);
// 上升补间、下降瞬时
pivotRate = target > pivotRate ? Mathf.Lerp(pivotRate, target, 0.3f) : target;
camPivot = Vector3.Lerp(camPivot, charPos, 1f - Mathf.Exp(-k(pivotRate) * Time.deltaTime));
```

`camPivot` 作为 `FramingTransposer` 的跟随目标（或直接写 `VirtualCamera.Follow` 的位置），使「角色跑得越快，机位落后越多」。

### 5.4 擦身而过

```csharp
if (relSpeed > 50f * scale && distance > 20f * scale) crossingTimer = 0.35f;
if (crossingTimer > 0f) { crossingTimer -= dt; rate = 0.01f; }   // 相机放手
// 退出后按 0.1/frame 爬回 0.3
```

`scale` = 角色身高 / AC6 机甲身高 ≈ 0.167，阈值按此缩放（50→8.4 m/s、20→3.3 m）。

### 5.5 FOV 随速度

`fov = 60 + Mathf.Clamp01(speed / dashPeak) * 8f`，用指数率平滑，避免 Dash 进出时跳变。

---

## 6. Part C：Dash 曲线

### 6.1 参数

| 字段 | 现值 | 新值 | 依据 |
|---|---|---|---|
| `PeakSpeed` | 40 | **18** | 10 身位/秒，对齐 AC6 QB。位移 12.39 → 5.98 m |
| `AccelDuration` | 0.01 | **0.12** | 并在代码中钳制 ≥ 2×FixedDeltaTime；实际加速度 42~150 m/s² 随入场速度变 |
| `DecelDuration` | 0.15 | **0.10** | 三段装入 0.3704 s，平台段占 41% |
| `TurnAccel` | 新增 | **18** | 独立取值；整段 0.37 s 内最多转 21°，`R = v²/a = 18 m` |

### 6.2 改后位移

按 60 fps 逐物理步积分（入场速度 13 m/s = Sprint）：

| 参数 | 首步速度 | 峰值速度 | 位移 |
|---|---|---|---|
| 40 / 0.01 / 0.15（现） | **40.0**（加速段被跳过） | 40 | **12.39 m** |
| 18 / 0.12 / 0.10（新） | 13.83 | 18 | **5.98 m** |

**位移减 52%，不是「略减」。** 对比 Sprint 在同一剪辑时长内跑的 4.81 m：现状是 Sprint 的 2.58 倍，改后是 1.24 倍——玩家会感觉「冲刺只是跑快了一点」。

这是本设计最大的手感风险，且与加速算法无关：**它完全由 `PeakSpeed` 决定**。若验收时觉得冲刺不够猛，正确做法是先改相机（B1 的 SoftZone 0.8→0.35、Z damp 1.0→0.3），而不是把 `PeakSpeed` 调回去。

### 6.3 `PhysicsUpdate` 改动

```csharp
float elapsed = dashingAnimationState.Time;
float speed = ResolveSpeed(elapsed, dashingAnimationState.Length);   // 抽出，加钳制

// 方向逐步积分：入场锁定后的方向被侧向加速度掰弯
dashDirection = Vector3.RotateTowards(
    dashDirection, desiredDirection, turnAccel * dt / speed, 0f);
```

朝向仍由 `SnapRotationToDirection` 在 `Enter` 一次落笔；位移方向与朝向在冲刺中会**产生极小偏差**，这是设计意图（AC6 同形）。

### 6.4 钳制

```csharp
private void ResolveRampDurations(float clipLength)
{
    float floor = 2f * Time.fixedDeltaTime;
    accelDuration = Mathf.Max(dashData.AccelDuration, floor);
    decelDuration = Mathf.Max(dashData.DecelDuration, floor);
    ...
}
```

这道钳制是防回归的关键——没有它，任何人把 `AccelDuration` 调到 0.01 就会静默失去加速段。

注意它只保证「加速段存在」，不保证「加速段平缓」：钳到 2×dt = 0.04 s 时，40 m/s 对应的加速度仍是 1000 m/s²（entry=0）或 675 m/s²（entry=13）。平缓与否由 `AccelDuration` 的实际取值决定。

### 6.5 为什么不改成 AC6 的加速度驱动算法

AC6 的 QB 由三个独立字段控制（`MovementAcTypeParam`）：

```text
quickBoostMaxSpeedKMPH        速度上限
quickBoostAccelMPSS           加速度（m/s²），作者手填，不推导
quickBoostAccelTimeSec        加速时长上限（撞速度上限可提前结束）
quickBoostSpeedKeepTimeFrame  平台时长（帧，独立于动画）
（无专属减速段：QB 结束后由通用刹车接管）
```

本栈只有一个旋钮：剪辑长度 0.3704 s = `AccelDuration` + 平台 + `DecelDuration`。

**改算法的收益上限：**

| 入场速度 | 时长驱动（现） | 加速度驱动 a=80 | 差 |
|---|---|---|---|
| entry = 0 | 4.69 m | 4.07 m | −0.62 m |
| entry = 13 | 5.98 m | 6.19 m | +0.21 m |

两条曲线共享起点（entry）、终点（13 m/s）、总时长（0.3704 s）、峰值（18 m/s）四个量，只在开头的物理步形状不同（时长驱动 6 步，加速度驱动 entry=13 时只有 3 步），之后完全重合。0.21 m 在 3 m 机位的 1080p 画面上是 35 px，机体本身高 522 px。

且 `m_ZDamping = 1` 对应 τ = 0.217 s，是加速段 0.12 s 的 1.8 倍；一阶低通对这段斜坡只保留 25%，相机把这点差别又削掉四分之三。

**结论：** 换算法在视觉上不可辨，不换。真正能看出的是 `PeakSpeed`（位移差 51% 见 §6.2）与相机阻尼/软区（B1）。

若将来要做 AC6 式「短促加速 + 长平台」，必须先解开「剪辑长度 = 三段之和」这个绑定，把平台段做成独立字段、剪辑长度降级为上限。那时结构差异才会显现。**当前不做。**

## 7. 风险

| 风险 | 影响 | 对策 |
|---|---|---|
| 解析时机提前一帧 | 冲刺入场方向可能差一帧 | Play 中高低帧率对比；必要时在 `Enter` 复用上一物理步的方向 |
| `PeakSpeed` 40→18 | 用户可能觉得「不够快」 | 先按尺度改，若仍嫌慢则改相机侧（拉远 `CameraDistance`、加 FOV），**不再单纯加速度** |
| 指数率替换 SmoothDamp | 手感差异明显 | 先只改锁定跟随，确认后再改机位层 |
| `camPivot` 引入第二位置源 | 可能与 `FramingTransposer` 打架 | 优先写 `Follow` 目标而非直接写相机位置 |
| crossing 阈值按 `scale` 缩放后偏小 | 频繁误触发 | 先在 Play 里打日志标定，不直接上线 |

---

## 8. 任务拆分

| # | 任务 | 依赖 | 可独立验收 |
|---|---|---|---|
| A1 | `MechaIntent` 改世界方向 + Reader 注入参考系 + 状态机删两行 | — | 是（编译 + 转向手感） |
| A2 | 敌人 HFSM 复用验证（确认 `MechaMovementState` 可被非玩家构造） | A1 | 是 |
| C1 | `MechaDashData` 参数改 + `ResolveRampDurations` 钳制 | — | 是（曲线表格） |
| C2 | `TurnAccel` 侧向掰弯 | C1 | 是（视觉弧线） |
| B1 | POV `m_AccelTime`、锁定跟随改指数率 | — | 是（滞后角） |
| B2 | 抽 `MechaCameraRig`，吸收 `MechaCameraController` | B1 | 是（锁定行为不变） |
| B3 | 机位速度感 + FOV | B2, C1 | 否（需 C1 真实速度变化） |
| B4 | 擦身而过 | B2 | 是 |

建议顺序：**A1 → C1 → C2 → B1 → B2 → B3 → B4**。A1 与 C1 互不依赖可并行；B3 必须在 C1 之后，否则测不出速度感。

---

## 9. 验收口径

1. Dash 曲线：打印 v(t) 表，确认首帧不等于 `PeakSpeed`、加速段持续 ≈0.12 s。
2. 视角：锁定状态下以 200°/s 目标角速度转动，滞后角应 ≈9°（当前 24°）。
3. 速度感：13 m/s 与 18 m/s 下的机位滞后应有可测量差异。
4. 解耦：`grep MainCameraTransform Assets/Scrips/Characters/MechaPlayer/StateMachine` 应返回空。
5. 回归：`MechaArchitectureTests` 全绿；`MechaCurveSamplerTests` / `MechaThruster*` 不受影响。
