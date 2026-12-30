#!/usr/bin/env python3
"""Cuts the chosen pictures to the size the book needs. The list below names the picture in the book, the file it comes from, and which part of it.

    python3 pics.py <folder with the pictures from the game>
"""
import os, sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SIZES = {"hero": 1900, "wide": 1700, "half": 1000, "third": 700, "card": 560, "small": 440}


def cut(source, name, ratio, width, middle=(0.5, 0.5), closer=1.0):
    """middle: which point of the source comes to the middle, 0 to 1. closer: 2 shows half as much."""
    im = Image.open(source).convert("RGB")
    width = round(width * 0.86)  # sharp enough for paper, and the book stays easy to send
    w = min(im.width, im.height * ratio) / closer
    h = w / ratio
    x = min(max(middle[0] * im.width - w / 2, 0), im.width - w)
    y = min(max(middle[1] * im.height - h / 2, 0), im.height - h)
    im = im.crop((round(x), round(y), round(x + w), round(y + h)))
    if im.width > width:
        im = im.resize((width, round(width / ratio)), Image.LANCZOS)
    im.save(os.path.join(HERE, "pictures", name + ".jpg"), quality=82, optimize=True, progressive=True)


# name in the book: (file, shape, width[, middle, closer]). Files are folder/name without .jpg
P = {}


def add(kind, shape, width, **which):
    for name, source in which.items():
        source = source if isinstance(source, tuple) else (source,)
        P[kind + name] = (source[0], shape, width) + source[1:]


HERO = 210 / 108
add("", 210 / 297, 1500, cover="final/cover_1")
add("", 3 / 4, 1050, contents="final/contents_1")
add("", 16 / 10, 1280, title="menus/01_title", choose="menus/03_who", settings="menus/02_settings", photo_menu="menus/08_photo_more",
    journal_page="menus/07_journal", journal_map="menus/07_journal_map", journal_map2="menus/07_journal_map", way_arrow="menus/06_walk",
    way_compass="touch/09_CompassArrow_14", way_sign="touch/22_Curio_14", things_prompt="touch/08_Chest_0")
add("", 16 / 6.4, 1280, first_steps=("menus/06_walk", (0.5, 0.82)))
add("", HERO, 1900, arrive="menus/05_ashore", play_hero=("scenes/glide/0156", (0.5, 0.45)), film_1="final/island_hero_3", wake_hero="final/wake_hero", people_hero="final/people_hero_3",
    homes_hero="final/homes_hero_0", animals_hero="scenes/cat/0072", things_hero="scenes/lanterns/0060", sky_hero="final/sky_hero_1", secrets_hero="films/6_tree/0072",
    journal_hero="final/seat_3", end_hero="scenes/end/0144")
add("", 16 / 7.4, 1900, walks="final/walks_1")
add("", 16 / 8.2, 1900, back="final/sky_hero_2")
add("", 4 / 3, 1000, film_2=("menus/04b_film", (0.5, 0.5), 1.28), end_eye="films/9_whale/0420")
add("move_", 4 / 3, 900, run="final/move_run_0", soft="final/move_soft_0", jump="final/move_jump_1", swim="final/move_swim_0", bounce=("scenes/bounce/0084", (0.45, 0.6)),
    row="scenes/row/0060")
add("move_", 4 / 4.6, 900, rise="final/move_rise_2")
add("move_", 16 / 9, 1200, glide="films/7_lighthouse/0372")

# the six sleeping places: awake, asleep, and the hand that wakes them
add("wake_", 16 / 8.6, 1500, windmill_awake="final/wake_windmill_awake2", stones_awake="films/3_stones/0024", gate_awake="final/wake_gate_awake2", tree_awake="films/6_tree/0264",
    lighthouse_awake="final/wake_lighthouse_awake3", bell_awake="films/8_bell/0216")
