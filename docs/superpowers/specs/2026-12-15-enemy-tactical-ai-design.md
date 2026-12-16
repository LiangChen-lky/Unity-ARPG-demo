# 设计：AC6 风格敌人战术决策架构（M1 详细设计 + M2/M3 演进路线）

日期：2026-12-15
状态：草案（待确认待决项后拆分实施计划）
范围：`Assets/Scrips/Characters/Enemy/`、`Assets/ScriptableObjects/Characters/Enemy/`、`Assets/Scenes/MechaSandbox.unity`、`Assets/Tests/Editor/`
不范围：`Assets/Scrips/Characters/Player/`、遗留 `SampleScene.unity`、旧 `Enemy.cs`、引入外部行为树/NavMesh 插件、玩家侧 EN（能量）系统

---

## 1. 目标与约束

在 Task 1–12 已打通的敌我同构执行层之上，将敌人从“单帧视锥 + 直线追到 6 m 站桩开火”的占位实现，升级为 **AC6 风格高速机甲战术决策体系**：

1. **输出契约不变**：决策层每帧只写 `MechaRuntimeData.Intent`（`Move` / `Gear` / `ThrottleHeld` / `Vertical` / `FireHeld` / `Missile`），绝不直接写 `Rigidbody.linearVelocity` 或调用 `MoveRotation`，通过 `MechaArchitectureTests` 全量护栏。
2. **敌我能力对等**：不人为锁死单机左右导弹巢或增加玩家没有的硬限制；群体协调仅约束并发配额。
3. **纯 C# 零外部依赖**：不装 `com.unity.behavior` / `com.unity.ai.navigation`，核心感知、转向、决策与协调逻辑均为纯 C#，支持完整 EditMode 单元测试。
4. **无全局单例**：延续 `AGENTS.md` 约束，不使用 `Singleton` / `static Instance`，场景协调器以显式组件引用 / 可选注入方式提供。

---

## 2. 总体选型与三阶段路线（性价比结论）

对比规则扩展、纯 HFSM、行为树、GOAP 后，选定 **纯 C# 三层轻量混合架构**（距离带 + Utility AI + 2.5D Context Steering + 轻量 Token 协调器）：

- **机动与武器解耦**：AC6 中“边绕侧边点射”“边升空边单发导弹”“来袭弹幕侧向 QB”是正交组合，解耦可避免 FSM/BT 状态笛卡尔积爆炸。
- **2.5D Context Steering 匹配 `MechaIntent`**：本工程移动契约天然是“水平向量 `Move` + 独立垂直枚举 `VerticalIntent`”，用 8~12 向水平槽替代 64~128 向 3D 球面，射线开销降为 1/10。
- **执行层零重写红利**：`MechaFiringStateMachine` 仅门控 `MechaDashState` / `MechaStoppingState`，已原生支持边移动、边冲刺、空中开火。

| 里程碑 | 核心范围 | 预估工期 | 预期效果 |
|---|---|---|---|
| **M1（本期）** | 多通道感知与失视记忆 + 距离带环绕与 8 向 Context Steering + 边机动开火 + 轻量导弹 Token 池 | 1–1.5 天 | 根治“视野苛刻/绕后立定/站桩/叠罗汉/3敌同帧齐射秒杀”，拿到 ~70% AC6 交战体感 |
| **M2（后续）** | 反应式 Quick Boost（带反应延迟、冷却与概率防读指令）+ 高度带立体起飞/滞空 + 武器节奏 Utility（短连射/单发试探 vs 窗口双发） | 1–1.5 天 | 补齐 AC6 标志性闪避、立体空战与火力压迫感（~90%） |
| **M3（按需）** | `EnemySO` 多套 Utility 权重预设（轻甲突击 / 中甲全能 / 重甲火力） | 0.5–1 天 | 同代码靠配表产出多机型性格 |

---

## 3. M1 目录结构（现状 → 建议）

