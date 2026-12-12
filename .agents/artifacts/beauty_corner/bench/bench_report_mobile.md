# Beauty Corner — Rendering Bench

- **Generated:** 2026-12-11 23:28:39
- **Renderer:** `mobile` / `vulkan` · GPU `Intel(R) Iris(R) Xe Graphics`
- **Window:** (1280, 720) · vsync off · 30 warm-up + 150 measured frames per row, idle interactive scene
- **Startup (`_Ready`):** cavern SDF 817 ms · depth stack 47 ms · look-dev 5 ms · entities 137 ms · **total 1008 ms**

Feature rows are measured with quality **Fast**; Δ GPU is against the Fast baseline.

| Configuration | Frame ms | p95 ms | GPU ms (median) | Δ GPU vs baseline | CPU render ms | Primitives | Draw calls | Objects |
|---|---|---|---|---|---|---|---|---|
| baseline, quality High (original pore normals) | 34.07 | 34.52 | 32.46 | +20.64 | 0.47 | 258,672 | 704 | 1,646 |
| baseline, quality Fast (analytic pore normals) | 14.13 | 14.29 | 11.81 | — | 0.47 | 258,724 | 704 | 1,646 |
| sun shadows off | 13.23 | 13.33 | 11.85 | +0.04 | 0.41 | 135,938 | 550 | 1,503 |
| 3 omni lights off | 13.58 | 21.21 | 11.46 | -0.35 | 0.45 | 258,625 | 700 | 1,632 |
| glow off | 14.16 | 14.29 | 12.92 | +1.11 | 0.45 | 258,645 | 707 | 1,659 |
| fog off | 15.14 | 23.61 | 12.89 | +1.08 | 0.45 | 258,639 | 703 | 1,646 |
| lensing quad hidden | 14.14 | 14.29 | 12.85 | +1.04 | 0.53 | 258,615 | 699 | 1,632 |
| plasma halo+core hidden | 13.93 | 14.19 | 12.73 | +0.92 | 0.57 | 253,877 | 654 | 1,598 |
| motes hidden | 14.14 | 14.29 | 13.02 | +1.21 | 0.58 | 258,097 | 694 | 1,633 |
| x-ray ring hidden | 14.14 | 14.29 | 12.91 | +1.10 | 0.56 | 258,603 | 704 | 1,660 |
| foreground frame hidden | 14.58 | 14.58 | 13.30 | +1.49 | 0.57 | 234,938 | 698 | 1,638 |
| cavern arena hidden | 11.98 | 12.12 | 10.92 | -0.89 | 0.58 | 91,407 | 696 | 1,624 |
| background abyss hidden | 11.38 | 11.67 | 10.36 | -1.45 | 0.57 | 251,436 | 697 | 1,651 |
| microbes + shards hidden | 13.86 | 13.89 | 12.66 | +0.85 | 0.49 | 211,100 | 394 | 1,331 |
| HUD + combat overlay hidden | 13.28 | 13.64 | 13.03 | +1.22 | 0.35 | 245,929 | 329 | 329 |
| 3D scale 0.75 | 10.29 | 10.42 | 9.27 | -2.54 | 0.56 | 258,533 | 700 | 1,641 |
| 3D scale 0.5 | 7.38 | 7.58 | 5.39 | -6.42 | 0.65 | 258,549 | 699 | 1,625 |

| Layer | Triangles |
|---|---|
| ForegroundFrame | 11,836 |
| CavernArena | 83,556 |
| BackgroundAbyss | 3,616 |
| BeautySingularity | 752 |
| MicrobeSystem | 23,728 |
| CombatFeedback | 8 |
