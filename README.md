# Unity Editor Tools for VRChat Avatar Editing

[한국어 ReadMe](README.ko.md)

> Unity Editor tools for VRChat avatar editing, made to cut down two tasks that were repeated by hand during avatar modification work: a batch shader converter for lilToon-family materials with property presets, and a costume-part registration helper for a costume-switching gimmick. Editor scripts only; avatars, shaders and SDKs are not included.

## What and why

- The target is a Unity project for editing a VRChat avatar that has many costumes and accessories attached. There are many materials, so moving their shaders to another lilToon family (a custom lilToon shader) meant opening and changing the materials one by one.
- The batch shader conversion window takes objects, prefabs, materials, and folders all at once and changes the shaders of the materials in them to the target family's shader of the same rendering mode. The condition I set was that "the rendering mode (opaque, cutout, transparent, two-pass, with or without outline) and the transparent mode must be the same as before conversion".
- The part registration tool handles, in a single window, the work of registering a costume's mesh parts one by one under the detail entries of the costume-switching gimmick (SmartCostume).
- This repository contains editor scripts only. Avatars, costumes, shaders, gimmick assets, and SDKs are not included.

## Main features

Batch shader conversion (Shader Batch Converter)
- Collecting targets: drag and drop anywhere on the window, add the current selection, or use the right-click menus of the Hierarchy and Project windows. It accepts game objects, prefabs, materials, and folders.
- Finding materials: materials attached to renderers, materials referenced by components (such as material swap menus), and `.mat` files inside folders. You can choose whether to include inactive objects. A Material Variant inherits its shader from its parent, so the topmost parent is added to the list as well.
- Automatic discovery of conversion targets: it finds the original lilToon and the custom lilToon families in the project (the name is read from the definition file in the custom shader folder) and shows them as choices.
- Keeping the rendering mode: in the lilToon families, every folder has the same shader file name for each rendering mode. Shaders are swapped between identical file names, so the mode stays as it was. If the target family has no shader of the same mode, the material is not converted and the reason is shown.
- Keeping the render queue: whether the render queue was set directly or is in the "use the shader's value" state, the value from before conversion is applied again.
- Confirmation list before running: for each material it shows the current shader, the shader it will change to, and the status (convertible, already the target, excluded because it is a different family, special shader, no same mode in the target, not supported, Variant, not editable), and each item can be included or excluded.
- Options: convert only original lilToon materials (on by default), also convert special shaders (FakeShadow, Overlay, OutlineOnly, FurOnly, Multi) (off by default), and back up the original `.mat` files before conversion (on by default; they are copied to a date-and-time folder outside Assets in the project folder).
- Undo: one run is grouped into a single Undo step.
- Presets: the property values of a material are saved as an asset and applied either together with conversion or separately to materials that are already converted. When "커스텀 프로퍼티만 담기" (capture custom properties only) is turned on, only the properties that do not exist in the original lilToon shader of the same mode are captured. Texture entries often differ from material to material, so they are saved turned off by default. In the preset inspector you can search the entries, turn them on and off, edit values, and delete them.
- Extension: if you write the conversion pairs and property name mappings between shaders that are not in the lilToon families into a rule profile asset, it appears in the list of conversion targets.

Costume part registration (SmartCostume Detail only Input)
- When you select the avatar in the Hierarchy and run it, a window opens in which you pick a costume object that has a SkinnedMeshRenderer under the avatar and enter a tab name.
- When run, it creates the tab and an entry for each part under the gimmick's `ClothDetail` and links the corresponding mesh object to each entry. If there are more than 8 parts, they are split into subtabs A, B, C.
- The existing list in `PRESET/Full` is kept, the new parts are appended after it, and `Default` is replaced with a copy of `Full`.
- The gimmick's components are found by type name and handled through reflection, so the script itself compiles even in a project that does not have the gimmick assets.

## Structure

| File | Role |
|---|---|
| `Editor/DkeiShaderConverter/DkeiShaderConverterWindow.cs` | Conversion window UI: target list, conversion settings, presets, confirmation list, running and showing the result. Menu registration |
| `Editor/DkeiShaderConverter/DkeiShaderConverterCore.cs` | Discovery of lilToon families, material collection, per-item decision on whether conversion is possible, shader swap, backup, and preset capture, saving, and application |
| `Editor/DkeiShaderConverter/DkeiMaterialPreset.cs` | Preset asset format (property name, kind, value, whether it is in use) |
| `Editor/DkeiShaderConverter/DkeiMaterialPresetEditor.cs` | Preset asset inspector |
| `Editor/DkeiShaderConverter/DkeiShaderMapProfile.cs` | Conversion rule asset format for shaders that are not in the lilToon families (shader pairs, property name mappings) |
| `Editor/CostumeClothDetailSetup.cs` | Costume part registration window and execution logic |

There are 6 scripts, about 1,770 lines.

## Usage

Environment of the original project
- Unity 2022.3.22f1
- VRChat SDK - Avatars 3.10.7 (`com.vrchat.avatars`, `com.vrchat.base`)
- lilToon 2.4.1 (`jp.lilxyzw.liltoon`)

Requirements
- Batch shader conversion: lilToon and the custom lilToon family shader you are moving to must be in the project. The scripts use only the Unity Editor API and do not call the VRChat SDK API. They use the Material Variant API (`Material.isVariant`, `Material.parent`), so Unity 2022.1 or later, which has that API, is required.
- Costume part registration: the scene must have a `SmartCostume` object with `ClothDetail` and `PRESET/Full` under it, and at least one each of the gimmick's tab, group, and costume components must already exist under `ClothDetail` (they are used as templates).

