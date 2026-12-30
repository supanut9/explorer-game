using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind
{
    sealed class Portrait : Pastime
    {
        const int Size = 512;
        const float CanvasHeight = 1.02f, CanvasForwardOffset = 0.018f;
        readonly Transform easel;
        PaintBrush brush;
        Vector3 stroke;
        Material paint;
        RenderTexture picture;
        GameObject canvas;
        bool posing, tut;
        float still, dry, patience;

        public Portrait(Villager v) : base(v)
        {
            var prop = GameObject.Find("Camp/easel");
            if (prop != null) easel = prop.transform;
        }

        public override bool Busy => posing;
        public override bool Pause => posing;
        public override bool Occupied => posing;
        public override string Offer => v.At(Activity.Paint) && easel != null && dry <= 0f ? VillagerBook.Pose : null;

        public override void Accept(IPlayer player)
        {
            posing = true;
            still = 0f; tut = false; patience = 30f;
            v.Speech.Say(VillagerBook.Wait);
            player.LookAt(v.Focus, 4f);
        }

        public override void Tick(float dt, IPlayer player, ref Stop plan, ref float pace)
        {
            dry -= dt;
            if (v.At(Activity.Paint) && easel != null)
            {
                float t = Time.time * (posing ? 5f : 2.4f);
                stroke = easel.TransformPoint(0.15f * Mathf.Sin(t), CanvasHeight + 0.12f * Mathf.Cos(t * 1.8f), 0.03f);
                v.Rig.Reach(HumanRig.Right, PaintBrush.Palm(stroke, easel.forward), posing ? 1f : 0.9f);
                v.Rig.LookAt(stroke);
            }
            if (!posing) return;
            if (player == null || v.Distance > 6f || easel == null)
            { posing = false; return; }
            if ((patience -= dt) <= 0f)
            {
                posing = false; dry = 8f;
                v.Speech.Say(VillagerBook.Blurred, "shrug");
                return;
            }
            if (player.Noise > 0.035f || player.Velocity.sqrMagnitude > 0.012f)
            {
                if (!tut) { v.Speech.Say(VillagerBook.Tut); v.Rig.Gesture("shake"); }
                still = 0f; tut = true;
                return;
            }
            still += dt;
            if (still < 4f) return;
            posing = false;
            if (!Capture(player)) return;
            Progress.Set("portrait");
            dry = 22f;
            v.Speech.Say(tut ? VillagerBook.BetterNose : VillagerBook.Finished);
        }

        public override void AfterPose()
        {
            bool on = v.At(Activity.Paint) && easel != null && v.Rig.Bound;
            v.Rig.Pinch(HumanRig.Right, on);
            if (on) brush ??= new PaintBrush(v.transform);
            brush?.Hold(on, v.Rig.Bound ? v.Rig.Palm(HumanRig.Right) : v.Position, stroke, PaintBrush.Coral, Time.deltaTime);
        }

        bool Capture(IPlayer player)
        {
            if (paint == null)
            {
                var shader = Bank.Shader("Stillwind/People/Portrait");
                if (shader == null || !shader.isSupported) return false;
                paint = new Material(shader);
                picture = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGB32) {
                    name = "Ines's portrait", wrapMode = TextureWrapMode.Clamp
                };
                paint.mainTexture = picture;
                Mount();
            }
            var raw = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32);
            var go = new GameObject("Portrait sitting");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            var previous = RenderTexture.active;
            try
            {
                Vector3 head = player.Head != null ? player.Head.position : player.Position + Vector3.up * 1.4f;
                Vector3 centre = Vector3.Lerp(player.Position, head, 0.72f);
                Vector3 from = v.Position + Vector3.up * 1.1f;
                Vector3 side = from - centre; side.y = 0f;
                if (side.sqrMagnitude < 0.01f) side = player.Forward;
                Vector3 eye = centre + side.normalized * Mathf.Clamp(side.magnitude - 0.32f, 0.85f, 3f);
                eye.y = centre.y + 0.14f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre - eye));
                cam.nearClipPlane = 0.12f; cam.farClipPlane = 180f;
                cam.aspect = 1f;
                cam.fieldOfView = 2f * Mathf.Atan2(0.84f, (centre - eye).magnitude) * Mathf.Rad2Deg;
                cam.allowHDR = false; cam.allowMSAA = false;
                cam.clearFlags = CameraClearFlags.Skybox;
                var request = new RenderPipeline.StandardRequest { destination = raw };
                if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
                else { cam.targetTexture = raw; cam.Render(); }
                Graphics.Blit(raw, picture, paint, 0);
                canvas.SetActive(true);
                return true;
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(raw);
                Object.Destroy(go);
            }
        }

        void Mount()
        {
            var face = Bank.Child(easel, "canvas");
            canvas = GameObject.CreatePrimitive(PrimitiveType.Quad);
            canvas.name = "Portrait on canvas";
            canvas.SetActive(false);
            Object.Destroy(canvas.GetComponent<Collider>());
            var t = canvas.transform;
            t.SetParent(face != null ? face : easel, false);
            t.localPosition = face != null ? Vector3.forward * 0.004f : new Vector3(0f, CanvasHeight, CanvasForwardOffset);
            t.localRotation = Quaternion.Euler(face != null ? 0f : -11f, 0f, 0f) * Quaternion.Euler(0f, 180f, 0f);
            t.localScale = new Vector3(0.74f, 0.564f, 1f);
            var surface = canvas.GetComponent<Renderer>();
            surface.sharedMaterial = paint;
            surface.shadowCastingMode = ShadowCastingMode.Off;
        }

        public override void Reset()
        {
            posing = false; dry = still = 0f;
            if (canvas != null) canvas.SetActive(false);
        }

        public override void Release()
        {
            if (canvas != null) Object.Destroy(canvas);
            if (picture != null) { picture.Release(); Object.Destroy(picture); }
            if (paint != null) Object.Destroy(paint);
        }
    }
}
