# AlloyFramework TMP 字体、统一材质与静态 SDF 图集规范

本文档面向所有基于 `AlloyFramework` 的业务项目，定义文本组件选型、全项目单材质合批策略、世界空间文本描边协议以及静态 SDF 图集的导出与压缩标准。具体字体资产名、路径、默认描边色值由各项目自行约定。

---

## 一、核心原则

1. **全项目只使用 TextMeshPro**
   - 所有 UI 文本统一使用 `TMPro.TextMeshProUGUI`（在 `UIView` 节点绑定前缀规范中对应 `tmp_`）。
   - 所有世界空间文本（如伤害飘字、世界浮标）统一使用 `TMPro.TextMeshPro`。
   - **禁止**在新建 UI 预制体或场景表现中使用 Unity 遗留组件 `UnityEngine.UI.Text`（Legacy Text）。

2. **每个字体资产全项目统一使用 1 个共享材质**
   - 配合 `com.jin.optimize-tmp` 提供的 `TextMeshPro/Distance Field Vertex Outline`（`TMP_SDF_VertexOutline.shader`），全项目所有无描边、不同配色/粗细描边、阴影与弯曲文本共用**同一个共享材质球**（例如项目统一命名的 `TMP_Font.mat`）。
   - **禁止**为不同描边颜色、描边宽度或阴影效果复制多个 `.mat` 材质预设。
   - **禁止**在运行时访问或修改 `text.fontMaterial`（会隐式克隆材质实例导致合批断裂与内存泄漏）；运行时动态改样式应修改 `TMPVertexOutlineUGUI` 公开属性或保持使用 `fontSharedMaterial`。

---

## 二、UI 文本样式规范（`TMPVertexOutlineUGUI`）

1. **无描边普通文本**
   - 组件：`TextMeshProUGUI`
   - `Font Asset`：项目主静态 TMP 字体资产
   - `Material Preset`：项目唯一共享 TMP 材质（材质默认 `_OutlineWidth = 0`）
   - 不挂载 `TMPVertexOutlineUGUI`，可直接与带描边文本同材质合批。

2. **需要描边、阴影或弯曲的 UI 文本**
   - 保持 `Font Asset` 与 `Material Preset` 指向同一共享材质不变。
   - 在同节点挂载 `OptimizeUnityTMP.TMPVertexOutlineUGUI`，通过组件属性独立配置：
     - `EffectMode`：`Outline` 或 `Shadow`
     - `OutlineColor` / `OutlineWidth` / `OutlineDirection`（`Outer` 或 `Inner`）
     - `ShadowColor` / `ShadowOffset` / `ShadowStrength`
     - `EnableBend` / `BendStrength` / `BendCurve`
   - 组件在启用时会自动为宿主 Canvas 与 Root Canvas 补齐 `AdditionalCanvasShaderChannels.TexCoord2`，无需手工调整 Canvas 通道。

---

## 三、世界空间 TMP 文本描边规范

世界空间 `TextMeshPro` 同样应复用项目唯一共享 TMP 材质，避免额外创建独立描边材质：

- 通过具名方法订阅 `TMPro_EventManager.TEXT_CHANGED_EVENT`（严格遵守框架运行时零闭包规范），在销毁时取消订阅。
- 复用预分配的 `List<Vector4>` 缓冲，将打包后的效果数据写入 `UV3`（通道索引 `2`）：`mesh.SetUVs(2, buffer)`，并调用 `label.UpdateGeometry(mesh, materialIndex)`。
- 外描边 `Vector4` 打包协议（与 `TMPVertexOutlineUGUI.PackOutlineData` 及 `TMP_SDF_VertexOutline.shader` 一致）：
  - `x`：`outlineColor.r`
  - `y`：`outlineColor.g`
  - `z`：`((Mathf.RoundToInt(Mathf.Clamp01(outlineColor.b) * 255f) << 8) | Mathf.RoundToInt(Mathf.Clamp01(outlineWidth) * 255f)) / 65535f`
  - `w`：`1.1f`（`1.0` 表示 `Outline` 模式，`+0.1` 表示 `Outer` 外描边；内描边为 `1.0f`）

