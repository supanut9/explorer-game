#!/usr/bin/env python3
"""Makes the game book of Stillwind: index.html from the texts below, the facts in facts/ and the pictures in pictures/, then the PDF.

    python3 build.py            writes index.html
    python3 build.py pdf        writes index.html and Stillwind-Game-Book.pdf (needs Google Chrome)

The facts were read from the code of the game. Each one names its source. Change a fact there, not here.
"""
import html, json, os, re, subprocess, sys, tempfile

from words import CLOSER, INSIDE, PLACE, SECRETS

HERE = os.path.dirname(os.path.abspath(__file__))
VERSION, WHEN = "2.0.0", "December 2026"
CHROME = os.environ.get("CHROME", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome")
TABS = {"start": ("Welcome", "#d3bf8e"), "play": ("How to play", "#d99a5b"), "island": ("The island", "#df8468"), "wake": ("Six places", "#86b27c"), "people": ("People", "#d58e8e"),
        "homes": ("Homes", "#c79a6b"), "animals": ("Animals", "#e9a64f"), "things": ("Things to do", "#63aaa8"), "sky": ("The sky", "#9394cb"), "journal": ("Journal", "#d3bf8e"),
        "secrets": ("Secrets", "#b98aa8"), "end": ("The end", "#8fb0c4"), "help": ("Help", "#b9b28f")}
pages, contents, missing = [], [], set()


def facts(name):
    with open(os.path.join(HERE, "facts", name + ".json"), encoding="utf-8") as f:
        return json.load(f)


KEYS = {"Interact": "E", "Move": "W A S D", "Look": "Mouse", "Sprint": "Shift", "Jump": "Space", "Journal": "Tab", "Photo": "P", "Walk": "C", "Use": "Left button", "WalkOn": "R", "Emote": "G", "Map": "M"}


def say(text):
    """Text for the page: [E] becomes a key, *word* a word in the title font."""
    t = html.escape(str(text), quote=False)
    t = re.sub(r"\[([^\]]+)\]", lambda m: '<span class="key">' + KEYS.get(m.group(1), m.group(1)) + "</span>", t)
    return re.sub(r"\*([^*]+)\*", r"<b>\1</b>", t)


def p(*texts, cls=""):
    return "".join(f'<p class="{cls}">{say(t)}</p>' if cls else f"<p>{say(t)}</p>" for t in texts)


def ul(items, cls=""):
    return f'<ul class="{cls}">' + "".join(f"<li>{say(i)}</li>" for i in items) + "</ul>"


def steps(items):
    return '<ol class="steps">' + "".join(f"<li>{say(i)}</li>" for i in items) + "</ol>"


def img(name, alt="", style=""):
    if not os.path.exists(os.path.join(HERE, "pictures", name + ".jpg")):
        missing.add(name)
        return f'<div style="aspect-ratio:16/10;background:#b9ad95;{style}">{name}</div>'
    return f'<img src="pictures/{name}.jpg" alt="{html.escape(alt or name)}" style="{style}">'


def photo(name, caption="", cls="", ratio=""):
    style = f"aspect-ratio:{ratio};object-fit:cover;" if ratio else ""
    return f'<figure class="photo {cls}">{img(name, caption, style)}' + (f"<figcaption>{say(caption)}</figcaption>" if caption else "") + "</figure>"


def row(kind, *cells):
    return f'<div class="row {kind}">' + "".join(f"<div>{c}</div>" for c in cells) + "</div>"


def note(title, body, cls="tip"):
    return f'<div class="note {cls}">' + (f"<h3>{say(title)}</h3>" if title else "") + body + "</div>"


def head(kicker, title):
    return (f'<div class="kicker">{say(kicker)}</div>' if kicker else "") + f"<h1>{say(title)}</h1>"


def hero(picture, kicker, title):
    return f'<div class="hero">{img(picture, title)}<div class="kicker">{say(kicker)}</div><h1>{say(title)}</h1></div>'


def sheet(tab, *body, entry="", cls=""):
    """One page. entry: its line in the contents."""
    number = len(pages) + 1
    if entry:
        contents.append((number, entry, tab))
    name, colour = TABS.get(tab, ("", "#d3bf8e"))
    place = 24 + list(TABS).index(tab) * 18 if tab in TABS else 24
    side = f'<div class="tab" style="top:{place}mm">{name}</div>' if tab else ""
    foot = "" if "full" in cls else f'<div class="foot">{number}</div>'
    pages.append(f'<section class="sheet {cls}" id="p{number}" style="--tab:{colour}">{side}' + "".join(body) + foot + "</section>")


def table(rows, head=None, widths=None):
    cols = "<colgroup>" + "".join(f'<col style="width:{w}">' for w in widths) + "</colgroup>" if widths else ""
    top = "<tr>" + "".join(f"<th>{say(h)}</th>" for h in head) + "</tr>" if head else ""
    return f"<table>{cols}{top}" + "".join("<tr>" + "".join(f"<td>{say(c)}</td>" for c in r) + "</tr>" for r in rows) + "</table>"


# ---------------------------------------------------------------- the six places

LANDMARKS = [
    ("The Old Windmill", "On the hill west of the village", "windmill", "The hill breathes out.",
     "Four sails strain against the brake. They creak and shake off dust.",
     ["Find the lever beside the door.", "Choose *Pull the lever* and keep holding [Interact]. It catches six times before the sails start."],
     "Each catch shakes the sails, so you can see that it works. A quick tap is enough as well: the explorer then keeps pulling for you.",
     ["The sails shudder, turn, and speed up in every gust.", "Bram stops waiting on the step and goes to work in a cloud of flour."],
     "Blow on the tiny windmill of the model island in your house. The real one gets a puff of wind.", "Harp and thumb piano"),
    ("The Singing Stones", "In the meadow north of the village", "stones", "The meadow answered.",
     "Five stones of different heights stand in a ring. They light up one by one as they sing.",
     ["Walk into the ring. Watch and listen.", "Touch the stones in the same order.", "The answer, if you want it: number the stones from the tallest (1) to the shortest (5) and play *1, 2, 4, 3, 5*."],
     "A wrong stone only brings the song back. After three misses the next stone pulses and hums to help you.",
     ["All stones sound together, and a wave of flowers opens across the meadow, 150 metres wide."],
     "Play whatever you like on them. Later the whole song calls somebody very large.", "Glass tones and wind chimes"),
    ("The Lake Gate", "At the lake in the north-east", "gate", "The water remembers the way.",
     "A lowered gate holds the lake back. A big wheel with bars stands beside it.",
     ["Choose *Push the big wheel* at one of the bars.", "Then walk. Keep pushing for two and a half turns."],
     "The bar bends before it gives. If you let go, a catch keeps what you have won.",
     ["The gate rises, and the water runs down the dry river to the sea.", "Lantern Falls begins to fall. The wheel of the old watermill turns.", "Fish gather in the new river."],
     "Follow the water down to the mill and listen to its wheel.", "Soft strings, and violins that answer the flute"),
    ("The Heart Tree", "Deep in the West Forest", "tree", "Three lights, home at last.",
     "A seed rests in the hollow of a huge trunk. Three small lights are missing.",
     ["*Blue-green* circles in the open, east of the tree. Touch it.", "*Gold* hides in a hollow log, a short walk to the north-west. Choose *Reach into the log*.", "*Pink* waits in the north-east and leads you through four clearings. Follow until it rests.", "Walk each light back to the trunk and wait while it winds its way home. One by one or all together, as you like."],
     "Touch the seed, and the lights answer. Stand still for a moment, and a light that follows you shows the way to the tree.",
     ["The seed begins to beat. Light climbs the bark into the crown and spreads through the forest.", "Petals fall, and fireflies gather, most of all at night."],
     "Choose *Feel the heart beat* for a shower of petals. Then try the big red mushrooms.", "Wooden flute"),
    ("The East Lighthouse", "On the east coast", "lighthouse", "Far out, somebody saw it.",
     "The high lamp is dark. A little flame flickers and goes out.",
     ["Climb the stairs to the lamp.", "Choose *Turn the lamp wheel* and hold [Interact] for one and a half turns."],
     "The wheel catches after every bit of the way and slips back a little when you let go. Choose *Turn it further* to go on.",
     ["The flame catches, the lens turns, and its beam sweeps the sea.", "Sailing boats appear far out and answer the light with their bells."],
     "Come back at night, when the light is at its best. If Sol is outside, you may name a star.", "Low horns and bass"),
    ("The Summit Bell", "On top of the northern mountain", "bell", "One note, and the sky cleared.",
     "A log hangs beside a bronze bell, high up in the mist.",
     ["Choose *Pull the log back* and hold [Interact] until the words turn to: *Let go of E now!*", "Let go. The log swings and strikes."],
     "A weak strike sounds too, but it wakes nobody. Pull the log back further and try again.",
     ["A ring of sound spreads out, the mist lifts, and the sky clears.", "From now on winds rise along the cliffs and carry your glider up.", "On clear nights the northern lights can appear."],
     "Ring it again whenever you like. Later a strong strike is heard very far up.", "Frame drum, a gourd full of seeds, and distant voices"),
]


def landmarks():
    sheet("wake", hero("wake_hero", "Chapter four", "Six sleeping places"),
          p("When the great wind left, six places on the island fell asleep. Waking them is the heart of the game. You choose the order. Each one is a small thing to do with your own hands, and none of them can go wrong.", cls="lead"),
          row("c2", "<h2>Every time a place wakes</h2>" + ul(["Colour spreads over the land around it.", "The wind grows stronger. Animals become livelier, and the birds sing louder.", "A new instrument joins the music of the island.", "A petal opens in your journal. Walk up to the *wind compass* in the village to light its petal there, too.", "Something new stands in your own house: a little music box plays this part of the music."]),
              "<h2>And after some of them</h2>" + ul(["The first two lift the haze over the island.", "From the second on it can rain, from the third on there are showers.", "The sixth one … see for yourself."]) + note("Lost?", p("Follow the red arrow, or open the map with [Map]: the big red *?* marks a good place to go next. The windmill comes first, then whatever is near."))),
          '<div class="cards x3" style="gap:2.4mm 3mm">' + "".join(f'<div class="card"><img src="pictures/wake_{key}_awake.jpg" alt="{name}" style="aspect-ratio:16/8"><div class="t" style="padding:.8mm 1mm .2mm"><h3 style="font-size:11.6pt">{name} <span class="soft" style="font-size:9.6pt">· page {len(pages) + 1 + n}</span></h3></div></div>' for n, (name, _, key, *_) in enumerate(LANDMARKS, 1)) + "</div>",
          entry="Six sleeping places")
    for n, (name, where, key, line, asleep, todo, stuck, wakes, later, music) in enumerate(LANDMARKS, 1):
        sheet("wake", head(f"Sleeping place {n} of 6", name), f'<p class="hand soft" style="margin-top:-2mm">{say(where)}</p>',
              photo(f"wake_{key}_awake", "", "tape", "16/7" if key == "tree" else "16/8.6"),
              row("c2", photo(f"wake_{key}_asleep", asleep, "l1", "16/9.4"), photo(f"wake_{key}_do", "“" + line + "”", "r1", "16/9.4")),
              row("c2", "<h2>What to do</h2>" + steps(todo) + note("If you get stuck", p(stuck)),
                  "<h2>What wakes up</h2>" + ul(wakes) + "<h3 style='margin-top:3mm'>Come back later</h3>" + p(later) + f'<p style="margin-top:3mm"><span class="badge">New in the music</span> {say(music)}</p>'))


# ---------------------------------------------------------------- the seven villagers

PEOPLE = {
    "Wren": ("wren", "The oldest person on the island, and the best at sitting still. Wren knows every story, and is knitting something very, very long.",
             ["Sit down on the same bench and wait quietly: Wren tells a whole story.", "Later, look in at the house with the red letterbox."]),
    "Tam": ("tam", "Fishes from the end of the pier, mends the nets, and has a deal with a gull.",
            ["Stand by when the float dips and choose *Help pull*. What comes up is not always a fish."]),
    "Ines": ("ines", "Paints by the camp and sleeps there too, close to the light. The studio in the village is open to you.",
             ["Choose *Let Ines paint you* and hold still for four seconds.", "Finish the big picture in the studio, then talk to Ines again."]),
    "Bram": ("bram", "Grinds the wheat and bakes the bread. While the mill sleeps, Bram sits on its step and waits.",
             ["Bake your own loaf in the round house: knead five times, then into the oven.", "Bring back a warm one to share."]),
    "Sol": ("sol", "Looks after the lighthouse and counts the sails. Goes to bed late, and later still once the lamp is lit.",
            ["Light the lamp, come in the evening and choose *Name a star*.", "Look through the telescope."]),
    "Juno": ("juno", "Plays marimba and drum in the square, all day long.",
             ["Play any instrument nearby and wait for the answer.", "At Juno's house: start the metronome, then sit down at the little piano."]),
    "Pip": ("pip", "The fastest person on the island, says Pip.",
            ["Choose *Play catch with Pip* while it is light, before about seven in the evening.", "Your score is on a slate in Pip's room."]),
}


def people():
    folk = {v["name"]: v for v in facts("villagers")}
    sheet("people", hero("people_hero", "Chapter five", "Seven neighbours"),
          p("Seven people live on the island. They have their own days: they get up, work, sit on their favourite bench, and go home in the evening. They remember what you did, and they have something to say about it.", cls="lead"),
          row("c2", "<h2>How to be a good neighbour</h2>" + ul(["Walk up and look at somebody, and they greet you. [Emote] waves, and they wave back.", "*Talk to* somebody again later. They have news, clues and stories, and new ones after every place you wake.", "Hold an apple or fresh bread and choose *Share it with …*.", "Everybody notices what you carry, what you play, whether you are wet, and who you have been petting."]),
              "<h2>In the evening</h2>" + ul(["From about seven the windows light up. *Knock* and go in.", "Wren, Pip, Bram and Juno sit in their own chair then, and are glad about a visitor.", "You may go in by day as well, when nobody is home. They might mention it."]) + note("Everybody at a glance", table([[n, folk[n]["calling"]] for n in PEOPLE], widths=["28%", "72%"]))),
          entry="Seven neighbours")
    cells = []
    for name, (key, about, ways) in PEOPLE.items():
        v = folk[name]
        day = [[f"{d['from']} – {d['to']}".replace(" (00:00 with the lamp lit)", "*").replace("21:36*", "21:36*"), f"{d['doing'][0].upper() + d['doing'][1:]}, {d['place'][0].lower() + d['place'][1:]}"] for d in DAYS[name]] if name in DAYS else []
        cells.append('<div style="flex:1;display:flex;flex-direction:column;gap:3mm">' + row("w23", photo("p_" + key, "", "tape l1", "4/4.7"),
                     f'<h1>{name}</h1><p class="hand soft">{say(v["calling"])}</p>' + p(about) + f'<p class="quote" style="margin:2.4mm 0">“{say(QUOTES[name])}”</p>' + "<h3>Try this</h3>" + ul(ways) + f'<p class="small soft" style="margin-top:2mm">Look closer: {say(CLOSER[name])}</p>') +
                     '<div class="small">' + table(day, widths=["24%", "76%"]) + "</div></div>")
    cells.append('<div style="flex:1;display:flex;flex-direction:column;gap:3mm">' + photo("people_evening", "Lights in the windows: somebody is at home.", "r1", "16/8") + note("Clocks and people", p("Times are hours of the island's own day. The hour also changes the light, the animals and the music. If you want to meet somebody, sit down on a bench or by a fire: time then passes much faster.")) + "</div>")
    for i in range(0, len(cells), 2):
        sheet("people", *cells[i:i + 2])


DAYS = {
    "Wren": [{"from": "06:18", "to": "11:30", "place": "On the north bench", "doing": "sits in the sun"}, {"from": "11:30", "to": "16:00", "place": "At the well", "doing": "visits the well"}, {"from": "16:00", "to": "19:54", "place": "On the south bench", "doing": "watches the evening come"}],
    "Tam": [{"from": "05:06", "to": "11:48", "place": "At the end of the pier", "doing": "fishes"}, {"from": "11:48", "to": "15:00", "place": "At the harbour", "doing": "mends the nets"}, {"from": "15:00", "to": "17:48", "place": "At the end of the pier", "doing": "fishes again"}, {"from": "17:48", "to": "20:18", "place": "On the harbour bench", "doing": "rests"}],
    "Ines": [{"from": "06:48", "to": "12:36", "place": "At the easel by the camp", "doing": "paints"}, {"from": "12:36", "to": "14:00", "place": "On the log", "doing": "has a break"}, {"from": "14:00", "to": "18:00", "place": "At the easel by the camp", "doing": "paints on"}, {"from": "18:00", "to": "21:00", "place": "At the camp", "doing": "sits by the fire"}],
    "Bram": [{"from": "05:42", "to": "19:18", "place": "On its step while the mill sleeps, inside the work once it turns", "doing": "is at the windmill"}, {"from": "09:48", "to": "11:00", "place": "Also from 13:00 and from 16:00", "doing": "looks after the wheat"}],
    "Sol": [{"from": "05:18", "to": "10:18", "place": "At the lighthouse", "doing": "watches the tower"}, {"from": "10:18", "to": "14:00", "place": "At the telescope", "doing": "looks out to sea"}, {"from": "14:00", "to": "17:30", "place": "At the lighthouse", "doing": "watches the tower"}, {"from": "17:30", "to": "21:36", "place": "At the telescope, until midnight once the lamp is lit", "doing": "looks out to sea"}],
    "Juno": [{"from": "07:00", "to": "11:00", "place": "In the square", "doing": "plays the marimba"}, {"from": "11:00", "to": "14:00", "place": "In the square", "doing": "plays the drum"}, {"from": "14:00", "to": "18:00", "place": "In the square", "doing": "plays the marimba"}, {"from": "18:00", "to": "20:30", "place": "In the square", "doing": "plays the drum"}],
    "Pip": [{"from": "06:06", "to": "19:36", "place": "Round and round the square", "doing": "runs"}, {"from": "10:00", "to": "10:07", "place": "Also at 15:00", "doing": "stops at the well, very shortly"}],
}
QUOTES = {"Wren": "My bench used to be the cat's. We talked about it. I won.", "Tam": "The gull and I have a deal. It gets my lunch.", "Ines": "I start with the shadows. They leave first.", "Bram": "Flour gets everywhere. I found some in my other flour.",
          "Sol": "The horizon looks level. I check.", "Juno": "Silence is a good note too.", "Pip": "I can get round the well before my shadow."}


# ---------------------------------------------------------------- the six houses

HOMES = [
    ("Yours", "home", "Your own house", "North-west of the well, with a low red roof. The door is not locked.", "It stood empty until you came. There is a bed with a quilt, a model of the whole island, seven little music boxes, a barometer, and six frames that wait for your own photos.",
     "Tap on the roof of your own house on the model island. Then listen. And try the barometer more than once: it does not only *tell* the weather."),
    ("Wren", "wren", "Wren's house", "On the north side of the square. It is the one with the red letterbox.", "A fire, a kettle, a tall clock, and wool everywhere.", "Pour yourself some tea, sit down in the rocking chair and sip it. Nothing happens. It is lovely."),
    ("Pip", "pip", "Pip's house", "In the north-east, under teal roofs.", "The room of somebody who never sits still: a marble run, paper whales on strings, and a very springy bed.", "Jump at the very moment you land on the bed, and you go higher every time."),
    ("Bram", "bram", "The bakery", "In the west: the round house with the straw roof.", "Bram's big oven, dough on the table, sacks of flour, and a row of ladles that ring.", "Fresh bread makes friends. Take a loaf outside for the ducks, the fox, or a neighbour."),
    ("Juno", "juno", "Juno's house", "In the north-west, with a balcony over the door.", "A piano, a lute on the wall, a metronome, and a gramophone that knows the island's tune.", "Start the metronome before you play."),
    ("Ines", "ines", "The studio of Ines", "On the east side, with coloured glass in the windows.", "Pictures lean against every wall, and the paint on the floor is still wet.", "Walk through the puddles of paint, then look back at the floor."),
]

ROOMS = [("dough", "Knead bread with Bram."), ("hearth", "Put the kettle on at Wren's."), ("bed", "Test the springs in Pip's bed."), ("gramophone", "Wind up Juno's gramophone."), ("easel", "Finish a picture for Ines."), ("sleep", "Go to bed in your own house.")]


def homes():
    blocks = []
    for whose, key, title, where, look, tip in HOMES:
        things = "".join(f"<li><b>{say(thing)}.</b> {say(does)}</li>" for thing, does in INSIDE[whose])
        blocks.append('<div style="flex:1;display:flex;flex-direction:column;gap:3mm">' + row("c2", f'<h1 style="font-size:25pt">{title}</h1><p class="hand soft">{say(where)}</p>' + p(look) + note("", p(tip), "tip"),
                      photo("h_" + key + "_in", "", "tape r1", "16/9.6")) + row("w12", photo("h_" + key + "_out", "", "l1", "4/3.6"), f'<ul class="small">{things}</ul>') + "</div>")
    sheet("homes", hero("homes_hero", "Chapter six", "Six open doors"),
          p("Every house in the village can be entered: five belong to your neighbours, and one is yours. Knock first. The door swings open, and inside almost everything can be touched.", cls="lead"),
          row("c2", "<h2>Good to know</h2>" + ul(["You may knock at any hour, whether somebody is home or not.", "Wren, Pip, Bram and Juno come home in the evening. Then they sit in their chair and like to talk. Ines sleeps up at the camp.", "Rooms are small. The camera comes closer by itself, and turning it always helps.", "What you carry can go in and out with you, bread most of all."]), photo("homes_night", "The village at night. Follow the lights.", "r1", "16/10")),
          "".join(row("c3", *(photo("room_" + k, words, c, "16/9.6") for (k, words), c in zip(three, ("l1", "", "r1")))) for three in (ROOMS[:3], ROOMS[3:])),
          entry="Six open doors")
    for i in range(0, len(blocks), 2):
        sheet("homes", *blocks[i:i + 2])


# ---------------------------------------------------------------- animals

# name, picture, where, what it does, how to get closer, page in the journal
ANIMALS = [
    ("Fox", "fox", "At the forest gate and on the path to the Heart Tree", "It runs away twice. The third time it stops and looks at you.", "Keep low, stand still, and hold some food. Once it trusts you it comes along for good, and points at things you have not seen.", "A Shy Fox"),
    ("Deer", "deer", "In the West Forest, and among the trees north of the lake", "The herd grazes by day and rests at night. In dry weather the fawn plays.", "Stand still, or sit down. If you leave an apple in the grass, one of them may take it.", "Forest Deer"),
    ("Rabbits", "rabbit", "In the wheat, by the stones, at the camp and under the cherry trees", "First you see two ears. Then you see no rabbit.", "Walk softly and watch from twelve metres. The dog is no help at all.", "Meadow Rabbits"),
    ("Sheep", "sheep", "On the pasture below the windmill", "They graze by day and stand together at night and in the rain. One is dark. One is very small and jumps.", "Hold an apple or bread, and they come to you. *Pet the sheep*, or *Pet the lamb*.", "The Hill Sheep"),
    ("The cat", "cat", "In the village, always in the best place", "It washes, stretches, and rubs against people who keep still.", "Sit down and wait. You may stroke it while it sleeps, too.", "The Harbour Cat"),
    ("The dog", "dog", "In the square, and then wherever you go", "It wags, follows you, chases rabbits, and is proud of everything.", "*Pet the dog*, and it stays longer. Throw some bread a few metres away: it brings it back.", ""),
    ("Ducks", "duck", "On the lake, and by night on its shore", "The young ones swim behind in a line. All of them follow food.", "*Share some crumbs* at the shore, or throw bread to the first duck. Then stay close while they eat.", "Lake Ducks"),
    ("Gulls", "gull", "At the pier, on the beach and around the lighthouse", "They circle, complain, and sleep standing up.", "Leave them some room. One of them has a deal with Tam.", ""),
    ("Songbirds", "songbird", "In the square, at the picnic blanket, in the forest and by the lake", "Two flocks hop about in the grass and fly up into the trees together. They sing most on dry days.", "Stop walking, and they come down again.", ""),
    ("Birds of the high air", "distant_birds", "High above the island", "They circle from one landmark to the next, and round the floating rock most of all.", "Just look up. They may know something.", ""),
    ("The owl", "owl", "At the forest gate", "By night it watches you and turns its head all the way round. By day it sleeps.", "Come after dark and watch for two seconds. Do not go too close.", "The Night Owl"),
    ("Frogs", "frog", "On the lily pads of the lake", "One begins, and the others join in, most of all in the evening and in the rain.", "Come quietly. If you hear a plop, you were too fast.", "Lily Frogs"),
    ("Crabs", "crab", "On the beach, and sometimes in a crab trap", "They walk sideways, threaten you with both claws, and dig themselves in.", "Watch one from close by before it is gone. Shaking a trap more than once can free one.", "Beach Crabs"),
    ("Sea turtle", "sea_turtle", "In the bay beyond the pier", "It may turn round and swim beside you for a while.", "Swim slowly. A fast swimmer is left alone.", "Sea Turtle"),
    ("Dolphins", "dolphin", "Far out at sea, where the water is deep", "They come to look at you, swim round you and leap.", "Stop and wait. When one holds out its fin, choose *Hold on to the fin*.", "Dolphins"),
    ("Manta rays", "manta_ray", "In the bay, south-east of the pier", "Large, dark and calm. Now and then one turns a loop in the deep water.", "Swim there and look down.", ""),
    ("Fish", "fish", "At the pier, along the beach, in the lake and in the new river", "Orange, teal and coral ones. The whole school turns at once, and sometimes one leaps.", "*Feed the fish* at the pier, or throw bread into the water.", "Silver Fish"),
    ("Butterflies", "butterfly", "Wherever flowers grow, on dry days", "They dance from flower to flower. With luck one sits down on your hand, or on your hair.", "Stand still outside with empty hands for a while. Do not move when it comes.", "Butterflies"),
    ("Dragonflies", "dragonfly", "Over the lake and at the old watermill", "They hurry along the water, stop in the air, and hurry on.", "They never sit down on people.", ""),
    ("Fireflies", "firefly", "On dry nights in the forest and by the lake", "Small lights, very low, on and off.", "Walk right in among them and stay for a few seconds.", "Fireflies"),
    ("Bees", "bee", "At the hives by the windmill and in the meadow", "Every time you *Listen*, one more comes out to see who is there.", "Do not knock hard.", ""),
    ("Moths", "moth", "Around lamps that burn at night", "They come as soon as a lantern is lit, and move on when it goes out.", "Light a lantern and wait.", ""),
]


def animals():
    sheet("animals", hero("animals_hero", "Chapter seven", "Animals"),
          p("They were here first. Every animal has its own places and hours, and its own idea of how close you may come.", cls="lead"),
          row("c2", "<h2>How to make friends</h2>" + ul(["*Walk softly.* Hold [Walk], or push the stick only a little.", "*Stand still.* Many animals come closer by themselves when nothing moves. Sitting helps even more.", "*Bring something.* Hold an apple or fresh bread where they can see it.", "*Do not rush.* Running, loud bells and splashes send them away. They come back.", "*Let them come.* When the word *Pet* appears, you may."]),
              photo("animals_friend", "Slowly, and with something to eat.", "tape r1", "16/11")),
          photo("animals_deer", "A deer and its fawn on the forest path.", "l1", "16/6.2"),
          entry="Animals")
    cards = [f'<div class="card">{img("a_" + picture, name)}<div class="t"><h3>{name}</h3><div class="at">{say(where)}</div><p style="margin-top:.8mm">{say(does)}</p><p style="margin-top:.8mm">{say(closer)}</p>'
             + (f'<div class="at" style="color:var(--red);margin-top:.8mm">Journal: {page}</div>' if page else "") + "</div></div>" for name, picture, where, does, closer, page in ANIMALS]
    for i in range(0, len(cards), 9):
        last = i + 9 >= len(cards)
        sheet("animals", f'<div class="cards x{4 if last else 3}">' + "".join(cards[i:i + 9]) + "</div>", *(ANIMAL_END if last else ()))


ANIMAL_END = (row("c2", photo("animals_dog", "The dog is not in the journal. The dog does not mind and comes along anyway.", "l1", "16/10"), photo("animals_dolphin", "Hold on to the fin: a ride through the open sea.", "r1", "16/10")),
              "<h2>Who is about, and when</h2>" + table([["On dry days", "Butterflies and dragonflies fly, crabs sit in the sand, songbirds are at their loudest, and the lamb jumps."], ["In the evening", "The frogs begin, one after the other."], ["After dark", "The owl looks at you. Fireflies glow on dry nights, and moths visit every lamp. The ducks rest on the shore."], ["In the rain", "The frogs like it. The sheep stand close together."], ["At any hour", "The cat, the dog and the fish. Far out: the turtle, the rays and the dolphins."]], widths=["20%", "80%"]))

# ---------------------------------------------------------------- things to do

GROUPS = [("Play", "Games and toys"), ("Music", "Things that sound"), ("Rides", "Rides"), ("Air and wind", "Air and wind"), ("Water", "At the water"), ("Fire and light", "Fire and light"), ("Food", "Something to eat"), ("Rest", "Places to rest"),
          ("Garden and wood", "Garden and wood"), ("Village life", "Village life"), ("Finds", "Finds")]
# explained in the chapters about the sleeping places and the end
STORY = {"Windmill lever", "Singing stones", "Lake gate wheel", "Lost lights", "Lamp wheel", "Summit bell", "Heart seed", "Whale"}
# in simple words what the facts say more exactly
WHAT = {
    "Bench": "Sit down and look. After a moment, hold [Interact]: the hours fly by.", "Log seat": "The best seats are beside a campfire.", "Stool": "Small, but it holds.", "Picnic blanket": "Soft, and in just the right place.", "Pier edge": "Let your feet hang over the water.",
    "Hammock": "Lie back. On a clear night you look straight into the stars.", "Warm pool": "Sit on the rim, feet in the water.", "Tent": "Look inside. In the rain, lie down and listen.",
    "Campfire": "Hold to light it, or to put it out. It hisses in the rain. Somebody may sit down with you.", "Lantern post": "In the evening, light three quickly one after another. Then watch what the others do.", "Stone lantern": "They stand along the paths. At night they show you the way back.", "Brazier": "A bowl full of fire, for any hour.", "Paper lantern": "Light one and let it go. Light three, and the village answers.",
    "Fruit basket": "One apple for you. Or for somebody with four legs.", "Apple": "Eat it, share it, or throw it.", "Bread": "Eat it, share it, or throw it for the dog.", "Coconut": "Falls out of a palm. Drink it.", "Market stall": "Bread first, an apple next. Everything is free.",
    "Well": "Turn the handle, fetch a bucket of water, and drink.", "Fish food": "Throw some crumbs and look down.", "Flat stone": "Hold [Interact] for speed and let go. Low is good. Three jumps are a find.", "Paper boat": "Fold it, carry it to the water, and set it down. Down the river it travels to the sea.", "Moored sailboat": "Give it a push. It comes back.",
    "Bird bath": "Splash! Look at the stone bird, too. Come back later and look again.", "Crab trap": "Shake it more than once, and somebody climbs out.", "Fishing nets": "They smell of Tuesday.", "Fishing rod": "Nothing yet. For a real catch, help Tam.",
    "Wind compass": "Flick the arrow. It turns to the nearest place that sleeps. Every place you wake lights a petal.", "Pinwheel": "Give it a spin, or wait for the wind.", "Kite on a string": "Throw it up, and pull when it sinks.", "Swallow kite": "Steer left and right, pull back to climb. Keep turning one way for a loop.", "Dandelions": "Take a deep breath and blow.", "Spare glider": "Not yours. Yours is already on your back.",
    "Soap bowl and hoop": "Tap for many small bubbles. Hold for one very large one, and let go in time.", "Sand castle": "Nine parts. Rain, waves and feet are against it.", "Painting easel": "Choose a view and stand still while the picture grows.", "Star drawing spot": "Lie down at night and join the stars. Your picture gets a name, and a tune.", "Snowball": "Stand on snow with empty hands. Throw it, or roll it until it leaves without you.", "Haystack": "Jump right in.",
    "Stone pile": "One stone at a time. From the fifth on it may fall. Can you reach seven?", "Paint on a canvas": "Just one dab. The painter will never notice.", "Snowman": "Three of them live on the mountain. They are not great talkers.", "Bouncing mushrooms": "The big red ones in the forest. Jump in the moment you land.", "Little red toadstool": "A small hop for small feet. Hold [Jump] for more.",
    "Small bell": "Ring it. The wind rings it, too.", "Buoy": "Swim out and ring it.", "Wind chimes": "Brush them with your hand.", "Steel drum": "Keys 1 to 8, or look at a note and click.", "Marimba": "Two of them: one in the square, one in the forest.", "Crystal": "Tap one and wait. The others answer.",
    "Bucket": "Kick it. Nobody is hurt.", "Pumpkin": "Downhill is best.", "Barrel": "It rolls much farther than you planned.", "Crate": "Push it with your hands, or simply walk against it.", "Sack": "Heavy and lazy.", "Cart": "Take the handles and walk. [Interact] lets go.", "Wheelbarrow": "One wheel, many ideas.",
    "Apple tree": "Shake it, and apples fall. More will grow.", "Palm": "Shake it. Mind your head.", "Cherry tree": "Shake it, and it rains petals.", "Pine": "Shake it on the mountain, and the snow comes down on you.", "Other trees": "Every tree on the island can be shaken.",
    "Scarecrow": "Shake hands. It is polite.", "Beehive": "Listen. Each time one more bee comes out.", "Flowers in pots": "Smell them. You may have to sneeze.", "Broom": "Sweep a bit. Somebody has to.", "Mushroom to poke": "It wobbles.", "Driftwood": "Knock on it, and listen.",
    "Mailbox": "Somebody got a postcard. There is a whale on it.", "Signpost": "Read it again and again: it knows up to six places, and how far they are.", "Notice board": "News, wishes, and one or two good hints.", "Washing line": "Nearly dry, for days.", "Round table": "Knock on wood, for luck.", "Fence gate": "It closes by itself behind you.", "Pier ladder": "Swim against it, and you climb out.",
    "Chest": "Six of them hide on the island. Each keeps something small that somebody loved.", "Telescope": "Look through and push forward to see closer.",
    "Rowboat": "Three boats wait: in the harbour, on the lake and at the beach.", "Swing": "Lean forward and back in time. Jump off on the way up.", "Dolphin fin": "Hold on. [Sprint] is faster, and [Jump] makes it leap.",
}


def slug(name):
    return re.sub(r"[^a-z]+", "_", name.lower()).strip("_")


def things():
    every = [t for t in facts("things") if t["group"] != "Homes" and t["name"] not in STORY]
    for t in every:
        if t["name"] not in WHAT:
            print("no simple words for", t["name"])
    sheet("things", hero("things_hero", "Chapter eight", "Things to do"),
          p(f"Walk up to something, and if a word appears, you can use it. There are {len(facts('things'))} different kinds of things to use on the island, and hundreds of single ones. Nothing has to be done. Most of it is simply nice.", cls="lead"),
          row("c2", photo("things_prompt", "The word tells what will happen, the key tells how.", "tape l1", "16/10"),
              "<h2>With your hands</h2>" + ul(["Press [Interact] to use, open, sit, play or talk. For some things you hold it.", "Carry one thing at a time. Hold [Use] to aim and let go to throw.", "Press [Interact] with food in your hand to eat it, or offer it to somebody nearby.", "[Jump] gets you up from any seat.", "Hold [Interact] on a bench or beside a fire, and the hours fly by."])),
          "<h2>Ten to begin with</h2>" + '<div class="cards x2 small" style="gap:1mm 6mm">' + "".join(f"<div>{say(t)}</div>" for t in FIRST) + "</div>", entry="Things to do")
    sheets, height = [""], 0
    for group, title in GROUPS:
        cards = []
        for t in every:
            if t["group"] != group:
                continue
            said, words = (t["prompt"][:1] or [""])[0] if isinstance(t["prompt"], list) else t["prompt"], WHAT.get(t["name"], t["what"])
            many = t["count"] if t.get("count") and t["count"] > 1 else 0
            cards.append((33.6 + 4 * bool(said) + 3.7 * -(-len(words) // 30) + 4 * bool(many),
                          f'<div class="card">{img("t_" + slug(t["name"]), t["name"])}<div class="t" style="font-size:9pt;line-height:1.17"><h3 style="font-size:11.6pt">{say(t["name"])}</h3>' + (f'<div class="at" style="font-size:9pt">“{say(said)}”</div>' if said else "") + say(words) + (f'<div class="at" style="font-size:8.7pt">{many} on the island</div>' if many else "") + "</div></div>"))
        for i in range(0, len(cards), 4):
            four = cards[i:i + 4]
            need = max(h for h, _ in four) + 3 + (0 if i else 11)
            more = ""
            if height + need > 270:
                sheets.append(""); height = 0
                if i:
                    more = ' <span class="soft" style="font-size:12pt">goes on</span>'; need += 11
            sheets[-1] += (f'<h2 style="grid-column:1/-1;margin:1mm 0 -1mm">{title}{more}</h2>' if more or not i else "") + "".join(c for _, c in four) + '<div style="grid-column:1/-1;height:0;margin-top:-3mm"></div>'
            height += need
    indoors = sum(t["group"] == "Homes" for t in facts("things"))
    end = (row("c2", photo("play_kite", "The swallow kite loves long loops.", "l1", "16/10"), photo("play_swing", "Swing in time, and jump off on the way forward.", "r1", "16/10")) +
           note("Where are the others?", p(f"These pages show {len(every)} kinds of things. {indoors} more are inside the houses, in chapter six, and the last {len(facts('things')) - len(every) - indoors} belong to the six sleeping places in chapter four.")) +
           photo("play_wide", "Somebody has to blow the seeds away.", "tape", "16/6"))
    for n, cards in enumerate(sheets, 1):
        sheet("things", f'<div class="cards x4">{cards}</div>', *([end] if n == len(sheets) else []))


FIRST = ["*1.* Skip a flat stone across the lake.", "*2.* Jump off the hill swing at its highest point.", "*3.* Fly the swallow kite until it loops.", "*4.* Bounce on a big red mushroom, and jump as you land.", "*5.* Fold a paper boat and follow it down the river.",
         "*6.* Blow the largest soap bubble you can.", "*7.* Row out to the tiny island.", "*8.* Bake your own loaf of bread.", "*9.* Roll a snowball until it leaves without you.", "*10.* Light a campfire and stay for the evening."]

# ---------------------------------------------------------------- the sky


def dial():
    """The island's day as a ring of 24 hours, midnight at the bottom."""
    import math
    def at(hour, r):
        a = math.radians(hour * 15 + 90)
        return 100 + r * math.cos(a), 100 + r * math.sin(a)
    def arc(a, b, colour, r=78, w=22):
        x0, y0 = at(a, r); x1, y1 = at(b, r)
        return f'<path d="M{x0:.1f} {y0:.1f} A{r} {r} 0 {int((b - a) % 24 > 12)} 1 {x1:.1f} {y1:.1f}" fill="none" stroke="{colour}" stroke-width="{w}"/>'
    parts = [arc(20.2, 5.2, "#2e3a5c"), arc(5.2, 7.4, "#e8a37c"), arc(7.4, 18.2, "#9fd0e6"), arc(18.2, 20.2, "#d9805f")]
    for h in range(0, 24, 3):
        x, y = at(h, 97)
        parts.append(f'<text x="{x:.1f}" y="{y + 2.6:.1f}" text-anchor="middle" font-size="7.6" font-family="Serif" fill="#3a2b20">{h:02d}</text>')
    for h, word, colour in ((12.5, "sun highest", "#23475a"), (0.5, "moon highest", "#e8ecf8"), (6.3, "sunrise", "#4d2413"), (18.7, "sunset", "#4d1c10")):
        x, y = at(h, 78)
        turn = 0 if h in (12.5, 0.5) else (-90 if h < 12 else 90)
        parts.append(f'<text x="{x:.1f}" y="{y + 2.4:.1f}" text-anchor="middle" font-size="7" font-family="Italic" fill="{colour}" transform="rotate({turn} {x:.1f} {y:.1f})">{word}</text>')
    for a, b, word, r, colour in ((3.8, 8.4, "morning mist", 60, "#a9b7b9"), (19.8, 5.4, "fires count as night", 60, "#c98a4b"), (17.0, 20.2, "no new rain", 53, "#7fa39c")):
        parts.append(arc(a, b, colour, r, 2.4))
    parts.append('<text x="100" y="92" text-anchor="middle" font-size="13" font-family="Italic" fill="#3a2b20">One day</text><text x="100" y="105" text-anchor="middle" font-size="8.4" font-family="Hand" fill="#7a6652">25 minutes</text><text x="100" y="115" text-anchor="middle" font-size="8.4" font-family="Hand" fill="#7a6652">of your time</text>')
    return '<svg viewBox="0 0 200 200" style="width:100%;display:block">' + "".join(parts) + "</svg>"


def sky():
    sheet("sky", hero("sky_hero", "Chapter nine", "The sky"),
          row("c2", p("The island has its own day. It lasts 25 minutes, begins for you at 09:12 in the morning, and changes nearly everything: the light, the music, who is awake, who is at home, and what grows bright in the dark.", cls="lead") +
              ul(["The sun rises at about 05:53 and sets at about 19:07.", "The light is golden around 06:36 and again around 18:36. Take your photos then.", "The moon is highest at half past midnight. It changes its shape over eight nights.", "While you read the journal or pause, time stands still."]) + note("Small lines on the inside", '<p class="small">Grey: hours of morning mist. Brown: hours in which a campfire counts for the journal. Green: evenings in which no new rain begins, so the sunset is yours.</p>'), dial()),
          entry="The sky")
    sheet("sky", "<h1>One view, six hours</h1>", p("The same place by the sea, on one clear day. Come back to a place you like at another hour: it is not the same place any more.", cls="lead"),
          '<div class="cards x2" style="gap:5mm">' + "".join(photo(f"hour_{i}", words, "l1" if i % 2 else "r1", "4/2.75") for i, words in enumerate(("Twenty past six: mist and first gold.", "Nine: a clear morning.", "One o'clock: short shadows.", "Half past six: the evening gold.", "Eight: the lamps are lit.", "Half past midnight: the moon is high."), 1)) + "</div>")
    sheet("sky", "<h1>Weather</h1>", p("At first the sky is quiet. With every place you wake there is more of it: clouds after the first, light rain after the second, real showers after the third."),
          row("c2", photo("sky_fair", "Fair: white clouds, and their shadows walk over the hills.", "l1", "16/10"), photo("sky_rain", "Rain: the ground darkens, birds go quiet, fires burn low.", "r1", "16/10")),
          row("c2", photo("sky_mist", "Mist lies over the land early in the morning.", "r1", "16/10"), photo("sky_snow", "High on the mountain the rain turns into snow. Footprints stay for a while.", "l1", "16/10")),
          row("c2", photo("sky_bow", "A rainbow, just after the rain, on the side away from the sun.", "l1", "16/10"),
              "<h2>Choose your weather</h2>" + ul(["Tap the *barometer* in your own house, once for each kind: sun, clouds, rain. Then wait a moment.", "A strong stroke of the *Summit Bell* clears the sky.", "So does a full night's *sleep* in your bed."]) + note("How to see a rainbow", p("Wait until the rain stops and the clouds break. Turn your back to the sun. It is best while the sun is low."))))
    sheet("sky", "<h1>Night</h1>", row("c2", photo("sky_stars", "Lie down on the star quilt and join the stars with your finger.", "l1", "16/10"), photo("sky_aurora", "The northern lights, over the mountain.", "r1", "16/10")),
          row("c2", ul(["*Stars.* Lie in a hammock or on the *star quilt* at the camp or the beach. Hold [Use] and draw from star to star.", "*Shooting stars.* Look up into the dark sky. The next one is never more than a minute away.", "*Northern lights.* They come after you have woken the Summit Bell, on clear nights. Look north."]),
              ul(["*Fireflies.* On dry nights, low over the ground, in the forest and by the lake. The Heart Tree has its own.", "*Paper lanterns.* Light one at the harbour or the lake dock and let it go.", "*Lanterns and fires.* There are more than a hundred to light."])),
          row("c2", photo("sky_flies", "They blink back.", "r1", "16/10"), "<h2>How to let time pass</h2>" + table([["Sit down", "On a bench, a stool, a log or by a fire: hold [Interact]"], ["Wren's clock", "Hold *Turn the hands*"], ["Your bed", "Sleep until evening, or until morning"], ["Just play", "One hour takes about a minute"]], widths=["30%", "70%"])),
          photo("night_wide", "A clear night over the harbour, with northern lights and paper lanterns.", "tape", "16/5.5"))


# ---------------------------------------------------------------- the journal

CHAPTERS = {"Landmarks": "Places you wake", "Things to Try": "Things to try", "Places": "Places", "Animals": "Animals", "The Sky": "The sky"}


def journal():
    sheet("journal", hero("journal_hero", "Chapter ten", "The journal"),
          p("Your journal starts empty. It fills by itself: whenever you find, try or see something for the first time, a page is added with a little drawing. There are *46 finds*.", cls="lead"),
          row("c2", photo("journal_page", "A dashed frame with a question mark waits for something. The line below is a clue.", "l1", "16/10"), photo("journal_map", "The map page: a red ? is a good place to go next.", "r1", "16/10")),
          row("c2", ul(["[Journal] opens the book at your newest find. [Map] opens the map.", "[Q] and [E] turn the pages. The coloured tabs jump to a chapter.", "Choose a find and press [Enter] to look closer."]), ul(["If you take a photo of what you found, it can take the place of the drawing.", "The last page counts your days, your photos and your finds. It ends with: “There is no hurry.”", "Whoever finds all 46 gets one more little card: “The book is full. Stay as long as you like.”"])),
          entry="The journal, and all 46 finds")
    rows, last = [], ""
    for e in facts("journal"):
        if e["chapter"] != last:
            last = e["chapter"]
            rows.append(("h", f'<h2 style="padding:1mm 0 .6mm">{CHAPTERS.get(last, last)}</h2>'))
        rows.append(("f", f'<div class="find">{img(f"j_{e["no"]:02d}", e["title"])}<div><h3 style="font-size:13.4pt">{say(e["title"])}</h3><div class="hand" style="font-size:10.2pt;line-height:1.2;color:#6a5442">{say(e["text"])}</div><div style="font-size:10pt;line-height:1.22;margin-top:.5mm">{say(HOW.get(e["title"], e["how"]))}</div></div></div>'))
    size = {"h": 0.6, "f": 1}
    full = sum(size[k] for k, _ in rows) / 6
    half, room = [[]], 0
    for n, (kind, r) in enumerate(rows):
        need = size[kind] + (1 if kind == "h" else 0)
        if len(half) < 6 and room + need > full + 0.75:
            half.append([]); room = 0
        half[-1].append(r); room += size[kind]
    for i in range(0, len(half), 2):
        sheet("journal", '<div class="kicker">Spoilers! These pages tell how every find is made.</div>', row("c2", "".join(half[i]), "".join(half[i + 1]) if i + 1 < len(half) else JOURNAL_END))


JOURNAL_END = ""
HOW = {
    "The Old Windmill": "Hold the lever beside the door until the sails turn.", "The Singing Stones": "Repeat their song: first, second, fourth, third, fifth, counted from the tallest.", "The Lake Gate": "Take a bar of the big wheel and keep walking.",
    "The Heart Tree": "Lead the three lost lights back to the trunk.", "The East Lighthouse": "Climb up and turn the lamp wheel all the way.", "The Summit Bell": "Pull the log well back, then let go.", "The Island in the Sky": "Wake all six, go outside and look up at the floating rock.",
    "First Flight": "Jump, press jump again in the air, and glide for more than a second.", "Riding the Rising Air": "After the bell: glide into the bright threads beside a cliff and let them carry you up.", "Stone Skipping": "Pick up a flat stone at the water, hold [Interact], and let go low. Three skips in one throw.",
    "Mushroom Trampoline": "Land on a big red mushroom in the forest.", "The Hill Swing": "Swing high, then jump off on the way forward.", "A Very Large Snowball": "Roll a snowball over the snow until it is 1.6 metres across.", "Row, Row": "Take the boat in the harbour. Four strokes.",
    "Joining In": "Play three notes on a drum, a marimba or the little piano.", "Fireside": "Be near a burning campfire after dark.", "Someone's Treasure": "Open one of the six old chests.", "Stillwater Village": "Walk into the village and look at it for a moment.",
    "The Empty House": "Go into the house north-west of the well.", "The West Forest": "Walk into the forest around the Heart Tree.", "Cherry Terrace": "Walk to the pink trees in the north-western hills.", "The Warm Pool": "Choose *Warm your feet* at the steaming pool on the mountain trail.",
    "Lantern Falls": "Wake the Lake Gate, then stand below the falls.", "The Moss Ruins": "Find the old walls behind the Heart Tree.", "World's Edge": "Walk out to the golden cliffs in the north-east.", "The Tiny Island": "Row or swim to the island south-west of the pier.",
    "Above the Clouds": "Call the whale with a wave and ride on her back.", "A Shy Fox": "It runs away twice. The third time, wait quietly and let it come and sniff at you.", "Forest Deer": "Come quietly within nine metres and watch for two seconds.", "Meadow Rabbits": "Look for ears in the tall grass and watch from twelve metres.",
    "The Hill Sheep": "Pet a sheep or the lamb.", "The Harbour Cat": "Pet the cat, awake or asleep.", "Lake Ducks": "Throw bread near the leader and stay close until it eats.", "The Night Owl": "Watch it at the forest gate after dark for two seconds.", "Sea Turtle": "Swim slowly in the bay beyond the pier and watch it for two seconds.",
    "Beach Crabs": "Watch a crab from close by before it digs itself in.", "Lily Frogs": "Watch a frog at the edge of the lake, or see it jump.", "Butterflies": "Stand still among flowers with empty hands until one sits down on you.", "Silver Fish": "Look down from the pier until six fish are in the picture.",
    "Dolphins": "Swim far out to sea and wait. Take the fin that one of them offers.", "So Many Stars": "Lie down under a clear night sky, or stand still and look up.", "First Light": "Be high up before nine in the morning and watch the sun rise.", "After the Rain": "After the rain turn your back to the low sun and look at the rainbow.",
    "Green Fire": "After the bell: on a clear night, look up towards the north.", "It Fits": "Once the whale is awake, lift the scarf in Wren's house. Then go outside and wait for her to come round again.", "Fireflies": "Stay among them for a few seconds on a dry night in the forest or at the lake.",
}


# ---------------------------------------------------------------- welcome and how to play


def cover():
    sheet("", img("cover", "The whale over the island"), '<div style="position:absolute;left:0;right:0;top:20mm;text-align:center;color:#fff;text-shadow:0 .6mm 2mm rgba(20,40,60,.45)"><div style="font:86pt/1 Italic">Stillwind</div><div style="font:21pt/1.3 Italic;margin-top:3mm">The Game Book</div></div>'
          f'<div style="position:absolute;left:0;right:0;bottom:11mm;text-align:center"><span style="display:inline-block;background:#fffdf6;border:.2mm solid #d8c9a8;box-shadow:.7mm .9mm 0 rgba(40,30,20,.25);padding:2.2mm 6mm;font:12pt/1.35 Hand;color:#4b3a2c">Version {VERSION} for Mac and Windows · {WHEN}<br>Every picture in this book comes from the game itself.</span></div>', cls="full")


def start():
    sheet("start", hero("arrive", "Chapter one", "Welcome ashore"),
          p("*Stillwind* is a quiet game about an island whose wind has fallen asleep.", cls="lead"),
          row("w32", p("You step off a small boat with a backpack, a glider and an empty journal. Nobody chases you here. There is no score and no way to lose, and however far you fall, it never hurts. You walk, swim, row and fly wherever you like, and nearly everything you touch answers.",
                       "Six places on the island are asleep. Wake them in any order, and each one brings a piece of the wind back: sails turn, flowers open, a river runs again. When all six are awake, look up.") +
              '<p class="quote" style="margin-top:4mm">“The great wind left years ago. Six places fell asleep.”</p>',
              note("At a glance", table([["Players", "One"], ["Runs on", "Mac with an Apple chip, Windows PC"], ["Played with", "Keyboard and mouse, or a gamepad"], ["Languages", "English, ไทย"], ["To wake", "6 places"], ["To find", "46 finds for the journal"], ["To use", f"{len(facts('things'))} kinds of things"], ["To meet", "7 neighbours, a dog, a cat, and many others"], ["To enter", "6 houses"], ["Danger", "None"]], widths=["32%", "68%"]))),
          row("c3", photo("hello_1", "Fly over the whole island.", "l1", "4/2.7"), photo("hello_2", "Make friends in the sea.", "", "4/2.7"), photo("hello_3", "Stay up late.", "r1", "4/2.7")),
          entry="Welcome ashore")
    sheet("start", "<h1>The first five minutes</h1>",
          row("c2", photo("title", "The title page. The camera travels over the island while you choose.", "tape l1", "16/10"), photo("choose", "Choose your explorer: the one in red, or the one in teal.", "tape r1", "16/10")),
          row("c2", "<h2>On a Mac</h2>" + steps(START_MAC) + "<h2 style='margin-top:4mm'>On Windows</h2>" + steps(START_WINDOWS),
              "<h2>Then</h2>" + steps(["Choose *New Game*, and then who you want to be. Both can do the same.", "A short film shows the island and the old windmill.", "You stand on the pier. Look around with the mouse and walk with [Move].", "A red arrow at your feet points to the windmill. Follow it, or go anywhere else.", "Small tips appear when they are useful. When you know something already, its tip stays away."]) +
              note("Next time", p("The game saves by itself. *Continue* brings you back to where you were. *New Game* starts a new journey."))),
          photo("first_steps", "The first steps. The line at the bottom tells you what your keys do.", "", "16/6.4"))


START_MAC = ["Open *Stillwind.app*.", "If the Mac says that it cannot check the app: open *System Settings*, *Privacy & Security*, scroll down and choose *Open Anyway*. This is needed once."]
START_WINDOWS = ["Copy the whole folder to your computer and open *Stillwind.exe*.", "If a blue window appears: choose *More info*, then *Run anyway*. This is needed once."]


def play():
    def k(text):
        return "" if not text else text if text in ("Mouse", "Wheel", "Arrows") else f"[{text}]"
    rows = [[c["action"][0].upper() + c["action"][1:], "[C] or [Ctrl]" if "softly" in c["action"] else k(c["keyboard_mouse"]), k(c["gamepad"])] for c in facts("controls") if "action" in c]
    sheet("play", hero("play_hero", "Chapter two", "How to play"),
          row("w32", table(rows, ["What", "Keyboard and mouse", "Gamepad"], ["50%", "26%", "24%"]),
              "<h2>Good to know</h2>" + ul(["The game always shows the keys of what you are holding right now.", "[Enter] works like [E], and [J] like [Tab].", "With a trackpad: slide one finger to look, two fingers to change the distance.", "The gamepad names are those of an Xbox pad. The game knows PlayStation and Switch pads, too, and shows their own signs.", "[Esc] or Menu pauses the game and shows this list."]) +
              note("With one hand", p("Press [R] once, and you walk on by yourself wherever you look. A tap on the right [Shift] keeps you running. Nothing has to be held for long: a quick tap on a lever holds it for you.", cls="small"))),
          entry="How to play")
    sheet("play", "<h1>On foot, in the air, in the water</h1>",
          row("c3", photo("move_run", "*Run.* Hold [Sprint].", "l1", "4/3"), photo("move_soft", "*Walk softly.* Hold [Walk] near animals.", "", "4/3"), photo("move_jump", "*Jump.* Hold [Jump] for a higher one.", "r1", "4/3")),
          row("w21", photo("move_glide", "*Glide.* Press [Jump] again in the air, and your wing opens. Push forward to dive, pull back to slow down, lean left and right to turn. Press again to fold it.", "tape", "16/9"), photo("move_rise", "*Rise.* Where bright threads climb beside a cliff, let go of everything. The air carries you up in circles.", "r1", "4/4.6")),
          row("c3", photo("move_swim", "*Swim.* Just walk in. [Sprint] is a faster stroke.", "l1", "4/3"), photo("move_bounce", "*Bounce.* Press [Jump] as you land on a cap.", "", "4/3"), photo("move_row", "*Row.* Take the oars and move.", "r1", "4/3")),
          row("c2", ul(["*Climb.* Jump at a low edge and keep moving, and you pull yourself up.", "*Slide.* Very steep slopes carry you down. Steer along them, or jump off.", "*Get out of the water.* Keep swimming towards a ladder, a pier or a low rock."]),
              ul(["*Wave.* [Emote] once waves, twice cheers, three times stretches, four times sits down on the ground.", "*Rest.* Any bench, log, hammock or stool is yours. [Jump] gets you up.", "*Fall.* As far as you like. It never hurts."])))
    sheet("play", "<h1>Finding the way</h1>",
          row("c2", photo("way_arrow", "The red arrow follows a path you can really walk. It fades when you know the way.", "tape l1", "16/10"), photo("journal_map2", "The map. The small arrow is you, the big red ? is a good idea.", "tape r1", "16/10")),
          p("You cannot get lost for long. The island helps in many ways, and you may ignore all of them.", cls="lead"),
          row("c2", ul(["*The red arrow* points to the next sleeping place. Go close to another one, and the arrow changes its mind.", "*The map* is on [Map]. Choose a pin to read its clue.", "*The wind compass* in the village: flick its arrow, and it turns to the nearest place that still sleeps.", "*Signposts* name places and how far they are."]),
              ul(["*Neighbours* know more than they think. Ask twice.", "*The notice board* in the village has news and hints.", "*Sleeping places* flicker, creak or hum when you come near.", "*Your own eyes.* From any hill you can see most of the island. Most of what you see, you can reach."])),
          row("c2", photo("way_compass", "The wind compass in the village.", "l1", "16/10"), photo("way_sign", "Read a sign more than once: it knows several places.", "r1", "16/10")))
    settings()


SETTINGS_FOR = {"Camera speed": "If the view turns too fast or too slowly, start here.", "Less camera movement": "For everybody who gets dizzy: the view stays calmer when you run and fly.", "Picture quality": "Low for small computers, High for strong ones. Until you choose, the game goes down to Low by itself if it runs too slowly."}


def settings():
    rows = [[s["name"], ("Off / On" if False in s["options"] else ", ".join(s["options"])), {"False": "Off", "True": "On"}.get(str(s["default"]), str(s["default"]).split(" unless")[0]), SETTINGS_FOR.get(s["name"], s["good_for"])] for s in facts("settings")]
    sheet("play", "<h1>Make it yours</h1>", row("w32", p("Everything below is in *Settings*, on the title page or after [Esc]. It changes at once, so you can see and hear what you do.", cls="lead") + note("If you get dizzy", p("Turn on *Less camera movement*, lower the *Camera speed*, and move the camera farther away with the wheel. Gliding high up is calmer than gliding low.")), photo("settings", "Settings, with the controls beside them.", "tape r1", "16/10")),
          table(rows, ["Setting", "Choices", "At first", "Good for"], ["23%", "20%", "12%", "45%"]),
          row("c2", photo("thai_1", "The whole game speaks Thai as well: คุยกับยายเร็น", "l1", "16/8.2"), photo("thai_2", "The journal in Thai. On a Thai computer the game starts like this.", "r1", "16/8.2")))


def story():
    sheet("island", hero("film_1", "Chapter three", "The island"),
          row("w32", p("Long ago a great wind lived here. Then it left. One after another the sounds of the island fell quiet: the mill, the singing stones, the water at the gate, the old tree, the lighthouse, the bell.", "Seven people live here still. They fish, bake, paint and play music. Sit down beside *Wren* one day and wait: there is an old story about all this, and Wren tells it well.", cls="lead"), photo("film_2", "“Wake them up. Start here, at the old windmill.”", "tape r1", "4/3")),
          photo("island_east", "The island from the south-east, with the lighthouse in front.", "tape", "16/4.6"),
          row("c3", photo("isle_1", "In the south there are beaches and clear water.", "l1", "4/2.2"), photo("isle_2", "In the west stands an old forest.", "", "4/2.2"), photo("isle_3", "In the north stands a mountain with snow on top.", "r1", "4/2.2")),
          entry="The island")


# ---------------------------------------------------------------- music, secrets, the ending


def music():
    sheet("things", "<h1>The music of the island</h1>",
          row("w32", p("When you arrive there is only a soft breath and a piano. Every place you wake adds its own voice, in the order in which you wake them. So your island sounds like your journey.", cls="lead") + p("Between two songs there is a pause for the wind, the birds and the sea. At night a music box comes forward. When you fly, all voices play together."), photo("music_drum", "Three notes are enough to join in.", "tape r1", "16/11")),
          row("c2", "<h2>Who plays what</h2>" + table([[m["name"], m["music"]] for m in facts("music")["instruments_that_join"]], widths=["42%", "58%"]) + p("Walk close to a place to hear its part more clearly. In your house, a little music box plays each part alone.", cls="small soft"),
              "<h2>Play something yourself</h2>" + ul(["*Steel drum*: in the square, at Cherry Terrace, at World's Edge, and in one more place that moves.", "*Marimba*: in the square, and in the forest beside the crystals.", "*Little piano*: in Juno's house. The keys 1 to 8 play the notes.", "*Crystals*: tap one, and the others nearby answer, the nearest first.", "*Bells and chimes*: in the harbour, by the falls, in the forest, on the mountain.", "*Ladles*: five in a row in the bakery. Each has its own note.", "*Kite*: every full loop rings a higher bell."])),
          row("c3", note("Juno answers", p("Play within ten metres of Juno and keep a steady beat. Juno answers and follows your pace.", cls="small")), note("The sea answers", p("When the beam of the lighthouse crosses a sailing boat, its bell rings. Every boat has its own.", cls="small")), note("The frogs answer", p("Stand by the lake after dark or in the rain. One frog starts, and the others follow. A splash ends the concert.", cls="small"))),
          photo("music_wide", "Juno at the marimba, and somebody at the steel drum.", "tape", "16/5.6"))


def secrets():
    def one(secret):
        title, how, what = secret
        return f'<div style="break-inside:avoid;margin-bottom:3.4mm"><b style="font-size:12.6pt">{say(title)}</b><br>{say(how)}<br><span class="hand" style="font-size:10.4pt;color:#6a5442">{say(what)}</span></div>'
    def two(items):
        cut = (len(items) + 1) // 2
        return row("c2", "".join(map(one, items[:cut])), "".join(map(one, items[cut:])))
    sheet("secrets", hero("secrets_hero", "Chapter eleven: spoilers", "Small secrets"),
          p("Nobody needs these to finish the game, and most players will never see them all. If you like to be surprised, stop reading here.", cls="lead"), two(SECRETS[:8]), entry="Small secrets")
    for i, j, *picture in ((8, 19, "secret_lights", "The roofs answer."), (19, 30, "secret_model", "The model of the island, in your own house."), (30, 40, "secret_back", "A meadow with a view. The scarf is Wren's work.")):
        sheet("secrets", two(SECRETS[i:j]), photo(*picture, "tape", "16/8"))


def ending():
    sheet("end", hero("end_hero", "Chapter twelve: spoilers", "When all six are awake"),
          row("w32", p("Go outside and wait for a moment. A shadow passes, the birds fly up, and something in the sky is singing. Look up at the big rock that has floated over the island all the time.", cls="lead") +
              p("It was never a rock. The stone breaks open, an eye looks at you, and a whale takes her first breath in many years. She sings, sweeps past the meadow and swims out into the sky.") + '<p class="quote" style="margin-top:3mm">“Six songs woke the wind. The wind woke the whale.”</p>', photo("end_eye", "“It was listening all along.”", "tape r1", "4/3")),
          photo("end_break", "The stone breaks open.", "tape", "16/4.9"), row("c2", photo("end_song", "", "l1", "16/7.4"), photo("end_over", "", "r1", "16/7.4")), entry="When all six are awake")
    sheet("end", "<h1>Riding the whale</h1>", photo("end_ride", "On her back there is a small meadow, with a bench, pinwheels, a lantern and a steel drum.", "tape", "16/8"),
          row("c2", "<h2>How to call her</h2>" + steps(["Stand in the open and wave with [Emote]. She comes down to you.", "Walk into the rising wind beside her eye. It carries you up to her back.", "Wait a few seconds, and she sets off.", "Jump off whenever you like. Press [Jump] again, and your glider opens."]) + p("A strong stroke of the Summit Bell calls her too, and so does the whole song on the Singing Stones."),
              "<h2>What to do up there</h2>" + ul(["Stand still in the middle of her back and wave. She sings, and petals fly.", "Play five notes on the drum, then listen.", "Sit on the bench, hold [Interact] and ride into the sunset. When it gets dark, the flowers on her back begin to glow."])),
          row("c2", photo("end_scarf", "Wren's scarf, finished at last.", "l1", "16/9.6"), "<h2>One more errand</h2>" + p("Wren has been knitting for a very long time. Go into the house with the red letterbox and choose *Lift the scarf*. Then go outside, wait until the whale comes round again, and look.") + note("The game goes on", p("Nothing ends here. The whale stays awake, the wind stays strong, and your neighbours have new things to say. All 46 finds can still be made."))))


def walks():
    sheet("help", "<h1>Four good walks</h1>", p("You do not need a plan. If you want one, here are four."),
          row("c2", note("The first walk", steps(["From the pier up to the *village*. Say hello to Pip, if you can catch up.", "West, up the hill to the *Old Windmill*. Wake it.", "Take the *hill swing* and jump off on the way forward: your first flight.", "Down to the pasture, slowly. Pet a *sheep*.", "Back in the village: look at your *empty house*."])), note("A walk by the water", steps(["Throw some food to the fish at the *pier*.", "Follow the coast east to *Long Beach*. Build a sand castle.", "On to the *East Lighthouse*. Climb it and light the lamp.", "Go north to the lake and open the *Lake Gate*.", "Fold a *paper boat* and follow it down the new river."]))),
          row("c2", note("A walk in the green", steps(["North from the village to the *Singing Stones*. Listen, then play.", "West into the forest. Walk softly: deer.", "Find the three lights and bring them to the *Heart Tree*.", "Bounce on the red *mushrooms*.", "Behind the tree stand the *Moss Ruins*, with a chest."])), note("The high road", steps(["Go up to the camp and stay by the *fire* until the morning.", "Warm your feet in the *Warm Pool*.", "Roll a *snowball* where the snow begins.", "Ring the *Summit Bell*.", "Open your wing and glide home over the whole island."]))),
          photo("walks", "", "", "16/7.4"), entry="Four good walks")


def back():
    sheet("help", "<h1>How this game was made</h1>",
          row("w32", p("Stillwind began as a question: how much of a game can an AI build? Nearly everything in it was made by *Claude*, an AI by Anthropic: the code, the island, the pictures, the music and the words. *Codex*, an AI by OpenAI, helped with repairs and tests, and collected the facts for this book.", "A person had the idea, chose the direction and has the last word.", "Nothing was bought ready-made. Small programs built every model, painted every surface and played every note, with Unity, Blender and Python.") +
              note("Said honestly", p("The AI cannot hear music, laugh, or feel whether something is fun. Robots have played the whole story many times, but hardly any people have played it yet. If something looks wrong, sounds wrong or reads wrong, especially in Thai: that is worth telling.")),
              note("In numbers", table(MADE, widths=["62%", "38%"]))),
          "<h2>Thanks and licences</h2>" + p("*Fonts*: Crimson Text, Sorts Mill Goudy, Kalam, Taviraj, Charm and Mali, all under the SIL Open Font License. *Engine*: Unity 6. *Models*: Blender. The game and its source are under the MIT licence.", cls="small"),
          photo("back", "", "", "16/8.2"), '<p class="quote" style="text-align:center;border:0">There is no hurry.</p>', entry="How this game was made")


MADE = [["Models", "203"], ["Textures", "120"], ["Sounds and pieces of music", "304"], ["Kinds of things to use", str(len(facts("things")))], ["Texts in English and Thai", "1,488"], ["Lines of code", "about 94,000"], ["Automatic tests", "669"]]


def contents_page():
    lines = "".join(f'<tr><td style="width:9mm"><span class="num" style="background:{TABS[t][1]};color:#2f241b">{n}</span></td><td style="font:15pt Italic;vertical-align:middle"><a href="#p{n}" style="color:inherit;text-decoration:none">{e}</a></td></tr>' for n, e, t in contents)
    return ('<section class="sheet" id="p2" style="--tab:#d3bf8e">' + "<h1>In this book</h1>" + row("c2", f"<table>{lines}</table>", photo("contents", "", "tape r2", "3/4") + note("How to read this book", p("Play first, read later, or the other way round. The chapters up to the journal explain how things work and give away little.", "Where a page says *Spoilers*, it tells exactly how something is done, or how the story ends.") + p("Words like *Sit* are the words you see on the screen. A key looks like this: [E]"))) + photo("island_south", "The island on a clear morning, seen from the sea in the south-west.", "l1", "16/6.2")
            + '<div class="foot">2</div></section>')


def main():
    cover(); pages.append("")  # page 2 needs to know all chapters first
    start(); play(); photo_mode(); story(); places(); landmarks(); people(); homes(); animals(); things(); music(); sky(); journal(); secrets(); ending(); walks(); help_page(); back()
    pages[1] = contents_page()
    page = ('<!DOCTYPE html>\n<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Stillwind: The Game Book</title><link rel="stylesheet" href="book.css"></head><body>\n' + "\n".join(pages) + "\n</body></html>\n")
    with open(os.path.join(HERE, "index.html"), "w", encoding="utf-8") as f:
        f.write(page)
    print(len(pages), "pages;", len(missing), "pictures missing:", " ".join(sorted(missing)))
    if "check" in sys.argv[1:]:  # how full is every sheet? Chrome measures it: where the last line ends, in mm, of 297
        script = """<script>window.onload=()=>{const mm=96/25.4,out=[];document.querySelectorAll('.sheet').forEach((s,i)=>{const top=s.getBoundingClientRect().top;let low=0,wide=0;
s.querySelectorAll('*').forEach(e=>{if(e.closest('.tab')||e.closest('.foot')||e.closest('.full')||e.tagName=='IMG')return;const r=e.getBoundingClientRect();low=Math.max(low,(r.bottom-top)/mm);if(e.scrollWidth>e.clientWidth+2&&e.clientWidth>0&&getComputedStyle(e).display!='inline')wide++});
out.push((i+1)+':'+low.toFixed(0)+(wide?'w'+wide:''))});document.body.innerHTML='<pre>FULL '+out.join(' ')+' END</pre>'}</script>"""
        trial = os.path.join(HERE, "check.html")
        with open(trial, "w", encoding="utf-8") as f:
            f.write(page.replace("</body>", script + "</body>"))
        with tempfile.TemporaryDirectory() as profile:
            said = subprocess.run([CHROME, "--headless=new", "--disable-gpu", "--no-first-run", "--user-data-dir=" + profile, "--allow-file-access-from-files", "--window-size=1000,1400", "--dump-dom", "file://" + trial], check=True, capture_output=True, text=True).stdout
        os.remove(trial)
        print(said[said.index("FULL"):said.index("END")])
    if "pdf" in sys.argv[1:]:
        out = os.path.join(HERE, "Stillwind-Game-Book.pdf")
        with tempfile.TemporaryDirectory() as profile:
            subprocess.run([CHROME, "--headless=new", "--disable-gpu", "--no-first-run", "--user-data-dir=" + profile, "--no-pdf-header-footer", "--allow-file-access-from-files", "--print-to-pdf=" + out, "file://" + os.path.join(HERE, "index.html")], check=True, stderr=subprocess.DEVNULL)
        print(out, round(os.path.getsize(out) / 1048576, 1), "MB")


# ---------------------------------------------------------------- the camera, the map, help


def photo_mode():
    keys = [["Move the camera, up to 25 metres away", "[Move]", "Left stick"], ["Look", "Mouse", "Right stick"], ["Down and up", "[Q] [E]", "[LB] [RB]"], ["Zoom", "Wheel", "In the menu"], ["Next colours", "[F]", "[Y]"], ["*Take the photo*", "[Space] or click", "[RT]"], ["Mouse pointer for the menu", "[Tab]", ""], ["Close", "[Esc]", "[B]"]]
    menu = [["Colours", "Natural, Golden, Watercolour, Moonlight, Old Film"], ["Pose", "Wave, cheer, sit or stretch, when you stand on the ground"], ["Zoom", "From 16 mm, very wide, to 120 mm, very close"], ["Blur", "Softens what is nearer or farther than your subject"], ["Eyes look", "Forward, or at the camera"], ["Tilt", "Up to 45 degrees to each side"],
            ["Focus", "By itself, or up to 120 metres away"], ["Brightness", "Darker or lighter"], ["Time of day", "Any hour you like. The real one comes back afterwards"], ["Time", "Slow or stopped"], ["Grid lines", "To line things up. They are not in the photo"], ["Hide this menu", "For a clear view"], ["Open the photo folder", "Shows your pictures on the computer"]]
    sheet("play", "<h1>The camera</h1>", row("w23", p("Press [Photo] anywhere. The world slows down or stops, the camera leaves your shoulder, and you may fly around with it.", cls="lead") + p("The picture is saved without any words on it, as large as your screen.") + note("Three photos to take", ul(["The windmill, with the sun behind its sails.", "A friend who does not run away.", "Yourself, very small, somewhere very big."])), photo("photo_menu", "The camera and its menu.", "tape r1", "16/10")),
          '<div class="cards x4" style="grid-template-columns:repeat(5,1fr);gap:2.4mm">' + "".join(photo("look_" + k, n, "", "4/3") for k, n in (("natural", "Natural"), ("golden", "Golden"), ("watercolour", "Watercolour"), ("moonlight", "Moonlight"), ("oldfilm", "Old Film"))) + "</div>",
          row("c2", table(keys, ["What", "Keys", "Gamepad"], ["46%", "31%", "23%"]) + note("Where your photos go", p("Each photo also gets a place in your *journal*, if it shows something you found. The six frames in *your own house* can hold photos, too. How to find the files: see Help.", cls="small")), '<div class="small">' + table(menu, ["In the menu", ""], ["30%", "70%"]) + "</div>"))


PLACES = [("Around the village", ["Old pier", "Harbour", "Stillwater Village", "Market", "Village well", "Orchard", "Bay", "The Tiny Island"]), ("The western hills", ["The Old Windmill", "The Hill Swing", "Wheat field", "Pasture"]),
          ("The middle of the island", ["The Singing Stones", "Picnic spot", "High Camp"]), ("The West Forest", ["Forest gate", "The West Forest", "The Heart Tree", "The Moss Ruins", "West coast camp"]), ("The north-western hills", ["Cherry Terrace", "Lavender field"]),
          ("Lake and river", ["The lake", "Lake dock", "The Lake Gate", "Lantern Falls", "River mill", "Stone bridge", "Wooden bridge"]), ("The east coast", ["Long Beach", "The East Lighthouse"]), ("The mountain and the cliffs", ["The Warm Pool", "The Summit Bell", "World's Edge", "Floating rocks"])]
NICER = {"Bay": "The bay", "River mill": "The old watermill", "Old pier": "The old pier", "Harbour": "The harbour", "Market": "The market", "Village well": "The well", "Orchard": "The orchard", "Wheat field": "The wheat field", "Pasture": "The pasture", "Picnic spot": "The picnic blanket", "Forest gate": "The forest gate",
         "Lavender field": "The lavender field", "Lake dock": "The lake dock", "Stone bridge": "The stone bridge", "Wooden bridge": "The wooden bridge", "Floating rocks": "The floating rocks"}
NUDGE = {"The Heart Tree": (0, 0), "The West Forest": (0, 0), "Village well": (-2.4, -1.8), "Market": (2.6, 0.4), "Lantern Falls": (-2.6, 1.6), "The Lake Gate": (2.6, 0), "River mill": (-1.8, -1.2), "Stone bridge": (2.2, 1.0), "Stillwater Village": (-0.6, 2.0), "Harbour": (2.8, 0.6), "Old pier": (-1.2, 1.2)}


def places():
    every = {p_["name"]: p_ for p_ in facts("places")}
    number, pins, legend, cards = 0, "", "", []
    for area, names in PLACES:
        legend += f'<div style="break-inside:avoid;margin-bottom:2mm"><h3 style="font-size:12.6pt">{area}</h3>'
        for n in names:
            number += 1
            q, (dx, dy) = dict(every[n], **({"x": -178, "z": 12} if n == "The West Forest" else {})), NUDGE.get(n, (0, 0))
            left, top = min(97, max(3, (q["x"] / 768 + 0.5) * 100 + dx)), min(97, max(3, (0.5 - q["z"] / 768) * 100 + dy))
            title = NICER.get(n, n)
            pins += f'<span class="num pin" style="left:{left:.1f}%;top:{top:.1f}%">{number}</span>'
            legend += f'<div class="small"><b style="color:var(--red)">{number}</b> {say(title)}</div>'
            cards.append(f'<div class="card">{img("pl_" + slug(n), title)}<div class="t"><h3><span class="num" style="width:5.4mm;height:5.4mm;font-size:8.6pt;display:inline-flex">{number}</span> {say(title)}</h3><div class="at">{say(PLACE[n][0])}</div><p style="margin-top:.7mm">{say(PLACE[n][1])}</p><p style="margin-top:.7mm">{say(PLACE[n][2])}</p>'
                         + (f'<div class="at" style="margin-top:.7mm">Best {say(PLACE[n][3])}</div>' if PLACE[n][3] else "") + "</div></div>")
        legend += "</div>"
    sheet("island", "<h1>The map</h1>", f'<div class="photo tape" style="position:relative"><div style="position:relative">{img("map", "The map of the island")}{pins}</div></div>', f'<div style="columns:4;column-gap:5mm">{legend}</div>')
    for i in range(0, len(cards), 9):
        sheet("island", *([f"<h1>{number} places</h1>"] if i == 0 else []), '<div class="cards x3">' + "".join(cards[i:i + 9]) + "</div>", *([PLACES_END] if i + 9 >= len(cards) else []))


PLACES_END = note("And the big rock in the sky?", p("It floats high over the lake, with grass on top. Nobody has ever been up there. Everybody in the village has an opinion about it."))


def help_page():
    sheet("help", "<h1>Help</h1>",
          '<div class="small">' + table([["The Mac cannot check the app", "Open *System Settings*, *Privacy & Security*, scroll down and choose *Open Anyway*."],
                 ["Windows shows a blue window", "The game carries no paid signature. If you got it from somebody you trust, choose *More info*, then *Run anyway*. A few new Windows 11 computers have *Smart App Control* switched on. It blocks every program without a signature."],
                 ["The game runs slowly", "*Settings*, *Picture quality*: choose Low. A smaller window helps as well, and so does closing other programs."],
                 ["The view turns too fast or too slowly", "*Settings*, *Camera speed*."], ["I get dizzy", "Turn on *Less camera movement* and move the camera away with the wheel."], ["The words are too small", "*Settings*, *Bigger text*."],
                 ["I do not know where to go", "Open the map with [Map] and look for the big red *?*. Or flick the wind compass in the village."], ["No word appears", "Come a little closer and look straight at the thing. Both hands must be free for most things."],
                 ["The menu on the title page has gone", "It fades after 25 seconds, so that you can enjoy the view. Touch any key."], ["I want to begin again", "*New Game* starts day one with an empty journal. The game tries to keep a copy of your old journey beside the new one."]], ["What happens", "What helps"], ["32%", "68%"]) + "</div>",
          row("c2", "<h2>Saving</h2>" + p("There is one journey, and it saves itself: after every find, every place you wake and every photo, whenever you pause, and otherwise once a minute. *Continue* puts you back on the last safe ground.") + p("To stop, press [Esc], choose *Save and go to main menu* and then *Quit*."),
              "<h2>Your photos and your journey</h2>" + p("In the camera choose *Open the photo folder*. Without the game you find them here:") + '<p class="small"><b>Mac</b><br>~/Library/Application Support/unity.Explorer Game.Stillwind/Photos</p><p class="small"><b>Windows</b><br>%USERPROFILE%\\AppData\\LocalLow\\Explorer Game\\Stillwind\\Photos</p>'),
          row("c2", note("What you need", table([["Mac", "Apple chip (M1 or newer)"], ["Windows", "64-bit"], ["Space", "About 400 MB"], ["Internet", "Not needed to play"], ["Best with", "A mouse or a gamepad, and headphones"]], widths=["30%", "70%"])), note("Said honestly", p("This version was tried on one Mac, a MacBook Air M1, where it shows between 57 and 60 pictures a second in full screen. Nobody has started the Windows version on a real PC yet."))),
          entry="Help, saving and your photos")


if __name__ == "__main__":
    main()