```text
Assets/Scrips/Characters/Enemy/
├── Data/
│   └── ScriptableObject/
│       └── EnemySO.cs                      （修改：扩展感知/记忆/距离带/避障参数）
├── Editor/                                 （不动）
├── Utilities/
│   ├── Brain/
│   │   ├── EnemyBrain.cs                   （修改：消费感知快照 + Steering + 导弹 Token）
│   │   ├── EnemySteering.cs                （新增，替换 EnemyIntentSource）
│   │   └── EnemyCombatCoordinator.cs       （新增：纯 C# 导弹 Token 池、同伴位置与警报）
│   └── Perception/
│       ├── EnemyPerception.cs              （修改：双态感知 + 近身360° + 受击反觉 + 失视记忆）
│       └── EnemyPerceptionSnapshot.cs      （新增：只读感知快照与 EnemyAwarenessState）
├── Enemy.cs                                （不动：SampleScene 遗留受击靶）
├── EnemyHitReceiver.cs                     （修改：新增 HitReceived 事件上报来源位置）
├── EnemySquadHost.cs                       （新增：薄 MonoBehaviour，持有协调器，无全局单例）
├── EnemyStats.cs                           （不动）
└── MechaEnemy.cs                           （修改：放宽 canFire、接线受击反觉与协调器注册）
```

> 删除 `Assets/Scrips/Characters/Enemy/Utilities/Brain/EnemyIntentSource.cs`（连同 `.meta`），由 `EnemySteering.cs` 取代。

---

## 4. M1 模块详细设计

### 4.1 多通道感知与交战记忆（`EnemyPerception` + `EnemyPerceptionSnapshot`）

```csharp
public enum EnemyAwarenessState
{
    Unaware = 0,
    Combat = 1,
    Searching = 2,
}

public readonly struct EnemyPerceptionSnapshot
{
    public EnemyAwarenessState Awareness { get; }
    public bool HasLineOfSight { get; }
    public Vector3 KnownPosition { get; }
    public float TimeSinceLastSeen { get; }
}
```

状态流转与 4 条感知通道：

1. **直视检测（`SightRange = 30 m`，`ObstructionMask = Layer 6`）**：
   - `Unaware` 态检查水平视锥半角 `FieldOfView * 0.5f`（默认 60°）；
   - 进入 `Combat` 后**取消静态视锥角限制**（模拟机甲全向雷达），改由 `DisengageRange = 45 m` 约束有效交战范围，根治“玩家绕到侧后方立刻立定”。
2. **近身 360° 感知（`ProximitySenseRange = 9 m`）**：
   - 目标在 9 m 内且视线无 Layer 6 遮挡时，无论朝向如何立刻触发 `Combat`。
3. **受击反觉（`NotifyDamaged(Vector3 sourcePosition)`）**：
   - `EnemyHitReceiver.ReceiveHit` 触发 `event Action<Vector3> HitReceived`（携带 `context.SourcePosition`）；
   - `MechaEnemy` 转发给 `perception.NotifyDamaged(sourcePosition)`：若当前为 `Unaware` 或 `Searching`，立即刷新 `KnownPosition` 并切入 `Combat`（或 `Searching` 若当时无直视），避免背后挨打毫无反应。
4. **失视记忆（`MemoryDuration = 4 s`）**：
   - `Combat` 期间一旦失去直视（被墙遮挡或超出 `SightRange`），保留最后一次确认的目标位置 `KnownPosition`，切入 `Searching` 并累计 `TimeSinceLastSeen`；
   - `TimeSinceLastSeen <= MemoryDuration` 且未超出 `DisengageRange` 时保持 `Searching`；超时后重置为 `Unaware`。

> 为 M2 预留：后续可在 `EnemyPerceptionSnapshot` 中追加 `IncomingThreat` 字段（来袭弹丸/导弹方向），驱动反应式 QB，不破坏 M1 接口。

### 4.2 距离带环绕 + 8 向 Context Steering（`EnemySteering`）

