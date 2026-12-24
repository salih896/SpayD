using System.Collections.Generic;
using GameCore.Combat;
using UnityEngine;

namespace GameClient
{
    /// <summary>
    /// Element efekt kiti (yalnızca görsel; oyun mantığına dokunmaz). Kodla üretilen dokular (parıltı, halka, duman, yıldız)
    /// + Unity parçacık sistemleri. Kule bekleme efektleri (alev, kar, kabarcık, kıvılcım), atış parlaması, mermi izi ve
    /// element isabetleri (patlama, buz dalgası, zehir sıçraması, büyü patlaması, yıldırım).
    /// Mobil için sınırlı parçacık sayısı; tek seferlik efektler bitince kendini siler.
    /// </summary>
    public static class FxKit
    {
        // ---------- Element renkleri: çekirdek, orta, dış, duman ----------
        public struct Palette { public Color Core, Mid, Outer, Smoke; }

        public static Palette Colors(TowerElement e)
        {
            switch (e)
            {
                case TowerElement.Fire: return new Palette { Core = new Color(1f, 0.95f, 0.6f), Mid = new Color(1f, 0.55f, 0.1f), Outer = new Color(0.85f, 0.18f, 0.03f), Smoke = new Color(0.22f, 0.18f, 0.16f) };
                case TowerElement.Ice: return new Palette { Core = new Color(0.95f, 1f, 1f), Mid = new Color(0.55f, 0.88f, 1f), Outer = new Color(0.3f, 0.55f, 1f), Smoke = new Color(0.8f, 0.92f, 1f) };
                case TowerElement.Poison: return new Palette { Core = new Color(0.85f, 1f, 0.5f), Mid = new Color(0.45f, 0.95f, 0.2f), Outer = new Color(0.2f, 0.5f, 0.1f), Smoke = new Color(0.35f, 0.62f, 0.15f) };
                case TowerElement.Magic: return new Palette { Core = new Color(1f, 0.90f, 0.88f), Mid = new Color(1f, 0.32f, 0.32f), Outer = new Color(0.70f, 0.07f, 0.12f), Smoke = new Color(0.38f, 0.18f, 0.18f) };
                case TowerElement.Lightning: return new Palette { Core = Color.white, Mid = new Color(1f, 0.97f, 0.6f), Outer = new Color(0.55f, 0.75f, 1f), Smoke = new Color(0.6f, 0.65f, 0.75f) };
                case TowerElement.Arrow: return new Palette { Core = new Color(1f, 1f, 0.85f), Mid = new Color(1f, 0.82f, 0.3f), Outer = new Color(0.9f, 0.6f, 0.15f), Smoke = new Color(0.6f, 0.55f, 0.45f) };
                default: return new Palette { Core = new Color(1f, 0.95f, 0.8f), Mid = new Color(0.85f, 0.75f, 0.55f), Outer = new Color(0.55f, 0.45f, 0.3f), Smoke = new Color(0.55f, 0.5f, 0.42f) };
            }
        }

