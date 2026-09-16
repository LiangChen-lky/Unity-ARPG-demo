# 机娘 Task 6：速度轴 Locomotion 动画接线

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> **状态：已改口落地（离散 Play + Stop），待用户 Play 复验。** 已删 Presenter；Idle/Locomotion/Stopping 各自 `Play`；`Mecha.asset` 含 Walk/Run Stop。未提交。

**Goal:** 七实在 MechaSandbox 里用 BBB 的 Idle / Walk_Rfoot / Jog_Rfoot，经 `LinearMixer` 按水平速度混合播放；状态机零 `Animancer.Play`。

**Architecture:** 连续速度轴由纯 C# `MechaLocomotionPresenter` 独占（建 Mixer、Play 一次、每帧写 `Parameter`）；`MechaSO` 新增嵌套组挂三份 `ClipTransition`；阈值直接读 `HorizontalData.WalkSpeed` / `RunSpeed`。一次性动作（未来 Dash/Land 等）仍在状态 `Enter` 里 `Play`，不另堆 Presenter。

**Tech Stack:** Animancer 8.x、`MechaPlayer`、`Mecha.asset`、BBB Locomotion FBX（Humanoid / 七实 Avatar）。

---



## 0. 已拍板（grill 结论，勿擅自改）


| #   | 决定                                                                |
| --- | ----------------------------------------------------------------- |
| 1   | 模型仍用 `七实_无装甲`；不换 BRS 皮                                            |
| 2   | Clip = BBB：`Idle.fbx` + `Walk_Rfoot.fbx` + `Jog_Rfoot.fbx`（先单右脚套） |
| 3   | `LinearMixer` 吃刚体水平速度模长；阈值 = `WalkSpeed` / `RunSpeed`             |
| 4   | `MechaLocomotionPresenter` 纯 C#；`MechaPlayer` 构造并在 `Update` 调用    |
| 5   | 动画字段进 `MechaSO` 新嵌套组（与 Horizontal / Grounding 并列）                 |
| 6   | Idle / Locomotion / Stopping **都不** `Play`；无 Stop 专片              |
| 7   | `Animator.applyRootMotion = false`（位移只归 Rigidbody）                |
| 8   | 计划预留：RunStart 可左右双 Mixer；本 Task **不实现**                           |
| 9   | 验收语义：水平速度驱动 Idle↔Walk↔Run 混合，不是离散切状态动画                            |


**已知代价：** Walk↔Run 混段可能脚滑；先看 Play 效果，不在本 Task 修脚相同步。

---



## 1. Clip 资产路径（接线用这些，勿用 Player.asset 旧 `.anim`）


| 槽    | 路径                                                                       |
| ---- | ------------------------------------------------------------------------ |
| Idle | `Assets/Animations/BBB/Locomotion/Grounded/Idle/Idle.fbx`                |
| Walk | `Assets/Animations/BBB/Locomotion/Grounded/MoveLoop/Walk/Walk_Rfoot.fbx` |
| Run  | `Assets/Animations/BBB/Locomotion/Grounded/MoveLoop/Run/Jog_Rfoot.fbx`   |


说明：`Player.asset` 的 Walk 仍指向 `Characters/Player/.../Walk.anim`；机娘 **独立** 在 `Mecha.asset` 填 BBB，不跟那条旧引用。

---



## 2. 文件级变更


| 文件                                                               | 动作                                                                                                                                                                                                                                                      |
| ---------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `MechaPlayer/Data/MechaLocomotionAnimData.cs`（新）                 | `[Serializable]`：三个 `ClipTransition`（Idle / Walk / Run）；成员用 `//` 中文注释；缺 clip 时由 Presenter 构造期抛异常（不静默）                                                                                                                                                   |
| `MechaPlayer/Data/ScriptableObject/MechaSO.cs`                   | 增 `[field: SerializeField] MechaLocomotionAnimData LocomotionAnimData { get; private set; } = new()`                                                                                                                                                    |
| `MechaPlayer/Utilities/Animation/MechaLocomotionPresenter.cs`（新） | 构造：`AnimancerComponent` + `Rigidbody` + `MechaLocomotionAnimData` + 读 Walk/Run 阈值用的 `MechaHorizontalData`；`Start`/`EnsurePlaying`：关 root motion、建 `LinearMixerState`（阈值 0 / WalkSpeed / RunSpeed）、`Animancer.Play(mixer)`；`Tick()`：`Parameter = 水平速度模长` |
| `MechaPlayer/MechaPlayer.cs`                                     | `[RequireComponent(typeof(AnimancerComponent))]`；暴露 `Animancer`；`Awake` 构造 Presenter；`Start` 里在进 Idle 状态前后调用 `presenter.EnsurePlaying()`（或构造后立即 Play）；`Update` 在状态机之后（或之前，二选一并在注释写死）调 `presenter.Tick()`                                                |
| `ScriptableObjects/Characters/Mecha/Mecha.asset`                 | 填三份 ClipTransition → 上表 BBB clip；FadeDuration 可先 0.2                                                                                                                                                                                                    |
| `Scenes/MechaSandbox.unity`                                      | 一般只需保存 SO 引用；确认根上已有 `AnimancerComponent` 且 `_Animator` 指向七实子物体（现状已有，勿无故拆）                                                                                                                                                                               |
| `docs/superpowers/plans/2026-09-15-mecha-m0-increment2-plan.md`  | §4 Task 6 验收句改成「速度混合」表述（与拍板 #9 一致）                                                                                                                                                                                                                      |


**不改：** 三态转移逻辑、推力器、BRS FBX、左脚 clip、Stop/Start 动画、MotionDriver、Player 目录。

