using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Village;

namespace GameClient
{
    /// <summary>
    /// Oynanabilir oyun istemcisi (prototip arayüz). Tüm kurallar Core'dadır (GameState); burası görünüm, girdi ve kayıttır.
    /// Dosyalar: VillageBootstrap.cs (çekirdek+girdi), .View (çizim), .Ui (paneller), .Battle (savaş).
    /// Sahneye elle eklemek gerekmez; oyun başlayınca kendini oluşturur.
    /// </summary>
    public sealed partial class VillageBootstrap : MonoBehaviour
    {
        private enum Tool { Pan, Select }
        private enum Tab { Village, Barracks, Research, Quests, Attack, Menu, TestArmy, Guild, Shop, Live }

        private GameState g;
        private DefenseSetup view;
        private VillageLayout layout => view.Layout;
        private Tool tool = Tool.Select;
        private Tab tab = Tab.Village;
        private Camera cam;
        private Vector3 target;
        private float zoom = 8f;
        private Transform viewRoot;
        private Material baseMat;
        private readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();
        private bool dirty = true;
        private bool valid;
        private string validationError = "";
        private string toast = "";
        private float toastUntil;
        private float uiScale = 1f;
        private Vector2 uiOffset; // güvenli alan (çentik/kamera deliği) sol-üst köşesi, piksel

        /// <summary>Ekran pikseli (alt-sol köken) → arayüz koordinatı (ölçekli, güvenli alan içi).</summary>
        private Vector2 ScreenToGui(Vector2 screen) => new Vector2((screen.x - uiOffset.x) / uiScale, (Screen.height - screen.y - uiOffset.y) / uiScale);
        private readonly List<Rect> uiRects = new List<Rect>();
        private GridPos lastPainted = new GridPos(-1, -1);
        private bool dragBlocked;
        private float prevPinch = -1f;
        private float saveAcc;
        private long lastUnix; // oyun durumunun ilerletildiği an (gerçek saat): savaşta ya da arka planda geçen süre de sayılır
        private readonly List<string> log = new List<string>();
        private readonly List<string> popups = new List<string>();
        private GridPos selCell = new GridPos(-1, -1);
        private Vector2 pressStart;
        private bool dragging;

        private static string SavePath => Path.Combine(Application.persistentDataPath, online ? "save-online.txt" : "save.txt"); // çevrim içi köy ayrı (7b)
        private static long NowUnix => DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (online ? srvClockOffset : 0); // çevrim içi: sunucu saati (telefon saati ileri/geri olabilir)
        private static int DayIndex => (int)(NowUnix / 86400);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            new GameObject("VillageBootstrap").AddComponent<VillageBootstrap>();
        }

        // Oynarken kod yeniden derlenirse (editör) bu bayrak sıfırlanır: oyun durur ve kayda DOKUNMAZ.
        // 30.11.2026: oynarken derleme oyun durumunu sildi, otomatik kayıt boş köyü save.txt'ye ve .bak'a yazdı.
        [NonSerialized] private bool started;

        private void Start()
        {
            if (Application.isMobilePlatform)
            {
                // Çözünürlük telefona göre: yerel en-boy oranı korunur, çok yüksek çözünürlükte (1440p+) 1080p'ye indirilir (pil/ısı, 60 FPS hedefi)
                Application.targetFrameRate = 60;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
                var full = Screen.currentResolution;
                int fw = Mathf.Max(full.width, full.height), fh = Mathf.Min(full.width, full.height); // yatay oyun
                if (fh > 1080) Screen.SetResolution(Mathf.RoundToInt(fw * 1080f / fh), 1080, FullScreenMode.FullScreenWindow);
            }
            // URP Lit taban malzemesi: Resources'tan (telefonda CreatePrimitive eski Default-Material verir → her şey pembe)
            baseMat = Resources.Load<Material>("Materials/BaseLit");
            if (baseMat == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                baseMat = tmp.GetComponent<MeshRenderer>().sharedMaterial;
                Destroy(tmp);
            }

            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
            }
            if (FindAnyObjectByType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            Sfx.Init(cam.transform); // tüm sesler kodla üretilir (dosya yok)
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.15f, 0.20f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            SetupAtmosphere();

            ReadOnlineFlag();
            LoadGame();
            view = g.MakeDefense();
            ResetCamera();
            started = true;
            OnlineStart();
        }

