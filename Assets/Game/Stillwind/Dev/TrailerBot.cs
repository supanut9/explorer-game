using System.Collections;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Plays short scenes for a trailer. Each is filmed by a camera of its own, one picture for every frame, while the robot walks, flies or
    /// plays with something. The game's own films of the six landmarks and the whale are recorded elsewhere, from the journey.</summary>
    public sealed class TrailerBot : Robot
    {
        /// <summary>Where the camera is and what it looks at, t from 0 to 1 through the scene.</summary>
        delegate void Lens(float t, out Vector3 from, out Vector3 at, out float fov);

        Lens lens;
        string reel;
        int frame, frames;
        Vector3 soft; // where the player is, without the small jolts of every step
        bool softly;

        /// <summary>scenes: names with commas between, see Scene(). Those that show the island awake need all landmarks awake.</summary>
        public static TrailerBot Begin(string scenes)
        {
            var b = Make<TrailerBot>();
            b.StartCoroutine(b.Play(scenes.Split(',')));
            return b;
        }

        protected override void Awake() { base.Awake(); RobotEye.Last += Expose; }
        protected override void OnDestroy() { RobotEye.Last -= Expose; base.OnDestroy(); }

        IEnumerator Play(string[] scenes)
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            began = Time.time;
            foreach (string s in scenes)
            {
                Doing = s.Trim();
                for (float t = 0f; t < 30f && !Game.Playing; t += Time.deltaTime) yield return null;
                yield return Scene(Doing);
                while (lens != null) yield return null;
                Release();
                HandItem.PutAway();
                if (Me.State == MoveState.Attached) Me.Detach();
                Note($"{Doing}: {frames} pictures, player {Me.State} at {Me.Position:F1}");
            }
            Note(Trouble.Length == 0 ? "everything worked" : "trouble: " + Trouble);
            Done = true;
        }

        // ---------------------------------------------------------------- the camera
        void Film(string name, float seconds, Lens with) { reel = name; frame = 0; frames = Mathf.RoundToInt(seconds * 30f); softly = false; lens = with; }

        void Expose()
        {
            if (lens == null || Cam.Rig == null) return;
            soft = softly ? Vector3.Lerp(soft, Me.Position, 1f - Mathf.Exp(-Time.deltaTime * 9f)) : Me.Position;
            softly = true;
            lens(frames > 1 ? frame / (frames - 1f) : 0f, out Vector3 from, out Vector3 at, out float fov);
            from.y = Mathf.Max(from.y, Floor(from.x, from.z) + 0.3f);
            Camera eye = Cam.Rig.Camera;
            eye.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            eye.fieldOfView = fov;
            Picture($"{reel}/{frame:0000}");
            if (++frame >= frames) lens = null;
        }

        static float Floor(float x, float z) => Mathf.Max(Island.Height(x, z), Mathf.Max(0f, Island.WaterLevel(x, z, out _)));
        /// <summary>A place on the map, up metres over the ground or the water.</summary>
        static Vector3 Over(float x, float up, float z) => new Vector3(x, Floor(x, z) + up, z);

        /// <summary>From one place to another, looking from one thing to another.</summary>
        static Lens Glide(Vector3 a, Vector3 b, Vector3 lookA, Vector3 lookB, float wide, float wideAtEnd = 0f) => (float t, out Vector3 from, out Vector3 at, out float fov) =>
        {
            float e = Mathf.Lerp(t, RigMath.Smooth01(t), 0.4f);
            from = Vector3.Lerp(a, b, e);
            at = Vector3.Lerp(lookA, lookB, e);
            fov = Mathf.Lerp(wide, wideAtEnd > 0f ? wideAtEnd : wide, e);
        };

        /// <summary>Goes along with the player. side: degrees around them from the way they face now, 0 is in front.</summary>
        Lens With(float side, float far, float up, float look = 1f, float wide = 45f, float turn = 0f, float closer = 0f)
        {
            float yaw = Me.Yaw() + side;
            return (float t, out Vector3 from, out Vector3 at, out float fov) =>
            {
                from = soft + Quaternion.Euler(0f, yaw + turn * (t - 0.5f), 0f) * Vector3.forward * (far - closer * t) + Vector3.up * up;
                at = soft + Vector3.up * look;
                fov = wide;
            };
        }

        /// <summary>Goes along with a thing: both places are in its own axes, in metres.</summary>
        static Lens Beside(Transform thing, Vector3 a, Vector3 b, Vector3 look, float wide) => (float t, out Vector3 from, out Vector3 at, out float fov) =>
        {
            Quaternion q = Quaternion.Euler(0f, thing.eulerAngles.y, 0f);
            from = thing.position + q * Vector3.Lerp(a, b, t);
            at = thing.position + q * look;
            fov = wide;
        };

        // ---------------------------------------------------------------- setting the stage
        static void Hour(float hour, bool rain = false)
        {
            Clock.Hour = hour;
            Clock.Paused = true;
            if (WeatherDirector.Current == null) return;
            if (rain) WeatherDirector.Current.StartRain(600f, 1f); else WeatherDirector.Current.Clear(600f, 1f);
        }

        /// <summary>On whatever is there: the ground, a pier, a bridge.</summary>
        static void Stand(float x, float z, float yaw)
        {
            float y = Island.Height(x, z);
            if (Physics.Raycast(new Vector3(x, Floor(x, z) + 4f, z), Vector3.down, out var hit, 8f, 1, QueryTriggerInteraction.Ignore)) y = Mathf.Max(y, hit.point.y);
            Me.Teleport(new Vector3(x, y + 0.03f, z), yaw);
            Cam.Rig?.Snap();
        }

        /// <summary>Goes to a thing and waits until its button shows.</summary>
        IEnumerator Visit(Interactable it, float hour)
        {
            if (it == null) { Complain("nothing to visit in " + Doing); yield break; }
            Hour(hour);
            if (!TouchBot.Beside(it, out Vector3 feet)) { Complain("nowhere to stand for " + Doing); yield break; }
            Vector3 to = it.Focus - feet;
            Me.Teleport(feet, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z)).eulerAngles.y);
            Cam.Rig?.Snap();
            yield return Rest(1f);
            if (Interactor.Target != it) yield return Face(it);
        }

        IEnumerator Push(Vector2 stick, float seconds, bool quick = false)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) { GameInput.FakeMove = stick; GameInput.FakeSprint = quick; yield return null; }
        }

        IEnumerator Cut() { while (lens != null) yield return null; }

        // ---------------------------------------------------------------- the scenes
        IEnumerator Scene(string name)
        {
            switch (name)
            {
                // the island asleep
                case "sea":
                    Hour(6.6f); Stand(6f, -258f, 0f);
                    yield return Rest(2f);
                    Film(name, 5f, Glide(Over(26f, 2f, -326f), Over(16f, 2.6f, -300f), Over(-6f, 12f, -200f), Over(-6f, 13f, -200f), 44f));
                    break;
                case "still":
                    Hour(7.4f); Stand(-60f, -202f, 300f);
                    yield return Rest(2f);
                    Film(name, 4.5f, Glide(Over(-70f, 1.2f, -201f), Over(-74f, 1.5f, -197f), Over(-95f, 7f, -178f), Over(-95f, 10f, -178f), 52f));
                    break;
                case "dry":
                    Hour(9.6f); Stand(118f, -84f, 40f);
                    yield return Rest(2f);
                    Film(name, 5f, Falls());
                    break;
                case "walk":
                    Hour(8.4f); Stand(6f, -262f, 0f);
                    yield return Rest(1f);
                    yield return Push(Vector2.up * 0.6f, 1.2f);
                    Film(name, 5f, With(176f, 3.4f, 1.45f, 1.3f, 50f, 10f));
                    yield return Push(Vector2.up * 0.6f, 5f);
                    break;
                case "arrive":
                    Hour(8.4f); Stand(3.4f, -236f, 0f);
                    yield return Rest(1f);
                    yield return Push(Vector2.up * 0.6f, 1.2f);
                    Film(name, 4f, With(-24f, 3.8f, 0.9f, 1f, 38f, 22f));
                    yield return Push(Vector2.up * 0.6f, 4f);
                    break;
                case "lever":
                {
                    var mill = LandmarkSite.Of(Landmark.Windmill) as Windmill;
                    yield return Visit(mill != null ? mill.Lever : null, 8.8f);
                    Film(name, 4f, With(78f, 2.7f, 1.35f, 0.95f, 42f, 16f, 0.3f));
                    GameInput.FakeInteract = true;
                    yield return Cut();
                    break;
                }

                // the island awake
                case "run":
                    Hour(10.2f); Stand(-4f, -86f, 8f);
                    yield return Rest(1.5f);
                    yield return Push(Vector2.up, 1.3f, true);
                    Film(name, 4f, With(16f, 4.6f, 0.85f, 0.9f, 44f, 30f));
                    yield return Push(Vector2.up, 4f, true);
                    break;
                case "glide":
                {
                    Hour(17.9f);
                    Vector3 s = Island.Place("summit");
                    Me.Teleport(new Vector3(s.x + 4f, s.y + 9f, s.z - 22f), 184f);
                    Cam.Rig?.Snap();
                    for (float t = 0f; t < 4f && Me.State != MoveState.Glide; t += Time.deltaTime) { GameInput.FakeMove = Vector2.up; GameInput.FakeJump = t > 0.2f && Mathf.Repeat(t, 0.6f) < 0.12f; yield return null; }
                    GameInput.FakeJump = false;
                    if (Me.State != MoveState.Glide) Complain("the wing does not open");
                    yield return Push(Vector2.up, 1.6f);
                    Film(name, 6f, With(158f, 5.6f, 1.9f, 0.7f, 58f, -46f));
                    yield return Push(Vector2.up, 6f);
                    break;
                }
                case "bounce":
                {
                    Hour(16.4f);
                    BounceMushroom first = null;
                    var glade = new Vector3(-143f, 0f, 27f);
                    foreach (var m in FindObjectsByType<BounceMushroom>()) if (first == null || LandmarkMath.FlatDistance(m.Top, glade) < LandmarkMath.FlatDistance(first.Top, glade)) first = m;
                    if (first == null) { Complain("no mushrooms"); break; }
                    Vector3 mid = first.Top + Vector3.up * 2.4f;
                    Stand(first.Top.x + 5f, first.Top.z - 5f, 0f);
                    yield return Rest(1.5f);
                    float side = LandmarkFilm.FreeSide(mid, 290f, 7f, -1.6f, 2f);
                    Vector3 from = LandmarkFilm.Spot(mid, side, 7f, -1.6f);
                    Me.Teleport(first.Top + Vector3.up * 2f, side + 40f);
                    Film(name, 6f, Glide(from, from + Vector3.up * 0.6f, mid, mid + Vector3.up * 1.8f, 62f));
                    yield return Push(new Vector2(0f, 0.12f), 1f);
                    break;
                }
                case "dog": yield return Pet<Dog>(9.6f); break;
                case "cat": yield return Pet<Cat>(15f); break;
                case "deer": yield return Watch<Deer>(6.9f, "forest_gate", 6f, 0.9f); break;
                case "sheep": yield return Watch<Sheep>(16.8f, "pasture", 5f, 0.6f); break;
                case "fox": yield return Watch<Fox>(18.6f, "forest_gate", 4f, 0.4f); break;
                case "swing":
                {
                    var it = Find<SwingSeat>();
                    yield return Visit(it, 17.4f);
                    yield return Tap();
                    Vector3 was = Me.Position;
                    bool rolls = false;
                    for (float t = 0f; t < 17f; t += Time.deltaTime)
                    {
                        if (!rolls && t > 12f) { rolls = true; Film(name, 5f, Beside(it.transform, new Vector3(2.7f, 0.5f, 4.1f), new Vector3(2.1f, 0.5f, 3.9f), new Vector3(0f, 1.75f, 0.7f), 60f)); }
                        bool same = Vector3.Dot(Quaternion.Euler(0f, Cam.Rig.Yaw, 0f) * Vector3.forward, it.transform.forward) >= 0f; // the stick is meant as the player's camera sees it
                        GameInput.FakeMove = new Vector2(0f, Vector3.Dot(Me.Position - was, it.transform.forward) >= 0f == same ? 1f : -1f);
                        was = Me.Position;
                        yield return null;
                    }
                    break;
                }
                case "row":
                {
                    Rowboat best = null;
                    foreach (var i in Interactable.All) if (i is Rowboat b && (best == null || b.transform.position.y > best.transform.position.y)) best = b; // the lake lies higher than the sea
                    yield return Visit(best, 18.3f);
                    yield return Tap();
                    yield return Rest(1.6f);
                    if (Me.State != MoveState.Attached) { Complain("not in the boat"); break; }
                    var out_ = new Vector3(164f, 20f, 22f); // away from the pier, to the middle of the lake
                    for (float t = 0f; t < 15f; t += Time.deltaTime) { Steer(out_, false, true); yield return null; }
                    Film(name, 5f, With(62f, 6f, 1.1f, 0.7f, 46f, 26f));
                    for (float t = 0f; t < 5f; t += Time.deltaTime) { Steer(out_, false, true); yield return null; }
                    break;
                }
                case "snow":
                {
                    Hour(10.4f);
                    Stand(39.5f, 213.5f, 270f); // along the edge of the summit, with the whole island below
                    if (!SnowPatch.Snowy(Me.Position)) { Complain("no snow here"); break; }
                    yield return Rest(1.6f);
                    yield return Tap();
                    yield return Rest(0.8f);
                    if (HandItem.Current == null) { Complain("no snow in the hand"); break; }
                    yield return Press(0.1f);
                    yield return Rest(0.6f);
                    yield return Push(Vector2.up, 1.4f);
                    Film(name, 4f, With(66f, 4.4f, 1.9f, 0.75f, 52f, 18f));
                    yield return Push(Vector2.up, 4f);
                    break;
                }
                case "soap":
                    yield return Visit(Find<SoapBowl>(), 16.8f);
                    yield return Tap();
                    yield return Rest(0.9f);
                    if (HandItem.Current == null) { Complain("no hoop in the hand"); break; }
                    yield return Press(0.1f);
                    yield return Rest(0.6f);
                    Film(name, 5f, With(58f, 2.8f, 1.25f, 1.25f, 44f, 20f));
                    yield return Press(2.4f);
                    break;
                case "kite":
                    yield return Visit(Find<SwallowKite>(k => k.transform.position.x > 0f), 16.2f);
                    yield return Tap();
                    yield return Rest(3f);
                    Film(name, 5f, With(196f, 4.4f, 0.7f, 3.4f, 66f, 16f));
                    yield return Push(new Vector2(0.9f, 0f), 1.7f);
                    yield return Push(new Vector2(-0.9f, 0f), 1.7f);
                    yield return Push(new Vector2(0.9f, 0f), 1.6f);
                    break;
                case "dandelion":
                {
                    var it = Find<Dandelions>();
                    Hour(9.4f); Stand(it.transform.position.x, it.transform.position.z, it.transform.eulerAngles.y);
                    yield return Rest(1.4f);
                    if (Interactor.Target != it) yield return Face(it);
                    Film(name, 4f, With(26f, 3.2f, 1.35f, 1.05f, 46f, 14f));
                    yield return Tap();
                    yield return Rest(0.4f);
                    yield return Tap();
                    break;
                }
                case "lanterns":
                {
                    var it = Find<SkyLanterns>(l => l.transform.position.z < -100f);
                    yield return Visit(it, 21f);
                    for (int i = 0; i < 4; i++) { if (Interactor.Target != it) yield return Face(it); yield return Tap(); yield return Rest(2.6f); }
                    Vector3 p = it.transform.position;
                    Film(name, 5f, Glide(Side(p, 170f, 7.5f, 1.3f), Side(p, 176f, 8f, 1.3f), p + Vector3.up * 3f, p + Vector3.up * 6.5f, 62f));
                    break;
                }
                case "fire":
                {
                    Hour(20.6f);
                    Vector3 camp = Island.Place("camp");
                    foreach (var i in Interactable.All) if (i is Campfire f && (f.transform.position - camp).magnitude < 14f && f.Prompt.StartsWith("Light")) f.Interact(Me);
                    Seat near = null;
                    foreach (var i in Interactable.All) if (i is Seat s && s.Available && (near == null || (s.Focus - camp).sqrMagnitude < (near.Focus - camp).sqrMagnitude)) near = s;
                    yield return Visit(near, 20.6f);
                    yield return Tap();
                    yield return Rest(2.5f);
                    Vector3 to = Me.Position - camp;
                    float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, turn = 150f, worst = -1f;
                    foreach (float off in new[] { 150f, 205f, 128f, 228f, 180f }) // from where nobody stands before the fire
                    {
                        Vector3 eye = Side(camp, yaw + off, 4.6f, 1.3f);
                        float free = 90f;
                        foreach (var v in FindObjectsByType<Villager>()) if (LandmarkMath.FlatDistance(v.transform.position, camp) < 9f) free = Mathf.Min(free, Vector3.Angle(LandmarkMath.Flat(camp - eye), LandmarkMath.Flat(v.transform.position - eye)));
                        if (Mathf.Min(free, 22f) > worst + 0.5f) { worst = Mathf.Min(free, 22f); turn = off; }
                    }
                    Film(name, 5f, Glide(Side(camp, yaw + turn, 4.6f, 1.3f), Side(camp, yaw + turn + (turn > 180f ? -14f : 14f), 4.2f, 1.2f), camp + to * 0.5f + Vector3.up * 0.7f, camp + to * 0.6f + Vector3.up * 0.8f, 46f));
                    break;
                }
                case "night":
                    Hour(20.2f); Stand(6f, -254f, 0f);
                    yield return Rest(2.5f);
                    Film(name, 5f, Glide(Over(30f, 5f, -262f), Over(24f, 6f, -256f), Over(-8f, 7f, -206f), Over(-6f, 9f, -206f), 50f));
                    break;
                case "home": // an evening at the old neighbour's
                {
                    Home home = Home.Named("home_wren");
                    Vector3 In(float x, float y, float z) => home.transform.TransformPoint(home.Floor + new Vector3(x, y, z));
                    Hour(20.4f);
                    Vector3 toChair = In(-0.73f, 0f, -0.4f) - In(-1.8f, 0f, 0.15f);
                    Me.Teleport(In(-1.8f, 0.05f, 0.15f), Mathf.Atan2(toChair.x, toChair.z) * Mathf.Rad2Deg); // between the fire and the rocking chair
                    Cam.Rig?.Snap();
                    yield return Rest(4f);
                    if (Home.Now != home) { Complain("not in the house"); break; }
                    Film(name, 4f, Glide(In(-0.6f, 1.45f, 2f), In(-0.85f, 1.35f, 1.75f), In(-1.3f, 0.9f, -0.2f), In(-1.3f, 0.95f, -0.2f), 54f));
                    break;
                }
                case "dolphin":
                {
                    Hour(16.6f);
                    Me.Teleport(new Vector3(165f, -0.9f, -290f), 270f);
                    Cam.Rig?.Snap();
                    for (float t = 0f; t < 60f && !(Interactor.Target is DolphinRide); t += Time.deltaTime) yield return null;
                    if (!(Interactor.Target is DolphinRide)) { Complain("no dolphin shows its fin"); break; }
                    yield return Tap();
                    yield return Rest(1f);
                    if (Me.State != MoveState.Attached) { Complain("no hand on the fin"); break; }
                    yield return Push(Vector2.up, 3f, true);
                    Film(name, 4.5f, With(62f, 5.2f, 0.9f, 0.8f, 50f, 24f));
                    for (float t = 0f; t < 4.5f; t += Time.deltaTime) { GameInput.FakeMove = Vector2.up; GameInput.FakeSprint = true; GameInput.FakeJump = t > 0.9f && t < 1f; yield return null; }
                    break;
                }
                case "scarf": // from here on the whale wears it in the later scenes too
                {
                    if (!Ready(out SkyWhale w)) break;
                    Progress.Set(SkyWhaleScarf.Worn);
                    Hour(17.4f); Stand(0f, -60f, 0f);
                    for (float t = 0f; t < 90f && w.Scarf == null; t += Time.deltaTime) yield return null; // nobody sees it being put on
                    if (w.Scarf == null) { Complain("the whale has no scarf"); break; }
                    yield return Rest(3f);
                    Film(name, 5f, Beside(w.Body, new Vector3(-62f, -6f, 62f), new Vector3(-50f, 4f, 46f), new Vector3(0f, 0f, 8f), 50f));
                    break;
                }
                case "falls":
                    Hour(9.6f); Stand(118f, -84f, 40f);
                    yield return Rest(3f);
                    Film(name, 5f, Falls());
                    break;
                case "whale":
                {
                    if (!Ready(out SkyWhale w)) break;
                    Hour(17.6f); Stand(0f, -60f, 0f);
                    yield return Rest(6f);
                    Film(name, 7f, Beside(w.Body, new Vector3(30f, -5f, 44f), new Vector3(26f, 3f, 30f), new Vector3(0f, 1f, 4f), 56f));
                    break;
                }
                case "icon": // the picture of the app, square: ways to look at the whale by day and at sunset, one of them is chosen by eye (every fourth picture is ready)
                {
                    if (!Ready(out SkyWhale w)) break;
                    Hour(10.5f); Stand(0f, -60f, 0f);
                    yield return Rest(14f); // until the sound of the bell has gone by
                    Transform body = w.Body;
                    Film(name, 48f / 30f, (float t, out Vector3 from, out Vector3 at, out float fov) =>
                    {
                        int i = Mathf.RoundToInt(t * 47f) / 4;
                        Clock.Hour = i < 6 ? 10.5f : 18.35f;
                        Quaternion q = Quaternion.Euler(0f, body.eulerAngles.y, 0f);
                        from = body.position + q * (Quaternion.Euler(5f, (24f + 14f * (i % 3)) * (i / 3 % 2 == 0 ? 1f : -1f), 0f) * Vector3.forward * 150f);
                        at = body.position + q * new Vector3(0f, 5f, 6f);
                        fov = 30f;
                    });
                    break;
                }
                case "ride":
                {
                    if (!Ready(out SkyWhale w)) break;
                    Hour(17.9f); Stand(0f, -60f, 0f);
                    yield return Rest(6f);
                    Seat bench = null;
                    foreach (var s in w.Body.GetComponentsInChildren<Seat>()) bench = s;
                    if (bench == null) { Complain("no bench on the whale"); break; }
                    Me.Teleport(bench.Focus + bench.transform.forward * 1.2f + Vector3.up * 0.4f, bench.transform.eulerAngles.y);
                    yield return Rest(1.2f);
                    if (!w.PlayerOnBack) { Complain($"not on its back but at {w.Body.InverseTransformPoint(Me.Position)}"); break; }
                    bench.Interact(Me);
                    yield return Rest(2.4f);
                    // from the face on the bench to the whole whale, every second the same step further away
                    Transform back = w.Body;
                    Vector3 seat = back.InverseTransformPoint(Me.Position + Vector3.up * 1.1f), ahead = back.InverseTransformDirection(Me.Forward);
                    Vector3 way = (new Vector3(ahead.x, 0f, ahead.z).normalized + Vector3.up * 0.2f).normalized;
                    Film(name, 5.6f, (float t, out Vector3 from, out Vector3 at, out float fov) =>
                    {
                        float e = Mathf.Lerp(t, RigMath.Smooth01(t), 0.6f), far = 3.4f * Mathf.Pow(28f, e);
                        from = back.TransformPoint(seat + way * far);
                        at = back.TransformPoint(Vector3.Lerp(seat, new Vector3(0f, -4f, 2f), Mathf.SmoothStep(0f, 1f, (e - 0.35f) / 0.65f)));
                        fov = 50f;
                    });
                    break;
                }
                case "shadow": // of the whale on the sea, and on the lake
                case "shadow_lake":
                {
                    if (!Ready(out SkyWhale w)) break;
                    bool lake = name == "shadow_lake";
                    Hour(12.5f); Stand(6f, -258f, 0f);
                    for (float t = 0f; t < 150f && !(w.Now == SkyWhale.Doing.Swimming && (lake ? w.Body.position.z < 40f && w.Body.position.z > -20f && w.Body.position.x > 120f : w.Body.position.z < -240f && w.Body.position.x < 60f)); t += Time.deltaTime) yield return null;
                    Film(name, 3f, (float t, out Vector3 from, out Vector3 at, out float fov) => { at = w.Body.position; at.y = lake ? 20f : 0f; from = at + new Vector3(lake ? -95f : 60f, 75f, lake ? 40f : -110f); fov = 70f; });
                    break;
                }
                case "end":
                    if (!Ready(out SkyWhale last)) break;
                    Hour(18.5f); Stand(6f, -258f, 0f);
                    yield return Rest(3f);
                    // once in 130 seconds the whale passes the harbour
                    for (float t = 0f; t < 150f && !(last.Now == SkyWhale.Doing.Swimming && last.Body.position.z < -200f && last.Body.position.x < 150f && last.Body.position.x > 110f); t += Time.deltaTime) yield return null;
                    Film(name, 12.5f, Glide(Over(66f, 15f, -470f), Over(80f, 24f, -530f), Over(0f, 40f, 0f), Over(0f, 62f, 0f), 46f));
                    break;
                default: Complain("no scene called " + name); break;
            }
            yield return Cut();
        }

        static Animal Nearest<A>(Vector3 to) where A : Animal
        {
            Animal best = null;
            foreach (Animal a in WildlifeSystem.Current.Animals) if (a is A && (best == null || (a.Position - to).sqrMagnitude < (best.Position - to).sqrMagnitude)) best = a;
            return best;
        }

        // From nearby, while the player stands far enough away.
        IEnumerator Watch<A>(float hour, string place, float far, float high) where A : Animal
        {
            Hour(hour);
            Animal a = Nearest<A>(Island.Place(place));
            if (a == null) { Complain("no animal for " + Doing); yield break; }
            Vector3 to = a.Position;
            float side = LandmarkFilm.FreeSide(to + Vector3.up, 160f, far, 0.2f);
            Vector3 back = LandmarkFilm.Spot(to, side, 26f, 0f);
            Stand(back.x, back.z, side + 180f);
            yield return Rest(1.5f);
            Film(Doing, 5f, (float t, out Vector3 from, out Vector3 at, out float fov) => { at = a.Position + Vector3.up * high; from = LandmarkFilm.Spot(to, side + 14f * t, far - t, high + 0.1f); fov = 42f; });
        }

        // An animal can only be touched while somebody is near it.
        IEnumerator Pet<A>(float hour) where A : Animal
        {
            Hour(hour);
            Animal a = Nearest<A>(Island.Place("plaza"));
            if (a == null) { Complain("no animal for " + Doing); yield break; }
            for (int i = 0; i < 5 && !(Interactor.Target is PetSpot); i++)
            {
                Vector3 p = a.Position + Quaternion.Euler(0f, 200f + 70f * i, 0f) * Vector3.forward * 1.3f, d = a.Position - p;
                Stand(p.x, p.z, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                for (float t = 0f; t < 2.5f && !(Interactor.Target is PetSpot); t += Time.deltaTime) { Steer(a.Position, false, true); GameInput.FakeMove *= 0.4f; yield return null; }
            }
            GameInput.FakeMove = GameInput.FakeLook = null;
            if (!(Interactor.Target is PetSpot)) { Complain($"cannot reach the {typeof(A).Name}"); yield break; }
            Film(Doing, 4f, With(64f, 2.3f, 0.85f, 0.55f, 42f, 16f));
            yield return Tap();
        }

        // the same view of the dry and of the living river, so that one can be cut onto the other
        static Lens Falls() => Glide(new Vector3(131f, 10.6f, -86f), new Vector3(133f, 11.2f, -79f), new Vector3(141f, 12.5f, -52f), new Vector3(141f, 14f, -52f), 56f);

        bool Ready(out SkyWhale w)
        {
            w = SkyWhale.Current;
            if (w == null) { Complain("no whale"); return false; }
            Progress.WakeWhale();
            return true;
        }
    }
}