取代原 `EnemyIntentSource`，职责是将“感知快照 + 同伴位置”转化为水平移动方向与档位：

1. **期望战术向量计算**：
   - `Unaware`：输出 `Vector3.zero` / `MoveGear.Idle`。
   - `Searching`：指向 `snapshot.KnownPosition`；到达 `ArrivalRadius = 1.5 m` 内后停步 `MoveGear.Idle`。
   - `Combat`：按水平距离 `d` 分三段：
     - `d < MinEngageDistance (8 m)`：后撤为主 + 少量切向侧移；
     - `MinEngageDistance <= d <= MaxEngageDistance (22 m)`：围绕 `IdealEngageDistance (14 m)` 做切向环绕（轻微径向回拉），每 `StrafeSwitchInterval (3 s)` 翻转顺/逆时针环绕方向；
     - `d > MaxEngageDistance (22 m)`：向前逼近为主 + 轻微切向偏移。
2. **8 向水平兴趣 / 危险图**：
   - 预计算 8 个单位水平方向（每 45° 一槽）。
   - **兴趣（Interest）**：`Mathf.Max(0f, Vector3.Dot(slotDir, desiredDir))`，并对上一采样方向叠加小幅滞回偏置（`+0.15f`）防止临界角度来回抖动。
   - **危险（Danger）**：
     - 环境避障：向各槽发射水平短距射线（`ObstacleProbeDistance = 3.5 m`，`ObstructionMask`），命中时对命中槽加 `1.0f`、相邻两槽各加 `0.35f`；
     - 同伴排斥：遍历协调器提供的同场活跃同伴位置，距离 `< AllySeparationDistance (4 m)` 时按近距比例向朝向同伴的槽累加危险值。
   - **合成与采样频率**：每槽 `score = interest - danger`，取最高分槽（若全被阻塞则取最低危险槽）并按 `SteeringInterval = 0.1 s`（10 Hz）缓存刷新，减少射线开销。

> 为 M2 预留：`EnemySteering` 后续只需增加“QB 侧闪方向选择（垂直来袭威胁的低危险槽）”与“目标高度带 → `VerticalIntent`”，即可无缝升级立体空战与 QB 闪避。

### 4.3 边机动开火 + 轻量导弹 Token 协调器（`EnemyBrain` + `EnemyCombatCoordinator` + `EnemySquadHost`）

