# 受击系统重构实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> **状态（2026-11-25）：已完成。** Task 1-8 全部落地并提交：`3111f86` / `9be6e1a` / `fb571dc`／`0738d25`（Task 1-3 与提交步骤补勾）、`4e2b4bf`（Task 4）、`4847752`（Task 5）、`7dd2222`（Task 6）、`1b6aaec`（Task 7）、`78d0a09`（Task 8）。回归：`CombatArchitectureTests` 64/64、`ProjectileTests` 3/3；Task 7 的 Play 验收（伤害、命中特效、不转身、零泄漏、已 stop）已通过。

**Goal:** 让命中点特效由弹药无条件决定、受击方不再配置任何命中特效、命中不再强制敌人转身，并把 `Characters/Combat/` 这个玩家旧地址拆掉。

**Architecture:** `HitContext` 契约**冻结**（签名与字段全不变，只是文件从 `Characters/Combat/` 搬到顶层 `Hit/`）。`EnemyHitReceiver` 去掉 `HitReceiverBase` 继承、删除特效字段与 `base` 调用，成为敌人命中的唯一入口。`Projectile` 在 `hit.point` 无条件播放弹着特效后再通知接收方。

**Tech Stack:** Unity 6000.5.3f1、C#、NUnit EditMode、MCP for Unity、dotnet build 编译校验

---

## 硬约束

**旧栈一个文件都不动。** `Assets/Scrips/Characters/Player/` 整棵子树（含 `CombatExecutor.cs`、`ComboConfig.cs`、`ComboList.cs`、全部 `Player*Data`）不修改、不移动、不删除。

因此 `HitContext` 的签名与字段**冻结**：它有旧栈一处构造调用（`CombatExecutor.cs:127`），改签名就要改旧栈。本计划全程不改 `HitContract.cs` 的内容，只搬文件位置。

**提交需用户授权。** 计划里给了提交步骤，按项目规矩不得自作主张执行。

**每个 Task 都能独立编译、独立测试。** 因为契约冻结，不存在必须原子完成的批次。

## 文件结构

```text
Assets/Scrips/
├── Hit/                                  # 新建：顶层域，与 Targeting / Weapons 同级
│   ├── HitContract.cs                    # 从 Characters/Combat/ 搬来，内容不变
│   └── HitContract.cs.meta               # guid 3fb7d592… 随文件搬
├── Characters/
│   ├── Combat/                           # Task 2/3/5 逐步清空后删除整条目录
│   ├── Enemy/
│   │   ├── EnemyHitReceiver.cs           # Task 4 改：去继承，删特效字段与 base 调用
│   │   ├── EnemyStats.cs                 # 不动
│   │   ├── Enemy.cs                      # 不动
│   │   └── Data/ScriptableObject/EnemySO.cs   # 不动
│   └── Player/                           # 整棵子树不动
│       └── AttackSystem/
│           ├── CombatExecutor.cs         # 不动
│           ├── CombatEffectSpawner.cs    # Task 2 从 Characters/Combat/ 移回
│           └── CombatEffectSpawner.cs.meta
└── Weapons/Firearms/Projectile.cs        # Task 6 改：无条件播 ImpactEffect

Assets/ScriptableObjects/Characters/Player/CombatSO/
├── EasyHitFXConfig.asset                 # Task 5 删
├── MidHitFXConfig.asset                  # Task 5 删
└── HardHitFXConfig.asset                 # Task 5 删
```

| 文件 | 唯一职责 |
|---|---|
| `Hit/HitContract.cs` | 声明「一次命中包含哪些事实」与「受击方如何接收」。不含任何表现、不引用任何实体类型。 |
| `Enemy/EnemyHitReceiver.cs` | 敌人被命中的唯一入口。当前只转伤害，将来受击动画/硬直/击退也落这里。 |
| `Enemy/EnemyStats.cs` | 生命值的唯一写入者。不认识命中契约，也不认识索敌。 |
| `Enemy/Enemy.cs` | 组合根：注入 `EnemyStats` 给受击组件，桥接 `Died → Targetable`。 |
| `Weapons/Firearms/Projectile.cs` | 弹道、扫掠判定、命中点特效、向 `IHitReceiver` 报事实。 |
| `Player/AttackSystem/CombatEffectSpawner.cs` | 旧栈攻击特效的实例化工具。本计划只搬位置，不改内容。 |

