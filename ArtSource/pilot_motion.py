"""The clips of the pilots. Both use the same poses, each on a rig of their own size."""
import math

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


def clip(rig, name, keys):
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
            pb.keyframe_insert("rotation_quaternion", frame=frame)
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
LIMP = ((-0.62, -0.30, -0.70), (-0.40, -0.55, -0.73), (-0.20, -0.50, -0.84), (0.6, 0.2, -0.6))


def blend(a, b, t):
    return tuple(tuple(x + (y - x) * t for x, y in zip(u, v)) for u, v in zip(a, b))


def pose_of(hips=(), spine=(), chest=(), head=(), right=SEAL, left=BEHIND, flow=(0, 0, 0), sag=0.0,
            cloth=(), hem=(), hair=(), hair_tip=(), knee=(10, 16), knee_l=(0, 6), ripple=0.0):
    """cloth, hem and hair are total rotations in character space. flow pushes the sleeves (opposite to the motion)."""
    pose = {}
    base = turn(*hips)
    trunk = base @ turn(*spine)
    upper = trunk @ turn(*chest)
    skull = upper.inverted() @ turn(*head)
    half = Quaternion().slerp(skull, 0.45)
    pose["hips"], pose["spine"], pose["chest"], pose["neck"], pose["head"] = base, turn(*spine), turn(*chest), half, half.inverted() @ skull
    for side, shape in (("r", right), ("l", left)):
        mirror = 1 if side == "r" else -1
        directions = [Vector((mirror * x, y, z)) for x, y, z in shape]
        fall = Vector(flow) * 0.7 + Vector((0, 0, -1))
        # The shoulder goes along with the arm for part of the way.
        rest_along = Vector((-mirror * math.cos(0.75), 0, -math.sin(0.75)))
        shoulder = Quaternion().slerp(rest_along.rotation_difference(upper.inverted() @ directions[0].normalized()), 0.24)
        pose["clav_" + side] = shoulder
        parent = upper @ shoulder
        for name, along, down in (("upperarm_", directions[0], fall), ("forearm_", directions[1], fall), ("hand_", directions[2], directions[3])):
            total = (frame_of(along, down) @ REST_FRAME[side].transposed()).to_quaternion()
            pose[name + side] = parent.inverted() @ total
            parent = total
            if name == "forearm_":
                hang = [(frame_of(along, Vector(flow) * q + Vector((sag, 0, -1))) @ REST_FRAME[side].transposed()).to_quaternion() for q in (1.2, 1.9)]
                pose["sleeve_" + side] = total.inverted() @ hang[0]
                pose["sleeve_" + side + "2"] = hang[0].inverted() @ hang[1]
    skirt, low = turn(*cloth), turn(*hem)
    # The legs ride with the skirt, so they can never come through it.
    for side, (thigh, shin) in (("r", knee), ("l", knee_l)):
        leg = skirt @ turn(forward(-thigh))
        pose["thigh_" + side] = base.inverted() @ leg
        lower = low.slerp(skirt, 0.5) @ turn(forward(shin - thigh))
        pose["shin_" + side] = leg.inverted() @ lower
        pose["foot_" + side] = turn(forward(24))
    for j in range(CHAINS):
        a = -math.pi / 2 + 2 * math.pi * j / CHAINS
        axis = Vector((-math.sin(a), math.cos(a), 0))       # swings outwards and back in
        phase = ripple + 2 * math.pi * 3 * j / CHAINS       # three waves run round the hem
        above = base
        for n, (mix, size) in enumerate(((0.0, 1.5), (0.5, 3.5), (1.0, 6.0))):
            total = skirt.slerp(low, mix) @ turn((axis, -size * math.sin(phase - 0.9 * n)))
            pose["skirt_%d%s" % (j, "abc"[n])] = above.inverted() @ total
            above = total
    top, tip = turn(*hair), turn(*hair_tip)
    above = turn(*head)
    for n, mix in enumerate((0.0, 0.5, 1.0)):
        total = top.slerp(tip, mix)
        pose["hair_%d" % (n + 1)] = above.inverted() @ total
        above = total
    for name, phase in (("cape_l", 0.0), ("cape_m", 1.3), ("cape_r", 2.6)):
        above = upper
        for n, mix in enumerate((0.15, 0.55, 1.0)):
            total = skirt.slerp(tip, 0.35).slerp(low, mix) @ turn((X, (1.5 + 2.5 * n) * math.sin(ripple + phase - 0.9 * n)))
            pose["%s_%d" % (name, n + 1)] = above.inverted() @ total
            above = total
    return pose


