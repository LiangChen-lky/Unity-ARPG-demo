# 机娘锁定系统（AC6 轻量锁定）实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 中键是锁定模式的唯一开关；锁定后自动接管屏幕中心矩形内离中心最近的敌人，鼠标静止时相机把目标收进画面中心，鼠标一动相机立刻交还玩家并可切换目标；目标转出矩形只是暂停跟随，转回来自动恢复；只有目标失效或超距才换目标，模式始终由中键关闭。

**Architecture:** 新增一个 MonoBehaviour `MechaLockOnDriver`（与 `MechaPlayer` 同物体），每帧驱动两个普通 C# 类：`MechaLockOnController` 只管选目标 / 切换 / 释放，`MechaCameraController` 只管读视角输入并写自由相机的 `CinemachinePOV`。两个控制器互不持有对方，交叉数据由 driver 在调用点传入（`Update(isPlayerDriving)` / `Update(target)`）。driver 用 `[DefaultExecutionOrder(-100)]` 把整段钉在 `MechaPlayer.Update` 之前，因此开火读到的必是本帧目标；构造放 `Start`，因为要用 `MechaPlayer.Awake` 里才赋值的相机与输入。`MechaPlayer` 只多一个 `VirtualCamera` 字段与一个 `LockOnDriver` 属性（`Awake` 里 `GetComponent` 拿到 driver，`Update` 一行不加）；driver 把两个控制器暴露成 `LockOnController` / `CameraController` 两个 `public ... { get; private set; }`，消费者沿 `mecha.LockOnDriver.LockOnController` 取，不新增转发属性。运动层零改动：锁定只改变相机，而机娘的移动方向本来就取相机前向，所以"锁定即朝目标推进"是既有链路的自然结果。

**Tech Stack:** Unity 6000.5.3f1、C#、Cinemachine 2.10.7、Input System 1.19.0、uGUI 2.5.0、NUnit EditMode、MCP for Unity

**前置状态：** 机娘栈无任何锁定代码；`Assets/Scrips/Targeting/`（`Targetable` + `TargetingService`）此前只被遗留 `Player` 使用，Task 3 起机娘栈也共用它——它是两栈与 `Enemy` 三方共用的中立层，不要挪进 `Characters/`。`PlayerVirtualCinema` 已有 `CinemachinePOV`（水平轴 0–360 wrap、垂直轴 ±90、两条轴 recentering 均关闭）。`MechaSandbox` 只有一个静止 `Enemy`，没有 Canvas。

---

## 关键决策

| 决策 | 取值 | 理由 |
|---|---|---|
| 锁定形态 | AC6 轻量锁定：相机软跟随 + 手动视角优先 | 用户裁决（第 1 轮 Q1） |
| 锁定效果边界 | 只选目标 + 瞄准跟随，**不改机体朝向** | 朝向唯一写入者是 `MechaMovementState`，运动模型文档明确不把锁定写进运动层 |
| 矩形定义 | 视口归一化尺寸 `ViewportSize`，中心固定 (0.5,0.5)，默认 0.6×0.5 | 与分辨率 / 宽高比无关 |
| 首次评分 | 视口中心距离为主，世界距离决胜，世界距离上限 30 m | 与既有圆形 `FindBestTarget` 同一套评分，只把圆形换成矩形 |
| 中键语义 | **锁定模式的唯一开关**：未开启→开启并选目标；已开启→关闭 | 用户裁决（Q4）；2026-11-07 再确认「不管怎么样，中键是决定锁定模式开关的唯一方式」 |
| 目标失效处理 | 目标不可用 / 世界距离 >30 m / 锁定点 z≤0 ⇒ **清空目标但保持锁定模式**，矩形内有候选就自动接上 | 2026-11-07 改判：原先「出框即解锁」把"模式"和"有目标"混成一个变量，转开视角会关掉整个模式 |
| 出框处理 | 目标出矩形 ⇒ `CurrentTarget` 变 null，**相机与瞄准停止跟随**；转回矩形后重新按中心距离取目标，不需按键 | 2026-11-07 改判；2026-11-08 细化为「框内最近」而非「记住原目标」 |
| 对外出口 | **只有 `CurrentTarget`**：只在矩形内选取，出框即 null。准星、瞄准、相机全读它 | 2026-11-08 裁决：看不见的目标不该被打；`IsLockedOn` 是模式位，不对外表达"有没有目标" |
| 跟随维度 | yaw + pitch 都跟 | 用户裁决（第 2 轮 Q2「后者」）；机娘会飞到目标上下方 |
| 跟随力度 | 无上限，指数阻尼 `SmoothDampAngle`，死区 3°、约 0.25 s | 用户裁决（第 3 轮 Q1）；敌人跑掉由 30 m / 死亡覆盖，不靠追不上来解锁 |
| "鼠标在动"判定 | `MechaActions.Look`（`<Mouse>/delta`）每帧幅值 > 1 px | 用户裁决（第 2 轮 Q3） |
| 恢复跟随 | 连续 0.15 s 无视角输入 | 同上 |
| 切换时机与迟滞 | 在动期间每帧重选；新目标视口中心距离必须比当前近 0.08 视口单位 | 同上；防两个敌人之间抖 |
| 松手瞬间再选一次 | `IsPlayerDriving` 下降沿那一帧做无迟滞重选（等价首次锁定） | 迟滞在「两目标与中心等距」时会永久卡住（转到对称点停下 ⇒ 不切 ⇒ 跟随拉回 ⇒ 永远切不过去）；松手是明确意图，此时应切到离准星最近的（AC6 观感）。实测 FOV60/16:9/10 m 下需多转 2.3~4.6° 才能越过迟滞，加这一步后不再需要「多转」 |
| 写 POV 前先 `AxisState.Reset()` | 是 | `AxisState` 用 `m_CurrentSpeed` 递推，输入归零只是阻尼衰减，不清会被残余惯性再推一次 |
| 水平轴写值归一 | `Mathf.Repeat(角度, 360f)` | 场景实配 0–360 + wrap，负值和 >360 会被 clamp 到边界 |
| 视角输入源 | `MechaActions.Look`（Mecha map 新增），由 `MechaCameraController` 直读 | 用户裁决（第 4 轮）：机娘栈不依赖遗留 Player map；代价是新增一条输入例外 |
| `CinemachineInputProvider` | **暂不改绑**，继续读 Player `Look` | 同源同理，零行为差异；改绑要动场景引用（子资产 fileID 由 action id 哈希生成，不能手改 YAML），列为遗留清理项 |
| 准星 | 场景 Canvas + 常驻显示、固定屏幕中心、锁定变色 | 用户裁决（Q5 选 i、第 3 轮 Q2）；锁定框 / 血条本期不做 |
| 手柄 | 不绑（本期只鼠标中键） | 用户裁决（第 3 轮 Q3） |
| 光标锁定 | **不做**（但另有独立编辑器脚本 `Assets/Editor/PlayModeCursorLock.cs` 在 Play 时锁鼠标，不属本系统、不进构建） | 项目全局无 `Cursor.lockState`，属全局体验改动，不在本系统范围 |
| 数据落位 | `Data/LockOn/MechaLockOnData` 挂进 `MechaSO` | 同 `Data/Effects/` 形态；锁定不是状态机，不进 `Data/States/` |
| 相机引用 | `MechaPlayer` 上的 `[SerializeField] CinemachineVirtualCamera`，driver 通过 `mecha.VirtualCamera` 取 | 场景对象引用进不了共享 SO（`MechaGroundingData` 搬出 SO 的教训）；配置入口仍只有一处 |
| 每帧驱动方式 | 独立 MonoBehaviour `MechaLockOnDriver` + `[DefaultExecutionOrder(-100)]`，挂在 `MechaPlayer` 同物体 | 用户裁决（第 5 轮改判）：`GetComponent<MechaPlayer>()` 能拿到相机与数据，但"引用依赖 ≠ 执行顺序"；用执行顺序属性把整段排在 `MechaPlayer.Update` 之前 |
| 子系统对外入口 | `MechaPlayer.LockOnDriver` 只持 driver；driver 以 `LockOnController` / `CameraController` 两个对称只读属性供给 | 用户裁决（第 7 轮）：一层持有 + 一层供给，`MechaPlayer` 不再转发两个控制器属性，也不用回填方法 |

**不做的事：** 不改机体朝向、不做锁定框 / 血条 / 伤害数字、不判遮挡、不做出框缓冲、不做目标位置预测、不搬相机资产、不绑手柄、不做光标锁定、不动遗留 `Player` 的右键锁定。

---

## 文件结构

```text
Assets/Scrips/
├── UI/                                              ← 新建（顶层模块，与已存在的 Camera/ 同级）
│   └── MechaCrosshair.cs                            新
├── Targeting/                                       （三栈共用，留在顶层）
│   └── TargetingService.cs                          改（只加矩形方法，圆形方法保留给遗留栈）
├── Characters/MechaPlayer/
│   ├── MechaPlayer.cs                               改（加 VirtualCamera 字段 + LockOnDriver 属性）
│   ├── Data/
│   │   ├── LockOn/                                  ← 新建
│   │   │   └── MechaLockOnData.cs                   新
│   │   └── ScriptableObject/MechaSO.cs              改（加 LockOnData）
│   └── Utilities/
│       ├── LockOn/                                  ← 新建（锁定整子系统）
│       │   ├── MechaLockOnController.cs             新（选目标 / 切换 / 释放）
│       │   ├── MechaCameraController.cs             新（锁定期间写 POV）
│       │   └── MechaLockOnDriver.cs                 新（挂在 MechaPlayer 同物体上）
│       └── Firing/MechaFiringAim.cs                 改（瞄准点取锁定目标）
Assets/InputActions/Character/Player/
│   ├── PlayerInputAction.inputactions               改（Mecha map 加 Look / LockOn）
│   └── PlayerInputAction.cs                         Unity 重新生成
Assets/Scenes/MechaSandbox.unity                     改（HUD Canvas + 2 个 Enemy）
Assets/ScriptableObjects/Characters/Mecha/Mecha.asset 改（LockOnData 序列化）
Assets/Tests/Editor/
│   └── MechaLockOnTests.cs                          新
AGENTS.md                                            改（输入例外 + 锁定段）
```

`Assets/Scrips/UI/` 是新建的顶层目录：项目已有 `Scrips/Camera/`、`Scrips/Targeting/`、`Scrips/StateMachine/` 这类跨角色模块，准星属于 HUD 而非机娘专属，放顶层比塞进 `Utilities/` 更符合"目录即架构"。**若不同意这个新目录，改放 `Characters/MechaPlayer/Utilities/Hud/`，其余不变。**

---

## 执行约定（先读，避免假失败）

