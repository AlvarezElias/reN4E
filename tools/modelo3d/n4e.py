"""Builds the MiraBox N4E model and exports it as GLB, optionally rendering views.

blender --background --factory-startup --python-exit-code 1 --python tools/modelo3d/n4e.py -- \
    [--glb OUT.glb] [--render OUT.png --view VIEW] [--tiles DIR] [--camera FILE.json]

Units are centimetres while modelling; the GLB is exported in metres. Sizes come from photos of the
real device (see docs/modelo-3d.md). Panel coordinates: u to the right, v up the face, w out of it.
"""
import argparse
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

parser = argparse.ArgumentParser()
parser.add_argument("--glb")
parser.add_argument("--render")
parser.add_argument("--view", default="hero")
parser.add_argument("--tiles", help="Folder with key_1_1.png and zone_1.png, used only for renders")
parser.add_argument("--camera", help="JSON with f, R, eye and size, to match a photo")
parser.add_argument("--samples", type=int, default=64)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else [])

# Panel
WIDTH, LENGTH, CORNER = 13.3, 12.05, 1.0
SEAM, SIDE, BACK, BACK_INSET = -0.82, -1.27, -1.93, 0.65
STEP_V, STEP_W = 2.98, -0.2
TILT, PANEL_Y, PANEL_Z = math.radians(48.4), -0.22, 1.58
# Controls
KEY_PITCH, KEY_ROWS = 2.23, (9.66, 7.38)
KEY_W, KEY_H, KEY_R, KEY_TOP = 1.9, 1.96, 0.27, 0.2
KEY_SCREEN = 1.5
GLASS = (-5.82, 3.44, 5.82, 6.21)
STRIP = (-5.28, 4.22, 5.28, 5.88)
KNOBS_U, KNOB_V = (-4.32, -1.44, 1.44, 4.32), 1.46
# Base
BASE_W, BASE_FRONT, BASE_BACK, BASE_TOP, BASE_LIP = 13.1, 1.42, 10.46, 1.68, 0.7
HINGE_Y, HINGE_Z, HINGE_R, HINGE_HALF, HINGE_SEAM = 2.5, 1.3, 0.68, 6.45, 5.25

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def material(name, color, roughness, metallic=0.0, alpha=1.0, coat=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Coat Weight"].default_value = coat
    if alpha < 1:
        bsdf.inputs["Alpha"].default_value = alpha
        mat.surface_render_method = "BLENDED"
    return mat


BODY = material("Body", (0.017, 0.017, 0.019), 0.58)
WELL = material("Well", (0.003, 0.003, 0.004), 0.6)
CAP = material("KeyCap", (0.008, 0.008, 0.01), 0.12)
GLASS_MAT = material("Glass", (0.004, 0.004, 0.005), 0.08)
CLEAR = material("KeyGlass", (0, 0, 0), 0.04, alpha=0.05)
SCREEN = material("Screen", (0, 0, 0), 0.45)
KNOB = material("Knob", (0.02, 0.02, 0.022), 0.3, 0.85)
KNOB_TOP = material("KnobTop", (1, 1, 1), 0.34, 0.9)
PORT = material("Port", (0.05, 0.05, 0.055), 0.4, 0.6)
MARK = material("Mark", (0.32, 0.32, 0.34), 0.6)
USB3 = material("Usb3", (0.01, 0.09, 0.32), 0.45)
CABLE = material("Cable", (0.03, 0.03, 0.034), 0.5)


def brushed_metal():
    """Turned aluminium: soft bright wedges around the centre plus fine rings."""
    size = 256
    y, x = np.mgrid[0:size, 0:size] / (size - 1) * 2 - 1
    angle, radius = np.arctan2(y, x), np.hypot(x, y)
    value = 0.10 + 0.32 * np.abs(np.cos(angle - 0.9)) ** 14 + 0.10 * np.abs(np.sin(angle - 0.6)) ** 10
    value *= 1 + 0.10 * np.sin(radius * 150)
    pixels = np.ones((size, size, 4), dtype=np.float32)
    pixels[..., :3] = np.clip(value, 0, 1)[..., None]
    image = bpy.data.images.new("KnobTop", size, size)
    image.pixels.foreach_set(pixels.ravel())
    image.pack()
    node = KNOB_TOP.node_tree.nodes.new("ShaderNodeTexImage")
    node.image = image
    KNOB_TOP.node_tree.links.new(node.outputs["Color"], KNOB_TOP.node_tree.nodes["Principled BSDF"].inputs["Base Color"])


brushed_metal()


def empty(name, parent=None, location=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    obj.location = location
    obj.parent = parent
    scene.collection.objects.link(obj)
    return obj


def add(name, mesh, parent=None, location=(0, 0, 0)):
    obj = bpy.data.objects.new(name, mesh)
    obj.location = location
    obj.parent = parent
    scene.collection.objects.link(obj)
    return obj


def make_mesh(name, verts, faces, mat):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(v) for v in verts], [], faces)
    mesh.materials.append(mat)
    mesh.validate()
    return mesh


