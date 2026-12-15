# KESTREL-07「凛音」新角色装配与头发物理防穿模设计

- 日期：2026-12-15
- 范围：子项目 A（角色 Prefab 装配、MagicaCloth2 头发物理、身体防穿模碰撞体、`MechaSandbox` 接入与实机验收）
- 后续独立子项目：子项目 B（16 条空战动画导入 + 状态机八向 Dash / 四向 Sprint / 四向 Brake 改造）

## 1. 背景与现状

- 模型资产 `Assets/Model/Characters/Player/KESTREL-07_Rinne/KESTREL-07_Rinne.vrm` 已导入工程（94,065 面，85 节点，身高 `1.448 m`，与现有 `MechaPlayer.GroundingData.defaultHeight = 1.474 m` 基本一致，1:1 原比例接入即可）。
- 模型包含 3 个网格：
  - `head_00001`（`Material_hair`，15,880 顶，`y = 0.916..1.448 m`），绑定 8 条发骨链（全部挂在 `head` 下）。
  - `head_00002.001`（`Material_head`，13,532 顶）。
  - `body_00001.001`（`Material_lower_body` + `Material_upper_body`，共 34,029 顶）为 Tripo 生成的单壳合并网格，无独立衣摆子网格和衣摆骨骼。
- `KESTREL-07_Rinne.vrm` 内置 8 条 VRM 1.0 SpringBone 发骨链，但 `colliderGroups` 全空，直接运行会导致头发穿模；工程内已安装 **MagicaCloth2**（`Assets/MagicaCloth2`）和 **UniVRM 1.0**（`v0.131.4`）。
- 现有玩家角色按 `Assets/Prefabs/Characters/Players/<Name>.prefab` 管理模型 Prefab（含 `WeaponSocket` + `MagicaCloth2` + 身体碰撞体），在 `Assets/Scenes/MechaSandbox.unity` 中作为 `MechaPlayer` 的模型子物体挂载。

## 2. 设计决策

1. **物理栈统一用 MagicaCloth2**：停用 `Vrm10Instance` 上的 VRM 原生 SpringBone，全部头发物理由 MagicaCloth2 Bone Cloth 接管，避免双求解器抢写同一批发骨。
2. **衣服物理范围**：本期不做单壳封闭身体的 Mesh Cloth（避免贴身外壳产生凹陷与拉扯），专注头发 Bone Cloth 与完整身体防穿模碰撞体。
3. **角色装配方式**：新建模型 Prefab `Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab`，并将 `MechaSandbox.unity` 中 `MechaPlayer` 的模型子物体从 `洁塔薇_泛用式_破晓` 替换为 `KESTREL-07_Rinne.prefab`（保留原 `洁塔薇_泛用式_破晓.prefab` 不动，随时可换回）。

## 3. Prefab 结构设计

目标路径：`Assets/Prefabs/Characters/Players/KESTREL-07_Rinne.prefab`

### 3.1 根节点与 VRM 组件处理
- 基于 `KESTREL-07_Rinne.vrm` 创建 Prefab，缩放保持 `(1, 1, 1)`，保留有效 Humanoid `Avatar` 与 `Animator`（供 `AnimancerComponent`、`MechaFiringAim` 与 `Targetable.SetLockPoint(Chest)` 消费）。
- 在 Prefab 上关闭/清空 `Vrm10Instance` 的 SpringBone 更新（确保运行时 `Vrm10RuntimeSpringBone` 不再驱动 `hair_*` 骨骼）。

### 3.2 武器挂点（`WeaponSocket`）
- 在 `hand.R`（右手骨）下创建唯一空节点 `WeaponSocket`（满足 `MechaWeaponMount` 唯一名称契约，无重名节点）。
- 以 `Assets/Prefabs/Weapons/Firearm/Firearm_Test.prefab` 为参照，在 Unity 视口中校准 `WeaponSocket` 的局部位置与旋转，确保握持姿态与枪口朝向正常。

### 3.3 头发物理分组（3 组 MagicaCloth2 Bone Cloth）

在 Prefab 根节点下建立 3 个子节点，分别挂载 `MagicaCloth`（`ClothType = BoneCloth`），与工程内 `Cian.prefab` 命名与分组约定对齐：

