"""Puts the trailer together from the pictures that FilmRoll has written, with music, sounds and words.

    Blender -b --factory-startup -P tools/trailer/cut.py -- <folder with the scenes> <out.mp4> [width height]

Every scene is a folder of numbered pictures, thirty for each second. Cuts sit on the beats of the finale (72 a minute, slower toward the end)."""
import os
import sys
import wave

import bpy
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
args = sys.argv[sys.argv.index("--") + 1:]
FOLDER, OUT = args[0], args[1]
W, H = (int(args[2]), int(args[3])) if len(args) > 3 else (1920, 1080)
FPS, END = 30, 73.5


def beat(b):
    """Seconds at a beat of the finale: see end_clock() in tools/audio/music.py."""
    return b * 60 / 72 + 0.0075 * max(b - 52, 0) ** 2


# from this beat on: scene, second of the scene at which it starts, seconds of dissolve (0 is a cut)
CUT = [
    (0, "sea", 0.0, 1.6), (6, "still", 0.5, 0), (10, "dry", 0.4, 0), (13, "walk", 0.6, 0), (16, "lever", 0.7, 0),
    (19, "windmill", 1.3, 0), (20.5, "windmill", 4.4, 0), (22, "windmill", 6.2, 0),
    (24, "stones", 0.9, 0), (28, "falls", 0.6, 0), (32, "tree", 6.35, 0), (36, "lighthouse", 1.0, 0), (38, "lighthouse", 3.1, 0),
    (40, "bell", 0.6, 0), (42, "bell", 7.3, 0),
    (44, "run", 1.4, 0), (45, "dog", 1.2, 0), (46, "swing", 2.0, 0), (47, "snow", 2.0, 0), (48, "dandelion", 1.6, 0), (49, "glide", 1.0, 0), (51, "dolphin", 1.75, 0),
    (53, "fire", 0.9, 0.5), (55, "home", 0.8, 0.4), (57, "lanterns", 0.8, 0.5), (60, "whale", 10.7, 0.4), (64, "whale", 26.4, 0), (66, "scarf", 0.8, 0.3), (68, "ride", 0.45, 0.5), (72, "end", 0.4, 0.8),
]
# from second, to second, words, size, height in the picture (0 is the bottom), font
WORDS = [
    (1.4, 4.7, "The wind stopped years ago.", 78, 0.15, "Italic"),
    (8.6, 10.7, "The river ran dry.", 78, 0.15, "Italic"),
    (13.5, 15.6, "Wake it up.", 78, 0.15, "Italic"),
    (64.4, 73.0, "Stillwind", 210, 0.285, "Serif"),
    (66.8, 73.0, "Code, models, textures, music and this film", 50, 0.135, "Serif"),
    (67.3, 73.0, "were made by an AI in four days.", 50, 0.075, "Serif"),
]
# sound, second, how many dB below the music at that moment, second at which it is gone (0: to its end)
SOUNDS = [
    ("Ambience/sea_shore", 0.0, 7, 11.0), ("Sfx/lever_creak", 14.2, 5, 0), ("Sfx/sail_whoosh", 16.0, 7, 0), ("Ambience/waterfall", 23.33, 12, 26.9), ("Ambience/fire_crackle", 43.9, 9, 48.0),
    ("Creatures/whale_song_1", 51.2, 5, 0), ("Ambience/wind_glide", 54.4, 10, 63.5), ("Creatures/whale_song_3", 60.5, 8, 0),
]

scene = bpy.context.scene
r = scene.render
r.resolution_x, r.resolution_y, r.resolution_percentage, r.fps = W, H, 100, FPS
scene.frame_start, scene.frame_end = 1, round(END * FPS)
scene.display_settings.display_device = "sRGB"
for how in ("Standard", "NONE"):
    try:
        scene.view_settings.view_transform = how
        break
    except TypeError:
        pass
scene.sequencer_colorspace_settings.name = "sRGB"
strips = scene.sequence_editor_create().strips


def fade(strip, name, keys):
    """keys: (second, value) pairs."""
    for t, v in keys:
        setattr(strip, name, v)
        strip.keyframe_insert(name, frame=1 + t * FPS)


