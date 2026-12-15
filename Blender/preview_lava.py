# Renders Documentation/Screenshots/lava_assets_blender.png: all Floor Is Lava props side by side.
import bpy, os, math
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
bpy.ops.wm.read_factory_settings(use_empty=True)
img = bpy.data.images.load(os.path.join(ROOT, "Assets/Art/Textures/FL_Palette.png"))
def mat(name, emit):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = img; t.interpolation = "Closest"
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    if emit: nt.links.new(t.outputs["Color"], b.inputs["Emission Color"]); b.inputs["Emission Strength"].default_value = 3
    b.inputs["Roughness"].default_value = 0.85
    return m
pal, glow = mat("p", 0), mat("g", 1)
items = [("Environments/Volcano/FL_Volcano", (0, 0, 0), 1.0), ("Environments/Volcano/FL_Island_L", (-22, -4, 0), 1),
         ("Environments/Volcano/FL_Island_M", (-14, -14, 2), 1), ("Environments/Volcano/FL_Island_S", (16, -10, 3), 1),
         ("Props/Lava/FL_StoneStep", (10, -17, 1), 1), ("Props/Lava/FL_WoodPlatform", (4, -21, 0), 1),
         ("Props/Lava/FL_MetalPlatform", (-4, -22, 1.5), 1), ("Props/Lava/FL_CrackedTile", (15, -18, 0), 1),
         ("Props/Lava/FL_Fireball", (8, -12, 9), 1.5), ("Props/Lava/FL_Boulder", (-7, -14, 8), 1.2),
         ("Props/Lava/FL_WarningRing", (4, -21, 0.05), 1)]
for path, loc, s in items:
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(ROOT, "Assets/Art", path + ".fbx"))
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        if o.parent is None: o.location = loc; o.scale = (s, s, s)
        if o.type == "MESH":
            for i, slot in enumerate(o.material_slots): slot.material = glow if i == 1 else pal
# lava sea
bpy.ops.mesh.primitive_plane_add(size=120, location=(0, 0, -3))
lava = bpy.data.materials.new("lava"); lava.use_nodes = True; b = lava.node_tree.nodes["Principled BSDF"]
b.inputs["Base Color"].default_value = (1, 0.25, 0.03, 1); b.inputs["Emission Color"].default_value = (1, 0.3, 0.02, 1); b.inputs["Emission Strength"].default_value = 2
bpy.context.active_object.data.materials.append(lava)
w = bpy.data.worlds.new("w"); bpy.context.scene.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.32, 0.25, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.8
bpy.ops.object.light_add(type="SUN", rotation=(math.radians(50), 0, math.radians(-30))); bpy.context.active_object.data.energy = 3.5
bpy.ops.object.camera_add(location=(30, -48, 26)); cam = bpy.context.active_object
cam.rotation_euler = (math.radians(66), 0, math.radians(30)); cam.data.lens = 32
bpy.context.scene.camera = cam
sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 1600; sc.render.resolution_y = 900
sc.render.filepath = os.path.join(ROOT, "Documentation/Screenshots/lava_assets_blender.png")
bpy.ops.render.render(write_still=True)