---
## Task 1: `HitContract` 迁到顶层 `Assets/Scrips/Hit/`

纯文件搬迁，**内容一字不改**。`HitContract.cs` 的 guid `3fb7d592…` 不被任何场景或预制体引用（只被自身 `.meta` 提到），搬迁对序列化零影响。

**Files:**
- Move: `Assets/Scrips/Characters/Combat/HitContract.cs` → `Assets/Scrips/Hit/HitContract.cs`
- Move: `Assets/Scrips/Characters/Combat/HitContract.cs.meta` → `Assets/Scrips/Hit/HitContract.cs.meta`
- Modify: `Assets/Tests/Editor/CombatArchitectureTests.cs:87`

- [x] **Step 1: 建目录并移动（连同 `.meta`）**

```bash
mkdir -p Assets/Scrips/Hit
git mv Assets/Scrips/Characters/Combat/HitContract.cs Assets/Scrips/Hit/HitContract.cs
git mv Assets/Scrips/Characters/Combat/HitContract.cs.meta Assets/Scrips/Hit/HitContract.cs.meta
```

> 必须用 `git mv` 且两件一起搬，`.meta` 丢了 guid 就变。

- [x] **Step 2: 确认无命名空间、无需改 `using`**

```bash
grep -c "^namespace" Assets/Scrips/Hit/HitContract.cs
grep -c "^namespace" Assets/Scrips/Characters/Player/AttackSystem/CombatExecutor.cs
```

期望：两行都是 `0`。全工程 0 个命名空间声明，移动不需要改任何 `using`，`CombatExecutor.cs` 一行不动。

- [x] **Step 3: 更新测试里硬编码的路径**

`CombatArchitectureTests.cs` 第 87 行，`sharedCombatPaths` 数组第一项：

```csharp
            "Assets/Scrips/Hit/HitContract.cs",
```

- [x] **Step 4: 编译并跑测试**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
dotnet build Assembly-CSharp-Editor.csproj --no-restore
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter CombatArchitectureTests -logFile -
```

期望：两个程序集 `0 Error(s)`；`CombatArchitectureTests` 全绿（此时还没有任何文件被删除，所有断言都还成立）。

- [x] **Step 5: 提交**
> 已提交：3111f86

```bash
git add Assets/Scrips/Hit Assets/Scrips/Characters/Combat/HitContract.cs \
        Assets/Scrips/Characters/Combat/HitContract.cs.meta \
        Assets/Tests/Editor/CombatArchitectureTests.cs
git commit -m "受击：命中契约迁到顶层 Hit 域，脱离遗留栈目录"
```

---

## Task 2: `CombatEffectSpawner` 归位到 `Player/AttackSystem/`

git 历史显示它本来就是从 `Player/AttackSystem/Effect/` 搬出来的（提交 `89f32f6`，R100）。删掉 `HitReceiverBase` 之前先把它移回唯一消费者的旁边，`CombatExecutor.cs` 不动。

**Files:**
- Move: `Assets/Scrips/Characters/Combat/CombatEffectSpawner.cs` → `Assets/Scrips/Characters/Player/AttackSystem/CombatEffectSpawner.cs`
- Move: `Assets/Scrips/Characters/Combat/CombatEffectSpawner.cs.meta` → `Assets/Scrips/Characters/Player/AttackSystem/CombatEffectSpawner.cs.meta`

- [x] **Step 1: 移动（连同 `.meta`）**

```bash
git mv Assets/Scrips/Characters/Combat/CombatEffectSpawner.cs \
       Assets/Scrips/Characters/Player/AttackSystem/CombatEffectSpawner.cs
git mv Assets/Scrips/Characters/Combat/CombatEffectSpawner.cs.meta \
       Assets/Scrips/Characters/Player/AttackSystem/CombatEffectSpawner.cs.meta
```

- [x] **Step 2: 确认 `CombatExecutor` 无需改动**

```bash
grep -n "ICombatEffectSpawner\|new CombatEffectSpawner" Assets/Scrips/Characters/Player/AttackSystem/CombatExecutor.cs
```

期望输出三行（第 8、18、22 行）。它们靠全局命名空间解析，文件换位置不影响，**`CombatExecutor.cs` 一个字都不用改**。

- [x] **Step 3: 编译并跑测试**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
dotnet build Assembly-CSharp-Editor.csproj --no-restore
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter CombatArchitectureTests -logFile -
```

