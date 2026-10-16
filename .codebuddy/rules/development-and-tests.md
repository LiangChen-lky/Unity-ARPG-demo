> 本文件是 `AGENTS.md` 中「Development」章节的原文副本。拆出原因：桌面端 `<project_context>` 只注入 AGENTS.md 前 8000 字符，其后内容读不到，在这里补齐。改动 `AGENTS.md` 后请同步本文件（原文起始锚点：`## Development`）。

## Development

### Unity Editor

- Use Unity 6.5.3f1 (6000.5.3f1).
- Scenes: `Assets/Scenes/MechaSandbox.unity` for mecha work;
  `Assets/Scenes/SampleScene.unity` for the legacy stack.
- Default target platform: Windows.

### Build Check

```powershell
dotnet build Assembly-CSharp.csproj --no-restore
```

Unity generates the `.csproj` files. Refresh or regenerate them after adding
or removing scripts.

### Tests

EditMode tests live in `Assets/Tests/Editor/` and run from the Unity Test
Runner in EditMode:

- `CombatArchitectureTests.cs` guards the combat contract, attack-state
  boundary, single input owner, scene serialization cleanup, and removal of
  obsolete infrastructure.
- `AnimationMotionDataTests.cs`, `AnimationMotionBakerTests.cs`, and
  `MotionDriverTests.cs` cover the motion bake pipeline and the legacy runtime
  driver.
- Mecha coverage: `MechaCurveSamplerTests.cs`, `MechaThrusterHorizontalTests.cs`,
  `MechaThrusterVerticalTests.cs`, `MechaCapsuleSizingTests.cs` are pure
  computation tests.
- `MechaArchitectureTests.cs` guards the mecha authority split by scanning the
  mecha scripts: only `MechaThruster` / `MechaGrounding` assign `linearVelocity`,
  only `MechaMovementState` calls `MoveRotation` or samples the motion curve,
  and `AddForce` is absent. The state transition table is deliberately not
  covered yet — it is expected to churn until P1 lands.
- `Unity6MigrationBehaviorTests.cs` and `ForwardPlusToonShaderTests.cs` cover
  the Unity 6 migration (`Unity6Migration` category).

To run a single test or class from the CLI:

```powershell
& "<UnityEditorPath>\Unity.exe" -batchmode -runTests -projectPath . `
    -testPlatform EditMode -testFilter MotionDriverTests -logFile -
```

These are architectural guardrails, not behavior tests. Run them after touching
combat, input, motion, or scene structure.

### Input

- Input actions are under `Assets/InputActions/`. One asset holds two maps:
  `Player` (legacy stack) and `Mecha` (`Movement`, `WalkToggle`, `Throttle`,
  `Ascend`, `Descend`).
- Regenerate the C# class from Unity after changing an `.inputactions` asset.
- Input actions must be enabled and disabled in matching lifecycle methods.
