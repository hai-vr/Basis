# Basis Layered Control

Part of `com.basis.framework` (Unity 6000.7), folder `LayeredControl`. Namespace `Basis.Scripts.LayeredControl`.

`BasisLayeredControl` drives values on components through reflection. Each `ControlledProperty` has:

- `target` and an `accessor` path (Field / Property / Index steps, e.g. `materials` → `[2]` → `color`);
- `initialValue`, the bottom layer;
- `overrides`, most priority first: opacity 0 ignores a layer, 1 hides everything below it, in between interpolates.
  A `Mix` override holds a list of overrides averaged by weight (normalized; all 0 → the first item wins), nestable;
- `interpolation`: Recommended (OkLab for colors and color-like vectors unless HDR, Slerp for quaternions),
  OkLab, Unity, Spherical, Euler.

`BasisLayeredControl.Apply()` recomputes only what changed (and could matter), and writes only values that differ.

Material slots: writing a `Material` into `materials[i]` / `material` puts Unity's own per-renderer instance of it
in the slot, and the other properties acting inside that slot apply again to it. Paths through
`Renderer.sharedMaterials` / `sharedMaterial` are refused.

Note: `initialValue` and `ControlledOverride.value` are `object` and are not serialized by Unity yet.

## Layout

- `Runtime` — assembly `Basis.LayeredControl`
- `Editor` — assembly `Basis.LayeredControl.Editor` (editor only)
- `Tests/Runtime/LayeredControl` (in the framework's `Tests` folder) — assembly `Basis.LayeredControl.Tests` (play mode). To run them, add `"testables": [ "com.basis.framework" ]`
  to the project's `Packages/manifest.json`.

Driven once per frame by its users (e.g. `BasisLayeredControl.SimulateAll()` from the HVR comms update driver).
