# MagicaCloth2 v2.18.3 API 备忘（Task 2/3 实施参考）

来源：`D:\data\asset\UnityPackage\Magica Cloth 2 2.18.3.unitypackage` 解包源码（2026-09-11 核实）。
命名空间：`MagicaCloth2`；所有组件注册菜单 `MagicaCloth2/...`。

## 碰撞体组件

### MagicaSphereCollider（`MagicaCloth2/MagicaSphereCollider`）
- 公开字段（Inspector 序列化名）：`size`（Vector3，只用 x 作半径）、`center`（Vector3）、`symmetryMode`、`symmetryTarget`
- 方法：`SetSize(float)`
- Editor 滑块范围：Radius 0.001~0.5

### MagicaCapsuleCollider（`MagicaCloth2/MagicaCapsuleCollider`）
- `direction`：enum Direction { X=0, Y=1, Z=2 }（参考变换轴，默认 X）
- `reverseDirection`（bool）、`radiusSeparation`（bool，Start/End 分半径）、`alignedOnCenter`（bool）
- `size`：Vector3 —— x=StartRadius（无 radiusSeparation 时即 Radius），y=EndRadius，z=Length（轴向长度，Editor Slider 0~2.0）
- `center`：Vector3
- 方法：`SetSizeX(float)`、`SetSizeY(float)`、`SetSizeZ(float)`
- v1→v2 对照：v1 Capsule 的 radius/height/axis → v2 的 size.x/y/z + direction + center。Spine 胶囊 axis=1(Y) 对应 v2 direction=Y。

## 主布料组件 MagicaCloth（`MagicaCloth2/MagicaCloth`）

### 生命周期（v2 无 Pre-Build Create 按钮，自动构建）
- `Awake`：若 `MagicaManager.initializationLocation==Awake` 则 `Process.Init()`
- `Start`：若 `==Start` 则 `Process.Init()`；随后 `Process.AutoBuild()`
- 运行时 API：`IsValid()`（= MagicaManager.IsPlaying() && Process.IsValid() && TeamId>0）、`Process.Init()`、`Process.BuildAndRun()`、`OnBuildComplete(Action<bool>)`（官方文档有，源码在 Process）

### ClothSerializeData（`MagicaCloth.SerializeData`，主要参数全在此）
- `clothType`：ClothProcess.ClothType { MeshCloth, BoneCloth, BoneSpring }
- `rootBones`：List<Transform>（BoneCloth 根骨骼列表）
- `connectionMode`：RenderSetupData.BoneConnectionMode { Line, SequentialLoop, MeshLink }（v1 Dress connection=2 对照）
- `sourceRenderers`：List<Renderer>（MeshCloth 用）
- `paintMode`：PaintMode { Manual, Texture, VertexColor }（v2 用顶点绘制替代 v1 权重）
- `updateMode`：ClothUpdateMode（v1 updateMode=0 对照）
- `gravity`（float 默认 5.0）、`gravityDirection`（float3 默认 (0,-1,0)）
- `blendWeight`（float 默认 1.0，对应 v1 userBlendWeight）
- `damping`、`radius`：CurveSerializeData（曲线，x=动画时长区间，y=值）
- 约束组：`inertiaConstraint`、`tetherConstraint`、`distanceConstraint`、`triangleBendingConstraint`、`angleRestorationConstraint`（AngleConstraint.RestorationSerializeData）、`angleLimitConstraint`、`motionConstraint`、`springConstraint`
- `colliderCollisionConstraint`：ColliderCollisionConstraint.SerializeData，含 `colliderList`（List<ColliderComponent>）、`collisionBones`（List<Transform>）
- 其余：`reductionSetting`、`customSkinningSetting`、`normalAlignmentSetting`、`cullingSettings`、`normalAxis`（默认 Up）、`wind`（默认无风）

## 与 Task 2/3 的对应关系
- Task 2 碰撞体：5 个宿主 GameObject 加 v2 组件后设 `size`/direction/`center`；Transform 沿用 v1（isGlobal=0 即本地坐标系）。
- Task 3 布料：4 条布料 GO 加 `MagicaCloth`，`clothType=BoneCloth`，`rootBones` 填清单根骨骼，`colliderCollisionConstraint.colliderList` 挂 Task 2 的 5 个 v2 碰撞体；Dress 设 `connectionMode` 对应 v1 connection=2；参数对照 v1 清单调（mass→gravity、gravity→gravityDirection 等按观感调）。
- 测试断言（Task 4）：`cloth.IsValid()` 需在 PlayMode（MagicaManager.IsPlaying()）下为 true；`enabled` 开关在组件层有效。

## 注意
- 无 v1→v2 转换工具，全部手动重建（官方确认）。
- v2 移除了 PhysicsManager/RenderDeformer/VirtualDeformer；MagicaManager 是静态类。
- 该包为 Assets 目录包（非 PackageManager 包），安装后 `Assets/MagicaCloth2/`。