| 约定 | 原因 |
|---|---|
| 新增 `.cs` 后、`dotnet build` 前必须先 `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)` | 新文件不进 `.csproj` 时，编译会报一堆 `CS0246 找不到类型` 的**假失败**（2026-10 踩过） |
| 改 `.inputactions` / `.asset` / `.unity` 一律走 MCP `execute_code` + `AssetDatabase` / `EditorSceneManager` | 直接写文件绕过导入器：GUID 不补、子资产不同步、场景内存副本会回写覆盖 |
| `execute_code` 调用要带 `action="execute"` 与 `code="…"` 两个参数 | `HandleCommand` 先取 `action`，缺了直接返回 `Required parameter 'action' is missing` |
| `execute_code` 的代码是**方法体**，不能写 `using` 指令 | 包装器已预置 `System` / `Collections.Generic` / `Linq` / `Reflection` / `UnityEngine` / `UnityEditor`；其余类型写全限定名 |
| `execute_code` 里**扩展方法语法不可用** | 无 `using` ⇒ 编译器找不到扩展方法。实测 `mecha.AddAction(...)` 报 `InputActionMap does not contain a definition for AddAction`，必须写 `InputActionSetupExtensions.AddAction(mecha, ...)` 并补全全部参数 |
| 本机 Roslyn 未安装，`compiler:"roslyn"` 会直接失败 | 只能用默认 `auto`（回落 CodeDom，C# 6）；不要用 C# 7+ 语法（元组解构、`out var` 之外的模式匹配等） |
| 自动属性的序列化路径带 `<Name>k__BackingField` 后缀 | `SerializedProperty.FindPropertyRelative("TargetLayerMask")` 返回 null；必须写 `FindPropertyRelative("<TargetLayerMask>k__BackingField")`。实测报错 `TargetLayerMask missing` |
| 新增字段首次写入前，`FindProperty` 可能已存在但子属性为空 | 先确认 `<LockOnData>k__BackingField` 段存在且 `Copy()`+`NextVisible` 能列出八个子字段，再写入 |
| `execute_code` 有 50000 字符上限与黑名单（`AssetDatabase.DeleteAsset`、`Process.Start` 等） | 本计划所有脚本都远低于上限；需要批量删除时改用菜单或 `AssetDatabase` 之外的路径 |
| 场景脚本必须先校验 `EditorSceneManager.GetActiveScene().name == "MechaSandbox"` | 防止在别的场景里执行后 `SaveScene` 存错文件 |
| `Refresh` 之后编译**两个**程序集 | `Assembly-CSharp` 与 `Assembly-CSharp-Editor`（`Assets/Tests/Editor` 属后者） |

---

## Task 1: 输入资产（Mecha map 加 Look / LockOn）

**Files:**
- Modify: `Assets/InputActions/Character/Player/PlayerInputAction.inputactions`
- Regenerated by Unity: `Assets/InputActions/Character/Player/PlayerInputAction.cs`

**为什么所有资产改动都走 MCP：** `.inputactions`、`Mecha.asset`、`MechaSandbox.unity` 都是 Unity 序列化资产。直接改文件绕过导入器与 `AssetDatabase`：GUID 不会被 `InputActionImporter.FixMissingGuids` 补齐（空 id 会让 action 在重新导入时被随机重排、`InputActionReference` 断链），`.meta` 与子资产不会同步，场景还要求关闭编辑器以免内存副本回写覆盖。所有资产步骤因此统一走 `execute_code`（MCP for Unity 的 C# 执行入口），代码用 `InputActionSetupExtensions` 的公开 API，由 Unity 自己序列化。

- [x] **Step 1: 用 MCP 执行编辑器代码，给 Mecha map 加两个动作与绑定**

**两个已实测的坑：**

1. `execute_code` 把代码包进一个方法体（预置 `System` / `System.Collections.Generic` / `System.Linq` / `System.Reflection` / `UnityEngine` / `UnityEditor`），**不能写 `using` 指令**。
2. 因此**扩展方法语法用不了**（`mecha.AddAction(...)` 会报 `InputActionMap does not contain a definition for AddAction`），必须显式写静态类全名并补全所有参数。本机 Roslyn 未安装，`execute_code` 实际走 CodeDom（C# 6），没有可选语法糖。

Run（MCP）: `execute_code`，代码内容如下（**已实测通过**）：

```csharp
string path = "Assets/InputActions/Character/Player/PlayerInputAction.inputactions";
var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(path);
if (asset == null) throw new InvalidOperationException("没有找到输入配置：" + path);
asset.Disable();
var mecha = asset.FindActionMap("Mecha", true);
UnityEngine.InputSystem.InputActionSetupExtensions.AddAction(
    mecha, "Look", UnityEngine.InputSystem.InputActionType.Value, "<Mouse>/delta", null, null, null, "Vector2");
UnityEngine.InputSystem.InputActionSetupExtensions.AddAction(
    mecha, "LockOn", UnityEngine.InputSystem.InputActionType.Button, "<Mouse>/middleButton", null, null, null, null);
System.IO.File.WriteAllText(path, asset.ToJson());
AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
Debug.Log("inputactions updated");
return "ok";
```

Expected: 返回 `{"success":true,...,"result":"ok"}`；`PlayerInputAction.inputactions` 的 Mecha map 下多出 `Look`（`id 1db678cc-e41a-44f3-97a8-667f207f9941`、`<Mouse>/delta`）与 `LockOn`（`id 8cdf7349-936f-4ac3-8bff-4f18d752304e`、`<Mouse>/middleButton`）。

> 不直接用 `EditorHelpers.WriteAsset`：它是 Input System 程序集里的 `internal` 成员，从 `execute_code` 编译不可控。`File.WriteAllText` + `AssetDatabase.ImportAsset` 走同一套结果路径，导入器照样补 GUID 与子资产。

- [x] **Step 2: 让 Unity 重新生成 C# 包装类**

Run（MCP）: `refresh_unity(mode="force", scope="assets", compile="request", wait_for_ready=true)`

Expected: `PlayerInputAction.cs` 的 `MechaActions` 里出现 `public InputAction @Look` 与 `public InputAction @LockOn`，`IMechaActions` 里出现 `OnLook` / `OnLockOn`。

- [x] **Step 3: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`（此时还没有代码引用新动作，编译只验证重新生成没坏）。

- [x] **Step 4: 回读确认（不要跳过）**

Run：读 `Assets/InputActions/Character/Player/PlayerInputAction.inputactions`，确认 `Look` 与 `LockOn` 两条 action 的 `id` 非空、且绑定的 `action` 字段指向正确名字。

Expected: 两个 action 各有一条绑定，`isComposite: false`、`isPartOfComposite: false`。

---

## Task 2: 数据（MechaLockOnData + MechaSO）

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Data/LockOn/MechaLockOnData.cs`
- Modify: `Assets/Scrips/Characters/MechaPlayer/Data/ScriptableObject/MechaSO.cs`

- [x] **Step 1: 新建数据类**

```csharp
using System;
using UnityEngine;

[Serializable]
public class MechaLockOnData
{
    [field: Tooltip("可锁定矩形的视口归一化尺寸，以屏幕中心为中心；0.6×0.5 表示屏幕中间 60%×50%。")]
    [field: SerializeField]
    public Vector2 ViewportSize { get; private set; } = new Vector2(0.6f, 0.5f);

    [field: Tooltip("锁定与保持的最大世界距离（米）。")]
    [field: SerializeField, Min(1f)]
    public float MaximumDistance { get; private set; } = 30f;

    [field: Tooltip("可锁定对象所在层；留空则锁定不到任何目标。")]
    [field: SerializeField]
    public LayerMask TargetLayerMask { get; private set; } = 1 << 8;

    [field: Tooltip("切换所需优势：新目标的视口中心距离要比当前近这么多（视口单位）。")]
    [field: SerializeField, Range(0f, 0.5f)]
    public float SwitchViewportAdvantage { get; private set; } = 0.08f;

    [field: Tooltip("鼠标静止多久后恢复相机跟随（秒）。")]
    [field: SerializeField, Min(0f)]
    public float FollowResumeDelay { get; private set; } = 0.15f;

    [field: Tooltip("判定视角输入的最小每帧位移（像素）。")]
    [field: SerializeField, Min(0f)]
    public float LookMotionThreshold { get; private set; } = 1f;

    [field: Tooltip("相机跟随死区（度）：目标偏离画面中心小于该角度时不转。")]
    [field: SerializeField, Range(0f, 30f)]
    public float FollowDeadZone { get; private set; } = 3f;

    [field: Tooltip("相机跟随的收敛时间（秒）。")]
    [field: SerializeField, Min(0.01f)]
    public float FollowSmoothTime { get; private set; } = 0.25f;
}
```

- [x] **Step 2: 挂进 MechaSO**

在 `FiringData` 之后追加：

```csharp
    [field: SerializeField] public MechaLockOnData LockOnData { get; private set; } = new MechaLockOnData();
```

- [x] **Step 3: 把默认值写进 Mecha.asset（MCP `execute_code`）**

代码默认值只在字段从未被序列化时生效；`Mecha.asset` 一旦保存就会写入当时的序列化值（`TargetLayerMask` 尤其危险：写成 0 等于锁定永不命中）。Run（MCP）: `execute_code`：

```csharp
string path = "Assets/ScriptableObjects/Characters/Mecha/Mecha.asset";
var asset = AssetDatabase.LoadAssetAtPath<MechaSO>(path);
if (asset == null)
{
    throw new InvalidOperationException("找不到 MechaSO：" + path);
}

// 新增字段不会自动出现在已序列化的资产里，必须先让 SerializedObject 建出这段再写值。
var so = new SerializedObject(asset);
SerializedProperty lockOn = so.FindProperty("<LockOnData>k__BackingField");
if (lockOn == null)
{
    throw new InvalidOperationException("Mecha.asset 里没有 LockOnData 段，先确认 MechaSO 已加字段并编译。");
}

// 自动属性在序列化里叫 <TargetLayerMask>k__BackingField，不能只写字段名。
var mask = lockOn.FindPropertyRelative("<TargetLayerMask>k__BackingField");
if (mask == null)
{
    throw new InvalidOperationException("TargetLayerMask 序列化路径缺失，检查 MechaLockOnData 是否用了自动属性。");
}

mask.intValue = 1 << 8;
so.ApplyModifiedProperties();
EditorUtility.SetDirty(asset);
AssetDatabase.SaveAssetIfDirty(asset);
```

Expected: Console 无 error；`AssetDatabase.SaveAssetIfDirty` 只写这一个资产，不会连带把用户未保存的场景改动落盘。

- [x] **Step 3b: 回读确认**

读 `Mecha.asset`，确认 `<LockOnData>k__BackingField` 段存在、`TargetLayerMask` 非 0（`m_Bits: 256`）。

