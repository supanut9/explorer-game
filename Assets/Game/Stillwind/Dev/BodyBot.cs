using System.Collections;
using UnityEngine;

namespace Stillwind
{
    /// <summary>Puts the explorer's body through everything it can do and takes pictures from close by: for looking at scarf, hair, hands, boots and clothes.</summary>
    public sealed class BodyBot : Robot
    {
        const float X = -28f, Z = -92f; // an open meadow
        string only = "*";
        int who;

        /// <summary>scenes: names from Play, separated by commas, or *. character: 0 explorer_f, 1 explorer_m.</summary>
        public static BodyBot Begin(string scenes, int character)
        {
            var b = Make<BodyBot>();
            b.only = "," + scenes + ",";
            b.who = character;
            b.StartCoroutine(b.Play());
            return b;
        }

        bool Wants(string scene)
        {
            if (only != ",*," && !only.Contains("," + scene + ",")) return false;
            Doing = scene;
            return true;
        }

        /// <summary>Two pictures: what the player sees, and one from close by. side: degrees around the body, 0 from the front.</summary>
        void Both(string name, float side = 150f, float far = 2.6f, float up = 1.35f, float at = 0.95f)
        {
            Picture($"{who}_{Doing}_{name}");
            CloseUp(name, side, far, up, at);
        }

        void CloseUp(string name, float side, float far, float up, float at, float fov = 42f) => Look($"{who}_{Doing}_{name}_n", Me.Position, Me.Yaw() + side, far, up, at, fov);

        static void Look(string name, Vector3 feet, float yaw, float far, float up, float at, float fov = 42f) =>
            Picture(name, feet + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * far + Vector3.up * up, feet + Vector3.up * at, fov);

        /// <summary>Where the palms are, seen from the body: right, up, ahead.</summary>
        string Palms()
        {
            HumanRig rig = ((PlayerActor)Me).GetComponent<PlayerPresenter>().Rig;
            Quaternion back = Quaternion.Euler(0f, -Me.Yaw(), 0f);
            return $"right palm {back * (rig.Palm(HumanRig.Right) - rig.HipsPosition):F2}, left palm {back * (rig.Palm(HumanRig.Left) - rig.HipsPosition):F2}, gesture {rig.Gesturing}, state {rig.State}";
        }

        /// <summary>How far the lowest point of the drawn skin is from the ground right below it.</summary>
        static string Sole(Transform body)
        {
            var mesh = new Mesh();
            Vector3 low = Vector3.up * 1e6f;
            foreach (SkinnedMeshRenderer s in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                s.BakeMesh(mesh, true);
                foreach (Vector3 v in mesh.vertices) { Vector3 w = s.transform.TransformPoint(v); if (w.y < low.y) low = w; }
            }
            Destroy(mesh);
            OneRay(low, out Vector3 ground, out _);
            return $"lowest point of the skin {(low.y - ground.y) * 1000f:0} mm above the ground";
        }

        /// <summary>The ground under a foot as one thin ray finds it, to compare with.</summary>
        static bool OneRay(Vector3 near, out Vector3 point, out Vector3 normal)
        {
            bool hit = Physics.Raycast(near + Vector3.up * 0.5f, Vector3.down, out RaycastHit h, 1f, 1, QueryTriggerInteraction.Ignore);
            point = hit ? h.point : near;
            normal = hit && h.normal.y > 0.6f ? h.normal : Vector3.up;
            return hit || HumanRig.IslandGround(near, out point, out normal);
        }

        IEnumerator For(float seconds) { for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null; }

        IEnumerator To(float x, float z, float yaw, float up = 0.03f, float rest = 0.8f)
        {
            yield return null;
            yield return null;
            GameInput.FakeJump = false;
            Me.Teleport(new Vector3(x, Island.Height(x, z) + up, z), yaw);
            Cam.Rig?.Snap();
            yield return Rest(rest);
        }

