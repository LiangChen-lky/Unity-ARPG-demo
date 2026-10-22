# 设计：机娘射击（单发，不干预运动）

日期：2026-10-21
状态：待用户复核（未批准，未落码）
范围：机娘沙盒（`MechaPlayer` / `MechaSO` / `MechaSandbox`）；**不改** ARPG `Player` 栈、不改移动状态机的任何运动事实

## 1. 背景与问题

需求：边移动 / 边飞行 / 边降落时都能射击，Dash 这类一次性动作不行。

### 1.1 目标形态：真分层状态机（多状态机并行）

目标架构是**由多个状态机并行构成的真分层状态机**：移动是一个区域，开火是另一个区域，两个区域各自持有自己的 `currentState`、各自 `Enter`/`Exit`，互不打断。

```
MechaPlayer（组合根，每帧按固定顺序驱动）
 ├─ 移动区域 ── MechaMovementStateMachine（已有，单 currentState）
 └─ 开火区域 ── 一个射击状态机（未来扩展）
```

**当前退化**：射击只有一个形态（单发），区域里没有可切换的状态，所以现在先不建状态机，用 `MechaFiringController` 这个普通 C# 类承载；等出现第二个开火状态（连发 / 蓄力 / 换弹 / 过热）时，再把它升级成 `MechaFiringStateMachine` 挂进同一位置，**组合根与外部接口不变**。

### 1.2 为什么不把射击做成分支状态

- `StateMachine.cs:21-29` 只有一个 `currentState`，`ChangeState` 先 `Exit` 再 `Enter`，在同一个状态机里叠第二个状态会互相踢掉。
- `MechaMovementState.PhysicsUpdate`（:39-50）每步只跑曲线段或输入段之一，`MoveRotation`（:130）是唯一落笔点，速度只经 `MechaThruster` 写。两个状态若同时写这些事实就是双写，违反《机娘运动模型》§3 权威表。
- 若把射击做成分支状态，地面走/跑/停 × 空中 Flight/Fall/Land × Sprint 要各出一份，状态数翻倍。

### 1.3 本阶段的边界

> **2026-10-22 作废：** 本节的「退化为普通 C# 类」判据被实测推翻——普通类没有
> `Exit()`，开火播完后无人把上半身交还，层权重保持 1，上半身永久冻结在末帧。
> 已升级为 `MechaFiringStateMachine`（Idling / Shooting），见
> `docs/superpowers/plans/2026-10-22-mecha-firing-state-machine.md`。

射击**不参与运动事实**：不写 `linearVelocity`、不调 `MoveRotation`、不换移动剪辑。正因为如此，开火区域现在只需要一个控制器，不需要状态机，也不需要输入层的任何重构。

## 2. 已拍板决策

| # | 问题 | 结论 |
|---|---|---|
| 1 | 目标形态 | **真分层状态机**（多状态机并行）。本阶段因只有一个射击形态而**退化**为 `MechaFiringController` 普通类，位置与接口按未来的 `MechaFiringStateMachine` 预留 |
| 2 | 下半身 / 移动动画 | **完全不变**。不朝敌人、不用八向 strafe 集 |
| 3 | Dash / Sprint / Flight / 落地 | **一律不改**。门限＝订阅既有 `StateEntered` 事件（方案 A），**零侵入**：不加 `CanFire`、不改任何状态类、不改 `StateMachine` 基类 |
| 4 | 射击形态 | **单发**，只认按下边沿，按住不连发 |
| 5 | 移动速度 | **允许全速边跑边射**，不减速 |
| 6 | 武器模型 | **本阶段不做**，只留挂点 |
| 7 | 命中判定 | **本阶段不做** |
| 8 | 输入通道 | `MechaFiringController` **直接订阅** `MechaActions.Fire.started`，不经过 `MechaIntent` |
| 9 | `Fire` 动作归属 | **Mecha map 新增**，绑 `<Mouse>/leftButton` |
| 10 | 开火动画层 | **Animancer layer 1**，移动留在 layer 0 |
| 11 | 冷却 | 优先 `AnimancerState.Length`，无剪辑时回落 `MechaFiringData.Cooldown` |
| 12 | 开火剪辑 | 用户已导入 `shoot_s1_start`（`Assets/Model/Characters/Player/blackrockshooter_skill.fbx`，Humanoid，10 帧） |