---



## 3. Presenter 行为要点（实现约束）

```text
EnsurePlaying (一次):
  animator.applyRootMotion = false
  mixer = new LinearMixerState()
  mixer.Add(idleClip, 0f)
  mixer.Add(walkClip, horizontal.WalkSpeed)
  mixer.Add(runClip,  horizontal.RunSpeed)
  // 子状态同步：Prefer SynchronizeChildren 若 API 可用，减轻混段脚滑
  animancer.Play(mixer)

Tick (每帧):
  v = rigidbody.linearVelocity; // 或 velocity，跟工程 Unity 6 API
  speed = Vector3.ProjectOnPlane(v, Vector3.up).magnitude
  mixer.Parameter = speed
```

- 缺 `Animancer` / 缺任一 clip / 阈值为负：抛异常或 `Debug.LogError` 在编辑器期暴露（与 `MechaPlayer` 对 `Data == null` 同风格），禁止空 `return` 吞掉。
- 状态机 **禁止** 新增任何 `Animancer.Play`（本 Task 护栏：代码检索 MechaPlayer 目录下除 Presenter 外无 `Animancer.Play`）。

**后续扩展口（只写注释，不实现）：** 可换 `activeMixer`（右脚套 / 左脚套）供 RunStart 交权；一次性动作由状态 `Play` 盖住本 Mixer。

---



## 4. 实施台阶



### Task 1：数据壳

- [ ] **Step 1:** 新增 `MechaLocomotionAnimData.cs`（三 `ClipTransition` + 中文注释）
- [ ] **Step 2:** `MechaSO` 挂上 `LocomotionAnimData` 默认实例
- [ ] **Step 3:** Unity 编译 0 error；`Mecha.asset` Inspector 能看到新组（clip 可暂空，Task 3 再填）



### Task 2：Presenter + MechaPlayer 接线

- [ ] **Step 1:** 新增 `Utilities/Animation/MechaLocomotionPresenter.cs`（按 §3）
- [ ] **Step 2:** 改 `MechaPlayer`：`RequireComponent`、暴露 Animancer、构造、`EnsurePlaying`、`Tick`
- [ ] **Step 3:** `dotnet build Assembly-CSharp.csproj --no-restore` 0 error；Console 无编译错误
- [ ] **Step 4:** 代码检索：`MechaPlayer/`** 除 Presenter 外无 `Animancer.Play`



### Task 3：填资产 + 场景确认

- [ ] **Step 1:** `Mecha.asset` 三槽挂 §1 BBB clip（取 FBX 内主 AnimationClip，非 `__preview__`）
- [ ] **Step 2:** 打开 MechaSandbox，确认 Player 根 Animancer → 七实 Animator
- [ ] **Step 3:** 同步改增量 2 计划 §4 Task 6 验收句



### Task 4：用户 Play 验收（不可由代理替代）

见 §5。通过后单独 commit（需显式授权），中文说明。

---



## 5. 你在 Play 里看到什么


| #   | 操作                          | 期望                              |
| --- | --------------------------- | ------------------------------- |
| 1   | 站立不动                        | Idle 循环；HUD 速度≈0；贴地正常           |
| 2   | WalkToggle 或慢推摇杆走           | 偏 Walk；速度接近 `WalkSpeed`(2)      |
| 3   | 放开走、全速跑                     | 偏 Run / Jog；速度接近 `RunSpeed`(5)  |
| 4   | 全速松手滑停                      | 速度下降时权重回到 Idle；**无** 单独停步片      |
| 5   | 改 `WalkSpeed`/`RunSpeed` 再跑 | 混合阈值跟着变（同 SO）                   |
| 6   | 观察根位移                       | 角色位移仍是物理推的；不应出现 Root Motion 抢位移 |


可接受瑕疵：Walk↔Run 过渡脚滑。不可接受：静止无动画、状态切换时动画跳切成「只播一条」、飞走/陷地（与动画无关则另查贴地）。

---



## 6. 回退

- 删 `MechaLocomotionAnimData`、`MechaLocomotionPresenter` 及 `.meta`
- `MechaPlayer` 去掉 Animancer Require / Presenter 调用
- `MechaSO` / `Mecha.asset` 去掉动画组
- 场景若被动过 Animancer 引用则 checkout 该 hunk

---



## 7. 明确不做

- BRS / `blackrockshooter_motion_all` 接线
- 左脚 Mixer、RunStart、Stop/Land/Dash 动画
- 离地高度混合（M2）
- 改 Fixed Timestep、飞行碰撞体（M1）
- 把水平速度写入收进推力器
- 为 Task 6 强上 EditMode 测 Animancer（无运行时上下文；以用户 Play 为准）

---



## 8. 风险


| 风险                             | 处理                                                                                                        |
| ------------------------------ | --------------------------------------------------------------------------------------------------------- |
| BBB clip 与七实 Avatar 不匹配        | Play 立刻变形；换回旧 Idle/Walk.anim 对比，或查 FBX Humanoid 映射                                                        |
| FBX 多 take / 取错 clip           | 只引用与文件名对应的主 clip，避开 `__preview__`                                                                         |
| `linearVelocity` vs `velocity` | 按 Unity 6.5 工程现用法（ARPG / 机娘状态里已有的 API）                                                                    |
| SO 热改阈值                        | Presenter 每帧读 HorizontalData 阈值则热改生效；若阈值只在建 Mixer 时写入，改速后需重进 Play——**实现时选每帧读阈值重建或** `SetThreshold`，优先热改生效 |
| 与未来状态 `Play` 抢层                | 本 Task 无冲突；以后一次性动作用淡入盖住 Mixer 即可                                                                          |