        // ---------- Kayıt ----------
        private void LoadGame()
        {
            g = null;
            long ts = 0;
            // kayıt bozuksa yedekten (.bak) dene; ikisi de olmazsa bozuk dosyalar kenara alınır, ilerleme asla sessizce silinmez
            foreach (var path in new[] { SavePath, SavePath + ".bak" })
            {
                if (g != null || !File.Exists(path)) continue;
                try { g = GameSave.Load(File.ReadAllText(path), ResourceConfig.CreateDefault(), out ts); }
                catch (Exception e) { Debug.LogException(e); g = null; }
                if (g == null) KeepBroken(path);
            }
            try
            {
                {
                    if (g != null)
                    {
                        long away = NowUnix - ts;
                        if (away > 60)
                        {
                            var ev = g.Advance((int)Math.Min(away, GameState.MaxOfflineSeconds), DayIndex);
                            string msg = "Hoş geldin! " + Dur((int)Math.Min(away, GameState.MaxOfflineSeconds)) + " yoktun.";
                            foreach (var e in ev) msg += "\n• " + e;
                            popups.Add(msg);
                            FlushLevelUps();
                        }
                    }
                }
            }
            catch (Exception e) { Debug.LogException(e); } // çevrimdışı ilerleme hatası kaydı silmez: yüklenen oyun kalır
            if (g == null)
            {
                g = GameState.NewGame();
                g.Advance(0, DayIndex);
                popups.Add("Köyüne hoş geldin!\nAlttaki REHBER seni adım adım yönlendirir: parlayan düğmeye bas. İstersen rehberi geçebilirsin.");
            }
            if (g.PlayerId.Length == 0) g.PlayerId = Guid.NewGuid().ToString("N"); // rastgele; cihaz ya da reklam kimliği değil
            started = true; // yüklenen (ya da yeni) oyun hazır: artık kaydedilebilir
            lastUnix = NowUnix;
            LastSave();
        }