### 2.1 为什么输入走订阅而不走 `MechaIntent`

`MechaIntent` 是**电平**语义：每帧采样一次、被 0..N 个物理步消费，消费者要边沿就自己跨帧比较。开火是**事件**语义：一次按下触发一次。

项目已有先例：`PlayerLockOnController` 直接订阅 `PlayerActions.LockOn.started`（`PlayerLockOnController.cs:38`），不经 `PlayerIntent`。射击照此形态。

代价是破了"MechaInputReader 是唯一碰 MechaActions 的代码"这条约定，因此要在 `AGENTS.md` 的 Input 段显式登记例外：**事件型输入由对应控制器直接订阅，采样型输入才走 Reader**。

## 3. 结构

### 3.1 目标形态（射击状态机就位后）

```
MechaPlayer（组合根，按序驱动两个区域）
 ├─ MovementStateMachine ── 区域 A：运动事实的唯一写入链
 ├─ FiringStateMachine ──── 区域 B：开火，只碰动画层 / 冷却 / 门限
 └─ Animancer
      ├─ layer 0 ── 移动（走 / 跑 / 飞 / 落 / Dash / 停）
      └─ layer 1 ── 开火（独立播放，互不打断）
```

### 3.2 本阶段（退化形态）

```
MechaPlayer（组合根）
 ├─ MovementStateMachine ── 区域 A（不变）
 ├─ FiringController ────── 区域 B 的占位：普通 C# 类，不是 StateMachine
 └─ Animancer
      ├─ layer 0 ── 移动
      └─ layer 1 ── 开火
```

退化只影响**区域 B 内部有没有状态**，不影响区域边界：`MechaPlayer` 照样按 `Read → 移动 → 开火` 的顺序驱动，区域 A 照样不知道区域 B 存在。将来升级成状态机时，只需把 `FiringController` 换成 `FiringStateMachine`（继承 `StateMachine`），组合根里那三行调用不变。

### 3.3 区域间唯一的通信

```
MovementStateMachine.StateEntered ──事件──▶  FiringController
                                            └─ 记 isBlocked（Dash / 停步 = true）
```

单向、只读、零侵入。移动区域**不知道**开火区域存在；它只是照常抛已有的 `StateEntered` 事件，开火区域自己决定怎么解读。

## 4. 组件

> 本设计的侵入面：**新增 3 个文件**（`MechaFiringController` / `MechaFiringData` / 上半身 AvatarMask），**修改 3 处既有代码**（`MechaSO` 加一行字段、`MechaPlayer` 加接线、`PlayerInputAction.inputactions` 加 `Fire` 动作）。**移动状态类、`StateMachine` 基类、`MechaInputReader`、`MechaReusableData` 全部零改动。**

### 4.1 `MechaFiringController`（新建）

落点：`Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringController.cs`
（与 `Utilities/Input`、`Utilities/Motion`、`Utilities/Effects` 同级；普通 C# 类，非 MonoBehaviour）

职责：

- 订阅 / 退订 `MechaActions.Fire.started`
- 维护冷却计时
- 在 layer 1 播放开火剪辑
- 订阅 `StateEntered` 维护开火门限标记

对外接口：

```csharp
public MechaFiringController(MechaPlayer mecha)
public void Enable()
public void Disable()
public void Update()          // 冷却推进
```

内部：

```csharp
private const int FiringLayerIndex = 1;

private readonly MechaPlayer mecha;
private readonly PlayerInputAction.MechaActions mechaActions;
private readonly MechaFiringData firingData;
private readonly AnimancerLayer firingLayer;

private AnimancerState firingState;
private float cooldownRemaining;
private bool isBlocked;

private void OnFireStarted(InputAction.CallbackContext context)
private void OnMovementStateEntered(IState state)
private void PlayFiringAnimation()
```

`OnFireStarted` 的判定顺序：

