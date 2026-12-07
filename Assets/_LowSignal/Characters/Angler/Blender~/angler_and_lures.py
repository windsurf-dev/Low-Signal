"""
Builds Low Signal's low-poly angler fish and the two blueprint collectibles, and exports them as FBX for Unity.

    blender --background --python angler_and_lures.py -- <project folder> [<preview folder>]

Writes, under the project's Assets/_LowSignal:
  Characters/Angler/Angler fish.fbx       Body (with eyes and upper teeth), Jaw (lower jaw and teeth, origin at the
                                          hinge), Lure (the stalk, origin at its base) and its child Bulb.
  Items/Blueprint cache/Lure beacon.fbx   A collectible made to look like an angler's lure from a distance: Beacon
                                          (anchor and housing), Stalk (origin at its base) and its child Bulb.
  Items/Blueprint cache/Data case.fbx     A collectible that looks different: a rugged case with a screen.

Models face Blender's -Y with Z up, which arrives in Unity facing +Z with Y up. The angler is one unit long (the body
runs from the lip at y = -0.47 to the tail tip at y = 0.5), so Unity scales it to size; the collectibles are in metres.
The angler's bulb is 0.04 units across its radius: 0.128 m on a 3.2 m fish, the size of the beacon's bulb, so the two
lights look alike. Unity's RoamingFishSetup bakes these meshes into the prefabs. With a preview folder, it also renders
PNG previews of each model there.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PROJECT = ARGS[0] if ARGS else os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", "..", ".."))
PREVIEWS = ARGS[1] if len(ARGS) > 1 else None
ANGLER_FBX = os.path.join(PROJECT, "Assets", "_LowSignal", "Characters", "Angler", "Angler fish.fbx")
BEACON_FBX = os.path.join(PROJECT, "Assets", "_LowSignal", "Items", "Blueprint cache", "Lure beacon.fbx")
CASE_FBX = os.path.join(PROJECT, "Assets", "_LowSignal", "Items", "Blueprint cache", "Data case.fbx")

ANGLER_LENGTH = 3.2  # metres, in Unity; only used to size the beacon's bulb like the angler's
BULB_RADIUS = 0.04   # in angler units


# ---------- Scene and materials ----------

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.objects):
        for item in list(block):
            block.remove(item)


def material(name, colour, emission=None):
    found = bpy.data.materials.get(name)
    if found:
        return found
    made = bpy.data.materials.new(name)
    made.use_nodes = True
    shader = made.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*colour, 1.0)
    shader.inputs["Roughness"].default_value = 0.7
    if emission:
        shader.inputs["Emission Color"].default_value = (*emission, 1.0)
        shader.inputs["Emission Strength"].default_value = 4.0
    # Workbench previews draw this colour.
    made.diffuse_color = (*(emission or colour), 1.0)
    return made


def make_object(name, bm, materials, origin=(0.0, 0.0, 0.0), parent=None):
    """Turns the bmesh (built in world space) into an object whose origin is at `origin`."""
    offset = Vector(origin)
    for vert in bm.verts:
        vert.co -= offset
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for item in materials:
        mesh.materials.append(item)
    for polygon in mesh.polygons:
        polygon.use_smooth = False
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
        obj.location = offset - parent.matrix_world.translation
    else:
        obj.location = offset
    bpy.context.view_layer.update()
    return obj


# ---------- Shapes ----------

def loft(bm, rings, sides, material_index=0, cap_start=True, cap_end=True):
    """A tube through elliptical rings (y, half width, height above, depth below, centre z); the ring starts on top."""
    loops = []
    for y, width, top, bottom, centre in rings:
        loop = []
        for i in range(sides):
            angle = 2.0 * math.pi * i / sides
            up = math.cos(angle)
            loop.append(bm.verts.new((math.sin(angle) * width, y, centre + up * (top if up > 0 else bottom))))
        loops.append(loop)
    for a, b in zip(loops, loops[1:]):
        for i in range(sides):
            face = bm.faces.new((a[i], a[(i + 1) % sides], b[(i + 1) % sides], b[i]))
            face.material_index = material_index
    if cap_start:
        bm.faces.new(list(reversed(loops[0]))).material_index = material_index
    if cap_end:
        bm.faces.new(loops[-1]).material_index = material_index
    return loops


def cone(bm, base, direction, radius, length, material_index, sides=4):
    """A pointed spike, for teeth."""
    axis = Vector(direction).normalized()
    helper = Vector((0.0, 0.0, 1.0)) if abs(axis.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    u = axis.cross(helper).normalized()
    v = axis.cross(u).normalized()
    base = Vector(base)
    ring = [bm.verts.new(base + (u * math.cos(2 * math.pi * i / sides) + v * math.sin(2 * math.pi * i / sides)) * radius)
            for i in range(sides)]
    tip = bm.verts.new(base + axis * length)
    for i in range(sides):
        bm.faces.new((ring[i], ring[(i + 1) % sides], tip)).material_index = material_index
    bm.faces.new(list(reversed(ring))).material_index = material_index


def slab(bm, outline, thickness_axis, thickness, material_index):
    """A thin solid from a flat outline (for fins): the outline pushed out to both sides along the axis."""
    axis = Vector(thickness_axis).normalized() * (thickness * 0.5)
    front = [bm.verts.new(Vector(p) + axis) for p in outline]
    back = [bm.verts.new(Vector(p) - axis) for p in outline]
    bm.faces.new(front).material_index = material_index
    bm.faces.new(list(reversed(back))).material_index = material_index
    count = len(outline)
    for i in range(count):
        j = (i + 1) % count
        bm.faces.new((front[i], back[i], back[j], front[j])).material_index = material_index


def tube(bm, points, radii, sides, material_index):
    """A bent rod through the points, for stalks and handles."""
    points = [Vector(p) for p in points]
    loops = []
    for index, point in enumerate(points):
        before = points[max(index - 1, 0)]
        after = points[min(index + 1, len(points) - 1)]
        axis = (after - before).normalized()
        helper = Vector((1.0, 0.0, 0.0)) if abs(axis.x) < 0.9 else Vector((0.0, 0.0, 1.0))
        u = axis.cross(helper).normalized()
        v = axis.cross(u).normalized()
        radius = radii[index]
        loops.append([bm.verts.new(point + (u * math.cos(2 * math.pi * i / sides) + v * math.sin(2 * math.pi * i / sides)) * radius)
                      for i in range(sides)])
    for a, b in zip(loops, loops[1:]):
        for i in range(sides):
            bm.faces.new((a[i], a[(i + 1) % sides], b[(i + 1) % sides], b[i])).material_index = material_index
    bm.faces.new(list(reversed(loops[0]))).material_index = material_index
    bm.faces.new(loops[-1]).material_index = material_index


def ball(bm, centre, radius, material_index, subdivisions=1):
    made = bmesh.ops.create_icosphere(bm, subdivisions=subdivisions, radius=radius)
    for vert in made["verts"]:
        vert.co += Vector(centre)
    for face in {f for v in made["verts"] for f in v.link_faces}:
        face.material_index = material_index


def box(bm, centre, size, material_index, bevel=0.0):
    made = bmesh.ops.create_cube(bm, size=1.0)
    verts = made["verts"]
    for vert in verts:
        vert.co = Vector((vert.co.x * size[0], vert.co.y * size[1], vert.co.z * size[2])) + Vector(centre)
    faces = {f for v in verts for f in v.link_faces}
    for face in faces:
        face.material_index = material_index
    if bevel > 0:
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=verts + edges, offset=bevel, segments=1, affect='EDGES')


def cylinder(bm, centre, radius, depth, sides, material_index):
    made = bmesh.ops.create_cone(bm, cap_ends=True, segments=sides, radius1=radius, radius2=radius, depth=depth)
    for vert in made["verts"]:
        vert.co += Vector(centre)
    for face in {f for v in made["verts"] for f in v.link_faces}:
        face.material_index = material_index


# ---------- Angler fish ----------

LURE_BASE = (0.0, -0.28, 0.24)
LURE_PATH = [LURE_BASE, (0.0, -0.31, 0.37), (0.0, -0.40, 0.47), (0.0, -0.52, 0.50), (0.0, -0.62, 0.45), (0.0, -0.67, 0.37)]
BULB_CENTRE = (0.0, -0.68, 0.33)
JAW_HINGE = (0.0, -0.15, -0.09)


def build_angler():
    skin = material("Angler skin", (0.12, 0.13, 0.15))
    teeth = material("Angler teeth", (0.85, 0.82, 0.72))
    eye = material("Angler eye", (0.02, 0.02, 0.02))
    bulb_material = material("Lure bulb", (0.5, 1.0, 0.9), emission=(0.5, 1.0, 0.9))

    # Body: a huge round head with an underslung mouth, tapering to a thin tail. Head forward (-Y).
    bm = bmesh.new()
    loft(bm, [
        (-0.47, 0.13, 0.05, 0.03, 0.03),   # upper lip
        (-0.42, 0.23, 0.13, 0.05, 0.03),
        (-0.32, 0.29, 0.22, 0.09, 0.03),   # brow
        (-0.18, 0.31, 0.25, 0.19, 0.01),   # widest, behind the jaw hinge
        (-0.04, 0.26, 0.22, 0.20, -0.01),
        (0.08, 0.19, 0.16, 0.15, -0.01),
        (0.18, 0.11, 0.10, 0.09, 0.00),
        (0.26, 0.06, 0.055, 0.05, 0.00),
        (0.31, 0.035, 0.04, 0.035, 0.00),  # tail stalk
    ], sides=10)
    # Tail fan, dorsal and anal fins: thin fins in the middle plane.
    slab(bm, [(0, 0.29, 0.03), (0, 0.42, 0.10), (0, 0.50, 0.15), (0, 0.46, 0.0), (0, 0.50, -0.14), (0, 0.42, -0.09), (0, 0.29, -0.03)],
         (1, 0, 0), 0.012, 0)
    slab(bm, [(0, 0.06, 0.15), (0, 0.13, 0.17), (0, 0.22, 0.10), (0, 0.24, 0.05), (0, 0.15, 0.09)], (1, 0, 0), 0.01, 0)
    slab(bm, [(0, 0.08, -0.14), (0, 0.16, -0.16), (0, 0.23, -0.09), (0, 0.24, -0.04), (0, 0.14, -0.08)], (1, 0, 0), 0.01, 0)
    # Pectoral fins, fanned out and back from the sides behind the head.
    for side in (-1, 1):
        slab(bm, [(side * 0.22, -0.06, -0.04), (side * 0.37, 0.02, -0.12), (side * 0.36, 0.12, -0.10),
                  (side * 0.30, 0.13, -0.06), (side * 0.21, 0.04, -0.03)], (0, 0.25, 1), 0.012, 0)
    # Small dull eyes high on the head.
    for side in (-1, 1):
        ball(bm, (side * 0.205, -0.31, 0.13), 0.026, 2)
    # Upper fangs, hanging from the lip.
    for i, (t, length) in enumerate(zip([-1.0, -0.66, -0.33, 0.0, 0.33, 0.66, 1.0], [0.05, 0.08, 0.06, 0.04, 0.06, 0.08, 0.05])):
        angle = t * 1.15
        base = (math.sin(angle) * 0.17, -0.47 + (1 - math.cos(angle)) * 0.09, 0.01)
        cone(bm, base, (math.sin(angle) * 0.25, -0.35, -1.0), 0.011, length, 1)
    body = make_object("Body", bm, [skin, teeth, eye])

    # Lower jaw: a scoop that juts out beyond the upper lip, lined with long fangs. Origin at the hinge.
    bm = bmesh.new()
    loft(bm, [
        (-0.15, 0.25, 0.04, 0.10, -0.10),
        (-0.30, 0.26, 0.04, 0.09, -0.07),
        (-0.42, 0.21, 0.04, 0.07, -0.035),
        (-0.50, 0.12, 0.03, 0.04, 0.0),
    ], sides=10)
    for i, (t, length) in enumerate(zip([-1.0, -0.7, -0.4, -0.13, 0.13, 0.4, 0.7, 1.0],
                                        [0.06, 0.10, 0.08, 0.12, 0.11, 0.08, 0.10, 0.06])):
        angle = t * 1.1
        base = (math.sin(angle) * 0.17, -0.49 + (1 - math.cos(angle)) * 0.11, 0.025)
        cone(bm, base, (math.sin(angle) * 0.3, -0.25, 1.0), 0.012, length, 1)
    make_object("Jaw", bm, [skin, teeth], origin=JAW_HINGE)

    # The lure: a thin stalk arching forward from the forehead, ending in the glowing bulb.
    bm = bmesh.new()
    tube(bm, LURE_PATH, [0.012, 0.011, 0.01, 0.009, 0.008, 0.007], 5, 0)
    lure = make_object("Lure", bm, [skin], origin=LURE_BASE)
    bm = bmesh.new()
    ball(bm, BULB_CENTRE, BULB_RADIUS, 0, subdivisions=1)
    make_object("Bulb", bm, [bulb_material], origin=BULB_CENTRE, parent=lure)
    return body


# ---------- Collectibles ----------

def build_beacon():
    shell = material("Beacon shell", (0.16, 0.17, 0.18))
    stalk_material = material("Beacon stalk", (0.08, 0.09, 0.1))
    bulb_material = material("Lure bulb", (0.5, 1.0, 0.9), emission=(0.5, 1.0, 0.9))
    bulb_radius = BULB_RADIUS * ANGLER_LENGTH

    # A small anchored beacon: a weighted puck with a housing, its light held up on a stalk bent like a lure's.
    bm = bmesh.new()
    cylinder(bm, (0, 0, 0.05), 0.24, 0.10, 6, 0)
    cylinder(bm, (0, 0, 0.16), 0.11, 0.14, 6, 0)
    box(bm, (0, -0.11, 0.16), (0.08, 0.03, 0.06), 0)
    make_object("Beacon", bm, [shell])

    base = (0.0, 0.0, 0.23)
    path = [base, (0.0, -0.02, 0.55), (0.0, -0.08, 0.90), (0.0, -0.20, 1.18), (0.0, -0.34, 1.30), (0.0, -0.46, 1.27), (0.0, -0.52, 1.18)]
    bm = bmesh.new()
    tube(bm, path, [0.022, 0.02, 0.018, 0.016, 0.014, 0.013, 0.012], 5, 0)
    stalk = make_object("Stalk", bm, [stalk_material], origin=base)
    centre = (0.0, -0.53, 1.18 - bulb_radius * 0.9)
    bm = bmesh.new()
    ball(bm, centre, bulb_radius, 0, subdivisions=1)
    make_object("Bulb", bm, [bulb_material], origin=centre, parent=stalk)


def build_case():
    shell = material("Case shell", (0.55, 0.32, 0.08))
    trim = material("Case trim", (0.08, 0.08, 0.09))
    screen = material("Case screen", (0.15, 0.88, 1.0), emission=(0.15, 0.88, 1.0))

    # A rugged orange data case lying on its side: ribbed, with a handle, latches and a small screen on the front.
    bm = bmesh.new()
    box(bm, (0, 0, 0.21), (0.80, 0.50, 0.40), 0, bevel=0.04)
    box(bm, (0, 0, 0.21), (0.84, 0.54, 0.05), 1, bevel=0.01)          # seam band
    for x in (-0.28, 0.28):
        box(bm, (x, -0.27, 0.27), (0.08, 0.04, 0.10), 1, bevel=0.01)   # latches
    box(bm, (0, -0.255, 0.12), (0.34, 0.02, 0.12), 2)                 # screen
    box(bm, (0.33, -0.255, 0.12), (0.04, 0.02, 0.04), 2)               # status light
    tube(bm, [(-0.16, 0.0, 0.41), (-0.15, 0.0, 0.47), (0.15, 0.0, 0.47), (0.16, 0.0, 0.41)], [0.02] * 4, 5, 1)  # handle
    make_object("Data case", bm, [shell, trim, screen])


# ---------- Export and previews ----------

def export(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=False, object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
        bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False,
        bake_anim=False, use_custom_props=False)
    print("EXPORTED", path)


def render(name, views, focus, distance):
    if not PREVIEWS:
        return
    os.makedirs(PREVIEWS, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.display.shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 640, 480
    world = bpy.data.worlds.new("Preview") if not scene.world else scene.world
    scene.world = world
    world.color = (0.45, 0.5, 0.55)
    camera_data = bpy.data.cameras.new("Preview camera")
    camera_data.lens = 50
    camera = bpy.data.objects.new("Preview camera", camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    focus = Vector(focus)
    for view, direction in views.items():
        camera.location = focus + Vector(direction).normalized() * distance
        camera.rotation_euler = (focus - camera.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(PREVIEWS, f"{name} - {view}.png")
        bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera)


reset()
build_angler()
export(ANGLER_FBX)
render("angler", {"side": (1, 0, 0.05), "front three-quarter": (0.8, -1, 0.35), "top": (0.02, 0.0, 1)}, (0, -0.1, 0.08), 2.6)
jaw = bpy.data.objects["Jaw"]
jaw.rotation_euler.x = math.radians(30)
render("angler", {"jaw open": (0.9, -0.8, 0.2)}, (0, -0.1, 0.05), 2.6)

reset()
build_beacon()
export(BEACON_FBX)
render("beacon", {"side": (1, 0, 0.15), "three-quarter": (0.8, -1, 0.3)}, (0, -0.2, 0.65), 3.6)

reset()
build_case()
export(CASE_FBX)
render("case", {"three-quarter": (0.8, -1, 0.6)}, (0, 0, 0.2), 2.6)
print("MODELS_DONE")