def loop(length, make, lift=0.02, beats=8):
    keys = []
    for i in range(beats + 1):
        a = 2 * math.pi * i / beats
        keys.append((1 + round(length * i / beats), make(a), (0, 0, lift * math.sin(a))))
    return keys


def idle(a=0.0):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(chest=(forward(-1.5 * s),), head=(forward(1.0 * s),), right=blend(SEAL, POINT, 0.03 + 0.03 * s),
                   cloth=(forward(2 + 2 * s), (Y, 1.5 * late)), hem=(forward(4 + 4 * late), (Y, 3 * late)),
                   hair=(forward(3 + 2 * s),), hair_tip=(forward(6 + 5 * late),), sag=0.10 * late, ripple=a)


def fly(a):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(hips=(forward(36 + s),), spine=(forward(-5),), chest=(forward(-6), (Z, 8)), head=(forward(8),),
                   right=POINT, left=TRAIL, flow=(0, 1.1 + 0.25 * s, 0.1 * late),
                   cloth=(forward(48 + 2 * s),), hem=(forward(62 + 6 * late),), hair=(forward(58 + 5 * s),), hair_tip=(forward(72 + 10 * late),),
                   knee=(6, 14), knee_l=(0, 4), ripple=a)


def fly_back(a):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(hips=(forward(-14 + s),), spine=(forward(6),), chest=(forward(6),), head=(forward(2),),
                   right=SEAL, left=GUARD, flow=(0, -0.7 - 0.2 * s, 0),
                   cloth=(forward(-20 + 2 * s),), hem=(forward(-30 + 5 * late),), hair=(forward(-1 + 2 * s),), hair_tip=(forward(-2 + 4 * late),),
                   knee=(8, 20), knee_l=(0, 8), ripple=a)


def fly_side(direction):
    """direction: +1 toward the wearer's left, -1 toward the right. The body leans into the motion and the cloth trails."""
    def make(a):
        s, late = math.sin(a), math.sin(a - 0.9)
        return pose_of(hips=(forward(7), (Y, direction * (15 + s))), spine=((Y, -direction * 3),), chest=((Z, direction * 10), (Y, -direction * 3)), head=((Y, direction * 3), forward(2)),
                       right=SEAL if direction < 0 else blend(SEAL, GUARD, 0.35), left=SPREAD if direction < 0 else BEHIND, flow=(-direction * (0.9 + 0.2 * s), 0.15, 0.05 * late),
                       cloth=(forward(10), (Y, direction * (27 + 2 * s))), hem=(forward(14 + 3 * late), (Y, direction * (40 + 6 * late))),
                       hair=(forward(8), (Y, direction * (20 + 4 * s))), hair_tip=(forward(12), (Y, direction * (34 + 9 * late))),
                       knee=(12, 26), knee_l=(2, 10), ripple=a)
    return make


STILL = (0, 0, 0)


def strike(wind, blow, over):
    """Starts at full stretch backwards, because the blade is already leaving, snaps through, swings a little too far, and settles slowly."""
    return [(1, wind, STILL), (3, wind, (0, 0.03, 0)), (6, blow, (0, -0.07, 0.01)), (9, over, (0, -0.08, 0.01)), (17, blend_pose(over, blow), (0, -0.05, 0)), (30, idle(), STILL)]


def blend_pose(a, b, t=0.5):
    return {name: a[name].slerp(b[name], t) for name in a}


def cast():
    """A thrust: the hand is drawn back to the shoulder, then the sword fingers stab ahead with the whole shoulder behind them."""
    wind = pose_of(spine=((Z, -14),), chest=((Z, -30), forward(-6)), head=(forward(2),), right=DRAWN, left=GUARD, flow=(0, -0.5, 0))
    blow = pose_of(spine=((Z, 12), forward(6)), chest=((Z, 32), forward(10)), head=(forward(4),), right=POINT, left=TRAIL, flow=(0, 1.2, 0))
    over = pose_of(spine=((Z, 16), forward(8)), chest=((Z, 38), forward(13)), head=(forward(5),), right=POINT, left=TRAIL, flow=(0, 0.6, 0))
    return strike(wind, blow, over)