def rounded(x0, y0, x1, y1, r, steps=14):
    points = []
    for cx, cy, start in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180), (x1 - r, y0 + r, 270)):
        for i in range(steps + 1):
            a = math.radians(start + 90 * i / steps)
            points.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return points


def clip(points, v, above):
    """Keeps the part of a convex outline on one side of a horizontal line."""
    inside = lambda p: p[1] >= v if above else p[1] <= v
    out = []
    for a, b in zip(points, points[1:] + points[:1]):
        if inside(a):
            out.append(a)
        if inside(a) != inside(b):
            t = (v - a[1]) / (b[1] - a[1])
            out.append((a[0] + t * (b[0] - a[0]), v))
    return out


def loft(rings):
    """Closed solid from outlines with the same number of points, listed bottom to top."""
    n = len(rings[0][0])
    verts = [(x, y, z) for outline, z in rings for x, y in outline]
    faces = [list(range(n))[::-1], list(range((len(rings) - 1) * n, len(rings) * n))]
    for k in range(len(rings) - 1):
        faces += [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i] for i in range(n)]
    return verts, faces


def solid(name, rings, mat, parent=None, location=(0, 0, 0)):
    return add(name, make_mesh(name, *loft(rings), mat), parent, location)


def bake(obj):
    """Applies modifiers so meshes can be shared between nodes and exported as they are."""
    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    old = obj.data
    obj.modifiers.clear()
    obj.data = mesh
    mesh.name = obj.name
    bpy.data.meshes.remove(old)
    return obj


def smooth(obj, angle=32):
    obj.data.shade_smooth()
    obj.data.set_sharp_from_angle(angle=math.radians(angle))
    return obj


def bevel(obj, width, segments=3, keep=None, angle=40):
    mod = obj.modifiers.new("bevel", "BEVEL")
    mod.width, mod.segments, mod.harden_normals = width, segments, False
    if keep is None:
        mod.limit_method, mod.angle_limit = "ANGLE", math.radians(angle)
    else:
        mesh = obj.data
        weights = mesh.attributes.new("bevel_weight_edge", "FLOAT", "EDGE")
        for edge in mesh.edges:
            a, b = (mesh.vertices[i].co for i in edge.vertices)
            weights.data[edge.index].value = 1.0 if keep(a, b) else 0.0
        mod.limit_method = "WEIGHT"
    return bake(obj)


def boolean(obj, cutters, operation="DIFFERENCE"):
    for cutter in cutters:
        mod = obj.modifiers.new("bool", "BOOLEAN")
        mod.object, mod.operation, mod.solver = cutter, operation, "EXACT"
    bake(obj)
    for cutter in cutters:
        bpy.data.objects.remove(cutter)
    return obj