| 节点名 | Root Bones | 骨骼节数 | 物理风格与调参目标 |
|---|---|---|---|
| `MagicaCloth (BackHair)` | `hair_back_l_1`, `hair_back_c_1`, `hair_back_r_1` | 各 4 节 | 较柔顺、有拖尾感；发梢半径略大以贴合上背/中背碰撞体 |
| `MagicaCloth (SideHair)` | `hair_side_l_1`, `hair_side_r_1` | 各 3 节 | 中等刚度；控制侧摆幅度，防止穿过脸颊、颈部和肩膀 |
| `MagicaCloth (BangsAndAhoge)` | `hair_bangs_l_1`, `hair_bangs_r_1`, `hair_ahoge_1` | 各 3 节 | 高刚度 + 严格角度限位；保证 30 m/s 高速 Dash 时不穿入额头和眼睛 |

### 3.4 身体防穿模碰撞体（7–8 个，三组共用）

在凛音骨架对应骨骼下挂载 MagicaCloth2 碰撞体，并全部登记到上述 3 个 `MagicaCloth` 的 `ColliderCollision.colliderList`：

| 挂载骨骼 | 碰撞体类型 | 防穿模职责 |
|---|---|---|
| `head` | `MagicaSphereCollider` | 包覆头部与脸部，阻止刘海、侧发和后发根部穿头 |
| `neck` | `MagicaCapsuleCollider` | 包覆颈部，阻止侧发和后发根部穿颈 |
| `upperChest` | `MagicaCapsuleCollider` | 包覆上胸与上背，承接长后发主干 |
| `chest` | `MagicaCapsuleCollider` | 包覆中胸与中背，承接下摆至 `y = 0.916 m` 的后发发梢 |
| `shoulder.L` / `shoulder.R` | 各 1 个 `MagicaCapsuleCollider` | 阻止侧发与左右后发穿肩 |
| `upperArm.L` / `upperArm.R` | 各 1 个 `MagicaCapsuleCollider` | 阻止抬臂开火/冲刺时大臂穿发（PlayMode 视实际穿模情况微调半径与长度） |

### 3.5 高速运动稳定性约束（针对 30 m/s Dash）
- 限制世界空间惯性传递（`Inertia.worldInertia` 适度下调并设置速度上限 / `teleportMode`），避免 30 m/s 瞬间加速或急停把发骨惯性拉穿身体碰撞体。
- 为 3 组头发配置 `AngleLimit` 与根小梢大的 `Radius` 曲线，保证后仰/前倾大角度动作下发束沿碰撞体表面滑移而非穿入。

## 4. `MechaSandbox.unity` 接入

- 在 `MechaPlayer` 下用 `KESTREL-07_Rinne.prefab` 替换现有模型子物体 `洁塔薇_泛用式_破晓`（原 Prefab 资产保留不动）。
- 重新绑定 `MechaPlayer` 上 `AnimancerComponent.Animator` 指向凛音的 `Animator`。
- 在 Unity 视口中检查并按需微调：
  - `MissileSocket_L` / `MissileSocket_R` 贴肩位置（避免与凛音肩膀/后发穿模）；
  - `CameraLookAt` 高度与视线构图；
  - `MechaFiringAim` 运行时生成的 `UpperBodyAim`（Spine + 左臂 IK 权重与方向）。

## 5. 验证与验收标准

1. **EditMode 测试**：运行工程 EditMode 测试全绿（含 `MechaArchitectureTests`，确保未引入第二速度/旋转权威或破坏架构约束）。
2. **PlayMode 实机与多角度视觉验收**（Unity MCP 截图确认，测完退出 PlayMode 并回读 `is_playing=false`）：
   - 静止、走跑、30 m/s Dash、急停、飞行悬停下头发摆动自然，无穿脸、穿颈、穿胸背、穿肩；
   - 开火时 `WeaponSocket` 持枪姿态与腰部/左臂瞄准 IK 正常；
   - 导弹发射时左右导弹仓贴肩无穿模；
   - Console 零报错、零 MagicaCloth2 / VRM 冲突警告。
