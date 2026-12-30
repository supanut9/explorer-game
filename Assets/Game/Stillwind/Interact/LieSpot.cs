using UnityEngine;

namespace Stillwind
{
    /// <summary>Hammocks and soft patches of grass. Lie down, look up, and stay as long as you like. The hammock rocks with the
    /// person in it. +Z is where the feet point, unless the hammock's long side says otherwise.</summary>
    [DisallowMultipleComponent]
    public sealed class LieSpot : Mount
    {
        [Tooltip("Where the back lies, in the axes of the model. Zero: worked out from the model.")] public Vector3 place;

        Part cloth;
        Sway rock;
        Breeze wind;
        Vector3 axis, lie, cameFrom;
        Quaternion facing;
        bool hammock, tent, below;
        float stars, dream, creak;

        public override string Prompt => hammock ? "Lie in the hammock" : "Lie down";
        public override float Range => hammock ? 1.7f : 1.5f;
        public override Vector3 Focus => tent ? transform.TransformPoint(new Vector3(0f, 0.7f, 1.1f)) : transform.TransformPoint(lie) + Vector3.up * (hammock ? 0.3f : 0.45f);

        void Start()
        {
            hammock = Called("hammock");
            axis = Vector3.forward;
            facing = Quaternion.identity;
            lie = place;
            tent = Called("tent");
            if (tent && place == Vector3.zero) lie = new Vector3(0.4f, 0.11f, -0.15f); // on the bed roll, head on the pillow
            if (!hammock) return;
            foreach (var part in new[] { "sling", "cloth", "net", "bed", "hammock_cloth", "swing" })
            {
                var t = Named(this, part, false);
                if (t == null) continue;
                cloth = new Part(transform, t);
                break;
            }
            if (!cloth.Exists) cloth = new Part(transform, Sling());
            Airy(cloth.T);
            if (!Measure(cloth.Exists ? cloth.T : transform, transform, out Bounds box)) return;
            if (box.size.x > box.size.z) { axis = Vector3.right; facing = Quaternion.Euler(0f, -90f, 0f); } // the pillow is on the +X side
            if (place == Vector3.zero) lie = new Vector3(box.center.x, cloth.Exists ? box.min.y + 0.035f : 0.6f, box.center.z) - facing * Vector3.forward * 0.13f; // hips a little toward the pillow
        }

        // The model came in one piece. What hangs between the two iron rings is cut free, posts and stones stay where they are.
        Transform Sling()
        {
            var f = GetComponentInChildren<MeshFilter>();
            if (f == null) return null;
            Matrix4x4 to = transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            return ThingShapes.Split(f, "sling", f.transform.InverseTransformPoint(transform.TransformPoint(new Vector3(0f, 1.3f, 0f))),
                v => { Vector3 p = to.MultiplyPoint3x4(v); return Mathf.Abs(p.x) < 1.545f && p.y > 0.35f; });
        }

        public override void Interact(IPlayer player)
        {
            cameFrom = player.Position;
            Transform on = cloth.Exists ? cloth.T : transform;
            Vector3 at = transform.TransformPoint(lie);
            if (tent) at.y += Draped.Rise(transform, at);
            else if (!hammock) Stand(at, out at, transform, 0.6f, 1f);
            TakeHold(player, PlayerPose.LieDown, on, at, transform.rotation * facing);
            stars = 0f;
            dream = 5f;
            if (hammock) { rock.V += 0.9f; Sfx.Play("rope_creak", at, 0.7f, Vary(), 20f); }
            else if (tent) Sfx.Play("jump_cloth", at, 0.5f, 0.85f, 14f);
            else { Sfx.Play("leaves_shake", at, 0.25f, 1.2f, 14f); Fx.Play(FxKind.Grass, at, Vector3.up, 0.6f); Fx.Trample(at, 0.9f, 1f); }
            Frame(4.2f, 0.7f, 60f);
        }