---

## 四、静态常用字 SDF 图集与 ASTC 压缩规范

面向移动端与小游戏项目，中文/多语言主字体推荐采用**静态常用字单页 SDFAA 图集 + 外部独立 PNG 压缩纹理**，兼顾包体、显存、运行期零光栅化卡顿与 Git 资产清洁：

1. **烘焙建议**
   - 字符集：根据项目语种准备常用字集（中文项目通常为 3500 常用字 + ASCII + 常用标点与项目特殊符号）。
   - 尺寸与扩边：中文 3500 字推荐 `4096 × 4096` 单页 `SDFAA`、`Padding = 6`（为粗描边预留充足距离场宽度）；采样字号优先取能单页完整装下全部字符的最大字号（常见 `46 ~ 54 pt`）。
   - 资产模式：烘焙完成后切换为 `AtlasPopulationMode.Static`，关闭 `Multi Atlas Textures`。

2. **外部 PNG 导出与纹理导入规范**
   - 使用 `com.jin.optimize-tmp` 菜单 `Tools/TMP/SDF字体纹理替换器`（或等效自动化工具）将内嵌图集导出为独立外部 PNG 并删除 `.asset` 中的内嵌子纹理：
     - `Texture Type = Default`
     - `Alpha Source = Input Texture Alpha`
     - `Alpha Is Transparency = false`
     - `sRGB (Color Texture) = false`（必须在线性空间保留距离场梯度）
     - `Generate Mip Maps = false`
     - `Read/Write = false`
     - `Wrap Mode = Clamp`、`Filter Mode = Bilinear`、`Non-Power of 2 = None`
     - `Max Size` 至少等于图集实际边长（如 `4096`），禁止导入阶段被隐式缩小
   - **平台压缩格式（`Compression Quality = 100` / Best，降低 SDF 粗描边锯齿）**：
     - `Standalone`：`Alpha8`
     - `iPhone` / `Android` / `WebGL`：`ASTC 5×5`（显存极其紧张且实测画质可接受时可评估 `ASTC 6×6`）

3. **资产解耦与防变脏规范**
   - 切换为静态图集后，清空字体资产上的 `Source Font File` 引用（包括内部编辑器引用），并移除资源收集目录下不再需要的源 `.ttf` / `.otf` 文件，防止数 MB 源字体被打入运行时资源包。
   - 每次图集尺寸或 `Padding` 变更后，必须同步刷新共享材质的：
     - `_MainTex` → 指向新导出的外部 PNG 图集
     - `_TextureWidth` / `_TextureHeight` → 同步为新图集宽高
     - `_GradientScale` → 同步为 `Padding + 1`
     - 执行 `ShaderUtilities.UpdateShaderRatios(material)` 锁定 `_ScaleRatioA / B / C`，杜绝运行期渲染时改脏 `.mat` 文件。

4. **生僻字兜底（可选）**
   - 若项目存在玩家昵称、聊天等超出静态常用字集的动态输入，可为主字体配置一个基于系统字体（OS Font，不携带 `.ttf` 出包）的轻量动态 Fallback 字体资产。

---

## 五、交付检查清单

- [ ] 新增界面与表现全部使用 `TextMeshProUGUI` / `TextMeshPro`，无遗留 `UnityEngine.UI.Text`。
- [ ] 同字体下全项目只保留 1 个共享 TMP 材质，描边/阴影均通过 `TMPVertexOutlineUGUI` 或 `UV3` 通道驱动。
- [ ] 运行时代码无访问 `text.fontMaterial` 的调用。
- [ ] 静态 SDF 图集已导出为外部线性 PNG，移动与小游戏平台配置为 `ASTC 5×5`（`Quality = 100`），源 `.ttf`/`.otf` 未被打包依赖。
- [ ] 共享材质的 `_MainTex`、`_TextureWidth/Height`、`_GradientScale` 与当前图集完全一致，进出 Play Mode 后字体资产与材质在 Git 中保持干净。
