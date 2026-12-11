using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace PickDoll
{
    // Event names are the entire payload. No gameplay identifiers leave this adapter.
    internal sealed class LocalAnalyticsEvents
    {
        readonly Queue<string> pending = new Queue<string>();
        Action<string> send;
        bool stopped;

        internal void Record(string name)
        {
            if (stopped) return;
            if (send != null) send(name);
            else if (pending.Count < 32) pending.Enqueue(name);
        }

        internal void Ready(Action<string> sender)
        {
            if (stopped || send != null) return;
            send = sender;
            while (pending.Count > 0 && !stopped) send(pending.Dequeue());
        }

        internal void Stop()
        {
            stopped = true;
            pending.Clear();
            send = null;
        }
    }

    internal static class LocalAnalytics
    {
        [Conditional("PICKDOLL_LOCAL_FIREBASE")]
        internal static void RoundStarted() => Record("round_started");

        [Conditional("PICKDOLL_LOCAL_FIREBASE")]
        internal static void GrabAttempted() => Record("grab_attempted");

        [Conditional("PICKDOLL_LOCAL_FIREBASE")]
        internal static void PrizeCollected() => Record("prize_collected");

#if PICKDOLL_LOCAL_FIREBASE && DEVELOPMENT_BUILD && UNITY_ANDROID && !UNITY_EDITOR
        static LocalAnalyticsEvents events;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => events = new LocalAnalyticsEvents();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static async void Initialize()
        {
            try
            {
                if (await Firebase.FirebaseApp.CheckAndFixDependenciesAsync() != Firebase.DependencyStatus.Available ||
                    Firebase.FirebaseApp.DefaultInstance == null)
                {
                    Fail();
                    return;
                }
                Firebase.Analytics.FirebaseAnalytics.SetAnalyticsCollectionEnabled(true);
                events.Ready(Send);
                UnityEngine.Debug.Log("PICKDOLL_LOCAL_ANALYTICS_READY");
            }
            catch (Exception) { Fail(); }
        }

        static void Send(string name)
        {
            try { Firebase.Analytics.FirebaseAnalytics.LogEvent(name); }
            catch (Exception) { Fail(); }
        }

        static void Fail()
        {
            events.Stop();
            UnityEngine.Debug.LogWarning("PICKDOLL_LOCAL_ANALYTICS_UNAVAILABLE");
        }

        static void Record(string name) => events?.Record(name);
#else
        static void Record(string name) { }
#endif
    }
}
