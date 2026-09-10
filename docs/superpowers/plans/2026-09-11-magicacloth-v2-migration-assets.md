# MagicaCloth v1 → v2 迁移：场景布料/碰撞体配置清单

> 本清单用于 MagicaCloth v1 → v2 迁移的 **Task 2 / Task 3 重建对照**：在 SampleScene 中按本清单重建
> v2 的布料（MagicaCloth2 BoneCloth）与碰撞体（SphereCollider / CapsuleCollider）组件，保证挂载点、
> 根骨骼、碰撞体关联与关键参数与原场景一致。
>
> 数据来源：
> - 场景 YAML：`Assets/Scenes/SampleScene.unity`（18411 行，全部组件逐块解析）
> - Unity 6000.5.3f1 编辑器实时核对（SerializedObject 读取，2026-09-11 核对）
>
> 数量核验：**MagicaBoneCloth ×4、MagicaSphereCollider ×4、MagicaCapsuleCollider ×1（共 5 碰撞体）**，
> 与预期一致，无多余/缺失实例。
>
> ⚠️ 需甄别的差异：
> 1. **SideHair 布料挂载的 GameObject 处于非激活状态**（`ACTIVE=False`），其余三个激活。
> 2. 两个名为 "Magica Sphere Collider (Right leg)" 的球碰撞体，一个挂在 **Right leg** 骨骼，
>    另一个实际挂在 **Left leg** 骨骼上（名字有误导性，重建时注意区分）。
> 3. Dress 的 `clothTarget.connection=2`（其余三个为 `0`）。

## 通用背景（玩家模型结构）

- 布料/碰撞体全部挂在玩家 prefab 实例下：**Player**（场景 GameObject &727762870，tag=Player）
  → **七实_无装甲**（FBX 根，prefab 实例 &1745118882）。
- 源模型资产：`Assets/Model/Characters/Player/七实 芒星之迹/七实_无装甲.fbx`
  （guid `f8a70080ed072c5488e9336df5319d2b`）。场景中骨骼 Transform 的
  `m_CorrespondingSourceObject` 即指向该 FBX 内部对象（下方"FBX源id"列）。
- 骨骼层级（编辑器实测）：`Armature > Hips > Spine > Chest > Neck > Head`；
  腿骨骼 `Left leg / Right leg` 直接挂在 `Hips` 下；`Belt_1_L/R` 挂在 `Chest` 下；
  `Dress_0_*` 挂在 `Spine` 下；头发骨骼（`L_Shair_*`、`R_Shair_*`、`Tail_*`、`Fhair_*`）挂在 `Head` 下。
- 所有布料的 `userBlendWeight=1`、`updateMode=0`（Normal）、`cullingMode=0`（Off）、
  `skinningMode=1`（GPU Skinning）、`teamData.mergeAvatarCollider=1`、
  `penetrationIgnoreColliderList=[]`、`sameSurfaceAngle=80`。

---

## 布料组件（MagicaBoneCloth ×4）

### 1. SideHair（⚠️ 挂载 GO 非激活）

- 挂载 GameObject：**SideHair**（GO &465113567，组件 &465113569）
- 层级路径：`Player/七实_无装甲/SideHair`（transform &465113568，父 &1745118883=FBX根；localPos(0,0,0)、rot 单位、scale(1,1,1)）
- 状态：**ACTIVE=False（未激活）**，其余参数与激活布料一致
- `clothTarget`：connection=0，sameSurfaceAngle=80

| RootList 根骨骼（场景Transform fileID） | 骨骼名 | FBX源id |
|---|---|---|
| &517054717 | L_Shair_1 | 6578126203981821127 |
| &1824019673 | R_Shair_1 | -4064222677758977693 |
| &15126505 | R_Shair_13 | -2139094735063736327 |

- ColliderList（1）：&1933838788 → **Magica Sphere Collider (Head)**
- 数据引用：clothData &1506534332（hash -853441642）、clothSelection &1142434851（hash -230602856）、meshData &1487604239（hash 600315663）、dataHash 574149953 / dataVersion 7

参数表（clothParams，startValue→endValue；弧长曲线项附带 curve/useCurveValue）：

