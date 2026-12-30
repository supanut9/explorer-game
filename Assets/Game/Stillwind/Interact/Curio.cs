using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Props with no job of their own still answer: a nod, a sound, a puff of something, and now and then a remark.
    /// It knows most small props by the name of their model, see s_Kinds; anything else gets a friendly wobble.</summary>
    [DisallowMultipleComponent]
    public sealed partial class Curio : Thing
    {
        enum Does { Nod, Hop, Way, News, Stack, Ring, Post, Wash, Pot, Paint, Bath, Hive, Hat, Snack, Sweep, Line }

        sealed class Kind
        {
            public string Name = "", Prompt = "Touch", Sound = "wood_creak";
            public float Pitch = 1f, Loud = 0.6f, Lean = 4f, Squash, Puff, High = 0.75f, Far, Front = -1f; // Far: more range, for what stands behind a wide foot. Front: how far round it one may stand, 1 is right before it, -1 anywhere
            public FxKind Fx = FxKind.Dust;
            public Color Tint = Color.white;
            public Does Does;
            public string[] Says;
        }

        static readonly Color s_Straw = new Color(1f, 0.85f, 0.45f);
        static readonly Kind[] s_Kinds =
        {
            new Kind { Name = "scarecrow", Prompt = "Shake hands", Sound = "leaves_shake", Pitch = 1.1f, Lean = 9f, Fx = FxKind.Grass, Puff = 0.7f, Tint = s_Straw, High = 0.55f, Does = Does.Hat,
                Says = new[] { "A strong hand, for straw.", "The birds stopped being scared years ago. They visit.", "Nice hat." } },
            new Kind { Name = "mailbox", Prompt = "Look inside", Sound = "page_turn", Lean = 1.2f, High = 0.9f, Front = -0.5f, Does = Does.Post,
                Says = new[] { "Two letters. Neither is for me.", "A postcard with a whale on it. No sender.", "A book of seeds. Somebody wants every pumpkin in it.", "A thank-you note, addressed to the wind." } },
            new Kind { Name = "beehive", Prompt = "Listen", Sound = "wing_flap", Pitch = 2.4f, Loud = 0.3f, Lean = 1.2f, Puff = 0.5f, Tint = new Color(1f, 0.8f, 0.3f), Does = Does.Hive,
                Says = new[] { "A very busy hum.", "They are talking about the cherry trees.", "I'll leave them to it." } },
            new Kind { Name = "flower", Prompt = "Smell the flowers", Sound = "leaves_shake", Pitch = 1.5f, Loud = 0.35f, Lean = 6f, Fx = FxKind.Petals, Puff = 0.6f,
                Says = new[] { "Like warm honey.", "A bee got here first.", "Ah. Ah. ...No, it's gone." } },
            new Kind { Name = "haystack", Prompt = "Jump in the hay", Sound = "leaves_shake", Pitch = 0.75f, Loud = 0.9f, Lean = 2f, Squash = 1.6f, Fx = FxKind.Grass, Puff = 2f, Tint = s_Straw, High = 0.6f, Does = Does.Hop,
                Says = new[] { "Hay in the hair. Hay in the boots.", "Ouch. There is a fork in here.", "Something squeaked. Then it didn't." } },
            new Kind { Name = "sign", Prompt = "Read the sign", Sound = "wood_creak", Pitch = 1.3f, Loud = 0.35f, Lean = 1.6f, Does = Does.Way },
            new Kind { Name = "notice", Prompt = "Read the notices", Sound = "page_turn", Loud = 0.7f, Lean = 0.4f, High = 0.6f, Front = 0.1f, Does = Does.News },
            new Kind { Name = "bird_bath", Prompt = "Splash", Sound = "splash_small", Pitch = 1.25f, Loud = 0.5f, Lean = 0f, Fx = FxKind.Splash, Puff = 0.5f, High = 0.9f, Does = Does.Bath,
                Says = new[] { "Cold. Exactly right for sparrows.", "The stone bird did not blink.", "Somebody small will want a word about this." } },
            new Kind { Name = "cairn", Prompt = "Add a stone", Sound = "foot_stone", Pitch = 1.3f, Lean = 0f, High = 0.9f, Does = Does.Stack },
            new Kind { Name = "broom", Prompt = "Sweep a bit", Sound = "foot_sand", Pitch = 1.5f, Lean = 5f, Puff = 1.1f, High = 0.68f, Does = Does.Sweep,
                Says = new[] { "Much better.", "The dust just moved over there." } },
            new Kind { Name = "crystal", Prompt = "Tap the crystal", Loud = 0.7f, Lean = 0f, Fx = FxKind.Sparkle, Puff = 0.9f, Tint = new Color(0.7f, 0.95f, 1f), High = 0.55f, Does = Does.Ring },
            new Kind { Name = "mushroom", Prompt = "Poke it", Sound = "mushroom_boing", Pitch = 1.7f, Loud = 0.35f, Lean = 4f, Squash = 2.4f, Puff = 0.35f, High = 0.8f,
                Says = new[] { "It wobbled back.", "Soft. Slightly damp. Friendly.", null } },
            new Kind { Name = "crab_pot", Prompt = "Shake the crab trap", Sound = "wood_creak", Pitch = 1.4f, Lean = 7f, Puff = 0.2f, High = 1f, Does = Does.Pot,
                Says = new[] { "Empty. Clever crabs.", "Somebody left a shell to say thank you.", "Still empty. Good for them." } },
            new Kind { Name = "net_rack", Prompt = "Touch the nets", Sound = "leaves_shake", Pitch = 0.8f, Loud = 0.4f, Lean = 2f, High = 0.7f,
                Says = new[] { "Smells of Tuesday.", "Every knot was tied by hand. It took a whole winter." } },
            new Kind { Name = "fishing_rod", Prompt = "Check the fishing line", Sound = "rope_creak", Pitch = 1.6f, Loud = 0.4f, Lean = 3f, High = 0.4f, Does = Does.Line,
                Says = new[] { "Nothing.", "Still nothing. Lovely, though.", "A bite! No. Only a crab, waving." } },
            new Kind { Name = "easel", Prompt = "Add a dab of paint", Sound = "page_turn", Pitch = 0.9f, Loud = 0.3f, Lean = 0.7f, High = 0.8f, Front = 0.1f, Does = Does.Paint,
                Says = new[] { "The same view, with more boats.", "The paint is still wet. So is my thumb.", "They got the light exactly right.", "It needed a dab there. Probably.", "Is that a bird now? It is now.",
                    "I should stop.", "I have not stopped.", "They will never notice." } },
            new Kind { Name = "laundry", Prompt = "Feel the washing", Sound = "sail_flap", Pitch = 1.5f, Loud = 0.3f, Lean = 0f, High = 0.65f, Does = Does.Wash,
                Says = new[] { "Nearly dry. It has been nearly dry for days.", "One sock short. There is always one sock short.", "Smells of soap and weather." } },
            new Kind { Name = "market_stall", Prompt = "Take a snack", Sound = "wood_creak", Pitch = 1.2f, Loud = 0.3f, Lean = 0.6f, High = 0.5f, Does = Does.Snack,
                Says = new[] { "Take what you like. Nobody is counting. Bring back a story.", "Fruit, vegetables, and one kind of mystery.", "The apples are looking at me." } },
            new Kind { Name = "backpack", Prompt = "Touch the glider", Sound = "sail_flap", Pitch = 1.3f, Loud = 0.4f, Lean = 5f, High = 0.8f,
                Says = new[] { "Cloth, string and a lot of hope.", "Somebody else's. Mine is already on my back." } },
            new Kind { Name = "driftwood", Prompt = "Knock on it", Sound = "foot_wood", Pitch = 0.8f, Loud = 0.5f, Lean = 1.6f, Fx = FxKind.Sand, Puff = 0.7f, High = 0.8f,
                Says = new[] { "It was a tree, and then a journey.", "Hollow. Somebody small lives here." } },
            new Kind { Name = "table", Prompt = "Knock on wood", Sound = "foot_wood", Pitch = 1.25f, Lean = 1.8f, Puff = 0.45f, High = 1f, Says = new[] { "For luck.", "One more, to be safe." } },
            new Kind { Name = "tent", Prompt = "Look into the tent", Sound = "jump_cloth", Pitch = 0.85f, Loud = 0.5f, Lean = 0.5f, High = 0.6f, Front = 0.2f,
                Says = new[] { "It smells of last summer in here.", "One bed, one blanket, no alarm clock.", "Rain would sound good on this." } },
            new Kind { Name = "statue", Prompt = "Say hello", Sound = "foot_stone", Loud = 0.3f, Lean = 0f, Puff = 0.4f, Far = 1f, Says = new[] { "Not a talker.", "It has seen worse weather." } },
        };
        static readonly Kind s_Other = new Kind { Puff = 0.3f };

        // board: what is painted on the signposts. tools/art/textures/signs.py reads this list, so run it after a change.
        static readonly (string place, string name, string board)[] s_Places =
        {
            ("plaza", "Stillwater", "Stillwater"), ("lake_dock", "The lake", "Lake"), ("stones", "The Singing Stones", "Singing Stones"), ("windmill", "The old windmill", "Old Windmill"), ("giant_tree", "The Heart Tree", "Heart Tree"), ("cherry", "Cherry Terrace", "Cherry Terrace"),
            ("waterfall", "Lantern Falls", "Lantern Falls"), ("beach", "The long beach", "Long Beach"), ("ruins", "The Moss Ruins", "Moss Ruins"), ("camp", "The high camp", "High Camp"), ("viewpoint", "World's Edge", "World's Edge"), ("summit", "The summit", "Summit"), ("hot_spring", "The Warm Pool", "Warm Pool"), ("lighthouse", "The lighthouse", "Lighthouse"),
        };
        static readonly string[] s_Ways = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
        static readonly string[] s_News =
        {
            "Lost: one kite. It comes when the wind blows.", "Wanted: somebody to light the lighthouse. Must like stairs.", "The windmill lever isn't stuck. It's shy. Pull for longer.",
            "You may borrow the boat at the pier. It knows the way home.", "The Singing Stones sing every day. Watch, listen, sing it back.", "Warm Pool: shoes off, please.",
            "Please do not take all my apples. Leave some for the deer.", "The swing is repaired. Please jump off carefully.",
        };

        static readonly string[] s_Tones = { "chime_1", "chime_3", "chime_2", "chime_4", "chime_5", "chime_6" };

        const int Tall = 7;
        readonly Transform[] pebble = new Transform[Tall];
        readonly Vector3[] fall = new Vector3[Tall];
        readonly List<(float far, int place)> near = new List<(float, int)>();
        Kind kind;
        Quaternion rest;
        Vector3 restScale, top;
        Sway x, z, squash;
        float reach = 0.5f, tumble, inHay, slide;
        Vector3 leave;
        int said, stones;
        Action answer;
        Func<Vector3> straw;
        float arm = 1f, shaken, swept;

        public override string Prompt => kind != null ? kind.Prompt : "Touch";
        public override float Range => 1.25f + reach + (kind != null ? kind.Far : 0f);
        public override Vector3 Focus => transform.TransformPoint(new Vector3(Along, Mathf.Min(top.y * (kind != null ? kind.High : 0.75f), 1.6f), 0f));
        public override bool Available => base.Available && kind != null && tumble <= 0f && inHay <= 0f && slide <= 0f && (kind.Does != Does.Snack || HandItem.Current == null);
        public override bool From(Vector3 feet)
        {
            if (kind != null && kind.Name == "flower" && Stillwind.Home.Welcomes(feet)) return false;
            Vector3 way = Flat(feet - transform.position), front = Flat(transform.forward);
            return kind == null || kind.Front <= -1f || way.sqrMagnitude < 0.25f || Vector3.Dot(way.normalized, front.normalized) > kind.Front;
        }
        protected internal override float WakeRadius => 28f;
        protected internal override bool Busy => tumble > 0f || crabRun > 0f || swarm > 0f || shine > 0f || due > 0f;

        void Start()
        {
            foreach (var k in s_Kinds) if (Called(k.Name)) { kind = k; break; }
            kind ??= s_Other;
            rest = transform.localRotation;
            restScale = transform.localScale;
            if (!Measure(transform, transform, out Bounds box)) box = new Bounds(Vector3.up * 0.5f, Vector3.one);
            top = new Vector3(0f, box.max.y, 0f);
            reach = Mathf.Clamp(Mathf.Min(box.extents.x, box.extents.z) * transform.lossyScale.x, 0.1f, 1.4f);
            said = Mathf.Abs(Mathf.RoundToInt(transform.position.x * 3f + transform.position.z)) % 3; // not every pot starts with the same joke
            facing = transform.eulerAngles.y;
            Loosen();
        }

        public override void Interact(IPlayer player)
        {
            Vector3 to = Flat(player.Position - transform.position).normalized;
            arm = transform.InverseTransformPoint(player.Position).x < 0f ? -1f : 1f;
            Vector3 at = Focus;
            if (kind.Does == Does.Hat || kind.Does == Does.Sweep) at = Straw();
            else if (kind.Does == Does.Wash || !Handy(player.Position, ref at))
            {
                at.y = Mathf.Min(at.y, player.Position.y + 1.15f);
                if (kind.Does != Does.Wash) at += to * (reach * 0.8f);
            }
            if (kind.Does == Does.Paint) at = PaintBrush.Palm(Dip(), transform.forward);
            Touch(player, at, answer ??= Answer);
        }

        /// <summary>The highest place on this side that a hand gets to without leaning (or climbing) over what is below it.</summary>
        bool Handy(Vector3 feet, ref Vector3 at)
        {
            float near = float.MaxValue;
            for (int i = 0; i < 6; i++) // three heights to find out how near it comes, then the same again to choose
            {
                // Right in front of the chest a hand feels at home lower down.
                float y = Mathf.Min(at.y, feet.y + (i > 2 && near < 0.45f ? 0.95f : 1.15f)) - i % 3 * 0.2f;
                if (i % 3 > 0 && y < feet.y + 0.6f || !Skin(new Vector3(feet.x, y, feet.z), new Vector3(at.x, y, at.z), transform, out Vector3 skin)) continue;
                float far = Flat(skin - feet).magnitude;
                if (i < 3) near = Mathf.Min(near, far);
                else if (far < near + 0.12f) { at = skin; return true; }
            }
            return false;
        }

        /// <summary>The hand of the scarecrow that is nearer, or the handle of the broom. It moves along when the whole thing is shaken.</summary>
        Vector3 Straw() => transform.TransformPoint(kind.Does == Does.Sweep ? new Vector3(0f, 0.98f, 0f) : new Vector3(arm * 0.70f, 1.22f, 0f));

        void Answer()
        {
            if (!Player.Exists) return;
            var p = Player.Current;
            Vector3 away = Flat(transform.position - p.Position).normalized;
            if (kind.Does == Does.Hop)
            {
                inHay = 2.5f;
                leave = away;
                p.Launch(Arc(p.Position, transform.TransformPoint(top) - away * 0.15f, 0.3f)); // right onto the top
                Sfx.Play("jump_cloth", p.Position, 0.6f, 1f, 18f);
                return;
            }
            if (kind.Does == Does.Stack && (stones >= Tall || stones > 3 && UnityEngine.Random.value < (stones - 3) * 0.13f)) { Topple(away); return; }
            Nod(away, kind.Does == Does.Hat ? 0.3f : 1f);
            if (kind.Does == Does.Ring) { Chime(said++, 1f); Echo(); } // tap again for the next note
            else Sfx.Play(kind.Sound, Focus, kind.Loud, kind.Pitch * Vary(), 24f);
            if (kind.Puff > 0f) Fx.Play(kind.Fx, kind.Does == Does.Sweep ? transform.position + Vector3.up * 0.06f : Focus, Vector3.up, kind.Puff, kind.Tint);
            switch (kind.Does)
            {
                case Does.Stack: Add(p); break;
                case Does.Way: Remark(Way(), 3.6f); break;
                case Does.News: Remark(News(), 3.6f); break;
                case Does.Post: Remark(Peek(), 3.6f); break;
                case Does.Wash: Flap(p.Position, 1f); Remark(Line(), 3.6f); break;
                case Does.Pot: Remark(Rummage(away), 3.6f); break;
                case Does.Paint: Dab(); Remark(Watched ? "The painter saw me. We are a team now." : Line(), 3.6f); break;
                case Does.Bath: Remark(Bird(), 3.6f); break;
                case Does.Hat: shaken = 1f; p.Stroke(straw ??= Straw, 1f); Remark(Greeting(), 3.6f); break;
                case Does.Sweep: shaken = 1f; swept = 0.33f; p.Stroke(straw ??= Straw, 1.1f); Remark(Line(), 3.6f); break;
                case Does.Snack: Food.Make(said % 2 == 0 ? Food.Kind.Apple : Food.Kind.Bread, p.HandR != null ? p.HandR.position : Focus).Take(p); Remark(Line(), 3.6f); break;
                case Does.Hive: Swarm(Mathf.Min(++looks, s_Bees.Length), 4.5f, false); Remark(Line(), 3.6f); break; // one more bee every time
                default: Remark(kind.Name == "flower" && UnityEngine.Random.value < 0.15f ? Sneeze(away) : Line(), 3.6f); break;
            }
        }

        // It had to happen some day.
        string Sneeze(Vector3 away)
        {
            Nod(away, 1.6f);
            Fx.Play(kind.Fx, Focus, away + Vector3.up, 2.2f, kind.Tint);
            Sfx.Play(kind.Sound, Focus, 0.8f, 1.2f, 24f);
            return "Achoo! Sorry. Lovely flowers.";
        }

        string Line() => kind.Says == null ? null : kind.Says[said++ % kind.Says.Length];
        static void Remark(string text, float seconds) { if (text != null) Hud.Screen?.Caption(text, seconds); }

        void Nod(Vector3 way, float hard)
        {
            Vector3 v = transform.InverseTransformDirection(way) * (kind.Lean * hard * 0.2f);
            x.V += v.x;
            z.V += v.z;
            squash.V += kind.Squash * hard;
        }

        // ---------------------------------------------------------------- signs and notices
        string Way()
        {
            // One board per look, the nearest place first. After three the boards start again with places further away.
            if (!Places()) return "The paint has faded.";
            int i = said++ % Mathf.Min(near.Count, 6);
            var (far, place) = near[i];
            Swing(i % s_Boards.Length, place);
            float yaw = Mathf.Repeat(Yaw(Flat(Island.Place(s_Places[place].place) - transform.position)) + 22.5f, 360f);
            return $"{s_Places[place].name}: {Mathf.RoundToInt(far / 10f) * 10} metres {s_Ways[Mathf.Min(7, (int)(yaw / 45f))]}.";
        }

        string News()
        {
            int i = said++ % (s_News.Length + 3);
            Lift(i);
            if (i == 1 && Progress.IsAwake(Landmark.Lighthouse)) return "Found: somebody who likes stairs. The lighthouse says thank you.";
            if (i == 2 && Progress.IsAwake(Landmark.Windmill)) return "The windmill lever was never stuck. It was only shy.";
            if (i < s_News.Length) return s_News[i];
            int record = i - s_News.Length;
            float best = PersonalBest.Of(record == 0 ? "skip" : record == 1 ? "snowball" : "cairn");
            if (record == 2) return best > 3f ? $"Tallest cairn so far: {best:0} stones, for a moment." : "Tallest cairn so far: three stones. It could use company.";
            if (record == 0) return best > 1f ? $"Stone skipping, best this summer: {best:0}. Everyone knows whose." : "Stone skipping, best this summer: 2. Nobody has signed it.";
            return best > 0f ? $"Largest snowball so far: {best:0.0} metres. The search party is back." : "Snowballs must be under two metres. This is not a challenge.";
        }

        // ---------------------------------------------------------------- one more stone
        void Add(IPlayer player)
        {
            Land(); // the one before, in case somebody is quick
            if (pebble[stones] == null)
            {
                var g = ThingShapes.Draw("pebble", ThingShapes.Lump(0.05f, 11 + stones % 3, 12), ThingShapes.Paint(stones % 2 == 0 ? "stone" : "cobble"), transform);
                float r = 0.112f * Mathf.Pow(0.88f, stones); // hardly smaller than the one it stands on, or nobody sees that anything happened
                full[stones] = new Vector3(r, r * 0.55f, r * 0.9f);
                pebble[stones] = g.transform;
            }
            var t = pebble[stones];
            t.gameObject.SetActive(true);
            float high = top.y - 0.012f;
            for (int i = 0; i < stones; i++) high += full[i].y * 1.9f;
            t.localScale = Vector3.zero;
            spot[stones] = new Vector3(Mathf.Sin(stones * 2.3f) * 0.008f, high + full[stones].y * 0.95f, Mathf.Cos(stones * 2.3f) * 0.008f);
            t.localRotation = Quaternion.Euler(0f, stones * 77f, 0f);
            t.position = flyFrom = player.HandR != null ? player.HandR.position : player.Position + Vector3.up * 1.2f;
            fly = 0.0001f;
            stones++;
        }

        void Topple(Vector3 away)
        {
            Land();
            tumble = 2.4f;
            int best = stones;
            for (int i = 0; i < stones; i++) fall[i] = away * UnityEngine.Random.Range(0.6f, 1.5f) + Vector3.up * UnityEngine.Random.Range(0.4f, 1.3f) + Vector3.Cross(Vector3.up, away) * UnityEngine.Random.Range(-0.7f, 0.7f);
            Sfx.Play(kind.Sound, Focus, 0.8f, 0.9f, 26f);
            Remark(PersonalBest.Beat("cairn", best) && best > 3 ? $"Ah. {best} stones, though. That's my best." : "Ah.", 2.5f);
        }

        void Tumble(float dt)
        {
            tumble -= dt;
            for (int i = 0; i < stones; i++)
            {
                var t = pebble[i];
                Vector3 p = t.position + fall[i] * dt;
                float floor = Island.Height(p.x, p.z) + 0.02f;
                fall[i].y -= 9.81f * dt;
                if (p.y < floor)
                {
                    p.y = floor;
                    if (fall[i].y < -1f) Sfx.Play(kind.Sound, p, 0.4f, 1.2f + i * 0.12f, 20f);
                    fall[i] = new Vector3(fall[i].x * 0.4f, -fall[i].y * 0.3f, fall[i].z * 0.4f);
                }
                t.position = p;
                t.Rotate(fall[i].z * 200f * dt, 0f, -fall[i].x * 200f * dt, Space.World);
                t.localScale = full[i] * Ease(tumble / 0.6f); // lost in the grass
            }
            if (tumble > 0f) return;
            Clear();
        }

        void Clear()
        {
            for (int i = 0; i < Tall; i++) if (pebble[i] != null) pebble[i].gameObject.SetActive(false);
            stones = 0;
            tumble = fly = 0f;
            pileX = pileZ = default;
        }

        // ---------------------------------------------------------------- motion
        /// <summary>Somebody holds it or has put it somewhere else. It still wobbles when it is touched.</summary>
        internal void StandAt(Vector3 at, Quaternion turn)
        {
            rest = transform.parent != null ? Quaternion.Inverse(transform.parent.rotation) * turn : turn;
            transform.SetPositionAndRotation(at, turn);
        }

        protected override void Tick(float dt)
        {
            if (kind == null) return;
            if (tumble > 0f) Tumble(dt);
            if (inHay > 0f) Hay(dt);
            if (slide > 0f && (slide -= dt) <= 0f) SlideOff();
            Move(dt);
            if (shine > 0f || due > 0f) Gleam(dt);
            if (shaken > 0f)
            {
                x.V += arm * Mathf.Sin((1f - shaken) * 13f) * (kind.Does == Does.Sweep ? 16f : 9f) * dt;
                shaken -= dt;
                if (kind.Does == Does.Sweep && shaken < 1f - swept) { swept += 0.33f; Fx.Play(kind.Fx, transform.position + Vector3.up * 0.06f, Vector3.up, 0.7f, kind.Tint); Sfx.Play(kind.Sound, transform.position, kind.Loud * 0.8f, kind.Pitch * Vary(), 20f); }
            }
            if (Mathf.Abs(x.X) + Mathf.Abs(x.V) + Mathf.Abs(z.X) + Mathf.Abs(z.V) + Mathf.Abs(squash.X) + Mathf.Abs(squash.V) < 0.002f) return;
            x.Step(dt, 150f, 6.5f);
            z.Step(dt, 150f, 6.5f);
            squash.Step(dt, 120f, 7f);
            float s = Mathf.Clamp(squash.X, -0.18f, 0.22f);
            var lean = Quaternion.Euler(Mathf.Clamp(z.X, -0.3f, 0.3f) * Mathf.Rad2Deg, 0f, -Mathf.Clamp(x.X, -0.3f, 0.3f) * Mathf.Rad2Deg);
            if (core.Exists) core.Turn(lean); else transform.localRotation = rest * lean;
            if (kind.Squash > 0f) transform.localScale = Vector3.Scale(restScale, new Vector3(1f + s * 0.6f, 1f - s, 1f + s * 0.6f));
        }

        // The jump lands in the hay, wherever it lands.
        void Hay(float dt)
        {
            float before = inHay;
            inHay -= dt;
            if (!Player.Exists || before > 2.1f) return;
            var p = Player.Current;
            if (p.State == MoveState.Air && p.Velocity.y > -1.5f && inHay > 0f) return;
            inHay = 0f;
            if (Flat(p.Position - transform.position).magnitude > reach + 1.2f) return;
            Vector3 at = p.Position + Vector3.up * 0.3f;
            Nod(Vector3.zero, 1f);
            squash.V += 1.8f;
            itch = 4f;
            hinges?[0].Kick(110f);
            if (p.Position.y > transform.position.y + 0.7f) slide = 0.4f;
            Fx.Play(kind.Fx, at, Vector3.up, kind.Puff * 1.6f, kind.Tint);
            Sfx.Play(kind.Sound, at, kind.Loud, kind.Pitch * Vary(), 28f);
            Sfx.Play("land_soft", at, 0.6f, 0.9f, 22f);
            if (UnityEngine.Random.value > 0.18f) { Remark(Line(), 3f); return; }
            Fx.Play(FxKind.Feathers, at, Vector3.up, 1.1f);
            Sfx.Play("wing_burst", at, 0.7f, 1.15f * Vary(), 30f);
            Remark("That was somebody's nap. Sorry.", 3f);
        }

        // Nobody stands on the tip of a haystack for long: down the far side, and some of it comes along.
        void SlideOff()
        {
            slide = 0f;
            if (!Player.Exists) return;
            var p = Player.Current;
            if (p.State == MoveState.Attached || Flat(p.Position - transform.position).magnitude > reach + 0.5f || p.Position.y < transform.position.y + 0.7f) return;
            Vector3 go = p.MoveInput.sqrMagnitude > 0.04f ? Flat(p.MoveInput).normalized : leave;
            for (int k = 0; k < 5; k++)
            {
                Vector3 way = Quaternion.Euler(0f, (k + 1) / 2 * (k % 2 == 0 ? 72f : -72f), 0f) * go, to = transform.position + way * (reach + 1.15f);
                if (!Stand(to + Vector3.up * 0.3f, out Vector3 feet, transform, 0.9f, 1.8f) || Still(feet) > 0.5f || !Fits(feet, transform)) continue;
                p.Launch(Arc(p.Position, feet, 0.3f));
                Nod(way, 1f);
                squash.V += 1.4f;
                Fx.Play(kind.Fx, p.Position, way + Vector3.up, kind.Puff, kind.Tint);
                Sfx.Play(kind.Sound, p.Position, 0.6f, 1.2f * Vary(), 24f);
                return;
            }
        }

        protected override void Greet()
        {
            if (kind == null || !Player.Exists) return;
            Nod(Flat(transform.position - Player.Current.Position).normalized, 0.22f);
            if (kind.Does == Does.Wash) Flap(Player.Current.Position, 0.25f);
        }

        public override void Bump(Vector3 point, Vector3 velocity)
        {
            if (kind == null) return;
            Nod(Flat(velocity).normalized, Mathf.Clamp(velocity.magnitude * 0.2f, 0.3f, 1.6f));
            Struck(point, velocity);
            Sfx.Play(kind.Does == Does.Ring ? s_Tones[said % s_Tones.Length] : kind.Sound, point, Mathf.Clamp01(velocity.magnitude * 0.08f), kind.Does == Does.Ring ? 1f : kind.Pitch * 0.9f, 22f);
            if (kind.Does == Does.Ring) shine = Mathf.Max(shine, Mathf.Clamp01(velocity.magnitude * 0.1f));
            if (kind.Does == Does.Stack && stones > 0 && velocity.magnitude > 3f && tumble <= 0f) Topple(Flat(velocity).normalized);
        }

        protected internal override void StartOver()
        {
            Clear();
            if (kind == null) return;
            Tidy();
            inHay = slide = due = 0f;
            if (shine > 0f) Gleam(100f);
            x = z = squash = default;
            transform.localRotation = rest;
            transform.localScale = restScale;
        }
    }
}
