# 设计：机娘导弹系统（专用并行导弹链）

日期：2026-11-25
状态：四节设计已全部批准，待用户复核本文档
范围：机娘沙盒（`MechaPlayer` / `MechaSandbox`）；不改 ARPG `Player` 栈、不改移动与枪械状态机

## 1. 背景与目标

导弹模型（肩部双六联发射巢）已完成，需要一套导弹系统：

- **任意行为并发**：移动、射击、Dash、Stopping、落地、飞行中都能发射，与枪械同帧互不干扰。
- **装备独立**：发射器自管齐射、炮管、冷却、装填；后续支持场景拾取与更换装备，换装不影响在飞导弹。
- **可脱靶**：出膛整形 + 预测拦截 + 限转向角速度/角加速度，移动目标仍可甩掉导弹；算法隔离在 `Missile` 内。

现状约束（已核实）：

- 枪械在 `MechaFireIdlingState` 中禁止 Dash / Stopping 开火，射击剪辑即冷却，导弹不能复用这条链。
- `MechaWeaponMount` 只支持一把 `Firearm`；`IFirearm.Fire(aimPoint)` 为直调契约。
- `Projectile` 是匀速直线弹丸，无私有制导字段，不适合继承扩展。
- `CurrentTarget` 同时服务软锁与硬锁，可被替换，不是发射后的稳定锁定凭证。角色身体背向目标不影响目标引用；转向计算必须处理速度方向与目标方向严格反向时叉积为零的退化情况。
- 仓库无 Pickup / Inventory / Equip / 对象池实现。

## 2. 已拍板决策总表

| # | 决策 | 结论 |
|---|---|---|
| 1 | 任意行为范围 | 字面意义全状态，导弹不读取移动/射击状态 |
| 2 | 输入 | 独立动作，左右分键：Q=左巢，E=右巢 |
| 3 | 齐射 | 单键触发对应巢六发，逐管短间隔出膛（第一发立即） |
| 4 | 制导目标 | 软/硬锁均可；出膛保存目标身份快照；失效后继续最后锁定位置，越过后直飞；无锁允许直射 |
| 5 | 弹道 | 两段式：先沿炮管出膛，再限速度/限转弯率追踪 |
| 6 | 装备独立层级 | 发射器自管炮管/弹药/冷却，角色只传输入与目标 |
| 7 | 本轮换装范围 | 仅序列化挂载 + 预留 `Equip` 入口，不做拾取交互 |
| 8 | 命中 | 直接单点命中，复用 `IHitReceiver` |
| 9 | 同侧重按 | 忙碌时忽略，不排队 |
| 10 | 整舱冷却 | 第六发出膛后开始，冷却结束六管一起无限再装填 |
| 11 | 速度继承 | 每枚实际出膛时各读取一次 `ownerBody.linearVelocity`，只继承水平分量，垂直分量清零，之后脱钩 |
| 12 | 炮管视觉 | 出膛隐藏该管 `LoadedVisual`，装填恢复 |
| 13 | 多弹目标 | 一轮六发共享同一目标快照，玩家切锁不影响 |
| 14 | 追踪点 | 导弹采样 `LockPoint` 帧间速度，瞄准二次方程求得的预测拦截点 |
| 15 | 架构 | 方案 A：专用并行导弹链；角色侧合并为 `MechaMissileMount` 自管理组件 |

## 3. 组件与目录边界

### 3.1 目录

```text
Assets/Scrips/
├─ Weapons/
│  ├─ Firearms/                         # 保持现状
│  │  └─ Projectile.cs                  # 仅复用静态 TryFindHit
│  └─ Missiles/                         # 新增独立导弹域
│     ├─ IMissileLauncher.cs
│     ├─ MissileLauncher.cs
│     └─ Missile.cs
└─ Characters/MechaPlayer/Utilities/Weapons/
   ├─ MechaWeaponMount.cs               # 保持现状
   └─ MechaMissileMount.cs              # 新增：唯一角色侧组件
```

不新增 `MechaMissileStateMachine`，不在 `MechaSO` 中加导弹参数：发射节奏归发射器 prefab，飞行与伤害归导弹 prefab。

### 3.2 职责表

| 组件 | 回答的问题 | 明确不负责 |
|---|---|---|
| `MechaMissileMount` | 玩家按了哪一侧？当前目标是谁？装备挂在哪？ | 炮管、齐射计时、冷却、生成导弹 |
| `IMissileLauncher` | 角色能向任意导弹发射器发什么指令？ | 具体炮管与模型 |
| `MissileLauncher` | 这一舱该待命、出膛、冷却还是装填？ | 读键盘、找 `CurrentTarget`、控制角色 |
| `Missile` | 这一枚怎样飞、追谁、怎样命中？ | 齐射、装填、角色输入 |

