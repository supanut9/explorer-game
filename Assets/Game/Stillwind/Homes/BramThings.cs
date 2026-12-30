using UnityEngine;

namespace Stillwind
{
    /// <summary>Bram's oven. Behind the little iron door it glows, there is always bread in it, and whatever was kneaded on the table ends up here.</summary>
    [DisallowMultipleComponent]
    public sealed class BreadOven : RoomThing
    {
        const int Loaves = 3;
        const float Bakes = 16f, Wide = 165f; // right round to the wall: half open, the door stood between the oven and whoever looked in
        static readonly int Tint_ = Shader.PropertyToID("_Tint"), Glow_ = Shader.PropertyToID("_Glow");
        static MaterialPropertyBlock s_Block;

        Part door;
        readonly Part[] loaf = new Part[Loaves];
        readonly bool[] taken = new bool[Loaves];
        Transform own;            // the loaf the player has made
        Renderer[] crust;
        Color[] brown;
        Fire fire;
        Renderer embers;
        ISoundLoop roar;
        Vector3 hinge = Vector3.up;
        float sign = 1f, stay, angle, speed, baked = -1f, spark;
        bool open, told;

        public override string Prompt => !open ? "Open the oven" : baked >= Bakes ? "Take your loaf" : Next() >= 0 ? "Take a loaf" : "Close the oven";
        public override float Range => 1.9f;
        public override Vector3 Focus => transform.position + transform.forward * 0.12f;
        protected internal override bool Busy => open || angle > 0.2f || baked >= 0f;
        internal bool Baking => baked >= 0f && baked < Bakes;
        internal bool Holds => baked >= 0f;

        void Start()
        {
            door = Piece("oven_door");
            for (int i = 0; i < Loaves; i++) loaf[i] = Piece("loaf_" + (i + 1));
            fire = new Fire(transform, -Vector3.forward * 0.18f + Vector3.down * 0.05f, 0.24f, 4, 2.6f, 3.6f, 0.9f) { Away = transform.forward * 0.3f };
            // The heap of embers in the model is of the same stuff as the lamp under the ceiling and went out with it, every morning. This one lies on top and never does.
            var heap = ThingShapes.Draw("Embers", ThingShapes.Lump(0.45f, 5, 14), ThingShapes.Paint("wood_dark"), transform, false).transform;
            heap.localPosition = new Vector3(0f, -0.16f, -0.22f);
            heap.localScale = new Vector3(0.25f, 0.115f, 0.235f);
            embers = heap.GetComponent<Renderer>();
            if (!door.Exists) return;
            // The hinge is on one side: opening swings the other side out into the room.
            Vector3 out_ = Home.transform.InverseTransformDirection(transform.forward);
            if (Measure(door.T, Home.transform, out Bounds b))
            {
                Vector3 arm = Flat(b.center - Home.transform.InverseTransformPoint(door.T.position));
                sign = Vector3.Dot(Vector3.Cross(Vector3.up, arm), out_) >= 0f ? 1f : -1f;
            }
        }

        int Next() { for (int i = 0; i < Loaves; i++) if (loaf[i].Exists && !taken[i]) return i; return -1; }

        public override void Interact(IPlayer player)
        {
            if (!open) { Touch(player, door.Exists ? door.T.position : Focus, Open); return; }
            if (baked < Bakes && Next() < 0) { Touch(player, Focus, () => stay = 0f); return; }
            Touch(player, transform.position, Take);
        }

        internal void Open()
        {
            stay = 7f;
            if (open) return;
            open = true;
            Sfx.Play("oven_door", transform.position, 0.7f, Vary(0.04f), 16f);
            Fx.Play(FxKind.Embers, transform.position, transform.forward, 1.2f);
        }

        void Take()
        {
            if (!Player.Exists) return;
            stay = 5f;
            Vector3 at = transform.position;
            bool mine = baked >= Bakes;
            if (mine) { baked = -1f; at = own.position; own.gameObject.SetActive(false); }
            else
            {
                int i = Next();
                if (i < 0) return;
                taken[i] = true;
                at = loaf[i].T.position;
                loaf[i].T.gameObject.SetActive(false);
            }
            var bread = Food.Make(Food.Kind.Bread, at);
            bread.Taste = mine ? "You made this. It tastes of being proud." : "Still too hot. Worth it.";
            bread.Take(Player.Current);
            Fx.Play(FxKind.Smoke, at, Vector3.up, 0.25f, new Color(1f, 1f, 1f, 0.4f));
        }

