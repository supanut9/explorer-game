# The Stillwind game book

[Stillwind-Game-Book.pdf](Stillwind-Game-Book.pdf) is the book for players of version 2.0.0: how to play, what everything looks like, and what is hidden. The same pages open in a browser as [index.html](index.html).

Every picture was taken in the game. The words on the pages are English; two pictures show the game in Thai.

## What is what

| File | What it is |
|---|---|
| `build.py` | The pages and most of the words. It writes `index.html` and the PDF. |
| `words.py` | Short texts for places, houses and secrets. |
| `facts/` | What the game does, collected from its code, with the source of every fact. |
| `pics.py` | Which picture goes where, and how it is cut. It writes `pictures/`. |
| `shots/` | Orders for the picture tool: where the explorer stands, the hour, the weather and the camera. |
| `book.css` | How the pages look. |

## Change a sentence

Change it in `build.py`, `words.py` or `facts/`, then run:

```
python3 docs/game-book/build.py check
python3 docs/game-book/build.py pdf
```

`check` prints how many millimetres every page uses. A page has room for 282. Both need Google Chrome, because Chrome lays out and prints the book.

## Take the pictures again

The book belongs to one version of the game. After a big change the pictures should be taken again:

1. Open the game in the Unity Editor and press Play.
2. Run a list: `BookShots.List <list> <folder>`, for example with `tools/dev/unity.sh BookShots.List "$PWD/docs/game-book/shots/places.txt" /tmp/shots/final`. `BookShots.Told` says when it has finished.
3. `BookShots.Things` takes one picture of every kind of thing, `BookShots.Zoo` the animals, and `FilmRoll.Scenes` and `FilmRoll.Films` the moving scenes. The menus, the journal and the rooms were taken with `Shots.Game` and with the robots of the game.
4. Cut them: `python3 docs/game-book/pics.py /tmp/shots`. It says which pictures are missing.

`bread.txt` needs a fresh start of the game: the market stall gives bread only the first time.