Where to put the files
- Put the 6 files under `Assets/Editor/` in the project (there is no assembly definition file).
- Preset assets are saved to `Assets/DkeiShaderPresets/`, and the folder is created on the first save.

Menus
- `Tools/Dkei Custom Script/Shader Batch Converter (셰이더 일괄 변환)`: opens the conversion window (the Korean part of the menu name means "batch shader conversion")
- Hierarchy right-click `Dkei/셰이더 일괄 변환 창에 추가` (add to the batch shader conversion window), Project right-click `Dkei/셰이더 일괄 변환 창에 추가`
- `Tools/Dkei Custom Script/SmartCostume Detail only Input`: costume part registration
- Asset creation menu `Dkei/Shader Map Profile (셰이더 변환 규칙)` (the Korean part means "shader conversion rules")

Steps for batch shader conversion
1. Open the window and drag in objects, prefabs, materials, and folders.
2. Choose the target shader family.
3. If needed, assign a preset or create a new one from a reference material.
4. Verify the materials that will change in the confirmation list, then run. Right after running you can undo with Ctrl+Z, and if backup was on, the original `.mat` files remain in `_DkeiShaderConvertBackup/` in the project folder.

## Development process — how it was built with Claude Code

The following is about the batch shader conversion window made on 2026-12-24. The costume part registration tool (`CostumeClothDetailSetup.cs`, 2026-03-22) was made before that, also with Claude Code. No record of that work remains in the project, so it is not covered in the description below.

Division of roles
- Me: I decided what to automate and the conditions that had to be kept, and verified the results. The conditions I set were that the rendering mode and the transparent mode must be the same as before conversion, the target shader family that is actually used, and the material to use as the reference for custom property values.
- Claude Code: it handled the inspection of the structure of lilToon and the custom shader, the design, and the script implementation. The code was written by Claude Code, not by me.

What was decided in the design
- The condition "keep the rendering mode" was solved not by copying shader properties over, but by using the structure in which every family has the same shader file name for each mode and swapping between identical names. Property values are not touched.
- Before running, a list shows what will change and how, and a reason is attached to each material that will not be changed.
- Make it reversible: a single Undo step, and a backup outside Assets.
- The bundle of values (the preset) is separated from conversion so that it can be applied without conversion as well.

Problems handled during implementation (those that remain in the code comments)
- Pass-only shaders that other shaders call internally are not targets for material conversion, so they were excluded.
- The shader of a Material Variant cannot be changed directly, so the parent is added to the list, and the Variant itself is shown as "부모를 변환하면 따라감" (follows when the parent is converted).
- Materials inside packages and materials embedded in model files are classified as not editable.
- When looking for materials referenced by components, the search does not go into numeric and vector arrays (such as vertex data), which reduces the amount of searching.
- The Hierarchy right-click menu is called once for each selected object, so it was made to process only once.
- The problem of the dropdown interpreting `/` in a name as a submenu was avoided by displaying a similar-looking character in its place.
- The confirmation list is rebuilt only in the Layout phase of IMGUI (changing it midway breaks the layout).

About verification
- No separate document remains that records a test procedure or test results for this tool.
- The original project has 2 assets saved in this tool's preset format, and a plan file written later records that shader cleanup and conversion were carried out in that project. The same plan file contains the result of a read-only investigation into the causes of about 20 kinds of warnings and errors that appear in the console when the avatar is uploaded, cross-checked by having a separate verifier try to refute the conclusions, and it states that no message caused by the shader conversion was found (with two exceptions included, such as an increased number of log lines).

## Not in this repository

- All purchased assets, such as paid avatars, costumes, hair, accessories, and textures.
- lilToon and the custom lilToon family shaders, and the costume-switching gimmick (SmartCostume) assets.
- The VRChat SDK and other editor extension packages.
- The preset assets made in the original project. They contain the property names and values of the custom shader and cannot be used without that shader, so they were left out.
- The Unity project itself (scenes, ProjectSettings, Library).

## Limitations and known issues

- The default target family of the conversion window is written in the code as the name of the specific custom family used in the original project (`DefaultTargetId`). If that family is not present, the first custom family found is selected, and if there is none of those either, the first item in the list is selected.
- Conversion between lilToon families changes only the shader, on the assumption that the property names are the same. For conversion between shaders of different families, you have to write the pairs and the name mappings into a rule profile yourself.
- The way custom families are found assumes the custom shader folder structure of lilToon 2.4.1. Behavior with other versions has not been verified.
- The backup copies `.mat` files only. The backup folder is not deleted automatically.
- The costume part registration tool does not support Undo, and it saves the current scene when the run finishes. If an entry with the same name already exists, it is deleted and created again. The tool depends on object names (`SmartCostume`, `ClothDetail`, `PRESET`, `Full`, `Default`) and on the gimmick's internal field names, so it may not work if the gimmick is updated.
- Most of the window text and log messages are in Korean.
- There are no automated tests.

## Work period

Based on file modification times.

- 2026-03-22: Costume part registration tool (`CostumeClothDetailSetup.cs`).
- 2026-12-24: Batch shader conversion window and presets (5 files, written in the early morning of the same day).
