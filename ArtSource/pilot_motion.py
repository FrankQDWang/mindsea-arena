"""The clips of the pilots. Both use the same poses, each on a rig of their own size.

Strikes, spells and hits are made for two layers of the game's animator: the trunk and arms lie over whatever flight
pose the body is in, and the legs join in for the moment of the strike. So these clips leave the hips alone.
"""
import json
import math
import os

import bpy
from mathutils import Matrix, Quaternion, Vector

X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
CHAINS = 8


def turn(*steps):
    """Compose rotations given as (axis, degrees) in character space, first step applied first."""
    q = Quaternion()
    for axis, degrees in steps:
        q = Quaternion(axis, math.radians(degrees)) @ q
    return q


# A strike runs out from the hips: the trunk goes first, the forearm follows the upper arm and the hand the forearm. Frames.
LAG = {"spine": -0.7, "chest": 0.0, "neck": 0.6, "head": 1.0, "clav": 0.3, "upperarm": 0.5, "forearm": 1.2, "hand": 1.9, "sleeve": 2.6}


def clip(rig, name, keys, lag=False):
    """keys: list of (frame, {bone: quaternion}, hips offset)."""
    rest = {b.name: b.matrix_local.to_quaternion() for b in rig.data.bones}
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    rig.animation_data_create()
    rig.animation_data.action = action
    previous = {}
    for frame, pose, offset in keys:
        for pb in rig.pose.bones:
            pb.rotation_mode = "QUATERNION"
            q = rest[pb.name].inverted() @ pose.get(pb.name, Quaternion()) @ rest[pb.name]
            if pb.name in previous and previous[pb.name].dot(q) < 0:
                q.negate()
            previous[pb.name] = q.copy()
            pb.rotation_quaternion = q
            late = LAG.get(pb.name.split("_")[0], 0) if lag and frame > keys[0][0] else 0
            pb.keyframe_insert("rotation_quaternion", frame=max(frame + late, keys[0][0] + 0.2) if late else frame)
        hips = rig.pose.bones["hips"]
        hips.location = rest["hips"].inverted() @ Vector(offset)
        hips.keyframe_insert("location", frame=frame)
    return action


# Poses -------------------------------------------------------------------
# A pose is written as each limb's direction in character space (x = the wearer's left, -y = front),
# then turned into rotations relative to the parent bone.
def forward(degrees):
    """Tips the top toward the front, so whatever hangs from there swings to the back."""
    return (X, degrees)


def frame_of(along, fall):
    along = Vector(along).normalized()
    fall = Vector(fall)
    fall = (fall - along * fall.dot(along)).normalized()
    side = along.cross(fall)
    return Matrix((along, fall, side)).transposed()


REST_FRAME = {}
for side, sign in (("l", 1), ("r", -1)):
    REST_FRAME[side] = frame_of((sign * math.cos(0.75), 0, -math.sin(0.75)), (sign * -math.sin(0.75), 0, -math.cos(0.75)))

