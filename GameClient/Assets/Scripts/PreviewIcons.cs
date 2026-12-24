using System.Collections.Generic;
using GameCore.Combat;
using UnityEngine;

namespace GameClient
{
    /// <summary>
    /// Menülerde yapı / kule / tuzak / asker önizlemesi (kullanıcı isteği 27.11.2026: "yapılacak yapının görseli görünsün,
    /// oluşturulan askerin görseli oluşsun"). Model ekran dışında, ayrı katmanda kurulur; iki kare beklenir (animasyon pozu
    /// otursun, T-poz olmasın), ayrı bir kamerayla RenderTexture'a bir kez çizilir ve önbelleğe alınır. Hazır değilse null döner
    /// (çağıran yerine renkli daire çizer). Yalnızca görsel.
    /// </summary>
    public sealed class PreviewIcons : MonoBehaviour
    {
        private const int Layer = 31;
        private const int Size = 128;
        private static readonly Vector3 Stage = new Vector3(1000f, 0f, 1000f);
        private static PreviewIcons inst;

        private readonly Dictionary<string, RenderTexture> cache = new Dictionary<string, RenderTexture>();
        private readonly Queue<(string key, System.Func<Transform, Transform> build)> queue = new Queue<(string, System.Func<Transform, Transform>)>();
        private readonly Dictionary<string, Vector2Int> sizes = new Dictionary<string, Vector2Int>(); // varsayılan dışı boyutlar (köy önizlemesi)
        private readonly HashSet<string> queued = new HashSet<string>();
        private Camera cam;
        private Transform stageRoot;
        private string pendingKey;
        private int waitFrames;
        private float waitUntil;

        public static Texture Building(BuildingType t, int level) =>
            Get("b" + (int)t + "_" + level, p => VillageArt.BuildBuilding(p, t, level, 7, Vector3.zero));

        public static Texture Tower(TowerType t, TowerElement e, int level) =>
            Get("t" + (int)t + "_" + (int)e + "_" + level, p =>
            {
                var m = e != TowerElement.None && t == TowerType.Archer ? ModelArt.TryBuildElementTower(p, e, level, false, Vector3.zero, out _) : null;
                return m != null ? m : VillageArt.BuildTower(p, t, level, false, Vector3.zero);
            });

        public static Texture Trap(TrapType t) =>
            Get("p" + (int)t, p => { var g = VillageArt.Group(p, "trap", Vector3.zero); VillageArt.BuildTrap(g, Vector3.zero, t); return g; });

        /// <summary>Saldırı ekranı: hedef köyün küçük 3B görünümü (tuzaklar saldırandan gizli; yollar, binalar, kuleler).</summary>
        public static Texture Village(string key, DefenseSetup d)
        {
            if (inst == null) inst = new GameObject("PreviewIcons").AddComponent<PreviewIcons>();
            inst.sizes["v" + key] = new Vector2Int(320, 200);
            return Get("v" + key, p => BuildVillage(p, d));
        }

        private static Transform BuildVillage(Transform parent, DefenseSetup d)
        {
            var root = VillageArt.Group(parent, "village", Vector3.zero);
            var lay = d.Layout;
            int n = lay.Size;
            float cx = (n - 1) * 0.5f;
            VillageArt.Part(root, VillageArt.Shape.Box, new Vector3(cx, -0.06f, cx), new Vector3(n + 0.6f, 0.1f, n + 0.6f), VillageArt.GrassMat(VillageArt.Meadow, 3f));
            bool Road(int x, int y) => lay.InBounds(new GameCore.Grid.GridPos(x, y)) && lay.Get(new GameCore.Grid.GridPos(x, y)) == GameCore.Village.CellKind.Road;
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                {
                    var p = new GameCore.Grid.GridPos(x, y);
                    var c = new Vector3(x, 0f, y);
                    switch (lay.Get(p))
                    {
                        case GameCore.Village.CellKind.Road:
                            VillageArt.BuildRoad(root, c, lay.GetRoadTier(p), new[] { Road(x, y + 1), Road(x + 1, y), Road(x, y - 1) || lay.IsEntrance(p), Road(x - 1, y) }, x * 31 + y);
                            break;
                        case GameCore.Village.CellKind.Building:
                            if (d.Buildings.TryGetValue(p, out var b)) VillageArt.BuildBuilding(root, b.Type, b.Level, x * 7 + y, c);
                            break;
                        case GameCore.Village.CellKind.Tower:
                            if (d.Towers.TryGetValue(p, out var t) && !d.Hidden.Contains(p)) // keşif: gizli kule ve element görünmez (approved #172)
                            {
                                VillageArt.BuildTower(root, t.Type, t.Level, false, c);
                            }
                            break;
                    }
                    if (lay.IsEntrance(p)) VillageArt.BuildGate(root, c);
                }
            return root;
        }

