using GameCore.Combat;

namespace GameCore.Game
{
    public enum DayEvent { None, DoubleLoot, ElementFestival, BossDay, TrainDay, BuilderDay }

    /// <summary>
    /// Günün etkinliği, haftası ve sezonu (approved #172). Yalnızca gün numarasından (UTC) hesaplanır: istemci ve sunucu aynı günü görür.
    /// Değerler GEÇİCİ.
    /// </summary>
    public static class Calendar
    {
        public const int SeasonDays = 30;

        /// <summary>0 = Pazartesi ... 6 = Pazar (1 Ocak 1970 perşembe).</summary>
        public static int DayOfWeek(int day) => (day + 3) % 7;
        public static int Week(int day) => (day + 3) / 7;
        public static int Season(int day) => day / SeasonDays;
        public static int SeasonDaysLeft(int day) => SeasonDays - day % SeasonDays;

        public const int TrainDayPct = 50, BuilderDayPct = 75;

        /// <summary>Hafta sonu 2 kat yağma; salı boss günü, cuma ustalar günü; çarşamba-perşembe sırayla element festivali ve kışla günü (approved #172, #177).</summary>
        public static DayEvent EventOf(int day)
        {
            int d = DayOfWeek(day);
            if (d >= 5) return DayEvent.DoubleLoot;
            if (d == 1) return DayEvent.BossDay;
            if (d == 4) return DayEvent.BuilderDay;
            return d == 0 ? DayEvent.None : Week(day) % 2 == 0 ? DayEvent.ElementFestival : DayEvent.TrainDay;
        }

        /// <summary>Saldırıda savaş ortası sürpriz: %10 köylü isyanı (kuleler susar), %10 takviye (kuleler hırslanır); yoksa null.</summary>
        public static BattleTwist Surprise(int seed)
        {
            int k = new DeterministicRng(seed ^ 0x5A17).Next(10);
            return k == 0 ? new BattleTwist { SilenceFrom = 300, SilenceTo = 360 } : k == 1 ? new BattleTwist { RageFrom = 300, RageTo = 400 } : null;
        }

        // ---------- Kupa ligi ve sezon ----------
        public static readonly string[] LeagueNames = { "Bronz", "Gümüş", "Altın Lig", "Platin", "Elmas Lig", "Efsane" };
        public static readonly int[] LeagueTrophies = { 0, 200, 500, 900, 1400, 2000 };
        public static readonly int[] LeagueDiamonds = { 5, 10, 20, 35, 50, 80 };
        public static int League(int trophies)
        {
            int l = 0;
            while (l + 1 < LeagueTrophies.Length && trophies >= LeagueTrophies[l + 1]) l++;
            return l;
        }
    }
}