        /// <summary>Whatever was shaped on the table goes in, in front of the others.</summary>
        internal void Bake()
        {
            if (own == null)
            {
                var like = loaf[1].Exists ? loaf[1].T : null;
                if (like == null) return;
                own = Instantiate(like.gameObject, like.parent).transform;
                own.name = "own loaf";
                own.position = HomeSpots.Find(Home.Id, "loaf_own", out var place) ? Home.World(place) : transform.position - transform.forward * 0.04f + Vector3.down * 0.10f;
                own.rotation = Quaternion.AngleAxis(70f, Vector3.up) * like.rotation;
                crust = own.GetComponentsInChildren<Renderer>(true);
                brown = new Color[crust.Length];
                for (int i = 0; i < crust.Length; i++) brown[i] = crust[i].sharedMaterial != null && crust[i].sharedMaterial.HasProperty(Tint_) ? crust[i].sharedMaterial.GetColor(Tint_) : Color.white;
            }
            own.gameObject.SetActive(true);
            baked = 0f;
            Brown(0f);
            Open();
            stay = 3.5f;
        }

        // From pale dough to a dark crust.
        void Brown(float t)
        {
            s_Block ??= new MaterialPropertyBlock();
            for (int i = 0; i < crust.Length; i++)
            {
                s_Block.Clear();
                s_Block.SetColor(Tint_, Color.Lerp(new Color(0.96f, 0.86f, 0.68f), brown[i], Ease(t)));
                crust[i].SetPropertyBlock(s_Block);
            }
            own.localScale = own.localScale.normalized * (loaf[1].T.localScale.magnitude * Mathf.Lerp(0.82f, 1.05f, Ease(t * 1.4f)));
        }

        protected override void Tick(float dt)
        {
            if (baked >= 0f && baked < Bakes)
            {
                baked += dt;
                Brown(baked / Bakes);
                if (baked >= Bakes)
                {
                    Say("It smells done.");
                    Fx.Play(FxKind.Smoke, transform.position + transform.forward * 0.3f, Vector3.up, 0.5f, new Color(1f, 0.97f, 0.9f, 0.5f));
                }
            }
            if (open && (stay -= dt) <= 0f && !(Player.Exists && Flat(Player.Current.Position - transform.position).sqrMagnitude < 1.1f && stay > -12f))
            {
                open = false;
                Sfx.Play("oven_door", transform.position, 0.45f, 0.85f, 14f);
            }
            float goal = open ? Wide : 0f;
            speed += ((goal - angle) * 26f - speed * 7.5f) * dt;
            angle = Mathf.Max(0f, angle + speed * dt);
            if (angle <= 0f && speed < 0f) speed = 0f;
            door.Turn(Quaternion.AngleAxis(sign * angle, hinge));

            float ajar = Mathf.Clamp01(angle / 60f);
            fire.Level = (0.55f + 0.45f * ajar) * (1f + 0.07f * Mathf.Sin(Time.time * 6.1f) + 0.05f * Mathf.Sin(Time.time * 13.7f));
            if (embers != null)
            {
                s_Block ??= new MaterialPropertyBlock();
                s_Block.Clear();
                s_Block.SetVector(Glow_, new Vector4(0.6f, 0.10f, 0.012f, 1f) * (1f + 0.16f * Mathf.Sin(Time.time * 1.7f) + 0.08f * Mathf.Sin(Time.time * 4.3f)));
                embers.SetPropertyBlock(s_Block, 0);
            }
            roar ??= Sfx.Loop("oven_roar", transform, 0f, 11f);
            roar.Volume = 0.10f + 0.45f * ajar;
            roar.Pitch = 0.94f + 0.08f * ajar;
            if (Home.Light != null) Home.Light.Hearth = 0.35f + 0.65f * ajar;
            if (ajar > 0.5f && (spark -= dt) <= 0f) { spark = Random.Range(0.8f, 2.4f); Fx.Play(FxKind.Embers, transform.position, transform.forward + Vector3.up * 0.4f, 0.5f); }
            if (told || !open || Next() < 0) return;
            told = true;
            Say("Bram never locks it. “Bread that nobody eats is only a warm stone.”", 5f);
        }