1. `cooldownRemaining > 0` → 直接返回
2. `isBlocked`（Dash / 停步）→ 直接返回
3. 播放剪辑（若已配置），按剪辑时长或 `Cooldown` 设置 `cooldownRemaining`

### 4.2 `MechaFiringData`（新建）

落点：`Assets/Scrips/Characters/MechaPlayer/Data/Firing/MechaFiringData.cs`

与 `Data/Effects/` 同级，**不放** `Data/States/`——开火不是移动状态树的一环。

```csharp
[Serializable]
public class MechaFiringData
{
    [field: SerializeField] public ClipTransition Animation { get; private set; } = new ClipTransition();

    [field: Tooltip("没有配置剪辑时使用的冷却秒数；配了剪辑则以剪辑时长为准。")]
    [field: SerializeField]
    public float Cooldown { get; private set; } = 0.3f;
}
```

`MechaSO` 增加一行：

```csharp
[field: SerializeField] public MechaFiringData FiringData { get; private set; } = new MechaFiringData();
```

### 4.3 门限（零侵入：用既有的 `StateEntered` 事件）

**不加 `CanFire` 属性、不改任何状态类、不改 `StateMachine` 基类。**

`MechaMovementStateMachine` 已经有 `public event Action<IState> StateEntered`（:27），在 `ChangeState` 里触发（:55）。开火控制器订阅它，自己维护一个"当前是否禁止开火"的标记：

```csharp
// MechaFiringController
private bool isBlocked;

private void OnMovementStateEntered(IState state)
{
    // 曲线动作与停步期间不开火：这两类状态占用了本步的位移权。
    isBlocked = state is MechaDashState || state is MechaStoppingState;
}
```

`OnFireStarted` 里判 `if (isBlocked) return;`。

**为什么这样更干净**：

- `MechaDashState` / `MechaStoppingState` 一个字符都不用改，移动区域完全不知道开火存在。
- 判断逻辑集中在一处（开火控制器），不是散在四个文件的虚属性里。
- 有现成先例：`MechaEffectController` 就是订阅 `StateEntered`、按 `state is MechaDashState` 决定播哪个特效（`MechaEffectController.cs:49/62-80`），形态完全一致。
- 将来新增"不能开火"的状态（比如换弹、过载），只在这里加一个 `is` 判断，不动移动栈。

**代价（已知并接受）**：`isBlocked` 是 `currentState` 的一份镜像。当前全仓 `currentState` 只能经 `StateMachine.ChangeState` 赋值（唯一写入点 `StateMachine.cs:26`），机娘 20 处切换全部走 `MechaMovementStateMachine.ChangeState` 覆写（:49-57），事件覆盖完整，因此这份镜像不会失同步；若将来有人给 `StateMachine` 加绕过 `ChangeState` 的快捷方法，此处会静默失效。

**被否决的替代方案**：

| 方案 | 侵入 | 否决理由 |
|---|---|---|
| 加 `CanFire` 虚属性（`MechaMovementState` + `MechaDashState` + `MechaStoppingState` + 状态机） | 4 文件 | 用户：「太不优雅，甚至需要修改状态机」 |
| 加 `public IState CurrentState => currentState;` 只读属性 | 1 行 | 可接受，但用户选 A（连 1 行也不动） |
| 读 `CurveSampler.IsActive` | 0 | 拦不住 Dash（Dash 不走曲线，用时间剖面） |
| 不设门限 | 0 | 冲刺/停步中开火的表现不可控 |

**订阅时机**：`MechaFiringController.Enable()` 放在 `MechaPlayer.OnEnable`，早于 `Start`。

`StateEntered` 只在 `ChangeState` 时触发，而初始状态在 `MechaPlayer.Start` 里才 `ChangeState(IdlingState)`，所以放在 `OnEnable` 能收到它。`isBlocked` 默认 `false`，即使漏掉也无害（Idling 本就可开火）。

Flight / Fall / Landing / Sprint **不拦**。落地硬直已有自己的打断规则，飞行中开火是核心卖点。

### 4.4 组合根接线（改 `MechaPlayer`）