missing = []
for i, (b, name, start, dissolve) in enumerate(CUT):
    folder = f"{FOLDER}/{name}"
    pictures = sorted(f for f in os.listdir(folder) if f.endswith(".jpg")) if os.path.isdir(folder) else []
    if not pictures:
        missing.append(name)
        continue
    numbers = [int(f[:-4]) for f in pictures]
    t0 = beat(b) - (dissolve / 2 if i else 0)
    after = CUT[i + 1] if i + 1 < len(CUT) else None
    t1 = beat(after[0]) + after[3] / 2 if after else END
    first, count = 1 + round(t0 * FPS), round(t1 * FPS) - round(t0 * FPS)
    wanted = [round(start * FPS) + k for k in range(count)]
    if wanted[-1] > numbers[-1] + 15:
        print(f"CUT {name}: {wanted[-1] - numbers[-1]} pictures too short")
    k = 0
    names = []
    for w in wanted:  # rehearsals keep only some of the pictures: take the last one before
        while k + 1 < len(numbers) and numbers[k + 1] <= w:
            k += 1
        names.append(pictures[k])
    strip = strips.new_image(name=f"{i:02} {name}", filepath=f"{folder}/{names[0]}", channel=i + 1, frame_start=first, fit_method="FILL")
    for n in names[1:]:
        strip.elements.append(n)
    strip.blend_type = "ALPHA_OVER"
    if dissolve:
        fade(strip, "blend_alpha", [(t0, 0.0), (t0 + dissolve, 1.0)])

fonts = {}
for i, (t0, t1, words, size, high, font) in enumerate(WORDS):
    if font not in fonts:
        fonts[font] = bpy.data.fonts.load(f"{ROOT}/Assets/UI/Resources/Stillwind/Fonts/{font}.ttf")
    t = strips.new_effect(name=words[:20], type="TEXT", channel=60 + i, frame_start=1 + round(t0 * FPS), length=round((t1 - t0) * FPS))
    t.text, t.font, t.font_size, t.color = words, fonts[font], size * H / 1080, (1.0, 0.98, 0.93, 1.0)
    t.location = (0.5, high)
    t.anchor_x, t.anchor_y, t.alignment_x = "CENTER", "CENTER", "CENTER"
    t.use_shadow, t.shadow_color, t.shadow_blur, t.shadow_offset = True, (0.05, 0.05, 0.12, 0.9), 0.5, 0.03
    t.blend_type = "ALPHA_OVER"
    fade(t, "blend_alpha", [(t0, 0.0), (t0 + 0.7, 1.0), (t1 - 0.6, 1.0), (t1, 0.0)])

black = strips.new_effect(name="to black", type="COLOR", channel=80, frame_start=1 + round((END - 1.6) * FPS), length=round(1.6 * FPS))
black.color, black.blend_type = (0, 0, 0), "ALPHA_OVER"
fade(black, "blend_alpha", [(END - 1.6, 0.0), (END - 0.2, 1.0)])

def level(path, t0, t1):
    """How loud a sound is there, in dB: the loud half of its tenths of a second."""
    with wave.open(path) as w:
        rate, n = w.getframerate(), w.getnchannels()
        w.setpos(min(int(t0 * rate), w.getnframes() - 1))
        a = np.frombuffer(w.readframes(int((t1 - t0) * rate)), "<i2").astype(np.float64) / 32768
    a = a[: len(a) // (rate // 10 * n) * (rate // 10 * n)].reshape(-1, rate // 10 * n)
    p = np.sort((a * a).mean(1))[len(a) // 2:]
    return 10 * np.log10(p.mean() + 1e-12)


music = strips.new_sound(name="finale", filepath=f"{ROOT}/Assets/Audio/Music/song_finale.wav", channel=90, frame_start=1)
music.volume = 0.86
for i, (name, t0, below, gone) in enumerate(SOUNDS):
    path = f"{ROOT}/Assets/Audio/{name}.wav"
    if not os.path.exists(path):
        path = next((f"{ROOT}/Assets/Audio/{name}_{k}.wav" for k in range(1, 9) if os.path.exists(f"{ROOT}/Assets/Audio/{name}_{k}.wav")), None)
    if path is None:
        missing.append(name)
        continue
    loud = min(music.volume * 10 ** ((level(f"{ROOT}/Assets/Audio/Music/song_finale.wav", t0, gone or t0 + 3) - level(path, 0, 4) - below) / 20), 2.0)
    print(f"CUT {name}: volume {loud:.2f}")
    s = strips.new_sound(name=name, filepath=path, channel=91 + i, frame_start=1 + round(t0 * FPS))
    s.volume = loud
    if gone:
        fade(s, "volume", [(t0, 0.0), (t0 + 0.8, loud), (gone - min(4, (gone - t0) / 2), loud), (gone, 0.0)])

if missing:
    print("CUT missing:", ", ".join(missing))
r.use_sequencer = True
r.image_settings.media_type = "VIDEO"
r.image_settings.file_format = "FFMPEG"
f = r.ffmpeg
f.format, f.codec, f.constant_rate_factor, f.ffmpeg_preset, f.gopsize = "MPEG4", "H264", "HIGH", "GOOD", 30
f.audio_codec, f.audio_bitrate, f.audio_mixrate, f.audio_channels = "AAC", 192, 48000, "STEREO"
r.filepath = OUT
r.use_file_extension = False
bpy.ops.render.render(animation=True)
print("CUT done", OUT, os.path.getsize(OUT) // 1024, "KB")