| 字段 | 值 |
|---|---|
| algorithm | 1 |
| radius | 0.015→0.023（useEndValue 1） |
| mass | 5→1（useEndValue 1） |
| useGravity / gravity | 1 / 0→0（useEndValue 0）；gravityDirection (0,1,0) |
| useDrag / drag | 1 / 0.03→0.02（useEndValue 1） |
| useMaxVelocity / maxVelocity | 1 / 3→3 |
| maxMoveSpeed / maxRotationSpeed | 2 / 720 |
| worldMoveInfluence | 0.4→0.5（useEndValue 0） |
| worldRotationInfluence | 0.5→0.5 |
| massInfluence | 0.3 |
| depthInfluence | 0.1→1（useEndValue 1，curve 0.5，useCurveValue 1） |
| windInfluence / windRandomScale / windSynchronization | 1 / 0.7 / 0.6 |
| useDistanceDisable / disableDistance / disableFadeDistance | 0 / 20 / 5 |
| useResetTeleport / teleportDistance / teleportRotation / teleportMode / resetStabilizationTime | 0 / 0.2 / 45 / 0 / 0.1 |
| useClampDistanceRatio / min / max / velocityInfluence | 1 / 0.9 / 1.05 / 0.2 |
| useClampPositionLength / clampPositionLength / ratioXYZ / velocityInfluence | 0 / 0.03→0.2（useEndValue 1）/ 1,1,1 / 0.5 |
| useClampRotation / clampRotationAngle / clampRotationAngle2 / velocityLimit / velocityInfluence | 1 / 6→40 / 6→40 / 1 / 0.2 |
| restoreDistanceVelocityInfluence | 1 |
| structDistanceStiffness | 1→1 |
| useBendDistance / bendDistanceMaxCount / bendDistanceStiffness | 0 / 2 / 0.5→0.5 |
| useNearDistance / nearDistanceMaxCount / nearDistanceMaxDepth / nearDistanceLength / nearDistanceStiffness | 0 / 3 / 1 / 0.05→0.05 / 0.3→0.3 |
| useRestoreRotation / restoreRotation / restoreRotation2 / velocityInfluence / velocityInfluence2 | 1 / 0.11→0.03 / 0.11→0.03 / 0.2 / 0.2 |
| useSpring / springPower / springRadius / springScaleXYZ / springIntensity / springDirectionAtten / springDistanceAtten | 0 / 0.017 / 0.1 / 1,1,1 / 1 / 1→0(curve 0.234) / 1→0(curve 0.395) |
| adjustMode / adjustRotationPower | 0 / 0 |
| useTriangleBend / triangleBend / triangleBend2 | 0 / 0.03→0.03 / 0.03→0.03 |
| useTwistCorrection / twistRecoveryPower | 0 / 0.2 |
| useVolume / maxVolumeLength / volumeStretchStiffness / volumeShearStiffness | 0 / 0.1 / 0.5→0.5 / 0.5→0.5 |
| useCollision / friction / staticFriction | 1 / 0.05 / 0.03 |
| usePenetration / penetrationMode / penetrationAxis / penetrationMaxDepth | 0 / 0 / 5 / 1 |
| penetrationConnectDistance / penetrationDistance / penetrationRadius | 0.1→0.2 / 0.02→0.05 / 0.3→1 |
| useLineAvarageRotation / useFixedNonRotation | 1 / 0 |

### 2. Hair

- 挂载 GameObject：**Hair**（GO &505379478，组件 &505379480）
- 层级路径：`Player/七实_无装甲/Hair`（transform &505379479；localPos(0,0,0)、rot 单位、scale(1,1,1)）
- 状态：激活（ACTIVE=True）
- `clothTarget`：connection=0，sameSurfaceAngle=80

| RootList 根骨骼 | 骨骼名 | FBX源id |
|---|---|---|
| &510216977 | Tail_1 | -8680137678953403061 |

- ColliderList（2）：&1933838788 → **Magica Sphere Collider (Head)**；&490622871 → **Magica Sphere Collider (Chest)**
- 数据引用：clothData &1587071331（hash -853441554）、clothSelection &1516841794（hash -2132911369）、meshData &1295235846（hash 600315699）、dataHash 1384502269 / dataVersion 7