        public static Texture Soldier(SoldierType t, int level)
        {
            if (inst == null) inst = new GameObject("PreviewIcons").AddComponent<PreviewIcons>();
            inst.sizes["s" + (int)t + "_" + level] = new Vector2Int(200, 200); // yakın çekim: net yüz
            return Get("s" + (int)t + "_" + level, p => VillageArt.BuildSoldier(p, t, level));
        }

        /// <summary>Lonca Askeri (approved #182): tek karakter, sınıfına göre silahı değişir.</summary>
        public static Texture Hero(SoldierType cls, int level)
        {
            string key = "h" + (int)cls + "_" + level;
            if (inst == null) inst = new GameObject("PreviewIcons").AddComponent<PreviewIcons>();
            inst.sizes[key] = new Vector2Int(300, 300);
            return Get(key, p => ModelArt.BuildHero(p, cls, level));
        }

        /// <summary>Savaş yüzü: savaştaki model (seviye + element rengi), saldırı hareketinin ortasında yakın çekim. Menü arka planı için.</summary>
        public static Texture BattleFace(SoldierType t, int level, TowerElement e)
        {
            string key = "f" + (int)t + "_" + level + "_" + (int)e;
            if (inst == null) inst = new GameObject("PreviewIcons").AddComponent<PreviewIcons>();
            inst.sizes[key] = new Vector2Int(384, 384);
            return Get(key, p =>
            {
                var m = VillageArt.BuildSoldier(p, t, level);
                if (m == null) return null;
                if (e != TowerElement.None) VillageArt.TintElement(m, e);
                return m;
            });
        }

        private static Texture Get(string key, System.Func<Transform, Transform> build)
        {
            if (inst == null) inst = new GameObject("PreviewIcons").AddComponent<PreviewIcons>();
            if (inst.cache.TryGetValue(key, out var rt) && rt != null) return rt;
            if (inst.queued.Add(key)) inst.queue.Enqueue((key, build));
            return null;
        }

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            var main = Camera.main;
            if (main != null) main.cullingMask &= ~(1 << Layer); // ana kamera önizleme modellerini görmesin
            var go = new GameObject("PreviewCamera");
            go.transform.SetParent(transform, false);
            cam = go.AddComponent<Camera>();
            cam.enabled = false; // yalnızca elle Render()
            cam.orthographic = true;
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 60f;
            // önizlemeye özel dolgu ışığı (kameranın yönünden; sahnedeki ana ışık arkadan kalabiliyor)
            var lg = new GameObject("PreviewLight");
            lg.transform.SetParent(go.transform, false);
            var lt = lg.AddComponent<Light>();
            lt.type = LightType.Directional; lt.intensity = 0.9f; lt.color = new Color(1f, 0.97f, 0.9f);
            lt.cullingMask = 1 << Layer; lt.shadows = LightShadows.None;
            lg.transform.localRotation = Quaternion.Euler(15f, -25f, 0f);
            stageRoot = new GameObject("PreviewStage").transform;
            stageRoot.SetParent(transform, false);
            stageRoot.position = Stage;
        }

