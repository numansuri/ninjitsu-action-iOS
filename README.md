# Ninja World (Unity 6)

Open-world third-person ninja combat game for iPhone (landscape), built with Unity 6.3 LTS (6000.3.30f1) + URP.

## Layout
- `Assets/Scripts` – runtime gameplay (player, ninja AI, waves, camera, touch HUD, FX, demo bot).
- `Assets/Editor/NinjaBuilder.cs` – generates the whole scene (`Assets/Scenes/Main.unity`): terrain, foliage, water, village, lighting, characters, prefabs. Menu: **Ninja > Build Scene**.
- `Assets/Shaders/Water.shader` – mobile water shader.
- `Assets/ThirdParty` – CC0 assets (see CREDITS.md).

## Build for iPhone
1. Open the project in Unity 6000.3.30f1 with iOS Build Support.
2. Optional: **Ninja > Build Scene** to regenerate the scene.
3. File > Build Profiles > iOS > Build, or from a terminal:
   `Unity -batchmode -quit -projectPath . -buildTarget iOS -executeMethod NinjaBuilder.BuildIOSDevice`
   (exports the Xcode project to `Builds/iOS`).
4. Open `Builds/iOS/Unity-iPhone.xcodeproj`, choose your Team under Signing & Capabilities, and run on your phone.

Use **Ninja > Upgrade Courtyard** to regenerate the packed material maps, stone paving, pagoda eaves, and baked lantern ground light in the existing scene. Unity builds these assets locally from the checked-in textures.

Use **Ninja > Upgrade Forest Route** to regenerate the forest-floor material, lake depths, hero cloth maps, and pagoda rafters in the existing scene. The forest material starts with the checked-in AI image in `Assets/Art/ForestLitterSource.png`.

Use **Ninja > Upgrade Island Lighting** to rebuild the island-wide terrain materials and shoreline detail and train the player's lighting model from the scene. During play the model estimates light from the local canopy and terrain and adjusts the hero's ambient lighting. It runs on the phone without a network connection. The title screen's **AI lighting** button switches it on or off.

## Controls
Use the floating joystick to move and drag the right side to look. Tap **Unarmed**, **Sword**, or **Nunchaku** to change fighting styles. A switch requested during a move takes effect after recovery.

| Style | Light attack | Heavy attack |
| --- | --- | --- |
| Unarmed | Punch combo | Kick |
| Sword | Slash combo | Cleave |
| Nunchaku | Quick strike | Two-hit flurry |

Watch for the warning above a ninja. Dodge as the strike comes in, then tap **Counter** before the opening closes. Use **Jump** to clear gaps.

In the editor, use WASD to move, 1–3 to change style, J/K to attack, L to dodge, and Space to jump.

## Simulator scripts
- `./build_sim.sh` – regenerates the scene, exports `Builds/iOS-Sim` and builds it with xcodebuild.
- `./run_sim.sh` – installs on the booted simulator (or `SIM=<udid>`), launches with `NINJA_DEMO=1` (a bot plays) and saves screenshots to `~/shots`.