def quad(name, rect, w, mat, parent, location=(0, 0, 0)):
    x0, y0, x1, y1 = rect
    mesh = make_mesh(name, [(x0, y0, w), (x1, y0, w), (x1, y1, w), (x0, y1, w)], [[0, 1, 2, 3]], mat)
    layer = mesh.uv_layers.new(name="UVMap")
    for loop, uv in zip(layer.data, ((0, 0), (1, 0), (1, 1), (0, 1))):
        loop.uv = uv
    return add(name, mesh, parent, location)


root = empty("N4E")
base = empty("Base", root)
# Panel space (u, v, w) → world: x = u, v climbs the slope and w points at the user.
panel = empty("Panel", root)
panel.matrix_local = Matrix.Translation((0, PANEL_Y, PANEL_Z)) @ Matrix.Rotation(TILT, 4, "X")

# ---------------------------------------------------------------- panel shell
half = WIDTH / 2
outline = rounded(-half, 0, half, LENGTH, CORNER)
inset = lambda d, r: rounded(-half + d, d, half - d, LENGTH - d, r)

back = solid("Back", [(inset(BACK_INSET, 0.55), BACK), (outline, SIDE), (outline, SEAM - 0.05), (inset(0.05, CORNER - 0.05), SEAM - 0.0)], BODY, panel)
smooth(bevel(back, 0.06, 2, angle=25))
solid("Seam", [(inset(0.07, CORNER - 0.07), SEAM - 0.03), (inset(0.07, CORNER - 0.07), SEAM + 0.08)], WELL, panel)

upper = solid("FrontUpper", [(clip(outline, STEP_V, True), SEAM + 0.035), (clip(outline, STEP_V, True), 0)], BODY, panel)
bevel(upper, 0.09, 4, keep=lambda a, b: a.z > -0.01 and b.z > -0.01)
lower = solid("FrontLower", [(clip(outline, STEP_V, False), SEAM + 0.035), (clip(outline, STEP_V, False), STEP_W)], BODY, panel)
smooth(bevel(lower, 0.09, 4, keep=lambda a, b: min(a.z, b.z) > STEP_W - 0.01 and not (a.y > STEP_V - 0.01 and b.y > STEP_V - 0.01)))

key_centers = {(r + 1, c + 1): ((c - 2) * KEY_PITCH, KEY_ROWS[r]) for r in range(2) for c in range(5)}


def key_outline(grow, r):
    w, h = KEY_W / 2 + grow, KEY_H / 2 + grow
    return rounded(-w, -h, w, h, r, 8)


wells = [solid("cut", [(key_outline(0.05, KEY_R + 0.05), -0.4), (key_outline(0.05, KEY_R + 0.05), 0.2)], WELL, panel, (u, v, 0))
         for u, v in key_centers.values()]
smooth(boolean(upper, wells))

# ---------------------------------------------------------------- keys
cap = solid("KeyCap", [(key_outline(0, KEY_R), -0.38), (key_outline(0, KEY_R), KEY_TOP)], CAP)
bevel(cap, 0.07, 3, keep=lambda a, b: a.z > KEY_TOP - 0.01 and b.z > KEY_TOP - 0.01)
window = key_outline(-0.1, KEY_R - 0.1)
smooth(boolean(cap, [solid("cut", [(window, -0.5), (window, 0.5)], CAP)]))
pane = make_mesh("KeyGlass", [(x, y, KEY_TOP - 0.02) for x, y in window], [list(range(len(window)))], CLEAR)

for (r, c), (u, v) in key_centers.items():
    quad(f"KeyFloor_{r}_{c}", (-1.02, -1.08, 1.02, 1.08), -0.2, WELL, panel, (u, v, 0))
    s = KEY_SCREEN / 2
    quad(f"KeyScreen_{r}_{c}", (-s, -s, s, s), -0.02, SCREEN, panel, (u, v, 0))
    # The cap moves when pressed; the LCD behind it does not, as in the device.
    node = empty(f"Key_{r}_{c}", panel, (u, v, 0))
    add(f"KeyCap_{r}_{c}", cap.data, node)
    add(f"KeyGlass_{r}_{c}", pane, node)
bpy.data.objects.remove(cap)