`MechaMissileMount` 是 MonoBehaviour，`[RequireComponent(typeof(MechaPlayer))]`，自管理 Awake 获取依赖、Start 挂载并完成首次订阅、OnDisable 退订、后续 OnEnable 恢复订阅。**[MechaPlayer.cs](Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs) 零新增接线**（无字段、无属性、无 Start 转发）。

### 3.3 装备契约

```csharp
public interface IMissileLauncher
{
    void Initialize(Transform fireOwner, Rigidbody ownerBody);
    void FireSalvo(Targetable target);
}
```

- `Initialize` 由 mount 在实例化后调用，注入发射者场景根与刚体。
- `FireSalvo` 只传本轮共同追踪的目标；忙碌时发射器自己忽略。
- 每枚实际出膛时读取一次 `ownerBody.linearVelocity` 传给该枚导弹；导弹初始化只保留水平分量，垂直速度由自身制导接管。
- 发射器不依赖 `MechaPlayer`，未来可挂到其他角色或载具。

### 3.4 依赖方向

```text
MechaMissileMount ──→ IMissileLauncher ──→ MissileLauncher ──→ Missile
MissileLauncher ──→ Targetable / Rigidbody
Missile         ──→ Targetable / HitContract
Missile         ──→ Projectile.TryFindHit（仅静态扫掠函数）
```

`Missiles → Firearms` 只保留这一项单向依赖；若将来第三类弹丸也需要扫掠，再把该函数提升到 `Hit/` 域。不继承 `Projectile`，不为少量相似命中代码抽共享基类。

### 3.5 既有代码改动白名单

- `PlayerInputAction.inputactions`：新增 `MissileLeft`（Q）、`MissileRight`（E）。
- `MechaArchitectureTests`：新增护栏。
- 新增 `Weapons/Missiles/` 三个类型与 `MechaMissileMount`。

保持不动：移动状态机及全部移动状态、射击状态机、`MechaWeaponMount`、`IFirearm/Firearm`、`Projectile` 的飞行与命中逻辑、`MechaInputReader/MechaIntent`、`MechaPlayer`、旧 `Player` 栈。

## 4. 运行数据流

### 4.1 输入与目标快照

| Action | 类型 | 绑定 | 消费者 |
|---|---|---|---|
| `MissileLeft` | Button | Q | `MechaMissileMount` |
| `MissileRight` | Button | E | `MechaMissileMount` |

回调只做：读取本帧 `CurrentTarget` → 对应侧 `FireSalvo(target)`。

- 不读取移动/射击状态；Q、E、鼠标左键可同帧。
- `CurrentTarget == null` 允许调用（直射）。
- 目标快照只在发射器**接受本轮**时保存；忙碌被忽略的输入不覆盖目标。
- 依赖 `MechaLockOnDriver` 的 `-100` 执行顺序保证读到本帧目标。

### 4.2 单发射器周期

```text
Ready ──FireSalvo(target)──▶ Salvo ──第六发出膛──▶ Cooldown ──冷却结束──▶ Ready
```

| 状态 | 行为 | 同侧再次调用 |
|---|---|---|
| Ready | 接受齐射，保存目标快照 | 立即开始 |
| Salvo | 六管按 `Tubes` 数组顺序、`LaunchInterval` 间隔出膛 | 忽略，不排队、不重置计时 |
| Cooldown | 等待整舱重新装填 | 忽略 |

出膛规则：第一发立即；每发用 `Tubes[index]` 的 Muzzle，不按空间位置排序；出膛隐藏该管 `LoadedVisual`；第六发出膛即进 `Cooldown`；冷却结束六个 `LoadedVisual` 一起恢复并回 `Ready`。左右实例状态完全独立。

发射器序列化：`Tubes[6]`（每管 = `Muzzle` + `LoadedVisual`）、`MissilePrefab`、`LaunchInterval`、`Cooldown`。

### 4.3 单枚导弹初始化

```text
读取炮管 Muzzle → 读取一次 ownerBody.linearVelocity
→ 实例化独立 Missile（不父子化到发射器）→ Initialize(...)
```

初始化事实：`target`（本轮快照）、`fireOwner`（发射者场景根）、`velocity = 角色水平速度 + 炮管朝向 × LaunchSpeed`、`phase = Ejection`、`origin = 炮管位置`、`turnRate = 0`、初始目标位置及是否存在目标。有效帧持续更新最后锁定位置。