# Arm shapes for the wearer's right arm: upper arm, forearm, fingers, palm. The left arm mirrors x.
SEAL = ((-0.42, -0.30, -0.85), (0.50, -0.72, 0.48), (0.22, -0.30, 0.93), (0.80, 0.50, -0.10))       # sword fingers upright before the chest (剑诀)
BEHIND = ((-0.42, 0.45, -0.79), (0.66, 0.68, -0.30), (0.85, 0.30, -0.35), (0.10, 1.0, 0.0))          # hand resting behind the back (负手)
POINT = ((-0.30, -0.86, -0.18), (0.10, -0.99, 0.06), (0.05, -1.0, 0.04), (0.10, 0, -1.0))             # sword fingers thrust ahead
DRAWN = ((-0.80, 0.42, -0.38), (0.30, -0.85, 0.30), (0.25, -0.95, 0.15), (0.6, 0.1, -0.8))            # pulled back beside the shoulder
TRAIL = ((-0.52, 0.62, -0.58), (-0.36, 0.86, -0.36), (-0.30, 0.90, -0.30), (0.3, -0.2, -0.9))         # streaming behind
SPREAD = ((-0.78, -0.02, -0.62), (-0.86, -0.24, -0.44), (-0.90, -0.30, -0.20), (0.1, -0.3, -0.95))    # held out for balance
GUARD = ((-0.40, -0.55, -0.73), (0.18, -0.90, 0.30), (0.15, -0.70, 0.70), (0.5, 0.5, -0.4))           # reaching ahead while backing off
HOLD = ((-0.55, -0.15, -0.82), (0.55, -0.80, 0.10), (0.35, -0.90, 0.20), (0.95, 0.1, -0.1))           # one half of a ball held between the palms
PUSH = ((-0.22, -0.92, -0.20), (0.10, -0.98, 0.12), (0.10, -0.62, 0.78), (0.0, -0.85, -0.50))         # palm pushed ahead
RAISED = ((-0.72, -0.16, 0.67), (-0.16, -0.12, 0.98), (0.02, -0.14, 0.99), (0.9, 0.2, 0.0))             # sword fingers held up to the sky
COILED = ((-0.72, 0.62, 0.10), (0.42, -0.60, 0.66), (0.10, -0.98, 0.18), (0.3, 0.1, -0.9))            # elbow far back at shoulder height, fingers on the foe
ACROSS = ((-0.10, -0.62, -0.62), (0.82, -0.40, 0.34), (0.70, -0.25, 0.66), (0.2, 0.9, -0.2))          # drawn across to the other shoulder
FLICK = ((-0.62, -0.68, -0.22), (-0.42, -0.90, 0.12), (-0.40, -0.90, 0.05), (0.2, 0.0, -1.0))         # flung open to the outside
FLUNG = ((-0.78, -0.50, -0.10), (-0.55, -0.74, 0.30), (-0.50, -0.70, 0.40), (0.0, 0.0, -1.0))         # thrown forward by a blow
LOWERED = ((-0.16, -0.80, -0.58), (0.06, -0.84, -0.54), (0.05, -0.86, -0.50), (0.1, 0.4, -0.9))         # sword fingers pointing down ahead
LOW = ((0.10, -0.55, -0.83), (0.72, -0.30, -0.62), (0.80, -0.20, -0.56), (0.3, 0.8, -0.5))                # drawn down to the other hip
WIDE = ((-0.97, -0.05, -0.05), (-0.99, -0.10, 0.10), (-0.99, -0.10, 0.02), (0.0, 0.0, -1.0))              # straight out to the side
LIMP = ((-0.62, -0.30, -0.70), (-0.40, -0.55, -0.73), (-0.20, -0.50, -0.84), (0.6, 0.2, -0.6))


def blend(a, b, t):
    return tuple(tuple(x + (y - x) * t for x, y in zip(u, v)) for u, v in zip(a, b))


PARENTS = {"hips": None, "spine": "hips", "chest": "spine", "neck": "chest", "head": "neck"}
for s in "lr":
    PARENTS.update({"clav_" + s: "chest", "upperarm_" + s: "clav_" + s, "forearm_" + s: "upperarm_" + s, "hand_" + s: "forearm_" + s,
                    "thigh_" + s: "hips", "shin_" + s: "thigh_" + s, "foot_" + s: "shin_" + s})


def pose_of(hips=(), spine=(), chest=(), head=(), right=SEAL, left=BEHIND, flow=(0, 0, 0), sag=0.0,
            cloth=(), hem=(), hair=(), hair_tip=(), legs=((14, 2, 34, 30), (2, 2, 10, 36)), ripple=0.0):
    """cloth, hem and hair are total rotations in character space. flow pushes the sleeves (opposite to the motion).
    legs: for the right and the left one how far the thigh is lifted, how far it is spread, how far the knee is bent and the foot stretched."""
    total = {"hips": turn(*hips)}
    total["spine"] = total["hips"] @ turn(*spine)
    total["chest"] = upper = total["spine"] @ turn(*chest)
    total["head"] = turn(*head)
    total["neck"] = upper.slerp(total["head"], 0.45)
    for side, shape in (("r", right), ("l", left)):
        mirror = 1 if side == "r" else -1
        directions = [Vector((mirror * x, y, z)) for x, y, z in shape]
        fall = Vector(flow) * 0.7 + Vector((0, 0, -1))
        # The shoulder goes along with the arm for part of the way.
        rest_along = Vector((-mirror * math.cos(0.75), 0, -math.sin(0.75)))
        total["clav_" + side] = upper @ Quaternion().slerp(rest_along.rotation_difference(upper.inverted() @ directions[0].normalized()), 0.24)
        for name, along, down in (("upperarm_", directions[0], fall), ("forearm_", directions[1], fall), ("hand_", directions[2], directions[3])):
            total[name + side] = (frame_of(along, down) @ REST_FRAME[side].transposed()).to_quaternion()
    for side, sign, (lift, spread, bend, point) in (("r", 1, legs[0]), ("l", -1, legs[1])):
        total["thigh_" + side] = total["hips"] @ turn((Y, sign * spread), forward(-lift))
        total["shin_" + side] = total["thigh_" + side] @ turn(forward(bend))
        total["foot_" + side] = total["shin_" + side] @ turn(forward(point))
    return dress(total, flow, sag, turn(*cloth), turn(*hem), turn(*hair), turn(*hair_tip), ripple)


