using System.Collections.Generic;
using GameCore.Combat;

namespace GameCore.Game
{
    /// <summary>
    /// Aşama 7: Unity (istemci) ve .NET (sunucu) aynı savaşları aynı sonuçla oynuyor mu? 30 savaşın (her seviye, üç zorluk)
    /// son durumunun özeti. İki taraftaki test aynı sabit sayıyı bekler; sayı değişirse kural değişmiştir, iki test birlikte güncellenir.
    /// </summary>
    public static class DeterminismProbe
    {
        private static readonly SoldierType[] Army = { SoldierType.Swordsman, SoldierType.Archer, SoldierType.Cavalry, SoldierType.Mage, SoldierType.Fairy, SoldierType.Giant };

        public static long Run()
        {
            unchecked
            {
                long h = 1469598103934665603L;
                void Mix(long v) { h = (h ^ v) * 1099511628211L; }
                for (int i = 0; i < 30; i++)
                {
                    var t = TargetGenerator.Generate(i + 1, i % 3, 1000 + i);
                    var stock = new Dictionary<SoldierType, int>();
                    var levels = new Dictionary<SoldierType, int>();
                    foreach (var ty in Army) { stock[ty] = 6 + i / 3; levels[ty] = 1 + i / 2; }
                    var sim = new BattleSim(t.Defense, stock, levels, 77 + i) { Twist = i % 2 == 1 ? Calendar.Twist(i * 3 + 1, 77 + i, true) : null }; // yarısı havalı/sürprizli
                    int size = t.Defense.Layout.Size;
                    for (int tick = 0; !sim.Finished && tick < BattleSim.TimeLimitTicks + 10; tick++)
                    {
                        if (tick % 7 == 0) sim.Deploy(Army[tick / 7 % Army.Length], tick * 3 % size, 1 + tick % 3, out _);
                        sim.Step();
                    }
                    Mix(sim.Tick);
                    foreach (var st in sim.Structures) Mix(st.Hp);
                    foreach (var so in sim.Soldiers) { Mix(so.Hp); Mix(so.X); Mix(so.Y); }
                    foreach (long d in sim.DamageByType) Mix(d);
                }
                return h;
            }
        }
    }
}
