using System;
using System.Collections.Generic;
using GameCore.Grid;
using GameCore.Village;

namespace GameCore.Combat
{
    public sealed class TowerSpec
    {
        public TowerType Type; public int Level = 1; public int PermanentDamagePct;
        public TowerElement Element;
        /// <summary>Bilim geliştirmesi (Ok / Zehir / Balista); Element (Ateş / Buz / Büyü / Şimşek) ile birlikte uygulanabilir (approved #111).</summary>
        public TowerElement Science;
        /// <summary>Savunma elementi (Ateş/Buz/Zehir): bu elementle saldıran askerlerden az hasar alır (direnç) / döngüye göre.</summary>
        public TowerElement DefElement;
        /// <summary>Geliştirme puanları: saldıran kule tek yükseltme (approved #107) = seviye +1 ve A (hız), B (hasar), C (menzil) birlikte +1; Duvar A = can, B = zırh (dal seçilir).</summary>
        public int BranchA, BranchB, BranchC; // C = menzil (yalnızca saldıran kule; approved #103)
        public TowerSpec(TowerType type, int level = 1, int permanentDamagePct = 0) { Type = type; Level = level; PermanentDamagePct = permanentDamagePct; }
        public TowerSpec With(int permanentDamagePct) => new TowerSpec(Type, Level, permanentDamagePct)
        {
            Element = Element, Science = Science, DefElement = DefElement, BranchA = BranchA, BranchB = BranchB, BranchC = BranchC,
            AltLevel = AltLevel, AltA = AltA, AltB = AltB, AltC = AltC, AltElement = AltElement, AltScience = AltScience, AltDef = AltDef
        };

        /// <summary>Öteki hal (kule ↔ duvar; approved #119): kendi seviyesi, yükseltme puanları ve elementleri saklanır.</summary>
        public int AltLevel = 1, AltA, AltB, AltC;
        public TowerElement AltElement, AltScience, AltDef;

        /// <summary>Kule ↔ duvar: tür değişir, iki halin seviye/puan/elementleri yer değiştirir (seviyeler ayrı kalır).</summary>
        public void Convert()
        {
            Type = Type == TowerType.Wall ? TowerType.Archer : TowerType.Wall;
            int l = Level; Level = Math.Max(1, AltLevel); AltLevel = l;
            int a = BranchA; BranchA = AltA; AltA = a;
            int b = BranchB; BranchB = AltB; AltB = b;
            int c = BranchC; BranchC = AltC; AltC = c;
            var e = Element; Element = AltElement; AltElement = e;
            var s = Science; Science = AltScience; AltScience = s;
            var d = DefElement; DefElement = AltDef; AltDef = d;
        }

        // Etkiler (GEÇİCİ, approved #107): her yükseltme saldırı hızı +%2 (en az %55 aralık), hasar +%3, menzil +%3 (en çok +%45); Duvar can +%5/puan, zırh %2/puan (en çok %60).
        public int IntervalPct => System.Math.Max(55, 100 - 2 * BranchA);
        public int DamagePct => 100 + 3 * BranchB;
        public int RangePct => System.Math.Min(145, 100 + 3 * BranchC); // yüksek seviye kule Arbaletli'ye yetişir (approved #180)
        public int WallHpPct => 100 + 4 * BranchA;                          // Duvar tek yükseltme (approved #112): her yükseltme can +%4
        public int WallArmorPct => System.Math.Min(60, 3 * BranchB / 2);   // ve zırh +%1,5 (en çok %60)
    }

    public sealed class BuildingSpec
    {
        public BuildingType Type; public int Level = 1;
        public BuildingSpec(BuildingType type, int level = 1) { Type = type; Level = level; }
    }

    /// <summary>Savaşa giren savunma: geometri (VillageLayout) + hangi hücrede hangi kule/bina/tuzak olduğu. Savaş başında değişmez kopya alınır.</summary>
    public sealed class DefenseSetup
    {
        public VillageLayout Layout;
        public Dictionary<GridPos, TowerSpec> Towers = new Dictionary<GridPos, TowerSpec>();
        public Dictionary<GridPos, BuildingSpec> Buildings = new Dictionary<GridPos, BuildingSpec>();
        public Dictionary<GridPos, TrapType> Traps = new Dictionary<GridPos, TrapType>();

        /// <summary>Boss köyü: köyün yarısı yıkılana kadar uyuyan kuleler (approved #172).</summary>
        public HashSet<GridPos> Dormant = new HashSet<GridPos>();
        /// <summary>İlk atışına kadar görünmeyen kuleler: yalnızca görsel, istemci gizler (approved #172).</summary>
        public HashSet<GridPos> Hidden = new HashSet<GridPos>();

        /// <summary>Tuzak hasarı çarpanı (%): köy sahibinin seviyesiyle artar (GameRules.TrapPowerPct; approved #135).</summary>
        public int TrapPowerPct = 100;

        public CombatMods Mods = new CombatMods(); // savunmacının araştırma bonusları

        public DefenseSetup(VillageLayout layout) { Layout = layout; }
    }
}