def dress(total, flow, sag, skirt, low, top, tip, ripple=0.0):
    """Adds everything loose to a posed body and turns the whole into rotations against each bone's parent."""
    pose = {name: (total[parent].inverted() @ total[name] if parent else total[name]) for name, parent in PARENTS.items()}
    for side in "rl":
        fore = total["forearm_" + side]
        along = fore @ Vector(((1 if side == "l" else -1) * math.cos(0.75), 0, -math.sin(0.75)))
        hang = [(frame_of(along, Vector(flow) * q + Vector((sag, 0, -1))) @ REST_FRAME[side].transposed()).to_quaternion() for q in (1.2, 1.9)]
        pose["sleeve_" + side] = fore.inverted() @ hang[0]
        pose["sleeve_" + side + "2"] = hang[0].inverted() @ hang[1]
    for j in range(CHAINS):
        a = -math.pi / 2 + 2 * math.pi * j / CHAINS
        axis = Vector((-math.sin(a), math.cos(a), 0))       # swings outwards and back in
        phase = ripple + 2 * math.pi * 3 * j / CHAINS       # three waves run round the hem
        above = total["hips"]
        for n, (mix, size) in enumerate(((0.0, 1.5), (0.5, 3.5), (1.0, 6.0))):
            now = skirt.slerp(low, mix) @ turn((axis, -size * math.sin(phase - 0.9 * n)))
            pose["skirt_%d%s" % (j, "abc"[n])] = above.inverted() @ now
            above = now
    above = total["head"]
    for n, mix in enumerate((0.0, 0.5, 1.0)):
        now = top.slerp(tip, mix)
        pose["hair_%d" % (n + 1)] = above.inverted() @ now
        above = now
    for name, phase in (("cape_l", 0.0), ("cape_m", 1.3), ("cape_r", 2.6)):
        above = total["chest"]
        for n, mix in enumerate((0.15, 0.55, 1.0)):
            now = skirt.slerp(tip, 0.35).slerp(low, mix) @ turn((X, (1.5 + 2.5 * n) * math.sin(ripple + phase - 0.9 * n)))
            pose["%s_%d" % (name, n + 1)] = above.inverted() @ now
            above = now
    return pose


with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "motion", "borrowed.json")) as file:
    BORROWED = json.load(file)      # see borrow_motion.py


def borrowed(name, frame, over_flight=True, flow=(0, 0, 0)):
    """One frame of a library clip on our skeleton. over_flight: leave the hips to the flight pose below."""
    data = BORROWED[name][frame]
    total = {bone: Quaternion(q) for bone, q in data["bones"].items()}
    if over_flight:
        total["hips"] = Quaternion()
    base, skull = total["hips"], total["head"]
    return dress(total, flow, 0, base, base, skull, skull), Vector(data["at"])


def loop(length, make, lift=0.02, beats=8):
    keys = []
    for i in range(beats + 1):
        a = 2 * math.pi * i / beats
        keys.append((1 + round(length * i / beats), make(a), (0, 0, lift * math.sin(a))))
    return keys


def idle(a=0.0):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(hips=(forward(2 * late), (Y, 1.5 * s)), spine=((Y, -1.5 * s),), chest=(forward(-2.5 * s), (Z, 6 + 2 * late)), head=(forward(1.0 * s),), right=blend(SEAL, POINT, 0.03 + 0.03 * s),
                   cloth=(forward(2 + 2 * s), (Y, 1.5 * late)), hem=(forward(4 + 4 * late), (Y, 3 * late)),
                   hair=(forward(3 + 2 * s),), hair_tip=(forward(6 + 5 * late),), sag=0.10 * late, ripple=a,
                   legs=((20 + 2 * s, 3, 46 + 5 * late, 34), (3 - 2 * s, 3, 12 - 4 * late, 40)))      # one knee drawn up, the other leg hanging long