add("wake_", 16 / 9.4, 1000, **{k + "_asleep": f"final/wake_{k}_asleep" for k in ("windmill", "stones", "gate", "tree", "lighthouse", "bell")})
add("wake_", 16 / 9.4, 1000, windmill_do="scenes/lever/0060", stones_do="films/3_stones/0000", gate_do="touch/07_CapstanBar_14", tree_do="things/79_Wisp_x_s", lighthouse_do="films/7_lighthouse/0036", bell_do="films/8_bell/0000")

add("p_", 4 / 4.7, 800, wren="final/p_wren_1", tam="final/p_tam_1", ines="final/p_ines_4", bram="final/p_bram_1", sol="final/p_sol_2", juno="final/p_juno_2", pip="final/p_pip_2")
add("", 16 / 8, 1500, people_evening="final/people_evening_1")
add("h_", 16 / 9.6, 1280, wren_in="visit/wren_03_cup", bram_in="visit/bram_02_flour_sack", juno_in="visit/juno_04_piano", pip_in="visit/pip_02_marble_run", ines_in="visit/ines_04_suncatcher",
    home_in="visit/yours_16_relief")
add("h_", 4 / 3.6, 800, wren_out="final/h_wren_out_1", bram_out="final/h_bram_out_0", juno_out="final/h_juno_out_1", pip_out="final/h_pip_out_0", ines_out="final/h_ines_out_0", home_out="final/h_home_out_0")
add("", 16 / 10, 1200, homes_night="final/homes_night", animals_friend="final/animals_friend_3", animals_dog="scenes/dog/0072", animals_dolphin="scenes/dolphin/0048")

add("a_", 4 / 3, 640, fox="final/a_fox_2", deer=("scenes/deer/0012", (0.42, 0.5), 1.5), rabbit=("final/rabbit2_6", (0.5, 0.6), 1.1), sheep="final/a_sheep_2", cat="final/a_cat_0", dog="final/a_dog_1", duck="final/a_duck_5",
    gull="final/a_gull_2", songbird="final/a_songbird_1", distant_birds="final/a_distant_birds_4", owl="final/a_owl_5", frog="final/a_frog_0", crab="final/a_crab_2", sea_turtle="final/a_sea_turtle_2",
    dolphin=("scenes/dolphin/0036", (0.4, 0.4), 1.6), manta_ray=("final/a_manta_ray_6", (0.5, 0.6), 1.5), fish="final/a_fish_2", butterfly=("final/a_butterfly_2", (0.5, 0.45), 1.8),
    dragonfly=("final/a_dragonfly_3", (0.45, 0.45), 1.8), firefly=("final/sky_flies_4", (0.6, 0.6), 1.6), bee=("things/17_Curio_x_s", (0.5, 0.45), 1.3), moth=("final/a_moth_1", (0.45, 0.35), 1.4))

add("sky_", 16 / 10, 1200, fair="final/sky_fair_1", rain="final/sky_rain_0", mist="final/sky_mist_0", snow="final/sky_snow_0", bow="final/bow_0", stars=("toys/stars_3", (0.42, 0.34), 1.9), aurora="final/sky_aurora_0",
    flies="final/sky_flies_4")
add("look_", 4 / 3.4, 700, **{k: f"final/look_{k}" for k in ("natural", "golden", "watercolour", "moonlight", "oldfilm")})
add("", 16 / 11, 1000, music_drum="final/t_steel_drum_0")
add("end_", 16 / 9, 1100, song="films/9_whale/0552", over="films/9_whale/0816")
add("end_", 16 / 8, 1500, ride="scenes/ride/0024")
add("end_", 16 / 9.6, 1100, scarf="scenes/scarf/0108")
add("", 1, 1024, map="final/map")

# wide ones and small ones that show what the words cannot
add("", 16 / 6.2, 1500, island_south="final/island_hero_1", island_east=("final/island_hero_2", (0.5, 0.6)), music_wide="final/music_0", night_wide="scenes/night/0072", 
    end_break="films/9_whale/0216", animals_deer="final/animals_hero_3")