        void Quiet() { roar?.Dispose(); roar = null; }
        protected internal override void WokeUp() { if (fire != null) fire.Follow(); }

        /// <summary>Whoever comes back finds new bread.</summary>
        internal void Refill()
        {
            for (int i = 0; i < Loaves; i++) { taken[i] = false; if (loaf[i].Exists) loaf[i].T.gameObject.SetActive(true); }
        }

        protected override void OnDisable()
        {
            Quiet();
            fire?.Forget();
            if (fire != null) fire.Level = 0f;
            if (Room != null && Room.Light != null) Room.Light.Hearth = 0f;
            open = false;
            angle = speed = 0f;
            door.Turn(Quaternion.identity);
            base.OnDisable();
        }

        protected override void OnEnable() { base.OnEnable(); Refill(); }
        protected internal override void StartOver() { Refill(); baked = -1f; if (own != null) own.gameObject.SetActive(false); told = false; }
        protected override void Greet() { if (!open) Fx.Play(FxKind.Embers, transform.position + transform.forward * 0.15f, transform.forward, 0.3f); }
    }

    /// <summary>A lump of dough that gives, comes back and gets better with every push. Five of them, then it is a loaf.</summary>
    [DisallowMultipleComponent]
    public sealed class DoughLump : RoomThing
    {
        const int Enough = 5;
        internal BreadOven Oven;
        Transform dough;
        Vector3 size;
        Sway press, lean;
        float away, rise;
        int pushes;
        Vector3 pushed = Vector3.forward;

        public override float Closely => 2.5f;
        public override string Prompt => pushes >= Enough ? "Put it in the oven" : "Knead the dough";
        public override bool Available => base.Available && dough != null && away <= 0f && !(pushes >= Enough && Oven != null && Oven.Holds);
        public override float Range => 1.6f;
        public override Vector3 Focus => transform.position + Vector3.up * 0.16f;
        protected internal override bool Busy => away > 0f || Mathf.Abs(press.X) + Mathf.Abs(press.V) > 0.002f;

        void Start()
        {
            dough = Home.Holder("dough");
            if (dough != null) size = dough.localScale;
        }

        public override void Interact(IPlayer player)
        {
            pushed = Home.transform.InverseTransformDirection(Flat(transform.position - player.Position).normalized);
            Touch(player, transform.position + Vector3.up * 0.1f, pushes >= Enough ? (System.Action)Into : Push);
        }

        void Push()
        {
            pushes++;
            press.V -= 4.6f;
            lean.V += 1.5f * (pushes % 2 == 0 ? 1f : -1f);
            Sfx.Play("dough", transform.position, 0.6f, Vary(0.08f), 12f);
            Fx.Play(FxKind.Dust, transform.position + Vector3.up * 0.06f, Vector3.up, 0.4f, new Color(1f, 1f, 0.98f, 0.7f));
            if (pushes == Enough) Say("Round, smooth, and a little proud of itself.");
        }

        void Into()
        {
            pushes = 0;
            away = 26f;
            dough.gameObject.SetActive(false);
            Sfx.Play("dough", transform.position, 0.5f, 1.2f, 12f);
            if (Oven != null) Oven.Bake();
        }

        protected override void Tick(float dt)
        {
            if (dough == null) return;
            if (away > 0f)
            {
                if ((away -= dt) > 0f) return;
                dough.gameObject.SetActive(true); // there is always more
                rise = 0f;
            }
            rise = Mathf.MoveTowards(rise, 1f, dt * 0.9f);
            press.Step(dt, 120f, 7.5f);
            lean.Step(dt, 90f, 6f);
            float p = Mathf.Clamp(press.X * 2.2f, -0.45f, 0.3f), round = pushes / (float)Enough, breath = 0.012f * Mathf.Sin(Time.time * 1.3f);
            float tall = (1f + p + breath) * Mathf.Lerp(1f, 1.16f, round), wide = (1f - p * 0.45f) * Mathf.Lerp(1f, 0.93f, round);
            dough.localScale = Vector3.Scale(size, new Vector3(wide, tall, wide)) * Mathf.Lerp(0.3f, 1f, Ease(rise));
            Vector3 over = Vector3.Cross(Vector3.up, pushed);
            dough.localRotation = Quaternion.AngleAxis(lean.X * 60f, over.sqrMagnitude > 0.01f ? over : Vector3.right);
        }

