using System;
using UnityEngine;

namespace GameClient
{
    /// <summary>
    /// Köyün ışığı (yalnızca görsel). Varsayılan "büyülü gece" (approved #192); Ayarlar'dan gerçek saat ya da hep gündüz seçilir.
    /// Gerçek saat:
    /// şafak (pembe), gündüz, gün batımı (turuncu, uzun gölge), gece (okunaklı mavi ay ışığı). Geçişler yumuşak.
    /// Gece binalarda pencere ışıkları yanar (FxKit.NightGlow).
    /// </summary>
    public sealed class DayCycle : MonoBehaviour
    {
        private const string Key = "daynight_mode";
        private struct Look { public float Hour; public Color Sun; public float Intensity, Pitch; public Color Sky, Eq, Ground, Bg, Fog; }

        // saat sırasına göre anahtar kareler (24 saatlik döngü)
        private static readonly Look[] Keys =
        {
            // akşam ve gece ışığı yumuşak: güneş turuncusu yeşili zeytin rengine çevirmesin, köy her saatte okunur kalsın
            new Look { Hour = 0f, Sun = new Color(0.86f, 0.90f, 1f), Intensity = 1f, Pitch = 52f, Sky = new Color(0.66f, 0.71f, 0.83f), Eq = new Color(0.52f, 0.55f, 0.62f), Ground = new Color(0.31f, 0.31f, 0.34f), Bg = new Color(0.12f, 0.17f, 0.33f), Fog = new Color(0.18f, 0.25f, 0.42f) },
            new Look { Hour = 5.5f, Sun = new Color(0.86f, 0.90f, 1f), Intensity = 1f, Pitch = 52f, Sky = new Color(0.66f, 0.71f, 0.83f), Eq = new Color(0.52f, 0.55f, 0.62f), Ground = new Color(0.31f, 0.31f, 0.34f), Bg = new Color(0.12f, 0.17f, 0.33f), Fog = new Color(0.18f, 0.25f, 0.42f) },
            new Look { Hour = 7f, Sun = new Color(1f, 0.86f, 0.76f), Intensity = 1.35f, Pitch = 36f, Sky = new Color(0.9f, 0.84f, 0.94f), Eq = new Color(0.76f, 0.69f, 0.7f), Ground = new Color(0.36f, 0.31f, 0.31f), Bg = new Color(0.96f, 0.78f, 0.74f), Fog = new Color(0.93f, 0.8f, 0.79f) },
            new Look { Hour = 9f, Sun = new Color(1f, 0.95f, 0.86f), Intensity = 1.6f, Pitch = 52f, Sky = new Color(0.88f, 0.93f, 1f), Eq = new Color(0.74f, 0.76f, 0.7f), Ground = new Color(0.38f, 0.35f, 0.3f), Bg = new Color(0.52f, 0.78f, 0.95f), Fog = new Color(0.68f, 0.84f, 0.94f) },
            new Look { Hour = 16.5f, Sun = new Color(1f, 0.95f, 0.86f), Intensity = 1.6f, Pitch = 52f, Sky = new Color(0.88f, 0.93f, 1f), Eq = new Color(0.74f, 0.76f, 0.7f), Ground = new Color(0.38f, 0.35f, 0.3f), Bg = new Color(0.52f, 0.78f, 0.95f), Fog = new Color(0.68f, 0.84f, 0.94f) },
            new Look { Hour = 18.5f, Sun = new Color(1f, 0.85f, 0.71f), Intensity = 1.4f, Pitch = 34f, Sky = new Color(0.88f, 0.78f, 0.9f), Eq = new Color(0.72f, 0.70f, 0.74f), Ground = new Color(0.36f, 0.3f, 0.31f), Bg = new Color(0.98f, 0.72f, 0.54f), Fog = new Color(0.95f, 0.75f, 0.62f) },
            new Look { Hour = 20.5f, Sun = new Color(0.86f, 0.90f, 1f), Intensity = 1f, Pitch = 52f, Sky = new Color(0.66f, 0.71f, 0.83f), Eq = new Color(0.52f, 0.55f, 0.62f), Ground = new Color(0.31f, 0.31f, 0.34f), Bg = new Color(0.12f, 0.17f, 0.33f), Fog = new Color(0.18f, 0.25f, 0.42f) },
            new Look { Hour = 24f, Sun = new Color(0.86f, 0.90f, 1f), Intensity = 1f, Pitch = 52f, Sky = new Color(0.66f, 0.71f, 0.83f), Eq = new Color(0.52f, 0.55f, 0.62f), Ground = new Color(0.31f, 0.31f, 0.34f), Bg = new Color(0.12f, 0.17f, 0.33f), Fog = new Color(0.18f, 0.25f, 0.42f) }
        };