def fly(a):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(hips=(forward(40 + s), (Z, 10)), spine=(forward(-8), (Z, -8)), chest=(forward(-12), (Z, 14)), head=(forward(6),),
                   right=POINT, left=TRAIL, flow=(0, 1.1 + 0.25 * s, 0.1 * late),
                   cloth=(forward(50 + 2 * s),), hem=(forward(64 + 6 * late),), hair=(forward(58 + 5 * s),), hair_tip=(forward(72 + 10 * late),),
                   legs=((38 + 2 * s, 2, 74 + 3 * late, 34), (-12 - 2 * s, 3, 12 + 3 * late, 42)), ripple=a)


def fly_back(a):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(hips=(forward(-18 + s), (Z, -8)), spine=(forward(9),), chest=(forward(9), (Z, -8)), head=(forward(2),),
                   right=SEAL, left=GUARD, flow=(0, -0.7 - 0.2 * s, 0),
                   cloth=(forward(-20 + 2 * s),), hem=(forward(-30 + 5 * late),), hair=(forward(-1 + 2 * s),), hair_tip=(forward(-2 + 4 * late),),
                   legs=((12 + 2 * s, 3, 30 + 4 * late, 36), (34 - 2 * s, 5, 40 - 4 * late, 30)), ripple=a)


def fly_side(direction):
    """direction: +1 toward the wearer's left, -1 toward the right. The body leans into the motion and the cloth trails."""
    def make(a):
        s, late = math.sin(a), math.sin(a - 0.9)
        lead, rear = (30 + 2 * s, 10, 56 + 4 * late, 34), (-4, -6 - 2 * s, 14 + 4 * late, 42)
        return pose_of(hips=(forward(8), (Y, direction * (19 + s)), (Z, direction * 12)), spine=((Y, -direction * 5),), chest=((Z, direction * 6), (Y, -direction * 6)), head=((Y, direction * 3), forward(2)),
                       right=SEAL if direction < 0 else blend(SEAL, GUARD, 0.35), left=SPREAD if direction < 0 else BEHIND, flow=(-direction * (0.9 + 0.2 * s), 0.15, 0.05 * late),
                       cloth=(forward(10), (Y, direction * (27 + 2 * s))), hem=(forward(14 + 3 * late), (Y, direction * (40 + 6 * late))),
                       hair=(forward(8), (Y, direction * (20 + 4 * s))), hair_tip=(forward(12), (Y, direction * (34 + 9 * late))),
                       legs=(lead, rear) if direction < 0 else (rear, lead), ripple=a)
    return make


STILL = (0, 0, 0)


def strike(wind, blow, over):
    """Starts at full stretch backwards, because the blade is already leaving, snaps through, swings a little too far, hangs there and settles slowly."""
    return [(1, wind, STILL), (2.6, wind, STILL), (5.4, blow, STILL), (8.5, over, STILL), (14, blend_pose(over, blow, 0.35), STILL), (21, blend_pose(blow, idle(), 0.6), STILL), (30, idle(), STILL)]


def blend_pose(a, b, t=0.5):
    return {name: a[name].slerp(b[name], t) for name in a}


LUNGE = ((52, 5, 58, 18), (-26, 4, 14, 44))         # the right knee drives ahead, the left leg stretches out behind
TUCKED = ((44, 8, 88, 30), (30, 8, 76, 34))         # both knees drawn up
SPLIT = ((-20, 10, 20, 44), (46, 12, 62, 20))       # the other way round, and wider
KICKED = ((-24, 6, 16, 46), (-8, 8, 30, 44))        # both legs flung back


def cast():
    """A thrust: the hand is drawn back to the shoulder, then the sword fingers stab ahead with the whole shoulder behind them."""
    wind = pose_of(spine=((Z, -20), forward(-6)), chest=((Z, -36), forward(-8)), head=(forward(2),), right=DRAWN, left=PUSH, flow=(0, -0.5, 0), legs=TUCKED)
    blow = pose_of(spine=((Z, 16), forward(10)), chest=((Z, 40), forward(12)), head=(forward(4),), right=POINT, left=TRAIL, flow=(0, 1.2, 0), legs=LUNGE)
    over = pose_of(spine=((Z, 20), forward(13)), chest=((Z, 46), forward(16)), head=(forward(5),), right=POINT, left=TRAIL, flow=(0, 0.6, 0), legs=LUNGE)
    return strike(wind, blow, over)


