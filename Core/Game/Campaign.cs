using System.Collections.Generic;
using GameCore.Combat;
using GameCore.Economy;

namespace GameCore.Game
{
    /// <summary>Sefer (eğitim) bölümü: sabit ordu + ders metni + hedef köy; ilk zaferde ödül.</summary>
    public sealed class CampaignLevel
    {
        public string Name, Lesson;
        public int EnemyLevel, Difficulty, SoldierLevel, Xp;
        public Dictionary<SoldierType, int> Army;
        public ResourceCost Reward;
    }

    /// <summary>
    /// Sefer: oyunu öğreten 10 bölümlük eğitim saldırısı (kullanıcı kararı 29.11.2026, approved #105). Her bölüm bir şey öğretir;
    /// ordu bölümden gelir (oyuncunun ordusu harcanmaz), bir önceki bölüm kazanılınca sıradaki açılır, ilk zaferde ödül. Değerler GEÇİCİ.
    /// </summary>
    public static class Campaign
    {
        public const int Count = 10;

        private static Dictionary<SoldierType, int> A(params (SoldierType t, int n)[] xs)
        {
            var d = new Dictionary<SoldierType, int>();
            foreach (var x in xs) d[x.t] = x.n;
            return d;
        }

        private static CampaignLevel L(int i, string name, string lesson, Dictionary<SoldierType, int> army) => new CampaignLevel
        {
            Name = name, Lesson = lesson, Army = army, EnemyLevel = i + 1, Difficulty = i < 5 ? 0 : 1,
            SoldierLevel = System.Math.Min(5, 1 + i / 2), Xp = 60 * (i + 1), Reward = new ResourceCost(150 * (i + 1), 100 * (i + 1), 60 * (i + 1), i >= 5 ? 30 * (i + 1) : 0)
        };

        public static readonly CampaignLevel[] Levels =
        {
            L(0, "İlk Adım", "Kırmızı alana dokunarak (basılı tutarak) asker gönder. Yapıların %75'ini yıkarsan zafer; %100 yıkarsan 3 yıldız.", A((SoldierType.Swordsman, 18))),
            L(1, "Okçu Desteği", "Okçular uzaktan vurur ama canları azdır. Önce kılıçlıları gönder, kuleler onlara ateş ederken okçuları arkadan sal.", A((SoldierType.Swordsman, 6), (SoldierType.Archer, 8))),
            L(2, "Yağmacı Goblinler", "Goblinler çok hızlıdır, önce kaynak depolarına koşar ve tuzaklardan etkilenmez. Yağma için ideal!", A((SoldierType.Goblin, 20), (SoldierType.Swordsman, 9))),
            L(3, "Duvarları Aş", "Duvarlar yer askerlerini üstüne çeker. Mızraklılar dayanıklıdır; duvarı onlar oyalasın, okçular arkadan kuleleri vursun.", A((SoldierType.Spearman, 9), (SoldierType.Archer, 12))),
            L(4, "Dev Kalkan", "Dev çok canlıdır ve kuleler ona odaklanır. Devi öne at, okçuları onun arkasından gönder.", A((SoldierType.Giant, 3), (SoldierType.Archer, 12))),
            L(5, "Atlı Akın", "Atlı Kılıçlılar hızlıdır ve önce kulelere saldırır. Kuleleri hızla düşürüp kalan askerlere yol aç.", A((SoldierType.Cavalry, 5), (SoldierType.Archer, 6))),
            L(6, "Büyü ve Kanat", "Periler uçar: duvarları ve tuzakları umursamaz. Büyücüler alan hasarı verir; toplu yapılara gönder.", A((SoldierType.Mage, 7), (SoldierType.Fairy, 10), (SoldierType.Swordsman, 10))),
            L(7, "Gizli Tuzaklar", "Keşifte tuzaklar görünmez! Suikastçılar tuzağa basınca onu bozar. Önce suikastçıları gönder, sonra kalkanlıları ve okçuları.", A((SoldierType.Assassin, 5), (SoldierType.Shieldbearer, 6), (SoldierType.Archer, 10))),
            L(8, "Kuşatma", "Mancınık uzaktan yapıları döver. Kalkanlılar önde hasarı alsın, şifacılar onları iyileştirsin.", A((SoldierType.Catapult, 2), (SoldierType.Shieldbearer, 4), (SoldierType.Healer, 2), (SoldierType.Archer, 6))),
            L(9, "Büyük Savaş", "Son sınav: her şeyi birleştir. Devler önde, atlılar kulelere, ejderhalar gökten, okçu ve büyücüler arkadan!", A((SoldierType.Giant, 3), (SoldierType.Cavalry, 6), (SoldierType.Archer, 10), (SoldierType.Mage, 4), (SoldierType.DragonRider, 3))),
        };

        /// <summary>Bölümün hedef köyü (her seferinde aynı: sabit tohum).</summary>
        public static TargetInfo Target(int i)
        {
            var lv = Levels[i];
            var t = TargetGenerator.Generate(lv.EnemyLevel, lv.Difficulty, 5000 + i * 97);
            t.Name = (i + 1) + ". " + lv.Name;
            return t;
        }
    }
}
