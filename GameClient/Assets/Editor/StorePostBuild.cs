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
            if (VillageBootstrap.StoreServerUrl.Length > 0) DeclareData(Path.Combine(path, "UnityFramework", "PrivacyInfo.xcprivacy"));
        }

        /// <summary>Çevrim içi sürümün topladığı veri (App Store Connect cevaplarıyla aynı): e-posta, oyuncu kimliği, oyun içeriği. İzleme yok.</summary>
        private static void DeclareData(string file)
        {
            var p = new PlistDocument();
            if (File.Exists(file)) p.ReadFromFile(file);
            var list = p.root.CreateArray("NSPrivacyCollectedDataTypes");
            foreach (var t in new[] { "EmailAddress", "UserID", "GameplayContent" })
            {
                var d = list.AddDict();
                d.SetString("NSPrivacyCollectedDataType", "NSPrivacyCollectedDataType" + t);
                d.SetBoolean("NSPrivacyCollectedDataTypeLinked", true);
                d.SetBoolean("NSPrivacyCollectedDataTypeTracking", false);
                d.CreateArray("NSPrivacyCollectedDataTypePurposes").AddString("NSPrivacyCollectedDataTypePurposeAppFunctionality");
            }
            p.WriteToFile(file);
        }
    }
}
#endif
