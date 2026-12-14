using GameCore.Progression;
using GameCore.Combat;

namespace GameCore.Game
{
    /// <summary>Rehberin oyuncuyu yönlendirdiği yer (istemci oku buraya çizer).</summary>
    public enum TutorialTarget { None, Layout, Attack, Quests }

    /// <summary>
    /// Yeni oyuncu rehberi (approved #4-5, #140): sıralı adımlar oyun durumundan anlaşılır; geçilen adım geri dönmez
    /// (asker harcanınca "asker eğit" yeniden çıkmaz). Ödül vermez. Eski kayıtlarda rehber bitmiş sayılır.
    /// </summary>
    public static class Tutorial
    {
        public const int Depot = 0, Tower = 1, Campaign1 = 2, Barracks = 3, Train = 4, PlayerAttack = 5, Done = 6;

        public static bool Active(GameState g) => g.TutorialStep < Done;

        /// <summary>Tamamlanan adımları geçer; adım değiştiyse true.</summary>
        public static bool Advance(GameState g)
        {
            int before = g.TutorialStep;
            while (g.TutorialStep < Done && Completed(g, g.TutorialStep)) g.TutorialStep++;
            return g.TutorialStep != before;
        }

        public static void Skip(GameState g) { g.TutorialStep = Done; }

        private static bool Completed(GameState g, int step)
        {
            switch (step)
            {
                case Depot: return g.CountBuildings(BuildingType.LumberDepot) > 0;
                case Tower: return g.Towers.Count > 0;
                case Campaign1: return g.CampaignStars[0] > 0;
                case Barracks: return g.CountBuildings(BuildingType.Barracks) > 0;
                case Train: return g.ReadySoldiers > 0 || g.Queue.Items.Count > 0;
                case PlayerAttack: return g.BattlesFought > 0;
                default: return true;
            }
        }

        /// <summary>Kışla seviyesi gelmeden kışla adımı bekleme metni gösterir.</summary>
        private static bool Waiting(GameState g) => g.TutorialStep == Barracks && g.Level < ContentCatalog.Building(BuildingType.Barracks).UnlockLevel;

        public static string Text(GameState g)
        {
            switch (g.TutorialStep)
            {
                case Depot: return "İlk iş: Kereste Deposu kur. KÖY DÜZENİ'ne bas, Bina sekmesinden depoyu yola bağlı bir yere sürükle, sonra ONAYLA.";
                case Tower: return "Köyünü koru: KÖY DÜZENİ'nde Kule sekmesinden bir kuleyi yola bitişik yerleştir. Envanterde yol varsa onu da yola ekle, sonra ONAYLA.";
                case Campaign1: return "Saldırmayı öğren: SALDIR'a bas, SEFER sekmesinde ilk bölümü kazan. Ordu bölümden gelir, kendi askerlerin harcanmaz.";
                case Barracks:
                    return Waiting(g)
                        ? "Kışla Sv " + ProgressionRules.At(ContentCatalog.Building(BuildingType.Barracks).UnlockLevel) + " açılır. Yapılarını geliştir, görevleri tamamla ve Sefer bölümlerini kazan: hepsi XP verir."
                        : "Kışla kur: KÖY DÜZENİ'nde Bina sekmesinden Kışlayı yerleştir ve ONAYLA.";
                case Train: return "Asker eğit: köyde kışlaya dokun ve Uzun Kılıç eğit.";
                case PlayerAttack: return "İlk gerçek saldırın: SALDIR'a bas, OYUNCULAR sekmesinden bir rakip seç. Kazanınca yağma ve kupa alırsın.";
                default: return "";
            }
        }

        public static TutorialTarget Target(GameState g)
        {
            switch (g.TutorialStep)
            {
                case Depot: case Tower: return TutorialTarget.Layout;
                case Barracks: return Waiting(g) ? TutorialTarget.Quests : TutorialTarget.Layout;
                case Campaign1: case PlayerAttack: return TutorialTarget.Attack;
                default: return TutorialTarget.None;
            }
        }
    }
}