期望：两个程序集 `0 Error(s)`；测试全绿（`SharedCombatTypesStayOutsidePlayerAttackSystem` 里 `CombatEffectSpawner.cs` 仍列在「必须存在」表中，但路径需要改——见下）。

- [x] **Step 4: 更新测试里的路径**

`CombatArchitectureTests.cs` 第 88 行，`sharedCombatPaths` 数组中：

```csharp
            "Assets/Scrips/Characters/Player/AttackSystem/CombatEffectSpawner.cs",
```

> 注意：`removedNestedCombatPaths` 里已经有一条 `Assets/Scrips/Characters/Player/AttackSystem/Effect/CombatEffectSpawner.cs`（带 `Effect/` 子目录），那是另一条历史路径，保留不动。

- [x] **Step 5: 再跑一次测试**

```powershell
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter CombatArchitectureTests -logFile -
```

期望：全绿。

- [x] **Step 6: 提交**
> 已提交：9be6e1a

```bash
git add Assets/Scrips/Characters/Combat/CombatEffectSpawner.cs \
        Assets/Scrips/Characters/Combat/CombatEffectSpawner.cs.meta \
        Assets/Scrips/Characters/Player/AttackSystem/CombatEffectSpawner.cs \
        Assets/Scrips/Characters/Player/AttackSystem/CombatEffectSpawner.cs.meta \
        Assets/Tests/Editor/CombatArchitectureTests.cs
git commit -m "受击：特效播放器归位到唯一消费者所在目录"
```

---
## Task 3: 删除 `HitFXConfig` 与三份占位资产

`HitFXConfig` 的唯一使用者是 `HitReceiverBase.HitFXList`，而三份 `.asset` 的唯一使用者是那 4 处场景引用。先删资产、再删脚本，顺序反过来会让 `.asset` 短暂指向不存在的类。

**Files:**
- Delete: `Assets/ScriptableObjects/Characters/Player/CombatSO/EasyHitFXConfig.asset`（+ `.meta`）
- Delete: `Assets/ScriptableObjects/Characters/Player/CombatSO/MidHitFXConfig.asset`（+ `.meta`）
- Delete: `Assets/ScriptableObjects/Characters/Player/CombatSO/HardHitFXConfig.asset`（+ `.meta`）
- Delete: `Assets/Scrips/Characters/Combat/HitFXConfig.cs`（+ `.meta`）
- Modify: `Assets/Scrips/Characters/Combat/HitReceiverBase.cs:7, 29-63`

- [x] **Step 1: 先让 `HitReceiverBase` 不再依赖 `HitFXConfig`**

`HitFXConfig.cs` 不能先删——`HitReceiverBase.cs:7` 声明了 `HitFXConfig[] HitFXList`。先把 `HitReceiverBase` 的特效部分整体去掉。

`HitReceiverBase.cs` 全文替换为：

```csharp
using UnityEngine;

// 通用受击表现的默认实现，不是 Enemy 基类，也不处理生命、死亡或 AI。
public class HitReceiverBase : MonoBehaviour, IHitReceiver
{
    public virtual void ReceiveHit(HitContext context)
    {
        Vector3 targetForward = -context.SourceForward;
        targetForward.y = 0f;
        if (targetForward.sqrMagnitude > Mathf.Epsilon)
        {
            transform.forward = targetForward.normalized;
        }
    }
}
```

> 这一步只删特效，保留转身。原因：本任务只处理「特效资产」，转身在 Task 4 随 `EnemyHitReceiver` 一起断。**`EnemyHitReceiver` 此刻仍在调 `base.ReceiveHit`，行为不变。**

- [x] **Step 2: 编译确认 `HitFXConfig` 已无人引用**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

期望：`0 Error(s)`。

```bash
grep -rn "HitFXConfig" Assets/Scrips
```

期望：只剩 `Assets/Scrips/Characters/Combat/HitFXConfig.cs` 自己。

- [x] **Step 3: 删资产与脚本**

