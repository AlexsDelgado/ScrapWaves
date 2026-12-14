# Pickup VFX Lab

Open PickupVfxLab.unity under Assets/Prototypes/PickupVfxLab.
Play: Left/Right arrows compare variants. C toggles background clutter.
All sample objects, labels, camera presets, materials and effect settings are saved in the scene/assets, editable in Unity without running a generator. The builder is only an optional reproducibility tool.

Eight directions: baseline, fresnel, cel shade, glow, aura, fresnel + glow, fresnel + aura, cel + fresnel + aura.
Four real prefab visuals: Gear, MetalSheet, FullHeal and Nuke. Authored model scale/rotation retained; sample height is standardized above the floor. Blue material cues, green heal and orange nuke are prototype color proposals, not new gameplay rarity rules. Aura is deliberately weaker for common materials than powerups.

Safety: all copied gameplay scripts, colliders and rigidbodies are removed. No collection, magnets, damage, healing, currency or save writes. Production prefabs/materials are never edited. Scene is not in the build list. Animations are cosmetic local bob/pulse only.

Capture menu: ScrapWaves > Prototypes > Pickup VFX > Capture comparison sheets.
Outputs in Logs/PickupVfxPreview (not source-controlled):
- clean_comparison.png: controlled 40-degree showcase.
- clutter_comparison.png: same framing with real tube/wire art clutter.
- gameplay90_comparison.png: 90-degree field of view, 1.5m height and 3.5m distance from the production camera settings. This is a stationary lab framing, not a live gameplay screenshot.
A scene validation menu checks missing/broken shaders, gameplay script isolation and build-list exclusion.

This is a readability experiment: the cel/combined shader is deliberately simple and does not duplicate the complete production surface shader. Inspect color/detail loss as well as visibility. Bloom uses a prototype-only profile; it does not change production postprocessing.
Gameplay uses Fresnel + Aura. The aura is shown on the ground outside pickup range and hides as the pickup starts moving toward the player. The Fresnel stays visible.


## Test on real gameplay drops (Unity Editor only)

1. Open **ScrapWaves > Prototypes > Pickup VFX > Gameplay Tester**. Dock it next to the Game view if desired.
2. Choose a style for **Crafting materials** and **Power-ups** independently. Both default to **Fresnel + Aura (game default)**.
3. Press Play from **TitleScreen** and start a run normally, or enter Play directly from **GameplayScene**. An **[Editor] Pickup VFX Tester** object appears in the Hierarchy during Play Mode; its Inspector exposes the same controls.
4. Change styles mid-run to compare the same drops. The tester updates existing and newly spawned ground drops. **Reset to game default** restores Fresnel + Aura. Select **Original** to compare against the unstyled art.

This uses the live camera, scene lighting, and current bloom settings. Only crafting material drops and temporary power-ups use these effects. XP, Scrap, keys and pickup behavior are unchanged. The tester is editor-only; dropdown choices do not affect builds.