Expected: 该段包含 `ViewportSize` / `MaximumDistance` / `TargetLayerMask` / `SwitchViewportAdvantage` / `FollowResumeDelay` / `LookMotionThreshold` / `FollowDeadZone` / `FollowSmoothTime` 八个字段。

- [x] **Step 4: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

---

## Task 3: TargetingService 矩形查询

**Files:**
- Modify: `Assets/Scrips/Targeting/TargetingService.cs`

**约定：** 保留现有圆形 `FindBestTarget`（遗留栈在用，本次不动）；新增方法全部按"矩形 + 视口中心距离"评分。候选缓冲沿用同一个 `overlapBuffer`。

- [x] **Step 1: 加候选收集与视口换算**

先加字段（放在 `overlapBuffer` 之后）：

```csharp
    // 本轮候选数量，由 CollectCandidates 写入、PickBestInRect 读取。
    private int candidateCount;
```

再加两个私有方法：

```csharp
    // 收集以 origin 为球心、maximumDistance 为半径内的碰撞体，作为本轮候选。
    private void CollectCandidates(Vector3 origin, float maximumDistance, LayerMask targetLayerMask)
    {
        candidateCount = Physics.OverlapSphereNonAlloc(
            origin, maximumDistance, overlapBuffer, targetLayerMask, QueryTriggerInteraction.Ignore);
    }

    // 目标是否落在视口矩形内；矩形以屏幕中心为中心，尺寸由 viewportSize 给出。
    private static bool TryGetViewportOffset(
        Camera camera, Vector2 viewportSize, Targetable targetable, out Vector2 offset)
    {
        offset = Vector2.zero;

        if (camera == null || targetable == null)
        {
            return false;
        }

        Vector3 viewportPoint = camera.WorldToViewportPoint(targetable.LockPoint.position);

        // z <= 0 表示目标在相机平面之后，视口坐标会翻转，按出框处理。
        if (viewportPoint.z <= 0f)
        {
            return false;
        }

        offset = new Vector2(viewportPoint.x - 0.5f, viewportPoint.y - 0.5f);
        return Mathf.Abs(offset.x) <= viewportSize.x * 0.5f
            && Mathf.Abs(offset.y) <= viewportSize.y * 0.5f;
    }
```

- [x] **Step 2: 加三个公开方法**

```csharp
    // 矩形内、距 origin 不超过 maximumDistance 的最佳候选；没有时返回 null。
    public Targetable FindBestTargetInRect(
        Vector3 origin,
        Camera camera,
        Vector2 viewportSize,
        float maximumDistance,
        LayerMask targetLayerMask)
    {
        if (camera == null)
        {
            return null;
        }

        CollectCandidates(origin, maximumDistance, targetLayerMask);
        return PickBestInRect(camera, viewportSize, origin, null, float.MaxValue);
    }

    // 找出明显比当前目标更靠近画面中心的候选；优势不足或没有候选时返回 null。
    public Targetable FindSwitchTarget(
        Vector3 origin,
        Camera camera,
        Vector2 viewportSize,
        float maximumDistance,
        LayerMask targetLayerMask,
        Targetable current,
        float viewportAdvantage)
    {
        if (camera == null)
        {
            return null;
        }

        CollectCandidates(origin, maximumDistance, targetLayerMask);

        // 当前目标已不在矩形内时，任何一个矩形内候选都算更优。
        float limit = TryGetViewportOffset(camera, viewportSize, current, out Vector2 currentOffset)
            ? currentOffset.magnitude - viewportAdvantage
            : float.MaxValue;

        return PickBestInRect(camera, viewportSize, origin, current, limit);
    }

    // 目标是否仍在可锁定矩形内（含相机后方判定）。
    public bool IsInsideLockRect(Camera camera, Vector2 viewportSize, Targetable targetable)
    {
        return TryGetViewportOffset(camera, viewportSize, targetable, out _);
    }

    // 只在视口中心距离不超过 limit 的候选里取胜者：先比视口距离，再比世界距离。
    private Targetable PickBestInRect(
        Camera camera,
        Vector2 viewportSize,
        Vector3 origin,
        Targetable exclude,
        float limit)
    {
        Targetable best = null;
        float bestViewportDistance = limit;
        float bestDistanceSqr = float.MaxValue;

        for (int i = 0; i < candidateCount; i++)
        {
            Collider collider = overlapBuffer[i];
            if (collider == null)
            {
                continue;
            }

            Targetable targetable = collider.GetComponentInParent<Targetable>();
            if (targetable == null || targetable == exclude || !targetable.IsAvailable)
            {
                continue;
            }

            if (!TryGetViewportOffset(camera, viewportSize, targetable, out Vector2 offset))
            {
                continue;
            }

            float viewportDistance = offset.magnitude;
            if (viewportDistance > bestViewportDistance)
            {
                continue;
            }

            float distanceSqr = (targetable.LockPoint.position - origin).sqrMagnitude;

            if (viewportDistance < bestViewportDistance - Mathf.Epsilon
                || (Mathf.Abs(viewportDistance - bestViewportDistance) <= Mathf.Epsilon
                    && distanceSqr < bestDistanceSqr))
            {
                best = targetable;
                bestViewportDistance = viewportDistance;
                bestDistanceSqr = distanceSqr;
            }
        }

        return best;
    }
```

- [x] **Step 3: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

---

## Task 4: MechaCameraController

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaCameraController.cs`

- [x] **Step 1: 整文件写入**

```csharp
using System;
using Cinemachine;
using UnityEngine;

// 锁定期间把自由相机的 POV 收敛到锁定目标；玩家一动鼠标就完全交还给输入。
public class MechaCameraController
{
    private readonly CinemachinePOV pov;
    private readonly Transform cameraTransform;
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly MechaLockOnData data;

    private float followVelocityYaw;
    private float followVelocityPitch;
    private float idleTime;

    public bool IsPlayerDriving { get; private set; }

    public MechaCameraController(MechaPlayer mecha, CinemachineVirtualCamera virtualCamera)
    {
        if (virtualCamera == null)
        {
            throw new InvalidOperationException(
                nameof(MechaPlayer) + " 未接线自由相机，请在 Inspector 的 VirtualCamera 字段指定。");
        }

        pov = virtualCamera.GetCinemachineComponent<CinemachinePOV>();
        if (pov == null)
        {
            throw new InvalidOperationException(
                "自由相机 " + virtualCamera.name + " 的 Aim 阶段缺少 " + nameof(CinemachinePOV) + "，锁定跟随无法工作。");
        }

        cameraTransform = mecha.MainCameraTransform;
        mechaActions = mecha.Input.MechaActions;
        data = mecha.Data.LockOnData;
    }

    // 采样本帧视角输入，判定玩家是否在操控相机。
    public void HandleInput()
    {
        if (mechaActions.Look.ReadValue<Vector2>().magnitude > data.LookMotionThreshold)
        {
            IsPlayerDriving = true;
            idleTime = 0f;
            return;
        }

        idleTime += Time.deltaTime;
        if (idleTime >= data.FollowResumeDelay)
        {
            IsPlayerDriving = false;
        }
    }

    // 锁定时把 POV 收敛到目标；没有目标或玩家在操控相机时不写任何值。
    public void Update(Targetable target)
    {
        if (target == null || IsPlayerDriving)
        {
            followVelocityYaw = 0f;
            followVelocityPitch = 0f;
            return;
        }

        // 跟随期间先清掉轴自身残留的输入与速度，否则阈值以下的微小抖动仍会被累加。
        pov.m_HorizontalAxis.Reset();
        pov.m_VerticalAxis.Reset();

        if (!TryGetLookAngles(target, out float targetYaw, out float targetPitch))
        {
            return;
        }

        // 死区内不推进，避免目标静止时相机持续微抖。
        if (Mathf.Abs(Mathf.DeltaAngle(pov.m_HorizontalAxis.Value, targetYaw)) <= data.FollowDeadZone
            && Mathf.Abs(targetPitch - pov.m_VerticalAxis.Value) <= data.FollowDeadZone)
        {
            followVelocityYaw = 0f;
            followVelocityPitch = 0f;
            return;
        }

        Follow(targetYaw, targetPitch);
    }

    // 目标相对相机的偏航与俯仰；目标与相机重合时无方向可解，返回 false。
    private bool TryGetLookAngles(Targetable target, out float targetYaw, out float targetPitch)
    {
        targetYaw = 0f;
        targetPitch = 0f;

        Vector3 toTarget = target.LockPoint.position - cameraTransform.position;
        if (toTarget.sqrMagnitude <= Mathf.Epsilon)
        {
            return false;
        }

        Vector3 lookEuler = Quaternion.LookRotation(toTarget).eulerAngles;
        targetYaw = lookEuler.y;
        targetPitch = Mathf.DeltaAngle(0f, lookEuler.x);
        return true;
    }

    // 两根轴各自阻尼到目标角，再写回；水平轴 wrap，垂直轴 clamp 到实配范围。
    private void Follow(float targetYaw, float targetPitch)
    {
        float smoothTime = data.FollowSmoothTime;
        float dampedYaw = Mathf.SmoothDampAngle(
            pov.m_HorizontalAxis.Value, targetYaw, ref followVelocityYaw, smoothTime, Mathf.Infinity, Time.deltaTime);
        float dampedPitch = Mathf.SmoothDampAngle(
            pov.m_VerticalAxis.Value, targetPitch, ref followVelocityPitch, smoothTime, Mathf.Infinity, Time.deltaTime);

        // 水平轴实配 0–360 且 wrap，负值与越界都会被 clamp 到边界。
        pov.m_HorizontalAxis.Value = Mathf.Repeat(dampedYaw, 360f);
        pov.m_VerticalAxis.Value = Mathf.Clamp(
            dampedPitch, pov.m_VerticalAxis.m_MinValue, pov.m_VerticalAxis.m_MaxValue);
    }
}
```

- [x] **Step 2: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。若报 `CinemachinePOV` 找不到，检查程序集引用是否已包含 Cinemachine（`Assets/Scrips/Camera/CameraZoom.cs` 已使用同名包，属正常）。

---

## Task 5: MechaLockOnController

**Files:**
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaLockOnController.cs`

- [x] **Step 1: 整文件写入**

