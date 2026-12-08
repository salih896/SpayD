#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;

namespace GameClient.EditorTools
{
    /// <summary>
    /// Test APK (HTTP izni açık derleme) yerel ağdaki deneme sunucusuna şifresiz bağlanabilsin: Android 9+ bunu
    /// usesCleartextTraffic olmadan engeller. Mağaza sürümünde HTTP kapalı olduğu için eklenmez (7d'de HTTPS).
    /// </summary>
    public sealed class TestHttpManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            if (PlayerSettings.insecureHttpOption != InsecureHttpOption.AlwaysAllowed) return;
            string file = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var doc = new XmlDocument();
            doc.Load(file);
            const string ns = "http://schemas.android.com/apk/res/android";
            var app = (XmlElement)doc.SelectSingleNode("/manifest/application");
            app.SetAttribute("usesCleartextTraffic", ns, "true");
            doc.Save(file);
        }
    }
}
#endif
