namespace GameClient
{
    /// <summary>
    /// Kışladaki askerlerin komik sözleri (kullanıcı isteği 29.11.2026 "komik diyaloglar ekle"). Sıra SoldierType ile aynı;
    /// dokununca ya da eğitilince rastgele biri baloncukta görünür. Yalnızca görsel metin.
    /// </summary>
    public static class SoldierLines
    {
        public static readonly string[][] Lines =
        {
            new[] { "Kılıcım uzun, sabrım kısa!", "Kalkan mı? İki elim de dolu!", "Önce saldırırım, sonra düşünürüm.", "Bugün ne kesiyoruz? Ekmek de olur.", "Kılıcımı her sabah bilerim, sözlerimi de." },           // Uzun Kılıç
            new[] { "Hedefi vurdum! ...Hangisiydi?", "Okum bitti, sabrım da.", "Rüzgâr benden yana, kafiye benden yana.", "Elmayı vurdum. Kafadakini değil, neyse ki.", "Sessiz olun, rüzgârı dinliyorum." },      // Okçu
            new[] { "Ateş topu mu? Sıcak servis!", "Şapkam büyü, sakalım bilgelik.", "Abrakadabra... yanlış büyü, pardon.", "Kitabımı kaybettim, büyüyü ezberden yapacağım.", "Kaşlarım yandı ama büyü tuttu!" },    // Büyücü
            new[] { "Altın kokusu alıyorum!", "Hihihi, depolar benim!", "Ben küçüğüm ama çuvalım büyük.", "Paylaşmak mı? O ne demek?", "Cebimde ne var? Hiçbir şey. Hihi." },                      // Goblin
            new[] { "Atım hızlı, ben daha hızlı!", "Dörtnala! Nereye? Bilmiyorum!", "At olmasa yürürdüm, ayıp olurdu.", "Atım yemini yedi, ben de cesaretimi.", "Önce at gider, sonra ben, sonra toz." },          // Atlı Kılıçlı
            new[] { "Mızrağım kalkanımdan uzun, şükür.", "Dürt, dürt, kazan!", "Sıraya gir, mızrak sırası!", "Uzaktan selam, yakından mızrak.", "Mızrağımla fotoğraf mı? Biraz geri çekil." },                  // Mızraklı
            new[] { "Pırıl pırıl saldırı geliyor!", "Kanatlarım küçük, gönlüm büyük.", "Bir dilek tut... yok, ben vuruyorum.", "Işıltım tükenmez, sabrım tükenir.", "Çiçekleri ezmeyin, savaşta bile!" },  // Peri
            new[] { "BEN... ACIKTIM!", "Kapıyı açmayın, ben açarım.", "Küçük kule, büyük tekme.", "Ayakkabı numaram mı? Kule boyu.", "Sessiz yürürüm. Deprem değil, benim." },                             // Dev
            new[] { "Gıcırt... taş geliyor!", "Ben bir sanat eseriyim. Fırlatan cinsten.", "Yük benden, yıkım senden.", "Hedefi gör, taşı at, sonra özür dile.", "Tamir edin beni, yine fırlatacağım!" },       // Mancınık
            new[] { "Ejderim acıktı, köyünüz kebap!", "Yukarıdan selamlar, aşağıdan alevler!", "Park yeri yok, iniyorum!", "Ejderim tatlıdır, yalnız biraz alevli.", "Kanat aç, köy seç, ateş!" },     // Ejderha Binicisi
            new[] { "Arkama saklanın, yer var.", "Ok mu? Gıdıklıyor.", "Kalkanım parlak, yüzüm daha parlak.", "Kalkanım evim, ben de kapısıyım.", "Vur bakalım, kalkanım güler." },                 // Kalkanlı
            new[] { "Beni görmedin. Hiç görmedin.", "Sessizce... HAPŞU! Pardon.", "Kule mi? Benim kahvaltım.", "Gölgeler arkadaşımdır. Bazen borç da veririm.", "Ayak sesi mi? Benim değil." },                  // Suikastçı
            new[] { "Yaralanan var mı? Sırada bekleyin.", "Tüylerim ruhumu taşır, kolyem dişini.", "İyileştir, gülümse, tekrar et.", "Bir sargı, bir gülümseme, bir daha!", "Yarana iyi gelir, kibrine gelmez." }, // Şifacı
            new[] { "Kurulum... kurulum... ATEŞ!", "Yavaş atarım ama iz bırakırım.", "Arbalet doldurmak meditasyondur.", "Uzaktan vururum, yakından da.", "Tetik hafif, ok ağır." },        // Arbaletli
            new[] { "Fitili kim yaktı? ...Ben mi?", "Büyük patlama, küçük adam!", "Kaçın! Sevgiyle patlıyorum!", "Kibrit isteyen var mı? Yok mu? Peki.", "Kulaklarınızı tıkayın, sevgiler!" },             // Bombacı
            new[] { "Tak tak! Kim o? KOÇBAŞI!", "Duvar mı? Biraz bekle.", "Yavaşım ama kapı tanımam.", "Kapıları severim. Kırarak.", "Bir, iki, üç... BUM!" },                       // Koçbaşı
        };

        /// <summary>Savaşta sahaya inerken söylenen naralar (kullanıcı isteği 16.12.2026: "askerlere yeni diyaloglar ekle"); her tür savaşta bir kez.</summary>
        public static readonly string[][] Cries =
        {
            new[] { "Hücum!", "Kılıçlar havaya!" },
            new[] { "Oklar yağsın!", "Nişan al... bırak!" },
            new[] { "Büyü zamanı!", "Alevler, benimle gelin!" },
            new[] { "Depolar benim!", "Altına koşun!" },
            new[] { "Dörtnala ileri!", "Yol verin, atlılar geliyor!" },
            new[] { "Mızraklar öne!", "Saf tutun!" },
            new[] { "Işıl ışıl hücum!", "Kanatlar, açılın!" },
            new[] { "EZMEYE GELDİM!", "KULE NEREDE?" },
            new[] { "Taşlar hazır!", "Atış serbest!" },
            new[] { "Gökten ateş!", "Kükre, ejderim!" },
            new[] { "Kalkanlar kenetlensin!", "Arkamda kalın!" },
            new[] { "Gölgelerden...", "Sessizce, hızla." },
            new[] { "Bugün kimse düşmeyecek!", "Şifa yolda!" },
            new[] { "Kurulu, hazır, ateş!", "Uzaktan selamlar!" },
            new[] { "Fitil yandı!", "Herkes geri çekilsin!" },
            new[] { "Kapıyı kıralım!", "Tak tak, kim var?" },
        };

        private static readonly System.Random rng = new System.Random();

        public static string Cry(int type) => type >= 0 && type < Cries.Length ? Cries[type][rng.Next(Cries[type].Length)] : null;

        public static string Random(int type) => type >= 0 && type < Lines.Length ? Lines[type][rng.Next(Lines[type].Length)] : "...";
    }
}
