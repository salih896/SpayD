using System.Collections.Generic;
using UnityEngine;
using GameCore.Combat;
using GameCore.Game;

namespace GameClient
{
    public sealed partial class VillageBootstrap
    {
        private BattleSim sim;
        private TargetInfo curTarget;
        private BattleResult lastResult;
        private AttackOutcome lastOutcome;
        private bool battleOver;
        private SoldierType selSoldier = SoldierType.Swordsman;
        private float tickAcc, deployTimer;
        private int speed = 1, lastAlive = -1, battleSeed = 1;
        private Transform dynRoot;
        private readonly List<Transform> soldierViews = new List<Transform>();
        private readonly List<Transform> barViews = new List<Transform>();
        private readonly List<Transform> soldierBars = new List<Transform>(), soldierBarFills = new List<Transform>();
        private readonly List<int> soldierBarColor = new List<int>();
        private readonly List<Vector3> soldierOff = new List<Vector3>(); // şerit kayması (yumuşatılmış)
        private readonly List<Vector2> simPrevPos = new List<Vector2>();   // bir önceki savaş adımındaki konum (ara konum için)
        private readonly List<ISoldierAnim> soldierRigs = new List<ISoldierAnim>();
        private readonly List<float> soldierVel = new List<float>();
        private readonly List<float> soldierBarH = new List<float>(); // can çubuğu yüksekliği (model boyu + pay)
        private readonly List<int> soldierPrevAttacks = new List<int>();
        private readonly List<Vector3> soldierDir = new List<Vector3>();   // (eski) yürüme yönü
        private readonly List<Vector3> soldierSep = new List<Vector3>();   // yakın askerlerden ayrışma (yumuşak, birikimli)
        private readonly List<Vector3> soldierDisp = new List<Vector3>();  // bu karedeki çizim konumu (ayrışma hesabı için)

        private void StartBattle(TargetInfo t, int seed = -1)
        {
            string err;
            var s = g.StartAttack(t.Defense, seed >= 0 ? seed : t.Seed * 31 + battleSeed++, out err);
            if (s == null) { Notice(err); return; }
            sim = s; curTarget = t; onlineBattleId = null;
            battleOver = false; lastResult = null; lastOutcome = null; lastAlive = -1; tickAcc = 0f;
            if (sim.ChampionLevel > 0) Toast("Lonca Askeri hazır: soldaki ilk karttan seçip gönder");
            // İlk bulunan stoklu türü seç
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++)
                if (sim.StockOf((SoldierType)i) > 0) { selSoldier = (SoldierType)i; break; }
            DestroyDyn();
            tab = Tab.Village;
            dirty = true;
            ResetCamera();
        }

        /// <summary>
        /// Test: kendi kurduğun köye saldır (Ayarlar). Gerçek ordu harcanmaz; açık asker türlerinden ordu kapasitesi kadar
        /// (kışla yoksa 40 yer) test ordusu, mevcut asker seviyeleri ve araştırmalarla. Yağma/XP/görev ilerlemesi yok.
        /// </summary>
        /// <summary>Test ordusu (Ayarlar → Kendi köyüne saldır): oyuncunun seçtiği türler/adetler.</summary>
        private readonly Dictionary<SoldierType, int> testArmy = new Dictionary<SoldierType, int>();
        public const int TestArmyMaxSoldiers = 300; // performans hedefi (≤300 asker)

        private int TestArmyCount() { int n = 0; foreach (var kv in testArmy) n += kv.Value; return n; }

