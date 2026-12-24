using System.Collections.Generic;
using GameCore.Combat;
using UnityEngine;

namespace GameClient
{
    /// <summary>
    /// Savaş hissi (yalnızca görsel; kullanıcı isteği 27.11.2026): kamera sarsıntısı, uçan yazılar (yapı hasarı, "YIKILDI",
    /// yıldız eşikleri), askerin devrilerek ölmesi, yapının çökmesi (toz + moloz), ateş eden kulenin geri tepmesi, zafer kutlaması.
    /// </summary>
    public sealed partial class VillageBootstrap
    {
        // ---------- kamera sarsıntısı ----------
        private float shakeAmp, shakeUntil, shakeDur = 0.01f;

        private void Shake(float amp, float dur)
        {
            if (Time.time < shakeUntil && amp < shakeAmp) return; // daha güçlü sarsıntıyı ezme
            shakeAmp = amp; shakeDur = dur; shakeUntil = Time.time + dur;
        }

        private Vector3 ShakeOffset()
        {
            if (Time.time >= shakeUntil) return Vector3.zero;
            float k = (shakeUntil - Time.time) / shakeDur;
            float t = Time.time * 47f;
            return new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (2f * shakeAmp * k);
        }

        /// <summary>Önemli düğmenin üstünden 3 saniyede bir geçen ışık (göz ilk oraya gitsin).</summary>
        private static void Shine(Rect r)
        {
            if (Event.current.type != EventType.Repaint) return;
            float k = Time.unscaledTime % 3f / 0.7f;
            if (k > 1f) return;
            GUI.BeginGroup(new Rect(r.x + 3f, r.y + 3f, r.width - 6f, r.height - 8f));
            var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, 0.38f * old.a * Mathf.Sin(k * Mathf.PI));
            GUI.DrawTexture(new Rect(Mathf.Lerp(-r.height * 1.5f, r.width, k), -r.height * 0.3f, r.height * 1.5f, r.height * 1.6f), FxKit.Glow, ScaleMode.StretchToFill, true);
            GUI.color = old;
            GUI.EndGroup();
        }

        // ---------- uçan yazılar ----------
        private sealed class FloatText { public Vector3 World; public string Text; public Color Col; public float T0, Dur, Size; public bool Screen; }
        private readonly List<FloatText> floatTexts = new List<FloatText>();

        private void PopText(Vector3 world, string text, Color col, float size = 18f, float dur = 1.1f)
        {
            if (floatTexts.Count > 40) floatTexts.RemoveAt(0);
            floatTexts.Add(new FloatText { World = world, Text = text, Col = col, T0 = Time.time, Dur = dur, Size = size });
        }

        /// <summary>Ekranın ortasında büyük duyuru (yıldız, zafer).</summary>
        private void Banner(string text, Color col)
        {
            floatTexts.Add(new FloatText { Text = text, Col = col, T0 = Time.time, Dur = 1.8f, Size = 34f, Screen = true });
        }

