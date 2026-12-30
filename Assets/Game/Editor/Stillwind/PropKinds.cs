using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stillwind.EditorTools
{
    /// <summary>What each placed model can do: which component it gets, whether it is solid, and how far away it is still drawn.</summary>
    static class PropKinds
    {
        // What a touch does, by model name. A prop's own "use" in dressing.json replaces this; "Still" means scenery only.
        static readonly Dictionary<string, string> s_Uses = Table(
            "Seat: bench stool log_seat picnic_set", "LieSpot: hammock", "SwingSeat: swing", "HotSpring: hot_spring", "Rowboat: rowboat",
            "Door: house_a house_b house_c house_d fence_gate", "Chest: chest", "WellCrank: well", "Telescope: telescope", "Instrument: handpan marimba",
            "Lantern: lantern_post lantern_stone brazier", "Campfire: campfire", "Bell: bell_small buoy", "WindChime: wind_chime", "Pinwheel: pinwheel pinwheel_big",
            "Pushable: barrel crate sack bucket pumpkin cart wheelbarrow", "FoodBasket: basket_fruit", "WaterWheel: watermill",
            "Curio: scarecrow mailbox beehive flower_pot_a flower_pot_b flower_pot_c haystack signpost notice_board bird_bath cairn broom table_round crab_pot net_rack laundry_line easel tent fishing_rod crystal_a crystal_b crystal_c mushroom_a mushroom_b mushroom_c market_stall_a market_stall_b backpack_glider driftwood_a driftwood_b",
            "Moored: sailboat", "Ladder: pier_end");

        static Dictionary<string, string> Table(params string[] rows)
        {
            var t = new Dictionary<string, string>();
            foreach (var row in rows)
            {
                var half = row.Split(':');
                foreach (var model in half[1].Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries)) t[model] = half[0];
            }
            return t;
        }

        // Lamps and windows that are part of the model: they follow the hour by themselves.
        static readonly HashSet<string> s_Lit = new HashSet<string> { "house_a", "house_b", "house_c", "house_d", "boathouse", "windmill", "watermill", "well", "market_stall_a", "market_stall_b", "pier_end", "bridge_stone", "bridge_wood", "gazebo" };

        static readonly HashSet<string> s_Soft = new HashSet<string> { "bunting", "laundry_line", "kite", "fishing_rod", "pinwheel", "wind_chime", "lily_pad_a", "lily_pad_b", "fern_a", "fern_b", "carrot_tuft", "shell_a", "shell_b", "starfish", "hot_spring" };

        public static void Finish(GameObject g, WorldBuilder.Prop p)
        {
            string name = p.n;
            if (!string.IsNullOrEmpty(name) && name.StartsWith("home_")) { Room(g); return; }
            if (!string.IsNullOrEmpty(p.use)) { if (p.use != "Still") foreach (var c in p.use.Split(' ')) WorldBuilder.Add(g, c); }
            else if (!string.IsNullOrEmpty(name) && s_Uses.TryGetValue(name, out var use)) WorldBuilder.Add(g, use);

            if (!string.IsNullOrEmpty(name) && s_Lit.Contains(name)) WorldBuilder.Add(g, "HouseLights");
            if (name == "picnic_set" || name == "tent") WorldBuilder.Add(g, "Draped");

            var filters = g.GetComponentsInChildren<MeshFilter>();
            bool shapes = g.GetComponentInChildren<MeshCollider>() != null; // came with its own col_* shapes
            if (!shapes && !s_Soft.Contains(name))
                foreach (var f in filters)
                {
                    var c = f.gameObject.AddComponent<MeshCollider>();
                    c.sharedMesh = f.sharedMesh;
                }
            // Between the goods and the roof of a stall there is no room to stand, and none for the camera. Nobody gets in there.
            if (name == "market_stall_a") Fill(g, new Vector3(0f, 1.3f, -0.1f), new Vector3(2.9f, 1f, 1.5f));
            // Posts and levers that people walked right through. The lens looks past them, that is what the name is for.
            if (name == "laundry_line") foreach (float x in new[] { -2.45f, 2.45f }) Post(g, new Vector3(x, 1f, 0f), new Vector3(0.14f, 2.1f, 0.14f));
            if (name == "fishing_rod") Post(g, new Vector3(0f, 1f, 0f), new Vector3(0.05f, 2f, 0.05f)); // without its line
            if (name == "windmill" && g.transform.Find("brake_lever") is Transform lever) Post(g, lever.localPosition + new Vector3(0f, 0.55f, 0f), new Vector3(0.34f, 1.1f, 0.34f));
            if (name == "market_stall_b")
            {
                Fill(g, new Vector3(0f, 1.3f, 0f), new Vector3(2.6f, 1f, 1.3f));
                Fill(g, new Vector3(1.62f, 0.4f, 0f), new Vector3(0.75f, 0.75f, 0.84f)); // between the shafts
            }

            // Small things disappear in the distance, big ones never do.
            if (g.GetComponent<LODGroup>() != null) return;
            var rs = g.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) { b.Encapsulate(r.bounds); r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            float size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (size > 6f) return;
            var lod = g.AddComponent<LODGroup>();
            lod.fadeMode = LODFadeMode.CrossFade;
            float last = Mathf.Clamp(0.011f / Mathf.Max(size, 0.3f) * 1.2f, 0.006f, 0.02f);
            lod.SetLODs(new[] { new LOD(last, rs) { fadeTransitionWidth = Levels.Fade(1f, last) } });
            lod.RecalculateBounds();
        }

        // The inside of a house, all of it. Home shows and hides it as a whole, so nothing in it needs to fade in the distance.
        static void Room(GameObject g)
        {
            WorldBuilder.Add(g, "Home");
            foreach (var r in g.GetComponentsInChildren<Renderer>()) { r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
        }

        static void Post(GameObject g, Vector3 centre, Vector3 size)
        {
            var post = new GameObject("col_rail_post");
            post.transform.SetParent(g.transform, false);
            Fill(post, centre, size);
        }

        static void Fill(GameObject g, Vector3 centre, Vector3 size)
        {
            var box = g.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
        }
    }
}