```bash
git rm Assets/ScriptableObjects/Characters/Player/CombatSO/EasyHitFXConfig.asset \
       Assets/ScriptableObjects/Characters/Player/CombatSO/EasyHitFXConfig.asset.meta \
       Assets/ScriptableObjects/Characters/Player/CombatSO/MidHitFXConfig.asset \
       Assets/ScriptableObjects/Characters/Player/CombatSO/MidHitFXConfig.asset.meta \
       Assets/ScriptableObjects/Characters/Player/CombatSO/HardHitFXConfig.asset \
       Assets/ScriptableObjects/Characters/Player/CombatSO/HardHitFXConfig.asset.meta

git rm Assets/Scrips/Characters/Combat/HitFXConfig.cs \
       Assets/Scrips/Characters/Combat/HitFXConfig.cs.meta
```

- [x] **Step 4: 编译并跑测试**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
dotnet build Assembly-CSharp-Editor.csproj --no-restore
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter CombatArchitectureTests -logFile -
```

期望：两个程序集 `0 Error(s)`；测试需要小改——`HitReceiverBaseUsesHitContextContract` 第 44 行断言 `HitFXPosition` 是 `Transform`，而该字段已随本任务删除。

- [x] **Step 5: 改测试**

`HitReceiverBaseUsesHitContextContract`（第 32-45 行）删掉这两行：

```csharp
        Assert.That(typeof(HitReceiverBase).GetProperty("FXPositionList"), Is.Null);
        Assert.That(typeof(HitReceiverBase).GetProperty("HitFXPosition").PropertyType, Is.EqualTo(typeof(Transform)));
```

替换为一行：

```csharp
        Assert.That(typeof(HitReceiverBase).GetProperty("HitFXList"), Is.Null);
```

> 注意此时 `HitReceiverBase` 仍存在（Task 4 才删），所以这个方法名暂时不改。

- [x] **Step 6: 再跑测试**

```powershell
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter CombatArchitectureTests -logFile -
```

期望：全绿。

- [x] **Step 7: 提交**
> 已提交：fb571dc

```bash
git add -A Assets/ScriptableObjects/Characters/Player/CombatSO \
            Assets/Scrips/Characters/Combat \
            Assets/Tests/Editor/CombatArchitectureTests.cs
git commit -m "受击：删除三档占位特效资产与其配置类"
```

---
## Task 4: `EnemyHitReceiver` 去继承，切断特效与转身

这是行为变化的落点：去掉 `base.ReceiveHit` 调用后，敌人既不再播 `HitFXList`（已在 Task 3 删空），也不再被强制转身。

**Files:**
- Modify: `Assets/Scrips/Characters/Enemy/EnemyHitReceiver.cs`
- Test: `Assets/Tests/Editor/CombatArchitectureTests.cs:177-203`

- [x] **Step 1: 先改测试，加一条「不再转身」的断言**

在 `EnemyHitReceiverConvertsHitContextDamageToStats` 之后新增一个测试：

```csharp
    [Test]
    public void EnemyHitReceiverDoesNotRotateOnHit()
    {
        GameObject enemyObject = new GameObject();
        enemyObject.transform.rotation = Quaternion.identity;
        EnemyStats stats = enemyObject.AddComponent<EnemyStats>();
        EnemyHitReceiver hitReceiver = enemyObject.AddComponent<EnemyHitReceiver>();

        stats.Initialize(3f);
        hitReceiver.Initialize(stats);

        // 从正前方打来的命中：若受击方仍按旧基类转身，forward 会翻成 -Z。
        hitReceiver.ReceiveHit(new HitContext(
            Vector3.zero, Vector3.forward, AttackForce.Medium, 1f));

        Assert.That(enemyObject.transform.forward, Is.EqualTo(Vector3.forward));

        Object.DestroyImmediate(enemyObject);
    }
```

- [x] **Step 2: 跑测试确认是红的**

```powershell
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter CombatArchitectureTests -logFile -
```

期望：`EnemyHitReceiverDoesNotRotateOnHit` FAIL——当前 `base.ReceiveHit` 会把 `forward` 写成 `-Vector3.forward`。

- [x] **Step 3: 改 `EnemyHitReceiver`**

全文替换为：

```csharp
using UnityEngine;

// 敌人被命中的唯一入口：把命中事实转换成属性变化。
// 将来的受击动画、硬直、击退都落在这里，不进 EnemyStats。
public class EnemyHitReceiver : MonoBehaviour, IHitReceiver
{
    private EnemyStats stats;