        private void LateUpdate()
        {
            RenderLive();
            if (pendingKey != null)
            {
                if (--waitFrames > 0 || Time.unscaledTime < waitUntil) return;
                Shoot(pendingKey);
                pendingKey = null;
                return;
            }
            if (queue.Count == 0 || Time.timeSinceLevelLoad < 1f) return; // açılıştaki uzun ilk karede çekilen yüz boş çıkıyordu
            var (key, build) = queue.Dequeue();
            Transform model = null;
            try { model = build(stageRoot); }
            catch (System.Exception ex) { Debug.LogWarning("Önizleme kurulamadı: " + key + " " + ex.Message); }
            if (model == null) { queued.Remove(key); return; }
            foreach (var ps in model.GetComponentsInChildren<ParticleSystem>(true)) Destroy(ps.gameObject); // önizlemede efekt yok
            foreach (var tr in model.GetComponentsInChildren<Transform>()) if (tr.name == "wing") tr.localScale *= 0.6f; else if (tr.name == "orbit") tr.gameObject.SetActive(false); // Peri kanadı yakın çekimde kadrajı beyaza boğuyordu; dönen kıvılcım yüzün önünde beyaz top gibi duruyordu
            SetLayer(model, Layer);
            pendingKey = key; waitFrames = 2; // animasyon pozu otursun
            waitUntil = 0f;
            if (key.StartsWith("f")) // savaş yüzü: önden 3/4 dön, saldırıyı başlat, hareketin ortasında çek
            {
                var mc = Camera.main;
                var fw = Vector3.ProjectOnPlane((mc != null ? mc.transform.rotation : Quaternion.Euler(30f, 45f, 0f)) * Vector3.forward, Vector3.up).normalized;
                model.rotation = Quaternion.LookRotation(-fw) * Quaternion.Euler(0f, -28f, 0f);
                model.GetComponent<ModelRig>()?.FirstAttack();
                if (!key.StartsWith("f" + (int)SoldierType.Healer + "_")) model.GetComponent<ISoldierAnim>()?.TriggerAttack(1.1f); // Şifacı'nın asası vuruşta yüzünü kapatıyor
                waitUntil = Time.unscaledTime + 0.3f;
            }
        }

