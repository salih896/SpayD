using System.Collections.Generic;
using UnityEngine;
using GameCore.Combat;
using GameCore.Economy;
using GameCore.Game;
using GameCore.Grid;
using GameCore.Progression;
using GameCore.Village;

namespace GameClient
{
    /// <summary>
    /// Köy Düzeni modu (kullanıcı kararı 15.11.2026): yollar dahil her şey envanterde; sürükle-bırak ile yerleştirilir.
    /// Bu moda girmeden hiçbir yapı kurulamaz. "Onayla" kuralları denetler (yollar bağlı, yapılar yola bağlı, sınırlar,
    /// maliyet) ve geçerse yenilikleri köye aktarır; geçmezse ekranın ortasında bildirim çıkar.
    /// </summary>
    public sealed partial class VillageBootstrap
    {
        private static readonly string[] InvTabs = { "Envanter", "Bina", "Kule", "Tuzak" };
        private static readonly BuildingType[] ShopBuildingOrder =
        {
            BuildingType.Forest, BuildingType.LumberDepot, BuildingType.VillagerHouse, BuildingType.Barracks, BuildingType.StoneQuarry, BuildingType.StoneDepot,
            BuildingType.University, BuildingType.GoldMine, BuildingType.Bank, BuildingType.IronMine, BuildingType.IronDepot
        };

        private LayoutDraft draft;
        private bool LayoutMode => draft != null;
        private int invTab;
        private float invScroll;
        // palet: yana sürükleyince kayar, yukarı sürükleyince kart köye taşınır (kullanıcı isteği 30.11.2026)
        private int palPress = -1; private Vector2 palStart; private bool palArmed, palScrolling;
        private readonly Dictionary<int, (DraftKind kind, int type, DraftItem item, bool enabled, string reason)> palCards = new Dictionary<int, (DraftKind, int, DraftItem, bool, string)>();
        private DraftItem dragItem;
        private bool dragFromCell;
        private GridPos dragOrigin;
        private bool entranceMode;
        private Rect invPanelGui;
        private Transform ghostRoot;
        private int ghostId = -1;
        private HashSet<GridPos> problemCells = new HashSet<GridPos>();
        private string draftError = "";
        private bool draftOk;

        private const float InvPanelH = 168f;

        /// <summary>Zıplayan aşağı ok (arayüz): tip noktası p; üstünde kısa açıklama.</summary>
        private void UiArrow(Vector2 p, string label)
        {
            float bob = Mathf.Abs(Mathf.Sin(Time.time * 5f)) * 8f;
            var r = new Rect(p.x - 16f, p.y - 34f - bob, 32f, 32f);
            GUI.DrawTexture(r, UiTheme.ArrowDown);
            if (!string.IsNullOrEmpty(label))
            {
                var st = new GUIStyle(UiTheme.PillBad) { fontSize = 12 };
                float tw = st.CalcSize(new GUIContent(label)).x + 20f;
                GUI.Label(new Rect(p.x - tw * 0.5f, r.y - 24f, tw, 22f), label, st);
            }
        }

        /// <summary>Köyde oklarla gösterilecek hücreler: kurala uymayanlar + giriş yoksa alt kenar.</summary>
        private List<GridPos> ArrowCells()
        {
            var list = new List<GridPos>(problemCells);
            if (draft != null && draft.Entrances.Count == 0)
            {
                bool any = false;
                foreach (var kv in draft.Cells) if (kv.Key.Y == 0 && kv.Value.Kind == DraftKind.Road) { list.Add(kv.Key); any = true; }
                if (!any) list.Add(new GridPos(draft.Size / 2, 0));
            }
            return list;
        }

        private void EnterLayout()
        {
            draft = new LayoutDraft(g);
            tab = Tab.Village;
            selCell = new GridPos(-1, -1);
            invTab = draft.Inventory.Count > 0 ? 0 : 1;
            invScroll = 0f;
            entranceMode = false;
            dirty = true;
        }

        /// <summary>Köyde seçili kuleyi/duvarı çevir: Köy Düzeni açılır, yapı envantere alınıp çevrilir; yeni yerine sürüklenir (approved #119).</summary>
        private void ConvertFromVillage(GridPos p)
        {
            if (g.IsUpgrading(JobKind.Tower, p, SoldierType.Swordsman) || g.IsUpgrading(JobKind.TowerElement, p, SoldierType.Swordsman)) { Notice("Bu yapıda iş sürüyor: bitince çevirebilirsin"); return; }
            EnterLayout();
            var it = draft.PickUp(p, out var e);
            if (it == null) { ExitLayout(); Notice(e); return; }
            if (!draft.TryConvert(it, out e)) { draft.Place(it, p, out _); Notice(e); return; }
            invTab = 0; invScroll = 0f;
            Notice(it.Tower == TowerType.Wall ? "Duvar (Sv " + draft.LevelOf(it) + ") envanterde: yolun ÜSTÜNE sürükle, sonra ONAYLA" : "Kule (Sv " + draft.LevelOf(it) + ") envanterde: yolun YANINA sürükle, sonra ONAYLA");
        }