        // ---------- Dokular ----------
        private static Texture2D glow, smoke, star, softRect;
        /// <summary>Kenarları yumuşak dikdörtgen (alan vurgusu).</summary>
        public static Texture2D SoftRect => softRect ? softRect : (softRect = MakeTex(64, (x, y) => Mathf.Clamp01((1f - Mathf.Abs(x)) * 5f) * Mathf.Clamp01((1f - Mathf.Abs(y)) * 5f)));
        public static Texture2D Glow => glow ? glow : (glow = MakeTex(64, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); float a = Mathf.Clamp01(1f - r); return a * a; }));
        /// <summary>Güneş ışınları (sonuç ekranında yıldızların arkasında döner).</summary>
        public static Texture2D Rays => rays ? rays : (rays = MakeTex(256, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); return Mathf.Clamp01(0.5f + 3f * Mathf.Sin(Mathf.Atan2(y, x) * 12f)) * Mathf.Clamp01(1f - r) * Mathf.Clamp01(r * 6f); }));
        private static Texture2D rays;
        public static Texture2D Smoke => smoke ? smoke : (smoke = MakeTex(64, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float n = Mathf.PerlinNoise(x * 3f + 7.3f, y * 3f + 2.1f) * 0.5f + 0.5f;
            float a = Mathf.Clamp01(1f - r * (0.85f + 0.3f * n));
            return a * a * (0.6f + 0.4f * n);
        }));
        public static Texture2D Star => star ? star : (star = MakeTex(64, (x, y) =>
        {
            float ax = Mathf.Abs(x), ay = Mathf.Abs(y);
            float rays = Mathf.Exp(-ax * 14f) * Mathf.Exp(-ay * ay * 4f) + Mathf.Exp(-ay * 14f) * Mathf.Exp(-ax * ax * 4f);
            float core = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y) * 2.5f);
            return Mathf.Clamp01(rays + core * core);
        }));

        /// <summary>Beş köşeli dolgun yıldız (sonuç penceresi).</summary>
        public static Texture2D Star5 => star5 ? star5 : (star5 = MakeTex(128, (x, y) =>
        {
            float a = Mathf.Repeat(Mathf.Atan2(x, y), Mathf.PI * 0.4f) - Mathf.PI * 0.2f; // kol eksenine göre açı; dilim ortası iki kolun arası
            float r = Mathf.Sqrt(x * x + y * y);
            var tip = new Vector2(Mathf.Cos(Mathf.PI * 0.2f), Mathf.Sin(Mathf.PI * 0.2f)) * 0.96f;
            var valley = new Vector2(0.46f, 0f);
            var p = new Vector2(Mathf.Cos(a), Mathf.Abs(Mathf.Sin(a))) * r;
            var e = tip - valley;
            float d = (e.x * (p.y - valley.y) - e.y * (p.x - valley.x)) / e.magnitude; // kenarın iç tarafı pozitif
            return Mathf.Clamp01(d * 40f + 0.5f);
        }));
        private static Texture2D star5;

        private static Texture2D MakeTex(int n, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float x = (i + 0.5f) / n * 2f - 1f, y = (j + 0.5f) / n * 2f - 1f;
                    px[j * n + i] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(x, y)));
                }
            t.SetPixels(px); t.Apply(false, true);
            return t;
        }

        // ---------- Çizgi film dokuları: sert kenar, koyu mürekkep çerçevesi (parçacık rengiyle çarpılır; alfa karışımıyla kullanılır) ----------
        private static readonly Dictionary<string, Texture2D> inks = new Dictionary<string, Texture2D>();

        /// <param name="dist">şeklin içinde pozitif, kenara uzaklık (doku yarı boyu = 1)</param>
        /// <param name="shade">iç tonu (1 = tam renk); verilmezse düz</param>
        private static Texture2D Ink(string name, System.Func<float, float, float> dist, float rim = 0.11f, System.Func<float, float, float> shade = null)
        {
            if (inks.TryGetValue(name, out var t) && t != null) return t;
            const int n = 96;
            t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "ink_" + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float x = (i + 0.5f) / n * 2f - 1f, y = (j + 0.5f) / n * 2f - 1f, d = dist(x, y);
                    var fill = Color.white * (shade != null ? shade(x, y) : 1f);
                    var c = Color.Lerp(new Color(0.10f, 0.06f, 0.04f), fill, Mathf.Clamp01((d - rim) * n * 0.35f + 0.5f));
                    c.a = Mathf.Clamp01(d * n * 0.35f + 0.5f);
                    px[j * n + i] = c;
                }
            t.SetPixels(px); t.Apply(true, true);
            inks[name] = t;
            return t;
        }

        private static float Len(float x, float y) => Mathf.Sqrt(x * x + y * y);

        /// <summary>Dikenli patlama yıldızı.</summary>
        public static Texture2D Blast => Ink("blast", (x, y) =>
        {
            const float seg = 2f * Mathf.PI / 11f;
            float a = Mathf.Atan2(y, x) / seg, k = Mathf.Floor(a + 0.5f), f = Mathf.Abs(a - k) * seg, r = Len(x, y);
            float tip = 0.74f + 0.22f * VillageArt.Rand((int)Mathf.Repeat(k, 11f), 5);
            float ex = Mathf.Cos(seg * 0.5f) * 0.52f - tip, ey = Mathf.Sin(seg * 0.5f) * 0.52f; // uçtan çukura düz kenar
            return (ex * Mathf.Sin(f) * r - ey * (Mathf.Cos(f) * r - tip)) / Len(ex, ey);
        }, 0.075f);
        /// <summary>Tombul bulut (toz, duman): altı koyu tonlu.</summary>
        public static Texture2D Puff => Ink("puff", (x, y) =>
        {
            float d = 0.52f - Len(x, y);
            for (int i = 0; i < 6; i++) { float a = i * 1.047f + 0.3f; d = Mathf.Max(d, 0.36f + 0.05f * (i % 2) - Len(x - Mathf.Cos(a) * 0.5f, y - Mathf.Sin(a) * 0.5f)); }
            return d;
        }, 0.08f, (x, y) => Len(x - 0.16f, y - 0.2f) < 0.62f ? 1f : 0.76f);
        /// <summary>Uzun kristal parça.</summary>
        public static Texture2D Shard => Ink("shard", (x, y) => (1f - Mathf.Abs(x) / 0.42f - Mathf.Abs(y) / 0.96f) * 0.36f, 0.09f, (x, y) => x > 0f ? 0.8f : 1f);
        /// <summary>Parlak noktalı damla / kıvılcım topu.</summary>
        public static Texture2D Drop => Ink("drop", (x, y) => 0.9f - Len(x, y), 0.2f, (x, y) => Len(x + 0.25f, y - 0.28f) < 0.22f ? 1.6f : 1f);
        /// <summary>Kalın şok halkası.</summary>
        public static Texture2D Hoop => Ink("hoop", (x, y) => 0.15f - Mathf.Abs(Len(x, y) - 0.8f), 0.05f);
        /// <summary>Dört kollu parıltı.</summary>
        public static Texture2D Twinkle => Ink("twinkle", (x, y) => { float ax = Mathf.Abs(x), ay = Mathf.Abs(y); return (0.92f - Mathf.Pow(Mathf.Sqrt(ax) + Mathf.Sqrt(ay), 2f)) * 0.36f; }, 0.055f);
        /// <summary>Alev dili (ucu yukarıda).</summary>
        public static Texture2D Flame => Ink("flame", (x, y) =>
        {
            float t = Mathf.Clamp01((y + 0.35f) / 1.3f), sway = 0.14f * Mathf.Sin(t * 5f);
            return y < -0.35f ? 0.56f - Len(x, y + 0.35f) : (0.56f * (1f - t * t) - Mathf.Abs(x - sway)) * (1f - 0.35f * t);
        }, 0.1f, (x, y) => Len(x * 1.3f, y + 0.42f) < 0.3f ? 1.7f : 1f);
        /// <summary>İyileştirme artısı.</summary>
        public static Texture2D Plus => Ink("plus", (x, y) => { float ax = Mathf.Abs(x), ay = Mathf.Abs(y); return Mathf.Max(Mathf.Min(0.36f - ax, 0.9f - ay), Mathf.Min(0.36f - ay, 0.9f - ax)); }, 0.12f);
        /// <summary>Şimşek işareti.</summary>
        public static Texture2D Zap => Ink("zap", (x, y) =>
        {
            var p = new Vector2(x, y);
            float Seg(Vector2 a, Vector2 b, float w0, float w1) { var ab = b - a; float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude); return Mathf.Lerp(w0, w1, k) - (p - a - ab * k).magnitude; }
            return Mathf.Max(Seg(new Vector2(0.22f, 0.82f), new Vector2(-0.3f, 0.02f), 0.14f, 0.2f), Mathf.Max(Seg(new Vector2(-0.3f, 0.02f), new Vector2(0.3f, 0.02f), 0.18f, 0.18f), Seg(new Vector2(0.3f, 0.02f), new Vector2(-0.24f, -0.86f), 0.2f, 0.07f)));
        }, 0.07f);

        /// <summary>Çizgi film rengi: solmadan durur, en sonda birden kaybolur (küçülmeyle birlikte).</summary>
        private static Gradient Solid(Color a, Color b)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 0.55f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        /// <summary>Tek parça işaret: hızla büyür, hafif taşar, durur, büzülerek kaybolur.</summary>
        private static void Pop(Transform parent, Vector3 p, string name, Texture2D tex, Color a, Color b, float size, float life, float speed, bool flat = false, float spin = 0f, int order = 1)
        {
            if (!flat && Camera.main != null) p -= Camera.main.transform.forward * size * 0.6f; // kameraya doğru: alt yarısı zemine gömülmesin (ortografik, yeri değişmez)
            var s = PS(parent, p, name, Mat(tex, false), false, life + 0.1f, 2);
            s.GetComponent<ParticleSystemRenderer>().sortingOrder = flat ? 0 : order; // saydamlar derinliğe değil sıraya göre üst üste biner
            Life(s, life, life, size, size); Burst(s, 1); if (flat) Flat(s); if (spin != 0f) Spin(s, spin);
            ColorLife(s, Solid(a, b)); SizeLife(s, Curve(0f, 0.25f, 0.22f, 1.12f, 0.4f, 1f, 0.7f, 0.92f, 1f, 0f)); Speed(s, speed); Go(s);
        }

        /// <summary>Çevreye saçılan sert kenarlı parçalar.</summary>
        private static ParticleSystem Bits(Transform parent, Vector3 p, string name, Texture2D tex, int n, float size, float vel, Color a, Color b, float life, float gravity, float speed)
        {
            var s = PS(parent, p, name, Mat(tex, false), false, life + 0.2f, n);
            s.GetComponent<ParticleSystemRenderer>().sortingOrder = 3;
            Life(s, life * 0.7f, life, size * 0.7f, size * 1.2f, vel * 0.6f, vel); Sphere(s, 0.06f, true); Burst(s, n); Gravity(s, gravity); Spin(s, 300f);
            ColorLife(s, Solid(a, b)); SizeLife(s, Curve(0f, 0.6f, 0.15f, 1f, 0.6f, 0.9f, 1f, 0f)); Speed(s, speed);
            return s;
        }

        /// <summary>Elementin kendi parçası: iz, silah, ayak ve kıvılcım efektlerinde ortak.</summary>
        public static Texture2D Bit(TowerElement e) => e == TowerElement.Fire ? Flame : e == TowerElement.Ice ? Shard : e == TowerElement.Poison ? Drop : e == TowerElement.Lightning ? Zap : Twinkle;

        /// <summary>Sürekli çizgi film parçacığı; şeklini ve hareketini çağıran ekler, Go ile başlatır.</summary>
        private static ParticleSystem Loop(Transform parent, Vector3 p, string name, Texture2D tex, Color a, Color b, float rate, float life, float size)
        {
            var s = PS(parent, p, name, Mat(tex, false), true, 1f, Mathf.CeilToInt(rate * life * 1.3f) + 2);
            Life(s, life * 0.75f, life * 1.25f, size * 0.75f, size * 1.25f); Rate(s, rate);
            ColorLife(s, Solid(a, b)); SizeLife(s, Curve(0f, 0.2f, 0.25f, 1f, 0.7f, 0.85f, 1f, 0f));
            return s;
        }

        /// <summary>Parçacıklar merkezin çevresinde döner.</summary>
        private static void Orbit(ParticleSystem s, float turn, float upLo = 0f, float upHi = 0f)
        {
            var m = s.main; m.simulationSpace = ParticleSystemSimulationSpace.Local;
            var v = s.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
            v.x = new ParticleSystem.MinMaxCurve(0f, 0f); v.y = new ParticleSystem.MinMaxCurve(upLo, upHi); v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            v.orbitalY = new ParticleSystem.MinMaxCurve(turn);
        }

        private static readonly Dictionary<Texture2D, ParticleSystem> emitters = new Dictionary<Texture2D, ParticleSystem>();

        /// <summary>Tek işaret; aynı dokudakiler tek parçacık sisteminden çıkar (kalabalık savaşta tek çizim).</summary>
        public static void Spark(Transform parent, Texture2D tex, Vector3 p, Color c, float size, float life, Vector3 vel = default)
        {
            if (!emitters.TryGetValue(tex, out var s) || s == null)
            {
                s = PS(parent, Vector3.zero, "spark", Mat(tex, false), true, 1f, 300);
                s.GetComponent<ParticleSystemRenderer>().sortingOrder = 2;
                ColorLife(s, Solid(Color.white, Color.white)); SizeLife(s, Curve(0f, 0.3f, 0.2f, 1.1f, 0.6f, 0.9f, 1f, 0f));
                emitters[tex] = Go(s);
            }
            if (Camera.main != null) p -= Camera.main.transform.forward * size;
            s.Emit(new ParticleSystem.EmitParams { position = p, velocity = vel, startColor = c, startSize = size, startLifetime = life, rotation = tex == Flame || tex == Plus ? 0f : Random.Range(0f, 360f) }, 1);
        }

        // ---------- Materyaller ----------
        private static Shader shader;
        private static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        /// <summary>additive: toplamalı parlama; değilse alfa karışımı (duman).</summary>
        public static Material Mat(Texture2D tex, bool additive)
        {
            string key = tex.GetInstanceID() + (additive ? "+" : "a");
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            if (shader == null) shader = Resources.Load<Shader>("Fx/FxParticle");
            if (shader == null) shader = Shader.Find("Sprites/Default"); // yedek: yalnızca alfa karışımı
            m = new Material(shader) { mainTexture = tex, renderQueue = 3000 };
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", additive ? 1f : 10f);
            mats[key] = m;
            return m;
        }

        // ---------- Parçacık kurucu ----------
        private static Gradient Grad(Color a, Color b, Color c, float aIn = 0.1f, float aOut = 1f)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 0.45f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, aIn), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, aOut) });
            return g;
        }

        private static AnimationCurve Curve(params float[] kv)
        {
            var c = new AnimationCurve();
            for (int i = 0; i + 1 < kv.Length; i += 2) c.AddKey(kv[i], kv[i + 1]);
            return c;
        }

        /// <summary>Boş parçacık sistemi: dünya uzayı; Go() ile başlar; loop değilse bitince silinir.</summary>
        public static ParticleSystem PS(Transform parent, Vector3 worldPos, string name, Material mat, bool loop, float duration = 1f, int max = 40)
        {
            var go = new GameObject("fx_" + name);
            go.SetActive(false); // yapılandırma bitene kadar çalışmasın
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            var ps = go.AddComponent<ParticleSystem>();
            var m = ps.main;
            m.playOnAwake = true; m.loop = loop; m.duration = duration; m.maxParticles = max;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            if (!loop) m.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.Distance;
            return ps;
        }

        private static ParticleSystem Go(ParticleSystem ps) { ps.gameObject.SetActive(true); return ps; }

        private static void Life(ParticleSystem ps, float lo, float hi, float sizeLo, float sizeHi, float speedLo = 0f, float speedHi = 0f)
        {
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(lo, hi);
            m.startSize = new ParticleSystem.MinMaxCurve(sizeLo, sizeHi);
            m.startSpeed = new ParticleSystem.MinMaxCurve(speedLo, speedHi);
        }

        private static void Burst(ParticleSystem ps, int count) { var em = ps.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) }); }
        private static void Rate(ParticleSystem ps, float r) { var em = ps.emission; em.rateOverTime = r; }
        private static void ColorLife(ParticleSystem ps, Gradient g) { var c = ps.colorOverLifetime; c.enabled = true; c.color = g; }
        private static void SizeLife(ParticleSystem ps, AnimationCurve c) { var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, c); }
        private static void Sphere(ParticleSystem ps, float radius, bool hemi = false) { var sh = ps.shape; sh.enabled = true; sh.shapeType = hemi ? ParticleSystemShapeType.Hemisphere : ParticleSystemShapeType.Sphere; sh.radius = radius; sh.rotation = hemi ? new Vector3(-90f, 0f, 0f) : Vector3.zero; }
        private static void Circle(ParticleSystem ps, float radius) { var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = radius; sh.rotation = new Vector3(90f, 0f, 0f); }
        private static void Gravity(ParticleSystem ps, float g) { var m = ps.main; m.gravityModifier = g; }
        private static void Up(ParticleSystem ps, float lo, float hi) { var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = new ParticleSystem.MinMaxCurve(0f, 0f); v.z = new ParticleSystem.MinMaxCurve(0f, 0f); v.y = new ParticleSystem.MinMaxCurve(lo, hi); }
        private static void Noise(ParticleSystem ps, float strength, float freq = 1.5f) { var n = ps.noise; n.enabled = true; n.strength = strength; n.frequency = freq; n.quality = ParticleSystemNoiseQuality.Low; }
        private static void Spin(ParticleSystem ps, float deg) { var m = ps.main; m.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f); var r = ps.rotationOverLifetime; r.enabled = true; r.z = new ParticleSystem.MinMaxCurve(-deg * Mathf.Deg2Rad, deg * Mathf.Deg2Rad); }
        private static void Flat(ParticleSystem ps) { ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard; }
        private static void Speed(ParticleSystem ps, float s) { var m = ps.main; m.simulationSpeed = s; }

        // ================= KULE BEKLEME EFEKTLERİ (döngülü, kule görünümüne bağlı) =================

        /// <summary>Elementli kulenin tepesindeki sürekli efekt. top: kulenin tepe noktası (dünya). İkinci katman yalnız yüksek grafikte.</summary>
        public static void TowerIdle(Transform parent, TowerElement e, Vector3 top, float scale = 1f)
        {
            var c = Colors(e); bool high = GraphicsFx.High;
            Vector3 Y(float y) => top + new Vector3(0f, y * scale, 0f);
            switch (e)
            {
                case TowerElement.Fire:
                {
                    var f = Loop(parent, top, "flame", Flame, c.Mid, c.Outer, 9f, 0.6f, 0.36f * scale); Circle(f, 0.1f * scale); Up(f, 0.4f * scale, 0.8f * scale); Go(f);
                    Halo(parent, Y(0.08f), c.Mid, 0.9f * scale);
                    if (high) { var s = Loop(parent, Y(0.4f), "smoke", Puff, c.Smoke, c.Smoke, 1.6f, 1.5f, 0.24f * scale); Up(s, 0.35f * scale, 0.55f * scale); Go(s); }
                    break;
                }
                case TowerElement.Ice:
                {
                    var s = Loop(parent, Y(0.5f), "snow", Twinkle, Color.white, c.Mid, 4.5f, 1.6f, 0.13f * scale); Sphere(s, 0.32f * scale); Up(s, -0.35f * scale, -0.15f * scale); Spin(s, 90f); Go(s);
                    Halo(parent, Y(0.2f), c.Mid, 0.7f * scale);
                    if (high) { var o = Loop(parent, Y(0.12f), "crystals", Shard, c.Core, c.Mid, 2.2f, 2f, 0.2f * scale); Circle(o, 0.42f * scale); Orbit(o, 1.6f); Go(o); }
                    break;
                }
                case TowerElement.Poison:
                {
                    var b = Loop(parent, top, "bubbles", Drop, c.Core, c.Mid, 6f, 0.95f, 0.14f * scale); Circle(b, 0.16f * scale); Up(b, 0.25f * scale, 0.55f * scale); Go(b);
                    Halo(parent, Y(0.04f), c.Mid, 0.7f * scale);
                    if (high) { var v = Loop(parent, Y(0.2f), "vapor", Puff, c.Smoke, c.Mid, 1.3f, 1.5f, 0.24f * scale); Up(v, 0.2f, 0.35f); Go(v); }
                    break;
                }
                case TowerElement.Magic:
                {
                    var o = Loop(parent, top, "orbit", Twinkle, Color.white, c.Mid, 6f, 1.4f, 0.17f * scale); Circle(o, 0.34f * scale); Orbit(o, 2.4f, 0.1f, 0.3f); Spin(o, 180f); Go(o);
                    Halo(parent, top, c.Mid, 0.9f * scale);
                    if (high) { var r = Loop(parent, Y(0.02f), "crown", Hoop, c.Mid, c.Core, 0.8f, 1.2f, 0.8f * scale); Flat(r); Up(r, 0.25f * scale, 0.25f * scale); Go(r); }
                    break;
                }
                case TowerElement.Lightning:
                {
                    var z = Loop(parent, top, "zaps", Zap, new Color(1f, 0.95f, 0.35f), Color.white, 6f, 0.2f, 0.3f * scale); Sphere(z, 0.26f * scale); Spin(z, 0f); Go(z);
                    Halo(parent, top, c.Outer, 0.8f * scale, 6f);
                    if (high) { var o = Loop(parent, Y(0.15f), "orbs", Drop, Color.white, c.Outer, 2.5f, 1.2f, 0.13f * scale); Circle(o, 0.3f * scale); Orbit(o, 4f); Go(o); }
                    break;
                }
                case TowerElement.Arrow:
                case TowerElement.Ballista:
                    if (high || e == TowerElement.Arrow) Glints(parent, top, e == TowerElement.Arrow ? c.Mid : new Color(0.8f, 0.88f, 1f), 0.28f * scale, 1.2f);
                    break;
            }
        }

        /// <summary>Kule savunma elementi: tabanda atan mürekkep halka + yükselen element parçaları.</summary>
        public static void DefenseAura(Transform parent, TowerElement e, Vector3 groundPos, float radius = 0.42f)
        {
            if (e == TowerElement.None) return;
            var c = Colors(e);
            var rg = Loop(parent, groundPos + new Vector3(0f, 0.03f, 0f), "defring", Hoop, c.Mid, c.Outer, 0.9f, 1.4f, radius * 2.4f); Flat(rg); Go(rg);
            var up = Loop(parent, groundPos, "defmotes", Bit(e), c.Core, c.Mid, 3f, 1f, 0.12f); Circle(up, radius); Up(up, 0.3f, 0.6f); Go(up);
        }

        /// <summary>Elementli asker (approved #121): ayağının altındaki halka askerle gider, element parçaları arkasında iz bırakır.</summary>
        public static void SoldierAura(Transform soldier, TowerElement e, float radius)
        {
            DefenseAura(soldier, e, soldier.position, radius);
            foreach (var ps in soldier.GetComponentsInChildren<ParticleSystem>(true))
                if (ps.name == "fx_defring") { var m = ps.main; m.simulationSpace = ParticleSystemSimulationSpace.Local; }
        }

        /// <summary>Gece: binanın penceresinde titrek sıcak ışık.</summary>
        public static void NightGlow(Transform parent, Vector3 p, float size = 0.55f)
        {
            if (!GraphicsFx.High) return;
            Halo(parent, p, new Color(1f, 0.72f, 0.35f), size, 3.5f);
            var f = PS(parent, p, "windowflicker", Mat(Glow, true), true, 1f, 4);
            Life(f, 0.3f, 0.6f, size * 0.25f, size * 0.4f); Rate(f, 4f);
            ColorLife(f, Grad(new Color(1f, 0.9f, 0.6f), new Color(1f, 0.7f, 0.3f), new Color(1f, 0.5f, 0.2f), 0.2f)); Go(f);
        }

        /// <summary>Atımlı yumuşak parlama (tek büyük parçacık sürekli yenilenir).</summary>
        private static ParticleSystem Halo(Transform parent, Vector3 pos, Color c, float size, float rate = 2.5f)
        {
            var h = PS(parent, pos, "halo", Mat(Glow, true), true, 1f, 6);
            Life(h, 0.8f, 0.8f, size, size); Rate(h, rate);
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.35f, 0.5f), new GradientAlphaKey(0f, 1f) });
            ColorLife(h, g); SizeLife(h, Curve(0f, 0.8f, 0.5f, 1f, 1f, 0.85f)); Go(h);
            return h;
        }

        // ================= SALDIRI EFEKTLERİ (tek seferlik) =================

        /// <summary>Atış anı: kulenin namlusunda çizgi film patlaması + ileri saçılan element parçaları.</summary>
        public static void Muzzle(Transform parent, TowerElement e, Vector3 pos, Vector3 dir, float speed = 1f, float scale = 1f)
        {
            var c = Colors(e);
            Pop(parent, pos, "muzzle", Blast, c.Mid, c.Core, 0.55f * scale, 0.18f, speed, false, 90f);
            var sp = PS(parent, pos, "muzzlebits", Mat(Bit(e), false), false, 0.5f, 5);
            Life(sp, 0.18f, 0.32f, 0.12f * scale, 0.2f * scale, 1.5f * scale, 2.6f * scale); Burst(sp, 4); Spin(sp, 200f);
            var sh = sp.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 28f; sh.radius = 0.02f;
            sp.transform.rotation = Quaternion.LookRotation(dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward);
            ColorLife(sp, Solid(c.Core, c.Mid)); SizeLife(sp, Curve(0f, 1f, 1f, 0f)); Speed(sp, speed); Go(sp);
        }

        /// <summary>Mermi izi: okta beyaz hız çizgisi, elementte kendi parçaları (dünya uzayında bırakılır). Mermi bitince TrailStop çağrılır; hız çizgisi mermiyle silinir.</summary>
        public static ParticleSystem Trail(Transform projectile, TowerElement e, float scale = 1f)
        {
            if (e == TowerElement.None || e == TowerElement.Arrow || e == TowerElement.Ballista)
            {
                var l = projectile.gameObject.AddComponent<TrailRenderer>();
                l.time = 0.16f; l.minVertexDistance = 0.05f; l.startWidth = 0.08f * scale; l.endWidth = 0f;
                l.sharedMaterial = Mat(Texture2D.whiteTexture, false); l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                l.startColor = new Color(1f, 1f, 1f, 0.8f); l.endColor = new Color(1f, 1f, 1f, 0f);
                if (e != TowerElement.Arrow) return null;
            }
            var c = Colors(e);
            var t = Loop(projectile, projectile.position, "trail", Bit(e), c.Core, c.Mid, 0f, 0.4f, 0.2f * scale);
            var m = t.main; m.maxParticles = 30;
            var em = t.emission; em.rateOverDistance = e == TowerElement.Arrow ? 3f : 7f;
            Sphere(t, 0.04f * scale); SizeLife(t, Curve(0f, 1f, 1f, 0f));
            if (e == TowerElement.Poison) Gravity(t, 0.4f); else if (e != TowerElement.Fire) Spin(t, 160f);
            Go(t);
            if (e == TowerElement.Fire)
            {
                var s = Loop(t.transform, projectile.position, "trailsmoke", Puff, c.Smoke, c.Smoke, 0f, 0.6f, 0.2f * scale);
                var sm = s.main; sm.maxParticles = 14; var se = s.emission; se.rateOverDistance = 3f; Go(s);
            }
            return t;
        }

        /// <summary>Elementli asker parçası (silah, kanat, binek) üstünde sürekli efekt: alev dilleri, buz kristali, zehir damlası (approved #158). size: dünya birimi.</summary>
        public static void GearFx(Transform part, Vector3 worldPos, TowerElement e, float size)
        {
            if (e == TowerElement.None) return;
            var c = Colors(e);
            var p = Loop(part, worldPos, "gear", Bit(e), e == TowerElement.Fire ? c.Mid : c.Core, e == TowerElement.Fire ? c.Outer : c.Mid, 7f, 0.45f, size * 0.7f);
            var ls = part.lossyScale; // kemik ölçeği ne olursa olsun boyut dünya biriminde kalsın
            p.transform.localScale = new Vector3(1f / Mathf.Max(ls.x, 1e-5f), 1f / Mathf.Max(ls.y, 1e-5f), 1f / Mathf.Max(ls.z, 1e-5f));
            Sphere(p, size * 0.5f);
            if (e == TowerElement.Fire) Up(p, 0.3f, 0.65f); else if (e == TowerElement.Poison) Gravity(p, 0.35f); else Up(p, -0.04f, 0.06f);
            Go(p);
            if (!GraphicsFx.High) return;
            var h = Halo(part, worldPos, c.Mid, size * 2.2f, 3f); // silahın çevresinde element renginde ışık
            h.transform.localScale = p.transform.localScale;
            var hm = h.main; hm.simulationSpace = ParticleSystemSimulationSpace.Local;
        }

        /// <summary>İzi mermiden ayırır, yayımı durdurur; kalan parçacıklar sönünce nesne silinir.</summary>
        public static void TrailStop(ParticleSystem t)
        {
            if (t == null) return;
            t.transform.SetParent(null, true);
            foreach (var ps in t.GetComponentsInChildren<ParticleSystem>()) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            Object.Destroy(t.gameObject, 1f);
        }

        /// <summary>Element isabeti (çizgi film): dikenli patlama + elementin kendi parçaları + yerde halka. scale: 1 = kule isabeti; asker vuruşları için küçük.</summary>
        public static void Impact(Transform parent, TowerElement e, Vector3 p, float scale = 1f, float speed = 1f, bool crit = false)
        {
            var c = Colors(e);
            var ground = new Vector3(p.x, 0.05f, p.z);
            switch (e)
            {
                case TowerElement.Fire:
                {
                    SmokePuff(parent, p, c.Smoke, 6, 0.34f * scale, speed);
                    Pop(parent, p, "blast", Blast, c.Outer, c.Outer, 1.25f * scale, 0.34f, speed, false, 60f);
                    Pop(parent, p, "blastcore", Blast, c.Mid, c.Core, 0.78f * scale, 0.3f, speed, false, -80f, 2);
                    var f = Bits(parent, p, "flames", Flame, 8, 0.26f * scale, 1.5f * scale, c.Mid, c.Outer, 0.6f, -0.25f, speed);
                    var m = f.main; m.startRotation = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f); var r = f.rotationOverLifetime; r.enabled = false; Go(f); // alev dik durur
                    GroundRing(parent, ground, c.Mid, c.Outer, 1.6f * scale, speed);
                    break;
                }
                case TowerElement.Ice:
                    Pop(parent, p, "blast", Blast, c.Mid, c.Outer, 0.9f * scale, 0.28f, speed, false, 40f);
                    Go(Bits(parent, p, "shards", Shard, 9, 0.24f * scale, 2.4f * scale, c.Core, c.Mid, 0.65f, 0.9f, speed));
                    for (int i = 0; i < 5; i++) // yerden fırlayan buz dikenleri
                    {
                        float a = i * 1.257f + 0.4f;
                        Pop(parent, ground + new Vector3(Mathf.Cos(a) * 0.24f, 0.13f, Mathf.Sin(a) * 0.24f) * scale, "spike", Shard, Color.white, c.Mid, (0.34f + 0.08f * (i % 2)) * scale, 0.55f, speed);
                    }
                    GroundRing(parent, ground, c.Core, c.Mid, 1.2f * scale, speed);
                    break;
                case TowerElement.Poison:
                    SmokePuff(parent, p, c.Mid, 6, 0.32f * scale, speed);
                    Pop(parent, ground, "puddle", Drop, c.Mid, c.Outer, 0.85f * scale, 1.1f, speed, true);
                    Go(Bits(parent, p, "drops", Drop, 10, 0.13f * scale, 2.2f * scale, c.Core, c.Mid, 0.6f, 1.3f, speed));
                    break;
                case TowerElement.Magic:
                    Pop(parent, p, "blast", Blast, c.Outer, c.Mid, 0.85f * scale, 0.3f, speed, false, 90f);
                    Pop(parent, p, "arcane", Hoop, c.Core, c.Mid, 0.8f * scale, 0.4f, speed, false, 0f, 2);
                    Go(Bits(parent, p, "sparkle", Twinkle, 9, 0.22f * scale, 1.7f * scale, Color.white, c.Mid, 0.7f, 0.1f, speed));
                    GroundRing(parent, ground, c.Mid, c.Outer, 1.1f * scale, speed);
                    break;
                case TowerElement.Lightning:
                    Pop(parent, p, "blast", Blast, new Color(1f, 0.85f, 0.2f), new Color(1f, 0.95f, 0.5f), 0.85f * scale, 0.24f, speed, false, 120f);
                    Go(Bits(parent, p, "zaps", Zap, 6, 0.27f * scale, 2.2f * scale, new Color(1f, 0.95f, 0.35f), Color.white, 0.4f, 0f, speed));
                    GroundRing(parent, ground, new Color(1f, 0.95f, 0.5f), c.Outer, 0.9f * scale, speed);
                    if (GraphicsFx.High) Lightning(parent, p + new Vector3(0.15f, 1.6f * scale, -0.1f), p, 0.16f / Mathf.Max(0.3f, speed)); // gökten inen kısa çakma
                    break;
                default: // Ok / elementsiz: küçük vuruş yıldızı; kritikte iri altın patlama
                    Pop(parent, p, "hit", Blast, crit ? new Color(1f, 0.55f, 0.1f) : Color.white, crit ? new Color(1f, 0.8f, 0.2f) : c.Mid, (crit ? 1.15f : 0.5f) * scale, crit ? 0.36f : 0.2f, speed, false, 80f);
                    if (crit)
                    {
                        Pop(parent, p, "crit", Twinkle, Color.white, new Color(1f, 0.95f, 0.6f), 0.85f * scale, 0.34f, speed, false, 90f, 2);
                        Go(Bits(parent, p, "stars", Twinkle, 7, 0.2f * scale, 2.2f * scale, new Color(1f, 0.95f, 0.4f), new Color(1f, 0.7f, 0.15f), 0.6f, 0.6f, speed));
                        GroundRing(parent, ground, new Color(1f, 0.9f, 0.3f), new Color(1f, 0.6f, 0.1f), 0.9f * scale, speed);
                    }
                    break;
            }
        }

        /// <summary>Yerde genişleyen halka (şok dalgası).</summary>
        public static void GroundRing(Transform parent, Vector3 ground, Color a, Color b, float size, float speed = 1f)
        {
            var r = PS(parent, ground, "shock", Mat(Hoop, false), false, 0.6f, 2);
            Life(r, 0.36f, 0.36f, size, size); Burst(r, 1); Flat(r);
            ColorLife(r, Grad(a, a, b, 0.02f)); SizeLife(r, Curve(0f, 0.15f, 0.5f, 0.85f, 1f, 1f)); Speed(r, speed); Go(r);
        }

        private static void SmokePuff(Transform parent, Vector3 p, Color c, int n, float size, float speed)
        {
            var s = PS(parent, p, "smoke", Mat(Puff, false), false, 1.2f, 10);
            Life(s, 0.5f, 0.85f, size, size * 1.6f, 0.5f, 1.1f); Sphere(s, 0.12f); Burst(s, n); Spin(s, 40f); Up(s, 0.15f, 0.4f);
            ColorLife(s, Solid(c, c)); SizeLife(s, Curve(0f, 0.3f, 0.2f, 1f, 0.6f, 0.9f, 1f, 0f)); Speed(s, speed); Go(s);
        }

        // ================= TUZAKLAR =================

        /// <summary>Tuzak üstünde küçük sürekli efekt (uzaktan fark edilsin, göz yormasın).</summary>
        public static void TrapIdle(Transform parent, TrapType t, Vector3 p)
        {
            if (!GraphicsFx.High) return;
            var e = t == TrapType.Fire ? TowerElement.Fire : t == TrapType.Poison ? TowerElement.Poison : t == TrapType.Frost ? TowerElement.Ice : t == TrapType.Shock ? TowerElement.Lightning : TowerElement.None;
            if (t == TrapType.Bomb) // yanan fitil
            {
                var f = Loop(parent, p + new Vector3(0.03f, 0.14f, 0f), "fuse", Twinkle, new Color(1f, 0.95f, 0.5f), new Color(1f, 0.55f, 0.1f), 5f, 0.25f, 0.1f); Spin(f, 200f); Go(f);
                return;
            }
            if (e == TowerElement.None) return;
            var c = Colors(e);
            var s = Loop(parent, p, "trap", Bit(e), c.Core, c.Mid, e == TowerElement.Lightning ? 1.2f : 2.2f, e == TowerElement.Lightning ? 0.18f : 0.7f, 0.12f);
            Circle(s, 0.12f); Up(s, 0.12f, 0.3f); Go(s);
        }

        /// <summary>Tuzak tetiklenince (savaş): her türe özgü patlama/sıçrama.</summary>
        public static void TrapTrigger(Transform parent, TrapType t, Vector3 p, float speed = 1f)
        {
            var ground = new Vector3(p.x, 0.05f, p.z);
            switch (t)
            {
                case TrapType.Fire: Impact(parent, TowerElement.Fire, p, 0.4f, speed); break;
                case TrapType.Poison: Impact(parent, TowerElement.Poison, p, 0.4f, speed); break;
                case TrapType.Frost: Impact(parent, TowerElement.Ice, p, 0.45f, speed); break;
                case TrapType.Shock:
                    Lightning(parent, ground, ground + new Vector3(0f, 0.45f, 0f), 0.1f);
                    Impact(parent, TowerElement.Lightning, p, 0.4f, speed); break;
                case TrapType.Bomb:
                    Impact(parent, TowerElement.Fire, p + new Vector3(0f, 0.15f, 0f), 0.95f, speed);
                    SmokePuff(parent, p + new Vector3(0f, 0.2f, 0f), new Color(0.2f, 0.18f, 0.17f), 5, 0.3f, speed);
                    break;
                case TrapType.Slippery:
                {
                    var w = new Color(0.55f, 0.85f, 1f);
                    Go(Bits(parent, ground, "splash", Drop, 7, 0.12f, 1.3f, Color.white, w, 0.45f, 1.4f, speed));
                    GroundRing(parent, ground, Color.white, w, 0.6f, speed);
                    break;
                }
                default: // Diken, Kapan: vuruş yıldızı + toz
                    SmokePuff(parent, ground, new Color(0.72f, 0.6f, 0.45f), 3, 0.16f, speed);
                    Pop(parent, ground + new Vector3(0f, 0.12f, 0f), "clang", Blast, Color.white, new Color(1f, 0.85f, 0.35f), 0.42f, 0.2f, speed, false, 80f, 2);
                    if (t == TrapType.Snare) GroundRing(parent, ground, new Color(0.85f, 0.85f, 0.9f), new Color(0.5f, 0.5f, 0.55f), 0.5f, speed);
                    break;
            }
        }

        // ================= YAPILAR =================

        /// <summary>Yapıya göre sürekli efekt: baca dumanı, altın pırıltısı, demirci kıvılcımı, büyü yıldızları... topY: yapının tepesi.</summary>
        public static void BuildingIdle(Transform parent, BuildingType t, Vector3 basePos, float topY, int level)
        {
            if (!GraphicsFx.High) return; // düşük grafik: süs efekti yok
            var top = new Vector3(basePos.x, topY, basePos.z);
            switch (t)
            {
                case BuildingType.VillagerHouse:
                case BuildingType.Barracks:
                {
                    var sm = Loop(parent, top + new Vector3(0.12f, 0f, 0.1f), "chimney", Puff, Color.white, new Color(0.8f, 0.82f, 0.9f), 1.1f, 1.9f, 0.2f); Up(sm, 0.28f, 0.4f); Go(sm);
                    if (t == BuildingType.Barracks) Embers(parent, basePos + new Vector3(-0.3f, 0.35f, -0.3f), 2.5f);
                    break;
                }
                case BuildingType.GoldMine:
                case BuildingType.Bank:
                    Glints(parent, top - new Vector3(0f, topY * 0.4f, 0f), new Color(1f, 0.82f, 0.25f), 0.35f, 1.4f + level * 0.04f);
                    break;
                case BuildingType.IronMine:
                case BuildingType.IronDepot:
                    Embers(parent, basePos + new Vector3(0.2f, 0.3f, -0.2f), 3.5f);
                    break;
                case BuildingType.StoneQuarry:
                case BuildingType.StoneDepot:
                {
                    var d = Loop(parent, basePos + new Vector3(0f, 0.12f, 0f), "dust", Puff, new Color(0.88f, 0.83f, 0.74f), new Color(0.75f, 0.7f, 0.62f), 0.8f, 1.2f, 0.18f); Circle(d, 0.34f); Up(d, 0.05f, 0.15f); Go(d);
                    break;
                }
                case BuildingType.Forest:
                case BuildingType.LumberDepot:
                {
                    var lf = Loop(parent, top, "leaves", Shard, new Color(0.55f, 0.85f, 0.3f), new Color(0.98f, 0.75f, 0.25f), 1.2f, 2.4f, 0.11f); Sphere(lf, 0.35f); Up(lf, -0.25f, -0.12f); Noise(lf, 0.25f, 0.7f); Spin(lf, 120f); Go(lf);
                    break;
                }
                case BuildingType.University:
                {
                    var c = Colors(TowerElement.Magic);
                    var o = Loop(parent, top, "academy", Twinkle, Color.white, c.Mid, 3.5f, 1.6f, 0.15f); Circle(o, 0.3f); Orbit(o, 1.6f, 0.05f, 0.15f); Spin(o, 120f); Go(o);
                    break;
                }
            }
            if (level >= 10) Glints(parent, top, new Color(1f, 0.9f, 0.5f), 0.3f, 0.7f); // yüksek seviye: hafif parıltı
        }

        /// <summary>İnşaat/yükseltme sürüyor: tombul toz bulutları + çekiç yıldızı.</summary>
        public static void Construction(Transform parent, Vector3 basePos)
        {
            var d = Loop(parent, basePos + new Vector3(0f, 0.08f, 0f), "builddust", Puff, new Color(0.95f, 0.86f, 0.7f), new Color(0.8f, 0.7f, 0.55f), 2.6f, 0.9f, 0.24f); Circle(d, 0.42f); Up(d, 0.1f, 0.25f); Go(d);
            var h = Loop(parent, basePos + new Vector3(0.22f, 0.5f, -0.3f), "hammer", Blast, Color.white, new Color(1f, 0.85f, 0.3f), 0f, 0.22f, 0.3f); Sphere(h, 0.12f); Spin(h, 0f);
            var em = h.emission; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1, 1, 0, 0.55f) }); Go(h);
        }

        /// <summary>Yükseltme bitti: altın patlama, yerde halka, fışkıran yıldızlar.</summary>
        public static void LevelUpBurst(Transform parent, Vector3 basePos)
        {
            Color a = new Color(1f, 0.95f, 0.55f), b = new Color(1f, 0.72f, 0.15f);
            var p = basePos + new Vector3(0f, 0.6f, 0f);
            Pop(parent, p, "lvlblast", Blast, b, a, 1.9f, 0.45f, 1f, false, 60f);
            var st = Bits(parent, p, "lvlstars", Twinkle, 16, 0.26f, 3.2f, Color.white, b, 1.1f, 0.7f, 1f); Go(st);
            GroundRing(parent, new Vector3(basePos.x, 0.05f, basePos.z), a, b, 2f);
        }

        private static void Embers(Transform parent, Vector3 p, float rate)
        {
            var c = Colors(TowerElement.Fire);
            var e = Loop(parent, p, "embers", Drop, c.Core, c.Mid, rate, 0.8f, 0.07f); Sphere(e, 0.06f, true); Up(e, 0.3f, 0.6f); Noise(e, 0.2f); Go(e);
        }

        private static void Glints(Transform parent, Vector3 p, Color c, float radius, float rate)
        {
            var g = Loop(parent, p, "glint", Twinkle, Color.white, c, rate, 0.6f, 0.2f); Sphere(g, radius); Go(g);
        }

        // ================= SAVAŞ: ÇÖKME, ÖLÜM, KONFETİ =================

        /// <summary>Yapı yıkıldı: çizgi film patlaması, tombul toz bulutları, savrulan moloz, yerde şok halkası.</summary>
        public static void Collapse(Transform parent, Vector3 basePos, float scale = 1f, float speed = 1f)
        {
            var dustC = new Color(0.62f, 0.55f, 0.46f);
            SmokePuff(parent, basePos + new Vector3(0f, 0.25f, 0f), new Color(0.93f, 0.84f, 0.7f), 9, 0.5f * scale, speed);
            Pop(parent, basePos + new Vector3(0f, 0.5f * scale, 0f), "boom", Blast, new Color(1f, 0.5f, 0.12f), new Color(1f, 0.85f, 0.3f), 1.7f * scale, 0.34f, speed, false, 50f, 2);
            // moloz: küçük taş/tahta parçaları (ışıklı küp örgüsü), yerçekimiyle düşer
            var deb = PS(parent, basePos + new Vector3(0f, 0.5f * scale, 0f), "debris", VillageArt.Mat(new Color(0.42f, 0.38f, 0.34f)), false, 1.6f, 16);
            Life(deb, 0.8f, 1.2f, 0.06f * scale, 0.13f * scale, 1.5f * scale, 3f * scale); Sphere(deb, 0.2f * scale, true); Burst(deb, 12); Gravity(deb, 1.6f);
            var mm = deb.main; mm.startRotation3D = true; mm.startRotationX = new ParticleSystem.MinMaxCurve(0f, 6.28f); mm.startRotationY = new ParticleSystem.MinMaxCurve(0f, 6.28f); mm.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            var rot = deb.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true; rot.x = new ParticleSystem.MinMaxCurve(-6f, 6f); rot.y = new ParticleSystem.MinMaxCurve(-6f, 6f); rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var r = deb.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = CubeMesh();
            var col = deb.collision; col.enabled = true; col.type = ParticleSystemCollisionType.Planes; col.SetPlane(0, PlaneAt(basePos.y)); col.bounce = 0.3f; col.dampen = 0.5f;
            Speed(deb, speed); Go(deb);
            GroundRing(parent, new Vector3(basePos.x, 0.05f, basePos.z), new Color(0.9f, 0.85f, 0.75f), dustC, 1.8f * scale, speed);
        }

        /// <summary>Asker sahaya indi: toz bulutları ve halka.</summary>
        public static void DeployPuff(Transform parent, Vector3 p)
        {
            Go(Bits(parent, p, "deploydust", Puff, 6, 0.2f, 1f, new Color(0.95f, 0.88f, 0.74f), new Color(0.82f, 0.73f, 0.58f), 0.5f, 0f, 1f));
            GroundRing(parent, p, new Color(1f, 0.85f, 0.45f), new Color(1f, 0.5f, 0.2f), 0.7f);
        }

        /// <summary>Ağır hasarlı yapının sürekli dumanı; burning ise alev dilleri de çıkar.</summary>
        public static Transform DamageSmoke(Transform parent, Vector3 ground, bool burning, float topY)
        {
            var root = new GameObject("fx_damage").transform;
            root.SetParent(parent, false);
            root.position = ground;
            var sc = burning ? new Color(0.34f, 0.3f, 0.34f) : new Color(0.72f, 0.7f, 0.72f);
            var s = Loop(root, ground + new Vector3(0f, topY, 0f), "dmgsmoke", Puff, sc, sc, burning ? 3f : 1.6f, 1.3f, 0.28f); Sphere(s, 0.1f); Up(s, 0.35f, 0.6f); Go(s);
            if (burning)
            {
                var c = Colors(TowerElement.Fire);
                for (int k = 0; k < 2; k++)
                {
                    var f = Loop(root, ground + new Vector3(k == 0 ? 0.16f : -0.14f, topY * (k == 0 ? 0.75f : 0.5f), k == 0 ? -0.3f : -0.26f), "dmgfire", Flame, c.Mid, c.Outer, 5f, 0.5f, 0.24f); Circle(f, 0.08f); Up(f, 0.25f, 0.5f); Go(f);
                }
            }
            return root;
        }

        /// <summary>Yıkılan yapının yerinde yanık izi ve sönmekte olan köz dumanı (savaş bitene kadar).</summary>
        public static Transform Scorch(Transform parent, Vector3 ground, float speed)
        {
            var root = new GameObject("fx_scorch").transform;
            root.SetParent(parent, false);
            root.position = ground;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(root, false);
            q.transform.localPosition = new Vector3(0f, 0.035f, 0f);
            q.transform.localRotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            q.transform.localScale = Vector3.one * 1.35f;
            var mr = q.GetComponent<MeshRenderer>();
            if (scorchMat == null) { scorchMat = new Material(Mat(Smoke, false)); scorchMat.SetColor("_Color", new Color(0.10f, 0.07f, 0.05f, 0.5f)); }
            mr.sharedMaterial = scorchMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var sc = new Color(0.45f, 0.42f, 0.45f);
            var s = Loop(root, ground + new Vector3(0f, 0.15f, 0f), "scorchsmoke", Puff, sc, sc, 1.1f, 1.5f, 0.24f); Circle(s, 0.2f); Up(s, 0.25f, 0.45f); Speed(s, speed); Go(s);
            Embers(root, ground + new Vector3(0f, 0.1f, 0f), 2f);
            return root;
        }
        private static Material scorchMat;

        /// <summary>Asker vuruldu: beyaz vuruş yıldızı; savrulup düştüğü yerde (delay sn sonra) toz bulutu ve uçuşan yıldızlar.</summary>
        public static void SoldierDeath(Transform parent, Vector3 p, Vector3 land, float delay)
        {
            Pop(parent, p + new Vector3(0f, 0.3f, 0f), "ko", Blast, Color.white, new Color(1f, 0.8f, 0.3f), 0.6f, 0.22f, 1f, false, 80f, 2);
            var d = Bits(parent, land, "deathdust", Puff, 5, 0.22f, 0.8f, new Color(0.95f, 0.9f, 0.82f), new Color(0.8f, 0.74f, 0.68f), 0.6f, 0f, 1f);
            var st = Bits(parent, land + new Vector3(0f, 0.2f, 0f), "deathstars", Twinkle, 4, 0.17f, 0.9f, Color.white, new Color(1f, 0.9f, 0.45f), 0.8f, -0.12f, 1f);
            foreach (var s in new[] { d, st }) { var m = s.main; m.startDelay = delay; Go(s); }
        }

        /// <summary>Zafer: renkli konfeti yağmuru.</summary>
        public static void Confetti(Transform parent, Vector3 p)
        {
            var c = PS(parent, p, "confetti", Mat(Glow, false), false, 3f, 80);
            Life(c, 2f, 3f, 0.05f, 0.09f, 2f, 4f); Sphere(c, 1.5f, true); Burst(c, 70); Gravity(c, 0.35f); Noise(c, 0.6f, 1f); Spin(c, 360f);
            var m = c.main;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.3f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.2f), 0.33f), new GradientColorKey(new Color(0.3f, 0.85f, 0.4f), 0.66f), new GradientColorKey(new Color(0.35f, 0.6f, 1f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            m.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
            var r = c.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = CubeMesh();
            r.sharedMaterial = VillageArt.Mat(Color.white, 0.4f, 0.4f);
            var sz = c.sizeOverLifetime; sz.enabled = true; sz.separateAxes = true;
            sz.x = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 1f, 1f, 1f)); sz.y = new ParticleSystem.MinMaxCurve(0.15f, Curve(0f, 1f, 1f, 1f)); sz.z = new ParticleSystem.MinMaxCurve(0.6f, Curve(0f, 1f, 1f, 1f));
            var rot = c.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true; rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f); rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
            var mm = c.main; mm.startRotation3D = true;
            Go(c);
        }

        private static Mesh cube;
        private static Mesh CubeMesh()
        {
            if (cube != null) return cube;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return cube;
        }

        private static Transform plane;
        private static Transform PlaneAt(float y)
        {
            if (plane == null) { plane = new GameObject("FxGroundPlane").transform; Object.DontDestroyOnLoad(plane.gameObject); }
            plane.position = new Vector3(0f, y + 0.02f, 0f);
            return plane;
        }

        // ================= YILDIRIM =================

        /// <summary>Çizgi film yıldırımı (mürekkep kenarlı zikzak + küçük dal). dur sn sonra silinir.</summary>
        public static GameObject Lightning(Transform parent, Vector3 a, Vector3 b, float dur = 0.22f)
        {
            var c = new Color(1f, 0.82f, 0.12f);
            var g = new GameObject("fx_lightning");
            g.transform.SetParent(parent, false);
            var pts = Jagged(a, b, 8, 0.14f);
            int k = Random.Range(2, 6);
            var branch = Jagged(pts[k], pts[k] + (b - a).normalized * 0.25f + Random.insideUnitSphere * 0.3f, 3, 0.06f);
            foreach (var path in new[] { pts, branch }) // mürekkep kenar, renkli gövde, beyaz çekirdek
            {
                float w = path == pts ? 1f : 0.6f;
                Line(g.transform, path, new Color(0.10f, 0.06f, 0.04f), 0.17f * w, 1); Line(g.transform, path, c, 0.11f * w, 2); Line(g.transform, path, Color.white, 0.045f * w, 3);
            }
            Object.Destroy(g, dur);
            return g;
        }

        private static Vector3[] Jagged(Vector3 a, Vector3 b, int segs, float amp)
        {
            var p = new Vector3[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                p[i] = Vector3.Lerp(a, b, i / (float)segs);
                if (i > 0 && i < segs) p[i] += Random.insideUnitSphere * amp;
            }
            return p;
        }

        private static void Line(Transform parent, Vector3[] pts, Color c, float width, int order)
        {
            var go = new GameObject("bolt");
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = pts.Length;
            lr.SetPositions(pts);
            lr.widthMultiplier = width;
            lr.sharedMaterial = Mat(Texture2D.whiteTexture, false); lr.sortingOrder = order;
            lr.textureMode = LineTextureMode.Stretch;
            lr.alignment = LineAlignment.View;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.startColor = c; lr.endColor = c;
        }
    }
}