        /// <summary>
        /// Güvenli kayıt: önce geçici dosyaya yazılır, eski kayıt .bak olarak saklanır, sonra yerine konur
        /// (yazarken uygulama kapanırsa/elektrik giderse kayıt yarım kalmaz).
        /// </summary>
        private void LastSave()
        {
            if (!started) return; // kod yeniden derlendiyse ya da oyun henüz yüklenmediyse kaydetme
            try
            {
                string tmp = SavePath + ".tmp";
                // savaş sürerken uygulama kapanırsa gönderilmemiş askerler kaybolmasın: kayıtta envanterde görünür
                bool unfinished = sim != null && !battleOver && !testBattle;
                string text;
                if (unfinished) for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) g.Inventory.Add((SoldierType)i, sim.StockOf((SoldierType)i));
                try { text = GameSave.Save(g, lastUnix); }
                finally { if (unfinished) for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) g.Inventory.TryRemove((SoldierType)i, sim.StockOf((SoldierType)i)); }
                File.WriteAllText(tmp, text);
                if (File.Exists(SavePath)) File.Copy(SavePath, SavePath + ".bak", true);
                File.Copy(tmp, SavePath, true);
                File.Delete(tmp);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>Yüklenemeyen kaydı silmeden kenara alır (save.txt.bozuk-zaman).</summary>
        private static void KeepBroken(string path)
        {
            try { File.Copy(path, path + ".bozuk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch (Exception) { }
        }

        private void OnApplicationPause(bool paused) { if (!paused) { Notify.Clear(); return; } if (started && g != null) { LastSave(); Notify.Schedule(g, DayIndex); } }
        private void OnApplicationQuit() { if (started && g != null) LastSave(); }
        private bool reloadWarned;

        private void NewGameConfirmed()
        {
            g = GameState.NewGame();
            g.PlayerId = Guid.NewGuid().ToString("N");
            g.Advance(0, DayIndex);
            lastUnix = NowUnix;
            CloseBattle();
            log.Clear();
            popups.Clear();
            popups.Add("Yeni oyun başladı.");
            dirty = true;
            LastSave();
        }

        // ---------- Döngü ----------
        private void Update()
        {
            if (!started) // oynarken kod derlendi: durumu güvenilmez, kaydetme (Play'i yeniden başlat)
            {
                if (!reloadWarned) { reloadWarned = true; Debug.LogWarning("Oynarken kod yeniden derlendi: kaydı korumak için oyun duraklatıldı. Play'i durdurup yeniden başlat."); }
                return;
            }
            bool locked = Locked; // bağlantı yokken dokunma, zaman ve savaş durur (approved #151)
            if (!locked) HandleInput();
            CheckQuestCompletions();
            Sfx.SetBattle(sim != null); // savaşta savaş müziği, köyde köy müziği
            if (DayCycle.NightChanged) { DayCycle.NightChanged = false; dirty = true; } // gece pencere ışıkları
            PulsePlanGrid();
            ProductionPops(); // köyde "+N kaynak" yazıları
            if (!locked) { if (sim != null) StepBattle(); else TickGame(); }
            OnlineTick();
            if (dirty) Rebuild();
            UpdateCamera();
            UpdateVillagers();
        }

        private void TickGame()
        {
            saveAcc += Time.deltaTime;
            long passed = NowUnix - lastUnix;
            if (passed != 0) // saat geri alındıysa süre işlenmez
            {
                lastUnix += passed;
                if (passed > 0) Step((int)Math.Min(passed, GameState.MaxOfflineSeconds));
            }
            if (saveAcc >= 15f) { saveAcc = 0f; LastSave(); }
        }

        private void Step(int seconds)
        {
            var before = new List<GridPos>();
            foreach (var j in g.Jobs) if (j.Kind == JobKind.Building || j.Kind == JobKind.Tower || j.Kind == JobKind.TowerElement || j.Kind == JobKind.Road) before.Add(j.Pos);
            var armyBefore = new int[ContentCatalog.SoldierTypeCount];
            for (int i = 0; i < armyBefore.Length; i++) armyBefore[i] = g.Inventory.Get((SoldierType)i);
            var ev = g.Advance(seconds, DayIndex);
            foreach (var e in ev) AddLog(e);
            // eğitimi biten asker kışladan çıkar (yalnızca görsel; en çok 3 tanesi)
            int shown = 0;
            for (int i = 0; i < armyBefore.Length && shown < 3; i++)
                if (g.Inventory.Get((SoldierType)i) > armyBefore[i]) { SoldierCameo((SoldierType)i); Sfx.Play(Sfx.Id.Deploy, 0.5f); shown++; }
            // biten inşaat/yükseltme: altın ışık sütunu (yalnızca görsel)
            foreach (var p in before)
            {
                bool still = false;
                foreach (var j in g.Jobs) if (j.Pos.Equals(p) && j.Kind != JobKind.Soldier) { still = true; break; }
                if (!still)
                {
                    FxKit.LevelUpBurst(null, new Vector3(p.X, 0f, p.Y));
                    PopText(new Vector3(p.X, 1.3f, p.Y), "TAMAMLANDI!", new Color(1f, 0.88f, 0.4f), 20f, 1.6f);
                    Sfx.Play(Sfx.Id.Reward, 0.7f);
                    popCell = p; popAt = Time.unscaledTime; dirty = true; // yeni seviyedeki model esneyerek oturur
                }
            }
            FlushLevelUps();
            if (ev.Count > 0) dirty = true;
        }

        /// <summary>Yeni eğitilen asker: kışlanın önünde ışıkla belirir, birkaç adım yürür, sonra kaybolur.</summary>
        private void SoldierCameo(SoldierType t)
        {
            if (sim != null) return;
            GridPos? bp = null;
            foreach (var kv in g.Buildings) if (kv.Value.Type == BuildingType.Barracks) { bp = kv.Key; break; }
            if (bp == null) return;
            var start = new Vector3(bp.Value.X + 0.35f, 0.05f, bp.Value.Y - 0.35f);
            var tr = VillageArt.BuildSoldier(null, t, g.SoldierLevel(t));
            tr.position = start;
            tr.rotation = Quaternion.LookRotation(new Vector3(0.6f, 0f, -1f));
            tr.gameObject.AddComponent<SoldierCameoMotion>();
            FxKit.LevelUpBurst(null, start);
        }

        private void AddLog(string m)
        {
            log.Add(m);
            if (log.Count > 6) log.RemoveAt(0);
            toast = m; toastUntil = Time.time + 3f;
        }

        private void FlushLevelUps()
        {
            AddLevelUpPopups(g.PendingLevelUps);
            g.PendingLevelUps.Clear();
        }

        private void AddLevelUpPopups(List<LevelUpInfo> ups)
        {
            if (ups == null || ups.Count == 0) return;
            LevelUpFx(g.Level); // duyuru + konfeti
            if (ups.Count == 1) { popups.Add(LevelUpText(ups[0])); return; }
            int w = 0, s = 0, gd = 0, ir = 0;
            var unlocks = new List<string>();
            foreach (var u in ups)
            {
                w += u.Reward.Wood; s += u.Reward.Stone; gd += u.Reward.Gold; ir += u.Reward.Iron;
                foreach (var k in u.Unlocks) if (!k.StartsWith("Yol hakkı")) unlocks.Add(k);
            }
            string t = "SEVİYE " + ups[0].NewLevel + " → " + ups[ups.Count - 1].NewLevel + "!\nToplam ödül: " + new ResourceCost(w, s, gd, ir);
            t += "\nYol hakkı: " + g.Layout.RoadLimit;
            if (unlocks.Count > 0) t += "\nAçılan: " + string.Join(", ", unlocks);
            popups.Add(t);
        }

        private static string LevelUpText(LevelUpInfo up)
        {
            string s = "SEVİYE " + up.NewLevel + "!\nÖdül: " + up.Reward;
            if (up.Unlocks.Count > 0) s += "\nAçılan: " + string.Join(", ", up.Unlocks);
            return s;
        }

        // ---------- Kamera ----------
        private void ResetCamera()
        {
            float c = (layout.Size - 1) * 0.5f;
            target = new Vector3(c, 0f, c - VillageLayout.AttackZoneRows * 0.5f);
            zoom = sim != null ? layout.Size * 0.42f + 2.2f : layout.Size * 0.38f + 1.2f; // köy ekranı doldursun; savaşta asker indirme alanı da görünsün
            if (sim == null) target += new Vector3(-0.2f, 0f, 1f); // alt menü köyün önünü örtmesin
        }

        private Vector3 panVel; // sürükleme bitince kamera kayarak durur

        private void UpdateCamera()
        {
            var ptrNow = UnityEngine.InputSystem.Pointer.current;
            bool holding = ptrNow != null && ptrNow.press.isPressed;
            if (!holding && panVel.sqrMagnitude > 0.0004f) { target += panVel * Time.deltaTime; panVel *= Mathf.Pow(0.04f, Time.deltaTime); }
            else if (!holding) panVel = Vector3.zero;
            float c = (layout.Size - 1) * 0.5f;
            float lim = layout.Size * 0.5f + 2f;
            target.x = Mathf.Clamp(target.x, c - lim, c + lim);
            target.z = Mathf.Clamp(target.z, c - lim - VillageLayout.AttackZoneRows, c + lim);
            cam.orthographicSize = zoom;
            cam.transform.rotation = Quaternion.Euler(30f, 45f, 0f);
            cam.transform.position = target - cam.transform.forward * 30f + cam.transform.rotation * ShakeOffset(); // yakın: gölge mesafesine sığar; sarsıntı ekranda
        }

        private bool RayToPlane(Vector2 screen, out Vector3 hit)
        {
            var plane = new Plane(Vector3.up, Vector3.zero);
            var ray = cam.ScreenPointToRay(screen);
            if (plane.Raycast(ray, out float e)) { hit = ray.GetPoint(e); return true; }
            hit = Vector3.zero;
            return false;
        }

        private bool TryGetCell(Vector2 screen, out GridPos cell)
        {
            cell = new GridPos(-1, -1);
            if (!RayToPlane(screen, out var hit)) return false;
            cell = new GridPos(Mathf.RoundToInt(hit.x), Mathf.RoundToInt(hit.z));
            return layout.InBounds(cell);
        }

        // ---------- Girdi ----------
        private void HandleInput()
        {
            HandleZoom(out bool pinching);
            // Esc / Android geri tuşu: bildirimi veya pencereyi kapat
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && sim == null)
            {
                if (popups.Count > 0) popups.RemoveAt(0);
                else if (speedJob != null) speedJob = null;
                else if (trainPick) trainPick = false;
                else if (tab != Tab.Village) { tab = Tab.Village; selCell = new GridPos(-1, -1); dirty = true; }
                else if (selCell.X >= 0) { selCell = new GridPos(-1, -1); dirty = true; }
                else if (draft == null && !showTitle) // geri tuşu: oturum özeti, ikinci basışta çıkış
                {
                    if (Time.unscaledTime < quitUntil) { LastSave(); Application.Quit(); }
                    quitUntil = Time.unscaledTime + 4f; Toast(g.Queue.Items.Count > 0 ? "Ordun eğitimde. Çıkmak için bir daha bas" : "Çıkmak için bir daha bas");
                }
            }
            var ptr = Pointer.current;
            if (ptr == null) return;
            Vector2 pos = ptr.position.ReadValue();
            bool down = ptr.press.wasPressedThisFrame;
            bool held = ptr.press.isPressed;
            bool released = ptr.press.wasReleasedThisFrame;
            if (down) { dragBlocked = IsOverUi(pos); dragging = false; pressStart = pos; }
            if (popups.Count > 0 || showTitle) return;
            if (sim != null) { HandleBattleInput(pos, down, held, pinching); return; }
            if (LayoutMode && tab == Tab.Village) { HandleLayoutInput(pos, down, held, pinching); return; }
            if (!held)
            {
                // Seç: sürüklemeden bırakılan dokunuş = seçim (basma ve bırakma aynı karede olsa da); kışla ve Akademi kendi penceresini açar
                if (tool == Tool.Select && released && !dragging && !dragBlocked && tab == Tab.Village)
                {
                    selCell = TryGetCell(pos, out var tapCell) && layout.Get(tapCell) != CellKind.Empty ? tapCell : new GridPos(-1, -1); // boş yere dokunmak kartı kapatır
                    towerTab = 0; // kuleye dokununca önce hız/hasar/menzil görünsün (approved #121)
                    // tuzağa dokununca nasıl çalıştığını göster (yalnızca görsel önizleme)
                    if (g.Traps.TryGetValue(selCell, out var tapTrap))
                    {
                        trapPreview = selCell; // seçim görünümü yeniden kurar; animasyon kurulumdan sonra başlar
                        FxKit.TrapTrigger(null, tapTrap, new Vector3(selCell.X, 0.15f, selCell.Y));
                    }
                    if (g.Buildings.TryGetValue(selCell, out var tb))
                    {
                        if (tb.Type == BuildingType.Barracks) { tab = Tab.Barracks; scrollPos = Vector2.zero; }
                        else if (tb.Type == BuildingType.University) { tab = Tab.Research; scrollPos = Vector2.zero; }
                    }
                    dirty = true;
                }
                lastPainted = new GridPos(-1, -1);
                return;
            }
            if (dragBlocked || pinching) return;
            if (tab != Tab.Village) return;

            if (tool == Tool.Pan || tool == Tool.Select)
            {
                if (down) { pressStart = pos; dragging = false; return; }
                if (!dragging && (pos - pressStart).sqrMagnitude > 144f) dragging = true;
                if (dragging || tool == Tool.Pan)
                {
                    Vector2 delta = ptr.delta.ReadValue();
                    if (RayToPlane(pos, out var cur) && RayToPlane(pos - delta, out var prev)) { var mv = prev - cur; target += mv; panVel = Time.deltaTime > 0f ? Vector3.Lerp(panVel, mv / Time.deltaTime, 0.5f) : panVel; }
                }
                return;
            }
        }

        private void HandleZoom(out bool pinching)
        {
            float z = 0f;
            var m = Mouse.current;
            if (m != null)
            {
                float s = m.scroll.ReadValue().y;
                if (Mathf.Abs(s) > 0.01f) z -= Mathf.Sign(s) * 0.8f;
            }
            pinching = false;
            var t = Touchscreen.current;
            if (t != null && t.touches.Count >= 2 && t.touches[0].isInProgress && t.touches[1].isInProgress)
            {
                float d = Vector2.Distance(t.touches[0].position.ReadValue(), t.touches[1].position.ReadValue());
                if (prevPinch > 0f) z += (prevPinch - d) * 0.01f;
                prevPinch = d;
                pinching = true;
            }
            else prevPinch = -1f;
            zoom = Mathf.Clamp(zoom + z, 3f, 14f);
        }

        private bool IsOverUi(Vector2 screen)
        {
            var gp = ScreenToGui(screen);
            foreach (var r in uiRects) if (r.Contains(gp)) return true;
            return false;
        }

        // ---------- Biçim yardımcıları ----------
        private static string Dur(int s)
        {
            if (s < 60) return s + " sn";
            if (s < 3600) return (s / 60) + " dk " + (s % 60) + " sn";
            return (s / 3600) + " sa " + ((s % 3600) / 60) + " dk";
        }

        private static string ResName(ResourceType t) => GameState.ResName(t);
        private void Toast(string m) { toast = m; toastUntil = Time.time + 3f; }

        // Ekranın ortasında bildirim (kullanıcı isteği 01.12.2026): yapılamayan işin nedeni ("Yetersiz Odun", "Akademi Sv 5 gerekli"...)
        private string noticeText = "";
        private float noticeUntil;
        private void Notice(string m) { if (string.IsNullOrEmpty(m)) return; noticeText = m; noticeUntil = Time.unscaledTime + 3.2f; }
    }
}
