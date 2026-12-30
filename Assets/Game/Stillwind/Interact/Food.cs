using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stillwind
{
    /// <summary>An apple, a loaf or a coconut: a small physics object that rolls, floats, can be carried, eaten, thrown,
    /// or offered to an animal. The wildlife system only needs Food.InHand and Food.Consume().</summary>
    public sealed class Food : HandItem
    {
        public enum Kind { Apple, Bread, Coconut }

        /// <summary>True while the player holds something an animal would like.</summary>
        public static bool InHand => Current is Food f && f.bites == 0 && f.kind != Kind.Coconut;
        /// <summary>What it is, when InHand is true.</summary>
        public static Kind Offered => Current is Food f ? f.kind : Kind.Apple;
        /// <summary>An animal takes it out of the hand. False when there was nothing to take.</summary>
        public static bool Consume()
        {
            if (!InHand) return false;
            var f = (Food)Current;
            Fx.Play(FxKind.Sparkle, f.transform.position, Vector3.up, 0.4f);
            Sfx.Play(s_Bite ??= ThingShapes.Sound("eat", "bite", "crunch", "foot_snow"), f.transform.position, 0.6f, 1.5f, 18f);
            f.Vanish();
            return true;
        }

        const int Most = 24;
        const float Forget = 120f;

        static readonly List<Food> s_Out = new List<Food>(Most);
        static readonly Stack<Food>[] s_Spare = { new Stack<Food>(), new Stack<Food>(), new Stack<Food>() };
        static string s_Bite;

        Rigidbody body;
        SphereCollider ball;
        Kind kind;
        float radius, age, chew, splash;
        int bites;
        bool wet, announced;
        /// <summary>What one says after the last bite, when this one is special.</summary>
        internal string Taste;

        public Kind What => kind;
        public override string Prompt => kind switch { Kind.Apple => "Pick up the apple", Kind.Bread => "Pick up the bread", _ => "Pick up the coconut" };
        protected override bool Packs => bites == 0 && kind != Kind.Coconut;
        public override string HeldPrompt => kind switch { Kind.Apple => "Eat the apple", Kind.Bread => "Eat the bread", _ => "Drink the coconut" };
        public override Vector3 Focus => transform.position + Vector3.up * 0.25f;
        protected internal override float WakeRadius => 60f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clean() { s_Out.Clear(); foreach (var s in s_Spare) s.Clear(); s_Bite = null; }

        /// <summary>Puts one into the world. Old ones the player has forgotten are used again.</summary>
        public static Food Make(Kind kind, Vector3 at, Vector3 velocity = default)
        {
            if (s_Out.Count >= Most) for (int i = 0; i < s_Out.Count; i++) if (s_Out[i] == null || !s_Out[i].Carried) { if (s_Out[i] != null) s_Out[i].Vanish(); else s_Out.RemoveAt(i); break; }
            Food f = null;
            var spare = s_Spare[(int)kind];
            while (f == null && spare.Count > 0) f = spare.Pop();
            if (f == null) f = Build(kind);
            f.transform.SetPositionAndRotation(at, UnityEngine.Random.rotationUniform);
            f.transform.localScale = Vector3.one;
            f.age = 0f;
            f.bites = 0;
            f.wet = f.announced = false;
            f.Taste = null;
            f.gameObject.SetActive(true);
            f.Free(velocity);
            s_Out.Add(f);
            return f;
        }

        /// <summary>A brown loaf with three cuts across its back.</summary>
        static GameObject Loaf(Transform parent)
        {
            var g = new GameObject("loaf");
            g.transform.SetParent(parent, false);
            Matrix4x4 lying = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(1f, 0.82f, 1f)) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, 90f));
            var crust = PlayMesh.Get("Loaf", m =>
            {
                m.Where = lying;
                m.Lathe(16, new Vector2(0f, -0.135f), new Vector2(0.030f, -0.129f), new Vector2(0.052f, -0.104f), new Vector2(0.063f, -0.055f), new Vector2(0.066f, 0f), new Vector2(0.063f, 0.055f), new Vector2(0.052f, 0.104f), new Vector2(0.030f, 0.129f), new Vector2(0f, 0.135f));
            });
            var cuts = PlayMesh.Get("Loaf cuts", m =>
            {
                for (int i = -1; i <= 1; i++)
                {
                    m.Where = Matrix4x4.TRS(new Vector3(i * 0.062f, 0.047f - 0.004f * i * i, 0f), Quaternion.Euler(0f, 32f, 0f), new Vector3(0.013f, 0.011f, 0.040f));
                    m.Lathe(10, new Vector2(0f, -1f), new Vector2(0.7f, -0.7f), new Vector2(1f, 0f), new Vector2(0.7f, 0.7f), new Vector2(0f, 1f));
                }
            });
            ThingShapes.Draw("crust", crust, ThingShapes.Paint("crust"), g.transform);
            ThingShapes.Draw("cuts", cuts, ThingShapes.Paint("crumb"), g.transform, false);
            return g;
        }

        static Food Build(Kind kind)
        {
            var g = new GameObject(kind.ToString().ToLowerInvariant());
            g.SetActive(false);
            var model = kind switch
            {
                Kind.Apple => ThingShapes.Spawn("apple", g.transform, "fruit_red", Vector3.one * 0.12f),
                Kind.Bread => Loaf(g.transform),
                _ => ThingShapes.Spawn("coconut", g.transform, "wood_dark", Vector3.one * 0.19f),
            };
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            var f = g.AddComponent<Food>();
            f.kind = kind;
            f.radius = 0.06f;
            if (Measure(model.transform, g.transform, out Bounds b))
            {
                model.transform.localPosition -= b.center;
                f.radius = Mathf.Clamp((b.extents.x + b.extents.y + b.extents.z) / 3f, 0.045f, 0.16f);
            }
            f.ball = g.AddComponent<SphereCollider>();
            f.ball.radius = f.radius;
            f.body = g.AddComponent<Rigidbody>();
            f.body.mass = kind == Kind.Coconut ? 0.6f : 0.2f;
            f.body.linearDamping = 0.08f;
            f.body.angularDamping = kind == Kind.Bread ? 4f : 0.9f;
            return f;
        }

        void Free(Vector3 velocity)
        {
            body.isKinematic = false;
            body.detectCollisions = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.linearVelocity = velocity;
            body.angularVelocity = UnityEngine.Random.insideUnitSphere * 6f;
        }

        protected override void Taken()
        {
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.interpolation = RigidbodyInterpolation.None; // it follows the hand now, not the physics
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
            body.detectCollisions = false;
            age = 0f;
            wet = false;
        }

        protected override Vector3 Toss(Vector3 aim, float charge) => aim * Mathf.Lerp(4f, 13f, charge) + Vector3.up * 1.2f;
        protected override void Thrown(Vector3 from, Vector3 velocity) { age = 0f; Free(velocity); }
        protected override void Dropped(Vector3 at) { transform.position = at; age = 0f; Free(Vector3.up * 0.6f); }

        protected override void Act(IPlayer player)
        {
            if (bites > 0) return;
            bites = 1;
            chew = 0.3f;
        }

        protected override void Tick(float dt)
        {
            if (bites > 0) { Chew(dt); return; }
            if (Carried) return;
            age += dt;
            if (age > Forget && Player.Exists && (Player.Current.Position - transform.position).sqrMagnitude > 100f) { Vanish(); return; }
            Float(dt);
        }

        protected internal override void FellAsleep() { if (!Carried) Vanish(); }
        protected internal override void StartOver() => Vanish();

        void Chew(float dt)
        {
            if (!Carried) { bites = 0; transform.localScale = Vector3.one; return; }
            var p = Player.Current;
            if (p.Head != null)
            {
                // The bite happens at the mouth, a hand below the eyes. In between the hand sinks a little.
                float away = Mathf.Sin(Mathf.Clamp01(chew / 0.42f) * Mathf.PI);
                p.Reach(p.Head.position + p.Forward * (0.185f + Mathf.Min(radius, 0.1f) + 0.05f * away) + Vector3.Cross(Vector3.up, p.Forward) * 0.03f + Vector3.down * (0.17f + 0.05f * away));
            }
            if ((chew -= dt) > 0f) return;
            chew = 0.42f;
            Vector3 at = transform.position;
            Sfx.Play(s_Bite ??= ThingShapes.Sound("eat", "bite", "crunch", "foot_snow"), at, 0.55f, 1.55f * Vary(), 14f);
            Fx.Play(FxKind.Dust, at, p.Forward, 0.25f, kind == Kind.Apple ? new Color(1f, 0.95f, 0.75f) : new Color(0.9f, 0.75f, 0.5f));
            transform.localScale = Vector3.one * (1f - bites * 0.17f);
            if (++bites <= 3) return;
            Hud.Screen?.Caption(Taste ?? kind switch { Kind.Apple => "Sweet, with a bit of rain in it.", Kind.Bread => "Still warm.", _ => "Tastes like a holiday." }, 2.5f);
            Vanish();
        }

        void Float(float dt)
        {
            Vector3 p = body.position;
            float deep = WaterSurface.TryGet(p, out float level, out _) ? level - p.y + radius : 0f;
            if (deep <= 0f) { wet = false; return; }
            if (body.IsSleeping()) body.WakeUp();
            Vector3 v = body.linearVelocity;
            if (!wet)
            {
                wet = true;
                float hit = Mathf.Clamp01(v.magnitude / 8f);
                Vector3 top = new Vector3(p.x, level, p.z);
                if (Time.time > splash) { splash = Time.time + 0.4f; Sfx.Play("splash_small", top, 0.2f + 0.5f * hit, Vary(0.1f), 30f); }
                Fx.Play(FxKind.Splash, top, Vector3.up, 0.25f + 0.5f * hit);
                Fx.Ripple(top, 0.5f, 0.4f + 0.5f * hit);
            }
            float lift = Mathf.Clamp01(deep / (radius * 2f)); // it weighs about half of the water it pushes aside
            v += Vector3.up * (9.81f * 2f * lift * dt);
            v *= Mathf.Exp(-dt * (2.6f * lift));
            v += Wind.Direction * (Wind.Strength * 0.12f * dt);
            body.linearVelocity = v;
            if (announced || kind == Kind.Coconut || age < 0.4f) return;
            announced = true;
            FishFood.Tell(new Vector3(p.x, level, p.z));
        }

        void OnCollisionEnter(Collision c)
        {
            float speed = c.relativeVelocity.magnitude;
            if (Carried || speed < 0.8f || c.contactCount == 0) return;
            Vector3 at = c.GetContact(0).point;
            Sfx.Play("fruit_drop", at, Mathf.Clamp01(speed * 0.13f), (kind == Kind.Coconut ? 0.75f : 1f) * Vary(0.1f), 24f);
            if (speed > 2.5f) Knock(c.collider, at, -c.relativeVelocity * 0.6f);
            if (speed > 4f) Fx.Play(FxKind.Grass, at, Vector3.up, 0.4f);
        }

        void Vanish()
        {
            Empty();
            s_Out.Remove(this);
            if (!gameObject.activeSelf) return;
            bites = 0;
            gameObject.SetActive(false);
            s_Spare[(int)kind].Push(this);
        }
    }
}