同一轮不同发可继承不同角色速度；出膛后不再读取角色速度。已出膛导弹不挂在发射器下，换装销毁旧发射器不影响在飞弹。

### 4.4 出膛整形与预测拦截

**Ejection**：初始速度由角色水平速度与炮管方向组成，角色上升/下降速度均不继承；初始化保存归一化炮管方向，先按 `EjectionPitch=15°` 上仰，再在 `EjectionBlendDuration` 内用 `SmoothStep` 将期望方向从上仰出膛方向连续混合到预测拦截方向。转向权重同步从零升到一；没有目标仍直接 Ballistic。

**Homing**（目标有效）：每帧读同一目标的 `LockPoint.position`；导弹自己用帧间位移估计目标速度，求解 `|relativePosition + targetVelocity × t| = CruiseSpeed × t` 的最小正拦截时间，不重复计入导弹当前速度。出膛阶段也参与制导，`TurnRate=360°/s`、`TurnAcceleration=1440°/s²`：

```text
目标方向 = normalize(预测拦截点 - missile.position)
期望角速度 = min(TurnRate, 方向误差 / TurnResponseTime)
实际角速度 = MoveTowards(实际角速度, 期望角速度, TurnAcceleration × dt)
新方向 = 绕速度方向与目标方向的叉积轴旋转 min(实际角速度 × dt, 方向误差)
新速率 = MoveTowards(当前速率, CruiseSpeed, Acceleration × dt)
新速度 = 新方向 × 新速率
```

**恢复弧段（RearArc）**：出膛整形结束时按当时的水平偏航误差判定一次是否进入，> `RearArcAngle=45°` 才进入，微调后不再回流。段内期望方向取目标水平方向（不含 Y）、期望速率压到 `RearArcSpeed=12m/s`、转向只绕世界 Y，从几何上消除翻越天顶的垂直环；本段只画可见的水平弧，不做三维收敛。

恢复弧有两个互斥终态出口：本帧转向后水平偏航误差收敛到 `RearArcExitAngle=10°` 内即交接三维制导；超过 `RearArcMaxTime=2.5s` 未收敛则直接转 `Ballistic` 直飞。**超时不给制导，因此结构上不存在无限绕圈。**

出膛继承的高速按 `Acceleration` 平滑收敛到 `CruiseSpeed`；所有角度的转向共用 `TurnRate` 与 `TurnAcceleration` 限制，接近目标方向按 `TurnResponseTime` 收束。严格反向只用确定性备用轴处理叉积退化，不另设减速分支。三维制导段恢复完整垂直通道，不水平化、不做捕获半径外禁下压。目标方向误差超过 `TraceLimitAngle=80°` 时结束制导转直飞（冻结的最后位置不受此限）。失效时实际角速度清零。

**有限转弯半径允许脱靶**：`CruiseSpeed` 与 `TurnRate` 决定最小转弯半径，侧向掠过等几何在物理上就打不中，此时按 `Ballistic` 飞走而不是绕圈补命。命中只来自真实扫掠。

**目标失效**：目标销毁（Unity 引用变空）或 `target.IsAvailable == false` 时，冻结最后有效的 `LockPoint.position`，目标速度清零，后续导弹继续朝该固定位置转向、加速与末段捕获；不追 `CurrentTarget`，目标恢复可用也不重新捕获。越过该位置后保持当前速度转直飞，避免绕空点。

**Ballistic**（无初始目标或已越过最后位置）：齐射开始没有目标时保持直射；最后位置制导完成后也进入直飞。两种入口都不重新捕获。

### 4.5 非必中依据

预测匀速目标并不保证必中：目标变向、初始位置不利、接近段视线角速度过高及转向能力上限都会脱靶；末段捕获也只在距离与误差双条件内生效。开发期每次 `Advance` 记录真实轨迹，运行时子物体 `LineRenderer` 绘制含最新点的历史折线，Gizmos 提供辅助标记；遥测按固定间隔写 CSV，记录每弹 ID、目标点、预测点、目标速度、距离、夹角与实际角速度，碰撞时另记完整碰撞体路径。轨迹最多保留 512 点。

### 4.6 推进与命中

`Missile` 用 `Update`，不加 Rigidbody：

```text
currentPosition → 按 velocity 算 nextPosition
→ Projectile.TryFindHit(current, next)
→ 有命中：结算并销毁
→ 无命中：写 position/rotation，检查 MaxDistance 与 Lifetime
```

命中顺序：在 `hit.point` 播 `ImpactEffect`（朝 `hit.normal`）→ 碰撞体父级找 `IHitReceiver` → 存在则 `ReceiveHit(new HitContext(hit.point, velocity.normalized, AttackForce.Medium, Damage))` → 销毁导弹。

