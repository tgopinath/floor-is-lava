# Floor Is Lava — volcanic world props (own work, BANIANTREEE).
# Run headless:  Blender -b --factory-startup -P Blender/build_lava.py
# Output: Assets/Art/Textures/FL_Palette.png, Assets/Art/Textures/FL_LavaNoise.png,
#         Assets/Art/Environments/Volcano/*.fbx, Assets/Art/Props/Lava/*.fbx
# Style: flat-colour low poly on one 8x8 palette atlas, matching Knockout King.
# Faces using a glow colour (cracks, lava, embers) go to material slot 1 ("FL_Glow") so Unity can make them emissive.
import bpy, os, math, random
import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
TEX = os.path.join(ROOT, "Assets/Art/Textures")
ENV = os.path.join(ROOT, "Assets/Art/Environments/Volcano")
PROPS = os.path.join(ROOT, "Assets/Art/Props/Lava")

PALETTE = [
    "2E2A2B", "45403F", "6A605B", "9A8F88", "FF7A1A", "FFC23A", "E8452C", "B3261E",
    "C07A3A", "7A4524", "A9B2BA", "5C646C", "F2C12E", "222222", "6E8F3A", "F4F1EA",
]
BASALT, BASALT2, ROCK, ASH, CRACK, LAVAY, LAVAR, EMBER, WOOD, DWOOD, METAL, DMETAL, HAZARD, BLACK, MOSS, WHITE = range(16)
GLOW = {CRACK, LAVAY, LAVAR, EMBER}
GRID = 8
report = {}


# ------------------------------------------------------------------ textures
def make_palette():
    size = 256
    img = bpy.data.images.new("FL_Palette", size, size, alpha=False)
    px = np.zeros((size, size, 4), dtype=np.float32); px[..., 3] = 1
    cell = size // GRID
    for i, hexc in enumerate(PALETTE):
        r, g, b = (int(hexc[k:k + 2], 16) / 255 for k in (0, 2, 4))
        cx, cy = i % GRID, i // GRID
        y0 = size - (cy + 1) * cell  # image origin is bottom-left
        px[y0:y0 + cell, cx * cell:(cx + 1) * cell, :3] = (r, g, b)
    img.pixels = px.ravel().tolist()
    img.filepath_raw = os.path.join(TEX, "FL_Palette.png"); img.file_format = "PNG"; img.save()
    return img

def make_lava_noise():
    """Tileable soft noise for the lava shader (R: large blobs, G: fine detail)."""
    size = 256
    rng = np.random.default_rng(3)
    def tile_noise(scale):
        f = np.fft.fftfreq(size)
        fx, fy = np.meshgrid(f, f)
        r = np.sqrt(fx ** 2 + fy ** 2)
        spec = np.exp(-(r * scale) ** 2) * (rng.normal(size=(size, size)) + 1j * rng.normal(size=(size, size)))
        n = np.real(np.fft.ifft2(spec))
        n = (n - n.min()) / (n.max() - n.min())
        return n
    a, b = tile_noise(14), tile_noise(45)
    img = bpy.data.images.new("FL_LavaNoise", size, size, alpha=False)
    px = np.zeros((size, size, 4), dtype=np.float32)
    px[..., 0] = a; px[..., 1] = b; px[..., 2] = (a * b) ** 0.5; px[..., 3] = 1
    img.pixels = px.ravel().tolist()
    img.filepath_raw = os.path.join(TEX, "FL_LavaNoise.png"); img.file_format = "PNG"; img.save()


# ------------------------------------------------------------------ helpers
def cell_uv(i):
    cx, cy = i % GRID, i // GRID
    return ((cx + 0.5) / GRID, 1.0 - (cy + 0.5) / GRID)

def materials(img):
    out = []
    for name, emit in (("FL_Palette", 0.0), ("FL_Glow", 2.0)):
        m = bpy.data.materials.new(name); m.use_nodes = True
        nt = m.node_tree; bsdf = nt.nodes.get("Principled BSDF")
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = img; t.interpolation = "Closest"
        nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
        if emit:
            nt.links.new(t.outputs["Color"], bsdf.inputs["Emission Color"]); bsdf.inputs["Emission Strength"].default_value = emit
        bsdf.inputs["Roughness"].default_value = 0.85
        out.append(m)
    return out

def colour(o, idx):
    me = o.data
    if not me.uv_layers: me.uv_layers.new(name="UVMap")
    uv = me.uv_layers.active.data; u, v = cell_uv(idx)
    for l in range(len(me.loops)): uv[l].uv = (u, v)
    o["glow"] = idx in GLOW

