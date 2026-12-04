using System;
using UnityEngine;

namespace PickDoll
{
    [CreateAssetMenu(menuName = "PickDoll/Play Games Configuration")]
    public sealed class GameServicesConfiguration : ScriptableObject
    {
        // Public Console resource identifiers only. Never store OAuth secrets or keys here.
        public string applicationId = "";
        public string achievement10 = "", achievement20 = "", achievement50 = "";
        public AchievementCatalog Catalog => new AchievementCatalog(achievement10, achievement20, achievement50);
        public bool HasApplicationId => ulong.TryParse((applicationId ?? "").Trim(), out var id) && id > 0;
        public bool IsConfigured => HasApplicationId && Catalog.IsConfigured;
    }
}