    public void Initialize(EnemyStats enemyStats)
    {
        // 依赖由 Enemy 组合根注入，受击组件不依赖 EnemySO 或攻击执行器。
        stats = enemyStats;
    }

    public void ReceiveHit(HitContext context)
    {
        if (stats.IsDead)
        {
            return;
        }

        stats.TakeDamage(context.Damage);
    }
}
```

> 相对原版删掉三样：`: HitReceiverBase` 继承、`HitFXList` / `HitFXPosition` 字段（已在 Task 3 删）、`base.ReceiveHit(context)` 调用。`Enemy.cs:18` 的 `HitReceiver.Initialize(Stats)` 不用改。

- [x] **Step 4: 跑测试确认转绿**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter CombatArchitectureTests -logFile -
```

期望：`0 Error(s)`；新测试通过。但 `HitReceiverBaseUsesHitContextContract`（第 196 行断言 `HitReceiverBase.IsAssignableFrom(EnemyHitReceiver)`）现在会红——下个 Task 处理。

- [x] **Step 5: 提交**

```bash
git add Assets/Scrips/Characters/Enemy/EnemyHitReceiver.cs \
        Assets/Tests/Editor/CombatArchitectureTests.cs
git commit -m "受击：敌人受击组件脱离通用基类，命中不再强制转身"
```

---

## Task 5: 删除 `HitReceiverBase` 与 `Characters/Combat/` 目录

此时 `HitReceiverBase` 已无子类（Task 4 断开），可以删除。删完 `Characters/Combat/` 目录彻底消失。

**Files:**
- Delete: `Assets/Scrips/Characters/Combat/HitReceiverBase.cs`（+ `.meta`）
- Delete: `Assets/Scrips/Characters/Combat/` 目录（+ `.meta`）
- Test: `Assets/Tests/Editor/CombatArchitectureTests.cs:32-45, 82-118, 196, 301-331`

- [x] **Step 1: 确认无引用**

```bash
grep -rn "HitReceiverBase" Assets/Scrips
```

期望：只有 `Assets/Scrips/Characters/Combat/HitReceiverBase.cs` 自己。

- [x] **Step 2: 改测试**

`HitReceiverBaseUsesHitContextContract`（第 32-45 行）整条替换为：

```csharp
    [Test]
    public void EnemyHitReceiverUsesHitContextContract()
    {
        Assert.That(typeof(IHitReceiver).IsAssignableFrom(typeof(EnemyHitReceiver)), Is.True);

        MethodInfo receiveHit = typeof(EnemyHitReceiver).GetMethod(nameof(IHitReceiver.ReceiveHit));
        Assert.That(receiveHit, Is.Not.Null);
        Assert.That(receiveHit.GetParameters(), Has.Length.EqualTo(1));
        Assert.That(receiveHit.GetParameters()[0].ParameterType, Is.EqualTo(typeof(HitContext)));
        Assert.That(typeof(EnemyHitReceiver).GetProperty("HitFXList"), Is.Null);
        Assert.That(typeof(EnemyHitReceiver).GetProperty("HitFXPosition"), Is.Null);
        Assert.That(typeof(PlayerAttackData).GetProperty("HitFXList"), Is.Null);
        Assert.That(typeof(PlayerAttackData).GetProperty("HitFXPosition"), Is.Null);
    }
```

`EnemyHitReceiverConvertsHitContextDamageToStats` 第 196 行删掉：

```csharp
        Assert.That(typeof(HitReceiverBase).IsAssignableFrom(typeof(EnemyHitReceiver)), Is.True);
```

`SharedCombatTypesStayOutsidePlayerAttackSystem`（第 82-118 行）两个数组替换为：