1. **解除站桩开火限制**：
   - [MechaEnemy.cs](file:///d:/data/code/Unity/Project/ARPG-mecha/Assets/Scrips/Characters/Enemy/MechaEnemy.cs#L136) 中：
     ```csharp
     bool canFire = MovementStateMachine.CurrentState is not (MechaDashState or MechaStoppingState);
     ```
   - 与 `MechaFireIdlingState` 门控一致；在 `Combat && HasLineOfSight && d <= MaxEngageDistance` 时即可边环绕边开火。
2. **导弹 Token 协调器（`EnemyCombatCoordinator`，纯 C#）**：
   - 维护活跃成员集合（提供同伴排斥位置与同伴警报）和导弹并发配额 `maxConcurrentMissileSalvos`；
   - `TryAcquireMissileToken(object owner, float now)`：已有配额或已持有时返回 `true` 并刷新租约（`tokenHoldDuration = 1.5 s`），满额时返回 `false`；
   - `ReleaseMissileToken(object owner)` / `Unregister(object owner)`：敌人死亡、失视或 `OnDisable` 时立即归还配额，过期租约自动回收；
   - 拿到 Token 的敌人仍按 `ReadySides` 自主发射（单巢/双巢同权）。
3. **场景挂载（`EnemySquadHost`）**：
   - 极薄 `MonoBehaviour`，仅在场景中序列化 `maxConcurrentMissileSalvos`、`tokenHoldDuration` 与 `alertRadius`，构造并暴露 `EnemyCombatCoordinator`；
   - `MechaEnemy` 支持序列化显式绑定 `squadHost`（若留空则在 `Awake` 中 `FindFirstObjectByType<EnemySquadHost>()`，场景无 Host 时安全降级为无协调器的单机模式）。

### 4.4 `EnemySO` 新增字段（均带默认值，向后兼容 `Enemy.asset`）

| 分组 | 字段 | 默认值 | 说明 |
|---|---|---|---|
| Perception | `ProximitySenseRange` | `9f` | 360° 近身无遮挡感知半径 |
| Perception | `DisengageRange` | `45f` | 交战态最大维持距离 |
| Perception | `MemoryDuration` | `4f` | 失视后保持 `Searching` 的秒数 |
| Engagement | `MinEngageDistance` | `8f` | 过近后撤阈值 |
| Engagement | `IdealEngageDistance` | `14f` | 理想环绕半径 |
| Engagement | `MaxEngageDistance` | `22f` | 过远逼近阈值与有效开火距离 |
| Engagement | `StrafeSwitchInterval` | `3f` | 环绕方向切换间隔 |
| Steering | `ObstacleProbeDistance` | `3.5f` | 8 向避障射线长度 |
| Steering | `AllySeparationDistance` | `4f` | 同伴排斥距离 |

---

## 5. 数据流总览

```mermaid
flowchart LR
    H["EnemyHitReceiver\n(HitReceived)"] -->|"NotifyDamaged"| P["EnemyPerception\n(Unaware / Combat / Searching)"]
    P -->|"EnemyPerceptionSnapshot"| B["EnemyBrain"]
    C["EnemyCombatCoordinator\n(Token / 同伴位置 / 警报)"] <--> B
    C -->|"同伴位置"| S["EnemySteering\n(距离带 + 8向 Context Steering)"]
    B -->|"快照 + 距离带"| S
    S -->|"Move / Gear"| I["MechaIntent"]
    B -->|"FireHeld / Missile"| I
    I --> E["共用执行层\nMovementSM / FiringSM / MissileMount"]
```

---

## 6. 验证与验收标准

### 6.1 EditMode 单元测试
- `EnemyPerceptionTests`：视锥内发现、视锥外近身 360° 发现、背后受击立刻进 `Combat`、交战态绕后不立定、遮挡后切 `Searching` 并在 `MemoryDuration` 后退回 `Unaware`。
- `EnemySteeringTests`：`< Min` 后撤、`Ideal` 环绕、`< Max` / `> Max` 逼近、墙体方向避障改道、同伴近距排斥、`Searching` 抵达停步。
- `EnemyCombatCoordinatorTests`：并发 Token 上限拦截、持有者注销/超时自动释放、同伴警报按半径传播。
- `EnemyBrainTests`：同步更新构造与用例，覆盖边机动开火、`Searching` 停火、Token 放行/拦截与 `ReadySides` 联调。
- 回归：`MechaArchitectureTests` 全绿（敌人目录零 `linearVelocity =` / `MoveRotation` / `AddForce` / `new HitContext`）。

### 6.2 PlayMode 实机验收（`MechaSandbox.unity`）
1. 玩家从背后靠近（`< 9 m`）或背后射击 → 敌人立刻警觉并转身反击；
2. 3 敌交战时在 8–22 m 距离带环绕拉距、边走位边开枪、彼此不挤堆；
3. 3 敌导弹按 Token 配额错峰齐射，不再同帧 3 组齐射秒杀玩家；
4. 玩家躲到 Layer 6 墙后 → 敌人向最后已知点推进搜索，超过 4 s 后脱战；
5. 退出 Play 并回读 `EditorApplication.isPlaying == false`，Console 0 错误。

---

## 7. 实施前待确认项

1. **同伴警报**：是否纳入 M1（一台敌机发现目标或受击时，通知 `alertRadius = 20 m` 内同队同伴进入 `Combat`）？
2. **导弹并发配额**：`MechaSandbox`（3 台敌机）默认 `maxConcurrentMissileSalvos` 设为 **1** 还是 **2**？
