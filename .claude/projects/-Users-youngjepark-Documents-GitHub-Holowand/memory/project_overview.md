---
name: Project Overview
description: Holowand is a Unity UGC platform for holographic experiences with Lua scripting via MoonSharp, 6-phase roadmap
type: project
---

Holowand is a UGC platform where all gameplay lives in Lua, targeting holographic displays with wand-based controllers.

**Why:** Make it trivial for humans and AI to create holographic experiences through simple Lua scripts.

**How to apply:** All implementation follows ROADMAP.md phases 0-6. Phase 0 (Lua runtime foundation) completed 2026-04-02. Next is Phase 1 (Core Bridge API: entity system, input bridge, physics, timers, tweens).

Key architecture: Lua Scripts → Holowand Lua API (holo.spawn etc.) → C# Bridge Layer (MoonSharp) → Unity Engine.
Scripts get integer entity handles, never raw GameObjects. Sandbox uses Preset_SoftSandbox (no IO/OS/file access).