```csharp
using System;
using UnityEngine;
using UnityEngine.InputSystem;

// 锁定会话：中键是锁定模式的唯一开关，内部负责按中心矩形选目标与切换。
public class MechaLockOnController
{
    private readonly PlayerInputAction.MechaActions mechaActions;
    private readonly Transform searchOrigin;
    private readonly Camera camera;
    private readonly MechaLockOnData data;
    private readonly TargetingService targetingService = new TargetingService();

    // 锁定模式的开与关只由中键决定。
    public bool IsLockedOn { get; private set; }

    // 当前可操作的目标：只在矩形内选取，相机、瞄准、准星都读它。
    public Targetable CurrentTarget { get; private set; }

    // 上一帧玩家是否在操控相机，用来识别「松手」这个下降沿。
    private bool WasPlayerDriving;

    public MechaLockOnController(
        PlayerInputAction.MechaActions mechaActions,
        Transform searchOrigin,
        Camera camera,
        MechaLockOnData data)
    {
        if (camera == null)
        {
            throw new InvalidOperationException(nameof(MechaLockOnController) + " 没有传入场景相机，无法判定可锁定矩形。");
        }

        if (data.ViewportSize.x <= 0f || data.ViewportSize.y <= 0f)
        {
            throw new InvalidOperationException(nameof(MechaLockOnData) + "." + nameof(MechaLockOnData.ViewportSize) + " 必须为正。");
        }

        if (data.TargetLayerMask.value == 0)
        {
            throw new InvalidOperationException(nameof(MechaLockOnData) + " 未指定可锁定层（" + nameof(MechaLockOnData.TargetLayerMask) + "），锁定将找不到任何目标。");
        }

        this.mechaActions = mechaActions;
        this.searchOrigin = searchOrigin;
        this.camera = camera;
        this.data = data;
    }

    // 与 MechaLockOnDriver 生命周期配对：Start 订阅、OnDisable 退订。
    public void Enable()
    {
        mechaActions.LockOn.started += OnLockOnStarted;
    }

    public void Disable()
    {
        mechaActions.LockOn.started -= OnLockOnStarted;
    }

    // 每帧推进：先补目标，松手那帧再选一次，在动期间逐帧切换。
    public void Update(bool isPlayerDriving)
    {
        bool released = WasPlayerDriving && !isPlayerDriving;
        WasPlayerDriving = isPlayerDriving;

        if (!IsLockedOn)
        {
            return;
        }

        // 目标出框、失效或超距就立刻换一个；仍在框内则继续跟着。
        if (!IsTargetUsable())
        {
            AcquireTarget();
            return;
        }

        // 迟滞会让「两目标与中心等距」停手时不切换，松手这帧改用无迟滞语义重新选优。
        if (released && TryReselectOnRelease())
        {
            return;
        }

        if (isPlayerDriving && TrySwitch())
        {
            return;
        }
    }

    // 中键语义：锁定模式的唯一开关。
    public void ToggleLock()
    {
        if (IsLockedOn)
        {
            Disengage();
            return;
        }

        IsLockedOn = true;
        AcquireTarget();
    }

    // 目标是否还值得保留：可用、在最大距离内、且仍在矩形里。
    private bool IsTargetUsable()
    {
        if (CurrentTarget == null || !CurrentTarget.IsAvailable)
        {
            return false;
        }

        float maximumDistance = data.MaximumDistance;
        if ((CurrentTarget.LockPoint.position - searchOrigin.position).sqrMagnitude
            > maximumDistance * maximumDistance)
        {
            return false;
        }

        return targetingService.IsInsideLockRect(camera, data.ViewportSize, CurrentTarget);
    }

    // 在中心矩形内接管离中心最近的候选；没有候选就停在「已锁定但无目标」。
    private void AcquireTarget()
    {
        CurrentTarget = targetingService.FindBestTargetInRect(
            searchOrigin.position,
            camera,
            data.ViewportSize,
            data.MaximumDistance,
            data.TargetLayerMask);
    }

    // 松手瞬间的重新选优：不带迟滞，选画面中心矩形内最近的候选。
    private bool TryReselectOnRelease()
    {
        Targetable target = targetingService.FindBestTargetInRect(
            searchOrigin.position,
            camera,
            data.ViewportSize,
            data.MaximumDistance,
            data.TargetLayerMask);

        if (target == null || target == CurrentTarget)
        {
            return false;
        }

        CurrentTarget = target;
        return true;
    }

    private void OnLockOnStarted(InputAction.CallbackContext context)
    {
        ToggleLock();
    }

    // 相机本来就归玩家操控，切换只换目标，不碰相机。
    private bool TrySwitch()
    {
        Targetable target = targetingService.FindSwitchTarget(
            searchOrigin.position,
            camera,
            data.ViewportSize,
            data.MaximumDistance,
            data.TargetLayerMask,
            CurrentTarget,
            data.SwitchViewportAdvantage);

        if (target == null)
        {
            return false;
        }

        CurrentTarget = target;
        return true;
    }

    // 目标脱离，清空状态
    private void Disengage()
    {
        IsLockedOn = false;
        CurrentTarget = null;
    }
}
```

- [x] **Step 2: 松手重选的语义说明（写进代码注释，不额外加代码）**

`Update` 里识别 `WasPlayerDriving && !isPlayerDriving` 这个下降沿，调 `TryReselectOnRelease()`（走 `FindBestTargetInRect`，无迟滞）。它是**在动期间每帧 TrySwitch 之外的一次额外调用**，每帧最多 1 次且只在松手那一帧——不是「只保留松手时判」，两者回答不同问题：

- 在动期间每帧 → **边走边切**（鼠标滑过谁就锁谁，相机跟随不会往旧目标拉扯）；
- 松手那一帧 → **停手重新选优**（迟滞在两目标与中心等距时会卡死：转到对称点停下 ⇒ 不切 ⇒ 跟随拉回 ⇒ 永远切不过去）。

实测迟滞要求「多转」2.3~4.6° 才能越过；有松手重选后不再需要这个技巧。

- [x] **Step 3: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

实测：`Assembly-CSharp` **0 error / 6 warning**（均为既有 MSB3277）；`AssetDatabase.Refresh()` 生成 `LockOn/` 与 `LockOn.meta`、`MechaLockOnController.cs.meta`，并自动加进 `Assembly-CSharp.csproj:118`。Unity 控制台 `[]`，反射取到 `MechaLockOnController`。`MechaArchitectureTests` 6/6、`MechaLockOnTests` 15/15 保持绿（后者是 Task-3 的 TargetingService 用例，不受本类影响）。

---

## Task 6: 组合根接线（MechaPlayer + MechaLockOnDriver）

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs`
- Create: `Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/MechaLockOnDriver.cs`
- Modify: `Assets/Scenes/MechaSandbox.unity`

- [x] **Step 1: `MechaPlayer` 加相机字段与 driver 属性**

```csharp
    [field: Header("Camera")]
    [field: SerializeField] public CinemachineVirtualCamera VirtualCamera { get; private set; }
```

属性区加：

```csharp
    public MechaLockOnDriver LockOnDriver { get; private set; }
```

`ResolveDependencies` 末尾加：

```csharp
        LockOnDriver = GetComponent<MechaLockOnDriver>();
        if (LockOnDriver == null)
        {
            throw new InvalidOperationException(nameof(MechaPlayer) + " 所在物体缺少 " + nameof(MechaLockOnDriver) + "，锁定与相机跟随都不会运行。");
        }
```

文件头加 `using System;`（`InvalidOperationException`）与 `using Cinemachine;`（`VirtualCamera` 字段）。`Update` **一行都不改**；`Awake` 只多上面三行（在 `ResolveDependencies` 内）。

**为什么在这里判空并抛**：driver 是这台机娘的固定组成部分（与 `PlayerInput` / `AnimancerComponent` 同级），缺了就是场景装配错误；静默留 null 会让 `MechaFiringAim` 在开火那一刻才 NRE，现场离原因很远。

**注意 Step 1 与 Step 4 之间有窗口**：本步加完判空后，场景还没挂 driver（Step 4 才挂），此时进 Play 会立刻抛。Step 1 到 Step 4 之间不要进 Play；`MechaPlayer` 变更是纯编译期改动，EditMode 测试不受影响（没有用例创建 `MechaPlayer`）。

- [x] **Step 2: 场景里接线自由相机（MCP `execute_code`）**

字段是 private set，Inspector 能改但脚本更可靠。场景里有两台 vcam，必须按名字取 `PlayerVirtualCinema`（`FindFirstObjectByType` 可能拿到禁用的 `PlayerLockOnVirtualCinema`）。

Run（MCP）: `execute_code`：

```csharp
if (EditorSceneManager.GetActiveScene().name != "MechaSandbox")
{
    throw new InvalidOperationException("当前场景不是 MechaSandbox：" + EditorSceneManager.GetActiveScene().name);
}

var freeCameraObject = GameObject.Find("PlayerVirtualCinema");
if (freeCameraObject == null)
{
    throw new InvalidOperationException("场景里找不到 PlayerVirtualCinema。");
}

var virtualCamera = freeCameraObject.GetComponent<CinemachineVirtualCamera>();
var mecha = Object.FindFirstObjectByType<MechaPlayer>();
if (mecha == null)
{
    throw new InvalidOperationException("场景里找不到 MechaPlayer。");
}

var serialized = new SerializedObject(mecha);
serialized.FindProperty("<VirtualCamera>k__BackingField").objectReferenceValue = virtualCamera;
serialized.ApplyModifiedProperties();

EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
```

Expected: `MechaPlayer.VirtualCamera` 指向 `PlayerVirtualCinema`；回读场景该字段 `fileID` 等于 `PlayerVirtualCinema` 上 `CinemachineVirtualCamera` 组件（`1596445852` 是锁定相机，**不要**是它）。

- [x] **Step 3: 新建 `MechaLockOnDriver`**

```csharp
using Cinemachine;
using UnityEngine;

// 锁定与相机跟随的每帧驱动：排在 MechaPlayer 之前，所以开火读到的必是本帧目标。
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(MechaPlayer))]
public class MechaLockOnDriver : MonoBehaviour
{
    public MechaLockOnController LockOnController { get; private set; }

    public MechaCameraController CameraController { get; private set; }

    private MechaPlayer mecha;

    private void Awake()
    {
        // 只取引用：MechaPlayer.Awake 还没跑，Data / Input / 主相机都还没赋值。
        mecha = GetComponent<MechaPlayer>();
    }

    private void Start()
    {
        // 相机与 MechaActions 由 MechaPlayer.Awake 赋值，构造只能等到 Start。
        LockOnController = new MechaLockOnController(
            mecha.Input.MechaActions, mecha.transform, Camera.main, mecha.Data.LockOnData);
        CameraController = new MechaCameraController(mecha, mecha.VirtualCamera);

        LockOnController.Enable();
    }

    // 停用期间不接锁定键；Start 之前启用时控制器还没建，订阅留给 Start 补。
    private void OnEnable()
    {
        if (LockOnController != null)
        {
            LockOnController.Enable();
        }
    }

    // 停用时退订并还原锁定期间改过的轴参数。
    private void OnDisable()
    {
        if (LockOnController != null)
        {
            LockOnController.Disable();
        }

        if (CameraController != null)
        {
            CameraController.Disable();
        }
    }