def prim(kind, idx, loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1), bevel=0.0, **kw):
    ops = {"cube": bpy.ops.mesh.primitive_cube_add, "cyl": bpy.ops.mesh.primitive_cylinder_add,
           "sphere": bpy.ops.mesh.primitive_uv_sphere_add, "ico": bpy.ops.mesh.primitive_ico_sphere_add,
           "cone": bpy.ops.mesh.primitive_cone_add, "torus": bpy.ops.mesh.primitive_torus_add}
    ops[kind](location=loc, rotation=rot, **kw)
    o = bpy.context.active_object; o.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel > 0:
        mod = o.modifiers.new("b", "BEVEL"); mod.width = bevel; mod.segments = 1; mod.limit_method = "ANGLE"
        bpy.ops.object.modifier_apply(modifier=mod.name)
    colour(o, idx)
    return o

def jitter(o, amount, seed):
    """Lumpy rock look: push vertices randomly (keeps faces flat-shaded)."""
    random.seed(seed)
    for v in o.data.vertices:
        v.co.x += random.uniform(-amount, amount); v.co.y += random.uniform(-amount, amount); v.co.z += random.uniform(-amount, amount) * 0.6
    return o

def join(parts, name, origin, mats, parent=None):
    for p in parts:
        p.data.materials.clear(); p.data.materials.append(mats[0]); p.data.materials.append(mats[1])
        mi = 1 if p.get("glow") else 0
        for poly in p.data.polygons: poly.material_index = mi
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts: p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1: bpy.ops.object.join()
    o = bpy.context.active_object; o.name = name; o.data.name = name
    bpy.context.scene.cursor.location = origin
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.shade_flat()
    if parent:
        o.parent = parent; o.matrix_parent_inverse = parent.matrix_world.inverted()
    return o

def root(name):
    bpy.ops.object.empty_add(location=(0, 0, 0)); e = bpy.context.active_object; e.name = name
    return e

def tri_count(objs):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs if o.type == "MESH")

