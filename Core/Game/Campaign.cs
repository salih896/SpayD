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
        public const int Count = 15; // 1-10 eğitim, 11-15 ikinci perde: Kül Kapısı'nın ardı (approved #172)

        private static Dictionary<SoldierType, int> A(params (SoldierType t, int n)[] xs)
        {
            var d = new Dictionary<SoldierType, int>();
            foreach (var x in xs) d[x.t] = x.n;
            return d;
        }

        private static CampaignLevel L(int i, string name, string lesson, Dictionary<SoldierType, int> army) => new CampaignLevel
        {
            Name = name, Lesson = lesson, Army = army, EnemyLevel = i + 1, Difficulty = i < 5 ? 0 : 1,
            SoldierLevel = i < 10 ? System.Math.Min(5, 1 + i / 2) : i - 4, Xp = 60 * (i + 1), Reward = new ResourceCost(150 * (i + 1), 100 * (i + 1), 60 * (i + 1), i >= 5 ? 30 * (i + 1) : 0)
        };

        public static readonly CampaignLevel[] Levels =
        {
            L(0, "İlk Adım", "Kırmızı alana dokunarak (basılı tutarak) asker gönder. Yapıların %75'ini yıkarsan zafer; %100 yıkarsan 3 yıldız.", A((SoldierType.Swordsman, 20))),
            L(1, "Okçu Desteği", "Okçular uzaktan vurur ama canları azdır. Önce kılıçlıları gönder, kuleler onlara ateş ederken okçuları arkadan sal.", A((SoldierType.Swordsman, 10), (SoldierType.Archer, 13))),
            L(2, "Yağmacı Goblinler", "Goblinler çok hızlıdır, önce kaynak depolarına koşar ve tuzaklardan etkilenmez. Yağma için ideal!", A((SoldierType.Goblin, 20), (SoldierType.Swordsman, 9))),
            L(3, "Duvarları Aş", "Duvarlar yer askerlerini üstüne çeker. Mızraklılar dayanıklıdır; duvarı onlar oyalasın, okçular arkadan kuleleri vursun.", A((SoldierType.Spearman, 6), (SoldierType.Archer, 8))),
            L(4, "Dev Kalkan", "Dev çok canlıdır ve kuleler ona odaklanır. Devi öne at, okçuları onun arkasından gönder.", A((SoldierType.Giant, 3), (SoldierType.Archer, 12))),
            L(5, "Atlı Akın", "Atlı Kılıçlılar hızlıdır ve önce kulelere saldırır. Kuleleri hızla düşürüp kalan askerlere yol aç.", A((SoldierType.Cavalry, 10), (SoldierType.Archer, 13))),
            L(6, "Büyü ve Kanat", "Periler uçar: duvarları ve tuzakları umursamaz. Büyücüler alan hasarı verir; toplu yapılara gönder.", A((SoldierType.Mage, 7), (SoldierType.Fairy, 10), (SoldierType.Swordsman, 10))),
            L(7, "Gizli Tuzaklar", "Keşifte tuzaklar görünmez! Suikastçılar tuzağa basınca onu bozar. Önce suikastçıları gönder, sonra kalkanlıları ve okçuları.", A((SoldierType.Assassin, 8), (SoldierType.Shieldbearer, 10), (SoldierType.Archer, 16))),
            L(8, "Kuşatma", "Mancınık uzaktan yapıları döver. Kalkanlılar önde hasarı alsın, şifacılar onları iyileştirsin.", A((SoldierType.Catapult, 5), (SoldierType.Shieldbearer, 9), (SoldierType.Healer, 4), (SoldierType.Archer, 14))),
            L(9, "Büyük Savaş", "Son sınav: her şeyi birleştir. Devler önde, atlılar kulelere, ejderhalar gökten, okçu ve büyücüler arkadan!", A((SoldierType.Giant, 3), (SoldierType.Cavalry, 6), (SoldierType.Archer, 10), (SoldierType.Mage, 4), (SoldierType.DragonRider, 3))),
            L(10, "Küllerin İzi", "Kül Beyi kaçarken arkasında tuzaklar bıraktı. Suikastçılar yolu açsın, ordu arkadan gelsin.", A((SoldierType.Assassin, 12), (SoldierType.Cavalry, 15), (SoldierType.Archer, 29))),
            L(11, "Donmuş Geçit", "Buz kuleleri üst üste vurdukça hasarı artar. Askerleri dağınık ve dalga dalga gönder.", A((SoldierType.Spearman, 21), (SoldierType.Crossbowman, 17), (SoldierType.Healer, 4))),
            L(12, "Koçbaşı Günü", "Koçbaşı önce duvarlara ve kulelere yürür. Onu koruyacak askerleri önden gönder.", A((SoldierType.Ram, 8), (SoldierType.Shieldbearer, 10), (SoldierType.Archer, 26))),
            L(13, "Ejderha Göğü", "Ejderhalar yoldan gitmez. Onları tek bir köşeye topla, kuleleri sırayla düşür.", A((SoldierType.DragonRider, 5), (SoldierType.Fairy, 12))),
            L(14, "Gölge Kraliçe", "Kül Beyi'nin ipini tutan el burada. Elindeki her askeri doğru anda kullan.", A((SoldierType.Giant, 5), (SoldierType.Ram, 4), (SoldierType.Cavalry, 8), (SoldierType.Crossbowman, 8), (SoldierType.Mage, 8), (SoldierType.DragonRider, 4))),
        };

        /// <summary>Bölüm başlamadan gösterilen kısa hikâye (yoksa boş).</summary>
        public static string Story(int i)
        {
            switch (i)
            {
                case 0: return "Bir gece ufuk kızıl yandı. Haberci nefes nefese geldi: \"Kül Beyi köyleri tek tek yakıyor. Sıra bizde.\"";
                case 4: return "Esir bir asker fısıldadı: \"Bey hiç uyumaz. Geceleri birinden emir alır.\"";
                case 9: return "Kül Beyi'nin kalesi karşında. Kapının üstünde senin köyünün adı yazılı.";
                case 10: return "Kale düştü, ama taht boştu. Yerde kesilmiş ipler vardı: Kül Beyi bir kuklaydı.";
                case 12: return "İplerin ucu eski bir dosta çıkıyor. Sana ilk haritayı veren habercinin mührü bu.";
                case 14: return "Haberci pelerinini çıkardı. Gölge Kraliçe gülümsedi: \"Seni buraya ben getirdim.\"";
                default: return "";
            }
        }

        /// <summary>Bölümün hedef köyü (her seferinde aynı: sabit tohum).</summary>
        public static TargetInfo Target(int i)
        {
            var lv = Levels[i];
            var t = TargetGenerator.Generate(lv.EnemyLevel, lv.Difficulty, 5000 + i * 97);
            t.Name = (i + 1) + ". " + lv.Name;
            if (i == 0 || i == 11) // ilk bölümde element efekti görünsün; 12. bölüm buz dersi (approved #172)
                foreach (var tw in t.Defense.Towers.Values) if (tw.Type == TowerType.Archer) { tw.Science = TowerElement.None; tw.Element = TowerElement.Ice; if (i == 0) break; }
            return t;
        }
    }
}
