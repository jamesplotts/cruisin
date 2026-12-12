"""Builds Cruisin's vehicle models as Wavefront OBJ (Blender axes: +X right, +Y forward, +Z up,
metres, Z=0 ground, origin under the middle of the vehicle; trailers: origin at the kingpin).
Materials: paint (tinted per vehicle), glass, chrome, rubber, dark, wood, lamp_headlight, lamp_red.
Reuses MeshBuilder from Ela Meat Packing's tools."""
import os, sys, shutil
sys.path.insert(0, os.path.expanduser('~/railroadermods/elameatpacking/tools'))
from build_models import MeshBuilder

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', 'Models')

def wheels(mb, axles, half_track, r=0.36, w=0.2, dual=False):
    for y in axles:
        for s in (-1, 1):
            xo = s * half_track
            x0, x1 = (xo - w/2, xo + w/2) if not dual else (xo - w, xo + w)
            mb.add_cyl_x('rubber', x0, x1, y, r, r, segs=16)
            hx = x1 + 0.005 if s > 0 else x0 - 0.005     # hubcap on the outer face
            mb.add_cyl_x('chrome', min(hx, hx + s*0.02), max(hx, hx + s*0.02), y, r, r*0.45, segs=12)

def lamps_front(mb, x, y, z, r=0.11):
    for s in (-1, 1):
        mb.add_cyl_y('lamp_headlight', s*x, y - 0.06, y + 0.02, z, r, segs=12)

def lamps_rear(mb, x, y, z, h=0.12, w=0.14):
    for s in (-1, 1):
        mb.add_box('lamp_red', s*x - w/2, s*x + w/2, y - 0.03, y, z - h/2, z + h/2)

def sedan():
    mb = MeshBuilder()
    mb.add_box('dark', -0.8, 0.8, -2.2, 2.2, 0.22, 0.4)
    mb.add_box('paint', -0.88, 0.88, -2.42, 2.3, 0.4, 0.95)          # body
    mb.add_box('paint', -0.74, 0.74, 0.9, 2.3, 0.95, 1.06)           # hood
    for s in (-1, 1):                                                 # fenders
        mb.add_box('paint', s*0.62, s*0.95, 1.05, 2.25, 0.32, 0.98)
        mb.add_box('paint', s*0.62, s*0.95, -2.0, -0.85, 0.32, 0.96)
    mb.add_box('glass', -0.76, 0.76, -1.05, 0.85, 0.95, 1.44)        # greenhouse
    mb.add_box('paint', -0.8, 0.8, -1.0, 0.72, 1.44, 1.56)           # roof
    mb.add_ramp_box('paint', -0.82, 0.82, -2.42, -1.05, 1.0, 1.36, 0.4, axis='y')   # fastback
    mb.add_box('chrome', -0.93, 0.93, 2.3, 2.46, 0.34, 0.5)          # bumpers
    mb.add_box('chrome', -0.93, 0.93, -2.58, -2.42, 0.34, 0.5)
    mb.add_box('chrome', -0.34, 0.34, 2.3, 2.34, 0.52, 0.93)         # grille
    lamps_front(mb, 0.74, 2.3, 0.86)
    lamps_rear(mb, 0.74, -2.42, 0.82)
    wheels(mb, (1.5, -1.45), 0.79)
    return mb

def pickup():
    mb = MeshBuilder()
    mb.add_box('dark', -0.8, 0.8, -2.3, 2.2, 0.24, 0.45)
    mb.add_box('paint', -0.72, 0.72, 0.95, 2.35, 0.45, 1.12)         # hood/engine
    for s in (-1, 1):
        mb.add_box('paint', s*0.6, s*0.95, 1.05, 2.3, 0.34, 1.0)     # front fenders
        mb.add_box('paint', s*0.62, s*0.95, -2.05, -0.95, 0.34, 0.9) # rear fenders
    mb.add_box('paint', -0.85, 0.85, -0.2, 0.95, 0.45, 1.3)          # cab lower
    mb.add_box('glass', -0.82, 0.82, -0.15, 0.92, 1.3, 1.72)         # cab windows
    mb.add_box('paint', -0.85, 0.85, -0.2, 0.86, 1.72, 1.84)         # cab roof
    mb.add_box('wood', -0.8, 0.8, -2.45, -0.25, 0.62, 0.7)           # bed floor
    for s in (-1, 1):
        mb.add_box('paint', s*0.8, s*0.88, -2.45, -0.25, 0.62, 1.12) # bed sides
    mb.add_box('paint', -0.88, 0.88, -0.33, -0.25, 0.62, 1.12)       # bed front
    mb.add_box('paint', -0.88, 0.88, -2.5, -2.42, 0.62, 1.1)         # tailgate
    mb.add_box('chrome', -0.93, 0.93, 2.35, 2.5, 0.34, 0.5)
    mb.add_box('chrome', -0.32, 0.32, 2.35, 2.38, 0.55, 1.06)
    lamps_front(mb, 0.76, 2.28, 0.92)
    lamps_rear(mb, 0.84, -2.5, 0.95, h=0.1, w=0.08)
    wheels(mb, (1.6, -1.5), 0.8)
    return mb