def sweep():
    """A cut from the far shoulder out to the side, the trunk unwinding with it."""
    wind = pose_of(spine=((Z, 18), forward(4)), chest=((Z, 34), forward(5)), head=(forward(2),), right=ACROSS, left=BEHIND, flow=(0.9, 0, 0))
    blow = pose_of(spine=((Z, -12), forward(4)), chest=((Z, -30), forward(3)), head=(forward(3),), right=FLICK, left=ACROSS, flow=(1.2, 0.2, 0))
    over = pose_of(spine=((Z, -18), forward(4)), chest=((Z, -40), forward(2)), head=(forward(3),), right=SPREAD, left=ACROSS, flow=(0.8, 0.3, 0))
    return strike(wind, blow, over)


def chop():
    """Both arms bring it down from above the head."""
    wind = pose_of(spine=(forward(-12),), chest=(forward(-16), (Z, -8)), head=(forward(4),), right=RAISED, left=blend(RAISED, GUARD, 0.35), flow=(0, 0.4, 0))
    blow = pose_of(spine=(forward(14),), chest=(forward(20), (Z, 12)), head=(forward(2),), right=blend(POINT, LOWERED, 0.4), left=blend(PUSH, LOWERED, 0.5), flow=(0, 0.6, 1.4))
    over = pose_of(spine=(forward(18),), chest=(forward(25), (Z, 16)), head=(forward(2),), right=LOWERED, left=TRAIL, flow=(0, 0.4, 0.8))
    return strike(wind, blow, over)


def spell():
    """Qi gathers between the palms at the waist and both hands push it out."""
    gather = pose_of(hips=(forward(-4),), chest=(forward(4),), head=(forward(9),), right=HOLD, left=HOLD,
                     cloth=(forward(-3),), hem=(forward(-9),), hair=(forward(4),), hair_tip=(forward(2),), flow=(0, -0.2, 0.2), knee=(14, 30), knee_l=(6, 18))
    push = pose_of(hips=(forward(11),), chest=(forward(8),), head=(forward(4),), right=PUSH, left=PUSH,
                   cloth=(forward(18),), hem=(forward(34),), hair=(forward(28),), hair_tip=(forward(50),), flow=(0, 1.0, 0.1), knee=(18, 34))
    settle = pose_of(hips=(forward(7),), chest=(forward(6),), head=(forward(3),), right=PUSH, left=PUSH,
                     cloth=(forward(8),), hem=(forward(10),), hair=(forward(10),), hair_tip=(forward(14),), flow=(0, 0.3, 0), knee=(16, 30))
    return [(1, idle(), STILL), (6, gather, (0, 0.03, -0.03)), (10, push, (0, -0.08, 0.02)), (18, settle, (0, -0.07, 0)), (32, idle(), STILL)]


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


def hit():
    hurt = pose_of(hips=(forward(-12),), spine=(forward(-16),), chest=(forward(26), (Z, 20)), head=(forward(16), (Y, 10)), right=FLUNG, left=LIMP,
                   cloth=(forward(-26),), hem=(forward(-40),), hair=(forward(-14),), hair_tip=(forward(-24),), flow=(0, -1.4, 0.3), knee=(20, 34), knee_l=(10, 26))
    dazed = pose_of(spine=(forward(6),), chest=(forward(14), (Z, 8)), head=(forward(12),), right=blend(FLUNG, SEAL, 0.5), left=LIMP, flow=(0, 0.3, 0))
    return [(1, hurt, (0, 0.12, 0)), (4, hurt, (0, 0.12, 0)), (10, dazed, (0, 0.04, 0)), (20, idle(), STILL)]


def defeat():
    fall = pose_of(hips=(forward(-58),), spine=(forward(14),), chest=(forward(12),), head=(forward(-52),), right=LIMP, left=SPREAD,
                   cloth=(forward(-40),), hem=(forward(-22),), hair=(forward(-18),), hair_tip=(forward(-6),), knee=(26, 44), knee_l=(10, 26))
    return [(1, idle(), STILL), (8, hit()[0][1], (0, 0.12, 0)), (36, fall, (0, 0.25, -0.35)), (60, fall, (0, 0.25, -0.40))]


def animate(rig, elder):
    clips = {"Idle": loop(90, idle, 0.025), "Fly": loop(40, fly, 0.015), "FlyBack": loop(48, fly_back), "FlyLeft": loop(48, fly_side(1)), "FlyRight": loop(48, fly_side(-1)),
             "Cast": cast(), "Sweep": sweep(), "Chop": chop(), "Spell": spell(), "Talisman": talisman(), "Hit": hit(), "Defeat": defeat(),
             "Raise": hold(RAISED, BEHIND, 0.15), "Draw": hold(COILED, PUSH, 0.15)}
    return {name: clip(rig, name, keys) for name, keys in clips.items()}
