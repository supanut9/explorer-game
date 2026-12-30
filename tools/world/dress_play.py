#!/usr/bin/env python3
"""Where the toys of Assets/Game/Stillwind/Play stand. They are empty spots with behaviour: every one builds its own meshes.

dress_island.py calls play(put, off, PLACE) after its own places and checks that nothing stands too close.

All spots were measured against the dressing, the scattered trees and rocks and the paths: dry, level, at least 1.5 m from anything,
and never on a path. Yaw is the direction a toy looks: away from whoever uses it."""

WIND = 330.0  # where the island's wind blows to, in degrees


def play(put, off, PLACE):
    def toy(kind, x, z, yaw=0.0, name=None):
        put("", x, z, yaw=yaw, id=f"Play/{name or kind}", use=kind)

    # on the way from the village to the stones, and again beside the picnic
    toy("Dandelions", -6.0, -118.0)
    toy("Dandelions", 16.0, 28.5, name="Dandelions lake")

    # the plaza is the place for soap bubbles: children, bunting and a floor to bounce on
    toy("SoapBowl", -4.0, -216.0, yaw=20.0)

    # paper lanterns: on the quay the village can see them, over the lake they are seen twice
    toy("SkyLanterns", 3.0, -243.0, yaw=0.0)
    toy("SkyLanterns", 111.0, 30.0, yaw=90.0, name="SkyLanterns lake")

    # paper boats: from the mill down to the sea, or from the lake through the open dam and over the fall
    toy("BoatBox", 101.0, -125.5, yaw=90.0)
    toy("BoatBox", 144.0, -12.0, yaw=60.0, name="BoatBox dam")

    # both with open ground downwind
    toy("SwallowKite", -99.0, -167.0, yaw=WIND)
    toy("SwallowKite", 143.0, -190.0, yaw=WIND, name="SwallowKite beach")

    # easels where people stop anyway: the lake from above, the old cherry tree
    x, _, z = PLACE["viewpoint"]
    toy("PaintingEasel", x - 3.2, z - 1.8, yaw=206.0)
    toy("PaintingEasel", -152.0, 204.5, yaw=180.0, name="PaintingEasel cherry")

    # low enough for the waves, high enough to finish the keep on a calm day
    toy("SandCastle", 148.0, -211.0, yaw=172.0)

    # quilts to lie on: bare ground, feet to the sea, or beside the camp fire
    toy("StarPictures", 136.0, -206.0, yaw=165.0)
    toy("StarPictures", 1.4, 92.0, yaw=0.0, name="StarPictures camp")