不含范围伤害、不穿透、不自动绕障、不命中其他导弹；出膛上仰只负责离舱与近处净空，遮挡仍由最近 Collider 正常结算。`TryFindHit` 排除 `fireOwner` 整棵层级。

### 4.7 边界结果表

| 情况 | 结果 |
|---|---|
| Dash / Stopping / Landing / Shooting 中按 Q/E | 正常启动对应齐射 |
| 同侧齐射或冷却中重按 | 忽略 |
| Q+E 同帧 | 左右各自一轮 |
| 齐射后切锁 | 本轮仍用原目标 |
| 齐射期间角色速度变化 | 每枚继承各自实际出膛时的水平速度，垂直清零 |
| 目标死亡或失效 | 继续最后锁定位置，越过后直飞，不重新捕获 |
| 发射器卸下 | 在飞弹继续飞行 |
| 冷却结束 | 六管恢复填装可再次齐射 |

## 5. 资源、生命周期与换装预留

### 5.1 模型导入

```text
D:\data\blender\missile-pod\deliver\  →  Assets/Model/Weapons/Missiles/
├─ Launcher_Mk12_Loaded.fbx      # 发射巢主体（含六管填装弹头）
├─ Launcher_Mk12.fbx
├─ Missile_FoldedWings.fbx       # 管内 LoadedVisual
└─ Missile_DeployedWings.fbx     # 飞行中视觉
```

### 5.2 Prefab 结构

```text
Assets/Prefabs/Weapons/Missiles/
├─ MissileLauncher_Mk12.prefab   # 根：MissileLauncher
│  └─ Launcher_Mk12_Loaded
│     ├─ Muzzle_0 … Muzzle_5     # 出膛点（空节点）
│     └─ Loaded_0 … Loaded_5     # 管内弹头（FoldedWings）
└─ Missile_Mk12.prefab           # 根：Missile
   ├─ Visual → Missile_DeployedWings（嵌套模型）
   └─ ImpactEffect → 爆炸特效引用
```

左右共用同一 prefab，靠各自挂点朝向区分左右，**不用负缩放镜像**。挂点约定：角色根节点左右各一个空节点（`MissileSocket_L / _R`），发射器只跟随角色整体位移与转向，不随肩骨动画；mount 按名查找，找不到抛异常。

导弹序列化：`LaunchSpeed`、`CruiseSpeed`、`Acceleration`、`TurnRate`、`Lifetime`、`MaxDistance`、`HitRadius`、`Damage`、`ImpactEffect`、`ImpactLifetime`、`EjectionBlendDuration`、`TurnAcceleration`、`TurnResponseTime`、`EjectionPitch`、`RearArcSpeed`、`RearArcAngle`、`RearArcExitAngle`、`RearArcMaxTime`、`TraceLimitAngle`、`ShowTrajectory`、`ShowGuidance`、`WriteTelemetry`。运行期调试出口另有非序列化 `TelemetryPath`。

### 5.3 生命周期

| 组件 | 时机 | 动作 |
|---|---|---|
| `MechaMissileMount` | Awake | 获取 `MechaPlayer`（RequireComponent 保证） |
| 同上 | Start | 找挂点 → 实例化 → `Initialize(transform.root, Rigidbody)` |
| 同上 | Start / OnEnable / OnDisable | Start 完成首次订阅；后续启用恢复订阅，停用退订 |
| `MissileLauncher` | Update | 推进齐射间隔与整舱冷却（`Time.deltaTime`） |
| `Missile` | Update | 推进、扫掠、命中、寿命销毁 |
| `MechaMissileMount` | OnDestroy | 销毁左右发射器实例；在飞弹不受影响 |

挂载和首次订阅放 Start 是因为 `MechaPlayer.Awake` 才完成 Input 初始化与 Rigidbody 赋值；Start 前 OnEnable 不读取这些成员。

### 5.4 配置错误抛异常

- 发射器/导弹 prefab 未指定 → `InvalidOperationException`，指明哪侧缺哪个字段。
- 挂点找不到或同名多个 → 抛异常并给出节点名。
- `Tubes` 数量≠6、某管 `Muzzle` 为空 → 抛异常。
- 出膛方向零向量 → `ArgumentException`。

### 5.5 换装预留（本轮不实现交互）

```csharp
// 后续换装任务新增，不在本轮实现：
public void Equip(MissileSide side, MissileLauncher prefab);
```

