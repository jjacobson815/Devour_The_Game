# Art manifest

24 of 24 listed assets done. Written by `art/make_manifest.py`; edit `art/manifest_data.py`, not this file.

Models: `blender --background --factory-startup --python art/build_assets.py`. "Blender" rows are shapes written in code, with no generated content. "Flow" rows were made with Google's image model and belong in the Steam AI disclosure.

| Name | Area | Id | Triangles | Source | Prompt or script | Status |
|---|---|---|---|---|---|---|
| viral_capsid | 1 | `ViralCapsid` 120 | 1172 | Blender | `art/area1.py` viral_capsid() | in game |
| lysosome | 1 | `Lysosome` 110 | 2160 | Blender | `art/area1.py` lysosome() | in game |
| nutrient_vesicle | 1 | `NutrientVesicle` 1 | 208 | Blender | `art/area1.py` nutrient_vesicle() | in game |
| mitochondrion | 1 | `Mitochondrion` 60 | 1080 | Blender | `art/area1.py` mitochondrion() | in game |
| crawling_mite_a | 1 | `CrawlingMite` 70 | 1092 | Blender | `art/area1.py` crawling_mite_a() | in game |
| crawling_mite_b | 1 | `CrawlingMite` 70 | 1098 | Blender | `art/area1.py` crawling_mite_b() | in game |
| flagellate_swimmer_a | 1 | `FlagellateSwimmer` 71 | 640 | Blender | `art/area1.py` flagellate_swimmer_a() | in game |
| flagellate_swimmer_b | 1 | `FlagellateSwimmer` 71 | 556 | Blender | `art/area1.py` flagellate_swimmer_b() | in game |
| prop_dna_root_coil | 1 | scenery | 992 | Blender | `art/area1.py` dna_root_coil() | in game |
| prop_cilia_tuft | 1 | scenery | 1240 | Blender | `art/area1.py` cilia_tuft() | in game |
| prop_atp_cluster | 1 | scenery | 848 | Blender | `art/area1.py` atp_cluster() | in game |
| prop_pore_gate | 1 | scenery | 1440 | Blender | `art/area1.py` pore_gate() | in game |
| prop_collagen_bundle | 1 | scenery | 1428 | Blender | `art/area1.py` collagen_bundle() | in game |
| prop_fibril_bridge | 1 | scenery | 892 | Blender | `art/area1.py` fibril_bridge() | in game |
| prop_membrane_curtain | 1 | scenery | 1180 | Blender | `art/area1.py` membrane_curtain() | in game |
| prop_bone_lattice_arch | 1 | scenery | 948 | Blender | `art/area1.py` bone_lattice_arch() | in game |
| prop_spore_pod | 1 | scenery | 1464 | Blender | `art/area1.py` spore_pod() | in game |
| prop_broken_cell_husk | 1 | scenery | 2184 | Blender | `art/area1.py` broken_cell_husk() | in game |
| prop_stalked_anemone | 1 | scenery | 1140 | Blender | `art/area1.py` stalked_anemone() | in game |
| prop_floating_debris | 1 | scenery | 560 | Blender | `art/area1.py` floating_debris() | in game |
| area2_targets/target.png | 2 | style target | - | Flow (Nano Banana 3) | "Top-down 2.5D action RPG view of a black hole tearing through a midnight ocean trench, basalt cliffs, glowing coral vaults, black-smoker vents with orange throats, ribbons of tiny krill bending toward it, an armoured isopod clinging to rock, a vast tentacled shape below." + shared style text below | chosen: Painterly had the most original layout of the six, and its dark water keeps cyan life and orange vents separate beside Area 1. |
| area3_targets/target.png | 3 | style target | - | Flow (Nano Banana 3) | "Top-down 2.5D action RPG view of a black hole above a planet's night side, titanium armour decks, glowing city grids, solar arrays snapping loose, magnetic pylons firing blue beams, small orange interceptors, a giant golden defence ring closing in." + shared style text below | chosen: Painterly shows the gold ring, blue beams and city lights as three clear colour groups without the flat ink lines that would clash with Area 1. |
| area4_targets/target.png | 4 | style target | - | Flow (Nano Banana 3) | "Top-down 2.5D action RPG view of a black hole inside a star system, cracked iron planet crust with magma veins, looping plasma arches, cratered moons being pulled apart, streams of solar plasma, twin neutron stars joined by a burning bridge." + shared style text below | chosen: Painterly keeps the crust near black, so magma and the cold blue twin stars carry the picture. |
| area5_targets/target.png | 5 | style target | - | Flow (Nano Banana 3) | "Top-down 2.5D action RPG view of a black hole among galaxies, small spiral galaxies unwinding into it, dark-matter filaments, obsidian citadels and broken Dyson arches, violet and gold nebula light, one colossal rival black hole at the centre." + shared style text below | chosen: Painterly gives the rival black hole the most weight and leaves true black around it. |

Shared style text for the targets: Reference: area1_targets/flow_isometric_field_target.png. "Use the reference only for camera height, black hole look and rendering finish; completely new layout, no organic tissue. Art style: Dark Bioluminescent Painterly - deep abyss shadows, rich textured brushstrokes, glowing ethereal highlights, oil-painted depth. No text, no UI, no humans."