        private void Shoot(string key)
        {
            if (stageRoot.childCount == 0) { queued.Remove(key); return; }
            var model = stageRoot.GetChild(0);
            var rends = model.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) { Clear(); queued.Remove(key); return; }
            var b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            var sh = model.GetComponent<SoldierHeight>(); // askerde deri (skinned) sınırları güvenilmez: bilinen boyu kullan
            if (sh != null && sh.Value > 0.05f)
            {
                float hh = sh.Value;
                b = new Bounds(model.position + Vector3.up * hh * 0.5f, new Vector3(hh * 0.8f, hh, hh * 0.8f));
            }
            var main = Camera.main;
            var rot = main != null ? main.transform.rotation : Quaternion.Euler(30f, 45f, 0f);
            float face = 0f; // portre karesinin yarısı
            if (key.StartsWith("s") && !key.StartsWith("s" + (int)SoldierType.Catapult + "_") && !key.StartsWith("s" + (int)SoldierType.Ram + "_") && (sh != null ? sh.Value : b.size.y) > 0.05f) // yaya askerlerde SoldierHeight yok: ölçülen boy; mancınık tam görünür
            {
                // asker yakın çekimi (kullanıcı isteği 29.11.2026 "yüzü ve bedeni görünsün"): kamera hafif yukarıdan önden bakar,
                // model kameraya 3/4 döner, kadraj baş + gövde (alt bacaklar dışarıda)
                var fwd = Vector3.ProjectOnPlane(rot * Vector3.forward, Vector3.up).normalized;
                rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(12f, 0f, 0f);
                model.rotation = Quaternion.LookRotation(-fwd) * Quaternion.Euler(0f, 28f, 0f);
                float hh = sh != null ? sh.Value : b.max.y - model.position.y;
                b = new Bounds(model.position + Vector3.up * hh * 0.64f, new Vector3(hh * 0.5f, hh * 0.66f, hh * 0.5f));
                b.center = FitHat(ModelLibrary.FindDeep(model, "head"), rot, b.center, hh * (key.StartsWith("s" + (int)SoldierType.Mage + "_") ? 0.45f : 0.39f), 1.5f, out face);
            }
            if (key.StartsWith("h")) // Lonca Askeri: tüm boy, yüzü kameraya dönük (sancak ucu dahil)
            {
                var fwd = Vector3.ProjectOnPlane(rot * Vector3.forward, Vector3.up).normalized;
                rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(10f, 0f, 0f);
                model.rotation = Quaternion.LookRotation(-fwd) * Quaternion.Euler(0f, 24f, 0f);
                float hh = 0.3f;
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>()) hh = Mathf.Max(hh, r.bounds.max.y - model.position.y);
                b = new Bounds(model.position + Vector3.up * hh * 0.5f, new Vector3(hh * 0.7f, hh * 1.02f, hh * 0.7f));
            }
            if (key.StartsWith("f"))
            {
                var fwd = Vector3.ProjectOnPlane(rot * Vector3.forward, Vector3.up).normalized;
                rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(8f, 0f, 0f);
                float hh = sh != null && sh.Value > 0.05f ? sh.Value : b.max.y - model.position.y;
                var head = ModelLibrary.FindDeep(model, "head");
                // boyun yüksekliği ölçü birimi: üst seviye süsleri (hale, uzun silah) kadrajı büyütmesin
                float u = head != null ? head.position.y - model.position.y : hh * 0.55f;
                var c = head != null ? head.position + Vector3.up * u * 0.40f : model.position + Vector3.up * hh * 0.76f;
                b = new Bounds(c, new Vector3(u * 0.8f, u * 1.05f, u * 0.8f));
                b.center = FitHat(head, rot, c, u * 0.72f, 1.6f, out face);
            }
            cam.transform.rotation = rot;
            cam.transform.position = b.center - rot * Vector3.forward * 20f;
            // ekrana göre en geniş boyut: kutunun 8 köşesini kamera uzayına izdüşür
            float half = 0.01f;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var lp = Quaternion.Inverse(rot) * (corner - b.center);
                half = Mathf.Max(half, Mathf.Abs(lp.x), Mathf.Abs(lp.y));
            }
            if (face > 0f) half = face;
            var sz = sizes.TryGetValue(key, out var custom) ? custom : new Vector2Int(Size, Size);
            float aspect = sz.x / (float)sz.y;
            // geniş görüntüde yatay sığdırma: yarı genişlik / en-boy oranı
            float halfY = 0.01f, halfX = 0.01f;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var lp = Quaternion.Inverse(rot) * (corner - b.center);
                halfX = Mathf.Max(halfX, Mathf.Abs(lp.x)); halfY = Mathf.Max(halfY, Mathf.Abs(lp.y));
            }
            cam.aspect = aspect;
            cam.orthographicSize = (sz.x == sz.y ? half : Mathf.Max(halfY, halfX / aspect)) * 1.06f;
            var rt = new RenderTexture(sz.x, sz.y, 16, RenderTextureFormat.ARGB32) { antiAliasing = 2, name = "preview_" + key };
            rt.Create();
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            cache[key] = rt;
            Clear();
        }

        /// <summary>Başlık (sorguç, şapka, boynuz, kulak) kareye sığsın: alt kenar sabit kalır, kare yukarı ve yana en çok cap kat açılır. s: başlıksız karenin yarısı.</summary>
        private static Vector3 FitHat(Transform head, Quaternion rot, Vector3 c, float s, float cap, out float half)
        {
            var inv = Quaternion.Inverse(rot);
            float x0 = -s, x1 = s, y1 = s;
            if (head != null)
                foreach (var r in head.GetComponentsInChildren<MeshRenderer>())
                    for (int i = 0; i < 8; i++)
                    {
                        var e = r.localBounds.extents;
                        var q = inv * (r.transform.TransformPoint(r.localBounds.center + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z)) - c);
                        x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); y1 = Mathf.Max(y1, q.y);
                    }
            half = Mathf.Min(Mathf.Max(x1 - x0, y1 + s) * 0.5f, s * cap);
            return c + rot * new Vector3((x0 + x1) * 0.5f, half - s, 0f);
        }

        // ---------- Canlı portre (kullanıcı isteği 29.11.2026: dokununca mimik + "savaşa hazırım" animasyonu) ----------
        private Transform liveRoot, liveModel, liveHead;
        private RenderTexture liveRT;
        private SoldierType liveType;
        private float liveStart, liveUntil;
        private Quaternion liveHeadRest;
        private Vector3 liveHeadScale;

        /// <summary>Askeri canlı oynat: kendi saldırı hareketi (kılıç savurma, ok, büyü...) + kafa mimiği, ~2,4 sn her karede çizilir.</summary>
        public static void PlayLive(SoldierType t, int level)
        {
            if (inst == null) inst = new GameObject("PreviewIcons").AddComponent<PreviewIcons>();
            inst.StartLive(t, level);
        }

        /// <summary>Bu tür şu an canlı oynuyorsa onun dokusu, yoksa null (durağan portre kullanılır).</summary>
        public static Texture LiveTexture(SoldierType t) =>
            inst != null && inst.liveModel != null && inst.liveType == t && Time.unscaledTime < inst.liveUntil ? inst.liveRT : null;

        private void StartLive(SoldierType t, int level)
        {
            if (liveRoot == null) { liveRoot = new GameObject("PreviewLive").transform; liveRoot.SetParent(transform, false); liveRoot.position = Stage + new Vector3(40f, 0f, 0f); }
            if (liveModel != null) Destroy(liveModel.gameObject);
            liveModel = VillageArt.BuildSoldier(liveRoot, t, level);
            if (liveModel == null) return;
            foreach (var ps in liveModel.GetComponentsInChildren<ParticleSystem>(true)) Destroy(ps.gameObject);
            foreach (var tr in liveModel.GetComponentsInChildren<Transform>()) if (tr.name == "orbit") tr.gameObject.SetActive(false);
            SetLayer(liveModel, Layer);
            if (liveRT == null) { liveRT = new RenderTexture(200, 200, 16, RenderTextureFormat.ARGB32) { antiAliasing = 2, name = "preview_live" }; liveRT.Create(); }
            liveType = t; liveStart = Time.unscaledTime; liveUntil = liveStart + 2.4f;
            liveHead = ModelLibrary.FindDeep(liveModel, "head");
            if (liveHead != null) { liveHeadRest = liveHead.localRotation; liveHeadScale = liveHead.localScale; }
            liveModel.GetComponent<GameClient.ISoldierAnim>()?.TriggerAttack(1.1f); // savaş hareketi
        }

        private void RenderLive()
        {
            if (liveModel == null) return;
            float t = Time.unscaledTime - liveStart;
            if (t > 2.6f) { Destroy(liveModel.gameObject); liveModel = null; return; }
            // mimik: kafa önce şişip kararlı bir sağ-sol sallanır, sonra kesin bir baş onayı (animasyondan sonra uygulanır)
            if (liveHead != null)
            {
                float puff = t < 0.35f ? Mathf.Sin(t / 0.35f * Mathf.PI) * 0.26f : 0f;
                float shake = t > 0.25f && t < 0.9f ? Mathf.Sin((t - 0.25f) * 28f) * 20f * (1f - (t - 0.25f) / 0.65f) : 0f;
                float nod = t > 1.0f && t < 1.5f ? Mathf.Sin((t - 1.0f) / 0.5f * Mathf.PI) * 22f : 0f;
                liveHead.localScale = liveHeadScale * (1f + puff);
                liveHead.localRotation = liveHead.localRotation * Quaternion.Euler(nod, shake, 0f);
            }
            // kadraj: durağan yakın çekimle aynı (önden 3/4, baş + gövde)
            var main = Camera.main;
            var rot0 = main != null ? main.transform.rotation : Quaternion.Euler(30f, 45f, 0f);
            var fwd = Vector3.ProjectOnPlane(rot0 * Vector3.forward, Vector3.up).normalized;
            var rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(12f, 0f, 0f);
            liveModel.rotation = Quaternion.LookRotation(-fwd) * Quaternion.Euler(0f, 28f, 0f);
            var sh = liveModel.GetComponent<SoldierHeight>();
            float hh = sh != null ? sh.Value : 0f;
            if (hh <= 0.05f) { var rs = liveModel.GetComponentsInChildren<Renderer>(); if (rs.Length > 0) { var bb = rs[0].bounds; foreach (var r in rs) bb.Encapsulate(r.bounds); hh = bb.max.y - liveModel.position.y; } }
            bool full = liveType == SoldierType.Catapult || liveType == SoldierType.Ram;
            var center = liveModel.position + Vector3.up * hh * (full ? 0.5f : 0.64f);
            cam.transform.rotation = rot;
            cam.transform.position = center - rot * Vector3.forward * 20f;
            cam.aspect = 1f;
            cam.orthographicSize = hh * (full ? 0.75f : 0.52f); // canlıda biraz geniş: silah savurması kadraja girsin
            cam.targetTexture = liveRT;
            cam.Render();
            cam.targetTexture = null;
            if (liveHead != null) liveHead.localScale = liveHeadScale; // animasyon dışı ölçek kalmasın
        }

        private void Clear()
        {
            for (int i = stageRoot.childCount - 1; i >= 0; i--) Destroy(stageRoot.GetChild(i).gameObject);
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }
    }
}
