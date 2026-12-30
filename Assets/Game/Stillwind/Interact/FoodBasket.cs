using UnityEngine;

namespace Stillwind
{
    /// <summary>A crate of apples or a basket of bread that anybody may help themselves to. It never runs out.</summary>
    [DisallowMultipleComponent]
    public sealed class FoodBasket : Thing
    {
        public enum Fill { Auto, Apple, Bread, Coconut }
        [Tooltip("Auto: bread when the model's name says so, else apples.")] public Fill fill = Fill.Auto;

        Food.Kind kind;
        Vector3 top;
        Sway shake;
        Quaternion rest;
        System.Action take;

        public override string Prompt => kind switch { Food.Kind.Bread => "Take some bread", Food.Kind.Coconut => "Take a coconut", _ => "Take an apple" };
        public override bool Available => base.Available && HandItem.Current == null;
        public override float Range => 1.8f;
        public override Vector3 Focus => transform.TransformPoint(top) + Vector3.up * 0.15f;

        void Start()
        {
            rest = transform.localRotation;
            kind = fill switch
            {
                Fill.Apple => Food.Kind.Apple, Fill.Bread => Food.Kind.Bread, Fill.Coconut => Food.Kind.Coconut,
                _ => Called("bread") || Called("baker") || Called("loaf") ? Food.Kind.Bread : Called("coconut") ? Food.Kind.Coconut : Food.Kind.Apple,
            };
            top = Measure(transform, transform, out Bounds box) ? new Vector3(box.center.x, box.max.y, box.center.z) : Vector3.up * 0.4f;
        }

        public override void Interact(IPlayer player) => Touch(player, transform.TransformPoint(top), take ??= Take);

        void Take()
        {
            if (!Player.Exists || HandItem.Current != null) return;
            shake.V += 1.4f;
            var f = Food.Make(kind, transform.TransformPoint(top) + Vector3.up * 0.1f);
            f.Take(Player.Current);
        }

        protected override void Tick(float dt)
        {
            if (Mathf.Abs(shake.X) + Mathf.Abs(shake.V) < 0.002f) return;
            shake.Step(dt, 180f, 9f);
            transform.localRotation = rest * Quaternion.Euler(shake.X * 22f, 0f, shake.X * 12f);
        }

        protected override void Greet() => shake.V += 0.5f;
        public override void Bump(Vector3 point, Vector3 velocity) { shake.V += 1.2f; Sfx.Play("wood_creak", point, 0.4f, 1.3f, 18f); }
    }
}