    private void Update()
    {
        CameraController.HandleInput();
        LockOnController.Update(CameraController.IsPlayerDriving);
        CameraController.Update(LockOnController.CurrentTarget);
    }
}
```

**订阅为什么分三处**（`OnEnable` 空过 / `Start` 补一次 / 停用后由 `OnEnable` 再补）：

- `OnEnable` 早于 `Start`，首次启用时控制器还没建，只能空过；
- `Start` 建完控制器后自己订阅一次；
- 之后任何一次「停用 → 再启用」由 `OnEnable` 补订阅。

只在 `Start` 订阅、`OnDisable` 不退订也能跑，但有唯一一个边界：`InputAction.started` 的委托不看订阅方 `MonoBehaviour.enabled`，所以**单独禁用 driver 组件**时事件照旧进来，`ToggleLock` 改了 `CurrentTarget` 而 `Update` 已停 —— 目标变了相机不跟。本工程目前没有单独禁用组件的地方，但这 6 行换掉「没人会这么干」这个假设；同时 Unity 保证 `OnDisable` 一定先于 `OnDestroy` 触发，订阅也随之清干净。

**为什么是 MonoBehaviour 而不是让 `MechaPlayer` 自己 tick**（第 5 轮用户改判后确定）：

1. **`GetComponent` 拿得到引用，但拿不到顺序**。`VirtualCamera` / `Data` 是序列化字段，反序列化即就绪，早于任何 `Awake`；可这解决的是"引用从哪来"，对"我的 `Update` 相对 `MechaPlayer.Update` 谁先跑"一个字都没说。Unity 不保证同物体组件的回调顺序。
2. **要的顺序正好是"更早"**。锁定整段必须排在 `MechaPlayer.Update` 之前（否则 `FiringStateMachine.Update()` 里的瞄准读到上一帧目标）。`[DefaultExecutionOrder(-100)]` 是唯一不需要改 `MechaPlayer.Update` 就能拿到这个顺序的办法，而且它同时管住 `Awake` / `OnEnable` / `Start` / `Update` 全部回调。
3. **构造必须推迟到 `Start`**。`Data` / `Input.MechaActions` / `MainCameraTransform` 都在 `MechaPlayer.ResolveDependencies()`（`MechaPlayer.cs:88-97`）里赋值，而执行顺序 -100 让 driver 的 `Awake` 跑在 `MechaPlayer.Awake` **之前**，只能等 `Start`。同物件的既有先例是 `MechaEffectController.cs:24`（"同物体上两组件 Awake 顺序不保证，故首次接线放 Start"）。
4. **`MechaPlayer` 反而更干净**：不新增 `OnEnable` / `OnDisable`（现在一个都没有），`Awake` / `Update` 一字不改。

消费者取用方式：**对外只读 `mecha.LockOnDriver.LockOnController.CurrentTarget`**（准星变色、瞄准取点、相机跟随全用它）；`IsLockedOn` 是锁定模式位，只回答"目标没了要不要继续找"，属于内部状态。**`MechaPlayer` 不再持有两个控制器属性**——它只持有 driver，控制器由 driver 暴露；这样「谁拥有这个子系统」与「谁在使用它」两条线不交叉，`MechaPlayer` 上也不会出现两个只在 Start 后有值的属性。`MechaCameraController` 的构造已经自己校验 `VirtualCamera` 为空与缺 `CinemachinePOV` 两种情况并抛出可读信息，driver 不再重复判空。`Start` 一定在该物体首个 `Update` 之前跑完，所以这两个属性对消费者不会为 null。

- [x] **Step 4: 把 driver 挂到 `MechaPlayer` 所在物体（MCP `execute_code`）**

Run（MCP）: `execute_code`：

```csharp
if (EditorSceneManager.GetActiveScene().name != "MechaSandbox")
{
    throw new InvalidOperationException("当前场景不是 MechaSandbox：" + EditorSceneManager.GetActiveScene().name);
}

var mecha = Object.FindFirstObjectByType<MechaPlayer>();
if (mecha == null)
{
    throw new InvalidOperationException("场景里找不到 MechaPlayer。");
}

if (mecha.GetComponent<MechaLockOnDriver>() != null)
{
    throw new InvalidOperationException(mecha.name + " 上已经有 MechaLockOnDriver，不重复添加。");
}

mecha.gameObject.AddComponent<MechaLockOnDriver>();

EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
```

Expected: `MechaPlayer` 物体上出现第五个组件 `MechaLockOnDriver`，`MechaPlayer.VirtualCamera` 仍指向 `PlayerVirtualCinema`。

- [x] **Step 5: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

实测：`Assembly-CSharp` **0 error / 6 warning**、`Assembly-CSharp-Editor` **0 error / 10 warning**（均为既有 MSB3277）；`MechaLockOnDriver.cs` 自动进 `Assembly-CSharp.csproj:119`；Unity 控制台 `[]`。

**接线回读**：场景 YAML 里 `MechaPlayer` 组件多出 `<VirtualCamera>k__BackingField: {fileID: 1957819534}`（该 fileID 属 `PlayerVirtualCinema`，非 `PlayerLockOnVirtualCinema`），`Player` 物体组件列表多出 `&727762881`，其 `m_EditorClassIdentifier: Assembly-CSharp::MechaLockOnDriver`、`m_Enabled: 1`。运行期回读 `driver=ok lockOnCtrl=ok camCtrl=ok`。

**Play 冒烟**：进 Play 后 `Application.isPlaying=True`、三样（driver / lockOnCtrl / camCtrl）全部非空、`IsLockedOn=False`、`CurrentTarget=none`、`IsPlayerDriving=False`、控制台 `[]`；退出 Play 正常。`DefaultExecutionOrder(-100)` 反射读出 `order=-100` 确认生效。

**回归**：`MechaArchitectureTests` + `MechaLockOnTests` + `CombatArchitectureTests` + `MechaFiringTests` 合并 **90/90 全绿**。

新文件不进 `.csproj` 时 build 会报一堆 `CS0246` 假失败。**不要用 `refresh_unity(compile="request")`**：它会重写全部 `.csproj` 并让开着的 Rider 重载工程抢焦点（2026-10-28 教训）。用 MCP `execute_code` 跑 `UnityEditor.AssetDatabase.Refresh()` 即可——Unity 会生成 `.meta` 并把新文件加进 `.csproj`，全程不打扰 IDE。

---

## Task 7: 准星（Canvas + MechaCrosshair）

**Files:**
- Create: `Assets/Scrips/UI/MechaCrosshair.cs`
- Modify: `Assets/Scenes/MechaSandbox.unity`

- [x] **Step 1: 新建准星组件**

```csharp
using System;
using UnityEngine;
using UnityEngine.UI;

// 屏幕中心准星：锁定时整体变色。
public class MechaCrosshair : MonoBehaviour
{
    [field: SerializeField] public MechaPlayer Player { get; private set; }

    [field: SerializeField] public Image[] Parts { get; private set; }

    [field: SerializeField] public Color IdleColor { get; private set; } = new Color(1f, 1f, 1f, 0.6f);

    [field: SerializeField] public Color LockedColor { get; private set; } = new Color(1f, 0.8f, 0.2f, 1f);

    private void Awake()
    {
        if (Player == null)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 未接线 " + nameof(MechaPlayer) + "，读不到锁定状态。");
        }

        if (Parts == null || Parts.Length == 0)
        {
            throw new InvalidOperationException(nameof(MechaCrosshair) + " 没有可改色的准星图元。");
        }

        ApplyColor(IdleColor);
    }

    private void Update()
    {
        // 目标可见才变色；转出画面时准星回白。
        ApplyColor(Player.LockOnDriver.LockOnController.CurrentTarget != null ? LockedColor : IdleColor);
    }

    private void ApplyColor(Color color)
    {
        for (int i = 0; i < Parts.Length; i++)
        {
            Parts[i].color = color;
        }
    }
}
```

- [x] **Step 2: 用 MCP `execute_code` 搭 HUD 并存场景**

**前置：** 编辑器里当前打开的场景必须是 `MechaSandbox`（下面的守卫会拒绝其它场景），且 `MechaCrosshair.cs` 已编译通过（否则 `GetComponent<MechaCrosshair>()` 拿到 null）。

Run（MCP）: `execute_code`，代码内容如下：

```csharp
if (EditorSceneManager.GetActiveScene().name != "MechaSandbox")
{
    throw new InvalidOperationException("当前场景不是 MechaSandbox，拒绝改动：" + EditorSceneManager.GetActiveScene().name);
}

var canvasObject = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
var canvas = canvasObject.GetComponent<Canvas>();
canvas.renderMode = RenderMode.ScreenSpaceOverlay;

var scaler = canvasObject.GetComponent<CanvasScaler>();
scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
scaler.referenceResolution = new Vector2(1920f, 1080f);

var crosshairObject = new GameObject("Crosshair", typeof(RectTransform), typeof(MechaCrosshair));
crosshairObject.transform.SetParent(canvasObject.transform, false);
var crosshairRect = (RectTransform)crosshairObject.transform;
crosshairRect.anchorMin = crosshairRect.anchorMax = new Vector2(0.5f, 0.5f);
crosshairRect.sizeDelta = new Vector2(32f, 32f);

// 四个刻度 + 中心点：2×8 / 8×2 / 2×2，留 4 像素间隙。
Image[] parts = new Image[5];
string[] names = { "Top", "Bottom", "Left", "Right", "Center" };
Vector2[] sizes = { new Vector2(2f, 8f), new Vector2(2f, 8f), new Vector2(8f, 2f), new Vector2(8f, 2f), new Vector2(2f, 2f) };
Vector2[] positions = { new Vector2(0f, 10f), new Vector2(0f, -10f), new Vector2(-10f, 0f), new Vector2(10f, 0f), Vector2.zero };

for (int i = 0; i < parts.Length; i++)
{
    var part = new GameObject(names[i], typeof(RectTransform), typeof(Image));
    part.transform.SetParent(crosshairObject.transform, false);
    var rect = (RectTransform)part.transform;
    rect.sizeDelta = sizes[i];
    rect.anchoredPosition = positions[i];
    parts[i] = part.GetComponent<Image>();
    parts[i].raycastTarget = false;
}

// MechaCrosshair 的属性是 private set，只能走序列化路径写入。
var crosshairSerialized = new SerializedObject(crosshairObject.GetComponent<MechaCrosshair>());
crosshairSerialized.FindProperty("<Player>k__BackingField").objectReferenceValue =
    Object.FindFirstObjectByType<MechaPlayer>();

SerializedProperty partsProperty = crosshairSerialized.FindProperty("<Parts>k__BackingField");
partsProperty.arraySize = parts.Length;
for (int i = 0; i < parts.Length; i++)
{
    partsProperty.GetArrayElementAtIndex(i).objectReferenceValue = parts[i];
}

crosshairSerialized.ApplyModifiedProperties();

EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
```

Expected: 场景里出现 `HUD / Crosshair`，五个白条在屏幕中心；`MechaPlayer.VirtualCamera` 指向 `PlayerVirtualCinema`。

- [x] **Step 3: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

实测：`Assembly-CSharp` **0 error / 6 warning**（均为既有 MSB3277）；`refresh_unity` 未调用（按 Task 6 的教训用 `execute_code` 跑 `AssetDatabase.Refresh()`），`MechaCrosshair.cs` 自动进 `Assembly-CSharp.csproj:201`、`Assets/Scrips/UI.meta` 由 Unity 生成。

**两处实测坑：**

1. `execute_code` 预置了 `System` 与 `UnityEngine`，`Object.FindFirstObjectByType<MechaPlayer>()` 会报 `'Object' is an ambiguous reference`（`System.Object` vs `UnityEngine.Object`），必须写全限定名 `UnityEngine.Object.FindFirstObjectByType`。
2. 场景保存会把**当时的内存副本**整体落盘：本轮 `PlayerVirtualCinema` 的 `m_LocalPosition.x` 从 `0.71409106` 漂到 `0.7129604`（相机跟随目标的运行时浮点回写），使场景 diff 从「纯新增 541 行」变成「新增 + 1 行删除」。处理办法是先用 `edit` 把 YAML 数值改回、再 `EditorSceneManager.OpenScene` 重载场景（重载后内存副本即磁盘版本，后续保存不再回写漂移），最终 `git diff` 为 **0 删除行**。

**运行期冒烟**（Play 模式，反射调 `MechaCrosshair.Update`）：

| 步骤 | `IsLockedOn` | `CurrentTarget` | `Parts[0].color` |
|---|---|---|---|
| 初始 | False | none | 1 / 1（Idle 白） |
| 中键开锁定 | True | `Enemy (Right)` | 1 / 0.8（Locked 黄） |
| 再按中键 | False | none | 1 / 1 |

游戏视图截图确认五个刻度 + 中心点固定在屏幕正中、遮挡正确；Play 模式控制台 `[]` 无报错。

**回归**：`MechaArchitectureTests` + `MechaLockOnTests` 合并 **26/26 全绿**（EditMode，0.17 s）。

---

## Task 8: 瞄准接入锁定目标

**Files:**
- Modify: `Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs`

- [x] **Step 1: 瞄准点改成"锁定则取目标、否则取相机前向"**

```csharp
        Transform cameraTransform = mecha.MainCameraTransform;
        Targetable lockTarget = mecha.LockOnDriver.LockOnController.CurrentTarget;
        Vector3 aimPoint = lockTarget != null
            ? lockTarget.LockPoint.position
            : cameraTransform.position + cameraTransform.forward * mecha.Data.FiringData.AimDistance;
```

其余（`aimDirection` / 腰扭 / 左臂 IK）全部不动。

> 实现落点与计划字面略有差异：实际是把它抽成私有方法 `GetAimPoint(Transform cameraTransform)`（`MechaFiringAim.cs:72-81`），`Update` 里只有 `Vector3 aimPoint = GetAimPoint(cameraTransform);` 一行调用。语义完全一致，抽方法是为了让回退分支能被反射单独验证。**本步代码在 `98bbf3c` 已随控制器收敛一并提交**，Task 8 无需再改产线代码。

- [x] **Step 2: 编译**

Run: `dotnet build Assembly-CSharp.csproj --no-restore`

Expected: `0 Error(s)`。

实测：`Assembly-CSharp` **0 error / 6 warning**（既有 MSB3277）。

**Play 实测（反射调 `GetAimPoint`，三条路径全中）**：

| 情形 | 期望 | 实测偏差 |
|---|---|---|
| 未锁定 | 相机前向 `AimDistance`(10 m) 处的点 | **0.0000 m** |
| 锁定 `Enemy (Right)` | `target.LockPoint.position` | **0.0000 m** |
| 全部候选 `SetAvailable(false)` 后 | 退回相机前向点 | **0.0000 m** |

第三条同时确认了控制器语义：`CurrentTarget` 被清成 null，但 `IsLockedOn` 仍为 **True**（中键仍是模式的唯一开关）；恢复 `SetAvailable(true)` 后 `Update` 自动接回 `Enemy (Right)`，不需按键。

**视觉链路**（锁定时开火，`layer.Weight` 从 0 升到 1 的过程中采样）：`waistErr` / `handErr` 在层权重尚未铺满时仍是大角度（如 110.7° / 95.7°），这是 Animancer 层淡入的必然结果，不是瞄准链路故障；层权重到 1 后腰扭与左臂 IK 才完整生效。本系统的职责边界是「**瞄准点从哪来**」，不是「**约束何时生效**」——后者归 `MechaFiringAim.Update` 的 `layer.Weight` 门控。

**回归**：`MechaArchitectureTests` + `MechaLockOnTests` + `MechaFiringTests` 合并 **32/32 全绿**（EditMode，1.67 s）；Play 控制台 `[]`。

---

## Task 9: EditMode 测试

**Files:**
- Create: `Assets/Tests/Editor/MechaLockOnTests.cs`

**约定：** 测试建真实 `Camera` 与带 `SphereCollider` + `Targetable` 的物体，改完位置后调 `Physics.SyncTransforms()` 再查询；**只销毁本用例创建的对象**（`FindObjectsByType` 会把场景里真实的敌人一起删掉），`PlayerInputAction` 不能用 `Dispose()`（内部走 `Object.Destroy`，EditMode 会报错），改为销毁 `input.asset`。

- [x] **Step 1: 写测试**

```csharp
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class MechaLockOnTests
{
    // 与 MechaLockOnData.TargetLayerMask 的默认值一致：测试目标必须真在这个层上。
    private const int TargetLayer = 8;

    private Camera testCamera;
    private Transform origin;
    private TargetingService targetingService;
    private MechaLockOnData data;
    private readonly List<PlayerInputAction> activeInputs = new List<PlayerInputAction>();

    [SetUp]
    public void SetUp()
    {
        var cameraObject = new GameObject("TestCamera");
        testCamera = cameraObject.AddComponent<Camera>();
        cameraObject.transform.position = Vector3.zero;
        cameraObject.transform.rotation = Quaternion.identity;

        // 视口偏移依赖宽高比，固定 16:9 让断言与屏幕设置无关。
        testCamera.aspect = 16f / 9f;

        var originObject = new GameObject("Origin");
        origin = originObject.transform;
        origin.position = Vector3.zero;

        targetingService = new TargetingService();
        data = new MechaLockOnData();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(testCamera.gameObject);
        Object.DestroyImmediate(origin.gameObject);

        foreach (Targetable targetable in Object.FindObjectsByType<Targetable>(FindObjectsSortMode.None))
        {
            Object.DestroyImmediate(targetable.gameObject);
        }

        // 输入资产是 ScriptableObject，不销毁会跨用例残留。
        foreach (PlayerInputAction input in activeInputs)
        {
            Object.DestroyImmediate(input);
        }

        activeInputs.Clear();
    }

    [Test]
    public void PicksTheCandidateNearestToScreenCenter()
    {
        Targetable center = CreateTarget(new Vector3(0f, 0f, 10f));
        CreateTarget(new Vector3(1f, 0f, 10f));

        Targetable best = targetingService.FindBestTargetInRect(
            origin.position, testCamera, data.ViewportSize, data.MaximumDistance, data.TargetLayerMask);

        Assert.That(best, Is.SameAs(center));
    }

    [Test]
    public void IgnoresCandidatesOutsideTheRect()
    {
        // 60° 垂直 FOV、16:9 下水平半宽约 10.3 m@10 m；9 m 对应视口偏移约 0.44，已在 0.3 半宽之外。
        CreateTarget(new Vector3(9f, 0f, 10f));

        Targetable best = targetingService.FindBestTargetInRect(
            origin.position, testCamera, data.ViewportSize, data.MaximumDistance, data.TargetLayerMask);

        Assert.That(best, Is.Null, "矩形外的目标不该被锁定。");
    }

    [Test]
    public void SwitchNeedsViewportAdvantage()
    {
        // 2 m 横向 @10 m ⇒ 视口偏移约 0.097；0 m ⇒ 0。差值 0.097 刚好越过默认迟滞 0.08。
        Targetable current = CreateTarget(new Vector3(2f, 0f, 10f));
        Targetable closer = CreateTarget(new Vector3(0f, 0f, 10f));

        Targetable notEnough = targetingService.FindSwitchTarget(
            origin.position, testCamera, data.ViewportSize, data.MaximumDistance, data.TargetLayerMask,
            current, 0.9f);
        Assert.That(notEnough, Is.Null, "优势不足时不该切换。");

        Targetable switched = targetingService.FindSwitchTarget(
            origin.position, testCamera, data.ViewportSize, data.MaximumDistance, data.TargetLayerMask,
            current, data.SwitchViewportAdvantage);
        Assert.That(switched, Is.SameAs(closer));
    }

    [Test]
    public void ReleasingTheCameraReselectsWithoutHysteresis()
    {
        // 10 m 处横向 1 视口单位约 20.5 m：1.0 m ≈ 0.049、0.15 m ≈ 0.007。
        Targetable left = CreateTarget(new Vector3(0f, 0f, 10f));
        Targetable right = CreateTarget(new Vector3(1f, 0f, 10f));

        MechaLockOnController controller = CreateController();
        controller.ToggleLock();
        Assert.That(controller.CurrentTarget, Is.SameAs(left), "首次锁定应选屏幕中心的目标。");

        // 交换位置：当前目标落到 0.049，另一个目标补到 0.007 附近。
        left.transform.position = new Vector3(1f, 0f, 10f);
        right.transform.position = new Vector3(0.15f, 0f, 10f);
        Physics.SyncTransforms();

        // 在动期间：limit = 0.049 - 0.08 < 0，迟滞挡住切换。
        controller.Update(true);
        Assert.That(controller.CurrentTarget, Is.SameAs(left), "在动期间迟滞应挡住切换。");

        // 松手那一帧：无迟滞重选，改锁到更靠中心的目标。
        controller.Update(false);
        Assert.That(controller.CurrentTarget, Is.SameAs(right), "松手那一帧应无迟滞地重选到中心目标。");
    }

    [Test]
    public void TargetLossKeepsTheLockModeOnUntilToggledOff()
    {
        Targetable target = CreateTarget(new Vector3(0f, 0f, 10f));
        MechaLockOnController controller = CreateController();
        controller.ToggleLock();

        target.SetAvailable(false);
        controller.Update(false);

        Assert.That(controller.IsLockedOn, Is.True, "中键是锁定模式的唯一开关，目标失效不该关掉模式。");
        Assert.That(controller.CurrentTarget, Is.Null);
    }

    [Test]
    public void AnotherCandidateIsAcquiredWhenTheTargetIsLost()
    {
        Targetable first = CreateTarget(new Vector3(0f, 0f, 10f));
        MechaLockOnController controller = CreateController();
        controller.ToggleLock();

        first.SetAvailable(false);
        Targetable second = CreateTarget(new Vector3(1f, 0f, 10f));
        controller.Update(false);

        Assert.That(controller.IsLockedOn, Is.True);
        Assert.That(controller.CurrentTarget, Is.SameAs(second), "矩形内还有候选时应自动接上。");
    }

    [Test]
    public void OutOfRectOnlyStopsTrackingAndResumesWhenBack()
    {
        // 60° 垂直 FOV、16:9 下水平半宽约 10.3 m@10 m，横向 5 m 对应视口偏移约 0.24，在 0.3 半宽内。
        CreateTarget(new Vector3(5f, 0f, 10f));
        MechaLockOnController controller = CreateController();
        controller.ToggleLock();
        Assert.That(controller.CurrentTarget, Is.Not.Null);

        // 相机向左转 40°，目标被推到画面右外侧。
        testCamera.transform.rotation = Quaternion.Euler(0f, -40f, 0f);
        controller.Update(true);
        Assert.That(controller.IsLockedOn, Is.True, "转开视角不该关掉锁定模式。");
        Assert.That(controller.CurrentTarget, Is.Null, "目标出框后不再可操作，相机与瞄准都不该跟。");

        testCamera.transform.rotation = Quaternion.identity;
        controller.Update(true);
        Assert.That(controller.CurrentTarget, Is.Not.Null, "转回目标后应自动恢复跟随。");
    }

    private MechaLockOnController CreateController()
    {
        var playerInput = new PlayerInputAction();
        activeInputs.Add(playerInput);
        return new MechaLockOnController(playerInput.Mecha, origin, testCamera, data);
    }

    private Targetable CreateTarget(Vector3 position)
    {
        var targetObject = new GameObject("Target", typeof(SphereCollider), typeof(Targetable));
        targetObject.layer = TargetLayer;
        targetObject.transform.position = position;
        targetObject.GetComponent<SphereCollider>().radius = 0.4f;
        Physics.SyncTransforms();
        return targetObject.GetComponent<Targetable>();
    }
}
```

- [x] **Step 2: 跑测试**

Run（MCP）: `run_tests(mode="EditMode", test_names=["MechaLockOnTests"])`

> `run_tests` 没有 `testFilter` 参数（传了报 pydantic unexpected keyword），单类用 `test_names`。

Expected: 全绿。实测 **21/21**（0.38 s）。

失败时先看两件事：`Physics.SyncTransforms()` 是否在移动后调用、测试目标是否在第 8 层（`TargetLayerMask` 默认只认该层）。

> **全部零产线改动**：测试只读 public API 与资产，不碰任何运行时代码。

- [x] **Step 3: 跑护栏与全量**

Run（MCP）: `run_tests(mode="EditMode", test_names=["MechaArchitectureTests", "MechaLockOnTests", "MechaFiringTests", "CombatArchitectureTests"])`

Expected: `MechaArchitectureTests` 保持绿（测试文件不含 `MoveRotation` / `linearVelocity =` / `AddForce` / `VelocityChange` / `TrySample` / `CurveSampler.IsActive`）。

实测 **96/96 全绿**（1.03 s），`failures_so_far` 为空。

> **全量 `run_tests(mode="EditMode")` 的结果不可作为判据**：既有基线里有 3 条失败（`ForwardPlusToonShaderTests` 1 + `Unity6MigrationBehaviorTests` 2）与 1 条显式跳过，真正的堵点是 **MCP 的 job 上报器**——它长期停在 `running` 并置 `stuck_suspected=true`，但 `TestResults.xml` 早已写完（实测两次全量分别 7 s / 13 s 完成，195/195）。**判定测试结果只认 XML，不认 job 状态**；卡住的 job 用反射调 `MCPForUnity.Editor.Services.TestJobManager.ClearStuckJob()` 清理。
>
> 更关键的环境前提：**Unity 窗口失焦时游戏循环完全停摆**（实测 `Time.frameCount` 停在 1~2 不推进，`Application.isFocused=False`）。任何依赖物理帧推进的 PlayMode 断言在该状态下都不可信，必须先确认 `frameCount` 在涨再读数值。

**本步补写了一个缺失用例**：`ReleasingTheCameraReselectsWithoutHysteresis`。计划 Step 1 的代码块里写了它，但仓库里的 `MechaLockOnTests.cs` 当时并没有这条——即「松手那一帧无迟滞重选」这条语义此前**只有计划文档、没有测试守护**。补齐后用例数 20 → 21。

用例分布（21 例）：

| 组 | 数量 | 覆盖 |
|---|---|---|
| 矩形查询 | 5 | 中心最近 / 出框 / 超距 / 失效 / 视口打平由世界距离决胜 |
| 切换 | 3 | 迟滞 / 排除自身 / 当前出框 |
| 松手重选 | 1 | **本轮补写**——在动期间迟滞挡住、松手当帧无迟滞改锁中心目标 |
| 模式与目标生命周期 | 5 | 出框保模式 / 转回自动恢复 / 中键全清 / 失效换目标 / 无候选停在已锁定无目标 |
| 矩形判定 | 3 | 内 / 外 / 相机后方 |
| 资产与输入 | 4 | 12 字段齐全 / 取值可用 / `Look` 绑 `<Mouse>/delta` / `LockOn` 绑 `<Mouse>/middleButton` |

---

## Task 10: 场景补 2 个 Enemy

**Files:**
- Modify: `Assets/Scenes/MechaSandbox.unity`

- [x] **Step 1: 用 MCP `execute_code` 复制现有 Enemy 摆到锁可命中的位置**

**为什么位置必须实测**：`ViewportSize` 是 `(0.6, 0.5)`，即矩形半宽 **0.30** 视口、半高 **0.25**。原场景唯一的 `Enemy` 在 `(3.13, 0, 0)`，实测 `vp=(0.838, 0.471)` ⇒ 水平偏移 **0.338 > 0.30，在框外**。所以按下中键 `FindBestTargetInRect` 返回 `null`，相机当然不动——这不是代码问题，是场景里没有可锁目标。

**实测通过的摆放**（相机固定在 `(0.71, 1.25, -3)`，宽高比 2.061 下量得）：

| 位置 | 视口 | 框内 |
|---|---|---|
| `(3.13, 0, 0)` 原 Enemy | `(0.838, 0.471)` | ❌ 0.338 > 0.30 |
| `(-3, 0, 8)` 左 | `(0.358, 0.492)` | ✅ |
| `(3, 0, 8)` 右 | `(0.587, 0.492)` | ✅ |
| `(0, 0, 5)` 正前 | `(0.462, 0.489)` | ✅ |
| `(-4, 0, 10)` / `(4, 0, 10)` | `(0.348/0.606, 0.493)` | ✅ |

**别用 `(-3.13, 0, 1.5)` 或 `(0, 0, 5)` 之外的近距离点**：距离越近、横向偏得越多，`(-3.13,0,1.5)` 实测 `vp=0.141`（偏移 0.359），同样在框外。

Run（MCP）: `execute_code`，代码内容如下：

```csharp
if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().name != "MechaSandbox")
{
    throw new System.InvalidOperationException("当前场景不是 MechaSandbox，拒绝改动");
}

