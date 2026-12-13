namespace GameCore.Combat
{
    /// <summary>Savaşa dışarıdan gelen etki (savaş ortası sürpriz). Atanmazsa yok.</summary>
    public sealed class BattleTwist
    {
        public int SilenceFrom, SilenceTo;           // köylü isyanı: kuleler bu adımlarda ateş etmez
        public int RageFrom, RageTo;                 // takviye: kuleler bu adımlarda RagePct hasar verir
        public const int RagePct = 130;
    }
}
