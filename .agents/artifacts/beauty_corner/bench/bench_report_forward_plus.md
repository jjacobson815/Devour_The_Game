# Beauty Corner — Rendering Bench

- **Generated:** 2026-12-11 23:27:37
- **Renderer:** `forward_plus` / `vulkan` · GPU `Intel(R) Iris(R) Xe Graphics`
- **Window:** (1280, 720) · vsync off · 30 warm-up + 150 measured frames per row, idle interactive scene
- **Startup (`_Ready`):** cavern SDF 777 ms · depth stack 38 ms · look-dev 4 ms · entities 95 ms · **total 917 ms**

Feature rows are measured with quality **Fast**; Δ GPU is against the Fast baseline.

| Configuration | Frame ms | p95 ms | GPU ms (median) | Δ GPU vs baseline | CPU render ms | Primitives | Draw calls | Objects |
|---|---|---|---|---|---|---|---|---|
| baseline, quality High (original pore normals) | 41.59 | 41.67 | 40.13 | +23.30 | 0.47 | 258,672 | 487 | 1,640 |
| baseline, quality Fast (analytic pore normals) | 18.09 | 18.33 | 16.83 | — | 0.48 | 258,652 | 489 | 1,649 |
| sun shadows off | 17.13 | 17.50 | 15.81 | -1.02 | 0.44 | 135,905 | 435 | 1,474 |
| 3 omni lights off | 16.37 | 16.67 | 15.14 | -1.69 | 0.47 | 258,677 | 492 | 1,659 |
| glow off | 17.47 | 18.06 | 16.06 | -0.77 | 0.47 | 258,597 | 484 | 1,635 |
| fog off | 18.05 | 18.06 | 16.74 | -0.10 | 0.47 | 256,481 | 478 | 1,631 |
| lensing quad hidden | 17.77 | 18.06 | 16.50 | -0.33 | 0.46 | 257,282 | 471 | 1,611 |
| plasma halo+core hidden | 17.93 | 18.06 | 16.57 | -0.27 | 0.48 | 258,614 | 488 | 1,655 |
| motes hidden | 18.21 | 18.33 | 16.81 | -0.03 | 0.48 | 258,231 | 484 | 1,638 |
| x-ray ring hidden | 17.93 | 18.06 | 16.65 | -0.18 | 0.48 | 258,597 | 488 | 1,647 |
| foreground frame hidden | 18.59 | 18.75 | 17.17 | +0.34 | 0.48 | 234,894 | 481 | 1,633 |
| cavern arena hidden | 14.96 | 15.00 | 13.83 | -3.00 | 0.47 | 91,428 | 480 | 1,627 |
| background abyss hidden | 14.62 | 14.81 | 12.25 | -4.58 | 0.47 | 251,328 | 472 | 1,614 |
| microbes + shards hidden | 17.75 | 18.06 | 16.39 | -0.44 | 0.43 | 210,911 | 386 | 1,375 |
| HUD + combat overlay hidden | 17.21 | 17.77 | 16.82 | -0.01 | 0.40 | 245,937 | 113 | 325 |
| 3D scale 0.75 | 12.71 | 12.96 | 11.58 | -5.25 | 0.50 | 258,483 | 475 | 1,602 |
| 3D scale 0.5 | 8.50 | 9.05 | 7.60 | -9.24 | 0.56 | 258,574 | 481 | 1,644 |

| Layer | Triangles |
|---|---|
| ForegroundFrame | 11,836 |
| CavernArena | 83,556 |
| BackgroundAbyss | 3,616 |
| BeautySingularity | 752 |
| MicrobeSystem | 23,728 |
| CombatFeedback | 8 |
