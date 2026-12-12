namespace GameCore.Combat
{
    /// <summary>Savaşa dışarıdan gelen etki (gün havası, savaş ortası sürpriz). Atanmazsa savaş eskisi gibi.</summary>
    public sealed class BattleTwist
    {
        public TowerElement Element;                 // bu elementteki kuleler ElementPct hasar verir
        public int ElementPct = 100, RangePct = 100; // RangePct: tüm kulelerin menzili
        public int SilenceFrom, SilenceTo;           // köylü isyanı: kuleler bu adımlarda ateş etmez
        public int RageFrom, RageTo;                 // takviye: kuleler bu adımlarda RagePct hasar verir
        public const int RagePct = 130;
    }
}