        private void ExitLayout()
        {
            draft = null;
            dragItem = null;
            entranceMode = false;
            HideGhost();
            dirty = true;
        }

        private void ConfirmLayout()
        {
            string err;
            string ops = draft.OpsText;
            if (g.TryApplyLayout(draft, out err))
            {
                Sync("layout " + ops);
                ExitLayout();
                FlushLevelUps();
                Toast("Köy düzeni kaydedildi");
                LastSave();
            }
            else popups.Add("DÜZEN KABUL EDİLMEDİ\n" + err);
        }

        // ---------- Girdi ----------
        private void HandleLayoutInput(Vector2 pos, bool down, bool held, bool pinching)
        {
            draft.SyncRoadLimit();
            if (dragItem != null)
            {
                UpdateGhost(pos);
                if (held) return;
                DropDragged(pos);
                return;
            }
            if (pinching) return;
            if (down)
            {
                dragging = false;
                pressStart = pos;
                if (dragBlocked) return;
                if (!TryGetCell(pos, out var cell)) return;
                if (entranceMode)
                {
                    string e;
                    if (draft.ToggleEntrance(cell, out e)) dirty = true; else Toast(e);
                    dragBlocked = true;
                    return;
                }
                if (draft.At(cell) != null)
                {
                    string e;
                    var it = draft.PickUp(cell, out e);
                    if (it == null) { Toast(e); dragBlocked = true; return; }
                    dragItem = it; dragFromCell = true; dragOrigin = cell;
                    dirty = true;
                    UpdateGhost(pos);
                }
                return;
            }
            // boş zemin sürükleme = kaydır
            if (held && !dragBlocked)
            {
                if (!dragging && (pos - pressStart).sqrMagnitude > 144f) dragging = true;
                if (dragging)
                {
                    var ptr = UnityEngine.InputSystem.Pointer.current;
                    Vector2 delta = ptr != null ? ptr.delta.ReadValue() : Vector2.zero;
                    if (RayToPlane(pos, out var cur) && RayToPlane(pos - delta, out var prev)) target += prev - cur;
                }
            }
        }

        private bool OverGui(Rect r, Vector2 screen)
        {
            var gp = ScreenToGui(screen);
            return r.Contains(gp);
        }

        private void DropDragged(Vector2 pos)
        {
            var it = dragItem;
            dragItem = null;
            HideGhost();
            string err = null;
            bool placed = false;
            if (!OverGui(invPanelGui, pos) && TryGetCell(pos, out var cell))
            {
                placed = draft.Place(it, cell, out err);
                if (placed) { popCell = cell; popAt = Time.unscaledTime; FxKit.Construction(null, new Vector3(cell.X, 0f, cell.Y)); DropPuff(new Vector3(cell.X, 0f, cell.Y)); } // yerleşti: toz + halka
                else Shake(0.06f, 0.2f); // yerleşmedi: hafif sarsıntı
                if (!placed && dragFromCell) draft.Place(it, dragOrigin, out _); // geçersizse eski yerine dön
            }
            else if (dragFromCell && !OverGui(invPanelGui, pos)) draft.Place(it, dragOrigin, out _);
            // yeni satın alma yerleşmediyse iptal (envanterde ödenmemiş öğe kalmasın)
            if (!placed && it.IsNew && draft.Inventory.Contains(it)) draft.CancelPurchase(it, out _);
            if (!string.IsNullOrEmpty(err)) Toast(err);
            dirty = true;
        }

