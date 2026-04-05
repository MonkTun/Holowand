---
name: Unity Component Setup
description: Don't auto-add components via AddComponent in Awake - user prefers manually adding them in the Inspector
type: feedback
---

Don't use EnsureComponent/AddComponent patterns to auto-create MonoBehaviour singletons at runtime. Instead, provide a list of components for the user to add manually in the Unity Inspector.

**Why:** Unity Awake() runs at scene start, not at compile/construct time like Unreal. The user wants explicit control over what exists in the scene.

**How to apply:** When creating new MonoBehaviour singletons, list them for the user to add manually. Don't wire them up programmatically in GameManager.