        private void DrawFloatTexts(float w, float h)
        {
            DrawFlyers();
            var st = new GUIStyle(UiTheme.Title) { alignment = TextAnchor.MiddleCenter, richText = true };
            for (int i = floatTexts.Count - 1; i >= 0; i--)
            {
                var f = floatTexts[i];
                float k = (Time.time - f.T0) / f.Dur;
                if (k >= 1f) { floatTexts.RemoveAt(i); continue; }
                Vector2 gp;
                if (f.Screen) gp = new Vector2(w * 0.5f, h * 0.32f - k * 20f);
                else
                {
                    var sp = cam.WorldToScreenPoint(f.World + Vector3.up * (k * 0.6f));
                    if (sp.z < 0f) continue;
                    gp = ScreenToGui(sp);
                }
                float pop = k < 0.12f ? Mathf.Lerp(0.5f, 1.15f, k / 0.12f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((k - 0.12f) / 0.15f));
                st.fontSize = Mathf.RoundToInt(f.Size * pop);
                float a = k < 0.75f ? 1f : 1f - (k - 0.75f) / 0.25f;
                var r = new Rect(gp.x - 260f, gp.y - 25f, 520f, 50f);
                if (sim == null && !f.Screen) // köyde binaların üstünde okunsun diye koyu çerçeveli; savaşta sayı çok, tek gölge yeter
                {
                    var gc = GUI.color; GUI.color = new Color(gc.r, gc.g, gc.b, gc.a * a);
                    st.normal.textColor = Color.Lerp(f.Col, Color.white, 0.35f);
                    UiTheme.Outlined(r, f.Text, st, 1.8f);
                    GUI.color = gc;
                    continue;
                }
                st.normal.textColor = new Color(0f, 0f, 0f, 0.6f * a);
                GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), f.Text, st); // gölge
                st.normal.textColor = new Color(f.Col.r, f.Col.g, f.Col.b, a);
                GUI.Label(r, f.Text, st);
            }
        }

        // ---------- yapı hasarı sayıları, çökme, yıldız eşikleri ----------
        private int[] structPrevHp;
        private float[] structDmgAcc, structDmgNext;
        private int lastStarMark;

        /// <summary>Her karede: yapıların can kaybını toplayıp ~0,35 sn'de bir "-N" yazar; yıkılınca çökme efekti.</summary>
        private void JuiceStructures()
        {
            int n = sim.Structures.Count;
            if (structPrevHp == null || structPrevHp.Length != n)
            {
                structPrevHp = new int[n]; structDmgAcc = new float[n]; structDmgNext = new float[n];
                for (int i = 0; i < n; i++) structPrevHp[i] = sim.Structures[i].Hp;
                lastStarMark = 0;
            }
            for (int i = 0; i < n; i++)
            {
                var st = sim.Structures[i];
                int lost = structPrevHp[i] - st.Hp;
                structPrevHp[i] = st.Hp;
                var top = new Vector3(st.Pos.X, st.Kind == StructKind.Tower ? 1.7f : 1.0f, st.Pos.Y);
                if (lost > 0) structDmgAcc[i] += lost;
                if (structDmgAcc[i] > 0f && Time.time >= structDmgNext[i])
                {
                    PopText(top + new Vector3(Random.Range(-0.2f, 0.2f), 0f, Random.Range(-0.2f, 0.2f)), "-" + Mathf.RoundToInt(structDmgAcc[i]), new Color(1f, 0.92f, 0.6f), 15f, 0.9f);
                    structDmgAcc[i] = 0f; structDmgNext[i] = Time.time + (floatTexts.Count > 12 ? 0.9f : 0.45f); // kalabalıkta yazılar üst üste binmesin
                }
            }
            // eşikler: %50 yalnızca haber (yıldız yok), %75 zafer ve ilk yıldız (CombatMath.Stars)
            int pct = LiveDamagePct();
            int[] marks = { 50, 75, 90, 100 };
            string[] names = { "%50", "★ %75  ZAFER!", "★★ %90", "★★★ %100" };
            for (int m = lastStarMark; !Watching && m < marks.Length; m++) // izlemede saldırganın yıldızı duyurulmaz
            {
                if (pct < marks[m]) break;
                Banner(names[m], new Color(1f, 0.85f, 0.25f));
                FxKit.LevelUpBurst(null, new Vector3((layout.Size - 1) * 0.5f, 0f, (layout.Size - 1) * 0.5f));
                lastStarMark = m + 1;
            }
        }

        /// <summary>Yapı yıkıldı: çökme efekti + sarsıntı + yazı.</summary>
        private void StructureDestroyed(SimStructure st)
        {
            Sfx.Play(st.Kind == StructKind.Tower ? Sfx.Id.Explosion : Sfx.Id.Crumble, 0.8f);
            var p = new Vector3(st.Pos.X, 0f, st.Pos.Y);
            bool tower = st.Kind == StructKind.Tower;
            FxKit.Collapse(DynRoot(), p, tower ? 1.2f : 1f, Mathf.Max(1f, speed));
            // kule devrilir: modelin kopyası yana yatıp yere gömülür, yerinde moloz kalır
            if (tower && towerViews.TryGetValue(st.Pos, out var tv) && tv != null)
            {
                var ghost = Instantiate(tv.gameObject, DynRoot());
                ghost.transform.SetPositionAndRotation(tv.position, tv.rotation);
                foreach (var k in ghost.GetComponentsInChildren<KickAnim>()) Destroy(k);
                ghost.AddComponent<Topple>().Speed = Mathf.Max(1f, speed);
            }
            Shake(tower ? 0.22f : 0.16f, 0.35f);
            PopText(p + Vector3.up * 1.1f, "YIKILDI", new Color(1f, 0.45f, 0.3f), 20f, 1.2f);
        }

        // ---------- hasarlı yapı: duman, sonra alev; yıkılınca yanık izi ----------
        private readonly Dictionary<int, (int Stage, Transform T)> structFx = new Dictionary<int, (int, Transform)>();

        private void DamageFx(int i, SimStructure st)
        {
            if (!GraphicsFx.High) return;
            int stage = !st.Alive ? 3 : st.Hp * 100 <= st.MaxHp * 30 ? 2 : st.Hp * 100 <= st.MaxHp * 60 ? 1 : 0;
            structFx.TryGetValue(i, out var cur);
            if (cur.Stage == stage) return;
            if (cur.T != null) Destroy(cur.T.gameObject);
            var p = new Vector3(st.Pos.X, 0f, st.Pos.Y);
            structFx[i] = (stage, stage == 0 ? null : stage == 3 ? FxKit.Scorch(DynRoot(), p, Mathf.Max(1f, speed)) : FxKit.DamageSmoke(DynRoot(), p, stage == 2, st.Kind == StructKind.Tower ? 1.2f : 0.75f));
        }

        // ---------- asker ölümü: devrilir, batar, kaybolur ----------
        private readonly List<float> soldierDeathT = new List<float>();
        private readonly List<Quaternion> soldierDeathRot = new List<Quaternion>();
        private readonly List<Vector3> soldierDeathScale = new List<Vector3>();

        /// <summary>Ölen askerin görünümü; true dönerse asker hâlâ çiziliyor (animasyon sürüyor).</summary>
        private bool SoldierDying(int i, Transform t, SimSoldier s)
        {
            while (soldierDeathT.Count <= i) { soldierDeathT.Add(-1f); soldierDeathRot.Add(Quaternion.identity); soldierDeathScale.Add(Vector3.one); }
            if (!t.gameObject.activeSelf) return false;
            if (soldierDeathT[i] < 0f)
            {
                soldierDeathT[i] = Time.time; soldierDeathRot[i] = t.rotation; soldierDeathScale[i] = t.localScale;
                FxKit.SoldierDeath(DynRoot(), t.position, s.Flying);
                if (s.Type == SoldierType.Bomber) { t.gameObject.SetActive(false); return false; } // patlayarak gitti
            }
            float k = (Time.time - soldierDeathT[i]) / 0.75f;
            if (k >= 1f) { t.gameObject.SetActive(false); return false; }
            // yana devrilme (ilk %40), sonra yere gömülüp küçülme
            float tip = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / 0.4f));
            t.rotation = soldierDeathRot[i] * Quaternion.Euler(0f, 0f, 80f * tip);
            if (s.Flying) t.position += Vector3.down * (Time.deltaTime * 2.2f); // uçan düşer
            if (k > 0.55f) t.position += Vector3.down * (Time.deltaTime * 0.35f);
            float sc = k > 0.6f ? 1f - (k - 0.6f) / 0.4f : 1f;
            t.localScale = soldierDeathScale[i] * Mathf.Max(0.01f, sc);
            return true;
        }

        // ---------- kule geri tepmesi ----------
        private readonly Dictionary<GameCore.Grid.GridPos, Transform> towerViews = new Dictionary<GameCore.Grid.GridPos, Transform>();

        private void TowerKick(GameCore.Grid.GridPos p, float amount)
        {
            if (!towerViews.TryGetValue(p, out var tv) || tv == null) return;
            var k = tv.GetComponent<KickAnim>();
            if (k == null) k = tv.gameObject.AddComponent<KickAnim>();
            k.Kick(amount);
        }

        // ---------- saldırı alanı ipucu ----------
        private Transform deployZone;
        private Material deployZoneMat;

        /// <summary>Saldırı alanının üstünde kırmızı yarı saydam parlama; asker yokken belirgin atar, sonra soluklaşır.</summary>
        private void UpdateDeployZone()
        {
            if (sim == null || battleOver || sim.IsReplay || Watching) { if (deployZone != null) deployZone.gameObject.SetActive(false); return; }
            if (deployZone == null)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.name = "deployZone";
                q.transform.SetParent(DynRoot(), false);
                int rows = GameCore.Village.VillageLayout.AttackZoneRows;
                q.transform.position = new Vector3((layout.Size - 1) * 0.5f, 0.02f, -(rows + 1) * 0.5f);
                q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                q.transform.localScale = new Vector3(layout.Size, rows, 1f);
                deployZoneMat = new Material(FxKit.Mat(FxKit.SoftRect, true));
                q.GetComponent<MeshRenderer>().sharedMaterial = deployZoneMat;
                q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                deployZone = q.transform;
            }
            deployZone.gameObject.SetActive(true);
            bool none = sim.Soldiers.Count == 0;
            float a = none ? 0.3f + 0.18f * Mathf.Sin(Time.time * 4f) : 0.07f;
            deployZoneMat.SetColor("_Color", new Color(1f, 0.25f, 0.15f, a));
        }

        // ---------- köy: üretim yazıları, yerleştirme tozu, seviye kutlaması ----------
        private float nextProdPop;
        private int prodPopIndex;

        /// <summary>Köyde ~6 sn'de bir sıradaki üretim binasının üstünde "+N kaynak" uçar (üretimin hissi; sayı gerçek hızdan).</summary>
        private void ProductionPops()
        {
            if (sim != null || tab != Tab.Village || LayoutMode || Time.time < nextProdPop) return;
            nextProdPop = Time.time + 6f;
            var list = new List<KeyValuePair<GameCore.Grid.GridPos, GameCore.Combat.BuildingSpec>>();
            foreach (var kv in g.Buildings) if (GameCore.Game.GameRules.ProducedBy(kv.Value.Type).HasValue) list.Add(kv);
            if (list.Count == 0) return;
            var b = list[prodPopIndex++ % list.Count];
            var res = GameCore.Game.GameRules.ProducedBy(b.Value.Type).Value;
            long perHour = (long)GameCore.Game.GameRules.BasePerHour(res) * ContentCatalog.ScalePct(b.Value.Level) / 100;
            if (g.Shop.ActiveBoost >= 0) perHour = perHour * (100 + GameCore.Game.DiamondShop.BoostPct[g.Shop.ActiveBoost]) / 100;
            int amount = Mathf.Max(1, Mathf.RoundToInt(perHour * 6f / 3600f));
            PopText(new Vector3(b.Key.X, 2.35f, b.Key.Y), "+" + amount + " " + GameCore.Game.GameState.ResLow(res), ResColor(res), 16f, 1.6f);
            Sfx.Play(Sfx.Id.Coin, 0.25f);
            for (int i = 0; i < 3; i++) flyers.Add(new Flyer { World = new Vector3(b.Key.X, 1f, b.Key.Y), Res = (int)res, T0 = Time.unscaledTime + i * 0.09f, Side = i - 1 });
        }

        // üretilen kaynak simgeleri binadan sağ üstteki kaynak çubuğuna yay çizerek uçar (kullanıcı isteği 16.12.2026 "görsel ve animasyonlar ekle")
        private struct Flyer { public Vector3 World; public int Res; public float T0, Side; }
        private readonly List<Flyer> flyers = new List<Flyer>();
        private readonly Vector2[] hudResAt = new Vector2[4];
        private readonly float[] hudResBump = { -9f, -9f, -9f, -9f };
        private void DrawFlyers()
        {
            for (int i = flyers.Count - 1; i >= 0; i--)
            {
                var f = flyers[i];
                float k = (Time.unscaledTime - f.T0) / 0.75f;
                if (k < 0f) continue;
                if (k >= 1f || tab != Tab.Village || sim != null) { if (k >= 1f) { hudResBump[f.Res] = Time.unscaledTime; Sfx.Play(Sfx.Id.Click, 0.12f, 0.3f); } flyers.RemoveAt(i); continue; }
                var sp = cam.WorldToScreenPoint(f.World);
                if (sp.z < 0f) { flyers.RemoveAt(i); continue; }
                Vector2 a = ScreenToGui(sp), e = hudResAt[f.Res], c = (a + e) * 0.5f + new Vector2(f.Side * 70f, -120f);
                float u = k * k; // yavaş kalkar, hızlanarak varır
                Vector2 p = (1 - u) * (1 - u) * a + 2 * (1 - u) * u * c + u * u * e;
                float s = Mathf.Lerp(30f, 20f, u) * (k < 0.12f ? k / 0.12f : 1f);
                GUI.DrawTexture(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), UiTheme.ResIcon(f.Res), ScaleMode.ScaleToFit, true);
            }
        }

        // yeni yerleşen bina ya da kule yere basılıp esneyerek oturur (kullanıcı isteği 16.12.2026 "görsel ve animasyonlar ekle")
        private GameCore.Grid.GridPos popCell = new GameCore.Grid.GridPos(-1, -1);
        private float popAt = -9f;
        private void PopPlaced(GameCore.Grid.GridPos p, Transform t)
        {
            if (t == null || sim != null || !p.Equals(popCell) || Time.unscaledTime - popAt > 0.6f) return; // savaşta rakip köyün aynı hücresi esnemesin
            popAt = -9f;
            t.gameObject.AddComponent<KickAnim>().Kick(0.35f); // KickAnim taşıyan parça birleştirilmez, serbestçe esner
        }

        private void DropPuff(Vector3 p)
        {
            Sfx.Play(Sfx.Id.Build, 0.7f);
            FxKit.GroundRing(null, new Vector3(p.x, 0.05f, p.z), new Color(1f, 0.95f, 0.75f), new Color(0.9f, 0.75f, 0.45f), 1.2f);
        }

        /// <summary>Seviye atlandı: ekranda duyuru + köyün ortasında konfeti.</summary>
        private void LevelUpFx(int level)
        {
            Banner("SEVİYE " + level + "!", new Color(0.55f, 0.85f, 1f));
            Sfx.Play(Sfx.Id.LevelUp, 0.9f, 0f);
            FxKit.Confetti(null, new Vector3((layout.Size - 1) * 0.5f, 3f, (layout.Size - 1) * 0.5f));
        }

        // ---------- zafer kutlaması ----------
        private bool celebrate;

        private float resultTime;

        /// <summary>Savunmayı İzle oturumu (saldıran bot; sonuç savunanın gözünden).</summary>
        private bool Watching => testBattle && curTarget != null && curTarget.Name == "Savunma izleme";

        private void OnBattleFinishedFx(bool victory)
        {
            Sfx.Play(victory != Watching ? Sfx.Id.Victory : Sfx.Id.Defeat, 0.9f, 0f); // izlemede sonuç savunanın gözünden
            if (Watching) { resultTime = Time.unscaledTime; Banner(victory ? "KÖYÜN DÜŞTÜ" : "SAVUNMA DAYANDI!", victory ? new Color(1f, 0.45f, 0.35f) : new Color(0.55f, 1f, 0.45f)); return; }
            celebrate = victory;
            resultTime = Time.unscaledTime;
            var center = new Vector3((layout.Size - 1) * 0.5f, 0f, (layout.Size - 1) * 0.5f);
            if (victory) { FxKit.Confetti(DynRoot(), center + Vector3.up * 2.5f); bool first = !testBattle && siegeIndex < 0 && campaignIndex < 0 && g.BattlesWon == 0; /* zafer sayacı bundan sonra artar */ Banner(first ? "İLK ZAFERİN!" : "ZAFER!", first ? new Color(1f, 0.85f, 0.35f) : new Color(0.55f, 1f, 0.45f)); Shake(0.12f, 0.4f);
                if (first) { Buzz(); for (int i = 0; i < 4; i++) FxKit.Confetti(DynRoot(), center + new Vector3(i % 2 * 5f - 2.5f, 3f, i / 2 * 5f - 2.5f)); } }
            else Banner("YENİLGİ", new Color(1f, 0.45f, 0.35f));
        }

        private static bool VibrateOn { get => PlayerPrefs.GetInt("vibrate_on", 1) == 1; set { PlayerPrefs.SetInt("vibrate_on", value ? 1 : 0); PlayerPrefs.Save(); } }

        /// <summary>Kısa titreşim: ilk zafer, boss zaferi ve altın dilim. Ayarlardan kapatılır.</summary>
        private static void Buzz()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (VibrateOn) Handheld.Vibrate();