        protected override void Ride(float dt)
        {
            if (WantsOff || Rider.RawInput.sqrMagnitude > 0.5f && Since > 1f && !hammock) { GetUp(); return; }
            // Shifting your weight rocks the hammock.
            if (hammock) rock.V += Mathf.Clamp(Vector3.Dot(Flat(Rider.MoveInput), transform.TransformDirection(Vector3.Cross(Vector3.up, axis))), -1f, 1f) * 1.7f * dt;
            else if (Settled && !tent) Fx.Trample(Anchor.position, 0.8f, 0.6f);

            Vector3 up = Rider.Position + Vector3.up * 30f + Anchor.forward * 14f;
            Rider.LookAt(up, 0.4f);
            if (Clock.IsNight && !Clock.Borrowed && Weather.Clouds < 0.75f && Weather.Rain < 0.1f)
            {
                stars += dt;
                if (stars > 3.5f) Progress.Discover("stargazing");
            }
            dream -= dt;
            if (dream > 0f || !Game.Playing) return; // behind the camera nobody would read it
            dream = 1e6f;
            Hud.Screen?.Caption(tent ? Weather.Rain > 0.1f ? "Rain on canvas. The best kind." : "It smells of last summer in here." : Weather.Rain > 0.1f ? "Rain on the face. It tickles." : Weather.Aurora > 0.3f ? "The sky is moving." : Clock.IsNight ? "So many of them." :
                Clock.Golden > 0.4f ? "The clouds have caught fire, very politely." : "That cloud looks like a whale. No, wait.", 4f);
        }

        void GetUp()
        {
            Vector3 way = Flat(Rider.MoveInput);
            float yaw = way.sqrMagnitude > 0.1f ? Yaw(way) : Yaw(Flat(cameFrom - transform.TransformPoint(lie)));
            Vector3 from = transform.TransformPoint(lie);
            from.y = cameFrom.y;
            if (tent)
            {
                Vector3 door = transform.TransformPoint(new Vector3(0f, 0.2f, 1.75f)); // out of the front, not through the cloth
                StepOff(Stand(door, out Vector3 out_, transform) ? out_ : cameFrom, Yaw(transform.forward), 0.8f, 0f);
            }
            else if (!hammock) StepOff(Stand(from, out Vector3 here, transform) ? here : from, Yaw(Anchor.forward), 0.5f, 0.05f);
            else if (WayOut(from, yaw, 0.95f, out Vector3 feet)) StepOff(feet, yaw, 0.55f, 0.2f);
            else StepOff(cameFrom, yaw, 0.55f, 0.2f);
            if (hammock) rock.V -= 0.8f;
        }

        protected override void Live(float dt)
        {
            if (!cloth.Exists) return;
            wind.Step(transform.position, dt);
            float across = Vector3.Dot(Wind.Direction, transform.TransformDirection(Vector3.Cross(Vector3.up, axis)));
            rock.Step(dt, 6.2f, Ridden ? 0.16f : 0.4f, across * wind.Now * 0.5f * (0.4f + Mathf.PerlinNoise(Time.time * 0.4f, 3f)));
            rock.X = Mathf.Clamp(rock.X, -0.75f, 0.75f);
            cloth.Turn(Quaternion.AngleAxis(rock.X * Mathf.Rad2Deg, axis));
            creak -= dt;
            if (rock.V > 0f != below)
            {
                below = !below;
                if (Mathf.Abs(rock.X) > 0.14f && creak <= 0f) { creak = 0.6f; Sfx.Play("rope_creak", transform.position + Vector3.up, Mathf.Clamp01(Mathf.Abs(rock.X) * 1.2f), Vary(), 18f); }
            }
        }

        protected override void Greet() { if (hammock) rock.V += 0.35f; }
        public override void Bump(Vector3 point, Vector3 velocity) { if (hammock) rock.V += Mathf.Clamp(velocity.magnitude * 0.12f, 0f, 1.2f); }
        protected internal override void StartOver() { base.StartOver(); rock = default; cloth.Turn(Quaternion.identity); }
    }
}
