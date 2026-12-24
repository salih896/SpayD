#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GameClient.EditorTools
{
    /// <summary>
    /// Android ayarları + APK derlemesi. Menü: Tools/Android. Batch:
    /// Unity -batchmode -quit -projectPath GameClient -buildTarget Android -executeMethod GameClient.EditorTools.AndroidBuild.BuildApk
    /// Çıktı: GameClient/Builds/Android/*.apk (git'e girmez). İmza: Unity hata ayıklama anahtarı (yalnızca test kurulumu için).
    /// </summary>
    public static class AndroidBuild
    {
        // shortcut: oyun adı ve paket kimliği henüz onaylı değil (geçici); mağaza öncesi kullanıcıyla belirlenir.
        private const string Company = "GameStudio";
        private const string Product = "Köy Savunması";
        private const string PackageId = "com.gamestudio.koysavunmasi";
        private const string Version = "0.1.0";
        private const int VersionCode = 1;

        [MenuItem("Tools/Android/Ayarlari Uygula")]
        public static void ApplySettings()
        {
            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageId);
            PlayerSettings.Android.bundleVersionCode = VersionCode;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36; // Google Play: 31.08.2026'dan beri API 36 şart
            // Google Play 64-bit ister; IL2CPP + ARM64
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            // indirme boyutu (hedef <150 MB; telefona 30 MB altında gönderilebilsin): kod budama + boyut odaklı IL2CPP
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Medium);
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Master); // en küçük/hızlı kod (derleme biraz uzar)
            // arayüz yatay tasarlandı: yalnızca yatay, iki yöne döner
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            // tüm ekranı kapla (çentik/kamera deliği dahil); arayüz kodda Screen.safeArea içine çizilir. En-boy 2.4'e kadar (ProjectSettings)
            PlayerSettings.Android.renderOutsideSafeArea = true;
            ApplyCommon();
            EditorUserBuildSettings.buildAppBundle = false; // .apk (doğrudan telefona kurulur)
            AssetDatabase.SaveAssets();
            Debug.Log($"[AndroidBuild] Ayarlar uygulandı: {PackageId} {Version} ({VersionCode}), IL2CPP ARM64, yatay");
        }

        /// <summary>İki platform: simge, yön, açılış logosu, gereksiz izin/istatistik kapalı.</summary>
        private static void ApplyCommon()
        {
            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.Android.forceInternetPermission = false;
            PlayerSettings.Android.forceSDCardPermission = false;
            var ps = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
            var an = ps.FindProperty("submitAnalytics");
            if (an != null) { an.boolValue = false; ps.ApplyModifiedPropertiesWithoutUndo(); } // motor istatistiği gönderilmez (gizlilik metniyle uyumlu)
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/icon.png");
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
#if UNITY_ANDROID
            var kind = UnityEditor.Android.AndroidPlatformIconKind.Adaptive;
            var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
            foreach (var i in icons)
                i.SetTextures(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/icon_bg.png"), AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/icon_fg.png"));
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
#endif
        }

        private static void WarnStoreInfo()
        {
            if (VillageBootstrap.StoreServerUrl.Length == 0 || VillageBootstrap.SupportEmail.Length == 0)
                Debug.LogWarning("[Store] StoreServerUrl / SupportEmail boş (VillageBootstrap.Menu.cs): bu paket çevrim dışı, e-posta girişi yok. Mağazaya göndermeden doldur.");
        }

        /// <summary>
        /// Google Play paketi (.aab), test araçları yok (STORE_BUILD). İmza ortam değişkenlerinden okunur, depoya yazılmaz:
        /// KOY_KEYSTORE, KOY_KEYSTORE_PASS, KOY_KEY_ALIAS, KOY_KEY_PASS. Yoksa hata ayıklama imzalı üretilir (Play kabul etmez, yalnızca deneme).
        /// </summary>
        [MenuItem("Tools/Android/AAB Olustur (Play)")]
        public static void BuildAab()
        {
            ApplySettings();
            WarnStoreInfo();
            string ks = System.Environment.GetEnvironmentVariable("KOY_KEYSTORE");
            bool signed = !string.IsNullOrEmpty(ks);
            PlayerSettings.Android.useCustomKeystore = signed;
            if (signed)
            {
                PlayerSettings.Android.keystoreName = ks;
                PlayerSettings.Android.keystorePass = System.Environment.GetEnvironmentVariable("KOY_KEYSTORE_PASS");
                PlayerSettings.Android.keyaliasName = System.Environment.GetEnvironmentVariable("KOY_KEY_ALIAS");
                PlayerSettings.Android.keyaliasPass = System.Environment.GetEnvironmentVariable("KOY_KEY_PASS");
            }
            else Debug.LogWarning("[Store] KOY_KEYSTORE yok: paket hata ayıklama imzalı, Play'e yüklenemez.");
            EditorUserBuildSettings.buildAppBundle = true;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Android"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"KoySavunmasi-{Version}-{VersionCode}{(signed ? "" : "-imzasiz")}.aab");
            BuildStore(BuildTarget.Android, path);
        }

        /// <summary>iOS Xcode projesi (STORE_BUILD). Derleme, imza ve yükleme Mac + Xcode 26 ister.</summary>
        [MenuItem("Tools/iOS/Xcode Projesi Olustur")]
        public static void BuildIos()
        {
            ApplyCommon();
            WarnStoreInfo();
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, PackageId);
            PlayerSettings.iOS.buildNumber = VersionCode.ToString();
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.iOS.hideHomeButton = false;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.iOS, ManagedStrippingLevel.Medium);
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            BuildStore(BuildTarget.iOS, Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "iOS")));
        }

        private static void BuildStore(BuildTarget target, string path)
        {
            PlayerSettings.insecureHttpOption = InsecureHttpOption.NotAllowed; // mağaza sürümü yalnızca HTTPS
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = path, target = target, targetGroup = BuildPipeline.GetBuildTargetGroup(target),
                options = BuildOptions.None, extraScriptingDefines = new[] { "STORE_BUILD" }
            });
            Debug.Log($"[Store] {target}: {report.summary.result}, {report.summary.totalErrors} hata, {path}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        [MenuItem("Tools/Android/APK Olustur")]
        public static void BuildApk()
        {
            ApplySettings();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Android"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"KoySavunmasi-{Version}-{VersionCode}.apk");
            // test APK: yerel ağdaki deneme sunucusu HTTP (7d'de HTTPS); mağaza sürümünde kapalı
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            PlayerSettings.Android.forceInternetPermission = true;
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes, locationPathName = path, target = BuildTarget.Android, options = BuildOptions.None
                });
            }
            finally { PlayerSettings.insecureHttpOption = InsecureHttpOption.NotAllowed; }
            var sum = report.summary;
            Debug.Log($"[AndroidBuild] Sonuç: {sum.result}, {sum.totalSize / (1024f * 1024f):F1} MB, {sum.totalTime}, {path}");
            if (Application.isBatchMode) EditorApplication.Exit(sum.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
#endif