# ---------------------------------------------------------------- touch strip
solid("StripGlass", [(rounded(*GLASS, 0.06, 3), -0.05), (rounded(*GLASS, 0.06, 3), 0.012)], GLASS_MAT, panel)
zone = (STRIP[2] - STRIP[0]) / 4
for z in range(4):
    x0 = STRIP[0] + z * zone
    quad(f"ZoneScreen_{z + 1}", (-zone / 2, -(STRIP[3] - STRIP[1]) / 2, zone / 2, (STRIP[3] - STRIP[1]) / 2), 0.018, SCREEN,
         panel, (x0 + zone / 2, (STRIP[1] + STRIP[3]) / 2, 0))


# ---------------------------------------------------------------- knobs
def lathe(profile, n=64):
    verts = [(r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n), z) for r, z in profile for i in range(n)]
    return verts, [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i]
                   for k in range(len(profile) - 1) for i in range(n)]


def knurl(r, z0, z1, teeth=46, rows=12, depth=0.022):
    """Diamond knurling: alternate vertices are peaks, and faces split along the grooves."""
    n = teeth * 2
    verts, faces = [], []
    for j in range(rows + 1):
        for i in range(n):
            a = 2 * math.pi * i / n
            q = r if (i + j) % 2 else r - depth
            verts.append((q * math.cos(a), q * math.sin(a), z0 + (z1 - z0) * j / rows))
    for j in range(rows):
        for i in range(n):
            a, b, c, d = j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i
            faces += [[a, b, c], [a, c, d]] if (i + j) % 2 == 0 else [[a, b, d], [b, c, d]]
    return verts, faces


collar = smooth(add("KnobCollar", make_mesh("KnobCollar", *lathe([(0.72, -0.02), (0.72, 0.07), (0.69, 0.11), (0.6, 0.13), (0.55, 0.19)]), KNOB)))
stem = smooth(add("KnobBody", make_mesh("KnobBody", *lathe([
    (0.55, 0.15), (0.5, 0.44), (0.57, 0.47), (0.585, 0.5), (0.585, 1.16), (0.57, 1.18), (0.555, 1.19), (0.555, 1.225),
    (0.6, 1.24), (0.605, 1.26), (0.605, 1.4), (0.595, 1.43), (0.575, 1.445), (0.565, 1.44)]), KNOB)))
grip = make_mesh("KnobGrip", *knurl(0.606, 0.5, 1.16), KNOB)
n_top = 64
disc = make_mesh("KnobTop", [(0.566 * math.cos(2 * math.pi * i / n_top), 0.566 * math.sin(2 * math.pi * i / n_top), 1.44)
                             for i in range(n_top)], [list(range(n_top))], KNOB_TOP)
layer = disc.uv_layers.new(name="UVMap")
for loop in disc.loops:
    p = disc.vertices[loop.vertex_index].co
    layer.data[loop.index].uv = (0.5 + p.x / 1.14, 0.5 + p.y / 1.14)
for i, u in enumerate(KNOBS_U, 1):
    add(f"KnobCollar_{i}", collar.data, panel, (u, KNOB_V, STEP_W))
    # Rotates around its local Z axis (Y once exported) and sinks along it when pressed.
    node = empty(f"Knob_{i}", panel, (u, KNOB_V, STEP_W))
    for part, mesh in (("Body", stem.data), ("Grip", grip), ("Top", disc)):
        add(f"Knob{part}_{i}", mesh, node)
for obj in (collar, stem):
    bpy.data.objects.remove(obj)


# ---------------------------------------------------------------- base and hinge
def extrude_x(name, profile, x0, x1, mat, parent):
    """Prism along X from a (y, z) outline listed counter-clockwise seen from +X."""
    n = len(profile)
    verts = [(x0, y, z) for y, z in profile] + [(x1, y, z) for y, z in profile]
    faces = [list(range(n))[::-1], list(range(n, 2 * n))] + [[i, (i + 1) % n, (i + 1) % n + n, i + n] for i in range(n)]
    return add(name, make_mesh(name, verts, faces, mat), parent)


