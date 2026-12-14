# Repository AI Instructions

This repository follows the shared AlloyFramework and game business code standard. Keep the peer repository's AGENTS.md synchronized whenever these rules change.

Use repository names or repository-relative paths in this file; do not include machine-specific absolute paths.


# Alloy Unity Code Style

Apply these rules to authored or modified C# in both repositories:

- `AlloyFramework`
- `game-template/UnityProj`

Treat them as one shared standard. Do not maintain separate framework and business variants.

When modifying an existing file, make the changed code comply. Do not expand a focused task into an unrelated repository-wide style rewrite. A direct user instruction for the current task takes precedence.

## AlloyFramework Editor Menus

Do not add `AddComponentMenu` attributes to components unless the user explicitly requests them.

Place every AlloyFramework-owned Unity editor tool under the visible root `★AlloyFramework★`.

- Top menu: `★AlloyFramework★/<中文功能名>`
- UI submenu: `★AlloyFramework★/UI/<中文功能名>`
- Hierarchy creation menu: `GameObject/★AlloyFramework★/<中文功能名>` (for UI creation items: `GameObject/UI/★AlloyFramework★/<中文功能名>`)
- Project window menu, when needed: `Assets/★AlloyFramework★/<中文功能名>`
- `CreateAssetMenu`, when used for an AlloyFramework-owned asset: `★AlloyFramework★/<中文功能名>`

Do not introduce a separate `AlloyFramework/...` root. Use Chinese labels for framework tool menu items. Do not move third-party menus into this root.

## Naming

Use English words for identifiers. Do not use pinyin, arbitrary letters, or names that fail to describe their role.

Do not use snake_case. The required `m_` private-field prefix is the sole project-defined underscore exception. Do not use underscores to separate words after the prefix.

Use these forms:

| Symbol | Form | Example |
| --- | --- | --- |
| Class and struct | PascalCase | `GameStartupPipeline` |
| Method, including private method | PascalCase | `LoadStartupAsync` |
| Non-private field | PascalCase | `CurrentState` |
| Non-private static field | PascalCase | `Instance` |
| Property and event | PascalCase | `IsReady`, `Completed` |
| Constant | uppercase letters without word-separating underscores | `DEFAULTPACKAGENAME` |
| Private field, including private static field | `m_` plus camelCase | `m_currentState` |
| Method parameter | camelCase | `cancellationToken` |
| Local variable | camelCase | `targetDefinition` |
| Interface | `I` plus PascalCase | `IUIJumpConfigProvider` |
| Enum type | `E` plus PascalCase | `EUIState` |
| Enum member | PascalCase | `LoadingStartupConfig` |

Keep established technical abbreviations readable and consistent with this codebase, such as `UI`, `ID`, `URL`, `AOT` and `SDK`. Prefer `UIManager`, `JumpID` and `AOTMetadata` over inconsistent casing.

Choose names for their semantic role. Avoid generic identifiers such as `a`, `b`, `obj`, `temp`, `data1`, `manager2`, or `handlerX` except for conventional very small mathematical/index scopes where the meaning is immediately clear.

## Runtime Closure Ban

Do not introduce closures in runtime code.

This prohibition includes:

- lambdas that capture a local variable, parameter, or `this`;
- anonymous delegates that capture state;
- local functions that capture surrounding state;
- per-call callbacks created solely to carry captured context.

Prefer named instance or static methods, method groups, cached delegates, explicit context objects, or small state-holder types. A lambda is acceptable only when it is proven non-capturing and does not create runtime allocation on the relevant Unity/runtime target; prefer a named method when there is doubt.

The closure ban applies to runtime framework code, runtime business code, and generated runtime code. Editor-only tooling may use closures when they materially simplify editor logic, but avoid them in frequently executed editor callbacks and generation loops when a named method is clear.

When reviewing existing runtime code, call out a captured lambda even when it is functionally correct.

## Declarations and Layout

Declare only one variable per declaration statement.

```csharp
int width;
int height;
```

Do not write:

```csharp
int width, height;
```