        // ---------- Hayalet (sürüklenen öğenin önizlemesi) ----------
        private void UpdateGhost(Vector2 screen)
        {
            if (dragItem == null) { HideGhost(); return; }
            if (ghostRoot == null || ghostId != dragItem.Id)
            {
                HideGhost();
                ghostRoot = new GameObject("Ghost").transform;
                ghostId = dragItem.Id;
                var p = Vector3.zero;
                switch (dragItem.Kind)
                {
                    case DraftKind.Building: VillageArt.BuildBuilding(ghostRoot, dragItem.Building, draft.LevelOf(dragItem), 7, p); break;
                    case DraftKind.Tower: VillageArt.BuildTower(ghostRoot, dragItem.Tower, draft.LevelOf(dragItem), false, p); break;
                    case DraftKind.Trap: VillageArt.BuildTrap(ghostRoot, p, dragItem.Trap); break;
                    default: VillageArt.BuildRoad(ghostRoot, p, dragItem.Tier, new[] { false, false, false, false }, 7); break;
                }
                VillageArt.BuildSelection(ghostRoot, p);
            }
            bool overUi = OverGui(invPanelGui, screen);
            if (!overUi && RayToPlane(screen, out var hit))
            {
                ghostRoot.gameObject.SetActive(true);
                var cell = new Vector3(Mathf.Round(hit.x), 0.06f, Mathf.Round(hit.z));
                ghostRoot.position = layout.InBounds(new GridPos((int)cell.x, (int)cell.z)) ? cell : new Vector3(hit.x, 0.06f, hit.z);
            }
            else ghostRoot.gameObject.SetActive(false);
        }

        private void HideGhost()
        {
            if (ghostRoot != null) Destroy(ghostRoot.gameObject);
            ghostRoot = null;
            ghostId = -1;
        }

        // ---------- Arayüz ----------
        private struct InvGroup { public DraftItem First; public int Count; }

        private List<InvGroup> InventoryGroups()
        {
            var list = new List<InvGroup>();
            var idx = new Dictionary<string, int>();
            foreach (var it in draft.Inventory)
            {
                int sub = it.Kind == DraftKind.Building ? (int)it.Building : it.Kind == DraftKind.Tower ? (int)it.Tower : it.Kind == DraftKind.Trap ? (int)it.Trap : (int)it.Tier;
                string key = it.Kind + ":" + sub + ":" + (it.HasOrigin ? draft.LevelOf(it) : 0);
                if (idx.TryGetValue(key, out int i)) { var gr = list[i]; gr.Count++; list[i] = gr; }
                else { idx[key] = list.Count; list.Add(new InvGroup { First = it, Count = 1 }); }
            }
            return list;
        }

        private static Color ItemColor(DraftItem it)
        {
            switch (it.Kind)
            {
                case DraftKind.Building: return BuildingColor(it.Building);
                case DraftKind.Tower: return TowerColor(it.Tower);
                case DraftKind.Trap: return TrapColor(it.Trap);
                default: return new Color(0.62f, 0.48f, 0.32f);
            }
        }

        private float invTabTime, planOpen; private int layoutDrawFrame = -10;

