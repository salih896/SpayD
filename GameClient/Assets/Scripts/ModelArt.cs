using System.Collections.Generic;
using UnityEngine;
using GameCore.Combat;

namespace GameClient
{
    /// <summary>Asker animasyonu ortak arayüzü: kodla çizilen iskelet (CharacterRig) ve hazır model (ModelRig).</summary>
    public interface ISoldierAnim
    {
        void SetMoving(bool moving);
        /// <summary>Ekrandaki gerçek yürüme hızı (kare/sn): yürüme animasyonu ayak kaymadan bu hıza uyar.</summary>
        void SetSpeed(float cellsPerSecond);
        /// <summary>Vuruş/atış animasyonu; animasyon saldırı aralığına sığdırılır. Dönüş: darbenin (ok bırakma) kaç sn sonra olduğu.</summary>
        float TriggerAttack(float intervalSeconds);
    }

    /// <summary>
    /// Hazır CC0 modelleri yükler (Assets/Resources/ThirdParty): KayKit Medieval Hexagon (yapılar, MedievalArt), Kenney Castle Kit (mancınık, koçbaşı),
    /// KayKit Adventurers + Character Animations (karakterler). Lisanslar: Resources/ThirdParty/LICENSES.md.
    /// </summary>
    public static class ModelLibrary
    {
        private const string Root = "ThirdParty/";
        private static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        private static readonly Dictionary<string, AnimationClip[]> clipSets = new Dictionary<string, AnimationClip[]>();
        private static int available = -1;

        public static bool Available
        {
            get
            {
                if (available < 0) available = Resources.Load<GameObject>(Root + "KayKit/Medieval/tower_base") != null ? 1 : 0;
                return available == 1;
            }
        }

        public static GameObject Prefab(string path)
        {
            if (!prefabs.TryGetValue(path, out var p)) { p = Resources.Load<GameObject>(Root + path); prefabs[path] = p; }
            return p;
        }

