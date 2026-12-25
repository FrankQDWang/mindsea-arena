"""Who the cultivators are: body, bones of the face, skin, hair. person.py builds them from this.

The names of the face targets are MakeHuman's (CC0). "l-" moves both sides; with "=" in front only the side it names.
Keep them small. A face pushed to the end of a slider stops looking like a person; character comes from the eyes,
the hair, the way they stand and what they wear.
"""
E = "expression/units/asian/"

PEOPLE = {
    # A lord of the northern garrisons, after Gao Huan. The histories praise his looks ("light in his eyes, a long head,
    # high cheekbones, teeth white as jade"): tall, very strong, handsome, and nobody can read what he thinks.
    "HeHun": dict(
        macro=dict(gender=1.0, age=0.62, muscle=1.0, weight=0.60, height=0.68, proportions=1.0),
        race=dict(asian=0.45, caucasian=0.55, african=0.0),
        face={
            "eyes/l-eye-height2-incr": 0.10, "eyes/l-eye-height1-incr": 0.10, "eyes/l-eye-height3-incr": 0.45, "eyes/l-eye-corner2-up": 1.0, "eyes/l-eye-corner1-down": 0.35, "eyes/l-eye-eyefold-angle-up": 0.6, "eyes/l-eye-push1-in": 0.25,
            "chin/chin-bones-incr": 0.55, "chin/chin-width-incr": 0.50, "chin/chin-prominent-incr": 0.3, "chin/chin-height-incr": 0.2, "chin/chin-jaw-drop-decr": 0.2, "head/head-rectangular": 0.2,
            "cheek/l-cheek-bones-incr": 0.6, "cheek/l-cheek-volume-decr": 0.45,
            "nose/nose-greek-incr": 0.45, "nose/nose-scale-depth-incr": 0.15,
            "eyebrows/eyebrows-trans-forward": 0.45, "eyebrows/eyebrows-trans-down": 0.7, "eyebrows/eyebrows-angle-up": 0.7,
            "mouth/mouth-upperlip-volume-decr": 0.35, "mouth/mouth-lowerlip-volume-decr": 0.2, "mouth/mouth-scale-horiz-incr": 0.2, "mouth/mouth-trans-backward": 0.15, "mouth/mouth-angles-up": 0.1,
            "neck/neck-scale-horiz-incr": 0.6, "neck/neck-scale-depth-incr": 0.4,
            "asym/asym-brown-1-r": 0.25, "asym/asym-jaw-1-l": 0.2, "asym/asym-nose-1-r": 0.15,
            "=" + E + "eyebrows-left-down": 0.55, "=" + E + "eyebrows-right-down": 0.48, "=" + E + "eye-left-slit": 0.50, "=" + E + "eye-right-slit": 0.46, "=" + E + "mouth-compression": 0.30,
        },
        seed=11, slant=0.24, old=0.12, gaunt=0.12, stern=0.5, dirt=0.15, stubble=0.8,
        photo="middleage_lightskinned_male_diffuse2.png", tint=(0.47, 0.46, 0.49), skin=(0.36, 0.225, 0.155),
        hair=(0.018, 0.014, 0.012), grey=0.06, eyes=(0.042, 0.020, 0.009), style="lord"),
    # An old sword cultivator, over seventy. Lean, bald on top, everything about him worn sharp. The nearer the danger, the more he enjoys it.
    "MoWengui": dict(
        macro=dict(gender=1.0, age=0.86, muscle=0.72, weight=0.35, height=0.52, proportions=1.0),
        race=dict(asian=0.45, caucasian=0.55, african=0.0),
        face={
            "eyes/l-eye-height2-incr": 0.35, "eyes/l-eye-height1-incr": 0.25, "eyes/l-eye-height3-incr": 0.15, "eyes/l-eye-corner2-up": 0.8, "eyes/l-eye-corner1-down": 0.3, "eyes/l-eye-eyefold-angle-up": 0.6, "eyes/l-eye-push1-in": 0.35, "eyes/l-eye-bag-incr": 0.2,
            "head/head-fat-decr": 0.6, "cheek/l-cheek-bones-incr": 0.7, "cheek/l-cheek-volume-decr": 0.7,
            "chin/chin-bones-incr": 0.6, "chin/chin-prominent-incr": 0.35, "chin/chin-width-incr": 0.2,
            "nose/nose-hump-incr": 0.4, "nose/nose-greek-incr": 0.3, "nose/nose-point-down": 0.1,
            "eyebrows/eyebrows-angle-up": 0.8, "eyebrows/eyebrows-trans-forward": 0.6, "eyebrows/eyebrows-trans-down": 0.6,
            "forehead/forehead-temple-decr": 0.5, "forehead/forehead-scale-vert-incr": 0.1,
            "mouth/mouth-upperlip-volume-decr": 0.5, "mouth/mouth-lowerlip-volume-decr": 0.4, "mouth/mouth-laugh-lines-in": 0.35, "mouth/mouth-angles-up": 0.15,
            "asym/asym-brown-1-l": 0.25, "asym/asym-jaw-1-r": 0.15, "asym/asym-nose-1-l": 0.2,
            "=" + E + "eyebrows-left-down": 0.45, "=" + E + "eyebrows-right-down": 0.55, "=" + E + "eye-left-slit": 0.15, "=" + E + "eye-right-slit": 0.28, "=" + E + "mouth-corner-puller": 0.22,
        },
        seed=7, slant=0.12, old=0.8, gaunt=0.75, stern=0.7, dirt=0.35, stubble=0.25,
        photo="old_eurasian_male_diffuse.png", tint=(0.60, 0.66, 0.80), skin=(0.30, 0.185, 0.125),
        hair=(0.50, 0.48, 0.45), grey=0.0, scalp_density=0.45, eyes=(0.045, 0.030, 0.019), style="swordsman"),
}
