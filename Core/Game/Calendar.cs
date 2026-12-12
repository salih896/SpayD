using GameCore.Combat;

namespace GameCore.Game
{
    public enum Weather { Clear, Storm, Snow, Drought, Eclipse }
    public enum DayEvent { None, DoubleLoot, ElementFestival, BossDay, TrainDay, BuilderDay }

    /// <summary>
    /// Günün havası, etkinliği, haftası ve sezonu (approved #172). Yalnızca gün numarasından (UTC) hesaplanır: istemci ve sunucu aynı günü görür.
    /// Değerler GEÇİCİ.
    /// </summary>
    public static class Calendar
    {
        public const int SeasonDays = 30;
        public const int WeatherPct = 120, EclipseRangePct = 90;

        private static int Hash(int day, int salt, int max) => new DeterministicRng(day * 7919 + salt * 104729 + 17).Next(max);

        /// <summary>0 = Pazartesi ... 6 = Pazar (1 Ocak 1970 perşembe).</summary>
        public static int DayOfWeek(int day) => (day + 3) % 7;
        public static int Week(int day) => (day + 3) / 7;
        public static int Season(int day) => day / SeasonDays;
        public static int SeasonDaysLeft(int day) => SeasonDays - day % SeasonDays;

        public static Weather WeatherOf(int day)
        {
            switch (Hash(day, 1, 7)) { case 0: return Weather.Storm; case 1: return Weather.Snow; case 2: return Weather.Drought; case 3: return Weather.Eclipse; default: return Weather.Clear; }
        }

        public static TowerElement WeatherElement(Weather w) =>
            w == Weather.Storm ? TowerElement.Lightning : w == Weather.Snow ? TowerElement.Ice : w == Weather.Drought ? TowerElement.Fire : TowerElement.None;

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

        /// <summary>Savaşa giren günlük etki: hava iki tarafta da geçerli; sürpriz (kuleler susar ya da hırslanır) yalnızca saldırıda.</summary>
        public static BattleTwist Twist(int day, int seed, bool surprise)
        {
            var w = WeatherOf(day);
            var t = new BattleTwist { Element = WeatherElement(w), ElementPct = WeatherPct, RangePct = w == Weather.Eclipse ? EclipseRangePct : 100 };
            if (surprise)
            {
                int k = new DeterministicRng(seed ^ 0x5A17).Next(10); // %10 isyan, %10 takviye
                if (k == 0) { t.SilenceFrom = 300; t.SilenceTo = 360; }
                else if (k == 1) { t.RageFrom = 300; t.RageTo = 400; }
            }
            return t;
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