```csharp
public MechaFiringController FiringController { get; private set; }

// Awake，紧跟 MovementStateMachine 之后
FiringController = new MechaFiringController(this);

// OnEnable / OnDisable（Enable 必须早于 Start，见 §4.3 的订阅时机）
FiringController.Enable();
FiringController.Disable();

// Update
FiringController.Update();
```

### 4.5 输入资产（改 `PlayerInputAction.inputactions`）

Mecha map 新增 `Fire`（Button），绑定 `<Mouse>/leftButton`。改完在 Unity 内重新生成 `PlayerInputAction.cs`。

## 5. 动画

layer 1 独立播放，与 layer 0 互不打断：

```csharp
firingLayer = mecha.Animancer.Layers[FiringLayerIndex];   // 索引器按需创建层
firingState = firingLayer.Play(firingData.Animation);
```

- 剪辑未配置时跳过播放，只走冷却逻辑。
- **当前使用的剪辑**：`shoot_s1_start`（`blackrockshooter_skill.fbx`，`animationType: 3` Humanoid / `avatarSetup: 1`，`firstFrame: 0` / `lastFrame: 10`，`loop: 0`，非 Additive）。
- **必须配上半身 `AvatarMask`**：该 FBX 的 `transformMask` 覆盖 `Bip001 Pelvis` / `L Thigh` 等腿部骨骼，是**全身绑定**。layer 1 若不挂 mask，播放时下半身会被开火剪辑覆盖，走路/飞行动画看起来会"停住"。需新建一个只含 Spine / Chest / Neck / Head / 双臂的 `AvatarMask`（当前仓库 `*.mask` 为 0 个）。
- 骨架注意：该 FBX 的骨骼是 `Bip001` 命名，机娘模型是 `Hips / Left leg` 命名；两者都设为 Humanoid 后可重定向，但**实际重定向质量需在 Editor 内看一次**（`Bip001` 的 twist 骨较多，可能出现手臂/手指偏差）。

## 6. 不做的事

- **本阶段**不建开火状态机（退化为控制器）；不改 `StateMachine` 基类
- **不加 `CanFire` 属性、不改任何移动状态类**（门限靠订阅 `StateEntered` 实现）
- 不重构输入层（`MechaInputReader` / `MechaIntent` / `MechaReusableData` 全部不动）
- 不做命中判定、不做武器模型、不做枪口特效
- 不做 `shoot_s1_attack` / `shoot_s1_loop` / `shoot_s1_end` 的连发链路（本阶段只用 `shoot_s1_start` 单发）
- 不做连发 / 蓄力 / 换弹
- 不改移动动画、不改朝向逻辑、不改 Dash / Sprint / Flight

## 7. 验证

- `dotnet build Assembly-CSharp.csproj --no-restore` 与 `Assembly-CSharp-Editor.csproj` 均 0 error
- `MechaArchitectureTests` 全绿（`MoveRotation` 仍只在 `MechaMovementState`、`linearVelocity =` 仍只在 Thruster / Grounding）
- 全仓搜索确认：**没有新增 `CanFire`**（门限靠事件订阅），移动状态类零改动
- Play 手测：跑动中开火、飞行中开火、降落中开火均能触发；Dash 与停步期间按开火无反应；连点不产生重叠冷却

## 8. 待办文档

- `AGENTS.md`：Input 段登记 `Fire` 与事件型输入例外；Mecha 段补开火层说明；File Organization 树补 `Utilities/Firing` 与 `Data/Firing`
- 新建上半身 `AvatarMask`（`Assets/Animations/Characters/Mecha/UpperBody.mask` 或同级），只勾 Spine / Chest / Neck / Head / 双臂

## 9. 素材备注

`blackrockshooter_skill.fbx` 内含整套 shoot 剪辑（`shoot_s1_start` / `shoot_s1_attack` / `shoot_s1_loop` / `shoot_s1_end` / `shoot_s11_*` / `shoot_s12_*` / `shoot_s14_*`，共 23 条），本阶段只用 `shoot_s1_start`。该 FBX 当前**零引用**（guid `ac65e63f` 只出现在自己的 meta 里），接入时通过 `MechaFiringData.Animation` 的 `ClipTransition` 指过去即可。