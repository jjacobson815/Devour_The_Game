# Art manifest

68 of 68 listed assets done. Written by `art/make_manifest.py`; edit `art/manifest_data.py`, not this file.

Models: `blender --background --factory-startup --python art/build_assets.py`. "Blender" rows are shapes written in code, with no generated content. "Flow" rows were made with Google's image model and belong in the Steam AI disclosure.

**Next step:** Finish Area 3 on `art/phase-3-orbital-grid`: time `--capture-area 3` with and without `--no-models`, at least 3 alternating runs each with no other game open, make mines and interceptors stand out in greyscale, and rerun the captures of the other areas. Then Phase 4, Area 4. Floor, cliff and path textures wait for Phase 6.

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
| schooling_krill_a | 2 | `SchoolingKrill` 10 | 156 | Blender | `art/area2.py` schooling_krill_a() | in game |
| schooling_krill_b | 2 | `SchoolingKrill` 10 | 156 | Blender | `art/area2.py` schooling_krill_b() | in game |
| schooling_krill_c | 2 | `SchoolingKrill` 10 | 130 | Blender | `art/area2.py` schooling_krill_c() | in game |
| vent_pyrite | 2 | `VentPyrite` 20 | 820 | Blender | `art/area2.py` vent_pyrite() | in game |
| coral_membrane_a | 2 | `CoralMembrane` 55 | 644 | Blender | `art/area2.py` coral_membrane_a() | in game |
| coral_membrane_b | 2 | `CoralMembrane` 55 | 782 | Blender | `art/area2.py` coral_membrane_b() | in game |
| coral_membrane_c | 2 | `CoralMembrane` 55 | 720 | Blender | `art/area2.py` coral_membrane_c() | in game |
| armored_isopod | 2 | `ArmoredIsopod` 70 | 1192 | Blender | `art/area2.py` armored_isopod() | in game |
| stinging_siphonophore | 2 | `StingingSiphonophore` 130 | 2740 | Blender | `art/area2.py` stinging_siphonophore() | in game |
| abyssal_behemoth | 2 | `AbyssalBehemoth` 203 | 14216 | Blender | `art/area2.py` abyssal_behemoth() | in game |
| containment_drone | 2 | `ContainmentDrone` 204 | 11904 | Blender | `art/area2.py` containment_drone() | in game |
| behemoth_tentacle | 2 | `AbyssalBehemoth limbs` 203 | 800 | Blender | `art/area2.py` behemoth_tentacle() | in game |
| vent_smoker | 2 | scenery | 2694 | Blender | `art/area2.py` vent_smoker() | in game |
| prop_whale_bone_arch | 2 | scenery | 1640 | Blender | `art/area2.py` prop_whale_bone_arch() | in game |
| prop_crinoid_garden | 2 | scenery | 1650 | Blender | `art/area2.py` prop_crinoid_garden() | in game |
| prop_brine_fall | 2 | scenery | 680 | Blender | `art/area2.py` prop_brine_fall() | in game |
| prop_barnacle_cluster | 2 | scenery | 1234 | Blender | `art/area2.py` prop_barnacle_cluster() | in game |
| prop_basalt_columns | 2 | scenery | 1264 | Blender | `art/area2.py` prop_basalt_columns() | in game |
| prop_ammonite_steps | 2 | scenery | 1272 | Blender | `art/area2.py` prop_ammonite_steps() | in game |
| prop_sunken_probe | 2 | scenery | 2124 | Blender | `art/area2.py` prop_sunken_probe() | in game |
| wall_a | 2 | scenery | 1120 | Blender | `art/area2.py` wall_a() | in game |
| wall_b | 2 | scenery | 1120 | Blender | `art/area2.py` wall_b() | in game |
| wall_weak | 2 | scenery | 1120 | Blender | `art/area2.py` wall_weak() | in game |
| orbital_satellite_a | 3 | `OrbitalSatellite` 30 | 76 | Blender | `art/area3.py` orbital_satellite_a() | in game |
| orbital_satellite_b | 3 | `OrbitalSatellite` 30 | 72 | Blender | `art/area3.py` orbital_satellite_b() | in game |
| orbital_satellite_c | 3 | `OrbitalSatellite` 30 | 54 | Blender | `art/area3.py` orbital_satellite_c() | in game |
| capacitor_cluster | 3 | `CapacitorCluster` 31 | 196 | Blender | `art/area3.py` capacitor_cluster() | in game |
| tectonic_plate_a | 3 | `TectonicPlateNode` 62 | 336 | Blender | `art/area3.py` tectonic_plate_a() | in game |
| tectonic_plate_b | 3 | `TectonicPlateNode` 62 | 384 | Blender | `art/area3.py` tectonic_plate_b() | in game |
| magnetic_pylon | 3 | `MagneticPylon` 63 | 1146 | Blender | `art/area3.py` magnetic_pylon() | in game |
| fleet_interceptor | 3 | `DefenseFleetInterceptor` 112 | 944 | Blender | `art/area3.py` fleet_interceptor() | in game |
| emp_mine | 3 | `EmpContainmentMine` 113 | 2612 | Blender | `art/area3.py` emp_mine() | in game |
| planetary_aegis_grid | 3 | `PlanetaryAegisGrid` 205 | 15032 | Blender | `art/area3.py` planetary_aegis_grid() | in game |
| orbital_core_reactor | 3 | `OrbitalCoreReactor` 208 | 8600 | Blender | `art/area3.py` orbital_core_reactor() | in game |
| prop_solar_array | 3 | scenery | 768 | Blender | `art/area3.py` prop_solar_array() | in game |
| prop_control_tower | 3 | scenery | 1140 | Blender | `art/area3.py` prop_control_tower() | in game |
| prop_city_block | 3 | scenery | 820 | Blender | `art/area3.py` prop_city_block() | in game |
| prop_pipe_run | 3 | scenery | 636 | Blender | `art/area3.py` prop_pipe_run() | in game |
| prop_antenna_farm | 3 | scenery | 1004 | Blender | `art/area3.py` prop_antenna_farm() | in game |
| prop_docking_arm | 3 | scenery | 756 | Blender | `art/area3.py` prop_docking_arm() | in game |
| prop_shuttle_wreck | 3 | scenery | 848 | Blender | `art/area3.py` prop_shuttle_wreck() | in game |
| wall_a | 3 | scenery | 932 | Blender | `art/area3.py` wall_a() | in game |
| wall_b | 3 | scenery | 932 | Blender | `art/area3.py` wall_b() | in game |
| wall_weak | 3 | scenery | 904 | Blender | `art/area3.py` wall_weak() | in game |
| area2_targets/target.png | 2 | style target | - | Flow (Nano Banana 3) | "Top-down 2.5D action RPG view of a black hole tearing through a midnight ocean trench, basalt cliffs, glowing coral vaults, black-smoker vents with orange throats, ribbons of tiny krill bending toward it, an armoured isopod clinging to rock, a vast tentacled shape below." + shared style text below | chosen: Painterly had the most original layout of the six, and its dark water keeps cyan life and orange vents separate beside Area 1. |
| area3_targets/target.png | 3 | style target | - | Flow (Nano Banana 3) | "Top-down 2.5D action RPG view of a black hole above a planet's night side, titanium armour decks, glowing city grids, solar arrays snapping loose, magnetic pylons firing blue beams, small orange interceptors, a giant golden defence ring closing in." + shared style text below | chosen: Painterly shows the gold ring, blue beams and city lights as three clear colour groups without the flat ink lines that would clash with Area 1. |
| area4_targets/target.png | 4 | style target | - | Flow (Nano Banana 3) | "Top-down 2.5D action RPG view of a black hole inside a star system, cracked iron planet crust with magma veins, looping plasma arches, cratered moons being pulled apart, streams of solar plasma, twin neutron stars joined by a burning bridge." + shared style text below | chosen: Painterly keeps the crust near black, so magma and the cold blue twin stars carry the picture. |
| area5_targets/target.png | 5 | style target | - | Flow (Nano Banana 3) | "Top-down 2.5D action RPG view of a black hole among galaxies, small spiral galaxies unwinding into it, dark-matter filaments, obsidian citadels and broken Dyson arches, violet and gold nebula light, one colossal rival black hole at the centre." + shared style text below | chosen: Painterly gives the rival black hole the most weight and leaves true black around it. |

Shared style text for the targets: Reference: area1_targets/flow_isometric_field_target.png. "Use the reference only for camera height, black hole look and rendering finish; completely new layout, no organic tissue. Art style: Dark Bioluminescent Painterly - deep abyss shadows, rich textured brushstrokes, glowing ethereal highlights, oil-painted depth. No text, no UI, no humans."