def panel_truck():
    mb = MeshBuilder()
    mb.add_box('dark', -0.85, 0.85, -2.5, 2.3, 0.26, 0.48)
    mb.add_box('paint', -0.74, 0.74, 1.05, 2.45, 0.48, 1.18)         # hood
    for s in (-1, 1):
        mb.add_box('paint', s*0.6, s*0.98, 1.15, 2.4, 0.36, 1.05)
        mb.add_box('paint', s*0.68, s*0.99, -2.15, -1.05, 0.36, 0.95)
    mb.add_box('paint', -0.95, 0.95, -2.6, 1.05, 0.48, 1.45)         # body lower
    mb.add_box('glass', -0.92, 0.92, 0.35, 1.08, 1.45, 1.85)         # cab windows
    mb.add_box('paint', -0.95, 0.95, -2.6, 0.35, 1.45, 2.15)         # van box upper
    mb.add_box('paint', -0.95, 0.95, -2.6, 1.08, 1.85, 2.15)         # roof over cab
    mb.add_box('chrome', -0.98, 0.98, 2.45, 2.58, 0.36, 0.52)
    mb.add_box('chrome', -0.98, 0.98, -2.72, -2.6, 0.36, 0.52)
    mb.add_box('chrome', -0.32, 0.32, 2.45, 2.48, 0.56, 1.12)
    lamps_front(mb, 0.78, 2.4, 0.98)
    lamps_rear(mb, 0.82, -2.6, 0.9)
    wheels(mb, (1.75, -1.6), 0.82)
    return mb

def van_trailer():
    # 30 ft dry van; kingpin at the origin, body from Y=+1.0 back to -8.2
    mb = MeshBuilder()
    mb.add_box('dark', -1.0, 1.0, -8.0, 0.9, 1.0, 1.18)              # frame
    mb.add_box('paint', -1.25, 1.25, -8.2, 1.0, 1.18, 3.7)           # box
    mb.add_box('dark', -1.26, 1.26, -8.22, -8.2, 1.25, 3.6)          # rear doors line
    mb.add_box('dark', -0.6, -0.5, -1.6, -1.5, 0.0, 1.0)             # landing gear
    mb.add_box('dark', 0.5, 0.6, -1.6, -1.5, 0.0, 1.0)
    mb.add_box('dark', -1.2, 1.2, -8.25, -8.15, 0.55, 0.75)          # rear bumper
    lamps_rear(mb, 1.05, -8.22, 1.0, h=0.12, w=0.14)
    wheels(mb, (-6.1, -7.15), 0.85, r=0.5, w=0.2, dual=True)
    return mb

if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    sedan().write_obj(os.path.join(OUT, 'sedan.obj'))
    pickup().write_obj(os.path.join(OUT, 'pickup.obj'))
    panel_truck().write_obj(os.path.join(OUT, 'panel-truck.obj'))
    van_trailer().write_obj(os.path.join(OUT, 'van-trailer.obj'))
    ela = os.path.expanduser('~/railroadermods/elameatpacking/Models')
    shutil.copy(os.path.join(ela, 'semi-tractor.obj'), os.path.join(OUT, 'semi-tractor.obj'))
    shutil.copy(os.path.join(ela, 'cattle-semi-trailer.obj'), os.path.join(OUT, 'cattle-trailer.obj'))