#endif
        }

        // ---------- renk körü desteği: elementli kulenin üstünde adı yazar ----------
        private static bool ElementTags { get => PlayerPrefs.GetInt("element_tags", 0) == 1; set { PlayerPrefs.SetInt("element_tags", value ? 1 : 0); PlayerPrefs.Save(); } }
        private void DrawElementTags()
        {
            if (!ElementTags || cam == null || LayoutMode) return;
            foreach (var kv in view.Towers)
            {
                var el = kv.Value.Type == TowerType.Archer ? ContentCatalog.VisualElement(kv.Value.Element, kv.Value.Science) : TowerElement.None;
                if (el == TowerElement.None || IsDestroyed(kv.Key) || (sim != null && view.Hidden.Contains(kv.Key) && !revealed.Contains(kv.Key))) continue;
                var sp = cam.WorldToScreenPoint(new Vector3(kv.Key.X, 1.9f, kv.Key.Y));
                if (sp.z < 0f) continue;
                var gp = ScreenToGui(sp);
                GUI.Label(new Rect(gp.x - 34f, gp.y - 10f, 68f, 20f), "<size=11><b>" + ContentCatalog.ElementName(el) + "</b></size>", UiTheme.Pill);
            }
        }

        /// <summary>Kutlamada hayattaki askerler zıplar (yükseklik ofseti).</summary>
        private float CelebrateHop(int i) => celebrate ? Mathf.Abs(Mathf.Sin(Time.time * 7f + i * 0.9f)) * 0.18f : 0f;
    }

    /// <summary>
    /// Balista kulesinin hedef alma ve atış animasyonu (yalnızca görsel): hedefe doğru döner (hedef yoksa yavaşça tarar);
    /// Fire ile kollar ileri fırlar, ok kaybolur, gövde geri teper; sonra kollar yeniden gerilir ve yeni ok yuvasına kayar.
    /// </summary>
    /// <summary>Yıkılan kule: 1 sn'de yana devrilir ve yere gömülür, sonra kaybolur.</summary>
    public sealed class Topple : MonoBehaviour
    {
        public float Speed = 1f;
        private float t;
        private Vector3 axis, start;
        private Quaternion rot0;
        private void Start() { start = transform.position; rot0 = transform.rotation; axis = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.right; }
        private void Update()
        {
            t += Time.deltaTime * Speed;
            float f = Mathf.Clamp01(t / 1.1f), fall = f * f; // yavaş başlar, hızlanarak düşer
            transform.rotation = Quaternion.AngleAxis(fall * 80f, axis) * rot0;
            transform.position = start + Vector3.down * Mathf.Max(0f, f - 0.5f) * 1.6f;
            if (f >= 1f) Destroy(gameObject);
        }
    }

    public sealed class BallistaAim : MonoBehaviour
    {
        public Transform Body, ArmL, ArmR, StringT, Bolt;
        private Vector3? target;
        private float fireT = -100f, reload = 2.5f, scanPhase;
        private Vector3 boltRest;
        private const float Drawn = 32f, Released = 4f, ArmLen = 0.46f;

        private void Start() { if (Bolt != null) boltRest = Bolt.localPosition; scanPhase = Random.value * 6f; }

        public void AimAt(Vector3? world) => target = world;

        public void Fire(float reloadSeconds) { fireT = Time.time; reload = Mathf.Max(0.6f, reloadSeconds); }

        private void Update()
        {
            Quaternion want;
            if (target.HasValue)
            {
                var d = target.Value - transform.position; d.y = 0f;
                want = d.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(d) : transform.rotation;
            }
            else want = Quaternion.Euler(0f, 180f + Mathf.Sin(Time.time * 0.35f + scanPhase) * 70f, 0f); // tarama
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, (target.HasValue ? 220f : 30f) * Time.deltaTime);

            float t = Time.time - fireT;
            float release = reload * 0.12f, drawStart = reload * 0.3f, drawEnd = reload * 0.72f;
            float k; // 0 = gergin, 1 = boşalmış
            if (t < 0.07f) k = t / 0.07f;
            else if (t < drawStart) k = 1f;
            else if (t < drawEnd) k = 1f - Mathf.SmoothStep(0f, 1f, (t - drawStart) / (drawEnd - drawStart));
            else k = 0f;
            float ang = Mathf.Lerp(Drawn, Released, k);
            if (ArmL != null) ArmL.localRotation = Quaternion.Euler(0f, -ang, 0f);
            if (ArmR != null) ArmR.localRotation = Quaternion.Euler(0f, ang, 0f);
            if (StringT != null && ArmL != null && ArmR != null)
            {
                var a = ArmL.localPosition + ArmL.localRotation * new Vector3(-ArmLen, 0f, 0f);
                var b = ArmR.localPosition + ArmR.localRotation * new Vector3(ArmLen, 0f, 0f);
                StringT.localPosition = (a + b) * 0.5f;
                var sc = StringT.localScale; sc.x = Vector3.Distance(a, b); StringT.localScale = sc;
            }
            if (Bolt != null) // yeni ok: gerildikten sonra arkadan yuvasına kayar
            {
                bool show = t < 0.05f || t > drawEnd;
                if (Bolt.gameObject.activeSelf != show) Bolt.gameObject.SetActive(show);
                float slide = t > drawEnd && t < drawEnd + release ? 1f - (t - drawEnd) / release : 0f;
                Bolt.localPosition = boltRest + new Vector3(0f, 0f, -0.3f * slide);
            }
            if (Body != null) Body.localPosition = new Vector3(0f, 0f, t < 0.3f ? -0.12f * Mathf.Sin(Mathf.Clamp01(t / 0.3f) * Mathf.PI) : 0f); // geri tepme
        }
    }

    /// <summary>Kısa "geri tepme": modeli bir an basık ve büyük gösterip yerine yumuşakça döndürür.</summary>
    public sealed class KickAnim : MonoBehaviour
    {
        private Vector3 baseScale;
        private float t = 1f, amount;
        private bool init;

        public void Kick(float a)
        {
            if (!init) { baseScale = transform.localScale; init = true; }
            amount = a; t = 0f;
        }

        private void Update()
        {
            if (!init || t >= 1f) return;
            t = Mathf.Min(1f, t + Time.deltaTime / 0.22f);
            float s = Mathf.Sin(t * Mathf.PI) * amount * (1f - t * 0.5f);
            transform.localScale = new Vector3(baseScale.x * (1f + s * 0.6f), baseScale.y * (1f - s), baseScale.z * (1f + s * 0.6f));
        }
    }
}