def sweep():
    """A wide cut with the whole body, from the library: from its furthest wind-up on."""
    keys = [(1, *borrowed("Sword_Attack", 11, flow=(0, 0.3, 0)))]
    for f in range(12, 33):
        t = 1 + (f - 11) * 0.62
        keys.append((t, borrowed("Sword_Attack", f, flow=(0.9 if f < 22 else 0.2, 0.3, 0))[0], None))
    last = keys[-1][1]
    keys += [(20, blend_pose(last, idle(), 0.45), None), (29, idle(), None)]
    return [(t, p, STILL) for t, p, _ in keys]


def chop():
    """Both arms bring it down from above the head."""
    wind = pose_of(spine=(forward(-18),), chest=(forward(-22), (Z, -10)), head=(forward(4),), right=RAISED, left=blend(RAISED, GUARD, 0.35), flow=(0, 0.4, 0), legs=((-14, 8, 62, 44), (-4, 8, 50, 44)))
    blow = pose_of(spine=(forward(20),), chest=(forward(26), (Z, 14)), head=(forward(2),), right=blend(POINT, LOWERED, 0.4), left=blend(PUSH, LOWERED, 0.5), flow=(0, 0.6, 1.4), legs=TUCKED)
    over = pose_of(spine=(forward(25),), chest=(forward(32), (Z, 18)), head=(forward(2),), right=LOWERED, left=TRAIL, flow=(0, 0.4, 0.8), legs=((56, 8, 84, 24), (22, 8, 60, 34)))
    return strike(wind, blow, over)


def lift():
    """A cut from the left hip up past the right shoulder. The body uncoils and rises with it."""
    wind = pose_of(spine=((Z, 26), forward(16)), chest=((Z, 36), forward(18)), head=(forward(6),), right=LOW, left=BEHIND, flow=(0.7, 0, 0), legs=TUCKED)
    blow = pose_of(spine=((Z, -14), forward(-6)), chest=((Z, -26), forward(-12)), head=(forward(-2),), right=blend(FLICK, RAISED, 0.45), left=TRAIL, flow=(0.7, 0.2, -1.2), legs=SPLIT)
    over = pose_of(spine=((Z, -18), forward(-10)), chest=((Z, -34), forward(-18)), head=(forward(-3),), right=blend(FLICK, RAISED, 0.75), left=TRAIL, flow=(0.4, 0.2, -0.6), legs=SPLIT)
    return strike(wind, blow, over)


def whirl():
    """Arms flung wide. The game turns the whole pilot round once while this plays."""
    wind = pose_of(spine=((Z, 24),), chest=((Z, 30),), head=(forward(4),), right=ACROSS, left=TRAIL, flow=(0.8, 0, 0), legs=TUCKED)
    blow = pose_of(spine=((Z, -10), forward(5)), chest=((Z, -20),), head=(forward(4),), right=WIDE, left=WIDE, flow=(0, 0, -0.9), legs=((34, 10, 78, 36), (-16, 6, 26, 44)))
    over = pose_of(spine=((Z, -16), forward(6)), chest=((Z, -30),), head=(forward(4),), right=FLICK, left=ACROSS, flow=(0.8, 0.2, -0.3), legs=LUNGE)
    return [(1, wind, STILL), (4, blow, STILL), (8, blow, STILL), (11, over, STILL), (17, blend_pose(over, idle(), 0.25), STILL), (30, idle(), STILL)]