Place all class fields at the beginning of the class, before constructors, properties, events, and methods. Attributes attached to a field remain with that field.

Keep a source line within the editor width. Use 120 characters as the default maximum when the repository has no stricter setting. Wrap method arguments, generic constraints, conditions, fluent chains, interpolated expressions, and declarations at logical boundaries. Do not compress code merely to keep it on one line.

## Documentation and Comments

Write XML documentation for every public method. Include:

- `<summary>` describing the method's purpose;
- `<param>` for every parameter;
- `<returns>` for every non-void return value, including `UniTask` results;
- `<exception>` when a public method intentionally exposes a meaningful validation or state exception.

```csharp
/// <summary>
/// 根据跳转配置打开目标界面。
/// </summary>
/// <param name="jumpID">跳转配置的唯一标识。</param>
/// <param name="cancellationToken">用于取消本次跳转的令牌。</param>
/// <returns>目标界面的运行时句柄。</returns>
public UniTask<UIHandle> JumpAsync(
    int jumpID,
    CancellationToken cancellationToken)
```

Write XML documentation for every public field.

```csharp
/// <summary>
/// 默认资源包名称。
/// </summary>
public const string DEFAULTPACKAGENAME = "DefaultPackage";
```

Document private fields with an inline `//` comment after the declaration, separated by one space. Keep the complete line within the line-width limit; wrap by placing a normal comment immediately above only when an inline comment cannot remain readable.

```csharp
private EGameStartupState m_currentState; // 当前业务启动状态。
```

Inside a method, add `//` comments immediately above meaningful logical blocks. Explain the intent, invariant, or reason for the block rather than translating each statement. Separate major phases such as validation, preparation, commit, and rollback. Do not add comments to self-evident single-line operations.

Use Chinese for project-authored comments and XML documentation unless the user requests another language or an external API requires fixed English wording.

## Generated Code

Apply the same naming and documentation rules to generators maintained by the project and to the source they emit. Include a generated-file warning in generated source and modify the generator instead of manually repairing generated output.

Do not restyle third-party generated code such as Luban output unless the task specifically asks to customize its templates. Keep adapters around third-party code compliant with this skill.

## TMP Text and Font Standard

Use TextMeshPro exclusively for all runtime UI text (`TMPro.TextMeshProUGUI`) and world-space text (`TMPro.TextMeshPro`). Do not introduce legacy `UnityEngine.UI.Text` components in new UI or gameplay views.

Keep one unified shared TMP material per font asset across the entire project, using the `OptimizeUnityTMP` vertex-outline shader (`TextMeshPro/Distance Field Vertex Outline`):

- Do not duplicate `.mat` material presets for different outline colors, outline thicknesses, or shadow styles.
- Configure per-text outlines, shadows, and text bending on UI text through `OptimizeUnityTMP.TMPVertexOutlineUGUI` while keeping `fontSharedMaterial` pointed at the single shared font material.
- For world-space `TextMeshPro` components that need outlines, reuse the same shared font material and write the packed vertex-outline `Vector4` into mesh `UV3` (`SetUVs(2, ...)`) via a non-capturing `TMPro_EventManager.TEXT_CHANGED_EVENT` callback.
- Never read or mutate `text.fontMaterial` at runtime, as it clones material instances and breaks batching; use `fontSharedMaterial` or `TMPVertexOutlineUGUI` properties instead.

For production CJK / common-character main fonts, prefer a static single-page `SDFAA` atlas exported as an external linear PNG:

- Configure the exported atlas texture with `sRGB = false`, `alphaIsTransparency = false`, `mipmapEnabled = false`, `isReadable = false`, `wrapMode = Clamp`, `filterMode = Bilinear`, `npotScale = None`, and `compressionQuality = 100` (`Standalone`: `Alpha8`; `iPhone` / `Android` / `WebGL`: `ASTC 5x5`).
- Set the font asset to `AtlasPopulationMode.Static`, remove embedded sub-asset atlas textures, clear `Source Font File` references so source `.ttf`/`.otf` files are not pulled into runtime bundles, and keep the font asset directory free of unused source font files.
- Whenever atlas dimensions or padding change, update `_MainTex`, `_TextureWidth`, `_TextureHeight`, and `_GradientScale` (`padding + 1`) on the shared material and run `ShaderUtilities.UpdateShaderRatios(material)` so runtime rendering does not dirty the material asset.
- For unconstrained user-generated text (e.g. player nicknames), attach a lightweight OS-font dynamic fallback instead of shipping full `.ttf`/`.otf` files.