foot = 0.08
half_base = BASE_W / 2
stand = extrude_x("Stand", [(BASE_FRONT, foot), (BASE_BACK, foot), (BASE_BACK, BASE_TOP), (4.4, BASE_TOP), (3.3, BASE_LIP),
                            (BASE_FRONT, BASE_LIP)], -half_base - 1, half_base + 1, BODY, base)
plan = rounded(-half_base, BASE_FRONT, half_base, BASE_BACK, 0.75)
boolean(stand, [solid("cut", [(plan, -1), (plan, 3)], BODY, base)], "INTERSECT")
bevel(stand, 0.09, 3, angle=30)


def port(x, z, w, h, r, depth, grow=0.0):
    ring = rounded(-w / 2 - grow, -h / 2 - grow, w / 2 + grow, h / 2 + grow, r + grow, 6)
    verts, faces = loft([(ring, -depth), (ring, 0.3)])
    # Local +Z points out of the rear face, away from the user.
    verts = [(x - px, BASE_BACK + pz, z + py) for px, py, pz in verts]
    return verts, faces


# Seen from behind, PD is the port on the right: it links the device to the computer. The other three are a USB 3.0 hub.
PD, HUB_C, HUB_A1, HUB_A2 = -3.0, 2.86, 0.89, -1.05
usb_c, usb_a = {"Port_PD": PD, "Port_USB3_C": HUB_C}, {"Port_USB3_A1": HUB_A1, "Port_USB3_A2": HUB_A2}
cuts = [port(x, 0.84, 0.92, 0.34, 0.165, 0.55) for x in usb_c.values()] + [port(x, 0.86, 1.32, 0.58, 0.03, 0.9) for x in usb_a.values()]
cuts += [port(x, 0.81, 1.45, 0.72, 0.3, 0.1) for x in usb_c.values()]
smooth(boolean(stand, [add("cut", make_mesh("cut", *c, WELL), base) for c in cuts]), 30)


def rear(name, parent, x0, z0, x1, z1, r, y0, y1, mat, steps=2):
    """Rounded bar along Y, the axis of the ports. Coordinates are relative to the parent."""
    ring = rounded(x0, z0, x1, z1, r, steps)
    verts, faces = loft([(ring, -y1), (ring, -y0)])
    return add(name, make_mesh(name, [(x, -w, z) for x, z, w in verts], faces, mat), parent)


for name, x in usb_c.items():
    node = empty(name, base, (x, BASE_BACK, 0.84))
    rear(f"{name}_Tongue", node, -0.33, -0.05, 0.33, 0.05, 0.03, -0.55, -0.15, PORT)
for name, x in usb_a.items():
    node = empty(name, base, (x, BASE_BACK, 0.86))
    rear(f"{name}_Tongue", node, -0.58, 0.02, 0.58, 0.2, 0.02, -0.82, -0.12, USB3)


def label(name, text, x, y, size):
    """Flat text on the base, turned to be read from behind."""
    curve = bpy.data.curves.new(name, "FONT")
    curve.body, curve.size, curve.align_x, curve.align_y, curve.resolution_u = text, size, "CENTER", "CENTER", 3
    obj = add(name, curve, base, (x, y, BASE_TOP + 0.003))
    obj.rotation_euler.z = math.pi
    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(obj)
    bpy.data.objects.remove(obj)
    mesh.materials.clear()
    mesh.materials.append(MARK)
    obj = add(name, mesh, base, (x, y, BASE_TOP + 0.003))
    obj.rotation_euler.z = math.pi


def marks(name, segments):
    """Thin printed lines, one mesh per group so each can be highlighted on its own."""
    t, verts, faces = 0.013, [], []
    for x0, y0, x1, y1 in segments:
        n = len(verts)
        verts += [(x, y, BASE_TOP + 0.003) for x, y in ((x0 - t, y0 - t), (x1 + t, y0 - t), (x1 + t, y1 + t), (x0 - t, y1 + t))]
        faces.append([n, n + 1, n + 2, n + 3])
    add(name, make_mesh(name, verts, faces, MARK), base)


