using System;
using System.Collections.Generic;
using GameCore.Game;
using UnityEngine;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using Unity.Notifications;
#endif

namespace GameClient
{
    /// <summary>Telefon bildirimleri (yerel, sunucusuz; approved #174): oyun arka plana geçince en çok 3 bildirim kurulur, gece 22-09 sessizdir, açılınca hepsi silinir.</summary>
    public static class Notify
    {
        private const string Key = "notify_on", AskedKey = "notify_asked";
        public static bool On
        {
            get => PlayerPrefs.GetInt(Key, 1) == 1;
            set { PlayerPrefs.SetInt(Key, value ? 1 : 0); PlayerPrefs.Save(); if (value) Ask(); else Clear(); }
        }

        /// <summary>Gece saatine düşen bildirim sabah 09:00'a kayar.</summary>
        public static DateTime Quiet(DateTime t) => t.Hour >= 22 ? t.Date.AddDays(1).AddHours(9) : t.Hour < 9 ? t.Date.AddHours(9) : t;

        /// <summary>Kurulacak bildirimler (zaman, başlık, metin): 10 dakikadan yakın işler sayılmaz.</summary>
        public static List<(DateTime at, string title, string text)> Plan(GameState g, DateTime now, int dayIndex)
        {
            var l = new List<(DateTime, string, string)>();
            int train = g.Queue.TotalSecondsRemaining, job = int.MaxValue;
            foreach (var j in g.Jobs) job = Math.Min(job, j.RemainingSeconds);
            if (train >= 600) l.Add((Quiet(now.AddSeconds(train)), "Ordun hazır", "Kışladaki eğitim bitti. Saldırı zamanı!"));
            if (job != int.MaxValue && job >= 600) l.Add((Quiet(now.AddSeconds(job)), "Yükseltme bitti", "İşçin boşta: sıradaki yapıyı seç."));
            l.Add((now.Date.AddDays(1).AddHours(12), "Ücretsiz çark hazır", "Giriş ödülün ve günün çevirmesi seni bekliyor."));
            return l;
        }

        /// <summary>İzin yalnızca bir kez, rehber bittikten sonra sorulur (Android 13+ ve iOS kendi penceresini açar).</summary>
        public static void AskOnce() { if (!On || PlayerPrefs.GetInt(AskedKey, 0) == 1) return; Ask(); }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private static bool ready;
        private static void Init()
        {
            if (ready) return;
            var a = NotificationCenterArgs.Default;
            a.AndroidChannelId = "koy"; a.AndroidChannelName = Lang.Show("Köy haberleri"); a.AndroidChannelDescription = Lang.Show("Eğitim, yükseltme ve günlük ödül");
            NotificationCenter.Initialize(a); ready = true;
        }

        private static void Ask()
        {
            PlayerPrefs.SetInt(AskedKey, 1); PlayerPrefs.Save();
            try { Init(); NotificationCenter.RequestPermission(); } catch (Exception e) { Debug.LogException(e); }
        }

        public static void Clear()
        {
            try { Init(); NotificationCenter.CancelAllScheduledNotifications(); NotificationCenter.CancelAllDeliveredNotifications(); } catch (Exception e) { Debug.LogException(e); }
        }

        public static void Schedule(GameState g, int dayIndex)
        {
            Clear();
            if (!On) return;
            try
            {
                foreach (var n in Plan(g, DateTime.Now, dayIndex))
                    NotificationCenter.ScheduleNotification(new Notification { Title = Lang.Show(n.title), Text = Lang.Show(n.text) }, new NotificationDateTimeSchedule(n.at));
            }
            catch (Exception e) { Debug.LogException(e); }
        }
#else
        private static void Ask() { PlayerPrefs.SetInt(AskedKey, 1); PlayerPrefs.Save(); }
        public static void Clear() { }
        public static void Schedule(GameState g, int dayIndex) { }
#endif
    }
}
