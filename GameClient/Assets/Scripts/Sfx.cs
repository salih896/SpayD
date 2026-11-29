using UnityEngine;

namespace GameClient
{
    /// <summary>
    /// Oyun sesleri (kullanıcı isteği 29.11.2026 "oyunda sesler ekle"): tüm efektler ve müzik çalışma anında kodla
    /// sentezlenir (dış ses dosyası yok, indirme/lisans yok, APK boyutu artmaz). 2B sesler, küçük kaynak havuzu;
    /// aynı sesin çok sık tekrarı kısılır. Açık/kapalı ayarı PlayerPrefs'te.
    /// </summary>
    public static class Sfx
    {
        public enum Id { Click, Coin, Build, LevelUp, Reward, Arrow, Bolt, Fire, Ice, Zap, Magic, Poison, Hit, Explosion, Crumble, Deploy, Trap, Victory, Defeat, Swing, Count }

        private const int Rate = 22050;
        private static AudioClip[] clips;
        private static AudioSource[] pool;
        private static AudioSource music;
        private static float[] lastPlay;
        private static int next;
        private static System.Random rng = new System.Random(5);

        public static bool On
        {
            get => PlayerPrefs.GetInt("sfx_on", 1) == 1;
            set => PlayerPrefs.SetInt("sfx_on", value ? 1 : 0);
        }

        public static bool MusicOn
        {
            get => PlayerPrefs.GetInt("music_on", 1) == 1;
            set { PlayerPrefs.SetInt("music_on", value ? 1 : 0); if (music != null) { if (value) music.Play(); else music.Stop(); } }
        }

        /// <summary>Sesleri üretir, kaynak havuzunu kurar, müziği başlatır (bir kez).</summary>
        public static void Init(Transform host)
        {
            if (pool != null) return;
            clips = new AudioClip[(int)Id.Count];
            for (int i = 0; i < clips.Length; i++) clips[i] = Make((Id)i);
            lastPlay = new float[clips.Length];
            pool = new AudioSource[12];
            for (int i = 0; i < pool.Length; i++) { pool[i] = host.gameObject.AddComponent<AudioSource>(); pool[i].playOnAwake = false; pool[i].spatialBlend = 0f; }
            music = host.gameObject.AddComponent<AudioSource>();
            music.clip = MakeMusic(); music.loop = true; music.volume = 0.22f; music.playOnAwake = false;
            if (MusicOn) music.Play();
        }

        /// <summary>Efekt çal: hafif rastgele perde; aynı ses 50 ms içinde tekrar çalmaz (savaşta yüzlerce vuruş).</summary>
        public static void Play(Id id, float vol = 1f, float pitchVar = 0.06f)
        {
            if (pool == null || !On) return;
            int k = (int)id;
            if (Time.unscaledTime - lastPlay[k] < 0.05f) return;
            lastPlay[k] = Time.unscaledTime;
            var src = pool[next++ % pool.Length];
            src.pitch = 1f + ((float)rng.NextDouble() * 2f - 1f) * pitchVar;
            src.PlayOneShot(clips[k], Mathf.Clamp01(vol) * 0.8f);
        }

        // ---- asker sesleri (kullanıcı isteği 29.11.2026 "her karakterin sesi olsun"): tür başına kısa "konuşma" mırıltısı ----
        // (taban perde Hz, hece sayısı, hece süresi sn, nefes/gürültü oranı) — sıra SoldierType ile aynı
        private static readonly float[,] VoiceParams =
        {
            { 160, 2, 0.12f, 0.15f }, { 200, 3, 0.09f, 0.10f }, { 130, 3, 0.14f, 0.05f }, { 520, 5, 0.06f, 0.10f }, { 180, 3, 0.10f, 0.20f },
            { 170, 2, 0.11f, 0.15f }, { 950, 4, 0.07f, 0.00f }, { 75, 2, 0.22f, 0.25f }, { 60, 3, 0.15f, 0.60f }, { 110, 2, 0.18f, 0.50f },
            { 140, 2, 0.13f, 0.10f }, { 230, 2, 0.10f, 0.70f }, { 260, 3, 0.12f, 0.05f }, { 190, 2, 0.12f, 0.15f }, { 300, 4, 0.07f, 0.30f },
        };
        private static AudioClip[] voices;

        /// <summary>Asker türünün sesi (kışlada dokununca/eğitilince).</summary>
        public static void PlayVoice(int type)
        {
            if (pool == null || !On) return;
            if (voices == null) { voices = new AudioClip[VoiceParams.GetLength(0)]; for (int i = 0; i < voices.Length; i++) voices[i] = MakeVoice(i); }
            if (type < 0 || type >= voices.Length) return;
            var src = pool[next++ % pool.Length];
            src.pitch = 1f + ((float)rng.NextDouble() * 2f - 1f) * 0.05f;
            src.PlayOneShot(voices[type], 0.75f);
        }