参数表（与 SideHair 相同的字段省略，只列差异项）：

| 字段 | 值 |
|---|---|
| algorithm | 1 |
| radius | 0.015→0.02（useEndValue **0**） |
| mass | 10→1（useEndValue 1，curve **-0.5**，useCurveValue 1） |
| useGravity / gravity | 1 / **-3→-9.8**（useEndValue 0） |
| useDrag / drag | 1 / 0.1→0.1（useEndValue 1，curve -1，useCurveValue 0） |
| maxMoveSpeed | 3 |
| worldMoveInfluence | **0.8**→0.5（useEndValue 0） |
| worldRotationInfluence | **0.7**→0.5 |
| clampDistanceMinRatio / MaxRatio | 0.9 / 1.05 |
| clampRotationAngle / clampRotationAngle2 | **45→33** / **10→46**（均 useEndValue 1） |
| structDistanceStiffness | **1→0.5**（useEndValue 0） |
| bendDistanceStiffness | **0.3→0.2**（useEndValue 0） |
| nearDistanceMaxCount / MaxDepth / Length / Stiffness | 2 / **0.709** / 0.2→0.05 / 0.16→0.3 |
| restoreRotation / restoreRotation2 | **0.02→0.002** / **0.03→0.01**（useEndValue 1） |
| restoreRotationVelocityInfluence / 2 | 0.2 / **0.3** |
| friction | **0.1** |
| 其余（useBendDistance=0、useNearDistance=0、useSpring=0、useTriangleBend=0、useVolume=0、usePenetration=0、penetrationMode=0、penetrationRadius 0.3→1、useCollision=1、staticFriction=0.03 等） | 与 SideHair 一致 |

### 3. Dress

- 挂载 GameObject：**Dress**（GO &1250342968，组件 &1250342970）
- 层级路径：`Player/七实_无装甲/Dress`（transform &1250342969；localPos(0,0,0)、rot 单位、scale(1,1,1)）
- 状态：激活
- `clothTarget`：**connection=2（与其余布料不同）**，sameSurfaceAngle=80

| # | RootList 根骨骼（场景Transform fileID） | 骨骼名 | FBX源id |
|---|---|---|---|
| 0 | &2134748408 | Dress_0_0 | 878707820940488631 |
| 1 | &1998763486 | Dress_0_1 | -5114985714694638001 |
| 2 | &1604803190 | Dress_0_2 | -7988828062473843875 |
| 3 | &1947833494 | Dress_0_3 | -5555717311634780437 |
| 4 | &2128583089 | Dress_0_4 | 8410412153428467671 |
| 5 | &582134557 | Dress_0_5 | 2882152677682802440 |
| 6 | &1393567554 | Dress_0_6 | 2827966459444100870 |
| 7 | &663719619 | Dress_0_7 | 481522123137561167 |
| 8 | &1109912730 | Dress_0_8 | 6582065711264356068 |
| 9 | &2087729740 | Dress_0_9 | -6540869269086617427 |
| 10 | &1703458089 | Dress_0_10 | 8889016818590779126 |
| 11 | &1631801981 | Dress_0_11 | -7083708127243680346 |
| 12 | &1099264292 | Dress_0_12 | 1296677196302853941 |
| 13 | &1084861259 | Dress_0_13 | -4853262120717268702 |
| 14 | &616227821 | Dress_0_14 | 5375684561254766693 |
| 15 | &728131425 | Dress_0_15 | 3214405113040960797 |

- ColliderList（3）：&1498280833 → **Magica Capsule Collider (Spine)**；&1144166458 → **Magica Sphere Collider (Right leg)〔挂在 Left leg 骨骼〕**；&1071253733 → **Magica Sphere Collider (Right leg)〔挂在 Right leg 骨骼〕**
- 数据引用：clothData &245299999（hash -853440565）、clothSelection &888949374（hash 124777216）、meshData &479632877（hash 1135487109）、dataHash -2079371082 / dataVersion 7

参数表（关键项）：

