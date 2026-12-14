#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace GameClient.EditorTools
{
    /// <summary>iOS: şifreleme beyanı (yalnızca işletim sistemi şifrelemesi) ve Türkçe dil.</summary>
    public static class StorePostBuild
    {
        [PostProcessBuild]
        public static void OnPostprocessBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            string file = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(file);
            plist.root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
            plist.root.SetString("CFBundleDevelopmentRegion", "tr");
            var langs = plist.root.CreateArray("CFBundleLocalizations"); // App Store sayfasındaki dil listesi; oyundaki Lang dosyalarıyla aynı
            foreach (var l in new[] { "tr", "en", "de", "fr", "es", "ru", "uk", "ar", "ja", "zh-Hans" }) langs.AddString(l);
            plist.WriteToFile(file);
        }
    }
}
#endif