替换 = 销毁该侧旧实例 → 新实例挂对应挂点 → `Initialize` → 更新该侧字段。在飞弹不父子化到发射器故不受影响；齐射/冷却状态存在发射器实例里，新装备天然满弹待命；`MissileLauncher` 不认识 `MechaPlayer`，可复用到其他角色。

## 6. 测试与验收

### 6.1 纯计算测试（EditMode，新增 `Assets/Tests/Editor/MissileTests.cs`）

发射器计时逻辑提供可注入 `deltaTime` 的内部推进方法，测试确定性逐帧驱动。

| 用例 | 断言 |
|---|---|
| 齐射接受与重按 | Ready 接受后入 Salvo；Salvo/Cooldown 中重按忽略、不重置计时、不覆盖目标快照 |
| 逐管出膛顺序 | 第 1 发立即；第 N 发在 (N-1)×LaunchInterval；六发按 Tubes[0..5] |
| 出膛隐藏弹头 | 第 N 发出膛后 LoadedVisual[N] 隐藏，其余保持 |
| 整舱冷却起算 | 第六发出膛才入 Cooldown；结束六管恢复、回 Ready |
| 左右独立 | 左巢齐射中右巢正常接受；计时互不影响 |
| 速度继承 | 每发出膛读一次角色水平速度；垂直清零，出膛后改角色速度不影响在飞弹 |
| 目标快照 | 六发共享同一目标引用；切 CurrentTarget 不改本轮 |
| 目标失效退化 | IsAvailable=false 或销毁 → Ballistic，保持失效瞬间方向 |
| 限转弯率 | 单帧朝向变化 ≤ TurnRate×dt |
| 无锁直射 | target==null 正常出膛直飞 |
| 命中结算 | ImpactEffect 一次、ReceiveHit 一次、导弹销毁；fireOwner 层级排除 |
| 寿命兜底 | 无命中时 Lifetime 到期销毁；超 MaxDistance 销毁 |
| 卸载兼容 | 销毁发射器实例后，在飞弹继续推进且存活 |
| 配置校验 | 缺 prefab/挂点/Tubes≠6/Muzzle 空 → 抛异常且消息指明缺什么 |

### 6.2 Play 实测（MCP，MechaSandbox；测完同次运行 stop 并回读 is_playing=false）

| 步骤 | 操作 | 通过判据 |
|---|---|---|
| 1 | 待机按 Q | 左巢六发逐管出膛；弹头依次消失 |
| 2 | 齐射中连按 Q | 无额外导弹 |
| 3 | Q 后立即按 E | 右巢独立齐射，同时在场数正确 |
| 4 | 移动/Flight/Dash/Stopping 中按 Q/E | 均能出膛，角色速度与朝向不被改写 |
| 5 | 枪械 Shooting 期间按 Q | 子弹与导弹同帧各自出膛 |
| 6 | 冷却结束 | 六管恢复，可再次齐射 |
| 7 | 锁定后齐射，中途切目标 | 在飞弹仍追原目标 |
| 8 | 目标 SetAvailable(false) | 在飞弹转直飞 |
| 9 | 高速冲刺出膛 | 初速含角色水平速度分量；急停不影响在飞弹 |
| 10 | 命中敌人/环境 | 敌人按伤害扣血、特效各播一次；环境只播特效无伤害日志 |
| 11 | 齐射全落空 | Lifetime 后导弹数归零无泄漏 |
| 12 | 导弹在场时销毁一个发射器实例，模拟卸下装备 | 在飞弹继续飞行至命中或寿命结束 |

全程 Console 无 error。

### 6.3 架构护栏（`MechaArchitectureTests` 追加）

| 护栏 | 断言语义 |
|---|---|
| 单输入所有者 | `PlayerInputAction` 实例化仍只在 `PlayerInput` |
| 无状态机污染 | `MechaMissileMount`/`MissileLauncher` 不引用移动/射击状态机 |
| 运动权威不被碰 | `Weapons/Missiles/` 下无 `linearVelocity =`、`MoveRotation`、`AddForce` |
| 命中契约唯一 | `Missile` 只经 `IHitReceiver` 报伤害，不引用 `Enemy` |
| 枪械零侵入 | `IFirearm/Firearm/MechaWeaponMount` diff 为空 |
| 组合根不变 | `MechaPlayer.cs` diff 为空 |

### 6.4 验收通过定义

1. 纯计算测试全绿（含 `ProjectileTests`/`CombatArchitectureTests`/`MechaArchitectureTests` 回归）。
2. Play 12 步全部通过且 stop 回读确认。
3. 六条护栏成立，diff 仅限白名单。
4. Console 无 error。