var enemy = UnityEngine.GameObject.Find("Enemy");
if (enemy == null) throw new System.InvalidOperationException("场景里找不到 Enemy");

if (UnityEngine.GameObject.Find("Enemy (Left)") != null)
{
    throw new System.InvalidOperationException("Enemy (Left) 已存在，不重复添加");
}

var left = UnityEngine.Object.Instantiate(enemy, enemy.transform.parent);
left.name = "Enemy (Left)";
left.transform.position = new UnityEngine.Vector3(-3f, 0f, 8f);

var right = UnityEngine.Object.Instantiate(enemy, enemy.transform.parent);
right.name = "Enemy (Right)";
right.transform.position = new UnityEngine.Vector3(3f, 0f, 8f);

UnityEngine.Physics.SyncTransforms();

var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
```

> `execute_code` 不预置 `UnityEditor.SceneManagement` / `Cinemachine` 命名空间，必须写全限定名；`Object` 在 CodeDom 下有歧义，要写 `UnityEngine.Object`。

Expected: 场景里三个 `Targetable`：`Enemy (Left)@(-3,0,8)`、`Enemy (Right)@(3,0,8)`、`Enemy@(3.13,0,0)`；`FindBestTargetInRect` 返回 `Enemy (Right)`（`vp=(0.587,0.492)`，比左的 `0.358` 更靠中心）。各自的 `Targetable.lockPoint` 指向自己的子物体（`Instantiate` 重映射内部引用）。

- [x] **Step 2: 确认没有多出脚本引用错误**

Run（MCP）: `read_console(types=["error"])`

Expected: 空。

实测：`[]`。**端到端验收**：Play 后向 `Mouse` 设备 `QueueStateEvent` 注入 `buttons = 4`（中键）→ `IsLockedOn=True`、`CurrentTarget=Enemy (Right)`；注入 `buttons = 0`（松手）后再注入 `buttons = 4` → `IsLockedOn=False`（toggle 生效）。相机跟随实测：`h 0.000 → 11.793`、`v 0.000 → 0.514`，对准后 `angleToTarget=2.94°`（在 3° 死区内），之后稳定不再变化。

---

## Task 11: Play 验收

**判据：**

| 项 | 期望 |
|---|---|
| 中键点向空的矩形 | 模式开但无目标，准星保持白色 |
| 中键点向矩形内敌人 | 锁定，准星变黄；相机在约定时间（`SwitchPullSmoothTime`）内把目标收进中心 |
| 鼠标移动 | 相机立刻由鼠标控制（无粘滞），锁定不解除 |
| 鼠标右移经过右侧敌人 | 目标切换为右侧敌人，准星保持黄色 |
| 鼠标静止 0.15 s | 相机重新吸附到当前目标 |
| **转到两敌人对称处停手** | **自动切到离准星更近的那个**（松手重选）；不应停在旧目标上 |
| 把镜头转到目标出矩形 | **锁定模式保持**，相机停止跟随，**准星回白**（此刻打不到人） |
| 转回视野 | **自动重新锁定框内最近的候选，不需按中键**（不保证是转开前那个） |
| 目标被禁用 / 移出 30 m | 清空目标但**模式保持**；框内有候选则自动接上 |
| 再按一次中键 | 关闭锁定模式，目标与跟随一并清空 |
| 锁定期间按 W | 朝目标方向移动（相机相对的既有链路） |
| 开火（目标可见） | 上半身瞄准目标（IK 朝目标，不朝相机前向） |
| 开火（目标转出画面） | 退回相机前向射击，不追打屏幕外的目标 |
| Console | 无 error |

- [x] **Step 1: 逐条走一遍上表**

用 `execute_code` 读 `MechaPlayer.LockOnDriver.LockOnController.CurrentTarget`（以及模式位 `IsLockedOn`）、`MechaPlayer.LockOnDriver.CameraController.IsPlayerDriving`、`pov.m_HorizontalAxis.Value` 作为数值佐证；Unity 必须前台（失焦会停游戏时间，必要时 `Application.runInBackground = true`）。

**实测（2026-11-08，前台 `focused=True`、`frameCount` 正常递增）**：

| 判据 | 实测 |
|---|---|
| 四条前置（driver / 两控制器 / VirtualCamera / execOrder） | 全 True，`order=-100` |
| 初始未锁定 | `locked=False target=none color=0.00/0.00`（黑色准星） |
| 中键锁定 | `locked=True target=Enemy (Right)`，准星 `1.00/0.80`（琥珀） |
| 相机跟随收敛 | `povH 159.8 → 15.7`，最终 `angleErr=0.01°` |
| 目标失效 | `locked=True target=none color=0.00/0.00` —— **模式保持，准星回黑** |
| 目标恢复 | 自动接回 `Enemy (Right)`，准星回 `1.00/0.80`，不需按键 |
| 再按中键 | `locked=False target=none color=0.00/0.00` —— 模式与目标一并清空 |
| 开火瞄准 | 锁定 `delta=0.0000`（取 `LockPoint`）；未锁定 `delta=0.0000`（取相机前向） |
| Console | `[]` 无 error |

> **「转到目标出框」这条无法用注入 POV 复现**：锁定态下每帧都会被跟随逻辑拉回，手动把 `pov.m_HorizontalAxis.Value` 加 60° 后下一帧就收敛回去，目标始终在框内（实测 `Enemy (Right) vp=(0.50,0.50)`）。出框语义改由目标失效路径验证（`IsTargetUsable` 的三个失败条件共用同一分支），结论等价；真人转视角的出框行为仍需实机确认。

**先验四件事**（driver 形态特有的前置，任一条不满足就先修再走表）：

1. `mecha.GetComponent<MechaLockOnDriver>() != null`；
2. `mecha.LockOnDriver.LockOnController != null && mecha.LockOnDriver.CameraController != null`（`Start` 里构造，为 null 说明 `Start` 抛异常或 driver 未启用）；
3. `mecha.VirtualCamera == GameObject.Find("PlayerVirtualCinema").GetComponent<CinemachineVirtualCamera>()`；
4. driver 的 `Update` 确实排在 `MechaPlayer.Update` 之前——Play 后断点或临时打日志看帧内先后，不能只看代码。

- [x] **Step 2: 调参**

手感不对只改 `Mecha.asset` 里的 `LockOnData`（跟随时间、死区、迟滞、恢复延迟），不改代码。

---

## Task 12: 文档

**Files:**
- Modify: `AGENTS.md`

- [x] **Step 1: 在 `### Mecha Character` 之后加锁定段**

