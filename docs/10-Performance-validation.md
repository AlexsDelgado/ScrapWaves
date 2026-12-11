# Dumpster Fire Windows performance validation

Compare `main` at `a5ffba5` with `performance`. Treat the December 8 capture at `1f36c7b` as historical evidence, not a baseline for this branch.

## Acceptance
- Use a physical Windows laptop at roughly Intel UHD 620-class integrated graphics, 8 GB RAM and SSD, or the reporting player's machine. This is a validation target, not a published minimum spec.
- At **720p Low**, target combat p95 ≤33.3 ms and p99 ≤50 ms, no repeated >100 ms stalls, and no bloat across a 20-minute run. Record cold and warm transition times separately. Record driver, resolution, preset, VSync, power mode and frame cap.
- The non-development Windows player must contain only TitleScreen and GameplayScene. Confirm first-run tutorial, offline launch, defeat, real escape, and return to title. Never use the team's live profile; use a separate Windows test account or machine. For Editor runs, SCRAPWAVES_TEST_SAVE_DIRECTORY isolates the JSON and suppresses online leaderboard uploads; it does not isolate PlayerPrefs.

## Runs
1. Use identical camera routes and run conditions on base and candidate. Capture one non-development run without profiling overhead, then use the matching development player with Unity Profiler (no Deep Profile) for diagnosis.
2. Compare base and candidate at the same output resolution. Isolate 2.0× to 1.0× render scale before the other Low-preset settings. Confirm that haze, terrain/props, pickups, charge telegraphs, weapon effects, boss weak points, rift and UI remain readable.
3. Capture cold Title → Gameplay, first Crafting open, Retry and back-to-title. Record main-thread loading/activation work; an async transition can still have an activation spike.
4. Capture 80%/95% heat, first Overheat wave and end-of-Overheat, grouped kills/mass pickups, holding and sweeping mortar aim, and simultaneous flames and enemy hit feedback.
5. Repeat with a late-cycle 240–300 enemy cap and Advancement 9. Stay in Endless long enough to reach dual bosses; watch peak live enemies, pool ownership, GC, private bytes, GPU time and shared-memory pressure. Repeat each measured phase three times.
6. Inspect CPU Timeline, Rendering/Frame Debugger, present intervals and build packed assets. Use p50/p95/p99, >50/100 ms counts, and memory high-water mark; do not judge by an average alone.

## Cleanup that requires more evidence before changing assets
- Confirm dependencies with AssetDatabase.GetDependencies, dynamic Resources/shader lookups, scene/lightmap binary references and the Windows BuildReport. Quarantine candidate backups, SampleScene-only lightmaps, duplicate bars, source audio masters and unused-looking loop separately. Do not delete terrain, live baked lighting or team source art.
- Measure title/objectives and crafting cold behavior before replacing authored slots. If significant, defer/populate rows progressively while preserving click, hover, focus and controller navigation.
- A/B terrain instancing, extra spotlight shadows, LOD, texture streaming budget and Chaser animation key reduction individually. Preserve silhouettes and charge/dash/recovery timing. Avoid shipping a visual or gameplay change just to satisfy a source-size number.
- Keep QA-only diagnostics and reusable fixtures in source. Isolate destructive settings tests from the team profile and keep screenshots/perf measurements opt-in. Do not delete the coverage wrapped by repeated test doubles.