```csharp
        string[] sharedCombatPaths =
        {
            "Assets/Scrips/Hit/HitContract.cs",
            "Assets/Scrips/Characters/Player/AttackSystem/CombatEffectSpawner.cs"
        };
        string[] removedNestedCombatPaths =
        {
            "Assets/Scrips/Characters/Combat/HitContract.cs",
            "Assets/Scrips/Characters/Combat/CombatEffectSpawner.cs",
            "Assets/Scrips/Characters/Combat/HitFXConfig.cs",
            "Assets/Scrips/Characters/Combat/HitReceiverBase.cs",
            "Assets/Scrips/Characters/Combat/Contracts/IHitReceiver.cs",
            "Assets/Scrips/Characters/Combat/Contracts/HitContext.cs",
            "Assets/Scrips/Characters/Combat/Contracts/AttackForce.cs",
            "Assets/Scrips/Characters/Combat/Effects/CombatEffectSpawner.cs",
            "Assets/Scrips/Characters/Combat/Effects/HitFXConfig.cs",
            "Assets/Scrips/Characters/Combat/Receivers/CombatReceiverBase.cs",
            "Assets/Scrips/Characters/Combat/CombatReceiverBase.cs",
            "Assets/Scrips/Characters/Player/AttackSystem/IHitReceiver.cs",
            "Assets/Scrips/Characters/Player/AttackSystem/HitContext.cs",
            "Assets/Scrips/Characters/Player/AttackSystem/CombatControllerBase.cs",
            "Assets/Scrips/Characters/Player/AttackSystem/Effect/CombatEffectSpawner.cs",
            "Assets/Scrips/Characters/Player/AttackSystem/Effect/HitFXConfig.cs"
        };
```

方法体不变（遍历 `sharedCombatPaths` 断言存在、遍历 `removedNestedCombatPaths` 断言不存在）。

`SampleSceneUsesEnemyComposition`（第 301-331 行）删掉这两段与对应断言：

```csharp
        string baseReceiverMeta = File.ReadAllText(ProjectPath(
            "Assets/Scrips/Characters/Combat/HitReceiverBase.cs.meta"));

        Match baseReceiverGuid = Regex.Match(baseReceiverMeta, @"(?m)^guid:\s*(\w+)\s*$");
        Assert.That(baseReceiverGuid.Success, Is.True);
        Assert.That(scene, Does.Not.Contain($"guid: {baseReceiverGuid.Groups[1].Value}"));
```

- [x] **Step 3: 删文件与目录**

```bash
git rm Assets/Scrips/Characters/Combat/HitReceiverBase.cs \
       Assets/Scrips/Characters/Combat/HitReceiverBase.cs.meta \
       Assets/Scrips/Characters/Combat.meta

ls -1 Assets/Scrips/Characters/
```

期望 `ls` 输出：`Enemy`、`Enemy.meta`、`MechaPlayer`、`MechaPlayer.meta`、`Player`、`Player.meta`——**不含 `Combat`**。若目录还在（空目录），`rmdir Assets/Scrips/Characters/Combat`。

- [x] **Step 4: 编译并跑三组测试**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
dotnet build Assembly-CSharp-Editor.csproj --no-restore
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter CombatArchitectureTests -logFile -
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter ProjectileTests -logFile -
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter MechaArchitectureTests -logFile -
```

期望：两个程序集 `0 Error(s)`；三组测试全绿。

- [x] **Step 5: 提交**

```bash
git add -A Assets/Scrips/Characters/Combat \
            Assets/Tests/Editor/CombatArchitectureTests.cs
git commit -m "受击：删除通用受击基类，Combat 目录退场"
```

---
## Task 6: `Projectile.ResolveHit` 改为无条件播弹着特效

这是「不同子弹不同表现」在打敌人时生效的一步。原来是 `else if`：打敌人只调接口、打环境才播特效。改成两件事都做——位置不同（`hit.point` vs 敌人锚点），含义不同，不冲突。

**Files:**
- Modify: `Assets/Scrips/Weapons/Firearms/Projectile.cs:109-124`

- [x] **Step 1: 替换 `ResolveHit`**

现状：

```csharp
    private void ResolveHit(RaycastHit hit)
    {
        // 打敌人：敌人自己决定扣血与受击表现，弹着特效交给它；打场景：只有弹着痕迹。
        IHitReceiver receiver = hit.collider.GetComponentInParent<IHitReceiver>();
        if (receiver != null)
        {
            receiver.ReceiveHit(new HitContext(hit.point, direction, Force, Damage));
        }
        else if (ImpactEffect != null)
        {
            GameObject instance = Instantiate(ImpactEffect, hit.point, Quaternion.LookRotation(hit.normal));
            Destroy(instance, ImpactLifetime);
        }

        Destroy(gameObject);
    }