edge, line, text = BASE_BACK - 0.28, BASE_BACK - 0.68, BASE_BACK - 0.88
label("Label_PD", "PD", PD, text, 0.3)
marks("Mark_PD", [(PD, line, PD, edge)])
label("Label_USB3", "USB3.0", HUB_A1, text, 0.3)
marks("Mark_USB3", [(HUB_A1, line, HUB_A1, edge), (HUB_A2, text, HUB_A2, edge), (HUB_C, text, HUB_C, edge),
                    (HUB_A2, text, HUB_A1 - 0.68, text), (HUB_A1 + 0.68, text, HUB_C, text)])

# The cable to the computer is a separate node so the editor can show whether the device is connected.
cable = empty("Cable_PD", base, (PD, BASE_BACK, 0.84))
rear("Cable_PD_Tip", cable, -0.42, -0.13, 0.42, 0.13, 0.125, -0.5, 0.12, PORT, 6)
smooth(bevel(rear("Cable_PD_Plug", cable, -0.6, -0.33, 0.6, 0.33, 0.3, 0.1, 1.95, CABLE, 8), 0.09, 3, angle=50))
for name, points, radius in (("Relief", ((0, 1.9, 0), (0, 2.2, 0), (0, 2.5, -0.01), (0, 2.8, -0.04)), 0.27),
                             ("Cord", ((0, 2.7, -0.03), (0, 4.2, -0.2), (-0.2, 5.4, -0.62), (-1.4, 8.6, -0.62)), 0.19)):
    curve = bpy.data.curves.new(name, "CURVE")
    curve.dimensions, curve.bevel_depth, curve.bevel_resolution, curve.resolution_u, curve.use_fill_caps = "3D", radius, 4, 14, True
    spline = curve.splines.new("BEZIER")
    spline.bezier_points.add(1)
    (p0, p1, p2, p3), (first, last) = points, spline.bezier_points
    first.co, first.handle_left, first.handle_right = p0, p0, p1
    last.co, last.handle_left, last.handle_right = p3, p2, p3
    source = add(name, curve)
    mesh = bpy.data.meshes.new_from_object(source)
    bpy.data.objects.remove(source)
    mesh.materials.clear()
    mesh.materials.append(CABLE)
    smooth(add(f"Cable_PD_{name}", mesh, cable), 50)
for i, (x, y) in enumerate(((-5.2, 2.6), (5.2, 2.6), (-5.2, 9.6), (5.2, 9.6)), 1):
    spot = rounded(x - 0.6, y - 0.4, x + 0.6, y + 0.4, 0.38, 6)
    solid(f"Foot_{i}", [(spot, 0), (spot, foot + 0.05)], WELL, base)


def barrel(name, x0, x1, r, mat, n=48):
    ring = [(HINGE_Y + r * math.cos(2 * math.pi * i / n), HINGE_Z + r * math.sin(2 * math.pi * i / n)) for i in range(n)]
    return extrude_x(name, ring, x0, x1, mat, base)


# The barrel hangs from the panel; discs on both ends show the axle.
barrel("HingeCore", -HINGE_HALF + 0.05, HINGE_HALF - 0.05, HINGE_R - 0.05, WELL)
hinge = panel.matrix_local.inverted() @ Vector((0, HINGE_Y, HINGE_Z))
for name, x0, x1 in (("Left", -HINGE_HALF, -HINGE_SEAM - 0.02), ("Middle", -HINGE_SEAM + 0.02, HINGE_SEAM - 0.02),
                     ("Right", HINGE_SEAM + 0.02, HINGE_HALF)):
    smooth(bevel(barrel(f"Hinge{name}", x0, x1, HINGE_R, BODY), 0.03, 2, angle=60))
    web = rounded(x0, hinge.y - HINGE_R + 0.01, x1, hinge.y + HINGE_R - 0.01, 0.02, 2)
    solid(f"HingeWeb{name}", [(web, hinge.z), (web, BACK + 0.05)], BODY, panel)