        /// <summary>Heceli mırıltı: temel ton + 2 üst harmonik, hece başına inip çıkan perde, titreşim, hecenin başında nefes.</summary>
        private static AudioClip MakeVoice(int type)
        {
            float f0 = VoiceParams[type, 0], len = VoiceParams[type, 2], breath = VoiceParams[type, 3];
            int syl = (int)VoiceParams[type, 1];
            var b = Buf(syl * len + 0.15f);
            for (int s = 0; s < syl; s++)
            {
                float st = s * len, f = f0 * (s % 2 == 0 ? 1f : 1.18f) * (1f + 0.08f * (float)rng.NextDouble());
                float fe = f * (s == syl - 1 ? 0.8f : 1.05f); // son hece aşağı iner (cümle sonu)
                int s0 = (int)(st * Rate), n = (int)(len * 0.92f * Rate);
                double ph = 0;
                for (int i = 0; i < n && s0 + i < b.Length; i++)
                {
                    float t = i / (float)Rate, k = i / (float)n;
                    float fr = Mathf.Lerp(f, fe, k) * (1f + 0.03f * Mathf.Sin(t * 38f));
                    ph += fr / Rate;
                    float p = (float)(ph - System.Math.Floor(ph)) * 6.2832f;
                    float v = Mathf.Sin(p) + 0.5f * Mathf.Sin(2f * p) + 0.28f * Mathf.Sin(3f * p);
                    float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k * 1.15f));
                    b[s0 + i] += v * env * 0.35f * (1f - breath * 0.7f);
                }
                if (breath > 0f) Noise(b, st, len * 0.9f, 0.35f, 0.5f * breath, 9f, 0.01f);
            }
            return Clip("Voice" + type, b);
        }

        // ================= sentez =================
        private static float[] Buf(float sec) => new float[Mathf.CeilToInt(sec * Rate)];

        /// <summary>Ton: frekans f0→f1 kayar; dalga 0 sinüs, 1 üçgen, 2 kare, 3 testere; atak + üstel sönüm.</summary>
        private static void Tone(float[] b, float start, float dur, float f0, float f1, int wave, float gain, float attack = 0.005f, float decay = 6f)
        {
            int s0 = (int)(start * Rate), n = (int)(dur * Rate);
            double ph = 0;
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                float t = i / (float)Rate, k = i / (float)n;
                float f = Mathf.Lerp(f0, f1, k);
                ph += f / Rate;
                float p = (float)(ph - System.Math.Floor(ph));
                float w = wave == 0 ? Mathf.Sin(p * 6.2832f) : wave == 1 ? 1f - 4f * Mathf.Abs(p - 0.5f) : wave == 2 ? (p < 0.5f ? 0.6f : -0.6f) : (2f * p - 1f) * 0.6f;
                float env = Mathf.Min(1f, t / attack) * Mathf.Exp(-decay * t);
                b[s0 + i] += w * env * gain;
            }
        }

        /// <summary>Gürültü: tek kutuplu alçak geçiren süzgeç (cut 0..1, küçük = boğuk), üstel sönüm.</summary>
        private static void Noise(float[] b, float start, float dur, float cut, float gain, float decay = 8f, float attack = 0.003f)
        {
            int s0 = (int)(start * Rate), n = (int)(dur * Rate);
            float y = 0f;
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                float t = i / (float)Rate;
                y += cut * (((float)rng.NextDouble() * 2f - 1f) - y);
                b[s0 + i] += y * Mathf.Min(1f, t / attack) * Mathf.Exp(-decay * t) * gain;
            }
        }

        /// <summary>Telli çalgı (Karplus-Strong): ud/lavta tınısı, ok yayı gerilimi.</summary>
        private static void Pluck(float[] b, float start, float freq, float dur, float gain, float damp = 0.996f)
        {
            int s0 = (int)(start * Rate), n = (int)(dur * Rate), len = Mathf.Max(2, (int)(Rate / freq));
            var ring = new float[len];
            for (int i = 0; i < len; i++) ring[i] = (float)rng.NextDouble() * 2f - 1f;
            int idx = 0;
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                float v = ring[idx];
                int nx = (idx + 1) % len;
                ring[idx] = (v + ring[nx]) * 0.5f * damp;
                idx = nx;
                b[s0 + i] += v * gain * Mathf.Min(1f, i / 30f);
            }
        }

        private static AudioClip Clip(string name, float[] b)
        {
            float peak = 0.0001f;
            foreach (var v in b) peak = Mathf.Max(peak, Mathf.Abs(v));
            float k = peak > 0.95f ? 0.95f / peak : 1f; // taşma (cızırtı) olmasın
            for (int i = 0; i < b.Length; i++) b[i] *= k;
            var c = AudioClip.Create(name, b.Length, 1, Rate, false);
            c.SetData(b, 0);
            return c;
        }

        private static float N(int semi) => 440f * Mathf.Pow(2f, semi / 12f); // A4'e göre yarım ton

        private static AudioClip Make(Id id)
        {
            float[] b;
            switch (id)
            {
                case Id.Click: b = Buf(0.06f); Tone(b, 0, 0.05f, 1050, 900, 1, 0.5f, 0.001f, 60f); Tone(b, 0, 0.03f, 2100, 1900, 0, 0.15f, 0.001f, 90f); break;
                case Id.Coin: b = Buf(0.25f); Tone(b, 0, 0.08f, N(15), N(15), 0, 0.5f, 0.002f, 20f); Tone(b, 0.06f, 0.18f, N(22), N(22), 0, 0.45f, 0.002f, 14f); break;
                case Id.Build: b = Buf(0.35f); Noise(b, 0, 0.25f, 0.08f, 0.9f, 14f); Tone(b, 0, 0.3f, 140, 70, 0, 0.7f, 0.002f, 12f); Noise(b, 0.12f, 0.12f, 0.3f, 0.35f, 30f); break;
                case Id.LevelUp:
                    b = Buf(1.1f);
                    for (int i = 0; i < 4; i++) Tone(b, i * 0.09f, 0.3f, N(3 + new[] { 0, 4, 7, 12 }[i]), N(3 + new[] { 0, 4, 7, 12 }[i]), 1, 0.4f, 0.004f, 7f);
                    Tone(b, 0.36f, 0.7f, N(15), N(15), 0, 0.35f, 0.01f, 3.5f); Tone(b, 0.36f, 0.7f, N(19), N(19), 0, 0.25f, 0.01f, 3.5f); break;
                case Id.Reward: b = Buf(0.7f); for (int i = 0; i < 3; i++) Tone(b, i * 0.08f, 0.5f, N(10 + i * 4), N(10 + i * 4), 0, 0.4f, 0.002f, 6f); break;
                case Id.Arrow: b = Buf(0.3f); Pluck(b, 0, 196f, 0.22f, 0.5f, 0.99f); Noise(b, 0.02f, 0.2f, 0.5f, 0.25f, 14f, 0.04f); break;
                case Id.Bolt: b = Buf(0.4f); Pluck(b, 0, 98f, 0.3f, 0.7f, 0.992f); Tone(b, 0, 0.12f, 120, 60, 0, 0.5f, 0.001f, 25f); Noise(b, 0.03f, 0.3f, 0.3f, 0.3f, 10f, 0.05f); break;
                case Id.Fire: b = Buf(0.55f); Noise(b, 0, 0.5f, 0.05f, 1f, 5f, 0.06f); Tone(b, 0, 0.4f, 90, 160, 0, 0.3f, 0.05f, 6f); break;
                case Id.Ice: b = Buf(0.5f); Tone(b, 0, 0.35f, 2400, 1300, 0, 0.35f, 0.002f, 9f); Tone(b, 0.04f, 0.4f, 3100, 2200, 0, 0.2f, 0.002f, 8f); Noise(b, 0, 0.15f, 0.8f, 0.15f, 25f); break;
                case Id.Zap: b = Buf(0.35f); for (int i = 0; i < 6; i++) Tone(b, i * 0.04f, 0.06f, 300 + (float)rng.NextDouble() * 900, 200, 3, 0.35f, 0.001f, 30f); Noise(b, 0, 0.3f, 0.9f, 0.3f, 12f); break;
                case Id.Magic: b = Buf(0.5f); Tone(b, 0, 0.45f, 520, 1250, 0, 0.4f, 0.02f, 5f); Tone(b, 0.02f, 0.45f, 780, 1880, 1, 0.15f, 0.02f, 5f); break;
                case Id.Poison: b = Buf(0.45f); for (int i = 0; i < 4; i++) Tone(b, i * 0.08f, 0.1f, 260 + i * 60, 520 + i * 60, 0, 0.35f, 0.005f, 25f); break;
                case Id.Hit: b = Buf(0.18f); Noise(b, 0, 0.12f, 0.25f, 0.7f, 30f); Tone(b, 0, 0.12f, 200, 90, 0, 0.6f, 0.001f, 30f); break;
                case Id.Explosion: b = Buf(1.0f); Noise(b, 0, 0.95f, 0.06f, 1.2f, 4.5f, 0.002f); Tone(b, 0, 0.6f, 75, 35, 0, 0.9f, 0.002f, 5f); Noise(b, 0, 0.1f, 0.6f, 0.4f, 30f); break;
                case Id.Crumble:
                    b = Buf(1.0f); Noise(b, 0, 0.9f, 0.07f, 0.8f, 3.5f, 0.01f);
                    for (int i = 0; i < 8; i++) Noise(b, 0.05f + i * 0.09f + (float)rng.NextDouble() * 0.05f, 0.08f, 0.3f, 0.35f, 40f);
                    Tone(b, 0, 0.4f, 90, 45, 0, 0.5f, 0.005f, 6f); break;
                case Id.Deploy: b = Buf(0.12f); Tone(b, 0, 0.1f, 380, 720, 0, 0.5f, 0.002f, 25f); break;
                case Id.Trap: b = Buf(0.22f); Noise(b, 0, 0.06f, 0.9f, 0.6f, 50f); Tone(b, 0, 0.15f, 320, 140, 2, 0.3f, 0.001f, 25f); break;
                case Id.Victory:
                    b = Buf(1.8f);
                    for (int i = 0; i < 3; i++) Tone(b, i * 0.16f, 0.25f, N(3 + new[] { 0, 4, 7 }[i]), N(3 + new[] { 0, 4, 7 }[i]), 2, 0.3f, 0.005f, 5f);
                    foreach (var semi in new[] { 15, 19, 22 }) { Tone(b, 0.5f, 1.2f, N(semi), N(semi), 1, 0.3f, 0.01f, 2.2f); Tone(b, 0.5f, 1.2f, N(semi), N(semi), 2, 0.08f, 0.01f, 2.2f); }
                    break;
                case Id.Defeat: b = Buf(1.4f); for (int i = 0; i < 3; i++) Tone(b, i * 0.3f, 0.5f, N(-2 - new[] { 0, 4, 9 }[i]), N(-2 - new[] { 0, 4, 9 }[i] - 1), 1, 0.4f, 0.01f, 3.5f); break;
                default: b = Buf(0.14f); Noise(b, 0, 0.12f, 0.35f, 0.5f, 20f, 0.02f); break; // Swing: kılıç savurma
            }
            return Clip(id.ToString(), b);
        }

        /// <summary>
        /// Arka plan müziği: D dorian, 92 BPM, 8 ölçü döngü: ud (telli) ezgisi + yumuşak bordun (D-A) + hafif davul.
        /// </summary>
        private static AudioClip MakeMusic()
        {
            const float beat = 60f / 92f;
            int beats = 32;
            var b = Buf(beats * beat);
            // bordun (dem): D2 + A2 yumuşak üçgen, her ölçü yeniden
            for (int bar = 0; bar < 8; bar++)
            {
                Tone(b, bar * 4 * beat, 4 * beat, N(-31), N(-31), 1, 0.12f, 0.3f, 0.25f);
                Tone(b, bar * 4 * beat, 4 * beat, N(-24), N(-24), 1, 0.07f, 0.3f, 0.25f);
            }
            // ezgi (D dorian; yarım ton A4'e göre): sekizlik notalar, -99 = sus
            int[] mel =
            {
                -7, -99, -5, -3, 0, -3, -5, -7,   -3, -99, 0, 2, 3, 2, 0, -3,
                -5, -99, -3, 0, -3, -5, -7, -10,  -7, -99, -99, -5, -7, -99, -99, -99,
                5, -99, 3, 2, 0, 2, 3, 5,          7, 5, 3, 2, 0, -99, -3, -5,
                -3, 0, -3, -5, -7, -5, -3, 0,      -7, -99, -99, -99, -7, -99, -99, -99,
            };
            for (int i = 0; i < mel.Length; i++)
                if (mel[i] > -99) Pluck(b, i * beat * 0.5f, N(mel[i]), beat * 1.2f, 0.32f, 0.997f);
            // hafif davul: her vuruşta yumuşak tok ses, ölçü başında daha güçlü
            for (int i = 0; i < beats; i++)
            {
                Tone(b, i * beat, 0.2f, 110, 55, 0, i % 4 == 0 ? 0.22f : 0.1f, 0.002f, 18f);
                if (i % 2 == 1) Noise(b, i * beat, 0.06f, 0.5f, 0.05f, 45f);
            }
            return Clip("Music", b);
        }
    }
}