| 字段 | 值 |
|---|---|
| algorithm | 1 |
| radius | 0.03→0.045（useEndValue 1） |
| mass | 10→1（useEndValue 1，curve -0.5，useCurveValue 1） |
| useGravity / gravity | 1 / 0→0（useEndValue **1**） |
| useDrag / drag | 1 / 0.05→**0.001**（useEndValue 0） |
| maxMoveSpeed / maxRotationSpeed | 3 / 720 |
| worldMoveInfluence / worldRotationInfluence | 0.7→0.5 / 0.7→0.5（useEndValue 0） |
| clampDistanceMinRatio / MaxRatio | **0.7** / 1.05 |
| clampRotationAngle / clampRotationAngle2 | **44→68** / **20→68**（angle2 curve 0.32，useCurveValue 1） |
| structDistanceStiffness | **1→0.2**（useEndValue 0） |
| bendDistanceStiffness | **1→0.5**（useEndValue 0） |
| nearDistanceMaxCount / MaxDepth / Length / Stiffness | 2 / 0.9 / 0.15→0.05 / 1→0.55 |
| restoreRotation / restoreRotation2 | 0.1→0.01 / 0.04→0.01（useEndValue 1） |
| useTriangleBend / triangleBend / triangleBend2 | **1** / **0.9→0.9** / **0.5→0.9**（useEndValue 1 / 1 / 0） |
| useCollision / friction / staticFriction | 1 / 0.1 / 0.03 |
| usePenetration / penetrationMode / penetrationAxis / penetrationMaxDepth | 0 / **1** / 5 / 1 |
| penetrationConnectDistance / penetrationDistance / penetrationRadius | 0.1→0.2 / 0.02→0.05 / **1→1.5** |
| useLineAvarageRotation / useFixedNonRotation | 1 / 0 |
| 其余（depthInfluence 0.1→1 curve0.5、windInfluence 1、useClampDistanceRatio 1、useClampRotation 1、useRestoreRotation 1、useSpring 0、useTwistCorrection 0、useVolume 0 等） | 与 Belts 基本一致，见 Belts 表 |

### 4. Belts

- 挂载 GameObject：**Belts**（GO &1388279295，组件 &1388279297）
- 层级路径：`Player/七实_无装甲/Belts`（transform &1388279296；localPos(0,0,0)、rot 单位、scale(1,1,1)）
- 状态：激活
- `clothTarget`：connection=0，sameSurfaceAngle=80

| RootList 根骨骼 | 骨骼名 | FBX源id |
|---|---|---|
| &1310663062 | Belt_1_L | -164866294424821618 |
| &859711227 | Belt_1_R | 2099218552043064884 |

- ColliderList：**空（[]）**（仅 mergeAvatarCollider=1，无显式碰撞体）
- 数据引用：clothData &1504859666（hash -853441519）、clothSelection &2130441860（hash 723790176）、meshData &984969728（hash 600315711）、dataHash 242973756 / dataVersion 7

参数表（关键项，与 Dress 大部分相同）：

| 字段 | 值 |
|---|---|
| algorithm | 1 |
| radius | 0.03→0.045（useEndValue 1） |
| mass | 10→1（useEndValue 1，curve -0.5，useCurveValue 1） |
| useGravity / gravity | 1 / 0→0（useEndValue **1**） |
| useDrag / drag | 1 / **0.05→0.05**（useEndValue 0） |
| maxMoveSpeed / maxRotationSpeed | 3 / 720 |
| worldMoveInfluence / worldRotationInfluence | 0.7→0.5 / 0.7→0.5 |
| clampDistanceMinRatio / MaxRatio | 0.7 / 1.05 |
| clampRotationAngle / clampRotationAngle2 | 44→68 / 20→68（angle2 curve 0.32，useCurveValue 1） |
| structDistanceStiffness | **0.5→0.2**（useEndValue **1**；与 Dress 的 1→0.2/useEndValue0 不同） |
| bendDistanceStiffness | 0.5→0.5 |
| nearDistanceMaxCount / MaxDepth / Length / Stiffness | 2 / 0.9 / 0.15→0.05 / 1→0.55 |
| restoreRotation / restoreRotation2 | 0.1→0.01 / 0.04→0.01 |
| useTriangleBend / triangleBend / triangleBend2 | 1 / 0.9→0.9 / 0.5→0.9 |
| useCollision / friction / staticFriction | 1 / 0.1 / 0.03 |
| usePenetration / penetrationMode / penetrationRadius | 0 / 1 / 1→1.5 |
| 其余（depthInfluence、wind、clamp、spring、volume、twist 等未列项） | 与 SideHair/Hair 公共部分一致（depthInfluence 0.1→1 curve 0.5、windInfluence 1、windRandomScale 0.7、windSynchronization 0.6、useClampDistanceRatio 1、useClampRotation 1、useRestoreRotation 1、useSpring 0、useTwistCorrection 0、useVolume 0、useLineAvarageRotation 1、useFixedNonRotation 0） |