for side in (-1, 1):
    edge = sorted((side * (HINGE_HALF - 0.1), side * (HINGE_HALF + 0.015)))
    smooth(bevel(barrel(f"HingeAxle{'Left' if side < 0 else 'Right'}", *edge, 0.45, BODY), 0.01, 2, angle=60))

for obj in scene.collection.objects:
    if obj.type == "MESH" and obj.name.startswith("KnobGrip"):
        obj.data.shade_flat()

tris = 0
for obj in scene.collection.objects:
    if obj.type == "MESH":
        obj.data.calc_loop_triangles()
        tris += len(obj.data.loop_triangles)
print(f"MODEL objects={len(scene.collection.objects)} triangles={tris}")

if args.glb:
    root.scale = (0.01, 0.01, 0.01)
    bpy.context.view_layer.update()
    bpy.ops.export_scene.gltf(filepath=args.glb, export_format="GLB", export_yup=True, export_image_format="AUTO",
                              export_draco_mesh_compression_enable=False)
    root.scale = (1, 1, 1)
    print(f"GLB {os.path.getsize(args.glb) / 1024:.0f} KB")

if args.render:
    if args.tiles:
        for obj in list(scene.collection.objects):
            kind = {"KeyScreen": "key", "ZoneScreen": "zone"}.get(obj.name.split("_")[0])
            path = os.path.join(args.tiles, f"{kind}_{obj.name.split('_', 1)[-1]}.png") if kind else None
            if not path or not os.path.exists(path):
                continue
            mat = SCREEN.copy()
            nodes = mat.node_tree.nodes
            tex = nodes.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(path)
            mat.node_tree.links.new(tex.outputs["Color"], nodes["Principled BSDF"].inputs["Emission Color"])
            nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 1.0
            obj.data.materials[0] = mat

    floor = material("Floor", (0.62, 0.63, 0.66), 0.75)
    quad("Floor", (-300, -300, 300, 300), -0.005, floor, None)
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.72, 0.75, 0.82, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.55
    scene.world = world
    for location, energy, size in (((-22, -10, 30), 9000, 14), ((26, -14, 16), 3500, 10), ((6, 30, 24), 7000, 16)):
        light = bpy.data.lights.new("Area", "AREA")
        light.energy, light.size = energy, size
        obj = bpy.data.objects.new("Area", light)
        obj.location = location
        obj.rotation_euler = (Vector((0, 4, 4)) - obj.location).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(obj)

    camera = bpy.data.cameras.new("Camera")
    cam = bpy.data.objects.new("Camera", camera)
    scene.collection.objects.link(cam)
    scene.camera = cam
    camera.clip_end = 1000
    if args.camera:
        with open(args.camera) as handle:
            photo = json.load(handle)["cams"][args.view]
        width, height = photo["size"]
        x, y, z = (Vector(row) for row in photo["R"])
        cam.matrix_world = Matrix.Translation(photo["eye"]) @ Matrix((x, -y, -z)).transposed().to_4x4()
        camera.lens = photo["f"] / max(width, height) * 36
    else:
        width, height = 1800, 1350
        eye, target, camera.lens = {
            "hero": ((-17, -33, 23), (0.2, 4.0, 4.9), 75),
            "front": ((0, -36, 31), (0, 4.0, 5.2), 80),
            "back": ((22, 40, 23), (0, 4.9, 4.2), 68),
            "ports": ((-7, 34, 17), (-0.4, 9.5, 1.6), 130),
            "side": ((44, 2, 11), (0, 5, 5.0), 85),
        }[args.view]
        cam.location = eye
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.resolution_x, scene.render.resolution_y = width, height
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = args.samples
    scene.eevee.use_raytracing = True
    scene.view_settings.view_transform = "Standard"
    scene.render.filepath = os.path.abspath(args.render)
    bpy.ops.render.render(write_still=True)