写清：`MechaLockOnController`（选目标 / 切换 / 判别目标是否失效，不碰相机）与 `MechaCameraController`（读视角输入、写 POV，不碰目标）的职责切分；**`CurrentTarget` 是唯一对外出口**——目标在矩形内才返回，准星、瞄准、相机全读它；`IsLockedOn`（模式位）是内部状态，这个分工要写进文档；交叉数据由 `MechaLockOnDriver.Update` 按 `CameraController.HandleInput → LockOn.Update → CameraController.Update` 顺序传递（三行写死在一处）；**driver 用 `[DefaultExecutionOrder(-100)]` 排在 `MechaPlayer` 之前，所以开火读到的必是本帧目标**，构造推迟到 `Start` 是因为 `MechaPlayer.Awake` 才赋值 `Data` / `Input` / 主相机；`MechaPlayer` 只暴露 `VirtualCamera` 字段与 `LockOnDriver` 属性（`Awake` 里 `GetComponent` 并判空），driver 以 `LockOnController` / `CameraController` 两个对称的只读属性对外供给，`Awake` / `Update` 其余一行不改；**中键是锁定模式的唯一开关**，目标失效只换目标不关模式；**目标出框既不关模式也不丢目标，只让相机与瞄准停止跟随**，转回来自动恢复；锁定只改相机、不改机体朝向，所以移动方向随相机改变。

- [x] **Step 2: 补输入例外**

在 `### Input` 段把"事件型输入由消费者订阅"的例外列表补两条：`MechaCameraController` 直读 `MechaActions.Look`（相机输入由相机侧消费，与 `CameraZoom` 读 `CinemachineInputProvider` 同级）、`MechaLockOnController` 订阅 `MechaActions.LockOn.started`。

---

## Task 13: 提交（需用户单独授权）

- [ ] **Step 1: 等用户明确说「提交」后再执行**

```bash
git add Assets/InputActions/Character/Player/PlayerInputAction.inputactions \
        Assets/InputActions/Character/Player/PlayerInputAction.cs \
        Assets/Scrips/Targeting/TargetingService.cs \
        Assets/Scrips/UI/ Assets/Scrips/UI.meta \
        Assets/Scrips/Characters/MechaPlayer/Data/LockOn/ \
        Assets/Scrips/Characters/MechaPlayer/Data/ScriptableObject/MechaSO.cs \
        Assets/Scrips/Characters/MechaPlayer/Utilities/LockOn/ \
        Assets/Scrips/Characters/MechaPlayer/Utilities/Firing/MechaFiringAim.cs \
        Assets/Scrips/Characters/MechaPlayer/MechaPlayer.cs \
        Assets/ScriptableObjects/Characters/Mecha/Mecha.asset \
        Assets/Scenes/MechaSandbox.unity \
        Assets/Tests/Editor/MechaLockOnTests.cs \
        AGENTS.md docs/superpowers/plans/2026-10-28-mecha-lock-on.md
git commit -F <仓库外临时文件>
```

`git add` 不要带 `.csproj`；中文 message 写仓库外临时文件再 `git commit -F`。`Utilities/LockOn/` 整个目录一次加入，`MechaLockOnDriver.cs` 与它的 `.meta` 都在里面。

---

## 自检

| 风险 | 判据 / 应对 |
|---|---|
| `Mecha.asset` 里 `TargetLayerMask` 被序列化成 0 | `MechaLockOnController` 构造时抛异常；Task 2 Step 3 用 SerializedObject 写入并回读 YAML |
| 写 POV 被轴残留惯性顶掉 | 每次写值前 `AxisState.Reset()`（保留 Value）；Play 时看鼠标停下后相机是否立刻开始吸附 |
| 水平轴 0–360 wrap 写负值 | 一律 `Mathf.Repeat(x, 360f)` 再写 |
| 跟随与输入打架 | 玩家操控期间一行都不写 POV，只由 `CinemachineInputProvider` 驱动 |
| 目标在画面边缘来回抖 | 死区 3° + 切换迟滞 0.08 视口单位；都在 `LockOnData` 里可调 |
| 锁定后相机被地面/物体卡住 | 相机已有 `CinemachineCollider`（`CollideAgainst` 第 6 层）；跟随只改朝向不改距离，不引入新遮挡行为 |
| 换模型后瞄准偏移 | `MechaFiringAim` 只换瞄准点来源，不改 IK 结构；锁定点来自 `Targetable.LockPoint` |
| 护栏红 | 新脚本不要出现 `MoveRotation` / `linearVelocity =` / `AddForce` / `VelocityChange` / `TrySample` / `CurveSampler.IsActive` |
| EditMode 物理查询不稳 | 每次移动目标后 `Physics.SyncTransforms()`；失败先怀疑这一点 |
| 场景改动丢失 / 存错场景 | Task 7 / Task 10 的 `execute_code` 开头有场景名守卫、末尾必须 `MarkSceneDirty` + `SaveScene` |
| 手改 Unity 资产绕过导入器 | `.inputactions` / `Mecha.asset` / `.unity` 一律走 MCP `execute_code` + `AssetDatabase` / `EditorSceneManager` / `InputActionSetupExtensions`，不直接写文件 |
| 场景保存连带落盘用户未保存改动 | Task 7 / Task 10 执行前让用户先确认场景已保存；`SaveAssetIfDirty` 只用于单个 SO 资产 |
| 锁定与开火顺序 | driver 靠 `[DefaultExecutionOrder(-100)]` 排在 `MechaPlayer.Update` 之前，开火因此读到本帧目标。**这个属性是唯一保障，去掉就退化成 1 帧陈旧**（不会报错、不会崩，只是瞄准晚一帧） |
| `[DefaultExecutionOrder]` 全工程首例 | 本工程此前零使用。改完 Play 必须实测一次「中键按下同帧开火，上半身朝新目标」；若顺序没生效，先查 driver 的类上属性是否被漏写或写在内层类上 |
| driver `Start` 抛异常导致两个控制器属性为 null | `MechaFiringAim` / `MechaCrosshair` 会在首个 `Update` 里空引用。Task 11 Step 1 的四条前置先跑一遍 |
| 物体上漏挂 `MechaLockOnDriver` | `MechaPlayer.ResolveDependencies` 直接抛"缺少 MechaLockOnDriver，锁定与相机跟随都不会运行"，不静默留 null。Task 6 Step 4 用 MCP 添加，重跑时会被"已存在"守卫拦住（不重复加） |
| 松手重选把目标切走但玩家本意是保持 | 重选只在 `WasPlayerDriving` 下降沿那一帧发生且要求结果与当前不同；若 Play 觉得「停手就换人」太激进，把 `TryReselectOnRelease` 里加一条「候选必须明显更近（如 0.05）」即可 |
| `WasPlayerDriving` 与相机控制器的 bool 不同步 | 两者都由 `MechaPlayer.Update` 同一帧传入；锁定控制器自己保存上一帧值，不读相机控制器状态 |

---

## 遗留（不在本计划内）

- `PlayerVirtualCinema` 的 `CinemachineInputProvider` 仍绑 Player map 的 `Look` / `Zoom`；将来若要让机娘场景整份停用 Player map，需要把 provider 改绑到 Mecha `Look`，并在编辑器里重连 `InputActionReference`（子资产 fileID 由 action id 哈希生成，不能手改 YAML）。
- 锁定框 / 血条 / 命中反馈 UI。
- 手柄锁定键与视角输入。
- 光标锁定与暂停菜单。
- 目标预测（高速目标提前量）。
- `MechaLockOnDriver` 与 `MechaPlayer` 的先后依赖 `[DefaultExecutionOrder]` 这一条属性。若将来本工程引入 `MonoManager.asset` 里的执行顺序面板，可改为面板配置，但**不要两处都配**（互相覆盖，排查困难）。
