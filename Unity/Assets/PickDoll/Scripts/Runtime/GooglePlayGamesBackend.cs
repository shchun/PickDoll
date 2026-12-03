using System;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using GooglePlayGames;
using GooglePlayGames.BasicApi;
#endif

namespace PickDoll
{
    public sealed class GooglePlayGamesBackend : IGameServicesBackend
    {
        readonly bool configured;
        readonly string applicationId;
        public GooglePlayGamesBackend(GameServicesConfiguration configuration)
        {
            configured = configuration && configuration.IsConfigured;
            applicationId = configuration ? (configuration.applicationId ?? "").Trim() : "";
        }
        public GameServicesAvailability Availability
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!configured) return GameServicesAvailability.SetupRequired;
                var sdk = PlayGamesSettings.LoadInstance();
                return sdk && string.Equals(sdk.AppId, applicationId, StringComparison.Ordinal)
                    ? GameServicesAvailability.Ready : GameServicesAvailability.SetupRequired;
#else
                return GameServicesAvailability.Unsupported;
#endif
            }
        }
        public string CurrentPlayerId
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return Availability == GameServicesAvailability.Ready && PlayGamesPlatform.Instance.IsAuthenticated()
                    ? PlayGamesPlatform.Instance.GetUserId() : "";
#else
                return "";
#endif
            }
        }
        public void SignIn(bool interactive, Action<GameSignInResult, string> completed)
        {
            if (Availability != GameServicesAvailability.Ready) { completed(GameSignInResult.Failed, ""); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            Action<SignInStatus> result = status =>
            {
                if (status == SignInStatus.Success)
                    completed(GameSignInResult.Success, PlayGamesPlatform.Instance.GetUserId());
                else completed(status == SignInStatus.Canceled ? GameSignInResult.Cancelled : GameSignInResult.Failed, "");
            };
            // Authentication is optional. The game never waits for this callback to allow play.
            if (interactive) PlayGamesPlatform.Instance.ManuallyAuthenticate(result);
            else PlayGamesPlatform.Instance.Authenticate(result);
#endif
        }
        public void UnlockAchievement(string achievementId, Action<bool> completed)
        {
            if (Availability != GameServicesAvailability.Ready || string.IsNullOrWhiteSpace(achievementId))
            { completed(false); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!PlayGamesPlatform.Instance.IsAuthenticated()) { completed(false); return; }
            // Standard achievements: absolute completion is idempotent. Never increment collection data.
            PlayGamesPlatform.Instance.ReportProgress(achievementId, 100.0, completed);
#endif
        }
    }
}