        private static DayCycle inst;
        private Light sun;
        private Camera cam;
        private float next;

        /// <summary>0 büyülü gece, 1 gerçek saat, 2 hep gündüz.</summary>
        public static int Mode
        {
            get { try { return PlayerPrefs.GetInt(Key, 0); } catch { return 0; } }
            set { try { PlayerPrefs.SetInt(Key, value); PlayerPrefs.Save(); } catch { } if (inst != null) inst.next = 0f; }
        }

        /// <summary>0 = gündüz, 1 = tam gece (pencere ışıkları bu değere göre yanar).</summary>
        public static float Night { get; private set; }

        /// <summary>Gece/gündüz eşiği geçildi (bir kez okunur).</summary>
        public static bool NightChanged;

        public static void Setup(Camera c, Light s)
        {
            if (inst == null)
            {
                var go = new GameObject("DayCycle");
                DontDestroyOnLoad(go);
                inst = go.AddComponent<DayCycle>();
            }
            inst.cam = c; inst.sun = s; inst.next = 0f;
        }

        private void Update()
        {
            if (Time.unscaledTime < next || sun == null || cam == null) return;
            next = Time.unscaledTime + 2f;
            Apply(Mode == 0 ? 22f : Mode == 1 ? (float)DateTime.Now.TimeOfDay.TotalHours : 12f);
        }

        private void Apply(float hour)
        {
            Look a = Keys[0], b = Keys[1];
            for (int i = 0; i < Keys.Length - 1; i++) if (hour >= Keys[i].Hour && hour <= Keys[i + 1].Hour) { a = Keys[i]; b = Keys[i + 1]; break; }
            float k = b.Hour > a.Hour ? Mathf.SmoothStep(0f, 1f, (hour - a.Hour) / (b.Hour - a.Hour)) : 0f;
            sun.color = Color.Lerp(a.Sun, b.Sun, k);
            sun.intensity = Mathf.Lerp(a.Intensity, b.Intensity, k);
            sun.transform.rotation = Quaternion.Euler(Mathf.Lerp(a.Pitch, b.Pitch, k), -35f, 0f);
            RenderSettings.ambientSkyColor = Color.Lerp(a.Sky, b.Sky, k);
            RenderSettings.ambientEquatorColor = Color.Lerp(a.Eq, b.Eq, k);
            RenderSettings.ambientGroundColor = Color.Lerp(a.Ground, b.Ground, k);
            cam.backgroundColor = Color.Lerp(a.Bg, b.Bg, k);
            RenderSettings.fogColor = Color.Lerp(a.Fog, b.Fog, k);
            float intensity = sun.intensity;
            bool wasNight = Night > 0.5f;
            Night = Mathf.Clamp01((1.35f - intensity) / 0.35f); // 1,0 yoğunluk = tam gece
            VillageArt.TintGrass(Color.Lerp(Color.white, new Color(0.62f, 0.76f, 0.95f), Night)); // gece çimeni turkuaza çalar
            GraphicsFx.SetNight(Night);
            if (!GraphicsFx.High) // düşük grafikte pozlama efekti yok: gece ışıkla açılır
            {
                float lift = 1f + 0.35f * Night;
                sun.intensity *= lift; RenderSettings.ambientSkyColor *= lift; RenderSettings.ambientEquatorColor *= lift; RenderSettings.ambientGroundColor *= lift;
            }
            if ((Night > 0.5f) != wasNight) NightChanged = true; // pencere ışıkları için köy yeniden çizilir
        }
    }
}