        protected override void Greet() => press.V -= 0.8f;
        public override void Bump(Vector3 point, Vector3 velocity) { press.V -= 3f; Sfx.Play("dough", point, 0.5f, 1f, 12f); }
        protected internal override void StartOver() { pushes = 0; away = 0f; if (dough != null) dough.gameObject.SetActive(true); }
    }

    /// <summary>Five ladles on a rail. A hand that runs along them makes a small tune.</summary>
    [DisallowMultipleComponent]
    public sealed class Ladles : RoomThing
    {
        const int Most = 5;
        const float Wide = 40f; // degrees of a swing of 1
        readonly Part[] ladle = new Part[Most];
        readonly Sway[] swing = new Sway[Most];
        readonly float[] wait = new float[Most], most = new float[Most];
        Vector3 forth;
        bool back;

        public override float Closely => 3f;
        public override string Prompt => "Run a hand along the ladles";
        public override Vector3 Focus => transform.position + Vector3.down * 0.2f;
        protected internal override bool Busy { get { foreach (var s in swing) if (Mathf.Abs(s.X) + Mathf.Abs(s.V) > 0.01f) return true; foreach (var w in wait) if (w > 0f) return true; return false; } }

        void Start()
        {
            for (int i = 0; i < Most; i++)
            {
                ladle[i] = Piece("ladle_" + (i + 1), i == 0);
                // The wall is a hand's breadth behind them, so the long ones knock against it first.
                float length = ladle[i].Exists && ladle[i].T.TryGetComponent(out Renderer look) ? look.bounds.size.y : 0.4f;
                most[i] = Mathf.Asin(Mathf.Clamp01(0.095f / Mathf.Max(length, 0.1f))) * Mathf.Rad2Deg / Wide;
            }
            forth = Home.transform.InverseTransformDirection(transform.forward);
        }

        public override void Interact(IPlayer player)
        {
            back = !back;
            int first = back ? Most - 1 : 0;
            Touch(player, Low(first), () => { for (int i = 0; i < Most; i++) wait[back ? Most - 1 - i : i] = 0.01f + i * 0.13f; });
        }

        Vector3 Low(int i) => ladle[i].Exists ? ladle[i].T.position + Vector3.down * 0.22f : Focus;

        void Ring(int i, float hard)
        {
            swing[i].V += 2.4f * hard;
            Sfx.Play("ladle", Low(i), 0.45f * hard, 0.82f + i * 0.11f, 14f);
        }

        protected override void Tick(float dt)
        {
            for (int i = 0; i < Most; i++)
            {
                if (wait[i] > 0f && (wait[i] -= dt) <= 0f)
                {
                    wait[i] = 0f;
                    Ring(i, 1f);
                    if (Player.Exists) Player.Current.Reach(Low(i));
                }
                if (Mathf.Abs(swing[i].X) + Mathf.Abs(swing[i].V) < 0.002f) continue;
                swing[i].Step(dt, 30f + i * 5f, 1.1f);
                if (swing[i].X > most[i])
                {
                    float hit = swing[i].V;
                    swing[i].X = most[i];
                    swing[i].V = Mathf.Min(hit, 0f) - 0.45f * Mathf.Max(hit, 0f);
                    if (hit > 0.5f) Sfx.Play("ladle", Low(i), 0.12f * hit, 0.6f + i * 0.09f, 10f);
                }
                // They hang close together: a wide swing touches the next one.
                if (swing[i].X > 0.2f && i + 1 < Most && Mathf.Abs(swing[i + 1].V) < 0.4f && wait[i + 1] <= 0f) { swing[i].V *= -0.4f; Ring(i + 1, 0.4f); }
                ladle[i].Turn(Quaternion.AngleAxis(swing[i].X * Wide, Vector3.Cross(Vector3.up, forth)) * Quaternion.AngleAxis(swing[i].X * 14f, forth));
            }
        }

