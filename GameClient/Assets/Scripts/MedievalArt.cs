using System.Collections.Generic;
using GameCore.Combat;
using UnityEngine;

namespace GameClient
{
    /// <summary>
    /// Yapıların ve kulelerin yeni görünüşü (approved #193): KayKit Medieval Hexagon Pack (CC0) parçaları.
    /// Çatı ve bayrak rengi doku değiştirilerek seçilir (pal_*.png); aynı model her renkte çizilir. Yalnızca görsel.
    /// </summary>
    public static class MedievalArt
    {
        private const string Dir = "ThirdParty/KayKit/Medieval/";
        private static readonly Dictionary<string, Material> pals = new Dictionary<string, Material>();

        public static bool Available => ModelLibrary.Available;

        public static Material Pal(string name)
        {
            if (pals.TryGetValue(name, out var m) && m != null) return m;
            m = new Material(VillageArt.Mat(Color.white, 0.1f)) { name = "pal_" + name, mainTexture = Resources.Load<Texture2D>(Dir + "pal_" + name) };
            pals[name] = m;
            return m;
        }

        /// <summary>Paket parçası: yerel konum, Y dönüşü, ölçek, çatı rengi. Modellerin yüzü -z'ye (kameraya) çevrilir.</summary>
        public static Transform M(Transform p, string piece, Vector3 pos, float yaw = 0f, float s = 1f, string pal = "blue")
        {
            var t = ModelLibrary.Spawn(p, "KayKit/Medieval/" + piece, pos, yaw + 180f, s);
            if (t == null) return null;
            var m = Pal(pal);
            foreach (var r in t.GetComponentsInChildren<Renderer>()) r.sharedMaterial = m;
            return t;
        }