add("secret_", 16 / 8, 1500, lights="scenes/lanterns/0120", model="visit/yours_16_relief", back=("visit/whale_back", (0.4, 0.62), 1.3))
add("play_", 16 / 10, 1000, kite="scenes/kite/0060", swing="scenes/swing/0048")
add("play_", 16 / 6, 1500, wide=("scenes/dandelion/0060", (0.5, 0.55)))
add("hello_", 4 / 2.7, 800, **{"1": "films/7_lighthouse/0372", "2": "scenes/dolphin/0060", "3": "scenes/fire/0060"})
add("isle_", 4 / 2.7, 800, **{"1": "final/edge_sea", "2": "scenes/deer/0048", "3": "scenes/snow/0024"})
add("thai_", 16 / 8.2, 1100, **{"1": ("thai/talk2", (0.5, 0.62), 1.15), "2": ("thai/book", (0.5, 0.42), 1.02)})
add("room_", 16 / 9.6, 800, dough="visit/bram_01_dough", hearth="visit/wren_04_hearth", bed="visit/pip_01_bed", gramophone="visit/juno_01_gramophone", easel="visit/ines_02_easel", sleep=("visit/yours_02_bed_on_it", (0.4, 0.6), 1.3))
add("hour_", 4 / 2.75, 1000, **{str(i): (f"final/hour_{i}", (0.5, 0.55)) for i in range(1, 7)})

# the places: one picture each, named like them
add("pl_", 16 / 10, 640, **{k: "final/pl_" + k for k in """bay cherry_terrace forest_gate harbour high_camp lake_dock lantern_falls lavender_field long_beach market old_pier orchard pasture picnic_spot river_mill
    stillwater_village stone_bridge the_east_lighthouse the_heart_tree the_hill_swing the_lake the_lake_gate the_moss_ruins the_old_windmill the_singing_stones the_summit_bell the_tiny_island the_warm_pool the_west_forest
    village_well west_coast_camp wheat_field wooden_bridge""".split()}, floating_rocks="final/rock_0", world_s_edge="final/edge_4")