def spell():
    """Qi gathers between the palms at the waist and both hands push it out."""
    gather = pose_of(spine=(forward(6), (Z, -10)), chest=(forward(12), (Z, -10)), head=(forward(9),), right=HOLD, left=HOLD,
                     cloth=(forward(-3),), hem=(forward(-9),), hair=(forward(4),), hair_tip=(forward(2),), flow=(0, -0.2, 0.2), legs=((48, 16, 92, 30), (44, 16, 88, 30)))
    push = pose_of(spine=(forward(10), (Z, 6)), chest=(forward(12), (Z, 8)), head=(forward(4),), right=PUSH, left=PUSH,
                   cloth=(forward(18),), hem=(forward(34),), hair=(forward(28),), hair_tip=(forward(50),), flow=(0, 1.0, 0.1), legs=KICKED)
    settle = pose_of(spine=(forward(7),), chest=(forward(8),), head=(forward(3),), right=PUSH, left=PUSH,
                     cloth=(forward(8),), hem=(forward(10),), hair=(forward(10),), hair_tip=(forward(14),), flow=(0, 0.3, 0), legs=((6, 5, 30, 40), (-4, 5, 24, 42)))
    return [(1, idle(), STILL), (6, gather, STILL), (7.5, gather, STILL), (10, push, STILL), (18, settle, STILL), (32, idle(), STILL)]


def talisman():
    """A quick flick from the opposite shoulder."""
    wind = pose_of(chest=((Z, 20),), head=(forward(2),), right=ACROSS, cloth=(forward(2),), hem=(forward(0),), hair=(forward(2),), hair_tip=(forward(0),), flow=(0.3, 0, 0))
    flick = pose_of(hips=(forward(4),), chest=((Z, -14), forward(4)), head=(forward(3),), right=FLICK, cloth=(forward(6), (Y, 4)), hem=(forward(12), (Y, 9)),
                    hair=(forward(8), (Y, 6)), hair_tip=(forward(14), (Y, 12)), flow=(0.7, 0.5, 0))
    return [(1, idle(), STILL), (4, wind, STILL), (8, flick, (0, -0.03, 0)), (14, flick, (0, -0.03, 0)), (24, idle(), STILL)]


def hold(right, left, sway):
    """The arms while a blade gathers. The game plays these on the arms alone, over any flight clip."""
    def make(a):
        s = math.sin(a)
        return pose_of(right=blend(right, SEAL, 0.03 + 0.03 * s), left=blend(left, SEAL, 0.03 - 0.03 * s), flow=(0, sway * s, 0), sag=0.08 * s, ripple=a)
    return loop(60, make, 0)


def hit(way=1):
    """way: +1 when the blow turns the body to its left, -1 to its right."""
    hurt = pose_of(spine=(forward(-24), (Z, way * 10)), chest=(forward(34), (Z, way * 30)), head=(forward(24), (Y, way * 14), (Z, way * 12)), right=FLUNG if way > 0 else LIMP, left=LIMP if way > 0 else FLUNG,
                   flow=(0, -1.4, 0.3), legs=((46, 10, 40, 10), (30, 10, 52, 16)) if way > 0 else ((30, 10, 52, 16), (46, 10, 40, 10)))
    dazed = pose_of(spine=(forward(10),), chest=(forward(20), (Z, way * 12)), head=(forward(20), (Y, way * 6)), right=blend(FLUNG, SEAL, 0.5), left=LIMP, flow=(0, 0.3, 0), legs=((24, 8, 70, 40), (16, 8, 54, 40)))
    return [(1, hurt, STILL), (4, hurt, STILL), (10, dazed, STILL), (20, idle(), STILL)]


def defeat(start, end, lift):
    """The fall from the library, on the whole body: first the crumpling in the air, then the landing."""
    keys = []
    for f in range(start, end):
        pose, at = borrowed("Death01", f, False)
        keys.append((1 + (f - start) * 0.8, pose, at + Vector((0, 0, lift(f)))))
    return keys


def animate(rig, elder):
    made = {"Idle": loop(90, idle, 0.025), "Fly": loop(40, fly, 0.015), "FlyBack": loop(48, fly_back), "FlyLeft": loop(48, fly_side(1)), "FlyRight": loop(48, fly_side(-1)),
            "Spell": spell(), "Defeat": defeat(4, 21, lambda f: 0), "Down": defeat(20, 58, lambda f: 0.045),
            "Raise": hold(RAISED, BEHIND, 0.15), "Draw": hold(COILED, PUSH, 0.15)}
    late = {"Cast": cast(), "Sweep": sweep(), "Chop": chop(), "Lift": lift(), "Whirl": whirl(), "Talisman": talisman(), "Hit": hit(1), "HitRight": hit(-1)}
    clips = {name: clip(rig, name, keys) for name, keys in made.items()}
    clips.update({name: clip(rig, name, keys, name != "Sweep") for name, keys in late.items()})
    return clips