def export(folder, name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(folder, name + ".fbx"), use_selection=True, object_types={"MESH", "EMPTY"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=True,
        path_mode="STRIP", embed_textures=False, add_leaf_bones=False)
    report[name] = tri_count(objs)

def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    img = make_palette()
    return materials(img)


# ------------------------------------------------------------------ assets
os.makedirs(TEX, exist_ok=True); os.makedirs(ENV, exist_ok=True); os.makedirs(PROPS, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
make_lava_noise()

# 1. Volcano: stacked lumpy cones, crater rim, glowing lava pool and streams down the flanks. Base at z=-12, crater at z=16.
M = fresh(); rt = root("FL_Volcano")
parts = []
tiers = [(-12, 11.5, 9.0, 8), (-4, 9.2, 6.6, 8), (4, 6.8, 4.4, 7), (11, 4.6, 3.4, 5)]
for i, (z, r1, r2, d) in enumerate(tiers):
    parts.append(jitter(prim("cone", [BASALT, BASALT2, BASALT, BASALT2][i], loc=(0, 0, z + d / 2), vertices=14, radius1=r1, radius2=r2, depth=d), 0.35, 10 + i))
parts.append(jitter(prim("torus", ROCK, loc=(0, 0, 16.0), major_radius=3.3, minor_radius=0.7, major_segments=14, minor_segments=5), 0.2, 20))
parts.append(prim("cyl", LAVAY, loc=(0, 0, 15.6), vertices=14, radius=2.9, depth=0.3))
random.seed(5)
for k in range(5):  # lava streams: slanted glowing ribbons following the slope
    a = k / 5 * 2 * math.pi + random.uniform(-0.2, 0.2)
    for seg, (z0, z1, ra, rb) in enumerate([(15.5, 8, 3.5, 5.4), (8, 0, 5.4, 7.3), (0, -8, 7.3, 9.6)]):
        zm = (z0 + z1) / 2; rm = (ra + rb) / 2 - 0.05
        length = math.hypot(z0 - z1, rb - ra)
        tilt = math.atan2(rb - ra, z0 - z1)
        o = prim("cube", LAVAR if seg else LAVAY, loc=(math.cos(a) * rm, math.sin(a) * rm, zm),
                 rot=(0, -tilt, a), scale=(0.3, 0.7 - seg * 0.1, length / 2 + 0.3))
        parts.append(o)
for k in range(8):  # boulders around the base
    a = k / 8 * 2 * math.pi
    parts.append(jitter(prim("ico", ROCK, loc=(math.cos(a) * 11.5, math.sin(a) * 11.5, -10.5), subdivisions=1, radius=1.6), 0.3, 30 + k))
o = join(parts, "Volcano", (0, 0, 0), M, rt)
export(ENV, "FL_Volcano", [rt, o])

# 2. Volcanic floating islands: basalt top (walking surface at z=0) with glowing cracks, rocky underside with lava drips.
def island(name, r, seed):
    M = fresh(); rt = root(name); random.seed(seed)
    parts = [prim("cyl", BASALT2, loc=(0, 0, -0.3), vertices=12, radius=r, depth=0.6),
             prim("cyl", BASALT, loc=(0, 0, -0.75), vertices=12, radius=r * 1.03, depth=0.3),
             jitter(prim("cone", ROCK, loc=(0, 0, -0.9 - r * 0.5), rot=(math.pi, 0, 0), vertices=12, radius1=r * 0.98, radius2=r * 0.12, depth=r), 0.25, seed)]
    for k in range(3):  # glowing cracks on the top (flush, walkable)
        a = random.uniform(0, math.pi)
        parts.append(prim("cube", CRACK, loc=(random.uniform(-r, r) * 0.3, random.uniform(-r, r) * 0.3, 0.005), rot=(0, 0, a), scale=(r * 0.45, 0.06, 0.01)))
    for k in range(7):  # rim boulders
        a = k / 7 * 2 * math.pi + random.uniform(-0.25, 0.25)
        parts.append(jitter(prim("ico", random.choice([BASALT, ROCK]), loc=(math.cos(a) * r, math.sin(a) * r, -0.7), subdivisions=1, radius=0.55), 0.12, seed + k))
    for k in range(3):  # lava drips under the island
        a = random.uniform(0, 2 * math.pi); rr = r * random.uniform(0.2, 0.5)
        parts.append(prim("cone", LAVAR, loc=(math.cos(a) * rr, math.sin(a) * rr, -1.2 - r * 0.55), rot=(math.pi, 0, 0), vertices=6, radius1=0.25, radius2=0.02, depth=1.2))
    o = join(parts, "Island", (0, 0, 0), M, rt)
    export(ENV, name, [rt, o])

island("FL_Island_L", 5.0, 1)
island("FL_Island_M", 4.0, 2)
island("FL_Island_S", 2.6, 3)

# 3. Floating stone step: small slab (top z=0), radius 1.8
M = fresh(); rt = root("FL_StoneStep")
parts = [jitter(prim("cyl", ROCK, loc=(0, 0, -0.25), vertices=9, radius=1.8, depth=0.5), 0.05, 40),
         jitter(prim("cone", BASALT2, loc=(0, 0, -0.9), rot=(math.pi, 0, 0), vertices=9, radius1=1.7, radius2=0.2, depth=0.9), 0.08, 41),
         prim("cube", CRACK, loc=(0.2, 0, 0.005), rot=(0, 0, 0.6), scale=(1.0, 0.05, 0.01))]
o = join(parts, "Step", (0, 0, 0), M, rt); export(PROPS, "FL_StoneStep", [rt, o])

# 4. Wooden raft platform 3.6 x 3.6 (top z=0) with corner posts
M = fresh(); rt = root("FL_WoodPlatform"); parts = []
for k in range(6):
    parts.append(prim("cube", WOOD if k % 2 == 0 else DWOOD, loc=(-1.5 + k * 0.6, 0, -0.12), rot=(0, 0, random.uniform(-0.03, 0.03)), scale=(0.28, 1.8, 0.12), bevel=0.03))
for sy in (-1.3, 1.3):
    parts.append(prim("cube", DWOOD, loc=(0, sy, -0.3), scale=(1.85, 0.1, 0.08)))
for sx in (-1.7, 1.7):
    for sy in (-1.7, 1.7):
        parts.append(prim("cyl", DWOOD, loc=(sx, sy, 0.15), vertices=6, radius=0.1, depth=0.7))
o = join(parts, "Raft", (0, 0, 0), M, rt); export(PROPS, "FL_WoodPlatform", [rt, o])

# 5. Metal platform 4 x 4 (top z=0): riveted plate with hazard-stripe edges
M = fresh(); rt = root("FL_MetalPlatform")
parts = [prim("cube", METAL, loc=(0, 0, -0.15), scale=(2, 2, 0.15), bevel=0.04),
         prim("cube", DMETAL, loc=(0, 0, -0.45), scale=(1.7, 1.7, 0.15))]
for k in range(8):
    c = HAZARD if k % 2 == 0 else BLACK
    t = -1.75 + k * 0.5
    parts.append(prim("cube", c, loc=(t, -1.9, 0.01), scale=(0.25, 0.1, 0.02)))
    parts.append(prim("cube", c, loc=(t, 1.9, 0.01), scale=(0.25, 0.1, 0.02)))
for sx in (-1.6, 1.6):
    for sy in (-1.6, 1.6):
        parts.append(prim("cyl", DMETAL, loc=(sx, sy, 0.01), vertices=6, radius=0.09, depth=0.04))
parts.append(prim("cyl", EMBER, loc=(0, 0, -0.65), vertices=8, radius=0.5, depth=0.2))  # glowing thruster underneath
o = join(parts, "Plate", (0, 0, 0), M, rt); export(PROPS, "FL_MetalPlatform", [rt, o])

# 6. Cracked collapsing tile 2.2 x 2.2 (top z=0)
M = fresh(); rt = root("FL_CrackedTile")
parts = [jitter(prim("cube", ASH, loc=(0, 0, -0.25), scale=(1.1, 1.1, 0.25), bevel=0.05), 0.03, 50),
         jitter(prim("cone", BASALT2, loc=(0, 0, -0.85), rot=(math.pi, 0, 0), vertices=6, radius1=1.0, radius2=0.15, depth=0.8), 0.05, 51),
         prim("cube", CRACK, loc=(0, 0, 0.005), rot=(0, 0, 0.5), scale=(1.0, 0.05, 0.01)),
         prim("cube", CRACK, loc=(0.3, 0.2, 0.005), rot=(0, 0, -0.9), scale=(0.6, 0.04, 0.01))]
o = join(parts, "Tile", (0, 0, 0), M, rt); export(PROPS, "FL_CrackedTile", [rt, o])

# 7. Fireball: glowing core with dark crust chunks (pivot at centre)
M = fresh(); rt = root("FL_Fireball")
parts = [prim("ico", LAVAY, subdivisions=2, radius=0.55)]
random.seed(60)
for k in range(6):
    v = [random.uniform(-1, 1) for _ in range(3)]; n = math.sqrt(sum(x * x for x in v)); v = [x / n * 0.5 for x in v]
    parts.append(jitter(prim("ico", BASALT, loc=v, subdivisions=1, radius=0.22), 0.04, 61 + k))
o = join(parts, "Fireball", (0, 0, 0), M, rt); export(PROPS, "FL_Fireball", [rt, o])

# 8. Falling boulder (pivot at centre)
M = fresh(); rt = root("FL_Boulder")
o = join([jitter(prim("ico", ROCK, subdivisions=1, radius=0.9), 0.15, 70), prim("cube", CRACK, loc=(0, -0.62, 0.1), rot=(0.3, 0, 0.4), scale=(0.5, 0.04, 0.04))],
         "Boulder", (0, 0, 0), M, rt)
export(PROPS, "FL_Boulder", [rt, o])

# 9. Warning ring (flat, glowing) radius 1.6
M = fresh(); rt = root("FL_WarningRing")
o = join([prim("torus", LAVAY, major_radius=1.6, minor_radius=0.08, major_segments=24, minor_segments=4, scale=(1, 1, 0.3))], "Ring", (0, 0, 0), M, rt)
export(PROPS, "FL_WarningRing", [rt, o])

# 10. Lava fall: curved vertical sheet with real 0..1 UVs (V runs down) for the scrolling lava shader. 3 m wide, 12 m tall.
bpy.ops.wm.read_factory_settings(use_empty=True)
rt = root("FL_LavaFall")
bpy.ops.mesh.primitive_grid_add(x_subdivisions=4, y_subdivisions=8, size=1)
g = bpy.context.active_object
for v in g.data.vertices:
    u, w = v.co.x + 0.5, v.co.y + 0.5          # 0..1
    v.co.x = (u - 0.5) * 3.0
    v.co.z = -w * 12.0
    v.co.y = 0.6 * (w ** 2) + 0.25 * math.sin(u * math.pi)   # bows outward as it falls
uvl = g.data.uv_layers.active.data
for poly in g.data.polygons:
    for li in poly.loop_indices:
        co = g.data.vertices[g.data.loops[li].vertex_index].co
        uvl[li].uv = ((co.x / 3.0) + 0.5, 1 + co.z / 12.0)
g.name = "Fall"; g.data.name = "Fall"; g.parent = rt
bpy.ops.object.shade_smooth()
export(ENV, "FL_LavaFall", [rt, g])

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "Blender/lava_last.blend"))
print("FL_REPORT", report)
