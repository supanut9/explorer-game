using UnityEngine;

namespace Stillwind
{
    /// <summary>A pile of coloured paper under a stone, with one finished boat on top to give people the idea.</summary>
    [DisallowMultipleComponent]
    public sealed class BoatBox : Thing
    {
        Transform sample, top;
        Sway hop;
        float mow;
        System.Action fold;

        public override string Prompt => "Fold a paper boat";
        public override float Range => 1.7f;
        public override bool Available => base.Available && HandItem.Current == null;
        public override Vector3 Focus => transform.position + Vector3.up * 0.68f;

        void Start()
        {
            top = PlayMesh.Stool(transform);
            var pile = ThingShapes.Draw("paper", PlayMesh.Get("Paper pile", m =>
            {
                for (int i = 0; i < 7; i++)
                {
                    m.Where = Matrix4x4.TRS(new Vector3(0f, 0.004f + i * 0.011f, 0f), Quaternion.Euler(0f, (i * 47) % 15 - 7f, 0f), Vector3.one);
                    m.Paint = new Color(1f, 0.25f + (i * 5 % 7) * 0.08f, 0.1f, 0f);
                    SkyLanterns.Board(m, new Vector3(-0.21f, 0f, -0.15f), new Vector3(0.21f, 0.009f, 0.15f));
                }
                m.Where = Matrix4x4.identity;
            }), ThingShapes.Paint("paper"), top);
            var stone = ThingShapes.Draw("stone", ThingShapes.Lump(0.08f, 12, 14), ThingShapes.Paint("stone"), top);
            stone.transform.localPosition = new Vector3(0.13f, 0.105f, 0.06f);
            stone.transform.localScale = new Vector3(0.055f, 0.035f, 0.045f);
            var boat = ThingShapes.Draw("sample", PaperBoat.Shape(), null, top);
            var r = boat.GetComponent<MeshRenderer>();
            r.sharedMaterials = new[] { ThingShapes.Paint("paper"), ThingShapes.Paint("cloth_coral") };
            r.enabled = true;
            sample = boat.transform;
            sample.localPosition = new Vector3(-0.05f, 0.08f, -0.01f);
            sample.localRotation = Quaternion.Euler(0f, 62f, 0f);
        }

        public override void Interact(IPlayer player) => Touch(player, top.position + Vector3.up * 0.10f, fold ??= Fold);

        void Fold()
        {
            if (!Player.Exists || HandItem.Current != null) return;
            hop.V += 1.5f;
            Sfx.Play("page_turn", transform.position, 0.6f, 1.15f * Vary(), 16f);
            PaperBoat.Fold(top.position + Vector3.up * 0.14f, transform.rotation * Quaternion.Euler(0f, 62f, 0f)).Take(Player.Current);
        }

        // The wind plays with the sample; the stone is there for a reason.
        protected override void Tick(float dt)
        {
            PlayMesh.KeepDown(ref mow, transform.position, 0.6f);
            float gust = Wind.GustAt(transform.position);
            hop.Step(dt, 150f, 7f, gust * 9f * Mathf.Sin(Time.time * 7f) * Mathf.PerlinNoise(Time.time * 0.9f, 4f));
            sample.localRotation = Quaternion.Euler(0f, 62f, hop.X * 60f);
        }

        protected override void Greet() => hop.V += 0.8f;
    }
}