        // ---------- "Mimar planı" teması (approved #178): lacivert çizim kâğıdı, camgöbeği çizgiler, kayan ızgara ----------
        private static readonly Vector2[] PlanCorners = { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        private static Texture2D planGrid;
        private static Texture2D PlanGrid
        {
            get
            {
                if (planGrid != null) return planGrid;
                planGrid = new Texture2D(64, 64, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                for (int x = 0; x < 64; x++)
                    for (int y = 0; y < 64; y++) planGrid.SetPixel(x, y, new Color(1f, 1f, 1f, x < 2 || y < 2 ? 1f : x % 16 == 0 || y % 16 == 0 ? 0.35f : 0f));
                planGrid.Apply(true);
                return planGrid;
            }
        }

        private static void Blueprint(Rect r, float radius)
        {
            RD(r, new Color(0.035f, 0.11f, 0.22f, 0.95f), 0f, radius);
            var old = GUI.color; GUI.color = new Color(0.4f, 0.8f, 1f, 0.16f * old.a);
            float o = Time.unscaledTime * 0.04f; // ızgara yavaşça kayar
            GUI.DrawTextureWithTexCoords(new Rect(r.x + 3f, r.y + 3f, r.width - 6f, r.height - 6f), PlanGrid, new Rect(o, o * 0.5f, r.width / 64f, r.height / 64f), true);
            GUI.color = old;
            RD(r, new Color(0.4f, 0.85f, 1f, 0.9f), 2f, radius);
        }

        private static bool PlanTab(Rect r, string label, bool on, int i)
        {
            float lift = on ? 2f + Mathf.Sin(Time.unscaledTime * 3f) : 0f; r.y -= lift;
            RD(r, on ? new Color(0.16f, 0.55f, 0.8f, 0.98f) : new Color(0.06f, 0.18f, 0.33f, 0.95f), 0f, 9f);
            RD(r, on ? Color.white : new Color(0.4f, 0.75f, 0.95f, 0.7f), on ? 2f : 1.2f, 9f);
            GUI.Label(r, "<size=14><b>" + label + "</b></size>", UiTheme.Center);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>Açılış: köyün üstünden bir çizim ışığı geçer.</summary>
        private static void PlanSweep(float w, float h, float t)
        {
            if (t > 0.7f) return;
            float x = Mathf.Lerp(-80f, w + 80f, t / 0.7f), a = 1f - t / 0.7f; var old = GUI.color;
            GUI.color = new Color(0.1f, 0.35f, 0.6f, 0.35f * a); GUI.DrawTexture(new Rect(0f, 0f, w, h), UiTheme.White);
            GUI.color = new Color(0.5f, 0.9f, 1f, 0.5f); GUI.DrawTexture(new Rect(x - 60f, 0f, 120f, h), FxKit.Glow, ScaleMode.StretchToFill, true);
            GUI.color = new Color(0.85f, 1f, 1f, 0.9f); GUI.DrawTexture(new Rect(x - 1.5f, 0f, 3f, h), UiTheme.White);
            GUI.color = old;
        }

        /// <summary>Düzen kipinde köyün üstünde parlayan plan ızgarası (Rebuild kurar, her karede nabız atar).</summary>
        private Material planMat;
        private void BuildPlanGrid()
        {
            if (!LayoutMode) return;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            float n = layout.Size, c = (n - 1f) * 0.5f;
            q.name = "planGrid"; q.transform.SetParent(viewRoot, false); q.transform.SetPositionAndRotation(new Vector3(c, 0.045f, c), Quaternion.Euler(90f, 0f, 0f)); q.transform.localScale = new Vector3(n, n, 1f);
            if (planMat == null) planMat = new Material(FxKit.Mat(PlanGrid, true));
            planMat.mainTextureScale = new Vector2(n, n);
            var mr = q.GetComponent<MeshRenderer>(); mr.sharedMaterial = planMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void PulsePlanGrid()
        {
            if (planMat != null && LayoutMode) { var c = new Color(0.35f, 0.8f, 1f, 1f) * (0.22f + 0.1f * Mathf.Sin(Time.time * 2.2f)); planMat.color = c; }
        }

        /// <summary>Köy Düzeni üst şeridi (12.12.2026): Yol / Kule / Tuzak / Kışla hakları küçük dolum çubuklarıyla; dolu olan turuncu. Sağda ödenecek bedel.</summary>
        private void DrawLayoutChips(Rect sr, ResourceCost cost)
        {
            Blueprint(sr, 12f);
            var chips = new[] { ("Yol", draft.PlacedRoads, draft.RoadLimit), ("Kule", draft.TowerCount, g.MaxTowers), ("Tuzak", draft.TrapCount, g.MaxTraps), ("Kışla", draft.CountBuildings(BuildingType.Barracks), g.MaxCountOf(BuildingType.Barracks)) };
            bool pay = cost.Wood + cost.Stone + cost.Gold + cost.Iron > 0;
            float cwid = Mathf.Min(150f, (sr.width - (pay ? 250f : 16f)) / chips.Length), x = sr.x + 10f;
            GUI.Label(new Rect(x, sr.y, 120f, sr.height), Fit("<b><color=#8fe4ff>KÖY PLANI</color></b>", 13, 98f, GUI.skin.label)); x += 104f;
            cwid = Mathf.Min(cwid, (sr.xMax - x - (pay ? 230f : 8f)) / chips.Length);
            foreach (var (name, have, max) in chips)
            {
                bool full = max > 0 && have >= max;
                GUI.Label(new Rect(x, sr.y + 1f, cwid - 6f, 20f), "<size=12>" + name + " <b><color=" + (full ? "#ffb060" : "#e8f4d8") + ">" + have + "/" + max + "</color></b></size>", UiTheme.Center);
                var bb = new Rect(x + 8f, sr.yMax - 8f, cwid - 22f, 4f);
                GUI.DrawTexture(bb, UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, 0.45f), 0f, 2f);
                float f = max > 0 ? Mathf.Clamp01(have / (float)max) : 0f;
                if (f > 0f) GUI.DrawTexture(new Rect(bb.x, bb.y, bb.width * f, bb.height), UiTheme.White, ScaleMode.StretchToFill, true, 0f, full ? new Color(1f, 0.6f, 0.2f) : new Color(0.45f, 0.85f, 0.4f), 0f, 2f);
                x += cwid;
            }
            if (pay) GUI.Label(new Rect(x + 4f, sr.y, sr.xMax - x - 10f, sr.height), "<size=12>Ödenecek: <b><color=#ffd560>" + cost + "</color></b></size>", UiTheme.Center);
        }

        private void DrawLayoutMode(float w, float h)
        {
            var dark = new GUIStyle(UiTheme.Skin.label) { normal = { textColor = new Color(0.88f, 0.96f, 1f) }, alignment = TextAnchor.UpperCenter, fontSize = 13 };

            // üst bilgi şeridi
            var cost = draft.NewCost();
            if (Time.frameCount - layoutDrawFrame > 2) invTabTime = planOpen = Time.unscaledTime; // Köy Düzeni yeni açıldı: kartlar sırayla gelsin
            layoutDrawFrame = Time.frameCount;
            float since = Time.unscaledTime - planOpen, slide = 1f - EaseOutBack(Mathf.Clamp01(since / 0.4f));
            PlanSweep(w, h, since);
            var sr = new Rect(Mathf.Max(8f, w * 0.5f - 420f), 104f - slide * 70f, Mathf.Min(w - 16f, 840f), 30f);
            DrawLayoutChips(sr, cost); uiRects.Add(sr);
            bool ok = draftOk; // Rebuild'de (düzen değişince) hesaplanır
            var vr = new Rect(sr.x, sr.yMax + 4f, sr.width, 26f);
            bool showToast = Time.time < toastUntil;
            GUI.Label(vr, "<size=12>" + (showToast ? toast : (ok ? "Düzen geçerli — Onayla ile köye aktar" : draftError)) + "</size>", ok && !showToast ? UiTheme.Pill : UiTheme.PillBad); uiRects.Add(vr);

            // alt panel: sekmeler + kartlar + düğmeler
            invPanelGui = new Rect(0f, h - InvPanelH, w, InvPanelH);
            uiRects.Add(invPanelGui);
            var planM = GUI.matrix; if (slide > 0.001f) GUI.matrix = planM * Matrix4x4.Translate(new Vector3(0f, slide * InvPanelH, 0f)); // panel alttan kayarak gelir
            Blueprint(new Rect(-6f, invPanelGui.y, w + 12f, InvPanelH + 12f), 14f);
            float tx = 10f;
            for (int i = 0; i < InvTabs.Length; i++)
            {
                string label = InvTabs[i] + (i == 0 ? " " + draft.Inventory.Count : "");
                float tw = i == 0 ? 136f : 100f;
                if (PlanTab(new Rect(tx, h - InvPanelH + 6f, tw, 30f), label, invTab == i, i)) { if (invTab != i) invTabTime = Time.unscaledTime; invTab = i; invScroll = 0f; }
                tx += tw + 4f;
            }
            if (PressBtn(new Rect(tx + 8f, h - InvPanelH + 6f, 170f, 30f), "<size=13>Tümünü envantere al</size>", UiTheme.BtnRed))
            {
                int n = draft.PickUpAll();
                invTab = 0; invScroll = 0f; entranceMode = false; dirty = true;
                Toast(n > 0 ? n + " öğe envantere alındı" + (draft.Cells.Count > 0 ? " (geliştirilen yollar yerinde kaldı)" : "") : "Alınacak bir şey yok");
            }
            // eksik: envanterde yerleştirilmemiş öğe varsa Envanter sekmesini ok ile göster
            if (draft.Inventory.Count > 0)
                UiArrow(new Vector2(10f + 68f, h - InvPanelH - 2f), "Yerleştir");
            float btnW = 120f, bx = w - btnW - 10f;
            if (ok) { float pg = 0.35f + 0.3f * Mathf.Sin(Time.unscaledTime * 4f); RD(new Rect(bx - 4f, h - InvPanelH + 4f, btnW + 8f, 54f), new Color(0.5f, 1f, 0.6f, pg), 2.5f, 12f); } // düzen geçerli: düğme nefes alır
            if (GUI.Button(new Rect(bx, h - InvPanelH + 8f, btnW, 46f), "ONAYLA", UiTheme.BtnGreen)) { GUI.matrix = planM; ConfirmLayout(); return; }
            if (GUI.Button(new Rect(bx, h - InvPanelH + 60f, btnW, 40f), "İptal", UiTheme.BtnRed)) { GUI.matrix = planM; ExitLayout(); Toast("Değişiklikler atıldı"); return; }
            if (GUI.Button(new Rect(bx, h - InvPanelH + 106f, btnW, 40f), entranceMode ? "Giriş: AÇIK" : "Giriş", entranceMode ? UiTheme.BtnOn : GUI.skin.button)) entranceMode = !entranceMode;

            // kart alanı
            var area = new Rect(10f, h - InvPanelH + 42f, bx - 20f, InvPanelH - 50f);
            float cw = 112f, ch = area.height - 4f;
            var groups = InventoryGroups();
            var shopTowers = new List<TowerType>(); // kaldırılmış eski kule türleri (Sv 999) listelenmez
            for (int ti = 0; ti < BattleSim.TowerTypeCount; ti++) if (ContentCatalog.Tower((TowerType)ti).UnlockLevel <= ProgressionRules.MaxLevel) shopTowers.Add((TowerType)ti);
            int count = invTab == 0 ? groups.Count : (invTab == 1 ? ShopBuildingOrder.Length : invTab == 2 ? shopTowers.Count : TrapCatalog.Count);
            float content = count * (cw + 6f);
            float maxScroll = Mathf.Max(0f, content - area.width);
            invScroll = Mathf.Clamp(invScroll, 0f, maxScroll);
            var inner = area;
            palCards.Clear();
            GUI.BeginGroup(inner);
            if (invTab == 0 && groups.Count == 0)
                GUI.Label(new Rect(0, 30, inner.width, 40), "<color=#d8c9a8>Envanter boş. Köydeki bir yapıyı sürükleyip buraya bırakabilir, Bina/Kule/Tuzak sekmelerinden yeni yapı alabilirsin.</color>");
            for (int i = 0; i < count; i++)
            {
                var cr = new Rect(i * (cw + 6f) - invScroll, 0f, cw, ch);
                if (cr.xMax < 0f || cr.x > inner.width) continue;
                string title, sub; Color col; bool enabled = true;
                DraftKind kind = DraftKind.Building; int type = 0;
                DraftItem invItem = null;
                if (invTab == 0)
                {
                    var gr = groups[i]; invItem = gr.First;
                    title = LayoutDraft.NameOf(gr.First) + (gr.Count > 1 ? "  x" + gr.Count : "");
                    sub = gr.First.Kind == DraftKind.Road ? "Yol hakkı" : (gr.First.HasOrigin ? "Sv " + draft.LevelOf(gr.First) : "Yeni: " + draft.CostOf(gr.First));
                    if (gr.First.Kind == DraftKind.Tower) // kule ↔ duvar çevir (approved #119)
                    {
                        var cvb = new Rect(i * (cw + 6f) - invScroll + cw - 50f, 2f, 48f, 20f);
                        if (GUI.Button(cvb, "<size=10>Çevir</size>"))
                        {
                            if (draft.TryConvert(gr.First, out var ce)) { Toast((gr.First.Tower == TowerType.Wall ? "Duvar" : "Kule") + " (Sv " + draft.LevelOf(gr.First) + ")"); dirty = true; } else Notice(ce);
                        }
                    }
                    col = ItemColor(gr.First);
                }
                else if (invTab == 1)
                {
                    var bt = ShopBuildingOrder[i]; var d = ContentCatalog.Building(bt);
                    kind = DraftKind.Building; type = (int)bt;
                    int have = draft.CountBuildings(bt), lim = g.MaxCountOf(bt);
                    bool locked = g.Level < d.UnlockLevel;
                    title = d.Name;
                    sub = locked ? "Sv " + ProgressionRules.At(d.UnlockLevel) + " inşa edilir" : have >= lim ? have + "/" + lim + " dolu" + g.LimitHint(bt) : have + "/" + lim + "\n" + g.BuildDiscount(GameRules.BuildCost(GameRules.BuildCostOf(bt), g.Config, g.Level));
                    enabled = !locked && have < lim;
                    col = BuildingColor(bt);
                }
                else if (invTab == 2)
                {
                    var tt = shopTowers[i]; var d = ContentCatalog.Tower(tt);
                    kind = DraftKind.Tower; type = (int)tt;
                    bool locked = g.Level < d.UnlockLevel;
                    title = d.Name;
                    sub = locked ? "Sv " + ProgressionRules.At(d.UnlockLevel) + " inşa edilir" : draft.TowerCount >= g.MaxTowers ? "Kule " + draft.TowerCount + "/" + g.MaxTowers + " dolu — " + g.SlotResearchHint(GameCore.Progression.ResearchStat.TowerSlot)
                        : "Kule " + draft.TowerCount + "/" + g.MaxTowers + "\n" + g.BuildDiscount(GameRules.BuildCost(d.BuildCost, g.Config, g.Level)) + (tt == TowerType.Wall ? "\nyolun üstüne" : "");
                    enabled = !locked && draft.TowerCount < g.MaxTowers;
                    col = TowerColor(tt);
                }
                else
                {
                    var tp = (TrapType)(i + 1); var d = TrapCatalog.Get(tp);
                    kind = DraftKind.Trap; type = (int)tp;
                    bool locked = g.Level < d.UnlockLevel;
                    title = d.Name;
                    sub = d.Desc + "\n" + (locked ? "Sv " + ProgressionRules.At(d.UnlockLevel) + " açılır" : draft.TrapCount >= g.MaxTraps ? "Tuzak " + draft.TrapCount + "/" + g.MaxTraps + " dolu — " + g.SlotResearchHint(GameCore.Progression.ResearchStat.TrapSlot)
                        : "Tuzak " + draft.TrapCount + "/" + g.MaxTraps + "  " + GameRules.BuildCost(d.Cost, g.Config, g.Level));
                    enabled = !locked && draft.TrapCount < g.MaxTraps;
                    col = TrapColor(tp);
                }
                // kart sırayla aşağıdan kayarak belirir; gölge, türün renginde üst şerit, kilitliyse kilit rozeti (12.12.2026)
                float ap = Mathf.Clamp01((Time.unscaledTime - invTabTime - Mathf.Max(0f, cr.x / (cw + 6f)) * 0.04f) / 0.25f), ea = 1f - (1f - ap) * (1f - ap);
                cr.y += (1f - ea) * 40f;
                GUI.color = new Color(0f, 0f, 0f, 0.35f * ap);
                GUI.DrawTexture(new Rect(cr.x + 3f, cr.y + 4f, cr.width, cr.height), UiTheme.White, ScaleMode.StretchToFill, true, 0f, GUI.color, 0f, 10f);
                GUI.color = enabled ? new Color(1f, 1f, 1f, ap) : new Color(1f, 1f, 1f, 0.5f * ap);
                RD(cr, new Color(0.07f, 0.2f, 0.36f, 0.97f * GUI.color.a), 0f, 10f);
                RD(cr, enabled ? new Color(0.45f, 0.85f, 1f, (0.65f + 0.25f * Mathf.Sin(Time.unscaledTime * 2.4f + i)) * GUI.color.a) : new Color(0.35f, 0.45f, 0.55f, GUI.color.a), 1.6f, 10f);
                foreach (var k2 in PlanCorners) RD(new Rect(cr.x + 5f + k2.x * (cw - 18f), cr.y + 11f + k2.y * (ch - 24f), 8f, 8f), new Color(0.55f, 0.9f, 1f, 0.35f * GUI.color.a), 1.2f, 1f); // teknik çizim köşeleri
                GUI.DrawTexture(new Rect(cr.x + 4f, cr.y + 3f, cr.width - 8f, 5f), UiTheme.White, ScaleMode.StretchToFill, true, 0f, new Color(col.r, col.g, col.b, (enabled ? 0.95f : 0.4f) * ap), 0f, 2.5f);
                GUI.color = new Color(1f, 1f, 1f, ap);
                if (!enabled && invTab != 0)
                {
                    var lb = new Rect(cr.xMax - 24f, cr.y + 8f, 20f, 20f);
                    GUI.DrawTexture(lb, UiTheme.Circle, ScaleMode.StretchToFill, true, 0f, new Color(0.35f, 0.25f, 0.18f, 0.9f * ap), 0f, 0f);
                    GUI.Label(lb, "<size=11><b>×</b></size>", UiTheme.Center);
                }
                // 3B önizleme (hazır değilse renkli daire)
                Texture prev = null;
                if (invTab == 0 && invItem != null)
                {
                    int lv = invItem.HasOrigin ? draft.LevelOf(invItem) : 1;
                    if (invItem.Kind == DraftKind.Building) prev = PreviewIcons.Building(invItem.Building, lv);
                    else if (invItem.Kind == DraftKind.Tower) prev = PreviewIcons.Tower(invItem.Tower, TowerElement.None, lv);
                    else if (invItem.Kind == DraftKind.Trap) prev = PreviewIcons.Trap(invItem.Trap);
                }
                else if (invTab == 1) prev = PreviewIcons.Building((BuildingType)type, 1);
                else if (invTab == 2) prev = PreviewIcons.Tower((TowerType)type, TowerElement.None, 1);
                else if (invTab == 3) prev = PreviewIcons.Trap((TrapType)type);
                if (prev != null)
                {
                    GUI.color = enabled ? new Color(1f, 1f, 1f, ap) : new Color(1f, 1f, 1f, 0.55f * ap);
                    float bob = enabled ? Mathf.Sin(Time.unscaledTime * 2.4f + i * 0.9f) * 1.5f : 0f;
                    GUI.DrawTexture(new Rect(cr.x + cw * 0.5f - 22f, cr.y + 4f + bob, 44f, 44f), prev, ScaleMode.ScaleToFit, true);
                    GUI.color = new Color(1f, 1f, 1f, ap);
                }
                else UiTheme.Dot(new Rect(cr.x + cw * 0.5f - 18f, cr.y + 6f, 36f, 36f), col);
                GUI.Label(new Rect(cr.x + 4f, cr.y + 42f, cw - 8f, 22f), "<size=" + (Lang.Show(title).Length > 12 ? 11 : 13) + "><b>" + title + "</b></size>", dark);
                // kilitli kartta kısa neden ("1/1 dolu, Akademi Sv8"); uzun açıklama karta dokununca çıkar. Taşan yazıyı GUI.Fitted küçültür
                string face = sub; int dash = sub.IndexOf(" — ", System.StringComparison.Ordinal);
                if (!enabled && dash > 0) { var need = System.Text.RegularExpressions.Regex.Match(sub, "Akademi Sv\\d+"); face = sub.Substring(0, dash) + (need.Success ? "\n" + need.Value : ""); }
                GUI.Label(new Rect(cr.x + 4f, cr.y + 62f, cw - 8f, ch - 62f), "<size=13>" + face + "</size>", dark);
                palCards[i] = (kind, type, invItem, enabled, sub.Replace("\n", " "));
                GUI.color = Color.white;
            }
            HandlePaletteDrag(new Rect(0f, 0f, inner.width, inner.height), cw, maxScroll > 0f);
            GUI.EndGroup();
            GUI.matrix = planM;

            // sürüklenen öğe etiketi (parmağın yanında)
            if (dragItem != null)
            {
                var mp = Event.current.mousePosition;
                GUI.Label(new Rect(mp.x + 18f, mp.y - 30f, 220f, 26f), "<size=12>" + LayoutDraft.NameOf(dragItem) + "</size>", UiTheme.Pill);
            }
            if (entranceMode)
            {
                var r = new Rect(w * 0.5f - 230f, h - InvPanelH - 40f, 460f, 32f);
                GUI.Label(r, "<size=12>Alt kenardaki yola dokun: giriş aç / kapat</size>", UiTheme.Pill); uiRects.Add(r);
            }
        }
            /// <summary>Palet dokunuşu: yana sürükle = kaydır, yukarı sürükle = kartı köye taşı, dokun = bilgi / neden açılmadığı.</summary>
        private void HandlePaletteDrag(Rect r, float cw, bool canScroll)
        {
            var ev = Event.current;
            if (ev.type == EventType.MouseDown && r.Contains(ev.mousePosition) && dragItem == null)
            {
                int idx = Mathf.FloorToInt((ev.mousePosition.x + invScroll) / (cw + 6f));
                bool onCard = palCards.ContainsKey(idx) && (ev.mousePosition.x + invScroll) - idx * (cw + 6f) <= cw;
                palPress = onCard ? idx : -1; palStart = ev.mousePosition; palArmed = true; palScrolling = false;
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && palArmed)
            {
                var d = ev.mousePosition - palStart;
                // kart alma önce gelir (30.11.2026: çapraz sürükleme kaydırma sayılıyor, yol kartı takılı kalıp yerleşmiyordu):
                // yukarı doğru (yataydan ~27° dik), panelin üstüne çıkınca ya da kaydıracak yer yokken her sürükleme kartı alır;
                // yalnızca neredeyse yatay sürükleme (ve kaydırılacak kart varsa) paleti kaydırır
                bool leftPanel = ev.mousePosition.y < r.y - 4f;
                if (palPress >= 0 && (leftPanel || (!palScrolling && ((d.y < -12f && -d.y * 2f >= Mathf.Abs(d.x)) || (!canScroll && d.sqrMagnitude > 144f)))))
                { palArmed = false; palScrolling = false; StartPaletteItem(palPress); ev.Use(); return; }
                if (!palScrolling && canScroll && Mathf.Abs(d.x) > 12f && Mathf.Abs(d.x) > Mathf.Abs(d.y) * 2f) palScrolling = true;
                if (palScrolling) invScroll -= ev.delta.x;
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && palArmed)
            {
                palArmed = false;
                if (!palScrolling && palPress >= 0 && palCards.TryGetValue(palPress, out var c))
                    Toast(c.enabled ? "Kartı yukarı, köye sürükle" : c.reason);
                ev.Use();
            }
        }

        private void StartPaletteItem(int i)
        {
            if (!palCards.TryGetValue(i, out var c)) return;
            if (invTab == 0) { dragItem = c.item; dragFromCell = false; return; }
            if (!c.enabled) { Toast(c.reason); return; }
            var it = draft.AddNew(c.kind, c.type, out string err);
            if (it == null) Toast(err);
            else { dragItem = it; dragFromCell = false; }
        }
    }
}
