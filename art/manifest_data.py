"""What each asset is, which body it belongs to, and hand-written notes. make_manifest.py turns this into MANIFEST.md."""
AREAS = {1: 'Cellular Matrix', 2: 'Abyssal Biosphere', 3: 'Orbital Grid', 4: 'Star System', 5: 'Galactic Endgame'}

# model file -> (visual id name, number)
IDS = {
    1: {'nutrient_vesicle': ('NutrientVesicle', 1), 'mitochondrion': ('Mitochondrion', 60), 'crawling_mite': ('CrawlingMite', 70),
        'flagellate_swimmer': ('FlagellateSwimmer', 71), 'lysosome': ('Lysosome', 110), 'viral_capsid': ('ViralCapsid', 120)},
    2: {'schooling_krill': ('SchoolingKrill', 10), 'vent_pyrite': ('VentPyrite', 20), 'coral_membrane': ('CoralMembrane', 55), 'armored_isopod': ('ArmoredIsopod', 70),
        'stinging_siphonophore': ('StingingSiphonophore', 130), 'abyssal_behemoth': ('AbyssalBehemoth', 203), 'behemoth_tentacle': ('AbyssalBehemoth limbs', 203), 'containment_drone': ('ContainmentDrone', 204)},
    3: {'orbital_satellite': ('OrbitalSatellite', 30), 'capacitor_cluster': ('CapacitorCluster', 31), 'tectonic_plate': ('TectonicPlateNode', 62), 'magnetic_pylon': ('MagneticPylon', 63),
        'fleet_interceptor': ('DefenseFleetInterceptor', 112), 'emp_mine': ('EmpContainmentMine', 113), 'planetary_aegis_grid': ('PlanetaryAegisGrid', 205), 'orbital_core_reactor': ('OrbitalCoreReactor', 208)},
}

STYLE = 'Reference: area1_targets/flow_isometric_field_target.png. "Use the reference only for camera height, black hole look and rendering finish; completely new layout, no organic tissue. Art style: Dark Bioluminescent Painterly - deep abyss shadows, rich textured brushstrokes, glowing ethereal highlights, oil-painted depth. No text, no UI, no humans."'
TARGETS = [
    (2, "Top-down 2.5D action RPG view of a black hole tearing through a midnight ocean trench, basalt cliffs, glowing coral vaults, black-smoker vents with orange throats, ribbons of tiny krill bending toward it, an armoured isopod clinging to rock, a vast tentacled shape below",
     "Painterly had the most original layout of the six, and its dark water keeps cyan life and orange vents separate beside Area 1."),
    (3, "Top-down 2.5D action RPG view of a black hole above a planet's night side, titanium armour decks, glowing city grids, solar arrays snapping loose, magnetic pylons firing blue beams, small orange interceptors, a giant golden defence ring closing in",
     "Painterly shows the gold ring, blue beams and city lights as three clear colour groups without the flat ink lines that would clash with Area 1."),
    (4, "Top-down 2.5D action RPG view of a black hole inside a star system, cracked iron planet crust with magma veins, looping plasma arches, cratered moons being pulled apart, streams of solar plasma, twin neutron stars joined by a burning bridge",
     "Painterly keeps the crust near black, so magma and the cold blue twin stars carry the picture."),
    (5, "Top-down 2.5D action RPG view of a black hole among galaxies, small spiral galaxies unwinding into it, dark-matter filaments, obsidian citadels and broken Dyson arches, violet and gold nebula light, one colossal rival black hole at the centre",
     "Painterly gives the rival black hole the most weight and leaves true black around it."),
]
# (name, area, id, source, prompt or script, status)
PICTURES = []
NEXT_STEP = ('Finish Area 3 on `art/phase-3-orbital-grid`: time `--capture-area 3` with and without `--no-models`, at least 3 alternating runs each with no other game open, '
             'make mines and interceptors stand out in greyscale, and rerun the captures of the other areas. Then Phase 4, Area 4. Floor, cliff and path textures wait for Phase 6.')