# the things: s = seen from the side
add("t_", 4 / 3, 640, apple="things/38_FoodBasket_40_s", fruit_basket="things/38_FoodBasket_14_s", apple_tree="final/t_apple_tree_1", cherry_tree="final/t_cherry_tree_1", pine="final/t_pine_5", other_trees="final/t_other_trees_1",
    palm="final/t_palm2_1", coconut="final/t_coconut", bread="final/t_bread_0", barrel="things/54_Pushable_28_s", crate="things/55_Pushable_14_s", sack="things/56_Pushable_14_s", pumpkin=("things/57_Pushable_28_s", (0.5, 0.55), 1.7),
    bucket="things/53_Pushable_28_s", bench="final/t_bench_0", log_seat="final/t_log_seat_0", stool="final/t_stool_1", picnic_blanket="final/t_picnic_blanket_0", pier_edge="final/t_pier_edge_1", pier_ladder="final/t_pier_ladder_1",
    hammock="things/47_LieSpot_14_s", small_bell="final/t_small_bell_1", buoy="final/t_buoy_1", wind_chimes="things/77_WindChime_05_s", steel_drum="final/t_steel_drum_1", marimba="things/42_Instrument_14_s",
    crystal="things/30_Curio_14_s", stone_lantern="final/t_stone_lantern_1", lantern_post="final/t_lantern_post_0", brazier="final/t_brazier_0", campfire="things/06_Campfire_14_s", paper_lantern="things/62_SkyLanterns_14_s",
    telescope="things/68_Telescope_05_s", tent="things/19_Curio_14", chest="things/08_Chest_28_s", mailbox="things/18_Curio_14_s", signpost=("touch/22_Curio_14", (0.5, 0.5), 1.5), notice_board="things/21_Curio_14_s",
    washing_line="things/13_Curio_14_s", round_table="things/16_Curio_28_s", fence_gate="things/36_Door_14_s", scarecrow="things/24_Curio_14_s", beehive="things/17_Curio_x_s", flowers_in_pots="things/26_Curio_14_s",
    broom="things/28_Curio_05_s", mushroom_to_poke="things/20_Curio_14_s", driftwood="things/15_Curio_14_s", crab_trap="things/25_Curio_14_s", fishing_nets="things/32_Curio_14_s", fishing_rod="things/12_Curio_28_s",
    market_stall="things/29_Curio_14_s", bird_bath="things/27_Curio_14_s", moored_sailboat="things/48_Moored_14", paper_boat="things/05_BoatBox_28_s", flat_stone="final/t_flat_stone_1", fish_food="things/37_FishFood_28_s",
    well="things/76_WellCrank_14", spare_glider="things/31_Curio_14_s", dandelions="things/33_Dandelions_28_s", swallow_kite=("things/66_SwallowKite_14_s", (0.5, 0.5), 1.0), kite_on_a_string="things/43_KiteLine_28_s",
    pinwheel="things/52_Pinwheel_28_s", wind_compass="things/09_CompassArrow_05_s", dolphin_fin=("scenes/dolphin/0036", (0.62, 0.42), 1.9), swing="things/67_SwingSeat_05_s", rowboat="things/58_Rowboat_14_s",
    little_red_toadstool="final/t_little_red_toadstool_0", bouncing_mushrooms=("scenes/bounce/0084", (0.45, 0.6)), snowman="things/23_Curio_14_s", paint_on_a_canvas="things/10_Curio_14_s", stone_pile="things/11_Curio_14_s",
    haystack="things/14_Curio_05_s", snowball=("scenes/snow/0072", (0.5, 0.5), 1.5), star_drawing_spot="things/64_StarPictures_14_s", painting_easel="things/49_PaintingEasel_14_s", sand_castle="things/59_SandCastle_14_s",
    soap_bowl_and_hoop=("scenes/soap/0036", (0.5, 0.55), 1.4), cart="things/01_Barrow_28_s", wheelbarrow="things/02_Barrow_28_s", warm_pool="things/41_HotSpring_14_s")

# the 46 sketches come from the pages of the journal: page, column, row (columns 0 and 1 are the left page, 2 and 3 the right one; .5 stands in the middle of a page)
PAGES = [(1, "0a 1a 0b 1b 2a 3a 2.5b"), (2, "0a 1a 0b 1b 2a 3a 2.5b"), (3, "0a 1a 0.5b"), (3, "2a 3a 2b 3b"), (4, "0a 1a 0.5b 2a 3a 2.5b"), (5, "0a 1a 0b 1b 2a 3a 2.5b"),
         (6, "0a 1a 0.5b 2a 3a 2.5b"), (7, "0a 1a 0.5b 2a 3a 2.5b")]


def sketches(source):
    n = 0
    for page, cards in PAGES:
        im = Image.open(f"{source}/ui/book_{page}.png").convert("RGB")
        for card in cards.split():
            n += 1
            x = {"0": 93, "1": 206, "0.5": 151, "2": 345, "3": 458, "2.5": 405}[card[:-1]] * 2560 / 620
            y = {"a": 117, "b": 251}[card[-1]] * 2560 / 620
            im.crop((round(x - 190), round(y - 168), round(x + 190), round(y + 130))).save(os.path.join(HERE, "pictures", f"j_{n:02d}.jpg"), quality=88)
    return n


if __name__ == "__main__":
    source = sys.argv[1]
    os.makedirs(os.path.join(HERE, "pictures"), exist_ok=True)
    missing = []
    for name, (file, shape, width, *rest) in P.items():
        path = next((f"{source}/{file}{e}" for e in (".jpg", ".png") if os.path.exists(f"{source}/{file}{e}")), None)
        if path is None: missing.append(f"{name} <- {file}")
        else: cut(path, name, shape, width, *rest)
    print(len(P) - len(missing), "pictures,", sketches(source), "sketches; missing:", ", ".join(missing) or "none")