---

## 碰撞体组件 ×5

> 通用：`isGlobal=0`；碰撞体 GO 均为骨骼的子对象（localScale≈1，随骨骼缩放）。
> 组件挂载 GO 即碰撞体本身，无额外子物体。

### 1. Magica Sphere Collider (Chest)

- GO &490622869（组件 &490622871，transform &490622870）
- 层级路径：`Player/七实_无装甲/Armature/Hips/Spine/Chest/Magica Sphere Collider (Chest)`
  （父骨骼 transform &2132439837，FBX源id -1122314837758968419）
- Transform：localPos (0, 0, 0)；localRot 单位；localScale (1, 1.0000002, 1.0000002)
- 参数：isGlobal=0；center (0, 0, 0)；radius=**0.06**

### 2. Magica Sphere Collider (Head)

- GO &1933838786（组件 &1933838788，transform &1933838787）
- 层级路径：`Player/七实_无装甲/Armature/Hips/Spine/Chest/Neck/Head/Magica Sphere Collider (Head)`
  （父骨骼 transform &849796097，FBX源id 747969231759637169）
- Transform：localPos (0, 0, 0)；localRot 单位；localScale (1, 1.0000002, 1.0000002)
- 参数：isGlobal=0；center (0, **0.06**, 0)；radius=**0.06**

### 3. Magica Sphere Collider (Right leg)〔Right leg 骨骼〕

- GO &1071253731（组件 &1071253733，transform &1071253732）
- 层级路径：`Player/七实_无装甲/Armature/Hips/Right leg/Magica Sphere Collider (Right leg)`
  （父骨骼 transform &85990435，FBX源id 1317669486560826624）
- Transform：localPos (0, 0, 0)；localRot 单位；localScale (0.9997588, 0.99999976, 0.9999547)
- 参数：isGlobal=0；center (0, **0.02**, **-0.01**)；radius=**0.06256468**

### 4. Magica Sphere Collider (Right leg)〔Left leg 骨骼，⚠️ 名称与位置不符〕

- GO &1144166456（组件 &1144166458，transform &1144166457）
- 层级路径：`Player/七实_无装甲/Armature/Hips/Left leg/Magica Sphere Collider (Right leg)`
  （父骨骼 transform &984943346，FBX源id 7604284638234358688）
- Transform：localPos (**-0.010530812, -0.0023758595, -0.002081458**)；localRot (-0.000000017462298, -0.015500465, 0.015503226, 0.99975973)；localScale (0.9997592, 1, 0.99995464)
- 参数：isGlobal=0；center (0, 0.02, -0.01)；radius=**0.06256468**

### 5. Magica Capsule Collider (Spine)

- GO &1498280831（组件 &1498280833，transform &1498280832）
- 层级路径：`Player/七实_无装甲/Armature/Hips/Spine/Magica Capsule Collider (Spine)`
  （父骨骼 transform &764651018，FBX源id -9162484748627739507）
- Transform：localPos (0, 0, 0)；localRot 单位；localScale (1, 1.0000002, 1.0000002)
- 参数：isGlobal=0；center (0, **-0.06**, 0)；**axis=1（Y）**；length=**0.056870356**；startRadius=**0.073532455**；endRadius=**0.06440612**

---

> 盘点日期 2026-09-11，源文件 SampleScene.unity（PrefabInstance &1745118882，源 FBX guid f8a70080ed072c5488e9336df5319d2b）