        /// <summary>Modeli ebeveynin altına koyar (yerel konum, Y dönüşü, ölçek). Model yoksa null.</summary>
        public static Transform Spawn(Transform parent, string path, Vector3 pos, float yaw = 0f, float scale = 1f)
        {
            var p = Prefab(path);
            if (p == null) return null;
            var go = Object.Instantiate(p, parent, false);
            go.name = path.Substring(path.LastIndexOf('/') + 1);
            var t = go.transform;
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(0f, yaw, 0f) * t.localRotation;
            t.localScale = t.localScale * scale;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++) ms[i] = Toon(ms[i]);
                r.sharedMaterials = ms;
            }
            return t;
        }

        private static readonly Dictionary<Material, Material> toon = new Dictionary<Material, Material>();

        /// <summary>İçe aktarılan malzemenin çizgi film karşılığı (dokusu ve rengi korunur).</summary>
        private static Material Toon(Material src)
        {
            if (src == null) return null;
            if (toon.TryGetValue(src, out var m) && m != null) return m;
            m = new Material(Resources.Load<Shader>("Fx/Toon")) { name = src.name, color = src.color, mainTexture = src.mainTexture };
            toon[src] = m;
            return m;
        }

        public static AnimationClip[] Clips(string file)
        {
            if (!clipSets.TryGetValue(file, out var c)) { c = Resources.LoadAll<AnimationClip>(Root + "KayKit/Animations/" + file); clipSets[file] = c; }
            return c;
        }

        /// <summary>Dünya uzayında toplam yükseklik (görünür parçalar).</summary>
        public static float WorldHeight(Transform t)
        {
            bool any = false; Bounds b = default;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any ? b.size.y : 0f;
        }

        public static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), name); if (r != null) return r; }
            return null;
        }
    }

    /// <summary>
    /// Hazır modelli asker için animasyon (Legacy Animation): bekleme / yürüme / saldırı.
    /// Yürüme hızı ekrandaki gerçek hıza göre ayarlanır (adım boyu = strideCells); saldırı klipleri sırayla değişir
    /// ve saldırı aralığından uzunsa hızlandırılır.
    /// </summary>
    public sealed class ModelRig : MonoBehaviour, ISoldierAnim
    {
        private Animation anim;
        private string idle, walk, current, reload;
        private string[] attacks = new string[0];
        private int atkIdx;
        private float strideCells, walkSpeedNow = 1f, impactFrac;
        private bool moving;
        private float attackEnd = -1f;

        // Klibin üstüne kodla eklenen çizgi film hareketi (approved #193): zıplayarak yürüme, vuruşta gerilip esneme, dururken nefes alma.
        /// <summary>Hareketin uygulandığı parça (verilmezse modelin kendisi; binekte at + binici + eyer birlikte).</summary>
        public Transform Body;
        private Vector3 restPos, restScale;
        private Quaternion restRot;
        public float Height;
        private float hop, hitT = -9f, hitAt = 0.1f;

        /// <param name="attackClips">virgülle ayrılmış saldırı klipleri (sırayla oynar)</param>
        /// <param name="stride">bir yürüme döngüsünde alınan yol (kare); 0 = hız uyarlaması yok</param>
        /// <param name="impact">darbe anı, klip süresinin oranı</param>
        public void Setup(Animation a, string idleClip, string walkClip, string attackClips, float stride, float impact = 0.45f, string reloadClip = null)
        {
            anim = a; idle = idleClip; walk = walkClip; strideCells = stride; impactFrac = impact;
            Body = a.transform; Height = ModelLibrary.WorldHeight(Body);
            reload = reloadClip != null && anim[reloadClip] != null ? reloadClip : null; // atıştan sonra doldurma (Arbaletli)
            if (reload != null) anim[reload].wrapMode = WrapMode.Once;
            var list = new List<string>();
            if (!string.IsNullOrEmpty(attackClips))
                foreach (var raw in attackClips.Split(','))
                {
                    var c = raw.Trim();
                    if (anim[c] != null) { list.Add(c); anim[c].wrapMode = WrapMode.Once; }
                }
            attacks = list.ToArray();
            atkIdx = Random.Range(0, 7);
            if (walk != null && anim[walk] != null) anim[walk].wrapMode = WrapMode.Loop;
            if (idle != null && anim[idle] != null) { anim[idle].wrapMode = WrapMode.Loop; anim.Play(idle); current = idle; }
        }

        /// <summary>Portre için: rastgele yerine ilk vuruş (dönerek vuruş askerin sırtını gösteriyor).</summary>
        public void FirstAttack() => atkIdx = 0;

        public void SetMoving(bool m) => moving = m;

        public void SetSpeed(float v)
        {
            if (anim == null || walk == null || anim[walk] == null) return;
            float target = strideCells > 0.001f ? Mathf.Clamp(v * anim[walk].length / strideCells, 0.35f, 3f) : 1f;
            walkSpeedNow = Mathf.Lerp(walkSpeedNow, target, 1f - Mathf.Exp(-8f * Time.deltaTime));
            anim[walk].speed = walkSpeedNow;
        }

        public float TriggerAttack(float interval)
        {
            if (anim == null || attacks.Length == 0) return 0.15f;
            var clip = attacks[atkIdx++ % attacks.Length];
            var st = anim[clip];
            float len = st.length, maxDur = Mathf.Max(0.3f, interval * 0.92f);
            st.speed = len > maxDur ? len / maxDur : 1f;
            anim.CrossFade(clip, 0.05f, PlayMode.StopAll);
            st.time = 0f;
            float dur = len / st.speed;
            attackEnd = Time.time + dur;
            if (reload != null && maxDur - dur > 0.25f)
            {
                // atıştan hemen sonra yeni oku yerleştirme; kalan süreye sığdırılır
                var rs = anim.CrossFadeQueued(reload, 0.08f, QueueMode.CompleteOthers);
                float rl = anim[reload].length, room = maxDur - dur;
                rs.speed = rl > room ? rl / room : 1f;
                attackEnd += rl / rs.speed;
            }
            current = clip;
            hitT = Time.time; hitAt = dur * impactFrac;
            return hitAt;
        }

        private void Update()
        {
            if (anim == null || Time.time < attackEnd) return;
            string want = moving ? walk : idle;
            if (want != null && want != current && anim[want] != null) { anim.CrossFade(want, 0.18f); current = want; }
        }

        private void LateUpdate()
        {
            if (Body == null) return;
            if (restScale == Vector3.zero) { restPos = Body.localPosition; restScale = Body.localScale; restRot = Body.localRotation; }
            hop = Mathf.MoveTowards(hop, moving && strideCells > 0.001f ? 1f : 0f, Time.deltaTime * 5f); // uçanlar zıplamaz
            float ph = hop > 0f ? anim[walk].normalizedTime * Mathf.PI * 2f : 0f, up = Mathf.Abs(Mathf.Sin(ph));
            float y = 1f + hop * (up - 0.55f) * 0.12f + (1f - hop) * Mathf.Sin(Time.time * 2.6f + atkIdx) * 0.018f, lean = 0f, dz = 0f;
            float t = Time.time - hitT;
            if (t < hitAt) { float k = Mathf.SmoothStep(0f, 1f, t / hitAt); y -= 0.12f * k; lean = -9f * k; dz = -0.05f * k; }              // geri çekilip çöker
            else if (t < hitAt + 0.7f)
            {
                float u = t - hitAt, fade = Mathf.Exp(-7f * u);
                y += 0.2f * fade * Mathf.Cos(u * 24f);                                                                                       // darbede uzar, yaylanarak durulur
                bool shoots = impactFrac < 0.4f; lean = (shoots ? -10f : 16f) * fade; dz = (shoots ? -0.07f : 0.14f) * fade;                 // yakıncı öne atılır, atıcı geri teper
            }
            float w = 1f / Mathf.Sqrt(y); // hacim korunur
            Body.localPosition = restPos + new Vector3(0f, up * hop * 0.13f * Height, dz * Height);
            Body.localRotation = Quaternion.Euler(lean, 0f, Mathf.Sin(ph) * hop * 5f) * restRot;
            Body.localScale = Vector3.Scale(restScale, new Vector3(w, y, w));
        }
    }

    /// <summary>
    /// Mancınık animasyonu (kullanıcı isteği 28.11.2026): atışta kol hızla öne savrulur, gövde hafifçe sıçrar,
    /// sonra kol yavaşça geri çekilir (doldurma); yürürken tekerlekler döner. Kenney modelindeki "catapult" ve "wheel*" parçaları.
    /// </summary>
    public sealed class CatapultAnim : MonoBehaviour, ISoldierAnim
    {
        // Kenney modeli: kol arka ucundan (-x) döner ve +x boyunca uzanır; tekerlek ve kol mili z ekseninde
        private static readonly Vector3 ArmAxis = Vector3.forward, WheelAxis = Vector3.forward;
        private const float ArmThrow = 80f, WheelDegPerCell = 680f;
        private Transform arm, body;
        private readonly List<Transform> wheels = new List<Transform>();
        private Quaternion armRest;
        private Vector3 bodyRest;
        private float speed, fireT = -100f, fireDur = 1.5f;

        public void Init(Transform model)
        {
            body = model; bodyRest = model.localPosition;
            arm = ModelLibrary.FindDeep(model, "catapult");
            if (arm != null) armRest = arm.localRotation;
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("wheel")) wheels.Add(t);
        }

        public void SetMoving(bool m) { if (!m) speed = 0f; }
        public void SetSpeed(float v) => speed = v;

        public float TriggerAttack(float interval)
        {
            fireT = Time.time; fireDur = Mathf.Clamp(interval * 0.9f, 0.7f, 4f);
            return 0.14f; // taş, kol en öne geldiğinde çıkar
        }

        private void Update()
        {
            float t = Time.time - fireT, ang;
            const float up = 0.14f, hold = 0.12f;
            if (t < up) { float k = t / up; ang = ArmThrow * (1f - (1f - k) * (1f - k)); }            // hızla öne
            else if (t < up + hold) ang = ArmThrow * (1f + 0.06f * Mathf.Sin((t - up) / hold * Mathf.PI)); // durdurucuya çarpıp seker
            else ang = ArmThrow * (1f - Mathf.SmoothStep(0f, 1f, (t - up - hold) / Mathf.Max(0.1f, fireDur - up - hold))); // yavaşça geri
            if (arm != null) arm.localRotation = armRest * Quaternion.AngleAxis(ang, ArmAxis);
            if (body != null) body.localPosition = bodyRest + new Vector3(0f, t < 0.3f ? Mathf.Sin(t / 0.3f * Mathf.PI) * 0.025f : 0f, 0f);
            if (speed > 0.01f) foreach (var w in wheels) w.Rotate(WheelAxis, speed * WheelDegPerCell * Time.deltaTime, Space.Self);
        }
    }

    /// <summary>
    /// Koçbaşı animasyonu (12.12.2026): vuruşta kütük geriye çekilir, hızla öne fırlar ve çarpınca gövde sarsılır;
    /// yürürken tekerlekler döner. Kenney modelindeki "ram" ve "wheel*" parçaları; vuruş yönü askerin baktığı yön.
    /// </summary>
    public sealed class RamAnim : MonoBehaviour, ISoldierAnim
    {
        private const float Pull = 0.10f, Thrust = 0.16f, WheelDegPerCell = 680f;
        private Transform ram, body;
        private readonly List<Transform> wheels = new List<Transform>();
        private Vector3 ramRest, bodyRest;
        private float speed, hitT = -100f, dur = 1.5f;

        public void Init(Transform model)
        {
            body = model; bodyRest = model.localPosition;
            ram = ModelLibrary.FindDeep(model, "ram");
            if (ram != null) ramRest = ram.localPosition;
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("wheel")) wheels.Add(t);
        }

        public void SetMoving(bool m) { if (!m) speed = 0f; }
        public void SetSpeed(float v) => speed = v;

        public float TriggerAttack(float interval)
        {
            hitT = Time.time; dur = Mathf.Clamp(interval * 0.85f, 0.6f, 3f);
            return dur * 0.55f; // çarpma anı
        }

        private void Update()
        {
            float t = (Time.time - hitT) / dur, off = 0f, jolt = 0f;
            if (t < 0.45f) off = -Pull * Mathf.SmoothStep(0f, 1f, t / 0.45f);                        // geri çekil
            else if (t < 0.55f) off = Mathf.Lerp(-Pull, Thrust, (t - 0.45f) / 0.1f);                  // ileri fırla
            else if (t < 1f) { off = Thrust * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.55f) / 0.45f)); jolt = t < 0.75f ? Mathf.Sin((t - 0.55f) / 0.2f * Mathf.PI) : 0f; }
            if (ram != null && ram.parent != null)
            {
                var dir = ram.parent.InverseTransformDirection(transform.forward); // askerin baktığı yöne vurur
                ram.localPosition = ramRest + dir.normalized * off / Mathf.Max(1e-4f, ram.parent.lossyScale.x);
            }
            if (body != null) body.localPosition = bodyRest + new Vector3(0f, jolt * 0.02f, 0f);
            if (speed > 0.01f) foreach (var w in wheels) w.Rotate(Vector3.forward, speed * WheelDegPerCell * Time.deltaTime, Space.Self);
        }
    }

    /// <summary>Can çubuğu yüksekliği (sınır kutusu güvenilmez olan modeller için açık değer).</summary>
    public sealed class SoldierHeight : MonoBehaviour { public float Value; }

    /// <summary>Binekli asker: altındaki tüm ModelRig'lere (binek + binici) aynı komutu iletir.</summary>
    public sealed class MultiRig : MonoBehaviour, ISoldierAnim
    {
        private ModelRig[] rigs;
        private ModelRig[] Rigs => rigs ??= GetComponentsInChildren<ModelRig>(true);
        public void SetMoving(bool moving) { foreach (var r in Rigs) r.SetMoving(moving); }
        public void SetSpeed(float v) { foreach (var r in Rigs) r.SetSpeed(v); }
        public float TriggerAttack(float interval) { float d = 0f; foreach (var r in Rigs) d = Mathf.Max(d, r.TriggerAttack(interval)); return d; }
    }

    /// <summary>
    /// Hazır modellerle askerler, binalar ve kuleler (kullanıcı kararı 16.11.2026: ücretsiz CC0 paketler).
    /// Model bulunamazsa null döner ve VillageArt kodla çizilen görünümü kullanır. Yalnızca görsel.
    /// </summary>
    public static class ModelArt
    {
        private struct Look
        {
            public string Model, Right, Left, Attack, Idle, Walk, Reload;
            public float Height, Grip; // Grip: silah büyütme (0 = 1)
            public string Outfit;      // KayKit/Outfits dokusu (approved #193); null = paketin kendi rengi
        }

        private static string W(string n) => n == null ? null : "KayKit/Weapons/" + n;

        private static Look LookOf(SoldierType t, int L)
        {
            switch (t)
            {
                case SoldierType.Swordsman:
                    // Uzun Kılıç (kullanıcı isteği 27.11.2026): kalkansız, iki elle tutulan uzun kılıç ve iki el saldırıları
                    return new Look { Model = "Knight", Right = L >= 15 ? "sword_2handed_color" : "sword_2handed", Attack = "Melee_2H_Attack_Chop,Melee_2H_Attack_Slice,Melee_2H_Attack_Spin", Idle = "Melee_2H_Idle", Walk = "Walking_A", Height = 0.62f, Outfit = "Swordsman", Grip = 1.2f };
                case SoldierType.Archer:
                    return new Look { Model = "Ranger", Left = "bow_withString", Right = null, Attack = "Ranged_Bow_Release", Idle = "Ranged_Bow_Idle", Walk = "Walking_B", Height = 0.6f, Outfit = "Archer", Grip = 1.25f };
                case SoldierType.Mage:
                    return new Look { Model = "Mage", Right = "staff", Attack = "Ranged_Magic_Shoot", Idle = "Idle_B", Walk = "Walking_A", Height = 0.6f, Outfit = "Mage", Grip = 1.2f };
                case SoldierType.Goblin:
                    return new Look { Model = "Rogue", Right = "dagger", Left = "dagger", Attack = "Melee_Dualwield_Attack_Stab,Melee_Dualwield_Attack_Slice,Melee_Dualwield_Attack_Chop", Idle = "Idle_A", Walk = "Walking_C", Height = 0.42f, Grip = 1.3f };
                case SoldierType.Spearman:
                    return new Look { Model = "Rogue_Hooded", Left = L >= 10 ? "shield_spikes_color" : "shield_spikes", Attack = "Melee_2H_Attack_Stab,Melee_2H_Attack_Slice", Idle = "Idle_A", Walk = "Walking_A", Height = 0.62f, Outfit = "Spearman" };
                case SoldierType.Giant:
                    return new Look { Model = "Barbarian", Right = "axe_2handed", Attack = "Melee_2H_Attack_Chop,Melee_2H_Attack_Slice,Melee_2H_Attack_Chop,Melee_2H_Attack_Spin", Idle = "Melee_2H_Idle", Walk = "Walking_A", Height = 0.92f, Outfit = "Giant", Grip = 1.25f };
                case SoldierType.Fairy:
                    return new Look { Model = "Mage", Right = "wand", Attack = "Ranged_Magic_Shoot", Idle = "Idle_B", Walk = "Idle_B", Height = 0.36f, Outfit = "Fairy", Grip = 1.3f };
                case SoldierType.Shieldbearer:
                    return new Look { Model = "Knight", Right = "axe_1handed", Left = "shield_square_color", Attack = "Melee_Block_Attack,Melee_1H_Attack_Chop", Idle = "Melee_Blocking", Walk = "Walking_A", Height = 0.66f, Outfit = "Shieldbearer", Grip = 1.3f };
                case SoldierType.Assassin:
                    return new Look { Model = "Rogue_Hooded", Right = "dagger", Left = "dagger", Attack = "Melee_Dualwield_Attack_Stab,Melee_Dualwield_Attack_Slice", Idle = "Idle_A", Walk = "Walking_C", Height = 0.58f, Outfit = "Assassin", Grip = 1.35f };
                case SoldierType.Healer:
                    return new Look { Model = "Mage", Right = "staff", Attack = "Ranged_Magic_Spellcasting", Idle = "Idle_B", Walk = "Walking_A", Height = 0.6f, Outfit = "Healer", Grip = 1.15f }; // Şaman: kalkana benzeyen kitap kalktı
                case SoldierType.Crossbowman:
                    return new Look { Model = "Ranger", Right = "crossbow_2handed", Attack = "Ranged_2H_Shoot", Reload = "Ranged_2H_Reload", Idle = "Ranged_2H_Aiming", Walk = "Walking_B", Height = 0.6f, Outfit = "Crossbowman", Grip = 1.25f };
                case SoldierType.Bomber:
                    return new Look { Model = "Barbarian", Attack = "Throw", Idle = "Idle_A", Walk = "Walking_C", Height = 0.6f, Outfit = "Bomber" };
                default:
                    return new Look { Model = null };
            }
        }

        private static readonly string[] AnimFiles = { "Rig_Medium_General", "Rig_Medium_MovementBasic", "Rig_Medium_CombatMelee", "Rig_Medium_CombatRanged" };

        /// <summary>
        /// Elementli asker (approved #158): eldeki silah ve kalkan elementten yapılmış gibi parlar, üstünde efekt çıkar
        /// (ateş kılıcı/oku/asası, buz kılıcı, zehirli asa); perinin kanatları ve atın/ejderhanın gövdesi de elemente bürünür.
        /// Parça bulunamazsa false: çağıran eski tüm gövde boyamasını kullanır.
        /// </summary>
        public static bool ElementGear(Transform root, SoldierType t, TowerElement e)
        {
            if (root == null || e == TowerElement.None) return false;
            var gc = e == TowerElement.Fire ? new Color(1f, 0.45f, 0.1f) : e == TowerElement.Ice ? new Color(0.72f, 0.93f, 1f) : new Color(0.42f, 0.92f, 0.22f);
            var gear = VillageArt.Mat(gc, 0.9f, e == TowerElement.Ice ? 0.45f : 1.1f);
            bool any = false;
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name != "handslot.r" && tr.name != "handslot.l" && tr.name != "wing") continue;
                bool fx = false; // elde birden çok parça olsa da tek efekt
                foreach (var r in tr.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer) continue;
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = gear;
                    r.sharedMaterials = mats;
                    if (fx) continue;
                    fx = true;
                    FxKit.GearFx(r.transform, r.bounds.center, e, Mathf.Clamp(r.bounds.size.magnitude * 0.35f, 0.06f, 0.18f));
                    any = true;
                }
            }
            var mount = root.Find("mount"); // Atlı Kılıçlı: buz/ateş/zehir at; Ejderha Binicisi: elementli ejderha
            if (mount != null)
            {
                var mc = e == TowerElement.Fire ? new Color(0.45f, 0.1f, 0.04f) : e == TowerElement.Ice ? new Color(0.8f, 0.94f, 1f) : new Color(0.32f, 0.62f, 0.16f);
                Bounds b = default; bool hb = false;
                foreach (var r in mount.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer) continue;
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var c = mats[i] != null ? mats[i].color : Color.gray;
                        mats[i] = VillageArt.Mat(Color.Lerp(c, mc, 0.75f), e == TowerElement.Ice ? 0.9f : 0.3f, e == TowerElement.Fire ? 0.5f : 0.25f);
                    }
                    r.sharedMaterials = mats;
                    if (hb) b.Encapsulate(r.bounds); else { b = r.bounds; hb = true; }
                }
                if (hb) { FxKit.GearFx(mount, b.center, e, Mathf.Clamp(b.size.y * 0.5f, 0.15f, 0.5f)); any = true; }
            }
            return any;
        }

        /// <summary>Zehir elementli büyücünün attığı şişe: yeşil parlayan cam gövde, boyun, mantar tıpa.</summary>
        public static Transform PoisonFlask(Transform parent)
        {
            var g = VillageArt.Group(parent, "flask", Vector3.zero);
            VillageArt.Part(g, VillageArt.Shape.Ball, Vector3.zero, new Vector3(0.14f, 0.14f, 0.14f), VillageArt.Mat(new Color(0.4f, 0.95f, 0.25f), 0.95f, 0.9f));
            VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, 0.09f, 0f), new Vector3(0.05f, 0.04f, 0.05f), VillageArt.Mat(new Color(0.75f, 0.9f, 0.8f), 0.95f, 0.2f));
            VillageArt.Part(g, VillageArt.Shape.Box, new Vector3(0f, 0.14f, 0f), new Vector3(0.045f, 0.035f, 0.045f), VillageArt.Mat(new Color(0.5f, 0.33f, 0.18f)));
            return g;
        }

        public static Transform TryBuildSoldier(Transform parent, SoldierType t, int level)
        {
            if (!ModelLibrary.Available) return null;
            int L = Mathf.Clamp(level, 1, 30);
            if (t == SoldierType.Catapult)
            {
                var croot = VillageArt.Group(parent, t.ToString(), Vector3.zero);
                var c = ModelLibrary.Spawn(croot, "Kenney/Castle/siege-catapult", new Vector3(0.15f, 0.06f, 0f), 90f, 0.42f); // kullanıcı isteği: biraz büyük
                if (c == null) { Object.Destroy(croot.gameObject); return null; }
                Dress(c, "Siege", null);
                croot.gameObject.AddComponent<CatapultAnim>().Init(c);
                VillageArt.LevelEffectsPublic(croot, L, 1.7f, 0.58f);
                return croot;
            }
            if (t == SoldierType.Ram)
            {
                var rroot = VillageArt.Group(parent, t.ToString(), Vector3.zero);
                var r = ModelLibrary.Spawn(rroot, "Kenney/Castle/siege-ram", Vector3.zero, 90f, 0.4f);
                if (r == null) { Object.Destroy(rroot.gameObject); return null; }
                Dress(r, "Siege", null);
                rroot.gameObject.AddComponent<RamAnim>().Init(r);
                VillageArt.LevelEffectsPublic(rroot, L, 1.7f, 0.5f);
                return rroot;
            }
            if (t == SoldierType.Cavalry || t == SoldierType.DragonRider) return Mounted(parent, t, L);
            var look = LookOf(t, L);
            if (look.Model == null) return null;
            var root = VillageArt.Group(parent, t.ToString(), Vector3.zero);
            var body = Character(root, look, L, t == SoldierType.Fairy ? 0f : look.Height * 1.25f, t == SoldierType.Archer || t == SoldierType.Mage || t == SoldierType.Fairy || t == SoldierType.Crossbowman || t == SoldierType.Healer ? 0.3f : 0.45f);
            if (body == null) { Object.Destroy(root.gameObject); return null; }
            if (t == SoldierType.Goblin) Goblinize(root, body, look.Height);
            if (t == SoldierType.Healer) Shamanize(body, look.Height);
            Accessorize(body, t, look.Height);
            if (t == SoldierType.Swordsman) // uzun kılıç: bıçak daha uzun
            {
                var hand = ModelLibrary.FindDeep(body, "handslot.r");
                if (hand != null && hand.childCount > 0) hand.GetChild(hand.childCount - 1).localScale = new Vector3(1.25f, 1.5f, 1.25f);
            }
            if (t == SoldierType.Fairy) VillageArt.FairyWings(root, look.Height);
            VillageArt.LevelEffectsPublic(root, L, t == SoldierType.Giant ? 1.8f : 1f, look.Height * 1.05f);
            return root;
        }

        /// <summary>
        /// Lonca Askeri (approved #182): hiçbir askere benzemeyen tek karakter. Altın zırhlı, taçlı, sırtında lonca sancağı taşıyan iri şövalye;
        /// sınıfı yalnızca elindeki silahı değiştirir. Model yoksa sınıfın normal askeri çizilir.
        /// </summary>
        public static Transform BuildHero(Transform parent, SoldierType cls, int level)
        {
            var look = LookOf(cls, 30);
            if (cls == SoldierType.Shieldbearer) { look.Right = "sword_1handed"; look.Left = "shield_badge_color"; }
            else if (cls == SoldierType.Mage) { look.Right = "staff"; look.Left = "spellbook_open"; }
            look.Model = "Knight"; look.Height = 0.84f; look.Outfit = null;
            var root = VillageArt.Group(parent, "hero", Vector3.zero);
            var body = ModelLibrary.Available ? Character(root, look, level, look.Height * 1.25f, cls == SoldierType.Archer || cls == SoldierType.Mage ? 0.3f : 0.45f) : null;
            if (body == null) { Object.Destroy(root.gameObject); return VillageArt.BuildSoldier(parent, cls, level); }
            var gold = VillageArt.Mat(new Color(1f, 0.78f, 0.28f), 0.85f, 0.25f);
            var red = VillageArt.Mat(new Color(0.72f, 0.1f, 0.12f), 0.3f, 0.1f);
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.name.StartsWith("Knight_") || r.name.Contains("Head") && !r.name.Contains("Helmet")) continue; // silah ve yüz dokusu kalsın
                var m = r.name.Contains("Cape") ? red : r.name.Contains("Body") || r.name.Contains("Helmet") ? gold : null;
                if (m == null) { foreach (var q in r.materials) q.color *= new Color(1f, 0.88f, 0.6f); continue; }
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
            }
            float k = look.Height / 0.48f;
            var crown = On(body, "head", "crown");
            if (crown != null)
            {
                VillageArt.Part(crown, VillageArt.Shape.Cyl, new Vector3(0f, 0.19f, 0f) * k, new Vector3(0.17f, 0.022f, 0.17f) * k, gold);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f * Mathf.Deg2Rad;
                    VillageArt.Part(crown, VillageArt.Shape.Cone, new Vector3(Mathf.Sin(a) * 0.078f, i % 2 == 0 ? 0.225f : 0.213f, Mathf.Cos(a) * 0.078f) * k, new Vector3(0.035f, i % 2 == 0 ? 0.07f : 0.045f, 0.035f) * k, i % 2 == 0 ? gold : red);
                }
            }
            var flag = On(body, "chest", "guildFlag");
            if (flag != null) // sırtta sancak: direk, kumaş, altın uç
            {
                VillageArt.Part(flag, VillageArt.Shape.Cyl, new Vector3(0.06f, 0.2f, -0.11f) * k, new Vector3(0.014f, 0.54f, 0.014f) * k, VillageArt.Mat(new Color(0.42f, 0.27f, 0.13f)));
                VillageArt.Part(flag, VillageArt.Shape.Box, new Vector3(0.15f, 0.36f, -0.11f) * k, new Vector3(0.17f, 0.15f, 0.008f) * k, red);
                VillageArt.Part(flag, VillageArt.Shape.Box, new Vector3(0.15f, 0.285f, -0.11f) * k, new Vector3(0.17f, 0.016f, 0.01f) * k, gold);
                VillageArt.Part(flag, VillageArt.Shape.Ball, new Vector3(0.15f, 0.365f, -0.115f) * k, new Vector3(0.06f, 0.06f, 0.014f) * k, gold);
                VillageArt.Part(flag, VillageArt.Shape.Cone, new Vector3(0.06f, 0.49f, -0.11f) * k, new Vector3(0.035f, 0.055f, 0.035f) * k, gold);
            }
            VillageArt.LevelEffectsPublic(root, Mathf.Min(level, 19), 1.4f, look.Height * 1.1f); // hale yok: yerinde taç var
            return root;
        }

        /// <summary>
        /// Goblin görünümü (kullanıcı isteği 16.11.2026): yeşil deri (baş), yırtık kahverengi giysi, pelerin yok,
        /// sivri büyük kulaklar, iri burun, sarı gözler ve sırtta yağma çuvalı (depolara saldırır).
        /// </summary>
        private static void Goblinize(Transform root, Transform body, float h)
        {
            var skin = new Color(0.42f, 0.78f, 0.28f);
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("Cape")) { r.enabled = false; continue; }
                if (!r.name.StartsWith("Rogue_")) continue; // silahlar değil
                // KayKit dokusu goblin için fazla koyu: düz renkli malzeme (yeşil baş, kahverengi deri giysi)
                bool head = r.name.Contains("Head"), arm = r.name.Contains("Arm"), leg = r.name.Contains("Leg");
                var col = head ? skin : arm ? new Color(0.72f, 0.46f, 0.24f) : leg ? new Color(0.34f, 0.22f, 0.13f) : new Color(0.55f, 0.33f, 0.16f);
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = VillageArt.Mat(col);
                r.sharedMaterials = mats;
            }
            var g = On(body, "head", "goblinHead");
            if (g != null)
            {
                float k = h / 0.48f;
                var ear = VillageArt.Mat(skin);
                foreach (var sgn in new[] { -1f, 1f })
                {
                    VillageArt.Part(g, VillageArt.Shape.Cone, new Vector3(0.2f * sgn * k, 0.11f * k, -0.01f * k), new Vector3(0.07f * k, 0.2f * k, 0.04f * k), ear, new Vector3(10f, 0f, -75f * sgn));
                    VillageArt.Part(g, VillageArt.Shape.Ball, new Vector3(0.055f * sgn * k, 0.12f * k, 0.13f * k), Vector3.one * 0.04f * k, VillageArt.Mat(new Color(1f, 0.85f, 0.15f), 0.6f, 1.5f));
                }
                VillageArt.Part(g, VillageArt.Shape.Ball, new Vector3(0f, 0.075f * k, 0.15f * k), new Vector3(0.06f, 0.05f, 0.08f) * k, VillageArt.Mat(skin * 0.85f));
            }
            // sırtta çuval
            float s = h / 0.48f;
            VillageArt.Part(root, VillageArt.Shape.Ball, new Vector3(0f, h * 0.55f, -h * 0.2f), new Vector3(0.17f, 0.19f, 0.13f) * s, VillageArt.Mat(new Color(0.6f, 0.47f, 0.3f)));
            VillageArt.Part(root, VillageArt.Shape.Cyl, new Vector3(0f, h * 0.76f, -h * 0.2f), new Vector3(0.05f, 0.04f, 0.05f) * s, VillageArt.Mat(new Color(0.45f, 0.32f, 0.2f)));
            VillageArt.Part(root, VillageArt.Shape.Ball, new Vector3(0.05f * s, h * 0.8f, -h * 0.2f), Vector3.one * 0.035f * s, VillageArt.Mat(new Color(1f, 0.82f, 0.2f), 0.8f, 0.6f)); // taşan altın
        }

        /// <summary>
        /// Şifacı = şaman (kullanıcı isteği 27.11.2026 "shaman gibi giydir"): büyücü şapkası ve pelerini yok; deri/keten giysi,
        /// tüylü başlık bandı ve diş kolye.
        /// </summary>
        private static void Shamanize(Transform body, float h)
        {
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.name.StartsWith("Mage_")) continue; // asa değil
                if (r.name.Contains("Hat") || r.name.Contains("Cape")) { r.enabled = false; continue; }
                if (r.name.Contains("Head")) continue; // yüz dokusu kalsın
                var col = r.name.Contains("Arm") ? new Color(0.98f, 0.93f, 0.8f) : r.name.Contains("Leg") ? new Color(0.5f, 0.3f, 0.18f) : new Color(0.98f, 0.62f, 0.2f);
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = VillageArt.Mat(col);
                r.sharedMaterials = mats;
            }
            var g = On(body, "head", "shamanHead");
            if (g == null) return;
            float k = h / 0.48f;
            VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, 0.1f * k, -0.01f * k), new Vector3(0.2f, 0.03f, 0.19f) * k, VillageArt.Mat(new Color(0.7f, 0.2f, 0.15f))); // başlık bandı
            var fc = new[] { new Color(0.95f, 0.95f, 0.9f), new Color(0.2f, 0.55f, 0.75f), new Color(0.95f, 0.75f, 0.2f), new Color(0.2f, 0.55f, 0.75f), new Color(0.95f, 0.95f, 0.9f) };
            for (int i = 0; i < 5; i++) // arkaya yelpaze tüyler
            {
                float a = (i - 2) * 22f;
                VillageArt.Part(g, VillageArt.Shape.Capsule, new Vector3(Mathf.Sin(a * Mathf.Deg2Rad) * 0.06f * k, 0.2f * k, -0.07f * k), new Vector3(0.042f, 0.2f, 0.014f) * k, VillageArt.Mat(fc[i]), new Vector3(-15f, 0f, -a));
            }
            // diş kolye (boyun çevresi)
            for (int i = 0; i < 7; i++)
            {
                float a = (i - 3) * 22f * Mathf.Deg2Rad;
                VillageArt.Part(g, VillageArt.Shape.Cone, new Vector3(Mathf.Sin(a) * 0.065f * k, -0.1f * k, Mathf.Cos(a) * 0.055f * k), new Vector3(0.018f, 0.035f, 0.018f) * k, VillageArt.Mat(new Color(0.95f, 0.92f, 0.82f)), new Vector3(180f, 0f, 0f));
            }
        }

        /// <summary>KayKit karakteri: boy, silahlar, renk tonu, animasyon (ModelRig holder üstünde). Model yoksa null.</summary>
        private static Transform Character(Transform holder, Look look, int L, float stride, float impact = 0.45f)
        {
            var body = ModelLibrary.Spawn(holder, "KayKit/Characters/" + look.Model, Vector3.zero);
            if (body == null) return null;
            float h = ModelLibrary.WorldHeight(body);
            if (h > 0.001f) body.localScale *= look.Height * (1f + Mathf.Min(0.12f, (L - 1) * 0.004f)) / h;
            Attach(body, "handslot.r", W(look.Right), look.Grip);
            Attach(body, "handslot.l", W(look.Left), look.Grip);
            if (look.Outfit != null) Dress(body, look.Outfit, look.Model.Split('_')[0].ToLowerInvariant() + "_texture");

            // Legacy içe aktarım modele zaten bir Animation bileşeni koyar; ikincisi eklenemez (AddComponent null döner).
            var anim = body.GetComponent<Animation>();
            if (anim == null) anim = body.gameObject.AddComponent<Animation>();
            anim.playAutomatically = false;
            foreach (var f in AnimFiles)
                foreach (var clip in ModelLibrary.Clips(f))
                    if (clip != null && !clip.name.StartsWith("__preview__") && anim.GetClip(clip.name) == null) { clip.legacy = true; anim.AddClip(clip, clip.name); }
            holder.gameObject.AddComponent<ModelRig>().Setup(anim, look.Idle, look.Walk, look.Attack, stride * (1f + Mathf.Min(0.12f, (L - 1) * 0.004f)), impact, look.Reload);
            return body;
        }

        /// <summary>
        /// Quaternius FBX'lerinde kök kemik 100 kat ölçekli; Unity'nin hazır sınır kutusu gerçek görüntüyle uyuşmuyor
        /// (boy yanlış ölçülüyor, görünmez oluyor). Gerçek (pişirilmiş) mesh'ten sınır kutusunu yeniden kurar; dünya boyunu döner.
        /// </summary>
        private static float FixSkinnedBounds(Transform model, out float baseY)
        {
            // Kemiklerin dünya konumları gerçek görüntüyü izler; iskelet kutusuna mesh payı (%18) eklenir.
            float minY = float.MaxValue, maxY = float.MinValue;
            var all = new List<Vector3>();
            foreach (var sk in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var b in sk.bones)
                    if (b != null) { var w = b.position; all.Add(w); minY = Mathf.Min(minY, w.y); maxY = Mathf.Max(maxY, w.y); }
            baseY = 0f;
            if (all.Count < 2 || maxY <= minY) return ModelLibrary.WorldHeight(model);
            float pad = (maxY - minY) * 0.18f;
            foreach (var sk in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var tr = sk.transform;
                var lb = new Bounds(tr.InverseTransformPoint(all[0]), Vector3.zero);
                foreach (var w in all) lb.Encapsulate(tr.InverseTransformPoint(w));
                lb.Expand(lb.size.magnitude * 0.4f);
                sk.localBounds = lb;
            }
            baseY = minY - pad * 0.5f - model.position.y;
            return maxY - minY + pad;
        }

        /// <summary>Gömülü animasyonlu modelde adı belirli bir ekle biten klip (ör. "Armature|Run" için "|Run").</summary>
        private static string ClipEnding(Animation a, string suffix)
        {
            foreach (AnimationState st in a)
                if (st.name.EndsWith(suffix)) return st.name;
            return null;
        }

        /// <summary>
        /// Binekli askerler: Atlı Kılıçlı = Quaternius atı + şövalye, Ejderha Binicisi = Quaternius ejderhası + barbar.
        /// Binek yürür/uçar, binici saldırır; ikisi birlikte MultiRig ile sürülür.
        /// </summary>
        private static Transform Mounted(Transform parent, SoldierType t, int L)
        {
            bool dragon = t == SoldierType.DragonRider;
            var root = VillageArt.Group(parent, t.ToString(), Vector3.zero);
            var all = VillageArt.Group(root, "all", Vector3.zero); // binek + binici + eyer birlikte zıplar
            var mountHolder = VillageArt.Group(all, "mount", Vector3.zero);
            var mount = ModelLibrary.Spawn(mountHolder, dragon ? "Quaternius/Dragon" : "Quaternius/Horse", Vector3.zero, dragon ? DragonYaw : HorseYaw);
            if (mount == null) { Object.Destroy(root.gameObject); return null; }
            // Quaternius malzemelerini oyunun ortak (opak, aynı ışıklı) malzemesiyle değiştir; renk korunur.
            foreach (var r in mount.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var c = mats[i] != null ? mats[i].color : Color.gray; c.a = 1f;
                    // doğal renkler (approved #194): kızıl-kahve ejderha, kır at (yele ve toynak koyu kalır)
                    Color.RGBToHSV(c, out float ch, out _, out float cv);
                    if (dragon) c = ch > 0.08f && ch < 0.3f ? new Color(0.93f, 0.78f, 0.52f) : cv < 0.15f ? new Color(0.24f, 0.13f, 0.08f) : new Color(0.60f, 0.27f, 0.14f);
                    else if (cv > 0.25f) c = new Color(0.95f, 0.94f, 0.92f);
                    mats[i] = VillageArt.Mat(c);
                }
                r.sharedMaterials = mats;
            }
            float mh = FixSkinnedBounds(mount, out float baseY);
            float targetH = dragon ? 1.0f : 0.74f; // binicili: binek insan boyuna orantılı (kullanıcı isteği 27.11.2026 "boyları orantılı yap")
            float k = mh > 0.001f ? targetH * (1f + Mathf.Min(0.12f, (L - 1) * 0.004f)) / mh : 1f;
            mount.localScale *= k;
            mount.localPosition -= new Vector3(0f, baseY * k, 0f); // ayaklar yere
            var ma = mount.GetComponent<Animation>();
            if (ma != null)
            {
                ma.playAutomatically = false;
                string idle = ClipEnding(ma, dragon ? "_Flying" : "|Idle");
                string move = ClipEnding(ma, dragon ? "_Flying" : "|Run");
                string atk = dragon ? ClipEnding(ma, "_Attack") : null;
                if (idle != null && move != null) { var mr = mountHolder.gameObject.AddComponent<ModelRig>(); mr.Setup(ma, idle, move, atk, dragon ? 0f : targetH * 2.4f); mr.Body = all; mr.Height = targetH; }
            }

            var riderLook = dragon
                ? new Look { Model = "Barbarian", Right = "axe_1handed", Attack = "Melee_1H_Attack_Chop,Melee_1H_Attack_Slice_Horizontal", Idle = "Jump_Idle", Walk = "Jump_Idle", Height = 0.52f, Outfit = "DragonRider", Grip = 1.3f }
                : new Look { Model = "Knight", Right = "sword_1handed", Left = L >= 12 ? "shield_badge_color" : "shield_badge", Attack = "Melee_1H_Attack_Slice_Horizontal,Melee_1H_Attack_Chop", Idle = "Jump_Idle", Walk = "Jump_Idle", Height = 0.52f, Outfit = "Cavalry", Grip = 1.3f };
            var rider = VillageArt.Group(all, "rider", new Vector3(0f, (dragon ? DragonSeat : HorseSeat) * targetH, dragon ? DragonSeatZ : HorseSeatZ));
            var rb = Character(rider, riderLook, L, 0f);
            if (rb != null) Accessorize(rb, t, riderLook.Height);
            VillageArt.Part(all, VillageArt.Shape.Ball, new Vector3(0f, (dragon ? DragonSeat : HorseSeat) * targetH - 0.02f, dragon ? DragonSeatZ : HorseSeatZ), dragon ? new Vector3(0.2f, 0.08f, 0.24f) : new Vector3(0.26f, 0.12f, 0.34f), new Color(0.9f, 0.15f, 0.22f)); // eyer örtüsü
            root.gameObject.AddComponent<MultiRig>();
            root.gameObject.AddComponent<SoldierHeight>().Value = (dragon ? DragonSeat : HorseSeat) * targetH + 0.62f; // can çubuğu: binicinin başının üstü
            VillageArt.LevelEffectsPublic(root, L, 1.6f, targetH + 0.35f);
            return root;
        }

        // Binek yönü ve eyer konumu (bineğin boyuna oranla); oyunda bakılarak ayarlandı.
        private const float HorseYaw = 0f, DragonYaw = 0f;
        private const float HorseSeat = 0.45f, HorseSeatZ = -0.02f, DragonSeat = 0.48f, DragonSeatZ = 0f;

        private static readonly Dictionary<string, Material> outfits = new Dictionary<string, Material>();

        /// <summary>Kıyafet: aynı dokuyu kullanan parçaları (gövde + kendi silahı) askerin kendi renkleriyle giydirir. from null ise hepsi.</summary>
        internal static void Dress(Transform body, string outfit, string from)
        {
            if (!outfits.TryGetValue(outfit, out var m) || m == null)
            {
                var tex = Resources.Load<Texture2D>("ThirdParty/KayKit/Outfits/" + outfit);
                if (tex == null) return;
                outfits[outfit] = m = new Material(VillageArt.Mat(Color.white, 0.25f)) { name = "outfit_" + outfit, mainTexture = tex };
            }
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
                if (from == null || r.sharedMaterial != null && r.sharedMaterial.mainTexture != null && r.sharedMaterial.mainTexture.name == from) r.sharedMaterial = m;
        }

        /// <summary>Kemiğe bağlı süs grubu: içindeki parçalar dünya ölçüsünde verilir (kemiğin ölçeğine bölünür).</summary>
        private static Transform On(Transform body, string bone, string name)
        {
            var b = ModelLibrary.FindDeep(body, bone);
            if (b == null) return null;
            var g = new GameObject(name).transform; g.SetParent(b, false);
            var ls = b.lossyScale; g.localScale = new Vector3(1f / Mathf.Max(ls.x, 1e-5f), 1f / Mathf.Max(ls.y, 1e-5f), 1f / Mathf.Max(ls.z, 1e-5f));
            return g;
        }

        /// <summary>
        /// Her askere uzaktan tanınan bir siluet: tepelik, boynuz, tüylü şapka, miğfer, çiçek taç, gözlük, atkı, gerçek mızrak, fitilli bomba (approved #193).
        /// </summary>
        private static void Accessorize(Transform body, SoldierType t, float h)
        {
            float k = h / 0.48f;
            Material C(float r, float g, float b, float emit = 0f, float smooth = 0.3f) => VillageArt.Mat(new Color(r, g, b), smooth, emit);
            GameObject A(Transform g, VillageArt.Shape sh, Vector3 p, Vector3 size, Material m, Vector3 e = default) => VillageArt.Part(g, sh, p * k, size * k, m, e);
            void Hide(params string[] parts) { foreach (var r in body.GetComponentsInChildren<Renderer>(true)) foreach (var n in parts) if (r.name.EndsWith(n)) r.enabled = false; }
            Transform head = On(body, "head", "gear");
            if (head == null) return;
            var red = C(0.95f, 0.18f, 0.22f); var gold = C(1f, 0.78f, 0.25f, 0.15f, 0.85f); var ivory = C(1f, 0.95f, 0.82f);
            switch (t)
            {
                case SoldierType.Swordsman: // kırmızı tepelik
                case SoldierType.Cavalry:   // uzun beyaz sorguç
                    bool horse = t == SoldierType.Cavalry;
                    for (int i = 0; i < 6; i++)
                    {
                        float a = (-35f + i * 26f) * Mathf.Deg2Rad;
                        A(head, VillageArt.Shape.Ball, new Vector3(0f, 0.1f + Mathf.Cos(a) * 0.165f, -Mathf.Sin(a) * 0.165f), new Vector3(0.045f, 0.09f, 0.075f) * (horse ? 1.15f : 1f), horse ? ivory : red, new Vector3(-a * Mathf.Rad2Deg, 0f, 0f));
                    }
                    break;
                case SoldierType.Shieldbearer: // fildişi boynuzlar
                    foreach (var sx in new[] { -1f, 1f })
                    {
                        A(head, VillageArt.Shape.Ball, new Vector3(sx * 0.13f, 0.16f, 0f), Vector3.one * 0.065f, gold);
                        A(head, VillageArt.Shape.Cone, new Vector3(sx * 0.185f, 0.225f, 0f), new Vector3(0.06f, 0.17f, 0.06f), ivory, new Vector3(0f, 0f, -sx * 38f));
                    }
                    break;
                case SoldierType.Archer: // tüylü avcı şapkası
                    var hat = VillageArt.Group(head, "hat", new Vector3(0f, 0.185f, 0f) * k); hat.localRotation = Quaternion.Euler(-10f, 0f, 6f);
                    var cloth = C(0.16f, 0.62f, 0.28f);
                    A(hat, VillageArt.Shape.Ball, Vector3.zero, new Vector3(0.29f, 0.045f, 0.36f), cloth);
                    A(hat, VillageArt.Shape.Ball, new Vector3(0f, 0.04f, -0.01f), new Vector3(0.21f, 0.15f, 0.23f), cloth);
                    A(hat, VillageArt.Shape.Cyl, new Vector3(0f, 0.025f, -0.01f), new Vector3(0.225f, 0.022f, 0.235f), C(0.45f, 0.26f, 0.14f));
                    A(hat, VillageArt.Shape.Ball, new Vector3(0.105f, 0.09f, -0.09f), new Vector3(0.018f, 0.27f, 0.075f), red, new Vector3(-52f, 0f, -12f)); // yana yatık tüy
                    break;
                case SoldierType.Crossbowman: // geniş kenarlı çelik miğfer
                    var steel = C(0.66f, 0.69f, 0.74f, 0f, 0.8f);
                    A(head, VillageArt.Shape.Cyl, new Vector3(0f, 0.155f, 0f), new Vector3(0.36f, 0.018f, 0.36f), steel);
                    A(head, VillageArt.Shape.Ball, new Vector3(0f, 0.16f, 0f), new Vector3(0.25f, 0.2f, 0.25f), steel);
                    A(head, VillageArt.Shape.Box, new Vector3(0f, 0.2f, 0f), new Vector3(0.03f, 0.13f, 0.262f), gold);
                    break;
                case SoldierType.Fairy: // şapkasız, çiçek taç
                    Hide("Hat", "Cape");
                    var fl = new[] { C(1f, 0.95f, 0.4f, 0.4f), C(1f, 0.45f, 0.7f, 0.3f), C(1f, 1f, 1f, 0.3f) };
                    for (int i = 0; i < 9; i++) { float a = i * 40f * Mathf.Deg2Rad; A(head, VillageArt.Shape.Ball, new Vector3(Mathf.Sin(a) * 0.135f, 0.2f, Mathf.Cos(a) * 0.135f), Vector3.one * 0.062f, fl[i % 3]); }
                    break;
                case SoldierType.Assassin: // parlayan gözler, uçuşan kızıl atkı
                    foreach (var sx in new[] { -1f, 1f }) A(head, VillageArt.Shape.Ball, new Vector3(sx * 0.05f, 0.112f, 0.125f), new Vector3(0.045f, 0.022f, 0.02f), C(1f, 0.28f, 0.12f, 1.8f), new Vector3(0f, 0f, sx * 14f));
                    var chest = On(body, "chest", "scarf");
                    if (chest != null) foreach (var sx in new[] { -1f, 1f })
                        {
                            var tail = VillageArt.Group(chest, "tail", new Vector3(sx * 0.035f, 0.1f, -0.1f) * k); tail.localRotation = Quaternion.Euler(35f, 0f, sx * 10f);
                            A(tail, VillageArt.Shape.Box, new Vector3(0f, -0.13f, 0f), new Vector3(0.055f, 0.27f, 0.012f), red);
                            VillageArt.Animate(tail.gameObject, ArtMotion.Kind.Sway, 5f, 13f, sx);
                        }
                    break;
                case SoldierType.Spearman: // gerçek mızrak: uzun sap, çelik uç, kırmızı püskül
                    var spear = On(body, "handslot.r", "spear");
                    if (spear == null) break;
                    A(spear, VillageArt.Shape.Pyramid, new Vector3(0f, 0.53f, 0f), new Vector3(0.07f, 0.17f, 0.035f), C(0.85f, 0.92f, 1f, 0.1f, 0.9f));
                    A(spear, VillageArt.Shape.Cyl, new Vector3(0f, 0.1f, 0f), new Vector3(0.028f, 0.74f, 0.028f), C(0.62f, 0.38f, 0.2f));
                    A(spear, VillageArt.Shape.Cyl, new Vector3(0f, 0.44f, 0f), new Vector3(0.045f, 0.03f, 0.045f), gold);
                    A(spear, VillageArt.Shape.Cone, new Vector3(0f, 0.38f, 0f), new Vector3(0.085f, 0.1f, 0.085f), red);
                    break;
                case SoldierType.Bomber: // koruyucu gözlük, sırtta fıçı, elde fitili yanan bomba
                    Hide("BearHat");
                    A(head, VillageArt.Shape.Cyl, new Vector3(0f, 0.135f, 0f), new Vector3(0.262f, 0.028f, 0.262f), C(0.3f, 0.17f, 0.1f));
                    foreach (var sx in new[] { -1f, 1f })
                    {
                        A(head, VillageArt.Shape.Cyl, new Vector3(sx * 0.055f, 0.135f, 0.128f), new Vector3(0.09f, 0.03f, 0.09f), gold, new Vector3(90f, 0f, 0f));
                        A(head, VillageArt.Shape.Cyl, new Vector3(sx * 0.055f, 0.135f, 0.138f), new Vector3(0.066f, 0.03f, 0.066f), C(0.35f, 0.9f, 1f, 0.5f, 0.95f), new Vector3(90f, 0f, 0f));
                    }
                    var back = On(body, "chest", "keg");
                    if (back != null) MedievalArt.M(back, "barrel", new Vector3(0f, -0.09f, -0.17f) * k, 0f, 0.95f * k, "red");
                    var bomb = On(body, "handslot.r", "bomb");
                    if (bomb == null) break;
                    A(bomb, VillageArt.Shape.Ball, new Vector3(0f, 0.05f, 0f), Vector3.one * 0.2f, C(0.13f, 0.12f, 0.2f, 0f, 0.9f));
                    A(bomb, VillageArt.Shape.Cyl, new Vector3(0f, 0.15f, 0f), new Vector3(0.06f, 0.035f, 0.06f), gold);
                    A(bomb, VillageArt.Shape.Cyl, new Vector3(0.012f, 0.19f, 0f), new Vector3(0.016f, 0.06f, 0.016f), ivory, new Vector3(0f, 0f, -20f));
                    VillageArt.Animate(A(bomb, VillageArt.Shape.Ball, new Vector3(0.025f, 0.225f, 0f), Vector3.one * 0.055f, C(1f, 0.7f, 0.2f, 3f)), ArtMotion.Kind.Bob, 22f, 0.008f);
                    break;
            }
        }

        private static void Attach(Transform body, string bone, string path, float scale = 1f)
        {
            if (path == null) return;
            var b = ModelLibrary.FindDeep(body, bone);
            if (b == null) return;
            var w = ModelLibrary.Spawn(b, path, Vector3.zero);
            if (w != null) { w.localRotation = Quaternion.identity; w.localScale = Vector3.one * (scale > 0f ? scale : 1f); }
        }

        // ---------- Binalar ----------
        private static GameObject P(Transform g, VillageArt.Shape sh, Vector3 pos, Vector3 size, Color c, Vector3 e = default) => VillageArt.Part(g, sh, pos, size, c, e);
        private static GameObject PM(Transform g, VillageArt.Shape sh, Vector3 pos, Vector3 size, Material m, Vector3 e = default) => VillageArt.Part(g, sh, pos, size, m, e);

        /// <summary>Yeni pakette karşılığı olmayan tek bina (Demir Deposu) burada parçalardan kurulur; diğerleri MedievalArt.</summary>
        public static Transform TryBuildBuilding(Transform parent, BuildingType t, int level, int seed, Vector3 pos)
        {
            var med = MedievalArt.TryBuilding(parent, t, level, seed, pos);
            if (med != null || t != BuildingType.IronDepot) return med;
            int tier = VillageArt.Tier(level);
            var g = VillageArt.Group(parent, t.ToString(), pos);
            // Demir deposu (kullanıcı isteği 27.11.2026 "eve benzemesin, demirlerin olduğu bir depo"): oluklu sac çatılı
            // açık çelik hangar; içinde demir çubuk dolu raflar, askıda sallanan külçe demeti; önde I-kirişler,
            // külçe piramidi ve demir bantlı sandıklar
            var steelDark = VillageArt.Mat(new Color(0.22f, 0.23f, 0.27f), 0.7f);
            var sheet = VillageArt.Mat(new Color(0.5f, 0.55f, 0.62f), 0.75f);
            var bar = VillageArt.Mat(new Color(0.62f, 0.66f, 0.74f), 0.9f, 0.1f);
            float roofY = 0.5f + tier * 0.02f;
            foreach (var x in new[] { -0.4f, 0.4f })
                foreach (var z in new[] { -0.06f, 0.38f })
                {
                    float hh = roofY + (z > 0 ? 0.03f : -0.03f);
                    PM(g, VillageArt.Shape.Box, new Vector3(x, hh * 0.5f, z), new Vector3(0.04f, hh, 0.04f), steelDark);
                }
            PM(g, VillageArt.Shape.Box, new Vector3(0f, roofY, 0.16f), new Vector3(0.9f, 0.025f, 0.54f), sheet, new Vector3(-8f, 0f, 0f)); // sac çatı
            for (int i = 0; i < 8; i++) // oluklar
                PM(g, VillageArt.Shape.Box, new Vector3(-0.39f + i * 0.111f, roofY + 0.016f, 0.16f), new Vector3(0.018f, 0.012f, 0.54f), steelDark, new Vector3(-8f, 0f, 0f));
            PM(g, VillageArt.Shape.Box, new Vector3(0f, roofY * 0.5f, 0.4f), new Vector3(0.8f, roofY, 0.025f), sheet); // arka sac duvar
            foreach (var x in new[] { -0.41f, 0.41f }) PM(g, VillageArt.Shape.Box, new Vector3(x, 0.11f, 0.17f), new Vector3(0.025f, 0.22f, 0.44f), sheet); // yan alçak duvarlar
            // raflar: dikmeler + 3 raf; dolu raf sayısı seviyeyle artar
            foreach (var x in new[] { -0.34f, 0f, 0.34f }) PM(g, VillageArt.Shape.Box, new Vector3(x, 0.21f, 0.27f), new Vector3(0.03f, 0.42f, 0.14f), steelDark);
            int filled = 1 + Mathf.Min(2, tier);
            for (int l = 0; l < 3; l++)
            {
                float sy = 0.1f + l * 0.12f;
                P(g, VillageArt.Shape.Box, new Vector3(0f, sy, 0.27f), new Vector3(0.7f, 0.015f, 0.15f), VillageArt.WoodDark);
                if (l >= filled) continue;
                foreach (var cx in new[] { -0.17f, 0.17f })
                    for (int k = 0; k < 5; k++) // yatık demir çubuklar
                        PM(g, VillageArt.Shape.Cyl, new Vector3(cx, sy + 0.02f + (k / 3) * 0.024f, 0.22f + (k % 3) * 0.045f + (k / 3) * 0.02f), new Vector3(0.024f, 0.15f, 0.024f), bar, new Vector3(0f, 0f, 90f));
            }
            // çatıdan sarkan zincir + külçe demeti
            var hoist = VillageArt.Group(g, "hoist", new Vector3(-0.05f, roofY - 0.04f, 0.02f));
            PM(hoist, VillageArt.Shape.Cyl, new Vector3(0f, -0.1f, 0f), new Vector3(0.008f, 0.2f, 0.008f), steelDark);
            for (int k = 0; k < 3; k++) PM(hoist, VillageArt.Shape.Box, new Vector3(0f, -0.22f - k * 0.03f, 0f), new Vector3(0.12f, 0.025f, 0.06f), bar);
            VillageArt.Animate(hoist.gameObject, ArtMotion.Kind.Sway, 1.1f, 0.05f, seed);
            // önde I-kirişler
            for (int k = 0; k < 2 + Mathf.Min(1, tier / 2); k++)
            {
                var c = new Vector3(-0.02f, 0.02f + k * 0.045f, -0.2f + (k % 2) * 0.02f);
                PM(g, VillageArt.Shape.Box, c, new Vector3(0.42f, 0.008f, 0.06f), steelDark);
                PM(g, VillageArt.Shape.Box, c + new Vector3(0f, 0.02f, 0f), new Vector3(0.42f, 0.035f, 0.012f), steelDark);
                PM(g, VillageArt.Shape.Box, c + new Vector3(0f, 0.04f, 0f), new Vector3(0.42f, 0.008f, 0.06f), steelDark);
            }
            // külçe piramidi
            int rows = 2 + Mathf.Min(2, tier);
            for (int r = 0; r < rows; r++)
                for (int k = 0; k < rows - r; k++)
                    PM(g, VillageArt.Shape.Box, new Vector3(0.3f, 0.02f + r * 0.035f, -0.34f + (k - (rows - r - 1) * 0.5f) * 0.07f), new Vector3(0.12f, 0.03f, 0.06f), bar);
            // demir bantlı sandıklar, üstlerinde külçe
            int crates = tier >= 2 ? 2 : 1;
            for (int i = 0; i < crates; i++)
            {
                var cp = new Vector3(-0.32f, 0f, -0.32f + i * 0.15f);
                P(g, VillageArt.Shape.Box, cp + new Vector3(0f, 0.06f, 0f), new Vector3(0.13f, 0.12f, 0.13f), VillageArt.Wood);
                foreach (var hy in new[] { 0.025f, 0.095f }) PM(g, VillageArt.Shape.Box, cp + new Vector3(0f, hy, 0f), new Vector3(0.135f, 0.012f, 0.135f), steelDark);
                PM(g, VillageArt.Shape.Box, cp + new Vector3(0f, 0.135f, 0f), new Vector3(0.1f, 0.025f, 0.05f), bar);
            }
            VillageArt.EmbellishPublic(g, tier, seed);
            return g;
        }

        // ---------- Kuleler ----------
        /// <summary>
        /// Elementli Okçu Kulesi (kullanıcı isteği 26.11.2026): her element kendine özgü taş rengi ve tepe:
        /// Ok = balista + altın sancak, Ateş = demir mangal + kor çatlakları, Buz = buz taç + süzülen kristal + sarkıtlar,
        /// Zehir = kazan + yeşil sıvı + damlalar, Büyü = süzülen kristal + dönen rün halkası, Şimşek = bakır bobin + parlak küre.
        /// top: tepe efektinin dünya konumu (FxKit.TowerIdle). Elementsizde null döner (normal Okçu Kulesi çizilir).
        /// </summary>
        public static Transform TryBuildElementTower(Transform parent, TowerElement e, int level, bool damaged, Vector3 pos, out Vector3 top)
        {
            top = pos + new Vector3(0f, 1.6f, 0f);
            if (!ModelLibrary.Available || e == TowerElement.None) return null;
            int tier = VillageArt.Tier(level);
            var root = VillageArt.Group(parent, "Tower_" + e, pos);
            var g = VillageArt.Group(root, "model", Vector3.zero, 0f, 0.5f);
            if (!MedievalArt.ElementShaft(root, e, tier, damaged, out float shaftTop)) { Object.Destroy(root.gameObject); return null; }
            float y = shaftTop * 2f; // g yarım ölçekli
            Material M(Color c, float emit = 0f, float smooth = 0.6f) => VillageArt.Mat(c, smooth, emit);
            var iron = M(new Color(0.2f, 0.2f, 0.23f), 0f, 0.5f);
            var copper = M(new Color(0.78f, 0.45f, 0.25f), 0.15f, 0.85f);
            var gold = M(VillageArt.GoldC, 0.25f, 0.85f);
            float crown; // tepe efektinin model-uzayı yüksekliği
            switch (e)
            {
                case TowerElement.Arrow:
                    var bow = VillageArt.Group(g, "bigBow", new Vector3(0f, y + 0.72f, 0f), 45f); // dev yay ve ok: işareti uzaktan okunur
                    ModelLibrary.Spawn(bow, "KayKit/Weapons/bow_withString", Vector3.zero, 0f, 1.15f);
                    ModelLibrary.Spawn(bow, "KayKit/Weapons/arrow_bow", Vector3.zero, 0f, 1.15f);
                    VillageArt.Animate(bow.gameObject, ArtMotion.Kind.Bob, 2f, 0.04f);
                    foreach (var qx in new[] { -0.32f, 0.32f }) MedievalArt.M(g, "bucket_arrows", new Vector3(qx, y, 0f), 0f, 1.7f);
                    crown = y + 0.5f;
                    break;
                case TowerElement.Fire:
                    // kor çatlakları (dört yüzde parlayan dikey yarıklar)
                    var lava = M(new Color(1f, 0.45f, 0.08f), 2.2f, 0.9f);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i * Mathf.PI * 0.5f; // dört yüzün ortası
                        VillageArt.Part(g, VillageArt.Shape.Box, new Vector3(Mathf.Cos(a) * 0.505f, 0.5f + (i % 2) * 0.35f, Mathf.Sin(a) * 0.505f), new Vector3(0.05f, 0.42f, 0.05f), lava, new Vector3(0f, -a * Mathf.Rad2Deg, (i % 2 == 0 ? 10f : -8f)));
                    }
                    // mangal: üç demir ayak, kase, kor
                    for (int i = 0; i < 3; i++)
                    {
                        float a = i * 2.094f;
                        VillageArt.Part(g, VillageArt.Shape.Box, new Vector3(Mathf.Cos(a) * 0.2f, y + 0.12f, Mathf.Sin(a) * 0.2f), new Vector3(0.05f, 0.26f, 0.05f), iron, new Vector3(Mathf.Sin(a) * 15f, 0f, -Mathf.Cos(a) * 15f));
                    }
                    VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, y + 0.3f, 0f), new Vector3(0.55f, 0.1f, 0.55f), iron);
                    VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, y + 0.36f, 0f), new Vector3(0.45f, 0.03f, 0.45f), M(new Color(1f, 0.55f, 0.12f), 3f, 0.9f));
                    crown = y + 0.4f;
                    break;
                case TowerElement.Ice:
                    var ice = M(new Color(0.65f, 0.9f, 1f), 0.6f, 0.95f);
                    for (int i = 0; i < 5 + tier; i++) // buz taç
                    {
                        float a = i * Mathf.PI * 2f / (5 + tier);
                        VillageArt.Part(g, VillageArt.Shape.Cone, new Vector3(Mathf.Cos(a) * 0.36f, y + 0.22f, Mathf.Sin(a) * 0.36f), new Vector3(0.12f, 0.45f + (i % 2) * 0.15f, 0.12f), ice, new Vector3(Mathf.Sin(a) * 14f, 0f, -Mathf.Cos(a) * 14f));
                    }
                    for (int i = 0; i < 8; i++) // sarkıtlar
                    {
                        float a = i * Mathf.PI * 0.25f + 0.2f;
                        VillageArt.Part(g, VillageArt.Shape.Cone, new Vector3(Mathf.Cos(a) * 0.52f, y - 0.12f, Mathf.Sin(a) * 0.52f), new Vector3(0.06f, 0.2f + (i % 3) * 0.06f, 0.06f), ice, new Vector3(180f, 0f, 0f));
                    }
                    var crystal = VillageArt.Group(g, "crystal", new Vector3(0f, y + 0.75f, 0f));
                    var crystalMat = M(new Color(0.7f, 0.95f, 1f), 1.0f, 0.95f);
                    VillageArt.Part(crystal, VillageArt.Shape.Pyramid, new Vector3(0f, 0.14f, 0f), new Vector3(0.22f, 0.28f, 0.22f), crystalMat);
                    VillageArt.Part(crystal, VillageArt.Shape.Pyramid, new Vector3(0f, -0.14f, 0f), new Vector3(0.22f, 0.28f, 0.22f), crystalMat, new Vector3(180f, 0f, 0f));
                    VillageArt.Animate(crystal.gameObject, ArtMotion.Kind.Spin, 1.2f);
                    crown = y + 0.75f;
                    break;
                case TowerElement.Poison:
                    var slime = M(new Color(0.45f, 0.95f, 0.2f), 1.6f, 0.95f);
                    // kazan: gövde, ağız halkası, yeşil sıvı
                    VillageArt.Part(g, VillageArt.Shape.Ball, new Vector3(0f, y + 0.22f, 0f), new Vector3(0.58f, 0.44f, 0.58f), iron);
                    VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, y + 0.4f, 0f), new Vector3(0.5f, 0.05f, 0.5f), iron);
                    VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, y + 0.42f, 0f), new Vector3(0.42f, 0.03f, 0.42f), slime);
                    for (int i = 0; i < 6; i++) // duvardan süzülen zehir damlaları
                    {
                        float a = i * 1.047f + 0.3f;
                        VillageArt.Part(g, VillageArt.Shape.Box, new Vector3(Mathf.Cos(a) * 0.49f, y - 0.25f - (i % 3) * 0.15f, Mathf.Sin(a) * 0.49f), new Vector3(0.05f, 0.3f + (i % 2) * 0.2f, 0.05f), slime, new Vector3(0f, -a * Mathf.Rad2Deg, 0f));
                    }
                    crown = y + 0.45f;
                    break;
                case TowerElement.Magic:
                    var arcane = M(new Color(0.95f, 0.14f, 0.16f), 0.9f, 0.7f);
                    var gem = VillageArt.Group(g, "gem", new Vector3(0f, y + 0.8f, 0f));
                    VillageArt.Part(gem, VillageArt.Shape.Pyramid, new Vector3(0f, 0.17f, 0f), new Vector3(0.28f, 0.34f, 0.28f), arcane);
                    VillageArt.Part(gem, VillageArt.Shape.Pyramid, new Vector3(0f, -0.17f, 0f), new Vector3(0.28f, 0.34f, 0.28f), arcane, new Vector3(180f, 0f, 0f));
                    VillageArt.Animate(gem.gameObject, ArtMotion.Kind.Spin, 1.6f);
                    var runes = VillageArt.Group(g, "runes", new Vector3(0f, y + 0.8f, 0f));
                    var runeMat = M(new Color(1f, 0.38f, 0.30f), 1.1f, 0.7f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI * 0.25f;
                        VillageArt.Part(runes, VillageArt.Shape.Box, new Vector3(Mathf.Cos(a) * 0.48f, 0f, Mathf.Sin(a) * 0.48f), new Vector3(0.1f, 0.14f, 0.03f), runeMat, new Vector3(0f, -a * Mathf.Rad2Deg + 90f, 0f));
                    }
                    VillageArt.Animate(runes.gameObject, ArtMotion.Kind.Spin, -0.8f);
                    for (int i = 0; i < 6; i++) // tepe sivri uçları
                    {
                        float a = i * 1.047f;
                        VillageArt.Part(g, VillageArt.Shape.Cone, new Vector3(Mathf.Cos(a) * 0.42f, y + 0.12f, Mathf.Sin(a) * 0.42f), new Vector3(0.08f, 0.25f, 0.08f), gold);
                    }
                    crown = y + 0.8f;
                    break;
                case TowerElement.Ballista:
                {
                    // Balista Kulesi (kullanıcı isteği 27.11.2026): kare taş kule, demir döner tabla üstünde hedefe dönen dev balista;
                    // atışta kollar ileri fırlar, gövde geri teper, sonra kollar gerilir ve yeni ok yerleşir (BallistaAim)
                    var wood = M(VillageArt.Wood, 0f, 0.3f);
                    var woodD = M(VillageArt.WoodDark, 0f, 0.3f);
                    VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, y + 0.04f, 0f), new Vector3(0.75f, 0.08f, 0.75f), iron); // döner tabla
                    var aim = VillageArt.Group(g, "ballista", new Vector3(0f, y + 0.08f, 0f), 0f, 1.3f);
                    var body = VillageArt.Group(aim, "body", Vector3.zero);
                    VillageArt.Part(body, VillageArt.Shape.Box, new Vector3(0f, 0.12f, 0f), new Vector3(0.18f, 0.24f, 0.18f), woodD);           // ayak
                    VillageArt.Part(body, VillageArt.Shape.Box, new Vector3(0f, 0.29f, 0.05f), new Vector3(0.15f, 0.09f, 1.05f), wood);          // kundak
                    VillageArt.Part(body, VillageArt.Shape.Box, new Vector3(0f, 0.338f, 0.05f), new Vector3(0.045f, 0.012f, 1f), iron);          // ok oluğu
                    VillageArt.Part(body, VillageArt.Shape.Box, new Vector3(0f, 0.29f, 0.5f), new Vector3(0.26f, 0.13f, 0.11f), iron);           // yay yuvası
                    VillageArt.Part(body, VillageArt.Shape.Cyl, new Vector3(0f, 0.29f, -0.44f), new Vector3(0.09f, 0.32f, 0.09f), iron, new Vector3(0f, 0f, 90f)); // vinç
                    foreach (var sx in new[] { -1f, 1f }) VillageArt.Part(body, VillageArt.Shape.Box, new Vector3(sx * 0.17f, 0.24f, -0.44f), new Vector3(0.025f, 0.12f, 0.025f), woodD); // vinç kolu
                    var arms = new Transform[2];
                    for (int k = 0; k < 2; k++)
                    {
                        float sx = k == 0 ? -1f : 1f;
                        arms[k] = VillageArt.Group(body, k == 0 ? "armL" : "armR", new Vector3(sx * 0.11f, 0.3f, 0.48f));
                        VillageArt.Part(arms[k], VillageArt.Shape.Box, new Vector3(sx * 0.23f, 0f, 0f), new Vector3(0.46f, 0.055f, 0.065f), woodD);
                        VillageArt.Part(arms[k], VillageArt.Shape.Ball, new Vector3(sx * 0.46f, 0f, 0f), Vector3.one * 0.07f, iron);
                    }
                    var str = VillageArt.Part(body, VillageArt.Shape.Box, new Vector3(0f, 0.3f, 0.3f), new Vector3(1f, 0.014f, 0.014f), new Color(0.92f, 0.88f, 0.78f));
                    var bolt = VillageArt.Group(body, "bolt", new Vector3(0f, 0.36f, 0.12f));
                    VillageArt.Part(bolt, VillageArt.Shape.Cyl, Vector3.zero, new Vector3(0.035f, 0.72f, 0.035f), VillageArt.WoodLight, new Vector3(90f, 0f, 0f));
                    VillageArt.Part(bolt, VillageArt.Shape.Cone, new Vector3(0f, 0f, 0.4f), new Vector3(0.07f, 0.12f, 0.07f), iron, new Vector3(90f, 0f, 0f));
                    foreach (var a in new[] { 0f, 90f }) VillageArt.Part(bolt, VillageArt.Shape.Box, new Vector3(0f, 0f, -0.31f), new Vector3(0.1f, 0.004f, 0.1f), VillageArt.RoofRed, new Vector3(0f, 0f, a)); // tüyler
                    var ba = aim.gameObject.AddComponent<BallistaAim>();
                    ba.Body = body; ba.ArmL = arms[0]; ba.ArmR = arms[1]; ba.StringT = str.transform; ba.Bolt = bolt;
                    crown = y + 0.55f;
                    break;
                }
                default: // Şimşek
                    VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, y + 0.45f, 0f), new Vector3(0.09f, 0.9f, 0.09f), copper);
                    for (int i = 0; i < 4; i++) // bobin halkaları (yukarı doğru küçülür)
                        VillageArt.Part(g, VillageArt.Shape.Cyl, new Vector3(0f, y + 0.18f + i * 0.2f, 0f), new Vector3(0.5f - i * 0.09f, 0.05f, 0.5f - i * 0.09f), copper);
                    var orb = VillageArt.Part(g, VillageArt.Shape.Ball, new Vector3(0f, y + 1.02f, 0f), new Vector3(0.3f, 0.3f, 0.3f), M(new Color(0.7f, 0.85f, 1f), 1.4f, 0.95f));
                    VillageArt.Animate(orb, ArtMotion.Kind.Bob, 4f, 0.03f);
                    crown = y + 1.02f;
                    break;
            }
            top = pos + new Vector3(0f, crown * 0.5f, 0f);
            return root;
        }
    }
}
