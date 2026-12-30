"""Pictures of the sounds, for checking by eye. Written to tools/art/previews/Audio.

    python3 previews.py            all pictures
    python3 previews.py music_mix footsteps sea_shore

Each panel is a waveform over a spectrogram (log frequency, brighter is louder).
"""
import sys

import spectro as S
from check import EXPECT, STEMS, series
from swaudio import OUT, load


def get(name):
    g = next(g for g, names in EXPECT.items() if name in names)
    return load(OUT / g / f"{name}.wav")


def sheet(names, cols, h=250, lo=40, hi=14000, span=62, **kw):
    return lambda: S.grid([S.panel(get(n), n, w=1500 // cols, h=h, lo=lo, hi=hi, span=span, **kw) for n in names], cols)


def wide(name, h=520, lo=35, hi=16000, span=72, win=8192):
    return lambda: S.panel(get(name), name, h=h, lo=lo, hi=hi, span=span, win=win)


PICTURES = {
    "music_mix": lambda: S.panel(sum(get(n) for n in STEMS), "all seven stems", h=620, lo=35, hi=16000, span=80, win=8192),
    "music_stems": lambda: S.stack([S.panel(get(n), n, h=300, lo=35, hi=16000, span=70, win=8192) for n in STEMS]),
    "song_finale": wide("song_finale"), "title_loop": wide("title_loop"), "night_layer": wide("night_layer"),
    **{n: wide(n, 420, 30, 16000, 62, 4096) for n in EXPECT["Ambience"]},
    "footsteps": sheet([f"foot_{q}_{i}" for q in ("grass", "dirt", "sand", "stone", "wood", "snow", "water") for i in (1, 2, 3)], 6),
    "stones": sheet(series("stone_tone*5"), 5, 420, span=66),
    "great_bell": wide("great_bell", 520, 40, 9000, 78, 8192),
    "bells_and_mallets": sheet(series("bell_small*3", "buoy_bell", "chime*6", "marimba*8", "handpan*8"), 6, span=66),
    "bird_songs": sheet(series("song_a*3", "song_b*3", "song_c*3"), 3, 320, 700, 14000, 60),
    "whale_songs": sheet(series("whale_song*4"), 2, 420, 30, 6000, 62),
    "animals": sheet(series("sheep*3", "duck*3", "cat_meow*2", "cat_purr", "fox*3", "dog*2", "frog*3", "owl*2", "gull*3", "deer_1", "rabbit_1", "fish_jump"), 6),
    "voices": sheet(series("voice_low*10", "voice_mid*10", "voice_high*10"), 10, 230, 60, 9000, 55),
    "water_and_air": sheet(series("swim_stroke*4", "splash_small*3", "splash_big", "skip_plip*4", "stone_throw", "oar*3", "glide_open", "glide_close", "jump_cloth",
                                  "sail_flap*2", "sail_whoosh", "kite_flutter", "wing_flap*3", "wing_burst", "ice_wind_gust"), 7),
    "wood_and_things": sheet(series("lever_creak", "capstan_creak*3", "gate_rise", "wood_creak*4", "rope_creak*3", "door_open", "door_close", "chest_open", "lantern_light",
                                    "fire_start", "mushroom_boing*3", "leaves_shake*3", "fruit_drop", "pick_up", "page_turn", "shutter", "land_soft", "land_hard", "snow_roll"), 7),
    "wonder": sheet(["discover", "wake_small", "wake_whale", "bloom", "ui_move", "ui_accept", "ui_back"], 4, 340),
}


if __name__ == "__main__":
    want = sys.argv[1:] or list(PICTURES)
    for w in want:
        print(S.save(PICTURES[w](), w))
