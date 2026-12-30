using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    /// <summary>Look through it: a narrow, slow view with a dark ring round it. Move and zoom to search the sea and the hills; hold
    /// something in the middle and the explorer says what it is. Child "tube" (pivot on the mount) turns along.</summary>
    [DefaultExecutionOrder(5000)] // the camera rig has to be done before the view is borrowed
    [DisallowMultipleComponent]
    public sealed class Telescope : Mount
    {
        /// <summary>True while somebody looks through it. A HUD that listens draws its own dark ring; otherwise one is drawn here.</summary>
        public static event Action<bool> Looking;

        [Tooltip("How far up, down and to the sides it turns, in degrees.")] public float up = 48f, down = 24f, sides = 180f;

        static readonly (string place, float high, string text, Landmark? wakes, string awake)[] s_Sights =
        {
            ("lighthouse", 13f, "The lighthouse. Dark, for now.", Landmark.Lighthouse, "The lighthouse, wide awake."),
            ("windmill", 9f, "The old windmill. It isn't turning.", Landmark.Windmill, "Round and round it goes."),
            ("summit", 3f, "A big bell, up in the snow.", Landmark.SummitBell, "The summit bell."),
            ("giant_tree", 22f, "One tree is much, much bigger than the others.", Landmark.GiantTree, "The Heart Tree."),
            ("islet", 2f, "A very small island. A few palms, one chest.", null, null), ("stones", 2f, "Five stones in a ring.", Landmark.Stones, "The singing stones."),
            ("viewpoint", 2f, "Cliffs, and then nothing at all.", null, null), ("cherry", 6f, "A whole hill of pink.", null, null), ("ruins", 4f, "Old walls, and nobody home.", null, null),
            ("waterfall", 5f, "A dry step in the rocks. It wants a river.", Landmark.Sluice, "Where the river falls."),
            ("plaza", 5f, "Stillwater. Coloured roofs and a line of washing.", null, null),
        };

        Part tube;
        Vector3 pivot;
        Camera cam;
        Vector3 keepAt;
        Quaternion keepTurn;
        float keepFov, yaw, pitch, goYaw, goPitch, fov, goFov, held, reach = 0.7f, stage;
        int sight = -1, said = -1;
        bool looking, borrowed, switching;
        GameObject ring;
        Action open, close;
        Action<ScriptableRenderContext, List<Camera>> after;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => Looking = null;

        public override string Prompt => "Look through";
        public override float Range => 1.7f;
        // Not while a villager has an eye on it.
        public override bool Available => base.Available && !VillagerSystem.Taken(transform.position - Flat(transform.forward) * 0.72f, 0.7f);
        public override Vector3 Focus => transform.TransformPoint(pivot) + Vector3.up * 0.2f;

        void Start()
        {
            Transform t = null;
            foreach (var n in new[] { "tube", "scope", "barrel", "telescope_tube" }) if ((t = Named(this, n, false)) != null && t != transform) break; else t = null;
            tube = new Part(transform, t);
            Airy(t);
            bool any = Measure(t != null ? t : transform, transform, out Bounds box);
            pivot = t != null ? transform.InverseTransformPoint(t.position) : any ? new Vector3(box.center.x, box.max.y - 0.12f, box.center.z) : Vector3.up * 1.35f;
            if (any) reach = Mathf.Clamp(box.max.z - pivot.z, 0.2f, 1.6f) + 0.25f;
            // The legs are thin and far apart: without this one could stand between them.
            Point("fence", transform).gameObject.AddComponent<MeshCollider>().sharedMesh = ThingShapes.Fence(0.4f, 1f);
        }

        public override void Interact(IPlayer player)
        {
            Vector3 eye = transform.TransformPoint(pivot), at = eye - transform.forward * 0.72f;
            if (!Stand(new Vector3(at.x, player.Position.y + 0.2f, at.z), out Vector3 feet, transform)) feet = new Vector3(at.x, player.Position.y, at.z);
            yaw = pitch = 0f;
            Aim(eye, out goYaw, out goPitch);
            fov = 34f;
            goFov = 15f;
            stage = 0f;
            sight = said = -1;
            switching = false;
            TakeHold(player, PlayerPose.Stand, transform, feet, Quaternion.LookRotation(Flat(transform.forward), Vector3.up));
        }

        protected override void Ride(float dt)
        {
            if (!looking)
            {
                stage += dt;
                if (WantsOff) { Done(); return; }
                if (stage > 0.45f && !switching) { switching = true; Blink(open ??= Open); }
                return;
            }
            if (WantsOff && !switching) { switching = true; Blink(close ??= Done); return; }

            // Heavy brass: it follows the hand a little late and stops softly.
            Vector2 look = GameInput.LookValue;
            float feel = Settings.LookSpeed * fov / 50f * (GameInput.Gamepad ? 95f * dt : 2.1f);
            goYaw = Mathf.Clamp(goYaw + look.x * feel + Rider.RawInput.x * fov * 0.55f * dt, -sides, sides);
            goPitch = Mathf.Clamp(goPitch + look.y * feel * (Settings.InvertY ? -1f : 1f), -down, up);
            float zoom = GameInput.Wheel(9f) * 0.12f;
            goFov = Mathf.Clamp(goFov * (1f - zoom - Rider.RawInput.y * dt * 0.9f), 5f, 26f);
            float k = 1f - Mathf.Exp(-dt * 6f);
            yaw += (goYaw - yaw) * k;
            pitch += (goPitch - pitch) * k;
            fov += (goFov - fov) * (1f - Mathf.Exp(-dt * 4f));
            tube.Turn(Quaternion.Euler(-pitch, yaw, 0f));
            if (Since > 1f && Since < 6f) Tell("[Forward] see closer", transform.TransformPoint(pivot) + View() * 4f); else Quiet();
            Name(dt);
        }

        // Whoever put it here had something in mind: it swings to the nearest sight by itself, and from there it is up to the player.
        void Aim(Vector3 eye, out float side, out float high)
        {
            side = high = 0f;
            float best = 75f;
            foreach (var s in s_Sights)
            {
                if (!Island.HasPlace(s.place)) continue;
                Vector3 to = Island.Place(s.place) + Vector3.up * s.high - eye;
                if (to.sqrMagnitude < 2500f || Hidden(eye, to)) continue;
                to = Quaternion.Inverse(transform.rotation) * to;
                float y = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, p = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                if (Mathf.Abs(y) >= best || p > up || p < -down) continue;
                best = Mathf.Abs(y);
                side = Mathf.Clamp(y, -sides, sides);
                high = p;
            }
        }

        // A mountain stands in between.
        static bool Hidden(Vector3 eye, Vector3 to) => Physics.Raycast(eye + to.normalized * 2f, to.normalized, to.magnitude * 0.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        Vector3 View() => transform.rotation * (Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward);

        // A short blink hides the jump from one eye to the other.
        static void Blink(Action then)
        {
            var hud = Hud.Screen;
            if (hud == null) { then(); return; }
            hud.Fade(1f, 0.16f, () => { then(); hud.Fade(0f, 0.3f); });
        }

        void Open()
        {
            switching = false;
            var rig = Cam.Rig;
            cam = rig != null ? rig.Camera : null;
            if (Rider == null || SteppingOff || cam == null) return; // changed their mind during the blink
            looking = true;
            Hand.Swallow();
            Leap.Swallow();
            RenderPipelineManager.endContextRendering += after ??= (_, drawn) => { if (drawn.Contains(cam)) GiveBack(); }; // other cameras draw as well, and before this one
            if (Looking != null) Looking.Invoke(true); else Ring(true);
            Sfx.Play("page_turn", transform.position, 0.3f, 0.8f, 10f);
        }

        void Done()
        {
            switching = false;
            Close();
            if (Rider == null) return;
            Vector3 p = Rider.Position;
            StepOff(Stand(p, out Vector3 feet, transform) ? feet : p, Yaw(Rider.Forward), 0.2f, 0f);
        }

        void Close()
        {
            if (!looking) return;
            looking = false;
            GiveBack();
            if (after != null) RenderPipelineManager.endContextRendering -= after;
            Ring(false);
            Looking?.Invoke(false);
        }

        protected override void Left() => Close();

        void LateUpdate()
        {
            if (looking && ring != null && ring.activeSelf != Game.Playing) ring.SetActive(Game.Playing); // photos and menus use the camera without it
            if (!looking || cam == null || !Game.Playing) return;
            var t = cam.transform;
            if (!borrowed)
            {
                t.GetPositionAndRotation(out keepAt, out keepTurn);
                keepFov = cam.fieldOfView;
                borrowed = true;
            }
            Vector3 view = View();
            float s = Time.time, shake = fov * 0.006f; // a steady hand is never quite steady
            Quaternion turn = Quaternion.LookRotation(view, Vector3.up) * Quaternion.Euler((Mathf.PerlinNoise(s * 0.7f, 1f) - 0.5f) * shake, (Mathf.PerlinNoise(2f, s * 0.6f) - 0.5f) * shake, 0f);
            t.SetPositionAndRotation(transform.TransformPoint(pivot) + view * reach, turn);
            cam.fieldOfView = fov;
            s_Last = this;
            t.GetPositionAndRotation(out sawAt, out sawTurn);
            sawIn = Time.frameCount;
        }

        static Telescope s_Last;
        Vector3 sawAt;
        Quaternion sawTurn;
        int sawIn;

        /// <summary>What the last picture showed, if it was seen through a telescope. For tools that come after the camera has been given back.</summary>
        public static bool Saw(out Vector3 at, out Quaternion turn, out float wide)
        {
            Telescope s = s_Last;
            bool lent = s != null && s.looking && !s.borrowed && s.cam != null && Time.frameCount - s.sawIn <= 1 && s.cam.transform.position == s.keepAt;
            at = lent ? s.sawAt : default;
            turn = lent ? s.sawTurn : Quaternion.identity;
            wide = lent ? s.fov : 0f;
            return lent;
        }

        // The rig gets its camera back as it was, right after the picture is drawn.
        void GiveBack()
        {
            if (!borrowed) return;
            borrowed = false;
            if (cam == null) return;
            cam.transform.SetPositionAndRotation(keepAt, keepTurn);
            cam.fieldOfView = keepFov;
        }

        protected override void Live(float dt) => GiveBack(); // in case nothing was drawn

        void Ring(bool on)
        {
            if (on && ring == null)
            {
                var m = ThingShapes.Card(ThingShapes.CardKind.Eyepiece);
                if (m == null) return;
                ring = ThingShapes.Draw("Eyepiece", ThingShapes.Cards(1, 0f), m, cam.transform, false);
                ring.transform.localPosition = Vector3.forward * 1.5f;
            }
            if (ring != null) ring.SetActive(on);
        }

        void Name(float dt)
        {
            Vector3 eye = transform.TransformPoint(pivot), view = View();
            int best = -1;
            float bestAt = Mathf.Cos(Mathf.Max(1.4f, fov * 0.16f) * Mathf.Deg2Rad);
            for (int i = 0; i < s_Sights.Length; i++)
            {
                if (!Island.HasPlace(s_Sights[i].place)) continue;
                Vector3 to = Island.Place(s_Sights[i].place) + Vector3.up * s_Sights[i].high - eye;
                if (to.sqrMagnitude < 900f) continue;
                float d = Vector3.Dot(to.normalized, view);
                if (d > bestAt && !Hidden(eye, to)) { bestAt = d; best = i; }
            }
            if (best != sight) { sight = best; held = 0f; }
            held += dt;
            if (best < 0 || best == said || held < 0.9f) return;
            said = best;
            var s = s_Sights[best];
            Hud.Screen?.Caption(s.wakes.HasValue && Progress.IsAwake(s.wakes.Value) ? s.awake : s.text, 4f);
        }

        protected override void OnDisable()
        {
            Close();
            base.OnDisable();
        }

        void OnDestroy() { if (ring != null) Destroy(ring); }
        protected override void Greet() { }
    }
}