        /// <summary>Kapasite kadar (kışla yoksa 40 yer) açık türlerden sırayla doldurur.</summary>
        private void FillTestArmy()
        {
            testArmy.Clear();
            var types = new List<SoldierType>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++)
                if (g.SoldierUnlocked((SoldierType)i)) types.Add((SoldierType)i);
            if (types.Count == 0) types.Add(SoldierType.Swordsman);
            int housing = g.ArmyCapacity > 0 ? g.ArmyCapacity : 40;
            bool any = true;
            while (any)
            {
                any = false;
                foreach (var t in types)
                {
                    if (GameRules.Housing(t) > housing) continue;
                    testArmy[t] = (testArmy.TryGetValue(t, out var n) ? n : 0) + 1;
                    housing -= GameRules.Housing(t);
                    any = true;
                }
            }
        }

        /// <summary>
        /// Savunmayı İzle: günlük baskındaki türden bir bot saldırgan (aynı ordu, seviye, araştırma) şimdiki köyüne saldırır;
        /// oyuncu yalnızca izler. Test savaşı gibi: ödül/kayıp yok. Zayıf noktaları görmek için.
        /// </summary>
        private void StartDefenseWatch()
        {
            int lv = g.Level;
            if (lv < RaidSimulator.MinLevel) { Toast("Baskınlar Sv" + RaidSimulator.MinLevel + "'te başlar"); return; }
            int seed = 9001 + battleSeed++;
            var target = new TargetInfo { Name = "Savunma izleme", Level = lv, Defense = g.MakeDefense(), Pool = default, Seed = seed };
            sim = RaidSimulator.NewRaid(g, target.Defense, seed);
            BotBattle.DeployAll(sim, target.Defense.Layout.Size);
            curTarget = target;
            testBattle = true;
            battleOver = false; lastResult = null; lastOutcome = null; lastAlive = -1; tickAcc = 0f;
            DestroyDyn();
            tab = Tab.Village;
            dirty = true;
            ResetCamera();
            Toast("İZLE: baskıncı köyüne saldırıyor — sonuç sayılmaz");
        }

        private void StartTestBattle()
        {
            var stock = new Dictionary<SoldierType, int>();
            foreach (var kv in testArmy) if (kv.Value > 0) stock[kv.Key] = kv.Value;
            if (stock.Count == 0) { Notice("Önce test ordusuna asker ekle"); return; }
            var levels = new Dictionary<SoldierType, int>();
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++) levels[(SoldierType)i] = g.SoldierLevel((SoldierType)i);
            int seed = 7000 + battleSeed++;
            var target = new TargetInfo { Name = "Kendi köyün (test)", Level = g.Level, Defense = g.MakeDefense(), Pool = default, Seed = seed };
            if (testTowerElements) // Ayarlar: test saldırısında kulelere saldırı, duvarlara savunma elementi (yalnızca bu savaşın kopyası)
            {
                int ei = 0;
                foreach (var tw in target.Defense.Towers.Values)
                {
                    // oyuncunun verdiği element/bilim korunur; yalnızca boş kulelere sırayla Ok..Balista (kule ikisinden birini taşır)
                    if (tw.Type == TowerType.Archer)
                    {
                        var te = (TowerElement)(1 + ei % 7);
                        if (tw.Element == TowerElement.None && tw.Science == TowerElement.None) { if (ContentCatalog.IsScience(te)) tw.Science = te; else tw.Element = te; }
                    }
                    else if (tw.Type == TowerType.Wall) { if (tw.DefElement == TowerElement.None) tw.DefElement = (TowerElement)(2 + ei % 3); } // savunma elementi yalnızca Duvarda
                    ei++;
                }
            }
            sim = new BattleSim(target.Defense, stock, levels, seed) { AttackerMods = g.Research.Mods(), AttackerElements = new Dictionary<SoldierType, (TowerElement, TowerElement)>(g.SoldierElements) };
            g.MyGuild?.Equip(sim, g.Level);
            curTarget = target;
            testBattle = true;
            battleOver = false; lastResult = null; lastOutcome = null; lastAlive = -1; tickAcc = 0f;
            for (int i = 0; i < ContentCatalog.SoldierTypeCount; i++)
                if (sim.StockOf((SoldierType)i) > 0) { selSoldier = (SoldierType)i; break; }
            DestroyDyn();
            tab = Tab.Village;
            dirty = true;
            ResetCamera();
            Toast("TEST: kendi köyüne saldırıyorsun — ordu harcanmaz, ödül yok");
        }

        private bool testBattle;
        private bool warBattle; // lonca savaşı saldırısı (approved #116)

        private void StartGuildWarBattle()
        {
            if (online) { Notice("Lonca savaşı saldırısı çevrim içi modda henüz yok"); return; }
            string block = g.GuildWarBlock();
            if (block != null) { Notice(block); return; }
            var t = g.GuildWarTarget();
            StartBattle(t);
            if (sim == null) return;
            warBattle = true;
            g.MyGuild.WarAttacksLeft--;
            LastSave();
        }
        private int campaignIndex = -1; // >= 0: sefer bölümü oynanıyor
        private bool battlePan; // bu dokunuş kamerayı kaydırıyor (kırmızı alanın dışında başladı)

        /// <summary>Sefer bölümü (approved #105): bölümün sabit ordusu ve köyü; oyuncunun ordusu harcanmaz.</summary>
        private void StartCampaignBattle(int i)
        {
            if (!g.CampaignUnlocked(i)) { Notice("Önce önceki bölümü kazan"); return; }
            var lv = Campaign.Levels[i];
            var stock = new Dictionary<SoldierType, int>(lv.Army);
            var levels = new Dictionary<SoldierType, int>();
            for (int k = 0; k < ContentCatalog.SoldierTypeCount; k++) levels[(SoldierType)k] = lv.SoldierLevel;
            var target = Campaign.Target(i);
            sim = new BattleSim(target.Defense, stock, levels, 9100 + i);
            curTarget = target;
            testBattle = true; campaignIndex = i;
            battleOver = false; lastResult = null; lastOutcome = null; lastAlive = -1; tickAcc = 0f;
            for (int k = 0; k < ContentCatalog.SoldierTypeCount; k++)
                if (sim.StockOf((SoldierType)k) > 0) { selSoldier = (SoldierType)k; break; }
            DestroyDyn();
            tab = Tab.Village;
            dirty = true;
            ResetCamera();
            popups.Add("Bölüm " + (i + 1) + ": " + lv.Name + "\n" + (Campaign.Story(i).Length > 0 ? Campaign.Story(i) + "\n\n" : "") + lv.Lesson);
        }

        /// <summary>
        /// Bir simülasyon adımının gerçek süresi (kullanıcı kararı 15.11.2026: savaş %40 yavaş). Simülasyon 10 adım = "1 savaş saniyesi"
        /// olarak aynen kalır (hasar dengesi ve sunucu sonucu değişmez); ekranda 10 adım 1,67 sn sürer. Savaş süresi 180 savaş sn = 5 dk.
        /// </summary>
        public const float SimTickSeconds = 1f / 6f;
        public static float RealSeconds(int ticks) => ticks * SimTickSeconds;

        private void StepBattle()
        {
            if (!sim.Finished)
            {
                tickAcc += Time.deltaTime * speed;
                int n = 0;
                while (tickAcc >= SimTickSeconds && n < 60 && !sim.Finished) { SnapshotSimPositions(); sim.Step(); tickAcc -= SimTickSeconds; n++; }
                // tuzak tetiklenmeleri (yalnızca görsel); tek seferlik tuzak patlayınca modeli kaybolur
                foreach (var te in sim.TrapEvents)
                {
                    if (te.Type == TrapType.None) // Suikastçı tuzağı bozdu: model kaybolur, toz bulutu
                    {
                        if (trapAnims.TryGetValue(te.Cell, out var bt) && bt != null) Destroy(bt.gameObject);
                        trapAnims.Remove(te.Cell);
                        DropPuff(new Vector3(te.Cell.X, 0f, te.Cell.Y));
                        continue;
                    }
                    FxKit.TrapTrigger(DynRoot(), te.Type, new Vector3(te.Cell.X, 0.15f, te.Cell.Y), Mathf.Max(1f, speed));
                    if (trapAnims.TryGetValue(te.Cell, out var ta) && ta != null) ta.Trigger();
                    Sfx.Play(te.Type == TrapType.Bomb ? Sfx.Id.Explosion : Sfx.Id.Trap, 0.6f);
                    if (te.Type == TrapType.Bomb) Shake(0.1f, 0.22f); // dikenler fırlar, çene kapanır... (patlayıcı kendi kaybolur)
                }
                sim.TrapEvents.Clear();
                BattleMoments();
                if (n >= 60) tickAcc = 0f;
            }
            int alive = 0;
            foreach (var st in sim.Structures) if (st.Alive) alive++;
            if (alive != lastAlive) { lastAlive = alive; dirty = true; }
            if (sim.Finished && !battleOver) FinishBattle();
            UpdateBattleView();
        }

        /// <summary>Adım öncesi konumları sakla: ekranda iki adım arası doğrusal ara konum çizilir (askerler "nokta nokta" değil akıcı ilerler).</summary>
        private void SnapshotSimPositions()
        {
            for (int i = 0; i < sim.Soldiers.Count; i++)
            {
                var p = new Vector2(sim.Soldiers[i].X, sim.Soldiers[i].Y);
                if (i < simPrevPos.Count) simPrevPos[i] = p; else simPrevPos.Add(p);
            }
        }

        private void FinishBattle()
        {
            battleOver = true;
            lastResult = sim.Result(curTarget.Pool, g.Config, curTarget.Level);
            OnBattleFinishedFx(siegeIndex >= 0 ? sim.BossDead : lastResult.Victory); // konfeti / duyuru
            if (FinishSpecial()) return;
            if (campaignIndex >= 0)
            {
                var ups = g.FinishCampaign(campaignIndex, lastResult, out bool first);
                string cmds = sim.CommandsText();
                Sync("campaign " + campaignIndex + (cmds.Length > 0 ? " " + cmds : ""));
                AddLevelUpPopups(ups);
                if (first) { var lv = Campaign.Levels[campaignIndex]; popups.Add("Bölüm tamamlandı!\n" + lv.Name + " ödülü: " + lv.Reward + " + " + lv.Xp + " XP" + (campaignIndex + 1 < Campaign.Count ? "\nSıradaki bölüm açıldı." : "\nSeferi bitirdin!")); }
                LastSave();
                lastOutcome = null; return;
            }
            if (testBattle) { lastOutcome = null; return; } // test: ordu/yağma/XP işlenmez
            lastOutcome = g.FinishAttack(sim, lastResult, curTarget.Level, onlineBattleId != null ? onlineExtraLoot : 0);
            if (onlineBattleId != null) { StartCoroutine(OnlineFinish(onlineBattleId, sim.CommandsText(), lastResult)); onlineBattleId = null; }
            AddLevelUpPopups(lastOutcome.LevelUps);
            if (warBattle && g.MyGuild != null)
            {
                g.MyGuild.AddWarStars(lastResult.Stars);
                popups.Add("Lonca savaşı\nLoncana +" + lastResult.Stars + " yıldız. Skor: " + g.MyGuild.OurStars + " - " + g.MyGuild.RivalStars + " (" + g.MyGuild.RivalName + ")\nKalan saldırı hakkın: " + g.MyGuild.WarAttacksLeft);
            }
            LastSave();
        }

        /// <summary>Biten savaşı baştan izletir (approved #137): ödül ve kayıp işlenmez.</summary>
        private void StartReplay()
        {
            var rep = sim.NewReplay();
            var t = curTarget; int si = siegeIndex, ss = siegeStars; // boss tekrarında can çubuğu ve sonuç yine boss ekranıdır
            CloseBattle();
            sim = rep; curTarget = t; siegeIndex = si; siegeStars = ss; specialWon = new WheelPrize[0];
            testBattle = true; tickAcc = 0f;
            tab = Tab.Village;
            dirty = true;
            ResetCamera();
            Toast("TEKRAR: savaş baştan oynatılıyor, sonuç sayılmaz");
        }

        private void CloseBattle()
        {
            if (battleAct != null && sim != null && !battleOver) { sim.Retreat(); FinishBattle(); } // özel savaş yarıda kapandı: geri çekilme sayılır
            if (introSiege) { introSiege = false; popups.Add((sim != null && sim.BossDead ? "<b>Komşu köyü kurtardın!</b>\n" : "") + "Şimdi sıra kendi köyünde. Goblinler seni de öğrendi: kulelerini kur, ordunu eğit."); }
            specialKind = null; siegeIndex = -1; onlineExtraLoot = 0; battleAct = null;
            if (onlineBattleId != null && sim != null && !sim.Finished) { StartCoroutine(OnlineFinish(onlineBattleId, sim.CommandsText(), null)); onlineBattleId = null; } // savaş bitmeden kapandı: sunucu kalan süreyi komutsuz oynatır
            specialWon = new WheelPrize[0]; // boss ödülü sonraki saldırının sonucunda görünmesin
            sim = null; battleOver = false; lastResult = null; lastOutcome = null; lastAlive = -1; testBattle = false; campaignIndex = -1; warBattle = false;
            celebrate = false; floatTexts.Clear(); structPrevHp = null;
            DestroyDyn();
            dirty = true;
            if (g != null) { view = g.MakeDefense(); ResetCamera(); }
        }

        private void DestroyDyn()
        {
            if (dynRoot != null) Destroy(dynRoot.gameObject);
            dynRoot = null;
            soldierViews.Clear(); soldierBars.Clear(); soldierBarFills.Clear(); soldierBarColor.Clear(); soldierOff.Clear(); simPrevPos.Clear(); soldierRigs.Clear(); soldierBarH.Clear(); soldierVel.Clear(); soldierStatus.Clear(); soldierNextFx.Clear(); soldierPrevAttacks.Clear(); soldierDir.Clear(); soldierSep.Clear(); soldierDisp.Clear(); barViews.Clear(); barFills.Clear(); soldierPrev.Clear(); shots.Clear();
            towerPrevCd = null; structPrevAlive = null;
            soldierDeathT.Clear(); soldierDeathRot.Clear(); soldierDeathScale.Clear();
            soldierDeathPos.Clear(); later.Clear();
            structFx.Clear();
            deployZone = null; // DynRoot ile birlikte silindi
        }

        private sealed class Shot { public Transform T; public Vector3 A, B; public float T0, Dur, Arc = 0.35f; public bool Spin; public System.Action<Vector3> OnHit; public ParticleSystem TrailPs; }
        // gecikmeli efektler (vuruş, silahın hedefe değdiği anda görünür)
        private readonly List<(float At, System.Action Do)> later = new List<(float, System.Action)>();
        private void After(float delay, System.Action act) { if (delay <= 0f) act(); else later.Add((Time.time + delay, act)); }

        // asker durum görselleri: can çubuğunun üstünde simgeler (yanma, donma, zehir, zayıflama) + ayakta buz halkası
        private readonly List<Transform[]> soldierStatus = new List<Transform[]>();
        private readonly List<float> soldierNextFx = new List<float>();

        private Transform[] MakeStatusIcons(Transform bar, Transform root)
        {
            var icons = new Transform[5];
            var holder = VillageArt.Group(bar, "status", new Vector3(0f, 0.13f, 0f), 0f, 1.6f); // okunabilir boy
            icons[0] = VillageArt.Group(holder, "burn", new Vector3(-0.15f, 0f, 0f));
            VillageArt.Part(icons[0], VillageArt.Shape.Cone, Vector3.zero, new Vector3(0.06f, 0.09f, 0.06f), VillageArt.Mat(new Color(1f, 0.45f, 0.08f), 0.9f, 2.5f));
            icons[1] = VillageArt.Group(holder, "frost", new Vector3(-0.05f, 0f, 0f));
            VillageArt.Part(icons[1], VillageArt.Shape.Box, Vector3.zero, new Vector3(0.07f, 0.07f, 0.02f), VillageArt.Mat(new Color(0.6f, 0.92f, 1f), 0.9f, 2.2f), new Vector3(0, 0, 45));
            VillageArt.Part(icons[1], VillageArt.Shape.Box, Vector3.zero, new Vector3(0.09f, 0.02f, 0.02f), VillageArt.Mat(Color.white, 0.9f, 2.5f));
            icons[2] = VillageArt.Group(holder, "poison", new Vector3(0.05f, 0f, 0f));
            VillageArt.Part(icons[2], VillageArt.Shape.Ball, Vector3.zero, Vector3.one * 0.07f, VillageArt.Mat(new Color(0.45f, 0.95f, 0.25f), 0.9f, 2.2f));
            icons[3] = VillageArt.Group(holder, "weak", new Vector3(0.15f, 0f, 0f));
            VillageArt.Part(icons[3], VillageArt.Shape.Cone, Vector3.zero, new Vector3(0.07f, 0.08f, 0.07f), VillageArt.Mat(new Color(0.95f, 0.2f, 0.2f), 0.6f, 1.5f), new Vector3(180, 0, 0));
            icons[4] = VillageArt.Group(root, "frostRing", Vector3.zero);
            VillageArt.Part(icons[4], VillageArt.Shape.Cyl, Vector3.zero, new Vector3(0.42f, 0.01f, 0.42f), VillageArt.Mat(new Color(0.6f, 0.9f, 1f), 0.9f, 1.4f));
            for (int k = 0; k < 5; k++) icons[k].gameObject.SetActive(false);
            return icons;
        }

        /// <summary>Askerin üzerindeki etkiler (simülasyondan okunur): simgeler, yanma kıvılcımı, zehir kabarcığı, buz halkası.</summary>
        private void UpdateStatus(int i, SimSoldier s, Vector3 pos)
        {
            var ic = soldierStatus[i];
            int tick = sim.Tick;
            bool burn = tick < s.BurnUntil, poison = tick < s.PoisonUntil, weak = tick < s.WeakUntil, slow = tick < s.SlowUntil;
            int stacks = tick < s.FreezeUntil ? s.FreezeStacks : 0;
            Show(ic[0], burn); Show(ic[1], slow || stacks > 0); Show(ic[2], poison); Show(ic[3], weak);
            if (stacks > 0) ic[1].localScale = Vector3.one * (0.8f + 0.15f * stacks); // donma yığını büyüdükçe simge büyür
            Show(ic[4], slow);
            if (slow) ic[4].position = new Vector3(pos.x, (s.Flying ? pos.y - 0.05f : 0.03f), pos.z);
            if ((burn || poison || slow) && Time.time >= soldierNextFx[i])
            {
                soldierNextFx[i] = Time.time + (burn ? 0.16f : 0.3f);
                var e = burn ? TowerElement.Fire : poison ? TowerElement.Poison : TowerElement.Ice;
                var c = FxKit.Colors(e);
                var at = pos + new Vector3(Random.Range(-0.12f, 0.12f), Random.Range(0.1f, 0.4f), Random.Range(-0.12f, 0.12f));
                FxKit.Spark(DynRoot(), FxKit.Bit(e), at, burn ? c.Mid : c.Core, burn ? 0.24f : 0.15f, 0.5f, new Vector3(0f, burn ? 0.7f : 0.35f, 0f));
            }
        }

        private static void Show(Transform t, bool on) { if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on); }

        /// <summary>
        /// Asker vuruşunun görseli (yalnızca görsel; hasar simülasyonda anında işlenmiştir).
        /// Menzilliler mermi atar (okçu ok, büyücü mor büyü, peri pembe büyü, mancınık taş, ejderha ateş topu);
        /// yakın dövüşçüler vurduğu yerde kıvılcım çıkarır. Darbe anı animasyonla eşlenir (impact sn sonra).
        /// </summary>
        private void OnSoldierAttack(SimSoldier s, Vector3 from, float impact)
        {
            if (s.Type == SoldierType.Healer) // iyileştirme: şifacının çevresinde yükselen yeşil artılar
            {
                for (int k = 0; k < 5; k++)
                {
                    var at = from + new Vector3(Random.Range(-0.5f, 0.5f), 0.2f, Random.Range(-0.5f, 0.5f));
                    After(impact + k * 0.06f, () => FxKit.Spark(DynRoot(), FxKit.Plus, at, new Color(0.45f, 1f, 0.45f), 0.26f, 0.8f, new Vector3(0f, 0.6f, 0f)));
                }
                FxKit.GroundRing(DynRoot(), new Vector3(from.x, 0.05f, from.z), new Color(0.7f, 1f, 0.6f), new Color(0.35f, 0.9f, 0.4f), 1.4f);
                return;
            }
            if (s.Type == SoldierType.Bomber) return; // patlama ölüm anında çizilir
            if (s.TargetId < 0 || s.TargetId >= sim.Structures.Count) return;
            var tg = sim.Structures[s.TargetId];
            bool tower = tg.Kind == StructKind.Tower;
            var center = new Vector3(tg.Pos.X, tower ? 0.55f : 0.35f, tg.Pos.Y);
            float spd = Mathf.Max(1f, speed);
            Sfx.Id atkSnd = !IsRangedView(s.Type) ? Sfx.Id.Swing : s.Type == SoldierType.Crossbowman ? Sfx.Id.Bolt : s.Type == SoldierType.Archer ? Sfx.Id.Arrow
                : s.Type == SoldierType.Fairy ? Sfx.Id.Magic : s.Type == SoldierType.Mage || s.Type == SoldierType.DragonRider ? Sfx.Id.Fire : Sfx.Id.Build;
            Sfx.Play(atkSnd, 0.3f, 0.12f);
            float delay = impact; // animasyonun darbe anı (gerçek sn; hız çarpanı animasyona zaten yansıdı)
            if (IsRangedView(s.Type))
            {
                Transform t; float cellsPerSec, arc, size = 0.5f; bool spin = false, bow = false;
                float h = s.Flying ? 0.95f : 0.42f;
                var ae = s.AtkElement;
                var he = s.Type == SoldierType.Mage || s.Type == SoldierType.DragonRider ? (ae == TowerElement.None ? TowerElement.Fire : ae) : ae; // Büyücü/Ejderha elementsizken de alev atar
                switch (s.Type)
                {
                    case SoldierType.Archer: t = VillageArt.Arrow(DynRoot()); cellsPerSec = 4.5f; arc = 0.35f; h = 0.45f; bow = true; break;
                    case SoldierType.Crossbowman: t = VillageArt.Arrow(DynRoot()); cellsPerSec = 8f; arc = 0.08f; h = 0.45f; bow = true; break; // arbalet oku: düz, hızlı
                    case SoldierType.Mage when ae == TowerElement.Poison: t = ModelArt.PoisonFlask(DynRoot()); cellsPerSec = 2.6f; arc = 0.55f; size = 0.7f; h = 0.55f; spin = true; break; // zehir şişesi fırlatır (approved #158)
                    case SoldierType.Mage: t = VillageArt.Projectile(DynRoot(), he, 0.2f); cellsPerSec = 3f; arc = 0.12f; size = 0.7f; h = 0.55f; break;
                    case SoldierType.Fairy: t = VillageArt.MagicOrb(DynRoot(), new Color(1f, 0.5f, 0.85f), 0.14f); cellsPerSec = 3.2f; arc = 0.05f; if (he == TowerElement.None) he = TowerElement.Magic; size = 0.45f; break;
                    case SoldierType.DragonRider: t = VillageArt.Projectile(DynRoot(), he, 0.38f); cellsPerSec = 2.6f; arc = 0.05f; size = 1.1f; h = 0.75f; break; // büyük ateş topu
                    default: t = VillageArt.Projectile(DynRoot(), TowerElement.None, 0.17f); cellsPerSec = 3.5f; arc = 0.9f; size = 0.8f; spin = true; h = 0.4f; break; // mancınık taşı
                }
                if (bow && ae != TowerElement.None) VillageArt.TintElement(t, ae);
                bool stone = s.Type == SoldierType.Catapult;
                var a = from + new Vector3(0f, h, 0f);
                float dist = Vector3.Distance(new Vector3(a.x, 0f, a.z), new Vector3(center.x, 0f, center.z));
                t.position = a;
                shots.Add(new Shot { T = t, A = a, B = center, T0 = Time.time + delay, Dur = Mathf.Max(0.32f, dist / cellsPerSec) / spd, Arc = arc, Spin = spin, TrailPs = stone ? null : FxKit.Trail(t, he, size * 1.2f), // ateşli ok alev izi, buz oku kristal, zehir damlası
                    OnHit = q => { FxKit.Impact(DynRoot(), he, q, size, spd); if (stone) { FxKit.DeployPuff(DynRoot(), q); Shake(0.03f, 0.12f); } } });
                t.gameObject.SetActive(false);
            }
            else
            {
                // vurulan nokta: yapının askere bakan yüzü
                bool giant = s.Type == SoldierType.Giant, ram = s.Type == SoldierType.Ram;
                var dir = new Vector3(from.x - center.x, 0f, from.z - center.z);
                var p = center + (dir.sqrMagnitude > 0.0001f ? dir.normalized * (tower ? 0.28f : 0.36f) : Vector3.zero);
                p.y = giant ? 0.5f : 0.32f;
                var e = s.AtkElement;
                After(delay, () =>
                {
                    FxKit.Spark(DynRoot(), FxKit.Blast, p, giant || ram ? new Color(1f, 0.75f, 0.25f) : new Color(1f, 0.96f, 0.7f), giant || ram ? 0.8f : 0.4f, 0.22f);
                    if (giant) Shake(0.03f, 0.1f);
                    if (e != TowerElement.None) FxKit.Impact(DynRoot(), e, p, 0.45f, spd); // elementli silah
                });
            }
        }

        private static bool IsRangedView(SoldierType t) =>
            t == SoldierType.Archer || t == SoldierType.Mage || t == SoldierType.Fairy || t == SoldierType.Catapult || t == SoldierType.DragonRider || t == SoldierType.Crossbowman;

        private readonly List<Shot> shots = new List<Shot>();
        private readonly List<Vector3> soldierPrev = new List<Vector3>();
        private readonly List<Transform> barFills = new List<Transform>();
        private int[] towerPrevCd;
        private bool[] structPrevAlive;

        private Transform DynRoot()
        {
            if (dynRoot == null) dynRoot = new GameObject("Battle").transform;
            return dynRoot;
        }

        private void UpdateBattleView()
        {
            var root = DynRoot();
            // askerler: modele dönüştür, yürüme sallantısı ve yöne dönüş
            while (soldierViews.Count < sim.Soldiers.Count)
            {
                var st = sim.Soldiers[soldierViews.Count];
                bool hero = st.Champion && sim.Siege == null;
                var tr = hero ? ModelArt.BuildHero(root, st.Type, st.Level) : VillageArt.BuildSoldier(root, st.Type, st.Level);
                if (st.Boss) tr.localScale *= 2.1f; // kuşatma bossu
                if (soldierViews.Count < 12 || soldierViews.Count % 4 == 0) FxKit.DeployPuff(root, new Vector3(st.X / 1000f, 0.05f, st.Y / 1000f)); // toplu gönderimde her 4 askerde bir
                if (st.AtkElement != TowerElement.None) { if (!ModelArt.ElementGear(tr, st.Type, st.AtkElement)) VillageArt.TintElement(tr, st.AtkElement); FxKit.SoldierAura(tr, st.AtkElement, st.Flying ? 0.45f : 0.28f); } // approved #121
                soldierViews.Add(tr);
                // asker can çubuğu (kameraya bakar, küçük)
                var sb = VillageArt.Group(root, "sbar", Vector3.zero, 45f);
                VillageArt.Part(sb, VillageArt.Shape.Box, Vector3.zero, new Vector3(0.36f, 0.06f, 0.03f), VillageArt.Mat(new Color(0.08f, 0.06f, 0.05f)));
                var sf = VillageArt.Group(sb, "fill", new Vector3(-0.17f, 0f, -0.02f));
                VillageArt.Part(sf, VillageArt.Shape.Box, new Vector3(0.17f, 0f, 0f), new Vector3(0.34f, 0.045f, 0.015f), VillageArt.Mat(new Color(0.3f, 0.9f, 0.3f), 0.2f, 0.6f));
                soldierBars.Add(sb); soldierBarFills.Add(sf); soldierBarColor.Add(0);
                soldierStatus.Add(MakeStatusIcons(sb, root)); soldierNextFx.Add(0f);
                soldierOff.Add(new Vector3(st.OffX / 1000f, 0f, st.OffY / 1000f));
                soldierRigs.Add(tr.GetComponent<ISoldierAnim>());
                soldierVel.Add(0f);
                { var sh = tr.GetComponent<SoldierHeight>(); float mh = sh != null ? sh.Value - 0.12f : ModelLibrary.WorldHeight(tr); soldierBarH.Add(mh > 0.05f ? Mathf.Min(mh, 1.6f) + 0.12f : 0.5f); }
                soldierPrevAttacks.Add(st.AttackCount);
                soldierDir.Add(Vector3.forward);
                soldierSep.Add(Vector3.zero);
                soldierDisp.Add(Vector3.zero);
                soldierPrev.Add(new Vector3(st.X / 1000f, 0f, st.Y / 1000f));
            }
            for (int i = 0; i < sim.Soldiers.Count; i++)
            {
                var s = sim.Soldiers[i];
                var t = soldierViews[i];
                if (t.gameObject.activeSelf && !s.Alive && s.Type == SoldierType.Bomber && s.AttackCount > 0)
                {
                    FxKit.Impact(DynRoot(), TowerElement.Fire, t.position + new Vector3(0f, 0.25f, 0f), 1.1f, Mathf.Max(1f, speed)); // bombacı patladı
                    Shake(0.06f, 0.2f);
                }
                if (s.Alive && !t.gameObject.activeSelf) t.gameObject.SetActive(true);
                if (soldierBars[i].gameObject.activeSelf != s.Alive) soldierBars[i].gameObject.SetActive(s.Alive);
                if (!s.Alive) { Show(soldierStatus[i][4], false); SoldierDying(i, t, s); continue; } // savrulur, kaybolur
                // ara konum: önceki adım → şimdiki adım, kalan süre oranında
                float alpha = sim.Finished ? 1f : Mathf.Clamp01(tickAcc / SimTickSeconds);
                var prevSim = i < simPrevPos.Count ? simPrevPos[i] : new Vector2(s.X, s.Y);
                var p = new Vector3(Mathf.Lerp(prevSim.x, s.X, alpha) / 1000f, 0f, Mathf.Lerp(prevSim.y, s.Y, alpha) / 1000f);
                var d = p - soldierPrev[i];
                float dt = Mathf.Max(Time.deltaTime, 0.0001f);
                // ekrandaki gerçek hız (kare/sn), yumuşatılmış: yürüme animasyonu buna uyar
                soldierVel[i] = Mathf.Lerp(soldierVel[i], d.magnitude / dt, 1f - Mathf.Exp(-10f * dt));
                bool moving = soldierVel[i] > 0.06f;
                // yön: yürürken gidiş yönüne, dururken (saldırırken) hedef yapıya döner; kare hızından bağımsız yumuşak dönüş
                Vector3 face = Vector3.zero;
                if (!moving && s.TargetId >= 0 && s.TargetId < sim.Structures.Count)
                {
                    var tg = sim.Structures[s.TargetId];
                    face = new Vector3(tg.Pos.X, 0f, tg.Pos.Y) - t.position; face.y = 0f;
                }
                else if (d.sqrMagnitude > 0.0000004f) face = d;
                if (face.sqrMagnitude > 0.0001f)
                    t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(face.normalized, Vector3.up), 1f - Mathf.Exp(-(moving ? 10f : 14f) * dt));
                var rig = soldierRigs[i];
                float bob = moving && rig is CharacterRig ? Mathf.Abs(Mathf.Sin(Time.time * 11f + i)) * 0.025f : 0f;
                if (rig != null)
                {
                    rig.SetMoving(moving);
                    rig.SetSpeed(soldierVel[i]);
                }
                if (s.AttackCount != soldierPrevAttacks[i])
                {
                    soldierPrevAttacks[i] = s.AttackCount;
                    float interval = RealSeconds(s.IntervalTicks) / Mathf.Max(1f, speed);
                    float impact = rig != null ? rig.TriggerAttack(interval) : 0.15f;
                    OnSoldierAttack(s, t.position, impact);
                }
                // Kişisel duruş: her yer askeri yolun içinde kendine ait sabit bir sapmayla yürür (dünya ekseninde; köşede dönmez).
                // Uçanlar simülasyonun verdiği dağılımı kullanır. Üst üste binme, aşağıdaki yumuşak ayrışmayla önlenir.
                Vector3 offTarget = s.Flying
                    ? new Vector3(s.OffX / 1000f, 0f, s.OffY / 1000f)
                    : new Vector3(((s.Id * 73) % 100 / 100f - 0.5f) * 0.3f, 0f, ((s.Id * 41 + 17) % 100 / 100f - 0.5f) * 0.3f);
                soldierOff[i] = Vector3.Lerp(soldierOff[i], offTarget + soldierSep[i], Mathf.Min(1f, Time.deltaTime * 5f));
                t.position = p + soldierOff[i] + new Vector3(0f, (s.Flying ? 0.9f + Mathf.Sin(Time.time * 3f + i) * 0.05f : 0.05f) + bob + CelebrateHop(i), 0f);
                soldierDisp[i] = t.position;
                soldierPrev[i] = p;
                // can çubuğu: başın üstünde; renk yeşil > sarı > kırmızı
                float hf = s.MaxHp > 0 ? Mathf.Clamp01((float)s.Hp / s.MaxHp) : 0f;
                soldierBars[i].position = t.position + new Vector3(0f, soldierBarH[i], 0f);
                soldierBarFills[i].localScale = new Vector3(Mathf.Max(0.03f, hf), 1f, 1f);
                UpdateStatus(i, s, t.position);
                int ci = hf > 0.6f ? 0 : (hf > 0.3f ? 1 : 2);
                if (ci != soldierBarColor[i])
                {
                    soldierBarColor[i] = ci;
                    soldierBarFills[i].GetComponentInChildren<MeshRenderer>().sharedMaterial = VillageArt.Mat(ci == 0 ? new Color(0.3f, 0.9f, 0.3f) : (ci == 1 ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.2f)), 0.2f, 0.6f);
                }
            }

            SeparateSoldiers();

            // yapılar: can çubuğu, yıkım dumanı, kule atışı
            JuiceStructures(); // hasar sayıları + yıldız eşikleri
            UpdateDeployZone(); // saldırı alanı ipucu
            int n = sim.Structures.Count;
            if (towerPrevCd == null || towerPrevCd.Length != n)
            {
                towerPrevCd = new int[n]; structPrevAlive = new bool[n];
                for (int i = 0; i < n; i++) { towerPrevCd[i] = sim.Structures[i].Cooldown; structPrevAlive[i] = sim.Structures[i].Alive; }
            }
            while (barViews.Count < n)
            {
                var st = sim.Structures[barViews.Count];
                var holder = VillageArt.Group(root, "bar", new Vector3(st.Pos.X, st.Kind == StructKind.Tower ? 1.75f : 1.0f, st.Pos.Y), 45f);
                VillageArt.Part(holder, VillageArt.Shape.Box, Vector3.zero, new Vector3(0.74f, 0.09f, 0.04f), VillageArt.Mat(new Color(0.08f, 0.06f, 0.05f)));
                var fill = VillageArt.Group(holder, "fill", new Vector3(-0.35f, 0f, -0.025f));
                VillageArt.Part(fill, VillageArt.Shape.Box, new Vector3(0.35f, 0f, 0f), new Vector3(0.7f, 0.065f, 0.02f), VillageArt.Mat(Color.white, 0.2f, 0.6f));
                barViews.Add(holder);
                barFills.Add(fill);
            }
            for (int i = 0; i < n; i++)
            {
                var st = sim.Structures[i];
                bool show = st.Alive && st.Hp < st.MaxHp;
                if (barViews[i].gameObject.activeSelf != show) barViews[i].gameObject.SetActive(show);
                if (show)
                {
                    float f = st.MaxHp > 0 ? Mathf.Clamp01((float)st.Hp / st.MaxHp) : 0f;
                    barFills[i].localScale = new Vector3(Mathf.Max(0.02f, f), 1f, 1f);
                    var r = barFills[i].GetComponentInChildren<MeshRenderer>();
                    r.sharedMaterial = VillageArt.Mat(f > 0.6f ? new Color(0.3f, 0.9f, 0.3f) : (f > 0.3f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.2f)), 0.2f, 0.6f);
                }
                if (structPrevAlive[i] && !st.Alive) StructureDestroyed(st); // toz, moloz, sarsıntı, "YIKILDI"
                structPrevAlive[i] = st.Alive;
                DamageFx(i, st);

                if (st.Kind == StructKind.Tower && st.Science == TowerElement.Ballista && towerViews.TryGetValue(st.Pos, out var bv) && bv != null)
                {
                    var aimer = bv.GetComponentInChildren<BallistaAim>();
                    if (aimer != null) { var tg = st.Alive ? sim.TowerTargetOf(st) : null; aimer.AimAt(tg != null ? new Vector3(tg.X / 1000f, 0f, tg.Y / 1000f) : (Vector3?)null); }
                }
                if (st.Kind == StructKind.Tower && st.Alive && st.Cooldown > towerPrevCd[i]) SpawnShot(st);
                towerPrevCd[i] = st.Cooldown;
            }

            // mermiler
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var sh = shots[i];
                if (sh.T == null) { shots.RemoveAt(i); continue; }
                float a = (Time.time - sh.T0) / sh.Dur;
                if (a < 0f) { if (sh.T.gameObject.activeSelf) sh.T.gameObject.SetActive(false); continue; } // bırakma anı gelmedi
                if (!sh.T.gameObject.activeSelf) sh.T.gameObject.SetActive(true);
                if (a >= 1f)
                {
                    sh.OnHit(sh.B);
                    FxKit.TrailStop(sh.TrailPs); // iz mermiden ayrılır, sönerek kaybolur
                    Destroy(sh.T.gameObject); shots.RemoveAt(i); continue;
                }
                float arc = sh.Arc;
                var pos = Vector3.Lerp(sh.A, sh.B, a) + new Vector3(0f, Mathf.Sin(a * Mathf.PI) * arc, 0f);
                // yönü yayın teğetine göre (ok ucu önce yükselir sonra iner)
                var vel = (sh.B - sh.A) + new Vector3(0f, Mathf.Cos(a * Mathf.PI) * Mathf.PI * arc, 0f);
                sh.T.position = pos;
                if (vel.sqrMagnitude > 0.0001f) sh.T.rotation = Quaternion.LookRotation(vel.normalized, Vector3.up);
                if (sh.Spin) sh.T.Rotate(Time.time * 720f % 360f, 0f, 0f, Space.Self);
                else sh.T.Rotate(0f, 0f, Time.time * 400f % 360f, Space.Self); // uçarken burgu gibi döner
            }

            for (int i = later.Count - 1; i >= 0; i--)
                if (Time.time >= later[i].At) { var act = later[i].Do; later.RemoveAt(i); act(); }
        }

        /// <summary>
        /// Görsel ayrışma: birbirine 0,26 kareden fazla yaklaşan yer askerleri hafifçe itilir (yalnızca çizim; simülasyon değişmez).
        /// İtme birikir ve yavaşça söner; kalabalıkta askerler doğal biçimde dağılır.
        /// </summary>
        private void SeparateSoldiers()
        {
            const float minD = 0.26f;
            int n = Mathf.Min(sim.Soldiers.Count, soldierDisp.Count);
            for (int i = 0; i < n; i++) soldierSep[i] *= 0.95f; // sönme (birikip itişmesin)
            for (int i = 0; i < n; i++)
            {
                var a = sim.Soldiers[i];
                if (!a.Alive || a.Flying) continue;
                for (int j = i + 1; j < n; j++)
                {
                    var b = sim.Soldiers[j];
                    if (!b.Alive || b.Flying) continue;
                    var dlt = soldierDisp[i] - soldierDisp[j]; dlt.y = 0f;
                    float d2 = dlt.sqrMagnitude;
                    if (d2 >= minD * minD) continue;
                    float dd = Mathf.Sqrt(d2);
                    var dir = dd > 0.0001f ? dlt / dd : new Vector3(((i * 31 + j * 7) % 7) - 3f, 0f, ((i * 13 + j) % 5) - 2f).normalized;
                    var push = dir * ((minD - dd) * 0.15f);
                    soldierSep[i] += push; soldierSep[j] -= push;
                }
            }
            for (int i = 0; i < n; i++) if (soldierSep[i].sqrMagnitude > 0.04f) soldierSep[i] = soldierSep[i].normalized * 0.2f;
        }

        /// <summary>
        /// Kule atışı görseli (simülasyonla aynı hedef). Element başına mermi ve isabet efekti:
        /// Ok (kritikte büyük sarı parlama), Ateş (alevli top + alan patlaması), Buz (buz parçası + mavi patlama),
        /// Zehir (yeşil küre + bulut), Büyü (mor küre), Şimşek (anında zikzak yıldırım + 2 askere sıçrama).
        /// </summary>
        private void SpawnShot(SimStructure tower)
        {
            var first = sim.TowerTargetOf(tower); // simülasyonla aynı hedef kuralı
            if (first == null) return;
            SpawnShot(tower, first, 0f);
            if (ContentCatalog.TowerFor(tower.TowerType, tower.Element, tower.Science).ExtraArrows > 0) SpawnShot(tower, sim.SecondArrowTarget(tower, first), 0.18f); // Ok: 2. ok (yandan çıkar)
        }

        private void SpawnShot(SimStructure tower, SimSoldier best, float side)
        {
            if (best == null) return;
            TowerKick(tower.Pos, tower.Element == TowerElement.Fire ? 0.12f : 0.07f); // ateş eden kule bir an geri teper
            var e = tower.Science != TowerElement.None ? tower.Science : tower.Element; // mermi biçimi bilimden (Ok/Zehir/Balista), yoksa elementten
            var col = VillageArt.ElementColor(e);
            var a = new Vector3(tower.Pos.X + side, 1.25f, tower.Pos.Y - side);
            var b = new Vector3(best.X / 1000f + side * 0.3f, best.Flying ? 1.0f : 0.25f, best.Y / 1000f);
            float spd = Mathf.Max(1f, speed);
            float dist = Vector3.Distance(a, b);
            if (e == TowerElement.Lightning)
            {
                Sfx.Play(Sfx.Id.Zap, 0.55f);
                FxKit.Muzzle(DynRoot(), e, a, b - a, spd, 0.8f);
                FxKit.Lightning(DynRoot(), a, b); FxKit.Impact(DynRoot(), e, b, 0.8f, spd);
                // zincir: hedefin 2 hücre yakınındaki en yakın 2 asker (simülasyondaki sıçramanın görsel karşılığı)
                var hit = new HashSet<int> { best.Id };
                var cur = best; var curPos = b;
                for (int n = 0; n < 2; n++)
                {
                    SimSoldier next = null; float bd = 2.01f;
                    foreach (var o in sim.Soldiers)
                    {
                        if (!o.Alive || hit.Contains(o.Id)) continue;
                        float d = Vector2.Distance(new Vector2(cur.X, cur.Y), new Vector2(o.X, o.Y)) / 1000f;
                        if (d < bd) { bd = d; next = o; }
                    }
                    if (next == null) break;
                    var np = new Vector3(next.X / 1000f, next.Flying ? 1.0f : 0.25f, next.Y / 1000f);
                    FxKit.Lightning(DynRoot(), curPos, np, 0.18f); FxKit.Impact(DynRoot(), e, np, 0.5f, spd);
                    hit.Add(next.Id); cur = next; curPos = np;
                }
                return;
            }
            Transform t; float cellsPerSec, arc; System.Action<Vector3> onHit;
            switch (e)
            {
                case TowerElement.Fire:
                    Sfx.Play(Sfx.Id.Fire, 0.6f);
                    t = VillageArt.Projectile(DynRoot(), e, 0.24f); cellsPerSec = 3.5f; arc = 0.35f;
                    onHit = p => { FxKit.Impact(DynRoot(), e, p, 1.1f, spd); Shake(0.05f, 0.18f); }; break; // alan 1,2 hücre
                case TowerElement.Ice:
                    Sfx.Play(Sfx.Id.Ice, 0.5f);
                    t = VillageArt.Projectile(DynRoot(), e, 0.2f); cellsPerSec = 8f; arc = 0.1f;
                    onHit = p => FxKit.Impact(DynRoot(), e, p, 0.8f, spd); break;
                case TowerElement.Poison:
                    Sfx.Play(Sfx.Id.Poison, 0.5f);
                    t = VillageArt.Projectile(DynRoot(), e, 0.17f); cellsPerSec = 5f; arc = 0.25f;
                    onHit = p => FxKit.Impact(DynRoot(), e, p, 0.85f, spd); break;
                case TowerElement.Ballista:
                {
                    // dev balista oku: hızlı, düz; isabette ağır darbe
                    if (towerViews.TryGetValue(tower.Pos, out var bv) && bv != null)
                        bv.GetComponentInChildren<BallistaAim>()?.Fire(ContentCatalog.TowerFor(tower.TowerType, tower.Element, tower.Science).IntervalTicks * SimTickSeconds / spd);
                    Sfx.Play(Sfx.Id.Bolt, 0.75f);
                    t = VillageArt.Arrow(DynRoot()); t.localScale = Vector3.one * 3.2f; cellsPerSec = 10f; arc = 0.04f; // iri ok + açık iz: uzaktan seçilsin
                    onHit = p => { FxKit.Impact(DynRoot(), e, p, 1.0f, spd); Shake(0.04f, 0.12f); };
                    break;
                }
                case TowerElement.Magic:
                    Sfx.Play(Sfx.Id.Magic, 0.5f);
                    t = VillageArt.Projectile(DynRoot(), e, 0.18f); cellsPerSec = 5.5f; arc = 0.15f;
                    onHit = p => FxKit.Impact(DynRoot(), e, p, 0.8f, spd); break;
                default: // elementsiz ve Ok
                {
                    Sfx.Play(Sfx.Id.Arrow, 0.45f);
                    t = VillageArt.Arrow(DynRoot()); cellsPerSec = 9f; arc = 0.25f;
                    // kritik: simülasyondaki deterministik formülün aynısı (atış bir önceki adımda oldu)
                    var def = ContentCatalog.TowerFor(tower.TowerType, tower.Element, tower.Science);
                    bool crit = def.CritPct > 0 && ((sim.Tick - 1) * 31 + tower.Id * 17 + best.Id * 7) % 100 < def.CritPct;
                    if (crit) t.localScale = Vector3.one * 1.4f;
                    onHit = p => FxKit.Impact(DynRoot(), e, p, crit ? 0.9f : 0.5f, spd, crit);
                    break;
                }
            }
            t.position = a;
            FxKit.Muzzle(DynRoot(), e, a, b - a, spd, e == TowerElement.Fire ? 1.1f : 0.75f); // atış parlaması
            shots.Add(new Shot { T = t, A = a, B = b, T0 = Time.time, Dur = Mathf.Max(0.12f, dist / cellsPerSec) / spd, Arc = arc, OnHit = onHit,
                TrailPs = FxKit.Trail(t, e, e == TowerElement.Ballista ? 2.6f : e == TowerElement.Fire ? 1.3f : 1f) });
        }

        private void HandleBattleInput(Vector2 pos, bool down, bool held, bool pinching)
        {
            if (dragBlocked || pinching || (!held && !down)) { deployTimer = 0f; return; }
            // kırmızı alanın dışında basılırsa sürükleme kamerayı kaydırır (köydeki gibi); içinde basılırsa asker gönderir
            if (sim.Siege != null && down && !dragBlocked && TryGetCell(pos, out var pc)) TapPower(pc);
            if (down) battlePan = sim.Siege != null || battleOver || sim.Finished || sim.IsReplay || !TryGetZoneCell(pos, out _, out _);
            if (battlePan)
            {
                Vector2 delta = UnityEngine.InputSystem.Pointer.current.delta.ReadValue();
                if (!down && RayToPlane(pos, out var cur) && RayToPlane(pos - delta, out var prev)) { var mv = prev - cur; target += mv; panVel = Time.deltaTime > 0f ? Vector3.Lerp(panVel, mv / Time.deltaTime, 0.5f) : panVel; }
                return;
            }
            if (battleOver || sim.Finished) return;
            deployTimer -= Time.deltaTime;
            if (!down && deployTimer > 0f) return;
            if (!TryGetZoneCell(pos, out int x, out int row)) return;
            if (!sim.Deploy(selSoldier, x, row, out string err)) Toast(err); else { Sfx.Play(Sfx.Id.Deploy, 0.5f, 0.15f); BattleCry(selSoldier, pos); }
            deployTimer = 0.12f;
        }

        // her asker türü savaşta ilk inişinde bir nara atar (SoldierLines.Cries); yeni savaşta yeniden
        private object crySim; private int cryMask;
        private void BattleCry(SoldierType t, Vector2 screen)
        {
            if (crySim != sim) { crySim = sim; cryMask = 0; }
            int bit = 1 << ((int)t & 31);
            string line = SoldierLines.Cry((int)t);
            if ((cryMask & bit) != 0 || line == null || !RayToPlane(screen, out var w)) return;
            cryMask |= bit;
            PopText(w + Vector3.up * 1.4f, line, new Color(1f, 0.93f, 0.7f), 17f, 2.2f);
        }

        /// <summary>Kalan tüm askerleri girişlerin önüne sırayla gönderir (kolaylık; kural aynı: Deploy).</summary>
        private void DeployAll()
        {
            var xs = new List<int>();
            for (int x = 0; x < layout.Size; x++) if (layout.IsEntrance(new GameCore.Grid.GridPos(x, 0))) xs.Add(x);
            if (xs.Count == 0) xs.Add(layout.Size / 2);
            int k = 0, guard = 0;
            for (int i = 0; i <= ContentCatalog.SoldierTypeCount; i++) // sonuncusu Lonca Askeri
            {
                var t = (SoldierType)i;
                while (sim.StockOf(t) > 0 && guard++ < 600)
                {
                    if (!sim.Deploy(t, xs[k % xs.Count], 1 + (k / xs.Count) % 2, out _)) break;
                    k++;
                }
            }
        }

        private bool TryGetZoneCell(Vector2 screen, out int x, out int row)
        {
            x = -1; row = -1;
            if (!RayToPlane(screen, out var hit)) return false;
            x = Mathf.RoundToInt(hit.x);
            row = -Mathf.RoundToInt(hit.z);
            return x >= 0 && x < layout.Size && row >= 1 && row <= VillageLayoutRows;
        }

        private const int VillageLayoutRows = GameCore.Village.VillageLayout.AttackZoneRows;

        private int LiveDamagePct()
        {
            var pcts = new List<int>();
            foreach (var st in sim.Structures) pcts.Add(st.Alive ? 100 - st.Hp * 100 / st.MaxHp : 100);
            return CombatMath.OverallDamagePct(pcts);
        }
    }
}
