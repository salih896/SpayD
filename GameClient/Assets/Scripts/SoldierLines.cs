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
            new[] { "Kılıcım uzun, sabrım kısa!", "Kalkan mı? İki elim de dolu!", "Önce saldırırım, sonra düşünürüm." },           // Uzun Kılıç
            new[] { "Hedefi vurdum! ...Hangisiydi?", "Okum bitti, sabrım da.", "Rüzgâr benden yana, kafiye benden yana." },      // Okçu
            new[] { "Ateş topu mu? Sıcak servis!", "Şapkam büyü, sakalım bilgelik.", "Abrakadabra... yanlış büyü, pardon." },    // Büyücü
            new[] { "Altın kokusu alıyorum!", "Hihihi, depolar benim!", "Ben küçüğüm ama çuvalım büyük." },                      // Goblin
            new[] { "Atım hızlı, ben daha hızlı!", "Dörtnala! Nereye? Bilmiyorum!", "At olmasa yürürdüm, ayıp olurdu." },          // Atlı Kılıçlı
            new[] { "Mızrağım kalkanımdan uzun, şükür.", "Dürt, dürt, kazan!", "Sıraya gir, mızrak sırası!" },                  // Mızraklı
            new[] { "Pırıl pırıl saldırı geliyor!", "Kanatlarım küçük, gönlüm büyük.", "Bir dilek tut... yok, ben vuruyorum." },  // Peri
            new[] { "BEN... ACIKTIM!", "Kapıyı açmayın, ben açarım.", "Küçük kule, büyük tekme." },                             // Dev
            new[] { "Gıcırt... taş geliyor!", "Ben bir sanat eseriyim. Fırlatan cinsten.", "Yük benden, yıkım senden." },       // Mancınık
            new[] { "Ejderim acıktı, köyünüz kebap!", "Yukarıdan selamlar, aşağıdan alevler!", "Park yeri yok, iniyorum!" },     // Ejderha Binicisi
            new[] { "Arkama saklanın, yer var.", "Ok mu? Gıdıklıyor.", "Kalkanım parlak, yüzüm daha parlak." },                 // Kalkanlı
            new[] { "Beni görmedin. Hiç görmedin.", "Sessizce... HAPŞU! Pardon.", "Kule mi? Benim kahvaltım." },                  // Suikastçı
            new[] { "Yaralanan var mı? Sırada bekleyin.", "Tüylerim ruhumu taşır, kolyem dişini.", "İyileştir, gülümse, tekrar et." }, // Şifacı
            new[] { "Kurulum... kurulum... ATEŞ!", "Yavaş atarım ama iz bırakırım.", "Arbalet doldurmak meditasyondur." },        // Arbaletli
            new[] { "Fitili kim yaktı? ...Ben mi?", "Büyük patlama, küçük adam!", "Kaçın! Sevgiyle patlıyorum!" },             // Bombacı
            new[] { "Tak tak! Kim o? KOÇBAŞI!", "Duvar mı? Biraz bekle.", "Yavaşım ama kapı tanımam." },                       // Koçbaşı
        };

        private static readonly System.Random rng = new System.Random();

        public static string Random(int type) => type >= 0 && type < Lines.Length ? Lines[type][rng.Next(Lines[type].Length)] : "...";
    }
}