```

替换为：

```csharp
    private void ResolveHit(RaycastHit hit)
    {
        // 命中点特效归弹药：打敌人和打环境都播，位置与朝向都取命中事实。
        if (ImpactEffect != null)
        {
            GameObject instance = Instantiate(ImpactEffect, hit.point, Quaternion.LookRotation(hit.normal));
            Destroy(instance, ImpactLifetime);
        }

        IHitReceiver receiver = hit.collider.GetComponentInParent<IHitReceiver>();
        if (receiver != null)
        {
            receiver.ReceiveHit(new HitContext(hit.point, direction, Force, Damage));
        }

        Destroy(gameObject);
    }
```

> `HitContext` 的四个参数**照原顺序传**，一个字不改：`hit.point` 落到 `SourcePosition`（它本来就是这个意思，见设计文档「`SourcePosition` 已经是命中点」），`direction` 落到 `SourceForward`，`Force` 与 `Damage` 不变。

- [x] **Step 2: 编译并跑测试**

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
dotnet build Assembly-CSharp-Editor.csproj --no-restore
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter ProjectileTests -logFile -
```

期望：两个程序集 `0 Error(s)`；`ProjectileTests` 3/3（`TryFindHit` 未改动）。

- [x] **Step 3: 提交**

```bash
git add Assets/Scrips/Weapons/Firearms/Projectile.cs
git commit -m "子弹：命中点特效对所有命中目标统一播放"
```

---

## Task 7: 场景清理与 Play 验收

Task 3 删掉了 `HitFXList` / `HitFXPosition` 字段，Unity 会在下次保存场景时自动丢弃那 4 段序列化。本任务确认这一点并实机验证整条链路。

**Files:**
- Modify: `Assets/Scenes/MechaSandbox.unity`（由 Unity 保存，不手改）
- Modify: `Assets/Scenes/SampleScene.unity`（同上）

- [x] **Step 1: 让 Unity 重写场景**

用 MCP 触发一次资源刷新，然后对两个场景各执行一次「打开 → 保存」。

- [x] **Step 2: 校验失效字段已消失**

```bash
grep -c "HitFXList\|HitFXPosition" Assets/Scenes/MechaSandbox.unity Assets/Scenes/SampleScene.unity
```

期望：两个文件都报 `0`。若仍有残留，说明场景没被 Unity 保存，回 Step 1。

- [x] **Step 3: 校验 `EnemyHitReceiver` 引用仍完好**

```bash
grep -c "d8bcb8030bc7495d9c3f8e0a1c8ebc55" Assets/Scenes/MechaSandbox.unity Assets/Scenes/SampleScene.unity
```

期望：`MechaSandbox.unity:3`、`SampleScene.unity:1`。guid 没变，四处组件引用必须仍在。

- [x] **Step 4: 进 Play 打一发敌人**

打开 `MechaSandbox`，对 `Enemy` 开火，逐项确认：

| 检查项 | 期望 |
|---|---|
| Console | 出现 `Enemy 受到 10 点伤害，当前生命：…` |
| 命中点 | 出现 Hovl 蓝色弹着特效，贴在敌人表面 |
| 占位特效 | **不出现**星星 / 跳跃 / 爱心 |
| 敌人朝向 | **不因命中而转身** |
| 弹丸 | 命中后立刻消失 |

- [x] **Step 5: 打墙验证环境路径**

对地面或 `Cube` 开火。期望：弹着特效出现，Console **无**伤害日志。

- [x] **Step 6: 连打验证泄漏**

连续开火 20 次，然后 Hierarchy 搜索 `Hit blue projectile`。

期望：实例数为 `0`。若残留 20 个以上，说明 `ImpactLifetime` 被配成 0 或负。

- [x] **Step 7: 退出 Play 并回读**

必须 stop，并在同一次运行里确认 `is_playing == false`。未确认则本轮验收结论无效。

- [x] **Step 8: 提交场景**

```bash
git add Assets/Scenes/MechaSandbox.unity Assets/Scenes/SampleScene.unity
git commit -m "场景：清理失效的受击特效序列化字段"
```

---

## Task 8: 更新 `AGENTS.md`

**Files:**
- Modify: `AGENTS.md:44-45`、`AGENTS.md:451`、`AGENTS.md:476`

- [x] **Step 1: 改模块边界段**

第 44-45 行现在是：

```markdown
- `Characters/Combat/`, `Targeting/`, `Weapons/`, `Characters/Enemy/` — combat,
  targeting and enemies. Currently wired to the legacy stack only.
```

改为：