See the `tmp-font-standard` skill under `.agents/skills/` in `game-template` (and derived game repositories) for the full authoring workflow and checklist.

## Unity Assets and Meta Files

- **All runtime assets belong under `Assets/Res/`**: never place runtime prefabs, materials, shaders, textures, or configs under `Assets/Resources/` (reserve `Assets/Resources/` strictly for bootstrap assets).
- **Never generate `.meta` files manually**: when creating new Unity prefabs, C# scripts, shaders, materials, textures, audio, folders, or any other Unity assets, **do not create `.meta` files** — let Unity Editor generate them automatically during user refresh/compilation. Only edit existing `.meta` files (e.g. Sprite / 9-slice / compression settings) after Unity has already created them.

## UI Authoring and Luban Config Standards

Follow the shared AlloyFramework UI authoring and Luban configuration standards across all game repositories:

- **UI prefab directory separation**: keep only `UIRoot` and full page prefabs with a single root `UIView` under the project's UI root directory so `UIBindingGenerator.ValidateAll` stays clean; place reusable widgets and multi-instance list item templates in a separate `UIWidgets` directory without a root `UIView`.
- **Standard button, ad-button, and close-button prefabs**: use the unified SuperBig / Large / Medium / Small button prefabs under `Assets/Res/Prefabs/UIWidgets/Common/` (`btn_superbig` 560×176, `btn_large` 440×144, `btn_medium` 360×104, `btn_small` 220×80), unified rewarded-video button prefabs (`btn_video_large` / `btn_video_medium` / `btn_video_small` with `AlloyFramework.UI.UIAdButton` and `adbtn_` prefix), and unified `btn_close` prefab instead of inventing ad-hoc dimensions across screens.
- **UI node binding prefixes**: prefix only nodes referenced by code (`adbtn_`, `btn_`, `tmp_`, `img_`, etc.), avoid duplicate generated property names across nested PrefabInstances, never put binding prefixes inside multi-instance list item templates, never hand-edit `<alloy-generated-*>` blocks or `GameUI.*.g.cs`, and register/unregister UI callbacks in `OnCreate`/`OnDispose` with named methods (no closures).
- **Luban config modeling**: never pack multi-field parameters into opaque `string` cells (`key=value;`) or use raw strings in place of strongly-typed enums; use polymorphic Beans with multi-sheet Excel files for multi-variant configs, add `#ref=<TableName>` foreign keys and OOXML header comments, export locally with `--strict`, and keep generated `*Config` objects behind Factory/Builder boundaries rather than storing them inside runtime gameplay entities.

See the `alloy-ui-authoring` and `luban-config-design` skills under `.agents/skills/` in `game-template` (and derived game repositories) for full templates and checklists.

## Completion Check

Before finishing a code change, inspect the touched code for:

- manually created Unity `.meta` files (must be left for Unity Editor to generate);
- AlloyFramework menu paths outside `★AlloyFramework★`;
- legacy `UnityEngine.UI.Text` usage, duplicate TMP outline materials, or runtime `text.fontMaterial` access;
- pinyin, meaningless identifiers, snake_case, or incorrect casing;
- private fields missing `m_`;
- enum types missing the `E` prefix;
- runtime closures or captured callbacks;
- multiple variables in one declaration;
- fields declared among methods;
- lines longer than the repository limit or the 120-character fallback;
- missing XML documentation on public methods and public fields;
- missing or misplaced private-field and logical-block comments.

Do not run a compile or test command when the user has explicitly reserved compilation for themselves. Perform static inspection instead and report that compilation was not run.
