# Alloy Framework

Alloy is a lightweight reusable Unity client framework distributed as a UPM package, tailored for casual games, mobile, WebGL, and mini-game platforms.

## Structure

- `Runtime/Core`: pure C# code with no UnityEngine dependency.
- `Runtime/Framework`: Unity runtime framework modules (Entry, Res/YooAsset, Config, Model, Event, Audio, Ads, Storage, Timing, GameLoop, UI, GM).
- `Runtime/TMP`: TextMeshPro vertex outline, shadow, and bend runtime support.
- `Runtime/UIBlurURP`: optional URP UI blur render feature and components.
- `Runtime/Res` & `Runtime/Art`: built-in framework prefabs and visual assets.
- `Editor`: Unity Editor tooling under `★AlloyFramework★`.
- `Tests`: framework unit tests.

The host game owns gameplay code and generated data. They are not part of this repository.