```markdown
- `Hit/`, `Targeting/`, `Weapons/`, `Characters/Enemy/` — hit contract, targeting,
  projectiles and enemies. `Hit/` and `Targeting/` are domain directories at the
  same tier as `Weapons/`: contracts between an attacker and a solver, not owned
  by any character stack. `CombatExecutor` still lives under
  `Characters/Player/AttackSystem/` and is constructed by the legacy state machine,
  which is frozen — do not modify `Characters/Player/`.
```

- [x] **Step 2: 改命名先例的路径**

第 451 行 `HitContext` 后面括号里的 `Characters/Combat/HitContract.cs` 改为 `Hit/HitContract.cs`。

- [x] **Step 3: 改目录树**

删掉第 476 行：

```text
|   |   |-- Combat/                     # HitContract, HitReceiverBase, spawner
```

在 `|   |-- Characters/` 之前插入（缩进与 `StateMachine/`、`UI/` 一致）：

```text
|   |-- Hit/                            # HitContract (HitContext + IHitReceiver)
```

并把 `|   |       |-- AttackSystem/           # CombatExecutor` 那行的注释改为 `# CombatExecutor, CombatEffectSpawner`。

- [x] **Step 4: 校验目录树与磁盘一致**

```bash
ls -1 Assets/Scrips/
ls -1 Assets/Scrips/Characters/
ls -1 Assets/Scrips/Characters/Player/AttackSystem/
```

期望：第一层含 `Hit` 不含 `Combat`；第二层不含 `Combat`；第三层含 `CombatExecutor.cs` 与 `CombatEffectSpawner.cs`。

- [x] **Step 5: 提交**

```bash
git add AGENTS.md
git commit -m "文档：命中契约迁到 Hit 域，同步模块边界与目录树"
```

> 已提交：78d0a09（与《子弹系统》计划 Task 9-11 同笔；实际信息「文档：补齐武器与弹丸边界，子弹计划 Task 9-11 与受击计划 Task 8 收官」）

---

## 自检记录

**Spec coverage**

| 设计文档要求 | 落在 |
|---|---|
| 命中点特效由弹药决定，打敌人与打环境一致 | Task 6 |
| 受击方不配置命中特效 | Task 3 + Task 4 |
| 删除「玩家和敌人都受击」的通用化 | Task 5 |
| 命中不再强制敌人转身 | Task 4 Step 1-4（先写失败测试） |
| `HitContract` 迁到顶层 `Hit/` | Task 1 |
| `CombatEffectSpawner` 归位 | Task 2 |
| 旧栈零改动 | 全部 Task 均不触碰 `Characters/Player/`（Task 2 只是把文件放进该目录，`CombatExecutor.cs` 不改） |
| 场景零手改 | Task 7 Step 1-3 |
| 遗留项登记 | 设计文档「遗留」表，本计划不处理 |

**Placeholder scan**：无 TBD / TODO / 「类似 Task N」；每个代码步骤都给了完整内容；每个命令都给了期望输出。`<UnityEditorPath>` 是环境相关路径，与项目既有文档口径一致。

**Type consistency**：`HitContext(Vector3, Vector3, AttackForce, float)` 全程未变，五处调用（`Projectile` 1 处、`CombatExecutor` 1 处、测试 3 处）签名一致；`EnemyHitReceiver.Initialize(EnemyStats)` 保持原签名，`Enemy.cs:18` 无需改动；`HitReceiverBase` 在 Task 3 保留、Task 5 才删，中间态可编译。

**Task 顺序的依据**

| 顺序约束 | 原因 |
|---|---|
Task 1 在 Task 5 前 | `HitContract` 与 `HitReceiverBase` 同目录，先搬走契约再删目录，避免一次动两件事 |
| Task 2 在 Task 5 前 | `CombatEffectSpawner` 必须移出 `Characters/Combat/` 才能删该目录 |
| Task 3 在 Task 4 前 | 先删 `HitFXConfig` 类型，`EnemyHitReceiver` 去继承时才不会留下孤立字段引用 |
| Task 4 在 Task 5 前 | `HitReceiverBase` 必须等最后一个子类断开才能删 |
| Task 6 独立 | `Projectile` 与目录结构无关，可随时做 |
| Task 7 在 Task 3 后 | 场景字段清理依赖 Task 3 删掉字段 |
| Task 8 最后 | 目录树要与最终磁盘状态一致 |