        protected override void Greet() => Ring(Random.Range(0, Most), 0.25f);
        public override void Bump(Vector3 point, Vector3 velocity) { for (int i = 0; i < Most; i++) wait[i] = 0.01f + 0.06f * i; }
    }

    /// <summary>A sack full of flour. It answers a friendly pat with a white cloud, and the cloud has consequences.</summary>
    [DisallowMultipleComponent]
    public sealed class FlourSack : RoomThing
    {
        Transform sack;
        Vector3 size;
        Sway squash;
        float sneeze = -1f, hang;
        int pats;

        public override string Prompt => "Pat the flour sack";
        public override Vector3 Focus => transform.position + Vector3.up * 0.55f;
        protected internal override bool Busy => sneeze >= 0f || hang > 0f || Mathf.Abs(squash.X) > 0.001f;

        void Start() { sack = Home.Holder("flour_sack"); if (sack != null) size = sack.localScale; }
        public override void Interact(IPlayer player) => Touch(player, transform.position + Vector3.up * 0.5f, Pat);

        void Pat()
        {
            squash.V -= 2.6f;
            hang = 0.7f;
            pats++;
            Sfx.Play("flour_puff", transform.position + Vector3.up * 0.5f, 0.7f, Vary(), 14f);
            Fx.Play(FxKind.Dust, transform.position + Vector3.up * 0.6f, Vector3.up, 1.5f, new Color(1f, 1f, 0.98f, 0.9f));
            if (sneeze < 0f) sneeze = 0f;
        }

        protected override void Tick(float dt)
        {
            if (hang > 0f) { hang -= dt; if (Random.value < dt * 14f) Fx.Play(FxKind.Dust, transform.position + Vector3.up * 0.75f + Random.insideUnitSphere * 0.25f, Vector3.up * 0.4f, 0.6f, new Color(1f, 1f, 0.98f, 0.5f)); }
            if (sack != null && Mathf.Abs(squash.X) + Mathf.Abs(squash.V) > 0.001f)
            {
                squash.Step(dt, 200f, 10f);
                float p = Mathf.Clamp(squash.X * 1.6f, -0.3f, 0.2f);
                sack.localScale = Vector3.Scale(size, new Vector3(1f - p * 0.4f, 1f + p, 1f - p * 0.4f));
            }
            if (sneeze < 0f || !Player.Exists) return;
            // Aa ... aah ... tchoo.
            float was = sneeze;
            sneeze += dt;
            var p2 = Player.Current;
            Vector3 head = p2.Head != null ? p2.Head.position : p2.Position + Vector3.up * 1.3f, ahead = p2.Forward;
            if (sneeze > 0.7f && sneeze < 1.45f) p2.LookAt(head + ahead * 2f + Vector3.up * Mathf.Lerp(0.3f, 2.2f, (sneeze - 0.7f) / 0.75f), 0.2f);
            else if (sneeze >= 1.45f && sneeze < 2f) p2.LookAt(head + ahead * 1.2f + Vector3.down * 1.4f, 0.2f);
            if (was < 1.45f && sneeze >= 1.45f)
            {
                Sfx.Play("sneeze", head, 0.8f, Vary(0.05f), 20f);
                Fx.Play(FxKind.Dust, head + ahead * 0.3f, ahead, 1f, new Color(1f, 1f, 0.98f, 0.8f));
                squash.V -= 1f;
            }
            if (sneeze < 2.4f) return;
            sneeze = -1f;
            if (pats == 1) Say("Bless you, says nobody. The flour says nothing either.");
        }

        protected override void Greet() => squash.V -= 0.6f;
        public override void Bump(Vector3 point, Vector3 velocity) { squash.V -= 2f; hang = 0.5f; Sfx.Play("flour_puff", point, 0.5f, 1.1f, 14f); }
        protected internal override void StartOver() { sneeze = -1f; pats = 0; }
    }
}