        IEnumerator Play()
        {
            while (!Player.Exists || !Game.Playing) yield return null;
            began = Time.time;
            Clock.Hour = 10.5f;
            Clock.Paused = true;
            Progress.Now.character = who;
            typeof(PlayerActor).GetMethod("Dress", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Invoke(Me, new object[] { who });
            if (Wants("stand"))
            {
                yield return To(X, Z, 40f, rest: 2.5f); Both("a");
                yield return For(0.7f); CloseUp("b", 100f, 2.6f, 1.2f, 0.95f);
                yield return To(X, Z, 220f, rest: 2.5f); Both("c");
            }
            if (Wants("walk"))
            {
                yield return To(X, Z, 40f);
                GameInput.FakeMove = new Vector2(0f, 0.38f);
                yield return For(1.8f); Both("a"); yield return For(0.27f); Both("b", 105f);
            }
            if (Wants("run") || Wants("stop"))
            {
                yield return To(X, Z, 40f);
                Doing = "run";
                GameInput.FakeMove = Vector2.up;
                yield return For(1.9f); Both("a"); yield return For(0.17f); Both("b", 105f); yield return For(0.2f); Both("c", 180f);
                Doing = "stop";
                GameInput.FakeMove = null;
                yield return For(0.13f); Both("a"); yield return For(0.17f); Both("b"); yield return For(0.3f); Both("c"); yield return For(1f); Both("d");
            }
            if (Wants("sprint") || Wants("jump"))
            {
                yield return To(X, Z, 40f);
                Doing = "sprint";
                GameInput.FakeMove = Vector2.up; GameInput.FakeSprint = true;
                yield return For(2.2f); Both("a"); yield return For(0.2f); Both("b", 100f);
                Doing = "jump";
                GameInput.FakeJump = true;
                yield return For(0.2f); Both("a"); yield return For(0.2f); Both("b"); GameInput.FakeJump = false; yield return For(0.2f); Both("c"); yield return For(0.2f); Both("d");
                GameInput.FakeSprint = false;
            }
            if (Wants("turn"))
            {
                yield return To(X, Z, 40f, rest: 1.5f);
                GameInput.FakeMove = Vector2.down; yield return For(0.2f); Both("a"); yield return For(0.2f); Both("b");
                GameInput.FakeMove = Vector2.right; yield return For(0.25f); Both("c"); yield return For(0.5f); Both("d");
            }
            if (Wants("glide") || Wants("bank"))
            {
                yield return To(X, Z, 40f, 60f, 0.4f);
                Doing = "glide";
                GameInput.FakeJump = true; yield return For(0.1f); GameInput.FakeJump = false; yield return For(0.1f);
                if (Me.State != MoveState.Glide) { GameInput.FakeJump = true; yield return For(0.2f); }
                GameInput.FakeMove = Vector2.up;
                Note($"glide: {Me.State}");
                yield return For(1.8f); Both("a", 160f, 3.2f, 1.6f); yield return For(0.23f); Both("b", 100f, 3.2f, 1.4f); yield return For(0.4f); Both("c", 180f, 3.0f, 2.0f);
                Doing = "bank";
                GameInput.FakeMove = new Vector2(1f, 0.3f);
                yield return For(0.7f); Both("a", 160f, 3.2f, 1.6f); yield return For(0.4f); Both("b", 160f, 3.2f, 1.6f);
                GameInput.FakeMove = new Vector2(-1f, 0.3f);
                yield return For(0.6f); Both("c", 160f, 3.2f, 1.6f);
                GameInput.FakeJump = false;
            }
            if (Wants("fall"))
            {
                yield return To(X, Z, 40f, 45f, 0.9f); Both("a", 150f, 3f); yield return For(0.5f); Both("b", 150f, 3f);
            }
            if (Wants("swim"))
            {
                yield return To(166f, 32f, 40f, 0f, 0.1f);
                Me.Teleport(new Vector3(166f, 20.2f, 32f), 40f);
                yield return For(2.5f); Both("a", 150f, 2.6f, 1.9f, 1.3f);
                GameInput.FakeMove = Vector2.up;
                yield return For(1.6f); Both("b", 150f, 2.6f, 2.1f, 1.3f); yield return For(0.5f); Both("c", 100f, 2.6f, 1.9f, 1.3f);
            }
            if (Wants("sit"))
            {
                yield return To(X, Z, 40f);
                var seat = new GameObject("seat").transform;
                seat.SetPositionAndRotation(Me.Position + Vector3.up * 0.46f, Quaternion.Euler(0f, 40f, 0f));
                Me.Attach(PlayerPose.SitBench, seat);
                for (int i = 0; i < 4; i++) { yield return For(0.6f); CloseUp("bench" + i, 35f, 2.2f, 1.2f, 0.75f); Note($"bench {i}: {Palms()}"); }
                CloseUp("bench_back", 150f, 2.6f, 1.35f, 0.95f);
                yield return null; yield return null;
                Me.Emote("wave"); yield return For(0.12f); CloseUp("lap_a", 35f, 2.2f, 1.2f, 0.75f); yield return For(0.12f); CloseUp("lap_b", 35f, 2.2f, 1.2f, 0.75f); yield return For(2.2f);
                Me.Attach(PlayerPose.LieDown, seat); seat.position = Me.Position + Vector3.up * 0.05f;
                for (int i = 0; i < 4; i++) { yield return i == 0 ? null : For(0.07f); CloseUp("down" + i, 150f, 2.6f, 1.35f, 0.75f); Note($"lying down {i}: {Palms()}"); }
                yield return For(1.8f); Both("lie", 60f, 2.0f, 1.9f, 0.3f);
                yield return null; yield return null;
                Me.Detach(); yield return For(0.5f);
                Me.Emote("sit"); yield return For(2.5f); Both("ground", 35f, 2.2f, 1.2f, 0.5f);
                yield return null; yield return null;
                Destroy(seat.gameObject);
            }
            if (Wants("swing"))
            {
                yield return To(X, Z, 40f);
                var seat = new GameObject("seat").transform;
                Vector3 beam = Me.Position + Vector3.up * 2.7f;
                float began = Time.time;
                int shot = 0;
                Transform r = new GameObject("r").transform, l = new GameObject("l").transform;
                r.SetParent(seat, false); l.SetParent(seat, false);
                r.localPosition = new Vector3(0.27f, 0.52f, 0.03f); l.localPosition = new Vector3(-0.27f, 0.52f, 0.03f);
                for (float t = 0f; t < 4.6f; t = Time.time - began)
                {
                    float a = Mathf.Min(t * 25f, 46f) * Mathf.Sin(t * 2.1f);
                    Quaternion q = Quaternion.Euler(0f, 40f, 0f) * Quaternion.Euler(-a, 0f, 0f);
                    seat.SetPositionAndRotation(beam + q * Vector3.down * 2.2f, q);
                    if (Me.State != MoveState.Attached) Me.Attach(PlayerPose.Swing, seat, r, l);
                    if (t > 2.2f + shot * 0.45f && shot < 5) Both("abcde"[shot++].ToString(), 120f, 3f);
                    yield return null;
                }
                Me.Detach();
                Destroy(seat.gameObject);
            }
            if (Wants("gestures"))
            {
                yield return To(6f, -262f, 180f, rest: 0.1f);
                Me.Teleport(new Vector3(6f, 1.40f, -262f), 180f);
                foreach (string g in new[] { "wave", "cheer", "stretch" })
                {
                    yield return Rest(1f);
                    Me.Emote(g);
                    float high = g == "cheer" ? 0.62f : g == "stretch" ? 1.5f : 0.7f; // when it stands on its toes
                    yield return For(high); CloseUp(g + "_1", 20f, 2.4f, 1.3f, 0.95f); CloseUp(g + "_boots", 40f, 1.0f, 0.22f, 0.12f); CloseUp(g + "_boots2", 95f, 1.0f, 0.20f, 0.12f); CloseUp(g + "_boots3", 160f, 1.0f, 0.25f, 0.12f);
                    yield return null; Note($"{g}: {Sole(Me.Root)}");
                    yield return For(0.4f); CloseUp(g + "_2", 20f, 2.4f, 1.3f, 0.95f);
                    yield return For(1.6f);
                }
            }
            if (Wants("pier"))
            {
                // along the boards at a run: how steady are hips and soles, with one ray under each foot and as it is
                HumanRig rig = ((PlayerActor)Me).GetComponent<PlayerPresenter>().Rig;
                GroundSampler own = rig.Ground;
                var jerks = new System.Collections.Generic.List<float>();
                foreach (string how in new[] { "one ray", "as it is" })
                    foreach (float gas in new[] { 0.45f, 1f })
                    {
                        yield return To(6f, -262f, 0f, rest: 0.1f);
                        Me.Teleport(new Vector3(6f, 1.40f, -262f), 0f);
                        Cam.Rig?.Snap();
                        rig.Ground = how == "one ray" ? OneRay : own;
                        yield return Rest(0.8f);
                        GameInput.FakeMove = new Vector2(0f, gas);
                        jerks.Clear();
                        float y = rig.HipsPosition.y, v = 0f, tilt = 0f, from = Me.Position.z;
                        for (float t = 0f; t < 4f; t += Time.deltaTime)
                        {
                            yield return null;
                            float now = rig.HipsPosition.y, speed = (now - y) / Time.deltaTime;
                            if (t > 0.6f) jerks.Add(Mathf.Abs(speed - v));
                            y = now; v = speed;
                            if (t > 3.4f && tilt == 0f) { CloseUp($"{(how == "as it is" ? "now" : "ray")}_{gas * 10f:0}", 80f, 1.3f, 0.35f, 0.25f); tilt = 1f; }
                        }
                        jerks.Sort();
                        Note($"pier, {how}, stick {gas}: {Me.Position.z - from:F1} m, change of the hips' speed per frame: half {jerks[jerks.Count / 2]:F3}, 95% {jerks[(int)(jerks.Count * 0.95f)]:F3}, most {jerks[jerks.Count - 1]:F3} m/s");
                    }
                rig.Ground = own;
            }
            if (Wants("people"))
            {
                foreach (Villager v in FindObjectsByType<Villager>(FindObjectsInactive.Exclude))
                {
                    if (v.Inside) { Note($"{v.Who} is inside"); continue; }
                    float yaw = v.transform.eulerAngles.y;
                    yield return null; yield return null;
                    Me.Teleport(v.Position + Quaternion.Euler(0f, yaw - 70f, 0f) * Vector3.forward * 2.4f + Vector3.up * 0.1f, yaw + 110f);
                    Cam.Rig?.Snap();
                    yield return Rest(1.1f);
                    string name = $"{who}_people_{v.Who}";
                    yaw = v.transform.eulerAngles.y;
                    Look(name + "_1", v.Position, yaw - 42f, 2.0f, 1.2f, 0.8f);
                    Look(name + "_2", v.Position, yaw - 52f, 1.25f, 1.15f, v.Who == Neighbour.Pip ? 0.80f : 0.95f, 36f);
                    yield return For(0.1f);
                    string flat = Sole(v.transform);
                    v.Rig.Gesture("stretch");
                    yield return For(1.5f);
                    Note($"{v.Who}: {flat}, on the toes: {Sole(v.transform)}");
                    yaw = v.transform.eulerAngles.y;
                    Look(name + "_3", v.Position, yaw + 25f, 2.3f, 1.2f, 0.85f);
                    Look(name + "_boots", v.Position, yaw + 60f, 1.0f, 0.22f, 0.12f);
                    Look(name + "_feet", v.Position, yaw - 35f, 1.7f, 0.75f, 0.0f); // of those who sit
                    Look(name + "_boots2", v.Position, yaw + 160f, 1.0f, 0.25f, 0.12f);
                }
                yield return null; yield return null;
            }
            if (Wants("pair"))
            {
                // the two as they stand in the menu, but dressed for the way
                yield return To(6f, -262f, 0f, rest: 0.1f);
                Me.Teleport(new Vector3(6f, 1.40f, -262f), 0f);
                yield return Rest(0.4f);
                Vector3 middle = new Vector3(6f, 1.40f, -258.6f);
                if (Physics.Raycast(middle + Vector3.up, Vector3.down, out RaycastHit deck, 3f, 1)) middle = deck.point;
                var bodies = new GameObject[2]; var rigs = new HumanRig[2]; var scarves = new ScarfCloth[2];
                for (int i = 0; i < 2; i++)
                {
                    bodies[i] = Bank.Spawn(i == 0 ? "explorer_f" : "explorer_m", middle + Vector3.right * (i == 0 ? -0.82f : 0.82f), Quaternion.Euler(0f, i == 0 ? 176f : 184f, 0f));
                    rigs[i] = new HumanRig { Seed = i == 0 ? 3f : 8f, Ground = OneRay };
                    if (rigs[i].Bind(bodies[i].transform)) scarves[i] = new ScarfCloth(bodies[i].transform, rigs[i], ScarfCloth.Colour(i == 1), Bank.Material("cloth_cream"), i == 1);
                }
                for (float t = 0f; t < 3.2f; t += Time.deltaTime)
                {
                    if (t >= 1.5f && t - Time.deltaTime < 1.5f) { rigs[0].Gesture("clap"); rigs[1].Gesture("cheer"); }
                    for (int i = 0; i < 2; i++) { rigs[i].Tick(Time.deltaTime); scarves[i]?.Tick(Time.deltaTime, rigs[i], middle.y + 0.01f); }
                    if (t >= 1.4f && t - Time.deltaTime < 1.4f) Look($"{who}_pair_a", middle, 180f, 3.4f, 1.4f, 0.9f);
                    if (t >= 2.1f && t - Time.deltaTime < 2.1f) Look($"{who}_pair_b", middle, 180f, 3.4f, 1.4f, 0.9f);
                    yield return null;
                }
                for (int i = 0; i < 2; i++) { scarves[i]?.Destroy(); Destroy(bodies[i]); }
            }
            if (Wants("eyes"))
            {
                // something to look at on every side, seen from close in front
                yield return To(X, Z, 40f, rest: 1.5f);
                float[] sides = { -60f, 45f, -25f, 70f, 0f };
                for (int i = 0; i < sides.Length; i++)
                {
                    Me.LookAt(Me.Position + Quaternion.Euler(0f, 40f + sides[i], 0f) * Vector3.forward * 4f + Vector3.up * (i % 2 == 0 ? 0.5f : 2.6f), 1.2f);
                    yield return For(0.08f); CloseUp("quick" + i, 8f, 1.15f, 1.35f, 1.27f, 34f);
                    yield return For(0.9f); CloseUp("there" + i, 8f, 1.15f, 1.35f, 1.27f, 34f);
                }
            }
            if (Wants("summit"))
            {
                WeatherDirector.Current?.StartRain(600f, 0.5f);
                yield return To(28f, 226f, 40f, rest: 4f);
                Note($"summit: wind {Wind.Strength:F2}, {Wind.At(Me.Position).magnitude:F2} here");
                Both("a", 130f); yield return For(0.35f); Both("b", 130f); yield return For(0.35f); Both("c", 130f);
                yield return To(28f, 226f, 160f, rest: 2f); Both("d"); yield return For(0.4f); Both("e");
                yield return To(28f, 226f, 280f, rest: 2f); Both("f"); yield return For(0.4f); Both("g");
                WeatherDirector.Current?.Clear(600f, 0.5f);
                yield return For(1f);
            }
            if (Wants("splash"))
            {
                // from the glider into the lake: the hands go from the bar to the stroke
                yield return To(150f, 20f, 40f, 0f, 0.1f);
                Me.Teleport(new Vector3(150f, 25f, 20f), 60f);
                yield return For(0.15f);
                GameInput.FakeJump = true; yield return For(0.1f); GameInput.FakeJump = false;
                GameInput.FakeMove = Vector2.up;
                for (float t = 0f; t < 9f && Me.State != MoveState.Swim; t += Time.deltaTime) yield return null;
                Note($"splash: {Me.State} at {Me.Position}");
                CloseUp("a", 60f, 2.6f, 1.6f, 1.2f); yield return For(0.07f); CloseUp("b", 60f, 2.6f, 1.6f, 1.2f); yield return For(0.1f); CloseUp("c", 60f, 2.6f, 1.6f, 1.2f); yield return For(0.25f); CloseUp("d", 60f, 2.6f, 1.6f, 1.2f);
                yield return null; yield return null;
            }
            if (Wants("storm"))
            {
                WeatherDirector.Current?.StartRain(600f, 0.5f);
                yield return To(X, Z, 150f, rest: 5f);
                Note($"storm: wind {Wind.Strength:F2}, {Wind.At(Me.Position).magnitude:F2} here");
                Both("a"); yield return For(0.4f); Both("b", 100f);
                yield return To(X, Z, 60f, rest: 2f); Both("c");
                yield return To(X, Z, 330f, rest: 2f); Both("d");
                GameInput.FakeMove = Vector2.up; yield return For(1.8f); Both("e"); yield return For(0.3f); Both("f", 100f);
                GameInput.FakeMove = null;
                WeatherDirector.Current?.Clear(600f, 0.5f);
                yield return For(1f);
            }
            GameInput.FakeMove = null;
            yield return For(0.2f);
            Note($"height of the feet: {Me.Position.y:F3}, wind {Wind.Strength:F2}");
            Note(Trouble.Length == 0 ? "everything worked" : "trouble: " + Trouble);
            Done = true;
        }
    }
}
