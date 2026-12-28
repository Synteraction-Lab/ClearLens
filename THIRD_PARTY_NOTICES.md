# Third-Party Notices

## NOT included (buy from the Unity Asset Store)

| Package | Needed? | Version | Expected location | License |
|---|---|---|---|---|
| Modern Supermarket (Andragor Inc.) | Required | 1.1 | `Assets/ModernSupermarket/` | Unity Asset Store EULA (Standard Unity Asset Store license) |
| Easy Performant Outline 2D \| 3D (URP, HDRP and Built-in Renderer) | Optional: `Assets/Scripts/Outlines/` is used without it | 3.6.2 | `Assets/Plugins/Easy performant outline/` | Unity Asset Store EULA (Standard Unity Asset Store license) |

`.gitignore` excludes both folders, so they are never committed.

`Assets/Materials/VendorOverrides/` contains two material definition files that reference Modern Supermarket's shader and textures by asset ID. They hold only parameter values and contain no art from the pack. They render correctly only after the pack has been imported.

## Included

| Component | Location | License |
|---|---|---|
| Noto Sans SC (Google) | `Assets/Font/NotoSansSC-Regular.ttf` | SIL Open Font License 1.1, see `Assets/Font/OFL.txt` |
| TextMesh Pro essential resources (Unity Technologies) | `Assets/TextMesh Pro/` | Unity Companion License |
| Liberation Sans SDF (bundled with TextMesh Pro) | `Assets/TextMesh Pro/Fonts/` | SIL Open Font License 1.1 (see the license file in that folder) |
| `UI/Default_OverlayNoZTest`: a modified copy of Unity's built-in `UI/Default` shader (Unity Technologies), with overlay queue and depth test off | `Assets/Shaders/Default_OverlayNoZTest.shader` | MIT. Unity publishes its built-in shader source under the MIT license, Copyright (c) 2016 Unity Technologies |
| ["Lowpoly audio speaker"](https://sketchfab.com/3d-models/06d97e02d50a41d397853d729a60bdbc) by [radioape](https://sketchfab.com/radioape) on Sketchfab (unmodified mesh and PBR textures; paired with a Unity URP material `New Material.mat`) | `Assets/Models/Speaker/` | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) (Creative Commons Attribution 4.0 International) |

## AI-generated media

- `Assets/Textures/BuyTwoGetOne50Off.png` and `Assets/Textures/EmotionalManipulation.png` were downloaded from ChatGPT.
- `Assets/Audio/doyouhavecoupon.mp3`, `Assets/Audio/zh_doyouhavecoupon.mp3` and `Assets/Audio/hungry.mp3` are synthetic speech from Volcengine text-to-speech.

## AI-edited image

`Assets/Textures/a_must_try.png` (the "Dave's (Actors) Favorite! A Must Try!" sign) was edited with Google Gemini image generation to replace a name. It may carry Google's invisible SynthID watermark. The rest of the sign was regenerated to match the original photo as closely as possible.

## Resolved through the Unity Package Manager (not redistributed)

These are listed in `Packages/manifest.json` and downloaded by Unity:
- Meta XR SDK (`com.meta.xr.sdk.all`), under the Meta Platform Technologies SDK License.
- Unity packages (URP, XR Interaction Toolkit, OpenXR, AI Navigation, Localization, Input System, Timeline, uGUI, Test Framework, Post Processing), under the Unity Companion License.