        /// <summary>Dönen parça (değirmen kanadı, su çarkı, testere): modelde dünya konumunda durur, kendi merkezinden döndürülür. axisYaw: dönme ekseni z'den kaç derece.</summary>
        private static Transform Turning(Transform g, string piece, Vector3 centre, float speed, string pal, float axisYaw = 0f)
        {
            var pivot = VillageArt.Group(g, piece + "_pivot", centre, axisYaw);
            var t = ModelLibrary.Spawn(pivot, "KayKit/Medieval/" + piece, Quaternion.Euler(0f, -axisYaw, 0f) * -centre, -axisYaw);
            if (t != null) foreach (var r in t.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Pal(pal);
            VillageArt.Animate(pivot.gameObject, ArtMotion.Kind.Wheel, speed, 0f);
            return pivot;
        }

        /// <summary>Ana gövde grubu: içindeki parçalar modelin kendi ölçüsünde, yüzü kameraya dönük.</summary>
        private static Transform Body(Transform g, Vector3 pos, float s, float yaw = 0f) => VillageArt.Group(g, "body", pos, yaw + 180f, s);

        private static Transform In(Transform body, string piece, string pal)
        {
            var t = ModelLibrary.Spawn(body, "KayKit/Medieval/" + piece, Vector3.zero);
            if (t != null) foreach (var r in t.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Pal(pal);
            return t;
        }

        private static GameObject P(Transform g, VillageArt.Shape sh, Vector3 pos, Vector3 size, Material m, Vector3 e = default) => VillageArt.Part(g, sh, pos, size, m, e);

        private static readonly Quaternion BookTilt = Quaternion.Euler(-90f, 45f, 0f); // açık sayfalar kameraya bakar
        private static readonly string[] HousePals = { "orange", "red", "ice", "green", "wood", "blue" };

        /// <summary>
        /// Binalar: her türün kendi silueti ve kendi çatı rengi var (uzaktan tanınsın); seviye arttıkça gövde büyür, çevresine eşya eklenir.
        /// Ön yüz -z (kamera tarafı). Model yoksa null: çağıran eski çizimi kullanır.
        /// </summary>
        public static Transform TryBuilding(Transform parent, BuildingType t, int level, int seed, Vector3 pos)
        {
            if (!Available) return null;
            int tier = VillageArt.Tier(level);
            float grow = 1f + tier * 0.035f;
            var gold = VillageArt.Mat(VillageArt.GoldC, 0.9f, 0.35f);
            var iron = VillageArt.Mat(new Color(0.65f, 0.68f, 0.73f), 0.9f, 0.1f);
            var g = VillageArt.Group(parent, t.ToString(), pos);
            switch (t)
            {
                case BuildingType.VillagerHouse:
                {
                    string pal = HousePals[(int)(VillageArt.Rand(seed, 3) * 5.99f)];
                    if (tier >= 2) M(g, "home_B", new Vector3(0.04f, 0f, 0.08f), 0f, 0.60f * grow, pal);
                    else M(g, "home_A", new Vector3(0.04f, 0f, 0.06f), 0f, 0.70f * grow, pal);
                    M(g, "barrel", new Vector3(-0.33f, 0f, -0.12f), 0f, 0.7f);
                    if (tier >= 1) M(g, "sack", new Vector3(-0.32f, 0f, -0.3f), 40f, 1f);
                    if (tier >= 3) M(g, "well", new Vector3(0.33f, 0f, -0.33f), 25f, 0.36f, pal);
                    break;
                }
                case BuildingType.Barracks:
                    M(g, "barracks", new Vector3(0f, 0f, 0.06f), 0f, 0.545f * grow, "red");
                    M(g, "weaponrack", new Vector3(0.36f, 0f, -0.36f), -20f, 0.85f);
                    if (tier >= 1) M(g, "target", new Vector3(-0.37f, 0f, -0.36f), 25f, 0.8f);
                    if (tier >= 2) M(g, "bucket_arrows", new Vector3(-0.2f, 0f, -0.42f), 0f, 0.8f);
                    break;
                case BuildingType.University:
                {
                    // akademi: gözlem kulesi + ders evi; kulenin üstünde süzülen açık büyü kitabı
                    var tw = Body(g, new Vector3(-0.2f, 0f, 0.18f), 0.44f * grow);
                    In(tw, "tower_base", "blue"); In(tw, "tower_B_top", "blue");
                    M(g, "home_B", new Vector3(0.2f, 0f, 0.05f), 0f, 0.55f * grow, "blue");
                    var book = VillageArt.Group(g, "book", new Vector3(-0.2f, 1.3f * grow, 0.18f));
                    var bk = ModelLibrary.Spawn(book, "KayKit/Weapons/spellbook_open", Vector3.zero, 0f, 0.55f);
                    if (bk != null) { bk.localRotation = BookTilt; ModelArt.Dress(bk, "Mage", null); }
                    VillageArt.Animate(book.gameObject, ArtMotion.Kind.Bob, 1.8f, 0.03f, seed);
                    for (int i = 0; i < 2 + tier; i++) // kitap yığını
                        P(g, VillageArt.Shape.Box, new Vector3(-0.3f, 0.02f + i * 0.035f, -0.34f), new Vector3(0.13f, 0.032f, 0.1f), VillageArt.Mat(new[] { new Color(0.85f, 0.2f, 0.25f), new Color(0.2f, 0.65f, 0.4f), new Color(0.95f, 0.75f, 0.2f) }[i % 3]), new Vector3(0f, VillageArt.Rand(seed, i) * 40f - 20f, 0f));
                    break;
                }
                case BuildingType.Bank:
                    // hazine kalesi: altın çatılı sivri kale + önünde altın yığınları
                    M(g, "castle", new Vector3(0f, 0f, 0.1f), 0f, 0.335f * grow, "gold");
                    foreach (var sx in new[] { -1f, 1f })
                        for (int i = 0; i < 4 + tier * 2; i++)
                            P(g, VillageArt.Shape.Cyl, new Vector3(sx * (0.3f + (i % 2) * 0.1f), 0.015f + (i / 2) * 0.03f, -0.36f + (i % 2) * 0.03f), new Vector3(0.1f, 0.026f, 0.1f), gold);
                    if (tier >= 2) { M(g, "crate_open", new Vector3(0f, 0f, -0.4f), 90f, 0.7f); P(g, VillageArt.Shape.Ball, new Vector3(0f, 0.13f, -0.4f), new Vector3(0.13f, 0.08f, 0.13f), gold); }
                    break;
                case BuildingType.Forest:
                    M(g, seed % 2 == 0 ? "trees_A_medium" : "trees_B_medium", new Vector3(0.02f, 0f, 0.12f), seed % 4 * 90f, 0.46f * grow);
                    M(g, "tree_single_A_cut", new Vector3(-0.3f, 0.04f, -0.32f), 0f, 0.6f);
                    M(g, "tree_single_B_cut", new Vector3(-0.08f, 0.04f, -0.38f), 0f, 0.5f);
                    M(g, "resource_lumber", new Vector3(0.26f, 0f, -0.34f), 15f, 0.5f + tier * 0.04f);
                    break;
                case BuildingType.LumberDepot:
                {
                    // hızar: dönen testere, üst katta kütükler, önde kereste yığınları
                    var mill = Body(g, new Vector3(-0.02f, 0f, 0.14f), 0.56f * grow);
                    In(mill, "lumbermill", "green"); In(mill, "lumbermill_top", "green");
                    Turning(mill, "lumbermill_saw", new Vector3(-0.28f, 0.285f, 0f), 5f, "green", 90f);
                    M(g, "resource_lumber", new Vector3(0.22f, 0f, -0.33f), 0f, 0.6f);
                    if (tier >= 1) M(g, "resource_lumber", new Vector3(-0.24f, 0f, -0.35f), 90f, 0.5f);
                    if (tier >= 2) M(g, "resource_lumber", new Vector3(0.22f, 0.125f, -0.33f), 8f, 0.5f);
                    if (tier >= 3) M(g, "wheelbarrow", new Vector3(-0.02f, 0f, -0.4f), 70f, 0.7f);
                    break;
                }
                case BuildingType.StoneQuarry:
                    // taş ocağı: kaya yüzü, tahta iskele, kesilmiş taş, el arabası
                    M(g, "mountain_B", new Vector3(-0.08f, 0f, 0.16f), seed % 3 * 120f, 0.36f * grow, "orange");
                    M(g, "scaffolding", new Vector3(0.12f, 0f, 0.08f), 0f, 0.36f * grow);
                    M(g, "resource_stone", new Vector3(-0.28f, 0f, -0.33f), 10f, 0.62f);
                    M(g, "wheelbarrow", new Vector3(0.22f, 0f, -0.36f), 60f, 0.8f);
                    if (tier >= 2) M(g, "resource_stone", new Vector3(-0.02f, 0f, -0.38f), 50f, 0.5f);
                    break;
                case BuildingType.StoneDepot:
                {
                    // taş deposu: üst üste dizilmiş kesme taş yığınları (seviyeyle yükselir), vinçte sallanan blok
                    for (int i = 0; i < 5 + tier * 2; i++)
                        M(g, "resource_stone", new Vector3(-0.27f + (i % 3) * 0.25f + (i / 6) * 0.1f, (i / 6) * 0.22f, 0.32f - (i % 6) / 3 * 0.22f), (i % 2) * 90f, 0.82f);
                    M(g, "pallet", new Vector3(-0.22f, 0f, -0.2f), 0f, 0.9f); M(g, "crate_A_big", new Vector3(-0.22f, 0.07f, -0.2f), 12f, 0.75f);
                    var crane = new Vector3(0.26f, 0f, -0.14f); var wood = VillageArt.Mat(new Color(0.62f, 0.36f, 0.25f));
                    P(g, VillageArt.Shape.Box, crane + new Vector3(0f, 0.36f, 0f), new Vector3(0.06f, 0.72f, 0.06f), wood);
                    P(g, VillageArt.Shape.Box, crane + new Vector3(-0.12f, 0.7f, 0f), new Vector3(0.36f, 0.055f, 0.055f), wood);
                    P(g, VillageArt.Shape.Box, crane + new Vector3(-0.09f, 0.6f, 0f), new Vector3(0.04f, 0.24f, 0.04f), wood, new Vector3(0f, 0f, 45f));
                    var hook = VillageArt.Group(g, "hook", crane + new Vector3(-0.26f, 0.68f, 0f));
                    P(hook, VillageArt.Shape.Cyl, new Vector3(0f, -0.1f, 0f), new Vector3(0.014f, 0.2f, 0.014f), VillageArt.Mat(new Color(0.95f, 0.85f, 0.6f)));
                    M(hook, "resource_stone", new Vector3(0f, -0.33f, 0f), 0f, 0.5f);
                    VillageArt.Animate(hook.gameObject, ArtMotion.Kind.Sway, 1.6f, 5f, seed);
                    M(g, "wheelbarrow", new Vector3(0.05f, 0f, -0.38f), 80f, 0.75f);
                    break;
                }
                case BuildingType.GoldMine:
                case BuildingType.IronMine:
                {
                    bool goldMine = t == BuildingType.GoldMine;
                    var ore = goldMine ? gold : iron;
                    M(g, "mine", new Vector3(0f, 0f, 0.1f), 0f, 0.46f * grow, goldMine ? "gold" : "slate");
                    for (int i = 0; i < 5 + tier * 2; i++) // cevher yığını
                    {
                        float a = i * 2.4f, rr = 0.03f + 0.012f * i;
                        P(g, VillageArt.Shape.Pyramid, new Vector3(0.32f + Mathf.Cos(a) * rr, 0.05f, -0.33f + Mathf.Sin(a) * rr), Vector3.one * (0.1f - 0.004f * i), ore, new Vector3(0f, i * 40f, i % 2 * 25f));
                    }
                    M(g, "wheelbarrow", new Vector3(-0.32f, 0f, -0.34f), 40f, 0.8f);
                    P(g, VillageArt.Shape.Ball, new Vector3(-0.34f, 0.13f, -0.32f), new Vector3(0.12f, 0.08f, 0.14f), ore);
                    foreach (var x in new[] { -0.3f, 0.26f }) // kayadan çıkan parlak cevher
                        P(g, VillageArt.Shape.Pyramid, new Vector3(x, 0.36f * grow, 0.12f), new Vector3(0.12f, 0.2f, 0.12f), ore, new Vector3(-20f, 30f, x < 0 ? 30f : -30f));
                    break;
                }
                case BuildingType.IronDepot:
                    Object.Destroy(g.gameObject);
                    return null; // açık çelik hangar korunur (kullanıcı isteği 27.11.2026: "eve benzemesin, demirlerin olduğu bir depo")
                default:
                    Object.Destroy(g.gameObject);
                    return null;
            }
            VillageArt.EmbellishPublic(g, tier, seed);
            return g;
        }

        // ---------- Kuleler ----------

        /// <summary>Kule gövdesinin model yüksekliği (paket ölçüsü): düz tepe burada başlar.</summary>
        public const float BaseTop = 1.28f;

        /// <summary>Kademe rengi: tahta, kırmızı, mavi, yeşil, altın.</summary>
        private static string TierPal(int tier) => tier == 0 ? "wood" : tier == 1 ? "red" : tier == 2 ? "blue" : tier == 3 ? "green" : "gold";

        private static float TowerScale(int tier) => 0.56f + tier * 0.03f;

        /// <summary>Taş gövde (ilk seviyeler tahta görünür: kullanıcı isteği 08.12.2026). Döndürülen grubun ölçüsü paketin ölçüsüdür.</summary>
        private static Transform Shaft(Transform root, int tier, string pal)
        {
            var b = Body(root, Vector3.zero, TowerScale(tier));
            In(b, "tower_base", pal);
            return b;
        }

        public static Transform TryTower(Transform parent, TowerType t, int level, bool damaged, Vector3 pos)
        {
            if (!Available || t == TowerType.Wall) return null;
            int tier = VillageArt.Tier(level);
            var root = VillageArt.Group(parent, t.ToString(), pos);
            string pal = TierPal(tier);
            var b = Shaft(root, tier, pal);
            In(b, tier >= 2 ? "tower_B_top" : "tower_A_top", pal);
            if (tier >= 3) foreach (var y in new[] { 0.30f, 0.62f }) // altın kuşaklar
                    VillageArt.Part(b, VillageArt.Shape.Cyl, new Vector3(0f, y * 1.5f, 0f), new Vector3(0.86f, 0.05f, 0.86f), VillageArt.Mat(VillageArt.GoldC, 0.9f, 0.3f));
            if (damaged) Debris(root);
            return root;
        }

        private static void Debris(Transform root)
        {
            M(root, "rock_single_C", new Vector3(0.28f, 0f, -0.28f), 20f, 0.7f, "slate");
            M(root, "rock_single_E", new Vector3(-0.28f, 0f, -0.24f), 100f, 0.55f, "slate");
        }

        /// <summary>Elementli kulenin gövdesi: çatısız, düz tepeli; tepe süsünü ModelArt koyar. g: 0,5 ölçekli süs grubu, top: süslerin oturacağı yerel yükseklik.</summary>
        public static bool ElementShaft(Transform root, TowerElement e, int tier, bool damaged, out float top)
        {
            top = 0f;
            if (!Available) return false;
            string pal = e == TowerElement.Fire ? "red" : e == TowerElement.Ice ? "ice" : e == TowerElement.Poison ? "green" : e == TowerElement.Magic ? "wine" : e == TowerElement.Lightning ? "gold" : e == TowerElement.Arrow ? "orange" : "blue";
            Shaft(root, tier, pal);
            if (damaged) Debris(root);
            top = BaseTop * TowerScale(tier);
            return true;
        }

        /// <summary>
        /// Sur parçası: ortada burç, yol yönünde komşuya uzanan kollar. Kademe 0 tahta çit, sonrası taş sur; renk kulelerle aynı sırayla değişir.
        /// link: K, D, G, B komşusu da sur mu.
        /// </summary>
        public static Transform TryWall(Transform parent, Vector3 pos, int level, bool damaged, bool[] link, bool alongX)
        {
            if (!Available) return null;
            int tier = VillageArt.Tier(level);
            var g = VillageArt.Group(parent, "Wall", pos);
            bool any = link != null && (link[0] || link[1] || link[2] || link[3]);
            var arms = any ? link : (alongX ? new[] { false, true, false, true } : new[] { true, false, true, false });
            string pal = TierPal(tier);
            float h = 0.42f + tier * 0.035f;
            for (int i = 0; i < 4; i++)
            {
                if (!arms[i]) continue;
                var arm = VillageArt.Group(g, "arm", Quaternion.Euler(0f, i * 90f, 0f) * new Vector3(0f, 0f, 0.27f), i * 90f);
                var piece = ModelLibrary.Spawn(arm, "KayKit/Medieval/" + (tier == 0 ? "fence_wood_straight" : "wall_straight"), Vector3.zero, tier == 0 ? 0f : 90f);
                if (tier == 0) { piece.localPosition = new Vector3(-1.1f, 0.02f, 0f); piece.localScale = Vector3.Scale(piece.localScale, new Vector3(1.1f, 1.15f, 0.45f)); }
                else piece.localScale = Vector3.Scale(piece.localScale, new Vector3(0.27f, h, 0.42f));
                foreach (var r in piece.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Pal(pal);
            }
            if (tier == 0) M(g, "tree_single_A_cut", new Vector3(0f, 0.1f, 0f), 0f, 1.9f, pal);
            else M(g, "tower_base", Vector3.zero, 0f, 0.38f + tier * 0.025f, pal);
            if (damaged) Debris(g);
            return g;
        }

        // ---------- Çevre ----------

        /// <summary>Yel değirmeni: kanatları döner.</summary>
        public static bool Windmill(Transform parent, Vector3 pos, float yaw, float s, string pal)
        {
            if (!Available) return false;
            var b = Body(parent, pos, s, yaw);
            In(b, "windmill", pal); In(b, "windmill_top", pal);
            Turning(b, "windmill_top_fan", new Vector3(0f, 0.96f, 0.385f), 0.9f, pal);
            return true;
        }

        /// <summary>Su değirmeni: çarkı döner.</summary>
        public static bool Watermill(Transform parent, Vector3 pos, float yaw, float s, string pal)
        {
            if (!Available) return false;
            var b = Body(parent, pos, s, yaw);
            In(b, "watermill", pal);
            Turning(b, "watermill_wheel", new Vector3(0f, 0.245f, -0.05f), 1f, pal);
            return true;
        }

        /// <summary>Köy girişi: iki küçük kırmızı çatılı kule.</summary>
        public static void GateTowers(Transform g)
        {
            if (!Available) return;
            foreach (var x in new[] { -0.46f, 0.46f }) { M(g, "tower_base", new Vector3(x, 0f, 0f), 0f, 0.36f, "red"); M(g, "tower_A_top", new Vector3(x, 0f, 0f), 0f, 0.36f, "red"); }
        }

        /// <summary>Yükseltme sürerken yapının çevresindeki tahta iskele.</summary>
        public static Transform Scaffold(Transform parent, Vector3 pos) => Available ? M(parent, "scaffolding", pos, 0f, 0.47f) : null;

        /// <summary>Yıkık yapı kalıntısı.</summary>
        public static bool Ruin(Transform parent, Vector3 pos, int seed)
        {
            if (!Available) return false;
            M(parent, "destroyed", pos, seed % 4 * 90f, 0.52f, "slate");
            return true;
        }
    }
}
